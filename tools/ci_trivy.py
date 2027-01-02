"""Resolve Trivy's two public DB repositories and pin one fresh cache per regular CI job."""

import calendar
from contextlib import contextmanager
from datetime import datetime, timezone
import hashlib
from http.client import HTTPSConnection, HTTPException
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tarfile
import tempfile
from urllib.parse import urlsplit


PUBLISHER = 'ghcr.io', 'aquasecurity/trivy-db'
MIRROR = 'mirror.gcr.io', 'aquasec/trivy-db'
MANIFEST = 'application/vnd.oci.image.manifest.v1+json'
# OCI's empty descriptor identifies the literal two-byte JSON object {}.
EMPTY_CONFIG = {'mediaType': 'application/vnd.oci.empty.v1+json', 'size': 2,
                'digest': 'sha256:' + hashlib.sha256(b'{}').hexdigest()}
MEDIA = 'application/vnd.aquasec.trivy.db.layer.v1.tar+gzip'
SECOND = 1_000_000_000
HOUR = 3600 * SECOND


class PolicyError(ValueError):
    pass


def require(ok, reason):
    if not ok:
        raise PolicyError(reason)


def decode(raw):
    def unique(pairs):
        result = dict(pairs)
        require(len(result) == len(pairs), 'duplicate JSON key')
        return result
    return json.loads(raw, object_pairs_hook=unique)


def utc():
    return datetime.now(timezone.utc).isoformat().replace('+00:00', 'Z')


def nanos(stamp):
    # Go emits RFC3339Nano. Preserve even sub-microsecond ordering at the boundaries.
    match = re.fullmatch(r'([0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2})(?:\.([0-9]{1,9}))?Z', stamp)
    require(match, 'invalid UTC timestamp')
    seconds = calendar.timegm(datetime.fromisoformat(match[1]).timetuple())
    return seconds * SECOND + int((match[2] or '').ljust(9, '0'))


@contextmanager
def get(host, path, headers):
    connection = HTTPSConnection(host, timeout=90)
    try:
        connection.request('GET', path, headers=headers)
        with connection.getresponse() as response:
            yield response
    finally:
        connection.close()


def small(response):
    require(response.status == 200, 'registry request failed')
    raw = response.read(65537)
    require(len(raw) <= 65536, 'oversize registry response')
    return raw


def headers(source):
    result = {'Accept': MANIFEST, 'Cache-Control': 'no-cache'}
    if source == PUBLISHER:
        path = '/token?service=ghcr.io&scope=repository%3Aaquasecurity%2Ftrivy-db%3Apull'
        with get(PUBLISHER[0], path, {}) as response:
            token = decode(small(response))['token']
            require(isinstance(token, str) and token and not re.search(r'\s', token), 'invalid registry response')
            result['Authorization'] = 'Bearer ' + token
    return result


def resolve(source):
    host, repository = source
    with get(host, f'/v2/{repository}/manifests/2', headers(source)) as response:
        raw = small(response)
        digest = 'sha256:' + hashlib.sha256(raw).hexdigest()
        require(response.getheader('Docker-Content-Digest') == digest, 'manifest digest mismatch')
        manifest = decode(raw)
        require(isinstance(manifest, dict) and type(manifest.get('schemaVersion')) is int
                and manifest['schemaVersion'] == 2 and manifest.get('mediaType') == MANIFEST
                and isinstance(manifest.get('layers'), list) and len(manifest['layers']) == 1,
                'invalid DB manifest')
        config = manifest.get('config')
        require(isinstance(config, dict) and type(config.get('size')) is int
                and config in (EMPTY_CONFIG, EMPTY_CONFIG | {'data': 'e30='}), 'invalid DB config')
        layer, = manifest['layers']
        require(isinstance(layer, dict) and layer.get('mediaType') == MEDIA
                and isinstance(layer.get('digest'), str) and re.fullmatch(r'sha256:[0-9a-f]{64}', layer['digest'])
                and type(layer.get('size')) is int and 0 < layer['size'] <= 512 * 1024**2, 'invalid DB descriptor')
        return {'repository': f'{host}/{repository}:2', 'manifest': digest,
                'layer': {k: layer[k] for k in ('digest', 'size', 'mediaType')}}


def publications():
    return {'publisher': resolve(PUBLISHER), 'mirror': resolve(MIRROR)}


@contextmanager
def blob(source, digest):
    host, repository = source
    with get(host, f'/v2/{repository}/blobs/{digest}', headers(source)) as response:
        if response.status == 200:
            yield response
            return
        require(source == PUBLISHER and response.status in (302, 307), 'DB download failed')
        target = urlsplit(response.getheader('Location'))
    # Follow only GHCR's signed blob delivery, never forward registry credentials.
    require(target.scheme == 'https' and target.netloc == 'pkg-containers.githubusercontent.com'
            and target.path.startswith('/') and not target.fragment, 'unexpected DB redirect')
    with get(target.netloc, target.path + '?' + target.query, {}) as response:
        require(response.status == 200, 'DB delivery failed')
        yield response


def transfer(stream, output, size):
    digest = hashlib.sha256()
    remaining = size
    while chunk := stream.read(min(remaining + 1, 1024**2)):
        remaining -= len(chunk)
        require(remaining >= 0, 'oversize DB payload')
        digest.update(chunk)
        if output is not None:
            output.write(chunk)
    require(remaining == 0, 'incomplete DB payload')
    return digest.hexdigest()


def fetch(source, layer, directory):
    # Verify the compressed bytes first. Never extract paths or links from the tar.
    with tempfile.TemporaryFile(dir=directory) as archive:
        with blob(source, layer['digest']) as response:
            require('sha256:' + transfer(response, archive, layer['size']) == layer['digest'],
                    'DB layer digest mismatch')
        downloaded = utc()
        archive.seek(0)
        hashes = {}
        with tarfile.open(fileobj=archive, mode='r|gz') as package:
            for entry in package:
                name = entry.name.removeprefix('./')
                require(entry.isfile() and not entry.issparse() and name in ('trivy.db', 'metadata.json')
                        and name not in hashes and 0 < entry.size <= (65536 if name == 'metadata.json' else 2**31),
                        'unexpected DB archive member')
                with package.extractfile(entry) as data:
                    if name == 'metadata.json':
                        raw = data.read()
                        hashes[name] = hashlib.sha256(raw).hexdigest()
                    elif source == PUBLISHER:
                        with (directory / name).open('xb') as output:
                            hashes[name] = transfer(data, output, entry.size)
                    else:
                        hashes[name] = transfer(data, None, entry.size)
        require(len(hashes) == 2, 'incomplete DB archive')
    metadata = decode(raw)
    require(metadata.keys() <= {'Version', 'UpdatedAt', 'NextUpdate', 'DownloadedAt'}
            and metadata.get('DownloadedAt', '0001-01-01T00:00:00Z') == '0001-01-01T00:00:00Z'
            and type(metadata['Version']) is int and metadata['Version'] == 2
            and 0 < nanos(metadata['UpdatedAt']) <= nanos(downloaded)
            and nanos(metadata['UpdatedAt']) < nanos(metadata['NextUpdate']), 'invalid original DB metadata')
    return metadata, downloaded, hashes


def fingerprint(cache):
    return subprocess.check_output(['stat', '-c', '%d:%i:%s:%z', 'db', 'db/trivy.db', 'db/metadata.json'],
                                   cwd=cache, text=True).strip()


def check_cache(cache, pin, db_hash, metadata_hash):
    # Stream the actual files at each scan boundary. Keep expected digests outside the cache.
    require(fingerprint(cache) == pin, 'changed DB cache')
    for name, expected in (('trivy.db', db_hash), ('metadata.json', metadata_hash)):
        with (cache / 'db' / name).open('rb') as stream:
            require(hashlib.file_digest(stream, 'sha256').hexdigest() == expected, 'changed DB bytes')
    require(fingerprint(cache) == pin, 'changed DB cache')


class Database:
    """The parent keeps the trusted state in memory. No receipt file can opt into this policy."""

    def __init__(self, cache):
        self.cache = cache
        db = cache / 'db'
        db.mkdir(mode=0o700)
        self.sources = publications()
        original = self.sources['publisher']['layer']
        mirror = self.sources['mirror']['layer']
        metadata, downloaded, hashes = fetch(PUBLISHER, original, db)
        self.proof = dict(self.sources, dbSha256=hashes['trivy.db'], originalMetadataSha256=hashes['metadata.json'])
        if original != mirror:
            require(original['digest'] != mirror['digest'], 'contradictory layer size')
            other, _, other_hashes = fetch(MIRROR, mirror, db)
            # A newer mirror alone cannot authenticate a new publisher revision.
            require(nanos(other['UpdatedAt']) < nanos(metadata['UpdatedAt']) or other_hashes == hashes,
                    'newer mirror or conflicting DB publication')
            self.proof.update(mirrorUpdatedAt=other['UpdatedAt'], mirrorHashes=other_hashes)
        # As in Trivy's DB client, only the actual local download time is set here.
        self.metadata = metadata | {'DownloadedAt': downloaded}
        self.raw = json.dumps(self.metadata, separators=(',', ':')).encode()
        (db / 'metadata.json').write_bytes(self.raw)
        self.proof['cacheMetadataSha256'] = hashlib.sha256(self.raw).hexdigest()
        self.pin = fingerprint(cache)
        self.hashes = (self.proof['dbSha256'], self.proof['cacheMetadataSha256'])
        self.checked = None
        check_cache(cache, self.pin, *self.hashes)

    def confirm(self):
        self.checked = None
        check_cache(self.cache, self.pin, *self.hashes)
        require(publications() == self.sources, 'DB publication changed during scan')
        self.checked = utc()

    def summary(self, now):
        require(self.checked and fingerprint(self.cache) == self.pin, 'missing latest DB evidence')
        current = nanos(now)
        updated, downloaded, due = (nanos(self.metadata[k]) for k in ('UpdatedAt', 'DownloadedAt', 'NextUpdate'))
        require(updated <= downloaded <= nanos(self.checked) <= current <= downloaded + 6 * HOUR,
                'inconsistent DB clock or expired download')
        return dict(self.proof, checkedAt=self.checked, ageSeconds=(current - updated) // SECOND,
                    overdue=current - updated > 24 * HOUR or due <= current,
                    **{k: self.metadata[k] for k in ('UpdatedAt', 'NextUpdate', 'DownloadedAt')})

    def validate(self, report, scanner, start, now):
        self.summary(now)
        db = scanner['VulnerabilityDB']
        require(scanner['Version'] == report['Trivy']['Version'] == '0.77.0'
                and type(db['Version']) is int and db['Version'] == 2 and report['Results']
                and all(nanos(db[k]) == nanos(self.metadata[k]) for k in ('UpdatedAt', 'DownloadedAt', 'NextUpdate'))
                and max(nanos(start), nanos(db['DownloadedAt'])) <= nanos(report['CreatedAt']) <= nanos(self.checked),
                'inconsistent scan or unverified DB')


def run(kind, reports, *args):
    require((kind in ('web', 'flutter') and not args) or (kind == 'backend' and len(args) == 3),
            'unexpected CI scan arguments')
    reports = Path(reports).resolve()
    reports.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=reports.parent, prefix='trivy-private.') as directory:
        cache = Path(directory)
        database = Database(cache)

        def scan(target, *inputs):
            subprocess.run(['bash', 'tools/ci_scan.sh', '--regular', cache, database.pin, *database.hashes,
                            target, reports, *inputs], check=True)

        if kind == 'backend':
            engine, record, bundle = args
            scan('dev-images')
            scan('collect-routing', engine, record)
            scan('backend', bundle)
            names = ['dev-postgres', 'dev-valkey', 'dev-seaweedfs', 'backend']
        else:
            scan(kind)
            names = [kind + '-inputs']

        database.confirm()
        now = utc()
        for name in names:
            report = decode((reports / (name + '.scan.json')).read_bytes())
            version = decode((cache / (name + '.version.json')).read_bytes())
            database.validate(report, version, database.metadata['DownloadedAt'], now)
            require((reports / (name + '.cdx.json')).stat().st_size, 'empty SBOM')
        summary = database.summary(now)
        if kind == 'backend':
            sys.path.insert(0, str(Path(__file__).resolve().parent / 'probes/p05-11'))
            from qualify import qualify
            work = cache / 'routing'
            summary = qualify(work, engine, database)
            scan('verify-public')
            public = reports / 'routing'
            public.mkdir()
            for name in ('routing-proof.json', 'routing-build.cdx.json'):
                shutil.move(work / 'public' / name, public / name)
        if summary['overdue']:
            print('::warning::Latest verified Trivy DB is overdue.'
                  f" Age {summary['ageSeconds']}s, UpdatedAt {summary['UpdatedAt']},"
                  f" NextUpdate {summary['NextUpdate']}, DownloadedAt {summary['DownloadedAt']}")
        print('Verified Trivy DB:', summary['publisher']['layer']['digest'], 'checked at', summary['checkedAt'])


if __name__ == '__main__':
    try:
        if sys.argv[1:2] == ['--check-cache']:
            check_cache(Path(sys.argv[2]), *sys.argv[3:])
        else:
            run(*sys.argv[1:])
    except (OSError, HTTPException, tarfile.TarError, subprocess.SubprocessError,
            ValueError, AttributeError, KeyError, TypeError) as error:
        # Never include registry credentials, redirect URLs or private reports in logs.
        message = str(error) if isinstance(error, PolicyError) else 'verification failed'
        sys.exit('Trivy CI: ' + message)

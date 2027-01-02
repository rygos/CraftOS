"""Run the regular DB decision with synthetic HTTP responses and local scanner fixtures only."""

from contextlib import redirect_stdout
from datetime import datetime, timedelta, timezone
from email.utils import format_datetime
import hashlib
from io import BytesIO, StringIO
import json
import os
from pathlib import Path
import runpy
import sys
import tarfile
import tempfile
import unittest
from unittest.mock import patch

from tools import ci_trivy as ci

ROOT = Path(__file__).resolve().parents[2]
with patch.object(sys, 'path', [str(ROOT / 'tools/probes/p05-11'), *sys.path]):
    import receipt

ORIGINAL = dict(Version=2, UpdatedAt='2026-12-31T07:08:14.143578721Z', NextUpdate='2027-01-01T07:08:14.1435781Z')
DOWNLOADED = '2027-01-01T07:40:49.025066037Z'
CHECKED = '2027-01-01T07:41:34Z'
CONFIG = {'mediaType': 'application/vnd.oci.empty.v1+json', 'size': 2,
          'digest': 'sha256:44136fa355b3678a1146ad16f7e8649e94fb4fc21fe77e8310c060f61caaff8a'}


def archive(meta=ORIGINAL, db=b'fixture', extra=()):
    data = BytesIO()
    with tarfile.open(mode='w:gz', fileobj=data) as tar:
        for name, raw in [('trivy.db', db), ('metadata.json', json.dumps(meta).encode()), *extra]:
            entry = tarfile.TarInfo(name)
            entry.size = len(raw)
            tar.addfile(entry, BytesIO(raw))
    return data.getvalue()


def digest(data):
    return 'sha256:' + hashlib.sha256(data).hexdigest()


class Response(BytesIO):
    def __init__(self, raw, status=200, **fields):
        super().__init__(raw)
        self.status = status
        self.fields = {'Docker-Content-Digest': digest(raw), **fields}

    def getheader(self, name):
        return self.fields.get(name)


class Registry:
    def __init__(self):
        self.layers = dict.fromkeys([ci.PUBLISHER, ci.MIRROR], archive())
        self.reads = []
        self.wrap = {}
        self.omit = ()
        self.descriptor = {}
        self.redirect = None
        self.body = None

    def request(self, host, path, headers):
        if path.startswith('/token?') and host == 'ghcr.io':
            return Response(b'{"token":"fixture"}')
        if host == 'pkg-containers.githubusercontent.com' and not headers:
            return Response(self.layers[ci.PUBLISHER])
        for source, raw in self.layers.items():
            if host != source[0]:
                continue
            if headers.get('Authorization') != ('Bearer fixture' if source == ci.PUBLISHER else None):
                raise AssertionError('wrong anonymous registry request')
            prefix = '/v2/' + source[1]
            if path == prefix + '/manifests/2':
                layer = dict(mediaType=ci.MEDIA, digest=digest(raw), size=len(raw)) | self.descriptor
                manifest = dict(mediaType='application/vnd.oci.image.manifest.v1+json', schemaVersion=2,
                                config=CONFIG, layers=[layer], annotations={'fixture': host}) | self.wrap
                for key in self.omit:
                    del manifest[key]
                return Response(json.dumps(manifest).encode())
            if path == prefix + '/blobs/' + digest(raw):
                self.reads.append(source)
                if self.redirect:
                    return Response(b'', 307, Location=self.redirect)
                return Response(self.body if self.body is not None else raw)
        raise AssertionError('foreign registry or unexpected request')

    def connect(self, host, timeout):
        class Connection:
            def request(inner, method, path, headers):
                if method != 'GET':
                    raise AssertionError('unexpected method')
                inner.response = self.request(host, path, headers)

            def getresponse(inner):
                return inner.response

            def close(inner):
                pass
        return Connection()


class TrivyTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name)
        self.registry = Registry()
        self.enterContext(patch.object(ci, 'HTTPSConnection', self.registry.connect))
        self.enterContext(patch.object(ci, 'utc', return_value=DOWNLOADED))

    def new(self):
        return ci.Database(Path(tempfile.mkdtemp(dir=self.folder)))

    def verified(self):
        database = self.new()
        with patch.object(ci, 'utc', return_value=CHECKED):
            database.confirm()
        return database

    def test_different_wrappers_one_download_overdue_and_genuine_timestamps(self):
        self.registry.redirect = 'https://pkg-containers.githubusercontent.com/blob?fixture'
        database = self.verified()
        proof = database.summary(CHECKED)
        self.assertNotEqual(proof['publisher']['manifest'], proof['mirror']['manifest'])
        self.assertEqual(proof['publisher']['layer'], proof['mirror']['layer'])
        self.assertEqual(self.registry.reads, [ci.PUBLISHER])
        self.assertEqual(proof['dbSha256'], hashlib.sha256(b'fixture').hexdigest())
        self.assertEqual(proof['DownloadedAt'], DOWNLOADED)
        self.assertTrue(proof['overdue'])
        self.assertEqual(proof['ageSeconds'], 88399)

    def test_older_mirror_compared_but_never_selected(self):
        self.registry.layers[ci.MIRROR] = archive(ORIGINAL | {'UpdatedAt': '2026-12-31T07:08:14.143578720Z'}, b'old')
        database = self.verified()
        self.assertEqual(database.metadata['UpdatedAt'], ORIGINAL['UpdatedAt'])
        self.assertEqual(self.registry.reads, [ci.PUBLISHER, ci.MIRROR])

    def test_newer_mirror_and_same_timestamp_with_different_bytes_stop(self):
        for stamp in (ORIGINAL['UpdatedAt'], '2026-12-31T07:08:14.143578722Z'):
            self.registry.layers[ci.MIRROR] = archive(ORIGINAL | {'UpdatedAt': stamp}, b'other')
            with self.assertRaisesRegex(ValueError, 'conflicting'):
                self.new()

    def test_replaced_manifest_during_scans_invalidates_job(self):
        database = self.new()
        self.registry.layers[ci.PUBLISHER] = archive(ORIGINAL | {'UpdatedAt': '2027-01-01T00:00:00Z'})
        with self.assertRaisesRegex(ValueError, 'publication changed'):
            database.confirm()
        with self.assertRaises(ValueError):
            database.summary(CHECKED)

    def test_missing_corrupt_or_unexpected_publication(self):
        for raw in (b'', b'?' * len(self.registry.layers[ci.PUBLISHER])):
            self.registry.body = raw
            with self.assertRaises(ValueError):
                self.new()
        self.registry.body = None
        self.registry.redirect = 'https://example.invalid/untrusted'
        with self.assertRaisesRegex(ValueError, 'redirect'):
            self.new()
        self.registry.redirect = None
        for descriptor in (dict(size=0), dict(mediaType='wrong'), dict(digest='sha256:none')):
            self.registry.descriptor = descriptor
            with self.assertRaises(ValueError):
                self.new()
        self.registry.wrap = dict(layers=[])
        with self.assertRaises(ValueError):
            self.new()
        with patch.object(self.registry, 'request', return_value=Response(b'', 503)), self.assertRaises(ValueError):
            self.new()

    def reject_manifest(self, edit, omit=()):
        self.registry.wrap, self.registry.omit = edit, omit
        for source in (ci.PUBLISHER, ci.MIRROR):
            with self.subTest(source=source, edit=edit, omit=omit), self.assertRaises(ci.PolicyError):
                ci.resolve(source)
        self.assertFalse(self.registry.reads)

    def test_only_integer_schema_and_known_oci_manifest(self):
        for value in (True, False, 2.0, '2', None, 1, {}, []):
            self.reject_manifest(dict(schemaVersion=value))
        for key in ('schemaVersion', 'config', 'mediaType', 'layers'):
            self.reject_manifest({}, (key,))
        for value in ('application/vnd.docker.distribution.manifest.v2+json', '', None, []):
            self.reject_manifest(dict(mediaType=value))
        for value in (None, {}, {'one': {}}, [None], [[]], [{'size': 1}], [{}, {}]):
            self.reject_manifest(dict(layers=value))

    def test_malformed_json_and_ambiguous_config_stop(self):
        for body in (b'{"schemaVersion":', b'[]', b'null', b'{"config":{},"config":{}}'):
            with self.subTest(body=body), patch.object(self.registry, 'request', return_value=Response(body)), \
                    self.assertRaises(ValueError):
                ci.resolve(ci.MIRROR)
        self.assertFalse(self.registry.reads)

    def test_empty_oci_config_is_bound_to_the_exact_descriptor(self):
        for key in CONFIG:
            self.reject_manifest(dict(config={k: v for k, v in CONFIG.items() if k != key}))
        for value in (None, {}, [], 'empty', True):
            self.reject_manifest(dict(config=value))
        for key, values in {
            'mediaType': ('application/vnd.oci.image.config.v1+json', '', None, 2),
            'digest': (digest(b'[]'), 'sha256:none', '', None, []),
            'size': (2.0, True, '2', 0, 3, -1, None),
            'data': ('W10=', None),
            'urls': (['https://example.invalid/'],),
        }.items():
            for value in values:
                self.reject_manifest(dict(config=CONFIG | {key: value}))
        self.registry.wrap = dict(config=CONFIG | {'data': 'e30='})
        ci.publications()
        self.assertFalse(self.registry.reads)

    def test_manifest_digest_is_mandatory(self):
        original = self.registry.request

        def corrupt(host, path, headers):
            response = original(host, path, headers)
            if path.endswith('/manifests/2'):
                response.fields['Docker-Content-Digest'] = digest(b'other')
            return response

        with patch.object(self.registry, 'request', corrupt), self.assertRaisesRegex(ValueError, 'manifest digest'):
            self.new()
        self.assertFalse(self.registry.reads)

    def test_age_and_due_are_independent_including_nanoseconds(self):
        for updated, due, overdue in (
            ('2026-12-31T07:41:34Z', '2027-01-02T07:00:00Z', False),
            ('2026-12-31T07:41:33.999999999Z', '2027-01-02T07:00:00Z', True),
            ('2027-01-01T06:00:00Z', CHECKED, True),
            ('2027-01-01T06:00:00Z', '2027-01-01T07:41:34.000000001Z', False),
        ):
            layer = archive(dict(Version=2, UpdatedAt=updated, NextUpdate=due, DownloadedAt='0001-01-01T00:00:00Z'))
            self.registry.layers = dict.fromkeys(self.registry.layers, layer)
            self.assertEqual(self.verified().summary(CHECKED)['overdue'], overdue)

    def test_bad_schema_time_or_archive(self):
        for layer in (archive(ORIGINAL | dict(DownloadedAt=DOWNLOADED)), archive(ORIGINAL | dict(Version=1)), archive(ORIGINAL | dict(NextUpdate=ORIGINAL['UpdatedAt'])),
                      archive(ORIGINAL | dict(UpdatedAt='2027-01-01T07:40:49.025066038Z', NextUpdate=CHECKED)),
                      archive(extra=[('../a', b'bad')]), archive(extra=[('trivy.db', b'duplicate')]),
                      archive(db=b'')):
            self.registry.layers[ci.PUBLISHER] = layer
            with self.assertRaises(ValueError):
                self.new()

    def test_changed_or_replaced_cache_and_missing_proof(self):
        for name in ('trivy.db', 'metadata.json'):
            database = self.new()
            with self.assertRaises(ValueError):
                database.summary(CHECKED)
            path = database.cache / 'db' / name
            duplicate = database.cache / 'replacement'
            duplicate.write_bytes(path.read_bytes())
            duplicate.replace(path)
            with self.assertRaises(ValueError):
                database.confirm()
            database = self.new()
            (database.cache / 'db' / name).write_bytes(b'changed')
            with self.assertRaises(ValueError):
                database.confirm()

    def test_inconsistent_report_download_scanner_or_expired_clock(self):
        database = self.verified()
        report = dict(CreatedAt='2027-01-01T07:40:55Z', Trivy=dict(Version='0.77.0'), Results=[{}])
        version = dict(Version='0.77.0', VulnerabilityDB=database.metadata)
        for edit in (dict(DownloadedAt=CHECKED), dict(UpdatedAt=DOWNLOADED), dict(Version=1), dict(NextUpdate=CHECKED)):
            with self.assertRaises(ValueError):
                database.validate(report, version | dict(VulnerabilityDB=database.metadata | edit), DOWNLOADED, CHECKED)
        for edit in (dict(Results=[]), dict(Trivy=dict(Version='other')), dict(CreatedAt=ORIGINAL['UpdatedAt']),
                     dict(CreatedAt='2027-01-01T07:41:34.000000001Z')):
            with self.assertRaises(ValueError):
                database.validate(report | edit, version, DOWNLOADED, CHECKED)
        database.summary('2027-01-01T13:40:49.025066037Z')
        with self.assertRaises(ValueError):
            database.summary('2027-01-01T13:40:49.025066038Z')

    def test_all_five_routing_reports_and_separate_historical_policy(self):
        database = self.verified()
        now = datetime.fromisoformat(CHECKED)
        reports = self.folder
        report = dict(CreatedAt='2027-01-01T07:40:55Z', Trivy=dict(Version='0.77.0'),
                      Results=[dict(Type='ubuntu', Packages=[{}])], Metadata=dict(ImageID='id', DiffIDs=[]))
        version = dict(Version='0.77.0', VulnerabilityDB=database.metadata)
        vendor = dict(officialFixAvailable=False, version=receipt.VERSION,
                      debsecan=dict(lastModified=format_datetime(now)), tracker=dict(lastModified=format_datetime(now)))
        (reports / 'routing-started.utc').write_text(DOWNLOADED)
        (reports / 'routing-tested.json').write_text('{"image":"id"}')
        (reports / 'routing-vendor.json').write_text(json.dumps(vendor))
        for name in receipt.SCANS:
            path = reports / ('routing-' + name)
            path.with_suffix('.scan.json').write_text(json.dumps(report))
            path.with_suffix('.cdx.json').write_text('{}')
            path.with_suffix('.version.json').write_text(json.dumps(version))
            path.with_suffix('.archive.sha256').write_text('0' * 64)
        with patch.object(receipt, 'provenance'), patch.object(receipt, 'config'):
            with self.assertRaisesRegex(ValueError, 'stale'):
                receipt.measurement(reports, 'podman', now)
            proof = receipt.measurement(reports, 'podman', now, database)
            self.assertFalse(proof['releaseApproved'])
            self.assertEqual(len(proof['scans']), 5)
            path.with_suffix('.version.json').write_text(json.dumps(version | dict(VulnerabilityDB=ORIGINAL)))
            with self.assertRaises(KeyError):
                receipt.measurement(reports, 'podman', now, database)
            path.with_suffix('.version.json').write_text(json.dumps(version))
            vendor['tracker']['lastModified'] = format_datetime(now - timedelta(hours=7))
            (reports / 'routing-vendor.json').write_text(json.dumps(vendor))
            with self.assertRaisesRegex(ValueError, 'stale advice'):
                receipt.measurement(reports, 'podman', now, database)

    def web(self, mode='ok'):
        # Exercise the workflow entry, Bash report/secret paths and real inventory gate.
        for name, contents in [('trivy', SCANNER), ('npm', '#!/bin/sh\necho "{}"\n')]:
            command = self.folder / name
            command.write_text(contents)
            command.chmod(0o700)
        reports = self.folder / 'web-reports'
        stream = StringIO()
        env = dict(PATH=str(self.folder) + os.pathsep + os.environ['PATH'], FIXTURE_MODE=mode)
        with patch('http.client.HTTPSConnection', self.registry.connect), patch.dict(os.environ, env), \
                patch.object(sys, 'argv', ['tools/ci_trivy.py', 'web', str(reports)]), redirect_stdout(stream):
            runpy.run_path(str(ROOT / 'tools/ci_trivy.py'), run_name='__main__')
        self.assertFalse(list(self.folder.glob('trivy-private.*')))
        self.assertTrue((reports / 'web-inputs.cdx.json').is_file())
        return stream.getvalue()

    def test_web_fresh_non_daily_interval(self):
        now = datetime.now(timezone.utc)
        meta = dict(Version=2, UpdatedAt=(now - timedelta(hours=2)).strftime('%Y-%m-%dT%H:%M:%SZ'),
                    NextUpdate=(now + timedelta(hours=6)).strftime('%Y-%m-%dT%H:%M:%SZ'))
        self.registry.layers = dict.fromkeys(self.registry.layers, archive(meta))
        self.assertNotIn('::warning::', self.web())

    def test_web_overdue_warning(self):
        now = datetime.now(timezone.utc)
        meta = dict(Version=2, UpdatedAt=(now - timedelta(days=4)).strftime('%Y-%m-%dT%H:%M:%SZ'),
                    NextUpdate=(now - timedelta(days=3)).strftime('%Y-%m-%dT%H:%M:%SZ'))
        self.registry.layers = dict.fromkeys(self.registry.layers, archive(meta))
        self.assertIn('::warning::Latest verified Trivy DB is overdue.', self.web())
        self.assertEqual(self.registry.reads, [ci.PUBLISHER])

    def test_changed_bytes_stop_before_conversion_even_with_identical_stat(self):
        # The fixture keeps file status constant and changes bytes without changing length.
        status = self.folder / 'stat'
        status.write_text('#!/bin/sh\necho fixed-fixture-status\n')
        status.chmod(0o700)
        for mode in ('db-bytes', 'metadata-bytes'):
            with self.subTest(mode=mode):
                with self.assertRaises(SystemExit):
                    self.web(mode)
                reports = self.folder / 'web-reports'
                self.assertTrue((reports / 'web-inputs.scan.json').is_file())
                self.assertFalse((reports / 'web-inputs.cdx.json').exists())
                self.assertFalse(list(self.folder.glob('trivy-private.*')))
                reports.rename(self.folder / mode)

    def test_changed_bytes_stop_before_scan_even_with_identical_stat(self):
        database = self.new()
        for name in ('trivy.db', 'metadata.json'):
            path = database.cache / 'db' / name
            raw = path.read_bytes()
            path.write_bytes(raw[:-1] + b'!')
            with patch.object(ci, 'fingerprint', return_value=database.pin), self.assertRaisesRegex(
                    ci.PolicyError, 'changed DB bytes'):
                ci.check_cache(database.cache, database.pin, *database.hashes)
            path.write_bytes(raw)

    def test_web_failures_are_still_blocking(self):
        for mode in ('HIGH', 'CRITICAL', 'empty', 'scan-error', 'secret-error', 'change-cache'):
            with self.subTest(mode=mode), self.assertRaises(SystemExit) as error:
                self.web(mode)
            self.assertNotEqual(error.exception.code, 0)
            self.assertFalse(list(self.folder.glob('trivy-private.*')))
            (self.folder / 'web-reports').rename(self.folder / mode)


SCANNER = r'''#!/usr/bin/env python3
import json, os, sys
from datetime import datetime, timezone
from pathlib import Path

args = sys.argv
mode = os.environ['FIXTURE_MODE']
db = Path(args[args.index('--cache-dir') + 1]) / 'db'
if 'version' in args:
    print(json.dumps(dict(Version='0.77.0', VulnerabilityDB=json.loads((db / 'metadata.json').read_bytes()))))
elif 'convert' in args:
    Path(args[args.index('--output') + 1]).write_text('{"bomFormat":"CycloneDX"}')
elif 'secret' in args:
    sys.exit(int(mode == 'secret-error'))
else:
    assert '--skip-db-update' in args and 'vuln,license' in args and '--license-full' in args
    assert (db / 'trivy.db').read_bytes() == b'fixture'
    if mode == 'scan-error':
        sys.exit(1)
    if mode == 'db-bytes':
        (db / 'trivy.db').write_bytes(b'altered')
    if mode == 'metadata-bytes':
        path = db / 'metadata.json'
        path.write_bytes(path.read_bytes().replace(b'"Version":2', b'"Version":1'))
    if mode == 'change-cache':
        (db / 'trivy.db').write_bytes(b'other')
    group = dict(Type='npm', Packages=[{}])
    if mode in ('HIGH', 'CRITICAL'):
        group['Vulnerabilities'] = [dict(VulnerabilityID='fixture', Severity=mode)]
    report = dict(CreatedAt=datetime.now(timezone.utc).isoformat().replace('+00:00', 'Z'),
                  Trivy=dict(Version='0.77.0'), Results=[] if mode == 'empty' else [group])
    Path(args[args.index('--output') + 1]).write_text(json.dumps(report))
'''

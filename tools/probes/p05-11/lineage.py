"""Reproduce both RapidJSON source trees from the exact distribution inputs."""

import hashlib
import lzma
from pathlib import Path
import subprocess
import tempfile


HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
VERSION = '1.1.0+dfsg2-7.8'
DEB = f'rapidjson-dev_{VERSION}_all.deb'
DSC = f'rapidjson_{VERSION}.dsc'
ORIG = 'rapidjson_1.1.0+dfsg2.orig.tar.gz'
QUILT = f'rapidjson_{VERSION}.debian.tar.xz'
SNAPSHOT = 'https://snapshot.debian.org/archive/debian/20261223T060000Z/'
POOL = 'pool/main/r/rapidjson/'
NIX = 'https://raw.githubusercontent.com/NixOS/nixpkgs/d2c2109b97bcbec90bdfc4a7bbc3e7d14d549147/pkgs/by-name/ra/rapidjson/'
UPSTREAM = 'https://raw.githubusercontent.com/Tencent/rapidjson/'
BASE = '297637bc0a0f00dc504dbc1a47ebdaa577f8ae19'
CHANGE = '1e180061197dbeb8030104e5fbe8ef86664f99ce'
NIX_PATCH = 'CVE-2026-151564.patch'
SCHEMA = 'include/rapidjson/schema.h'
PATCH = '72b1f6bbe3861c380a4d9843e569a6ab3eea172b27810f428b869a5bb464c818'
OLD = '10584b601bdcab607ff6b441c35a381e6f63df76be5841228b4d6176117d580c'
NEW = '644f6637723e7d59327da0e557fce4d036ac795e8b234f744544a23c4a8317a7'
LOCK = 'b393e7b2664d7a87623ff5bbabdcb53edf928e3ac2df755d88146a6ff93b6a1d'
ORIGINAL = '84248930d970a86f1176bc70b39cf3206074db8641765163eabba5d7d67a7f48'
DERIVED = '4c1257f0027972e61da67c1840a217383f91beea3dafdf0b5bc62e8742ab2f3d'
CONTROL = '73e17ee9a8feeb9b22f36b255589339172bc2059ff51e6955eccbb913643fae5'
NOTICE = 'b04eaef6dc4f21c9f33ecefdaf045553cdf58681a2d1b613fccc45c58cae27b8'
ARCHIVE_KEYS = 'https://ftp-master.debian.org/keys/'
FILES = {
    'archive-key-12.asc': (ARCHIVE_KEYS + 'archive-key-12.asc',
                           'c2a9a16fde95e037bafd0fa6b7e31f41b4ff1e85851de5558f19a2a2f0e955e2'),
    'archive-key-13.asc': (ARCHIVE_KEYS + 'archive-key-13.asc',
                           '6f1d277429dd7ffedcc6f8688a7ad9a458859b1139ffa026d1eeaadcbffb0da7'),
    DEB: (SNAPSHOT + POOL + DEB, 'eea1f5f48d7e7f4fdc63a430ddbd1687b20fb5b27acb8136f7bf08f86095d492'),
    DSC: (SNAPSHOT + POOL + DSC, 'a2d93ba4338166a0e3a5bfb244bd83fa0854236511e496fb503ce416bc7b45bd'),
    ORIG: (SNAPSHOT + POOL + ORIG, '92aa6402743012e5f2c3db17def1ff5273df4f3ca7a8f8ed9f1041d392c14ce7'),
    QUILT: (SNAPSHOT + POOL + QUILT, '8084cd7fc71134f4183cf895fc53e810a145bb93390e93e72414414519be5f45'),
    'InRelease': (SNAPSHOT + 'dists/sid/InRelease', '34a50c1ce074f54df2dce368c2b1440c17be1789cf4fd147e358de130a74dc01'),
    'Packages.xz': (SNAPSHOT + 'dists/sid/main/binary-amd64/Packages.xz',
                    '6fd1874e7a18f154e5d7c6c0e5b82c57e359be765cce6ece974b500b4df1b3a9'),
    'Sources.xz': (SNAPSHOT + 'dists/sid/main/source/Sources.xz',
                   '0c6c2f6aa101d7f7b93b85656d3f3af9248b0e23e73a3e18e2c94497b4b09a3c'),
    NIX_PATCH: (NIX + NIX_PATCH, 'fe94f44ec39ae097d107dd71c664de425323d7f1a5ec7d37c882d79cabf87160'),
    'package.nix': (NIX + 'package.nix', 'f336849abe649933ac6286f0c1d13d732a46359cafc061e96f0a35ce9a42fab8'),
    'before.h': (UPSTREAM + BASE + '/' + SCHEMA, '9092172876e50b714a9051e296409db4aefde8b482a2dadc1b610d94ef2cbf72'),
    'after.h': (UPSTREAM + CHANGE + '/' + SCHEMA, '56d8da9732f6769f5356d2f6f0d706020f237bc3b3ee6739d4117e0730847048'),
}


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


def sha(data):
    return hashlib.sha256(data).hexdigest()


def regular(path):
    require(path.is_file() and not path.is_symlink() and path.stat().st_nlink == 1, 'expected plain source file')
    return path.read_bytes()


def pinned(path, expected):
    data = regular(path)
    require(sha(data) == expected, 'unexpected source digest: ' + path.name)
    return data


def run(*args, **options):
    return subprocess.run(args, check=True, capture_output=True, timeout=120, **options).stdout


def fetch(url, path, limit):
    links = ['-L', '--proto-redir', '=https', '--max-redirs', '3'] if url.startswith(SNAPSHOT) else []
    return run('curl', '-qfsS', '--proto', '=https', *links, '--max-time', '90', '--max-filesize', str(limit),
               '--output', path, '--write-out', '%{http_code}\n%header{last-modified}\n%header{content-length}\n%{size_download}', url)


def acquire(inputs):
    inputs.mkdir()
    for name, (url, digest) in FILES.items():
        require(fetch(url, inputs / name, 16 << 20).startswith(b'200\n'), 'unexpected HTTP response')
        pinned(inputs / name, digest)


def authenticate(inputs, work):
    for name, (_, digest) in FILES.items():
        pinned(inputs / name, digest)
    lock = pinned(ROOT / 'infrastructure/routing/sources.lock', LOCK).decode().splitlines()
    require([line for line in lock if 'rapidjson' in line] ==
            [f'{FILES[n][1]}  debian  {POOL}{n}' for n in (DEB, ORIG)], 'routing source lock drift')
    # Only this historical snapshot, never an assertion about current advisories.
    release = inputs / 'InRelease'
    # Ubuntu runners need the exact signing keys too. Never import into a user keyring.
    keys = work / 'archive.gpg'
    keys.write_bytes(b''.join(run('gpg', '--no-options', '--batch', '--homedir', work, '--dearmor',
                                 '--output', '-', inputs / f'archive-key-{v}.asc') for v in (12, 13)))
    status = run('gpg', '--no-options', '--batch', '--homedir', work, '--no-default-keyring',
                 '--keyring', keys, '--status-fd', '1', '--verify', release)
    require([line.split()[2] for line in status.splitlines() if line.startswith(b'[GNUPG:] VALIDSIG ')] ==
            [b'4CB50190207B4758A3F73A796ED0E7B82643E131', b'B8E5F13176D2A7A75220028078DBA3BC47EF2265'],
            'missing Debian 12/13 archive signatures')
    for index, package, names in [('binary-amd64/Packages.xz', 'rapidjson-dev', [DEB]),
                                  ('source/Sources.xz', 'rapidjson', [DSC, ORIG, QUILT])]:
        path = inputs / Path(index).name
        expected = f' {FILES[path.name][1]} {path.stat().st_size} main/{index}'
        require(expected in release.read_text().splitlines(), 'index not signed')
        with lzma.open(path, 'rt') as source:
            record, = (r.splitlines() for r in source.read().split('\n\n')
                       if r.startswith(f'Package: {package}\n'))
        require('Version: ' + VERSION in record, 'source version drift')
        for name in names:
            digest = FILES[name][1]
            if name == DEB:
                require({'Filename: ' + POOL + name, 'SHA256: ' + digest, 'Source: rapidjson',
                         'Architecture: all'} <= set(record), 'binary identity drift')
            else:
                require('Directory: ' + POOL.rstrip('/') in record and
                        f' {digest} {(inputs / name).stat().st_size} {name}' in record, 'source identity drift')


def manifest(root, expected):
    require(root.is_dir() and not root.is_symlink(), 'missing header root')
    files = {}
    for path in sorted(root.rglob('*')):
        require(not path.is_symlink(), 'linked header')
        if not path.is_dir():
            files[path.relative_to(root).as_posix()] = sha(regular(path))
    inventory = ''.join(f'{digest}  {name}\n' for name, digest in files.items()).encode()
    require(len(files) == 35 and sha(inventory) == expected, 'wrong header set')
    return files


def apply(root, patch):
    run('patch', '--batch', '--forward', '--fuzz=0', '--no-backup-if-mismatch', '-p1', input=patch, cwd=root)


def derive(inputs, out):
    # Use a private, new directory. No downloaded maintainer scripts are run.
    out.mkdir()
    with tempfile.TemporaryDirectory(dir=out) as folder:
        work = Path(folder)
        authenticate(inputs, work)
        run('dpkg-deb', '-x', inputs / DEB, work / 'deb')
        deb = work / 'deb/usr'
        original = manifest(deb / 'include', ORIGINAL)
        control = run('dpkg-deb', '-f', inputs / DEB)
        require(sha(control) == CONTROL, 'Debian control changed')
        (out / 'rapidjson-dev.control').write_bytes(control)
        (out / 'copyright').write_bytes(pinned(deb / 'share/doc/rapidjson-dev/copyright', NOTICE))
        run('tar', '--no-same-owner', '-xf', inputs / ORIG, cwd=work)
        run('tar', '--no-same-owner', '-xf', inputs / QUILT, 'debian/patches', cwd=work)
        source = work / 'rapidjson-1.1.0'
        require(not any((source / 'bin/jsonchecker').iterdir()), 'unexpected JSON_checker payload')
        patches = work / 'debian/patches'
        series = (patches / 'series').read_text().splitlines()
        for name in series:
            apply(source, regular(patches / name))
        require(manifest(source / 'include', ORIGINAL) == original, 'Debian series differs from shipped headers')
        (out / 'license.txt').write_bytes(regular(source / 'license.txt'))

        # Prove the reviewed downstream patch produces the exact upstream PR blob.
        upstream = work / 'upstream'
        (upstream / SCHEMA).parent.mkdir(parents=True)
        (upstream / SCHEMA).write_bytes(regular(inputs / 'before.h'))
        vendor = regular(inputs / NIX_PATCH)
        apply(upstream, vendor)
        require(regular(upstream / SCHEMA) == regular(inputs / 'after.h'), 'upstream delta mismatch')

        # The older Debian release needs different context. Never allow fuzz,
        # partial hunks, or a new reference based on the build being inspected.
        patch = pinned(HERE / 'rapidjson.patch', PATCH)
        edits = [line for line in vendor.splitlines() if line.startswith((b'+ ', b'- '))]
        require(len(edits) == 4 and edits == [line for line in patch.splitlines()
                                            if line.startswith((b'+ ', b'- '))], 'different edits')
        expected = pinned(deb / SCHEMA, OLD)
        for remove, insert in (edits[:2], edits[2:]):
            require(expected.count(remove[1:]) == 1, 'ambiguous source')
            expected = expected.replace(remove[1:], insert[1:])
        (deb / 'include').rename(out / 'include')
        (deb / 'share/cmake').rename(out / 'cmake')
        (out / 'rapidjson.patch').write_bytes(patch)
        apply(out, patch)
        require(pinned(out / SCHEMA, NEW) == expected, 'schema edits differ')
        candidate = manifest(out / 'include', DERIVED)
        require([n for n in original if original[n] != candidate[n]] == ['rapidjson/schema.h'], 'unrelated edit')
        proofs = {}
        for name in series:
            if name.startswith('CVE-'):
                diff = regular(patches / name)
                headers = [line.removeprefix('+++ b/include/rapidjson/') for line in diff.decode().splitlines()
                           if line.startswith('+++ b/include/rapidjson/')]
                proofs[name[:-6]] = {'headers': headers, 'debianPatchSha256': sha(diff)}
        return proofs

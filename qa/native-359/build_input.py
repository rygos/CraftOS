"""Offline #359 source gate only. No engine, disk extraction or APK authority."""
import io
import tarfile
from hashlib import sha256

from evidence import require

BASE = '3bd0c81d93b525160459276e86d1baaee0363446'
PRODUCT = 'f236d8004ac73b78b8eaf300048e75929454cf3b'
# Exact Git tar (tar.umask=0022), then canonical restricted build input.
PINS = {
    BASE: ('40e9916b51fc87114cbd0f1c3c195e5123033676a1cfb003fd33260f8bee3cff',
           'b2341b4e6848d871aa343677ec4ad810d79a735700c8958f38b14e9074f7d2e3'),
    PRODUCT: ('ecef5362f0d815f4ae887d82949e502d40a8a6cfd2b05506aa5409998fae1939',
              '4097d132b53e097ca9cde927d4097ba0b8fccb478ec14e8c9c79d415b5564a49'),
}


def selected(path):
    # App subset of test-mobile.sh context(). No launcher, SDK or licence.
    return (path in {'.metadata', 'pubspec.yaml', 'pubspec.lock', 'NOTICES', 'analysis_options.yaml',
                     'android/build.gradle.kts', 'android/settings.gradle.kts', 'android/gradle.properties',
                     'android/gradle/wrapper/gradle-wrapper.properties', 'android/app/build.gradle.kts'}
            or (path.startswith('lib/') and path.endswith('.dart'))
            or (path.startswith('android/app/src/') and path.endswith(('.kt', '.xml', '.png', '.webp'))))


def build_input(ref, raw):
    require(ref in PINS and type(raw) is bytes and sha256(raw).hexdigest() == PINS[ref][0])
    result = io.BytesIO()
    with tarfile.open(fileobj=io.BytesIO(raw), mode='r:') as src, tarfile.open(
            fileobj=result, mode='w:', format=tarfile.USTAR_FORMAT) as out:
        require(src.pax_headers.get('comment') == ref)
        for item in sorted(src, key=lambda entry: entry.name):
            if item.isdir():
                continue
            require(item.isfile() and item.name.startswith('apps/mobile/'))
            if selected(item.name.removeprefix('apps/mobile/')):
                entry = tarfile.TarInfo(item.name)
                entry.size = item.size
                entry.uid = entry.gid = 1654
                entry.mode = 0o600
                out.addfile(entry, src.extractfile(item))
    payload = result.getvalue()
    require(sha256(payload).hexdigest() == PINS[ref][1])
    return payload

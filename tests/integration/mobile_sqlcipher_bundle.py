"""Check the actual Debug bundles. Run from the unmodified apps/mobile."""
from hashlib import sha256
import gzip
import json
from pathlib import Path
import re
import subprocess
import sys
from urllib.parse import unquote, urlparse
from zipfile import ZipFile


def require(value, message):
    if not value:
        raise SystemExit(message)


def package():
    config = Path(".dart_tool/package_config.json").resolve()
    packages = json.loads(config.read_text())["packages"]
    uri = next(p["rootUri"] for p in packages if p["name"] == "sqlite3")
    return config.parent / unquote(urlparse(uri).path)


def notices(compressed):
    text = gzip.decompress(compressed)
    parts = re.split(b"(?m)^-{40,}$", Path("NOTICES").read_bytes())
    require(len(parts) == 2 and b"SQLCipher Community 4.21.0" in parts[0]
            and b"OpenSSL 4.1.1" in parts[1], "Unexpected project notices")
    parts.append((package() / "LICENSE").read_bytes())
    require(all(p.strip() and p.strip() in text for p in parts), "Missing license in NOTICES.Z")
    print("NOTICES.Z verified: SQLCipher, OpenSSL, sqlite3 MIT")


def pinned(name):
    hashes = (package() / "lib/src/hook/asset_hashes.dart").read_text()
    pin = re.search(r"'" + re.escape(name) + r"': '([a-f0-9]{64})'", hashes)
    require(pin, "Unknown sqlite3 hook artifact")
    digest = pin.group(1)
    source = Path(".dart_tool/hooks_runner/shared/sqlite3/build") / ("download-" + digest[:8])
    require(source.is_dir() and any(sha256(f.read_bytes()).hexdigest() == digest
                                    for f in source.iterdir() if f.is_file()),
            "Hook input hash mismatch or missing download: " + name)
    print("Verified pre-packaging pin:", name, digest)


def android():
    with ZipFile("build/app/outputs/flutter-apk/app-debug.apk") as apk:
        notices(apk.read("assets/flutter_assets/NOTICES.Z"))
        for abi, arch in (("armeabi-v7a", "arm"), ("arm64-v8a", "arm64"), ("x86_64", "x64")):
            lib = apk.read(f"lib/{abi}/libsqlcipher.so")
            require(lib.startswith(b"\x7fELF") and b"cipher_status" in lib, "Unexpected Android library")
            pinned(f"libsqlcipher.{arch}.android.so")
            print("Packaged SQLCipher ELF:", abi, sha256(lib).hexdigest())


def ios(target):
    app = Path("build/ios") / target / "Runner.app"
    notices((app / "Frameworks/App.framework/flutter_assets/NOTICES.Z").read_bytes())
    binary = app / "Frameworks/sqlcipher.framework/sqlcipher"
    data = binary.read_bytes()
    archs = subprocess.check_output(["lipo", "-archs", str(binary)], text=True).split()
    simulator = target == "iphonesimulator"
    require(("x86_64" if simulator else "arm64") in archs and b"cipher_status" in data,
            "Unexpected iOS framework")
    for arch in archs:
        cpu = {"x86_64": "x64", "arm64": "arm64"}[arch]
        pinned(f"libsqlcipher.{cpu}.{'ios_sim' if simulator else 'ios'}.dylib")
    print("Packaged SQLCipher framework:", target, *archs, sha256(data).hexdigest())


if __name__ == "__main__":
    target = sys.argv[1]
    if target == "android":
        android()
    elif target in ("iphoneos", "iphonesimulator"):
        ios(target)
    else:
        raise SystemExit("Unknown platform")

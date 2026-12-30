"""One isolated synthetic run against the selected existing local engine.

No registry, build service, bootstrap, production provisioning or package input.
Run from a separately reviewed clean checkout with /usr/bin/python3 -I -B.
"""
import argparse
import hashlib
import io
import json
import os
from pathlib import Path
import platform
import re
import secrets
import shlex
import shutil
import signal
import stat
import subprocess
import sys
import tarfile
import tempfile


ROOT = Path(__file__).resolve().parents[2]
PATH = "/usr/local/bin:/usr/bin:/bin"
LABEL = "org.craftos.qa.disposable"
SOURCE = "tools/installer_release.py"
# Reviewed verifier at d3102cdd9f2aa733b61555fdf050ea9661326dba.
# Launcher and pair fixture at 089cc2ce9163ced64ae059a50ded756800e4b69d.
# Updating the QA inputs requires review and a new explicit pin, never a CLI override.
PINS = {
    SOURCE: "74c8a286a915aba658c797d86a9cd1f74a3ddfc18d5e37d9ac9c9268c54435a5",
    "install.sh": "ccbe33490334a5554ca397309851788b374cbbe799698d1c7b67b10fa47bd62c",
    "tools/installer_index.py": "630bb8b9d214835e556db698221bece0231678fc6365c7ca97ef068dd8d71ca7",
    "tests/project/test_install_preflight.py": "7a584ee8345c68b2904482de8a1e26c4126128356f747d2e0724cd6c92fbad09",
    "tests/project/test_install_pair.py": "d55ac4ed2ca9e4f1e25c53f717ec89c2401ddcabd5567cfe5456ef5ce4ea1f75",
    "tests/integration/test_installer_release.py": "a2cbbb009a02bb14c6e74f9008cfdfa3900177e6360629312adf758e48e9c550",
    "tests/integration/installer_release_verification.py":
        "281cef8f885128a0bcdde1e520cb8a7f9edc498fea1095cfa32029823ba6793d",
}
PROFILES = {
    ("ubuntu", "24.04", "3.12"): "1.0.18-1ubuntu0.24.04.1",
    ("debian", "13", "3.13"): "1.0.18-1+deb13u1",
}
STOP_REQUESTED = False


def request_stop(_signal, _frame):
    # Never interrupt an engine transaction or the launcher's own cleanup.
    global STOP_REQUESTED
    STOP_REQUESTED = True


def check_active():
    require(not STOP_REQUESTED, "Native QA interrupted")


def require(condition, message):
    if not condition:
        raise SystemExit(message)


def read_file(path, owner, limit):
    require(path.is_absolute() and path.resolve(strict=True) == path, "Noncanonical QA input")
    with os.fdopen(os.open(path, os.O_RDONLY | os.O_NONBLOCK | os.O_NOFOLLOW), "rb") as stream:
        info = os.fstat(stream.fileno())
        require(stat.S_ISREG(info.st_mode) and info.st_uid == owner and not info.st_mode & 0o022
                and info.st_size <= limit, "Untrusted QA input")
        data = stream.read(limit + 1)
        require(len(data) == info.st_size, "Changed QA input")
        return data


def check_sources():
    inputs = {}
    for name, digest in PINS.items():
        data = read_file(ROOT / name, os.geteuid(), 128 << 10)
        require(hashlib.sha256(data).hexdigest() == digest, "Source differs from reviewed QA pin")
        inputs[name] = data
    return inputs[SOURCE]


def command(argv, *, env=None, payload=b"", seconds=15):
    with tempfile.TemporaryFile(dir="/tmp") as output:
        subprocess.run(argv, cwd="/", env=env or {"PATH": PATH, "LC_ALL": "C"}, input=payload,
                       stdout=output, stderr=subprocess.DEVNULL, timeout=seconds, check=True)
        require(output.tell() <= 1 << 20, "Unexpected local command output")
        output.seek(0)
        return output.read(1 << 20).decode("utf-8").strip()


def runtime_files():
    """Use only selected files listed by installed system packages. No host configuration."""
    system = platform.freedesktop_os_release()
    abi = f"{sys.version_info.major}.{sys.version_info.minor}"
    minimum = PROFILES.get((system["ID"], system["VERSION_ID"], abi))
    require(minimum is not None, "Unsupported distribution or Python ABI")
    version = command(["/usr/bin/dpkg-query", "-W", "-f=${Version}", "libsodium23:amd64"])
    command(["/usr/bin/dpkg", "--compare-versions", version, "ge", minimum])
    print(f"Local QA runtime CPython {abi}, libsodium23 {version}", flush=True)
    packages = (
        f"python{abi}-minimal", f"libpython{abi}-minimal:amd64", f"libpython{abi}-stdlib:amd64",
        "python3-cryptography", "python3-cffi-backend:amd64", "libsodium23:amd64", "libc6:amd64",
        "libffi8:amd64", "libssl3t64:amd64", "libexpat1:amd64", "libzstd1:amd64",
        "libgcc-s1:amd64", "zlib1g:amd64", "libuuid1:amd64",
    )
    records = {}
    for package in packages:
        check_active()
        for entry in command(["/usr/bin/dpkg-query", "--control-show", package, "md5sums"], seconds=5).splitlines():
            digest, name = entry.split("  ", 1)
            if name.startswith("lib/"):
                name = "usr/" + name  # Merged /usr on the supported systems.
            require(name not in records and ".." not in Path(name).parts and not name.startswith("/"),
                    "Invalid package record")
            records[name] = digest

    std = f"usr/lib/python{abi}/"
    pkg = "usr/lib/python3/dist-packages/"
    lib = "usr/lib/x86_64-linux-gnu/"
    selected = {name: name for name in records if name.endswith(".py")
                and name.startswith((std, pkg + "cryptography/"))
                and not name.startswith(std + "test/") and not name.endswith("sitecustomize.py")}
    for name in records:
        if name.endswith(".so") and name.startswith((
                std + "lib-dynload/_ctypes.", std + "lib-dynload/_hashlib.", std + "lib-dynload/_uuid.",
                pkg + "_cffi_backend.", pkg + "cryptography/hazmat/bindings/_rust.",
                pkg + "cryptography/hazmat/bindings/_openssl.")):
            selected[name] = name
    selected["usr/bin/python3"] = f"usr/bin/python{abi}"
    selected["lib64/ld-linux-x86-64.so.2"] = lib + "ld-linux-x86-64.so.2"
    for name in ("libc.so.6", "libm.so.6", "libz.so.1", "libzstd.so.1", "libexpat.so.1", "libcrypto.so.3",
                 "libssl.so.3", "libgcc_s.so.1", "libffi.so.8", "libuuid.so.1", "libsodium.so.23"):
        dest = (lib if name == "libsodium.so.23" else "lib/x86_64-linux-gnu/") + name
        selected[dest] = str(Path("/" + lib + name).resolve(strict=True)).removeprefix("/")
    require(100 <= len(selected) <= 1200, "Unexpected QA runtime footprint")
    for dest, name in sorted(selected.items()):
        require(name in records, "Missing local package record")
        data = read_file(Path("/" + name), Path("/usr").stat().st_uid, 12 << 20)
        # dpkg's local record is a corruption check. It provides no independent
        # runtime provenance and is never used to approve an installation.
        require(hashlib.md5(data, usedforsecurity=False).hexdigest() == records[name], "Runtime file mismatch")
        yield dest, data


def archive(source):
    stream = io.BytesIO()
    with tarfile.open(mode="w", fileobj=stream, format=tarfile.USTAR_FORMAT) as output:
        def add(name, content):
            require(stream.tell() + len(content) < 60 << 20, "QA archive too large")
            info = tarfile.TarInfo(name)
            info.mode = 0o555 if name.startswith(("usr/bin/", "lib64/")) else 0o444
            info.size = len(content)
            output.addfile(info, io.BytesIO(content))

        for name, data in runtime_files():
            add(name, data)
        add("opt/craftos/verify.py", source)
    print(f"QA filesystem SHA-256 {hashlib.sha256(stream.getbuffer()).hexdigest()}", flush=True)
    return stream.getvalue()


def local_engine(name, profile):
    binary = shutil.which(name, path=PATH)
    require(binary, f"Native {name} unavailable. Stopped before image or fixture creation.")
    uid = os.geteuid()
    runtime = Path(f"/run/user/{uid}")
    env = {"PATH": PATH, "HOME": os.environ["HOME"], "XDG_RUNTIME_DIR": str(runtime), "LC_ALL": "C",
           "TMPDIR": str(profile),
           "DOCKER_CONFIG": str(profile), "REGISTRY_AUTH_FILE": str(profile / "config.json")}
    (profile / "config.json").write_text("{}\n", encoding="ascii")
    if name == "podman":
        prefix = [binary, "--remote=false"]
    else:
        socket = runtime / "docker.sock"
        if socket.exists():
            require(socket.is_socket() and socket.resolve() == socket and socket.stat().st_uid == uid,
                    "Unexpected user Docker endpoint")
        else:
            standard = Path("/var/run/docker.sock")
            socket = standard.resolve(strict=True)
            require(socket.is_socket() and re.fullmatch(r"/run/([a-zA-Z0-9._-]+/)?docker\.sock", str(socket))
                    and socket.stat().st_uid == socket.parent.stat().st_uid == Path("/run").stat().st_uid
                    and not os.access(socket.parent, os.W_OK) and not os.access("/run", os.W_OK),
                    "Unexpected system Docker endpoint")
            if not standard.is_symlink():
                socket = standard  # Match install.sh when only /var/run is a link.
        prefix = [binary, "--host", "unix://" + str(socket)]

    def cli(*args, **kwargs):
        return command([*prefix, *args], env=env, **kwargs)

    if name == "podman":
        info = cli("info", "--format", "{{.Host.Security.Rootless}} {{.Host.OS}} {{.Host.Arch}} {{.Host.ServiceIsRemote}}")
        require(info == "true linux amd64 false", "Local rootless Podman on linux/amd64 required")
    else:
        version = cli("version", "--format", "{{.Server.Version}} {{.Server.Os}} {{.Server.Arch}}")
        require(version.endswith(" linux amd64") and int(version.split(".", 1)[0]) >= 28
                and "name=rootless" in json.loads(cli("info", "--format", "{{json .SecurityOptions}}")),
                "Local rootless Docker >= 28 on linux/amd64 required")
    print(f"Confirmed local rootless {name} on linux/amd64", flush=True)
    return cli, prefix


def image_id(value):
    digest = value.removeprefix("sha256:")
    require(re.fullmatch("[0-9a-f]{64}", digest), "Ambiguous test image identity")
    return digest


def owned_image(cli, token):
    result = cli("image", "ls", "--all", "--no-trunc", "--quiet", "--filter", f"label={LABEL}={token}")
    if not result:
        return None
    digest = image_id(result)
    info, = json.loads(cli("image", "inspect", digest))
    config = info["Config"]
    labels = config["Labels"]
    require(image_id(info["Id"]) == digest and labels[LABEL] == token
            and labels["org.craftos.qa.source"] == PINS[SOURCE] and not info.get("RepoTags")
            and info["Architecture"] == "amd64" and info["Os"] == "linux"
            and config["User"] == "1654:1654" and not config.get("Volumes"), "Refused ambiguous test image")
    return digest


def engine_guard(directory, name, prefix):
    # Forward the real CLI unchanged on the single preflighted endpoint.
    # Observe the actual helper exit before the normal launcher removes it.
    guard = directory / name
    command = shlex.join(prefix)
    guard.write_text(f"""#!/bin/bash
set -eu
endpoint=({shlex.join(prefix[1:])})
for expected in "${{endpoint[@]}}"; do
    [[ ${{1:-}} == "$expected" ]] || exit 96
    shift
done
if [[ ${{1:-}} == container && ${{2:-}} == start ]]; then
    [[ $# == 5 && $3 == --attach && $4 == --interactive && $5 =~ ^[a-f0-9]{{64}}$ ]] || exit 97
    proof={shlex.quote(str(directory / "observed"))}
    echo started >> "$proof"
    status=0
    {command} "$@" || status=$?
    timeout --kill-after=2s 15s {command} container inspect --format '{{{{.State.Status}}}} {{{{.State.ExitCode}}}}' "$5" </dev/null >> "$proof"
    exit "$status"
fi
exec {command} "$@"
""", encoding="utf-8")
    guard.chmod(0o700)


def observe_exit(path, expected):
    proof = Path(path) / "observed"
    if expected is None:
        require(not proof.exists(), "Unexpected container start")
        return
    require(proof.exists() and read_file(proof, os.geteuid(), 64) == f"started\nexited {expected}\n".encode(),
            "Missing or unexpected verifier exit")
    proof.unlink()


def launcher_path(profile, engine, prefix):
    # Only Bash, GNU/Linux utilities and the existing engine with its
    # helpers are visible to install.sh. No Python, SDK or OpenSSL CLI.
    directory = profile / "bin"
    directory.mkdir(mode=0o700)
    required = ("bash", "uname", "realpath", "stat", "cmp", "sha256sum", "flock", "dd", "find", "head",
                "mktemp", "timeout", "env", "mkdir", "rm", "cat")
    for name in required:
        target = shutil.which(name, path=PATH)
        require(target, "Missing launcher prerequisite")
        (directory / name).symlink_to(target)
    engine_guard(directory, engine, prefix)
    if engine == "podman":
        for name in ("newuidmap", "newgidmap", "conmon", "crun", "runc", "fuse-overlayfs", "catatonit",
                     "slirp4netns", "pasta", "netavark", "aardvark-dns"):
            target = shutil.which(name, path=PATH)
            if target:
                (directory / name).symlink_to(target)
    return str(directory)


def run_matrix(name, cli, payload, path):
    # The nonce also makes the image unique. Reconcile a missing import
    # response by this label, never a tag, a prefix or an inventory diff.
    token = secrets.token_hex(32)
    require(owned_image(cli, token) is None, "Unexpected existing test label")
    check_active()
    flags = ["--arch", "amd64", "--os", "linux", "--quiet"] if name == "podman" else ["--platform", "linux/amd64"]
    separator = "=" if name == "podman" else " "
    for key, value in (("USER", "1654:1654"), ("LABEL", f"{LABEL}={token}"),
                       ("LABEL", "org.craftos.qa.source=" + PINS[SOURCE]), ("ENV", "CRYPTOGRAPHY_OPENSSL_NO_LEGACY=1")):
        flags.extend(["--change", key + separator + value])
    digest = None
    try:
        digest = image_id(cli("image", "import", *flags, "-", payload=payload, seconds=60))
        require(owned_image(cli, token) == digest, "Imported test image mismatch")
        check_active()
        # Import the fixture only after verifying the source pins and runtime.
        sys.path.insert(0, str(ROOT / "tests/integration"))
        from installer_release_verification import NativeFixture, exercise
        case = NativeFixture()
        try:
            case.setUp()
            exercise(case, name, digest, path=path, check_active=check_active,
                     observe=lambda expected: observe_exit(path, expected))
        finally:
            require(case.doCleanups(), "Test fixture cleanup failed")
    finally:
        owned = owned_image(cli, token)
        require(digest is None or owned == digest, "Test image ownership changed. Inspect isolated QA state.")
        if owned is not None:
            cli("image", "rm", "--no-prune", owned)
            require(owned_image(cli, token) is None, "Test image cleanup failed")
    check_active()
    print("Synthetic checks and scoped cleanup completed", flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--engine", choices=("podman", "docker"), required=True)
    options = parser.parse_args()
    require(sys.flags.isolated and sys.dont_write_bytecode and sys.executable == "/usr/bin/python3"
            and os.geteuid() != 0 and sys.platform == "linux" and platform.machine() == "x86_64",
            "Use /usr/bin/python3 -I -B as an unprivileged Linux amd64 user")
    os.umask(0o077)
    for signum in (signal.SIGHUP, signal.SIGINT, signal.SIGTERM):
        signal.signal(signum, request_stop)
    with tempfile.TemporaryDirectory(dir="/tmp", prefix="craftos-offline-qa-") as directory:
        profile = Path(directory)
        cli, prefix = local_engine(options.engine, profile)
        path = launcher_path(profile, options.engine, prefix)
        run_matrix(options.engine, cli, archive(check_sources()), path)


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, KeyError, subprocess.SubprocessError):
        sys.exit("Native QA failed. Verify prerequisites and inspect only the isolated test resources.")

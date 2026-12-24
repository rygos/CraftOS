#!/usr/bin/env python3
"""CI-only same-run artifact preflight; never provisions engines or services."""
import argparse
from contextlib import contextmanager
import json
import os
from pathlib import Path
import platform
import re
import socket
import stat
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT))
from tools.installer_index import CandidateError, canonical_path, verify


class PreflightError(Exception):
    pass


def fail(message):
    raise PreflightError(message)


def clean_env(scratch):
    home = os.environ.get("HOME", "")
    path = os.environ.get("PATH", "")
    if not home or not Path(home).is_dir() or not path:
        fail("Missing local user environment.")
    return {"PATH": path, "HOME": home, "LC_ALL": "C",
            "XDG_RUNTIME_DIR": f"/run/user/{os.geteuid()}",
            "DOCKER_CONFIG": str(scratch / "docker"),
            "REGISTRY_AUTH_FILE": str(scratch / "auth.json")}


def invoke(args, env, timeout):
    try:
        return subprocess.run(args, env=env, text=True, capture_output=True, timeout=timeout, check=False)
    except (OSError, subprocess.SubprocessError, UnicodeError):
        fail("Local command unavailable or timed out.")


def read_cli(args, env):
    result = invoke(args, env, 15)
    return result.stdout.strip() if result.returncode == 0 else None


def docker_rootless(raw):
    try:
        options = json.loads(raw) if raw is not None and len(raw) <= 8192 else None
    except (ValueError, TypeError):
        options = None
    if not isinstance(options, list) or not all(isinstance(item, str) for item in options):
        fail("Docker daemon security mode could not be established.")
    return any("name=rootless" in option.split(",") for option in options)


def socket_stamp(endpoint):
    observed = endpoint.lstat()
    if not stat.S_ISSOCK(observed.st_mode):
        fail("Docker endpoint is not a local socket.")
    return (observed.st_dev, observed.st_ino, observed.st_mode, observed.st_uid, observed.st_ctime_ns)


def socket_cli(endpoint, expected, args, env):
    if socket_stamp(endpoint) != expected:
        fail("Docker socket identity changed.")
    response = read_cli(args, env)
    if socket_stamp(endpoint) != expected:
        fail("Docker socket identity changed.")
    return response


def docker_identity(env):
    # Mirror install.sh's exact fixed-local endpoint and supported-version
    # selection. Never use an inherited context, remote endpoint or credentials.
    for endpoint in (Path(f"/run/user/{os.geteuid()}/docker.sock"), Path("/var/run/docker.sock")):
        try:
            if not stat.S_ISSOCK(endpoint.lstat().st_mode):
                continue
            observed = socket_stamp(endpoint)
        except OSError:
            continue
        cli = ["docker", "--host", "unix://" + str(endpoint)]
        product = socket_cli(endpoint, observed, cli + ["--version"], env)
        if not product or not product.startswith("Docker version "):
            continue
        version = socket_cli(endpoint, observed, cli + ["version", "--format", "{{.Server.Version}}"], env)
        match = re.fullmatch(r"([0-9]{1,4})\.[0-9]{1,4}\.[0-9]{1,4}(\+[a-zA-Z0-9.-]+)?", version or "")
        if not match or int(match.group(1)) < 28:
            continue
        if socket_cli(endpoint, observed, cli + ["version", "--format", "{{.Server.Os}} {{.Server.Arch}}"], env) != "linux amd64":
            continue
        raw = socket_cli(endpoint, observed, cli + ["info", "--format", "{{json .SecurityOptions}}"], env)
        rootless = docker_rootless(raw)
        daemon_id = socket_cli(endpoint, observed, cli + ["info", "--format", "{{.ID}}"], env)
        if not daemon_id or not re.fullmatch(r"[a-zA-Z0-9:-]{1,128}", daemon_id):
            fail("Docker daemon identity could not be established.")
        return endpoint, version, rootless, observed, daemon_id
    fail("No supported existing local Docker daemon.")


def free_port():
    # A disposable loopback-only kernel allocation selects a candidate port.
    # Close before install.sh observes it; never start/listen or reserve a service.
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as sock:
        sock.bind(("127.0.0.1", 0))
        return sock.getsockname()[1]


def identity(observed):
    # Atime is intentionally excluded: reading candidate/state metadata is
    # expected. Device/inode, mode, owner and write-related timestamps are not.
    return (observed.st_dev, observed.st_ino, observed.st_mode, observed.st_uid,
            observed.st_gid, observed.st_nlink, observed.st_size,
            observed.st_mtime_ns, observed.st_ctime_ns)


def owned_private_dir(observed):
    return (stat.S_ISDIR(observed.st_mode) and observed.st_uid == os.geteuid()
            and stat.S_IMODE(observed.st_mode) == 0o700)


@contextmanager
def private_directory(path, parent_fd=None):
    observed = os.stat(path, dir_fd=parent_fd, follow_symlinks=False)
    if not owned_private_dir(observed):
        fail("Staging directory is not an owned private directory.")
    fd = os.open(path, os.O_RDONLY | os.O_DIRECTORY | os.O_NOFOLLOW, dir_fd=parent_fd)
    try:
        if identity(os.fstat(fd)) != identity(observed):
            fail("Staging directory identity changed.")
        yield fd, identity(observed)
        if (identity(os.fstat(fd)) != identity(observed)
                or identity(os.stat(path, dir_fd=parent_fd, follow_symlinks=False)) != identity(observed)):
            fail("Staging directory identity changed.")
    finally:
        os.close(fd)


def fixed_file_stamp(path, parent_fd=None):
    observed = os.stat(path, dir_fd=parent_fd, follow_symlinks=False)
    if (not stat.S_ISREG(observed.st_mode) or observed.st_uid != os.geteuid()
            or observed.st_nlink != 1 or observed.st_mode & 0o022):
        fail("Candidate file is not an owned regular unlinked file.")
    return identity(observed)


def snapshot(root, revision, index):
    # No directory traversal from discovered filenames: inspect only six
    # fixed candidate names, opening each private directory without following
    # a final symlink. The byte verifier separately checks exact member sets.
    canonical_path(str(root))
    canonical_path(str(index))
    result = []
    with private_directory(root) as (root_fd, stamp):
        result.append(stamp)
        for folder, kind, suffix in (("backend", "backend-linux-amd64", "oci.tar"),
                                     ("web", "web", "tar.gz")):
            with private_directory(folder, root_fd) as (bundle_fd, stamp):
                result.append(stamp)
                for name in (f"craftos-{kind}-{revision}.{suffix}", "BUILD-INFO.txt", "SHA256SUMS"):
                    result.append(fixed_file_stamp(name, bundle_fd))
    result.append(fixed_file_stamp(index))
    return result


def state_identity(path):
    with private_directory(path) as (fd, stamp):
        if os.listdir(fd):
            fail("State directory is not empty.")
        return stamp


def preflight(args):
    if platform.system() != "Linux" or platform.machine() != "x86_64" or os.geteuid() == 0:
        fail("Run on Linux x86_64 as non-root.")
    root, index = canonical_path(args.root), canonical_path(args.index)
    # The expected digest comes only from the caller, never from the index
    # or a sibling manifest. Verify all real candidate bytes before any engine.
    if not re.fullmatch(r"[0-9a-f]{40}", args.revision):
        fail("Expected revision must be a full lowercase commit SHA.")
    if index == root or root in index.parents:
        fail("Index must be outside the canonical candidate directory.")
    before = snapshot(root, args.revision, index)
    verify(str(root), args.revision, str(index), args.expected_index_sha256)
    if snapshot(root, args.revision, index) != before:
        fail("Candidate file identity changed during verification.")
    results = []
    with tempfile.TemporaryDirectory(prefix="craftos-installer-artifacts-") as work:
        scratch = Path(work).resolve()
        (scratch / "docker").mkdir(mode=0o700)
        (scratch / "auth.json").write_text("{}\n", encoding="ascii")
        env = clean_env(scratch)
        for engine, marker in (
            ("podman", "Lokales Rootless-Podman/amd64: geprüft."),
            ("docker", "Lokale Docker Engine >=28/amd64: geprüft."),
        ):
            state = scratch / f"state-{engine}"
            state.mkdir(mode=0o700)
            state_before = state_identity(state)
            mode = docker_identity(env) if engine == "docker" else None
            result = invoke([str(ROOT / "install.sh"), "check", "--engine", engine,
                             "--revision", args.revision, "--backend-dir", str(root / "backend"),
                             "--web-dir", str(root / "web"), "--state-dir", str(state),
                             "--https-port", str(free_port()), "--min-free-mib", str(args.min_free_mib),
                             "--index", str(index), "--expected-index-sha256", args.expected_index_sha256],
                            env, 300)
            lines = result.stdout.splitlines()
            if result.returncode or marker not in lines or (
                    "Kandidatenindex: sechs Dateien, Revision, Größen und unabhängiger Digest geprüft." not in lines
                    or "Vorprüfung bestanden – nicht installiert, kein Dienst gestartet, keine Produktionsfreigabe." not in lines):
                fail(f"Actual {engine} artifact preflight did not pass.")
            if state_identity(state) != state_before:
                fail(f"Unexpected {engine} state directory modification.")
            if mode is not None and docker_identity(env) != mode:
                fail("Docker daemon identity changed during preflight.")
            results.append("rootless Podman" if mode is None else
                           "rootless Docker" if mode[2] else "local Docker (daemon not rootless)")
        if snapshot(root, args.revision, index) != before:
            fail("Candidate file identity changed during preflight.")
        verify(str(root), args.revision, str(index), args.expected_index_sha256)
        if snapshot(root, args.revision, index) != before:
            fail("Candidate file identity changed during preflight.")
    # Print only fixed success statuses after both actual checks and cleanup.
    for result in results:
        print(f"Actual candidate preflight passed: {result}.")
    print("Both local checks passed: no application installed, started or approved.")


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--root", required=True)
    parser.add_argument("--revision", required=True)
    parser.add_argument("--index", required=True)
    parser.add_argument("--expected-index-sha256", required=True)
    parser.add_argument("--min-free-mib", type=int, required=True)
    args = parser.parse_args(argv)
    try:
        if not 1 <= args.min_free_mib <= 1048576:
            fail("Invalid requested free space.")
        preflight(args)
    except (CandidateError, PreflightError) as error:
        print(f"Installer artifact preflight: {error}", file=sys.stderr)
        return 1
    except OSError:
        print("Installer artifact preflight: local inspection failed.", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())

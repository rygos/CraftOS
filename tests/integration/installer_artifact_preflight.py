#!/usr/bin/env python3
"""CI-only same-run artifact preflight; never provisions engines or services."""
import argparse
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


def docker_identity(env):
    # Mirror install.sh's exact fixed-local endpoint and supported-version
    # selection. Never use an inherited context, remote endpoint or credentials.
    for endpoint in (Path(f"/run/user/{os.geteuid()}/docker.sock"), Path("/var/run/docker.sock")):
        try:
            if not stat.S_ISSOCK(endpoint.lstat().st_mode):
                continue
        except OSError:
            continue
        cli = ["docker", "--host", "unix://" + str(endpoint)]
        product = read_cli(cli + ["--version"], env)
        if not product or not product.startswith("Docker version "):
            continue
        version = read_cli(cli + ["version", "--format", "{{.Server.Version}}"], env)
        match = re.fullmatch(r"([0-9]{1,4})\.[0-9]{1,4}\.[0-9]{1,4}(\+[a-zA-Z0-9.-]+)?", version or "")
        if not match or int(match.group(1)) < 28:
            continue
        if read_cli(cli + ["version", "--format", "{{.Server.Os}} {{.Server.Arch}}"], env) != "linux amd64":
            continue
        raw = read_cli(cli + ["info", "--format", "{{json .SecurityOptions}}"], env)
        rootless = docker_rootless(raw)
        return endpoint, version, rootless
    fail("No supported existing local Docker daemon.")


def free_port():
    # A disposable loopback-only kernel allocation selects a candidate port.
    # Close before install.sh observes it; never start/listen or reserve a service.
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as sock:
        sock.bind(("127.0.0.1", 0))
        return sock.getsockname()[1]


def snapshot(root, index):
    # Fixed paths only: verify() has already enforced exact bundle contents.
    files = [root, root / "backend", root / "web", index]
    for folder in (root / "backend", root / "web"):
        files.extend(sorted(folder.iterdir()))
    result = []
    for path in files:
        observed = path.lstat()
        result.append((str(path), observed.st_dev, observed.st_ino, observed.st_mode,
                       observed.st_nlink, observed.st_size, observed.st_mtime_ns, observed.st_ctime_ns))
    return result


def preflight(args):
    if platform.system() != "Linux" or platform.machine() != "x86_64" or os.geteuid() == 0:
        fail("Run on Linux x86_64 as non-root.")
    root, index = canonical_path(args.root), canonical_path(args.index)
    # The expected digest comes only from the caller, never from the index
    # or a sibling manifest. Verify all real candidate bytes before any engine.
    verify(str(root), args.revision, str(index), args.expected_index_sha256)
    if index == root or root in index.parents:
        fail("Index must be outside the canonical candidate directory.")
    before = snapshot(root, index)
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
            if list(state.iterdir()) or stat.S_IMODE(state.stat().st_mode) != 0o700:
                fail(f"Unexpected {engine} state directory modification.")
            if mode is not None and docker_identity(env) != mode:
                fail("Docker daemon identity changed during preflight.")
            results.append("rootless Podman" if mode is None else
                           "rootless Docker" if mode[2] else "local Docker (daemon not rootless)")
        verify(str(root), args.revision, str(index), args.expected_index_sha256)
        if snapshot(root, index) != before:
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

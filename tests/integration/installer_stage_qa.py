"""Disposable QA: inert bytes and genuine read-only local engine observations."""
import hashlib
import os
from pathlib import Path
import re
import shutil
import sys
import tempfile

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
from installer_artifact_preflight import (
    ROOT, PreflightError, clean_env, docker_identity, free_port, invoke, read_cli, snapshot,
)
from tools.installer_index import CandidateError, make_index, verify

# Fixed synthetic revision and independently precomputed digest. No image
# or archive is acquired, extracted, loaded or executed by this run.
REV = "a" * 40
PIN = "711a130072ca42c9db48da631277427893eabdecdac974edc64a01d3ff6c5891"
TOOLS = ("bash", "uname", "realpath", "stat", "cmp", "sha256sum", "flock")


def require(ok, phase):
    if not ok:
        raise PreflightError(phase)


def fixture(root, index):
    root.mkdir()
    for name, kind, suffix, mib in (("backend", "backend-linux-amd64", "oci.tar", 8),
                                    ("web", "web", "tar.gz", 1)):
        target = root / name
        target.mkdir()
        filename = f"craftos-{kind}-{REV}.{suffix}"
        payload = b"INERT-411\n" + bytes(mib << 20)
        info = f"version={REV}\ncommit={REV}\nartifact={filename}\n".encode("ascii")
        (target / filename).write_bytes(payload)
        (target / "BUILD-INFO.txt").write_bytes(info)
        (target / "SHA256SUMS").write_text(
            f"{hashlib.sha256(payload).hexdigest()}  {filename}\n"
            f"{hashlib.sha256(info).hexdigest()}  BUILD-INFO.txt\n", encoding="ascii")
    index.write_bytes(make_index(str(root), REV))
    verify(str(root), REV, str(index), PIN)


def check(engine, uid, scratch, env):
    if engine == "docker":
        mode = docker_identity(env)
        version = mode[1]
        description = "rootless Docker" if mode[2] else "local Docker (daemon not rootless)"
        marker = "Lokale Docker Engine >=28/amd64: geprüft."
    else:
        version = read_cli(["podman", "--remote=false", "--version"], env) or ""
        require(version.startswith("podman version "), "Podman identification")
        version = version.removeprefix("podman version ")
        description = "local rootless Podman"
        marker = "Lokales Rootless-Podman/amd64: geprüft."
    require(re.fullmatch(r"[0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4}([+.-][a-zA-Z0-9.-]{1,48})?", version),
            "bounded engine version")
    expected = ["--engine", engine, "--revision", REV, "--installation", uid,
                "--https-port", str(free_port()), "--expected-index-sha256", PIN]
    isolated = scratch / ("copy-" + engine)
    with tempfile.TemporaryDirectory(dir=scratch, prefix="input-") as tmp:
        source = Path(tmp)
        root, index, state = source / "input", source / "candidate.index", source / "state"
        state.mkdir()
        fixture(root, index)
        before = snapshot(root, REV, index)
        args = [str(ROOT / "install.sh"), "stage", *expected, "--state-dir", str(state),
                "--backend-dir", str(root / "backend"), "--web-dir", str(root / "web"),
                "--index", str(index), "--min-free-mib", "64"]
        result = invoke(args, env, 90)
        require(not result.returncode and marker in result.stdout.splitlines()
                and "Private Kandidatenkopie abgelegt und geprüft." in result.stdout, "stage")
        require(snapshot(root, REV, index) == before, "source identity")
        verify(str(root), REV, str(index), PIN)
        require(invoke(args, env, 20).returncode == 1, "existing state refusal")
        shutil.copytree(state, isolated)
    require(not source.exists(), "source cleanup")
    # The standalone shell entry gets only seven Linux tools. No HOME,
    # credentials, repository source path, engine or SDK in the CLI PATH.
    cli = [str(scratch / "install.sh"), "verify-stage", *expected, "--state-dir", str(isolated)]
    minimal = {"PATH": str(scratch / "tools")}
    for _ in range(2):
        result = invoke(cli, minimal, 30)
        require(not result.returncode and "Keine Engine- oder Portprüfung." in result.stdout,
                "verification on transferred copy")
    with (isolated / "candidate" / "web" / f"craftos-web-{REV}.tar.gz").open("r+b") as stream:
        stream.seek(-1, os.SEEK_END)
        stream.write(b"x")
    result = invoke(cli, minimal, 30)
    require(result.returncode == 1 and "Prüfsumme oder exaktes Manifest" in result.stderr, "changed bytes")
    if engine == "docker":
        require(mode == docker_identity(env), "Docker identity")
    return f"PASS {description} {version}: inert stage, no replacement, transferred copy twice, changed bytes refused"


def main():
    os.umask(0o077)
    parent = Path(os.environ["RUNNER_TEMP"])
    require(os.geteuid() != 0 and parent.is_absolute() and parent.resolve(strict=True) == parent
            and parent.is_dir() and parent.stat().st_uid == os.geteuid(), "private runner")
    results = []
    with tempfile.TemporaryDirectory(dir=parent, prefix="installer-411-") as tmp:
        scratch = Path(tmp)
        (scratch / "docker").mkdir()
        (scratch / "auth.json").write_text("{}\n", encoding="ascii")
        (scratch / "tools").mkdir()
        shutil.copy2(ROOT / "install.sh", scratch / "install.sh")
        env = clean_env(scratch)
        env["PATH"] = "/usr/local/bin:/usr/bin:/bin"
        for name in TOOLS:
            binary = shutil.which(name, path=env["PATH"])
            require(binary, "Linux tool")
            (scratch / "tools" / name).symlink_to(binary)
        for engine, uid in (("podman", "4ffcbc6b-6fb0-4022-ae21-3816d4b71698"),
                            ("docker", "a21112cb-40dd-4627-8714-0500970dc18b")):
            print(f"Inspect {engine} locally and stage synthetic bytes only", flush=True)
            results.append(check(engine, uid, scratch, env))
    require(not scratch.exists(), "private cleanup")
    for result in results:
        print(result)
    print("PASS scoped private cleanup. No images loaded or services started. No installation approval.")


if __name__ == "__main__":
    try:
        main()
    except (PreflightError, CandidateError) as error:
        sys.exit(f"Stage QA stopped: {error}")
    except Exception:
        sys.exit("Stage QA stopped: unexpected local fixture condition")

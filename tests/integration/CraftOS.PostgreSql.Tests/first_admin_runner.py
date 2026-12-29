"""Preflight for one explicit QA method, on the repository runner only."""
import hashlib
import http.client
import json
import os
from pathlib import Path
import re
import socket
import stat
import struct


def require(ok):
    if not ok:
        raise RuntimeError("Private runner attestation failed")


def parent(pid):
    return int(Path(f"/proc/{pid}/stat").read_text().rsplit(")", 1)[1].split()[1])


def args(pid):
    return Path(f"/proc/{pid}/cmdline").read_bytes().decode().rstrip("\0").split("\0")


def verify():
    uid = os.getuid()
    require(uid == os.geteuid() != 0)
    work = Path(os.environ["TMPDIR"])
    require(work.is_absolute() and work.resolve(strict=True) == work and
            re.fullmatch(r"craftos-pg\.[A-Za-z0-9]{8}", work.name))
    require(all(os.environ[k] == str(work) for k in ("TMPDIR", "HOME", "DOCKER_CONFIG", "DOTNET_CLI_HOME")))
    path = work / "podman.sock"
    endpoint = "unix://" + str(path)
    require(os.environ["DOCKER_HOST"] == endpoint and os.environ["TESTCONTAINERS_RYUK_DISABLED"] == "true")
    graph, run = work / "data/containers/storage", work / "run/s"
    for directory in (work, graph, run):
        status = directory.lstat()
        require(directory.resolve(strict=True) == directory and stat.S_ISDIR(status.st_mode)
                and status.st_uid == uid and not status.st_mode & 0o022)
    require(stat.S_IMODE(work.stat().st_mode) == 0o700)
    node = path.lstat()
    require(stat.S_ISSOCK(node.st_mode) and node.st_uid == uid and node.st_nlink == 1
            and stat.S_IMODE(node.st_mode) in (0o600, 0o700))

    runner = "tests/integration/CraftOS.PostgreSql.Tests/run-podman.sh"
    method = "CraftOS.PostgreSql.Tests.ReferenceMigrationTests.FirstAdminOwnedPostgres"
    require(hashlib.sha256(Path(runner).read_bytes()).hexdigest() ==
            "5e54745d08abbfadcf3fbcd18e73aac0f2a50c4c7ff1221fe543fd2eb941ad76")
    pid = os.getppid()
    for _ in range(16):
        require(pid > 1 and Path(f"/proc/{pid}").stat().st_uid == uid)
        if Path(f"/proc/{pid}/comm").read_text().strip() == "bash":
            break
        pid = parent(pid)
    else:
        raise RuntimeError("Runner missing")
    require(Path(f"/proc/{pid}/exe").samefile("/usr/bin/bash")
            and Path(f"/proc/{pid}/cwd").samefile(Path.cwd())
            and Path(f"/proc/{pid}/fd/255").samefile(runner)
            and args(pid)[1:] == [runner, "--", "--filter-method", method, "--explicit", "only", "--fail-skips", "on"])

    with socket.socket(socket.AF_UNIX) as client:
        client.settimeout(3)
        client.connect(str(path))
        peer, owner, _ = struct.unpack("3i", client.getsockopt(socket.SOL_SOCKET, socket.SO_PEERCRED, 12))
        require(owner == uid and parent(peer) == pid and Path(f"/proc/{peer}/comm").read_text().strip() == "podman")
        require(args(peer)[1:] == ["--remote=false", "--root", str(graph), "--runroot", str(run),
                "--tmpdir", str(work / "p"), "--cgroup-manager=cgroupfs", "system", "service", "--time=0", endpoint])
        client.sendall(b"GET /v4.0.0/libpod/info HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n")
        with http.client.HTTPResponse(client) as response:
            response.begin()
            require(response.status == 200)
            info = json.loads(response.read(1048576))
        require(info["host"]["security"]["rootless"] is True and info["store"]["graphRoot"] == str(graph)
                and info["store"]["runRoot"] == str(run) and path.lstat().st_ino == node.st_ino)


if __name__ == "__main__":
    try:
        verify()
    except Exception:
        raise SystemExit("Private Podman runner required")

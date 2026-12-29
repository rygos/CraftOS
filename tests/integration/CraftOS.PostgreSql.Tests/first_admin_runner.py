"""Preflight for one explicit QA method, on the repository runner only."""
from collections import namedtuple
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
    return Path(f"/proc/{pid}/cmdline").read_bytes().decode().removesuffix("\0").split("\0")


Process = namedtuple("Process", "pid ppid group session start uids exe argv user mnt pidns net mapping")


def process(pid):
    require(pid > 1)
    root = Path(f"/proc/{pid}")
    fields = (root / "stat").read_text().rsplit(")", 1)[1].split()
    require(fields[0] not in ("Z", "X"))
    uids = next(line.split()[1:] for line in (root / "status").read_text().splitlines() if line.startswith("Uid:"))
    exe = os.readlink(root / "exe")
    require(exe in ("/usr/bin/bash", "/usr/bin/podman") and (root / "exe").samefile(exe))
    require((root / "comm").read_text().strip() == Path(exe).name)
    ns = tuple(os.readlink(root / "ns" / name) for name in ("user", "mnt", "pid", "net"))
    mapping = tuple(map(int, (root / "uid_map").read_text().splitlines()[0].split()))
    return Process(pid, *map(int, fields[1:4]), int(fields[19]), tuple(map(int, uids)), exe, args(pid), *ns, mapping)


def chain(runner, peer, uid, command):
    # Podman v4.9.3 pkg/rootless/rootless_linux.c: direct shortcut or exactly
    # one fork/clone + execvp. The original setsid leader waits for that child.
    runner_pid = runner.pid
    require(process(runner_pid) == runner)
    require(runner.exe == "/usr/bin/bash" and runner.uids == (uid,) * 4)
    service = process(peer)
    leader_pid = peer if service.ppid == runner_pid else service.ppid
    require(service.session == service.group == leader_pid and peer != runner_pid)
    leader = service if leader_pid == peer else process(leader_pid)
    require(leader.ppid == runner_pid and runner.start <= leader.start <= service.start
            and runner.session != leader_pid and runner.group != leader_pid)
    for p in (leader, service):
        require(p.exe == "/usr/bin/podman" and p.argv == command and p.uids == runner.uids
                and p.group == p.session == leader_pid and p.pidns == runner.pidns and p.net == runner.net)
    require(service.user != runner.user and service.mnt != runner.mnt and service.mapping == (0, uid, 1))
    if leader_pid != peer:
        require(leader.user == runner.user and leader.mnt == runner.mnt and leader.mapping == runner.mapping)
    return runner, leader, service


def socket_stamp(path, uid):
    node = path.lstat()
    require(stat.S_ISSOCK(node.st_mode) and node.st_uid == uid and node.st_nlink == 1
            and stat.S_IMODE(node.st_mode) in (0o600, 0o700))
    return node.st_dev, node.st_ino, node.st_ctime_ns, node.st_mode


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
    node = socket_stamp(path, uid)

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
    shell = process(pid)
    require(Path(f"/proc/{pid}/exe").samefile("/usr/bin/bash")
            and Path(f"/proc/{pid}/cwd").samefile(Path.cwd())
            and Path(f"/proc/{pid}/fd/255").samefile(runner)
            and shell.argv[1:] == [runner, "--", "--filter-method", method, "--explicit", "only", "--fail-skips", "on"])

    attest_service(shell, uid, path, node, graph, run, endpoint)


def attest_service(shell, uid, path, node, graph, run, endpoint):
    command = ["podman", "--remote=false", "--root", str(graph), "--runroot", str(run),
               "--tmpdir", str(path.parent / "p"), "--cgroup-manager=cgroupfs", "system", "service", "--time=0", endpoint]
    require(socket_stamp(path, uid) == node)
    with socket.socket(socket.AF_UNIX) as client:
        client.settimeout(3)
        client.connect(str(path))
        peer, owner, _ = struct.unpack("3i", client.getsockopt(socket.SOL_SOCKET, socket.SO_PEERCRED, 12))
        require(owner == uid and socket_stamp(path, uid) == node)
        before = chain(shell, peer, uid, command)
        client.sendall(b"GET /v4.0.0/libpod/info HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n")
        with http.client.HTTPResponse(client) as response:
            response.begin()
            require(response.status == 200)
            info = json.loads(response.read(1048576))
        require(info["host"]["security"]["rootless"] is True and info["store"]["graphRoot"] == str(graph)
                and info["store"]["runRoot"] == str(run) and socket_stamp(path, uid) == node)
        require(chain(shell, peer, uid, command) == before)


if __name__ == "__main__":
    try:
        verify()
    except Exception:
        raise SystemExit("Private Podman runner required")

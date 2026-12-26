"""Disposable hosted runner only. No registry/network actions from either test process."""
import os
from pathlib import Path
import re
import secrets
import selectors
import signal
import subprocess as sp
import sys
import time
from contextlib import contextmanager

engine, location, peer_id, client_id = sys.argv[1:]
assert __debug__ and engine in {"docker", "podman"} and os.getuid() != 0
assert all(re.fullmatch(r"(sha256:)?[0-9a-f]{64}", image) for image in (peer_id, client_id))
assert os.environ["GITHUB_ACTIONS"] == "true" and os.environ["RUNNER_ENVIRONMENT"] == "github-hosted"
base = Path(location).resolve(strict=True)
cli = (["docker", "--host", "unix:///var/run/docker.sock"] if engine == "docker"
       else ["podman", "--remote=false"])
run = "regional-" + secrets.token_hex(12)
label = "org.craftos.regional"
volume = run + "-ipc"
server = run + "-peer"
client = run + "-client"
common = ["--rm", "-i", "--pull=never", "--label", label + "=" + run, "--network=none",
          "--ipc=private", "--read-only", "--cap-drop=ALL", "--security-opt=no-new-privileges",
          "--memory=384m", "--cpus=1", "--pids-limit=64"]
if engine == "podman":
    common += ["--read-only-tmpfs=false"]


def call(*args):
    return sp.check_output([*cli, *args], text=True, timeout=15).strip()


def host_pin(name, uid, local_pid):
    """Use only the host PID reported by the local engine for our labelled process."""
    assert call("inspect", "--format", '{{index .Config.Labels "' + label + '"}}', name) == run
    pid = int(call("inspect", "--format", "{{.State.Pid}}", name))
    assert pid > 1
    proc = Path(f"/proc/{pid}")
    fields = dict(line.split(":", 1) for line in (proc / "status").read_text().splitlines() if ":" in line)
    assert list(map(int, fields["NSpid"].split())) == [pid, local_pid]
    assert fields["NoNewPrivs"].strip() == "1"
    assert all(int(fields[k], 16) == 0 for k in ("CapInh", "CapPrm", "CapEff", "CapAmb", "CapBnd"))

    def mapped(kind, inside):
        rows = (proc / (kind.lower() + "_map")).read_text().splitlines()
        entries = [tuple(map(int, row.split())) for row in rows]
        (outer,) = [b + inside - a for a, b, n in entries if a <= inside < a + n]
        assert outer not in {0, 65534, 4294967295}
        assert (inside != outer) == (engine == "podman")
        assert list(map(int, fields[kind].split())) == [outer] * 4
        print(kind, inside, "mapped", outer, "local PID", local_pid, flush=True)
        return outer

    mapped("Uid", uid)
    gid = mapped("Gid", 32493)
    assert set(map(int, fields["Groups"].split())) <= {gid}
    return int((proc / "stat").read_text().rsplit(")", 1)[1].split()[19])


def remove_owned(name):
    ids = call("ps", "-aq", "--filter", f"label={label}={run}", "--filter", f"name={name}")
    if ids:
        assert call("inspect", "--format", '{{index .Config.Labels "' + label + '"}}', name) == run
        call("rm", "-f", name)


@contextmanager
def process(name, options):
    with sp.Popen([*cli, "run", *common, "--name", name, *options],
                  stdin=sp.PIPE, stdout=sp.PIPE, bufsize=0) as proc:
        try:
            yield proc
            assert proc.wait(timeout=12) == 0
        finally:
            if proc.poll() is None:
                try:
                    remove_owned(name)
                finally:
                    proc.terminate()
                    try:
                        proc.wait(timeout=4)
                    except sp.TimeoutExpired:
                        proc.kill()


def send(proc, word):
    data = (word + "\n").encode()
    assert proc.stdin.write(data) == len(data)


def read(proc, expected=None):
    end = time.monotonic() + 12
    data = bytearray()
    with selectors.DefaultSelector() as selector:
        selector.register(proc.stdout, selectors.EVENT_READ)
        while len(data) <= 192:
            if not selector.select(max(0, end - time.monotonic())):
                raise TimeoutError("timeout at " + str(expected))
            char = proc.stdout.read(1)
            if not char:
                raise EOFError("early stop at " + str(expected))
            if char == b"\n":
                value = data.decode("ascii")
                if expected is not None:
                    assert value == expected, expected
                print(value, flush=True)
                return value
            data += char
    raise ValueError("unexpected output size")


def session(first, previous=None):
    with process(server, ["--user=32492:32493", "--mount", f"type=volume,src={volume},dst=/tmp",
                          "--mount", f"type=bind,src={base}/peer,dst=/qa,ro",
                          "--entrypoint=/usr/local/bin/python3.12", peer_id,
                          "-IBu", "/qa/server.py", "first" if first else "restart"]) as peer:
        ready, *nodes = read(peer).split()
        assert ready == "ready" and len(set(nodes)) == len(nodes) == 3
        assert all(re.fullmatch(r"\d+:\d+:\d+", node) for node in nodes)
        start = host_pin(server, 32492, 1)
        assert start > 0

        def probe(mode, epoch, pin=start):
            join = [] if mode == "isolated" else ["--pid=container:" + server]
            with process(client, ["--user=32491:32493", *join,
                         "--mount", f"type=volume,src={volume},dst=/tmp,ro,volume-nocopy",
                         "--mount", f"type=bind,src={base}/probe,dst=/qa,ro",
                         "--tmpfs=/scratch:rw,noexec,nosuid,nodev,size=16m,mode=1777",
                         "-e", "DOTNET_EnableDiagnostics=0", "-e", "TMPDIR=/scratch", "-e", "HOME=/scratch",
                         "--entrypoint=dotnet", client_id, "/qa/Probe.dll", mode, str(pin), epoch, *nodes]) as app:
                prefix, number = read(app).split()
                assert prefix == "started" and int(number) >= 1
                host_pin(client, 32491, int(number))
                send(app, "begin")
                if mode == "fence":
                    read(app, "locked")
                    send(peer, "test")
                    read(peer, "blocked")
                    send(app, "release")
                    read(app, "released")
                    send(peer, "advance")
                    read(peer, "exclusive")
                    send(app, "exclusive")
                positive = mode in {"matrix", "fresh"}
                entries = 3 if positive or mode == "switch" else 1
                read(app, f"result {mode} {number} {int(positive)} {entries}")
                if entries == 3:
                    read(peer, f"sent {number} {epoch} {int(mode == 'switch')}")
                if mode == "fence":
                    send(peer, "commit")
                    read(peer, "advanced")

        if first:
            probe("isolated", "b")
            probe("fence", "b")
            probe("matrix", "c")
            probe("switch", "c")
        else:
            old_start, old = previous
            assert start != old_start and nodes[:2] == old[:2] and nodes[2] != old[2]
            probe("old-start", "e", old_start)
            probe("old-instance", "d")
            probe("fresh", "e")
        send(peer, "stop")
        read(peer, "stopped " + " ".join(nodes))
        return start, nodes


def interrupted(*_):
    raise InterruptedError("bounded QA stopped")


if __name__ == "__main__":
    signal.signal(signal.SIGTERM, interrupted)
    try:
        assert call("volume", "create", "--label", label + "=" + run, volume) == volume
        first = session(True)
        session(False, first)
    finally:
        for name in (client, server):
            remove_owned(name)
        assert not call("ps", "-aq", "--filter", f"label={label}={run}")
        assert call("volume", "inspect", "--format", '{{index .Labels "' + label + '"}}', volume) == run
        call("volume", "rm", volume)
        assert not call("volume", "ls", "-q", "--filter", f"label={label}={run}")
        print("Scoped cleanup verified", flush=True)
    print(engine, "private IPC checks passed")

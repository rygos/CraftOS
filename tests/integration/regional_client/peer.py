"""One unprivileged synthetic Linux server. Run only in an isolated QA namespace."""
import contextlib
import os
from pathlib import Path
import socket
import struct
import subprocess
import sys
from tempfile import TemporaryDirectory
from threading import Event
import time
from unittest.mock import patch

from tools import routing_ipc as wire
from tools.routing_activation import Activation, _generation_write
from tests.project.test_routing_ipc import SyntheticRuntime, HANDLE


def start(pid):
    return Path(f"/proc/{pid}/stat").read_text().rsplit(")", 1)[1].split()[19]


def run(mode):
    assert os.getuid() == os.geteuid() == 32492 and os.getgid() == os.getegid() == 32493
    with TemporaryDirectory(dir="/tmp", prefix="craftos-regional-") as name, contextlib.ExitStack() as scope:
        folder = Path(name)
        folder.chmod(0o750)
        marker = folder / "generation"
        marker.touch()
        marker.chmod(0o640)
        pid = os.getpid()
        if mode == "peer":
            # Intentionally pin a different live process with the same dedicated IDs.
            other = scope.enter_context(subprocess.Popen(["/bin/cat"], stdin=subprocess.PIPE,
                                                         stdout=subprocess.DEVNULL))
            pid = other.pid
            marker.write_text(f"{pid}\n{start(pid)}\n{HANDLE.profile}\n{HANDLE.revision}\n{HANDLE.instance}\n")
        else:
            with _generation_write(folder) as publish:
                publish(HANDLE)
        listener = scope.enter_context(socket.socket(socket.AF_UNIX, socket.SOCK_STREAM))
        path = folder / "region.sock"
        listener.bind(str(path))
        path.chmod(0o620)
        listener.setsockopt(socket.SOL_SOCKET, socket.SO_PASSCRED, 1)
        listener.listen(1)
        listener.settimeout(8)
        if mode == "path":
            (folder / "alias").symlink_to(folder)
            folder = folder / "alias"
        print(folder, pid, start(pid), flush=True)
        if mode in ("path", "denied"):
            # Parent closes stdin only after the client has finished.
            assert sys.stdin.readline().strip() == "done"
            listener.setblocking(False)
            try:
                listener.accept()
            except BlockingIOError:
                return
            raise AssertionError("Unexpected connection")
        server, _ = listener.accept()
        with server:
            server.settimeout(5)
            if mode == "peer":
                assert server.recv(1) == b""
                print("different process rejected before payload", flush=True)
                return
            runtime = SyntheticRuntime()
            original = wire._write
            written = []

            def transmit(sock, raw, end, cancelled):
                written.append(True)
                if mode == "switch":
                    # Trigger after serve_connected checked status, before it writes the old reply.
                    replacement = Activation(HANDLE.profile, HANDLE.revision, "d" * 32)
                    with _generation_write(folder) as publish:
                        runtime.current = replacement
                        publish(replacement)
                    print("generation changed after final server comparison", flush=True)
                if mode == "rights":
                    with open("/dev/zero", "rb") as null:
                        sock.sendmsg([raw], [(socket.SOL_SOCKET, socket.SCM_RIGHTS, struct.pack("=i", null.fileno()))])
                elif mode == "inherited":
                    # A synthetic child writes on the inherited stream instead of the pinned parent.
                    sock.sendall(raw[:4])
                    child = os.fork()
                    if child == 0:
                        sock.sendall(raw[4:])
                        os._exit(0)
                    assert os.waitpid(child, 0)[1] == 0
                elif mode == "partial":
                    sock.sendall(raw[:-1])
                elif mode == "split":
                    for i in range(0, len(raw), 9):
                        original(sock, raw[i:i + 9], end, cancelled)
                        time.sleep(.002)
                elif mode == "deadline":
                    for byte in raw:
                        original(sock, bytes([byte]), end, cancelled)
                        time.sleep(.075)
                else:
                    original(sock, raw, end, cancelled)

            with patch.object(wire, "_write", transmit):
                wire.serve_connected(server, runtime, Event(), wire.RegionalPeer(32491, 32493))
            assert len(written) == 1 and len(runtime.calls) == 1
            # Keep the independently pinned process and directory alive through final apply.
            assert sys.stdin.readline().strip() == "done"


if __name__ == "__main__":
    run(sys.argv[1])

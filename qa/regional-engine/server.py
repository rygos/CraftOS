"""PID 1 in the synthetic server. Only its paired client may share this PID namespace."""
import fcntl
import os
from pathlib import Path
import socket
import stat
import struct
import sys
import threading
from unittest.mock import patch

sys.path.insert(0, "/qa")
from tools import routing_ipc as wire
from tools.routing_activation import Activation, _generation_write
from tests.project.test_routing_ipc import SyntheticRuntime, HANDLE

root = Path("/tmp/region")
marker = root / "generation"
path = root / "region.sock"


def generation(letter):
    return Activation(HANDLE.profile, HANDLE.revision, letter * 32)


def signal(line):
    print(line, flush=True)


def identity():
    result = []
    for item, mode in [(root, stat.S_IFDIR | 0o750), (marker, stat.S_IFREG | 0o640),
                       (path, stat.S_IFSOCK | 0o620)]:
        meta = item.lstat()
        assert (meta.st_uid, meta.st_gid, meta.st_mode) == (32492, 32493, mode)
        assert item == root or meta.st_nlink == 1
        result.append(f"{os.major(meta.st_dev)}:{os.minor(meta.st_dev)}:{meta.st_ino}")
    return " ".join(result)


def serve(listener, epoch, switch):
    conn, _ = listener.accept()
    runtime = SyntheticRuntime()
    runtime.current = generation(epoch)
    pid, uid, gid = struct.unpack("=iII", conn.getsockopt(socket.SOL_SOCKET, socket.SO_PEERCRED, 12))
    assert pid > 1 and (uid, gid) == (32491, 32493)
    assert Path(f"/proc/{pid}/status").read_text().startswith("Name:")
    original = wire._write
    sent = []

    def write(sock, data, deadline, cancel):
        if switch:
            # The production receiver just checked status. Deliver the old wire bytes.
            with _generation_write(root) as publish:
                runtime.current = generation("d")
                publish(runtime.current)
        original(sock, data, deadline, cancel)
        sent.append(True)

    with patch.object(wire, "_write", write):
        wire.serve_connected(conn, runtime, threading.Event(), wire.RegionalPeer(32491, 32493))
    assert sent == [True] and len(runtime.calls) == 1 and runtime.calls[0][0] == "matrix"
    signal(f"sent {pid} {epoch} {int(switch)}")


def main():
    assert os.getpid() == 1 and os.getresuid() == (32492,) * 3 and os.getresgid() == (32493,) * 3
    assert {name for _, name in socket.if_nameindex()} == {"lo"}
    first = sys.argv[1] == "first"
    old = root / "retired.sock"
    if first:
        root.mkdir(mode=0o750)
        root.chmod(0o750)
        marker.touch(exist_ok=False)
        marker.chmod(0o640)
    else:
        identity()
        assert marker.read_bytes() == b"" and not old.exists()
        path.rename(old)  # Only between stopped and fresh listeners, never during service.
    with socket.socket(socket.AF_UNIX, socket.SOCK_STREAM) as listener:
        listener.setsockopt(socket.SOL_SOCKET, socket.SO_PASSCRED, 1)
        listener.bind(str(path))
        path.chmod(0o620)
        if not first:
            assert not old.samefile(path)
            old.unlink()
        listener.listen(1)
        listener.settimeout(60)
        fixed = identity()
        with _generation_write(root) as publish:
            publish(generation("b" if first else "e"))
        signal("ready " + fixed)
        if first:
            assert input() == "test"
            with marker.open("r+b") as writer:
                try:
                    fcntl.flock(writer, fcntl.LOCK_EX | fcntl.LOCK_NB)
                except BlockingIOError:
                    signal("blocked")
                else:
                    raise AssertionError("reader did not exclude writer")
            assert input() == "advance"
            with _generation_write(root) as publish:
                assert marker.read_bytes() == b""
                signal("exclusive")
                assert input() == "commit"
                publish(generation("c"))
            signal("advanced")
            serve(listener, "c", False)
            serve(listener, "c", True)
        else:
            serve(listener, "e", False)
        assert input() == "stop"
        assert fixed == identity()
        with _generation_write(root):
            pass
        assert not marker.read_bytes()
        listener.setblocking(False)
        try:
            listener.accept()
        except BlockingIOError:
            signal("stopped " + identity())
            return
        raise AssertionError("unexpected request")


if __name__ == "__main__":
    assert __debug__
    main()

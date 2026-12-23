"""QA-only cap-free viewer prototype with one prebound TCP listener.

No network socket creation is permitted after seccomp is loaded. The proxy
uses an existing listener and a fixed private Unix socket target.
"""
import ctypes
import errno
import os
import socket
import stat
import importlib.metadata

import seccomp


def close_inherited():
    for fd in (0, 1, 2):
        if stat.S_ISSOCK(os.fstat(fd).st_mode):
            raise RuntimeError("unexpected inherited stdio socket")
    for item in os.listdir("/proc/self/fd"):
        fd = int(item)
        if fd > 2:
            try:
                os.close(fd)
            except OSError as exc:
                if exc.errno != errno.EBADF:
                    raise


def landlock_tcp():
    libc = ctypes.CDLL(None, use_errno=True)
    libc.syscall.restype = ctypes.c_long
    abi = libc.syscall(444, ctypes.c_void_p(), ctypes.c_size_t(0), 1)
    if abi < 4:
        raise RuntimeError(f"Landlock ABI >=4 unavailable (result={abi}, errno={ctypes.get_errno()})")
    # struct landlock_ruleset_attr ABI4: handled_access_fs, handled_access_net.
    # Empty ruleset handles both TCP bind and connect: neither is allowed.
    attrs = (ctypes.c_uint64 * 2)(0, 3)
    fd = libc.syscall(444, ctypes.byref(attrs), ctypes.c_size_t(ctypes.sizeof(attrs)), 0)
    if fd < 0:
        raise OSError(ctypes.get_errno(), "Landlock create_ruleset")
    try:
        if libc.syscall(446, fd, 0) != 0:
            raise OSError(ctypes.get_errno(), "Landlock restrict_self")
    finally:
        os.close(fd)
    print(f"Landlock ABI {abi} TCP bind/connect denied", flush=True)


def restrict():
    policy = seccomp.SyscallFilter(defaction=seccomp.ALLOW)
    for syscall in ("socket", "socketpair"):
        policy.add_rule(seccomp.ERRNO(errno.EPERM), syscall,
                        seccomp.Arg(0, seccomp.NE, socket.AF_UNIX))
    # Native x86_64 uses separate socket syscalls; bad-architecture calls
    # are killed by libseccomp. Explicitly deny compat socketcall if known.
    for syscall in (
        "socketcall", "io_uring_setup", "io_uring_enter", "io_uring_register",
        "pidfd_getfd", "ptrace", "process_vm_readv", "process_vm_writev",
        "setns", "unshare", "bpf", "recvmsg", "recvmmsg", "sendmsg", "sendmmsg",
        "bind", "listen",
    ):
        policy.add_rule(seccomp.ERRNO(errno.EPERM), syscall)
    for syscall in ("sendto", "send"):
        policy.add_rule(seccomp.ERRNO(errno.EPERM), syscall,
                        seccomp.Arg(3, seccomp.MASKED_EQ, 0x20000000, 0x20000000))
    # glibc may retry regular fork via clone after clone3 ENOSYS.
    policy.add_rule(seccomp.ERRNO(errno.ENOSYS), "clone3")
    for bit in (0x00020000, 0x02000000, 0x04000000, 0x08000000,
                0x10000000, 0x20000000, 0x40000000):
        policy.add_rule(seccomp.ERRNO(errno.EPERM), "clone",
                        seccomp.Arg(0, seccomp.MASKED_EQ, bit, bit))
    policy.load()


def must_deny(call):
    try:
        result = call()
    except OSError as exc:
        if exc.errno != errno.EPERM:
            raise
        return
    if isinstance(result, socket.socket):
        result.close()
    raise RuntimeError("new network operation unexpectedly permitted")


def existing_fd_probe(sock, label, peer, must_disconnect=False):
    libc = ctypes.CDLL(None, use_errno=True)
    class Sockaddr(ctypes.Structure):
        _fields_ = [("family", ctypes.c_ushort), ("data", ctypes.c_char * 14)]
    address = Sockaddr(socket.AF_UNSPEC)
    rc = libc.connect(sock.fileno(), ctypes.byref(address), ctypes.sizeof(address))
    disconnect_errno = ctypes.get_errno() if rc != 0 else 0
    if must_disconnect and rc != 0:
        raise OSError(disconnect_errno, "accepted FD AF_UNSPEC disconnect failed")
    try:
        sock.connect((peer, 6092))
        raise RuntimeError("existing TCP FD reconnected")
    except OSError as exc:
        if exc.errno not in (errno.EACCES, errno.EPERM):
            raise
    must_deny(lambda: sock.sendto(b"synthetic", 0x20000000, (peer, 6092)))
    print(f"Existing {label} FD AF_UNSPEC result={rc} errno={disconnect_errno}; reconnect and MSG_FASTOPEN denied", flush=True)


close_inherited()
listener = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
listener.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
listener.bind(("0.0.0.0", 6080))
listener.listen(128)
# QA-only second listener lets us test repurposing without destroying the
# one real service listener. It is closed before the proxy is imported.
probe_listener = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
probe_listener.bind(("127.0.0.1", 0))
probe_listener.listen(1)
socket_fds = []
for item in os.listdir("/proc/self/fd"):
    try:
        if os.readlink("/proc/self/fd/" + item).startswith("socket:"):
            socket_fds.append(int(item))
    except FileNotFoundError:
        pass
assert sorted(socket_fds) == sorted([listener.fileno(), probe_listener.fileno()])
landlock_tcp()
restrict()
existing_fd_probe(probe_listener, "listening", os.environ["CRAFTOS_QA_PROBE_TARGET"])
probe_listener.close()
print("Landlock accepted FD probe waiting for synthetic loopback client", flush=True)
listener.settimeout(20)
accepted, _ = listener.accept()
with accepted:
    existing_fd_probe(accepted, "accepted", os.environ["CRAFTOS_QA_PROBE_TARGET"], must_disconnect=True)
listener.settimeout(None)
print("Landlock existing FD regressions proved before proxy input", flush=True)
from websockify.websocketproxy import WebSocketProxy
assert importlib.metadata.version("websockify") == "0.10.0"
for family in (socket.AF_INET, socket.AF_INET6):
    for kind in (socket.SOCK_STREAM, socket.SOCK_DGRAM):
        must_deny(lambda: socket.socket(family, kind))
for family, kind in ((socket.AF_NETLINK, socket.SOCK_RAW),
                     (socket.AF_PACKET, socket.SOCK_RAW),
                     (getattr(socket, "AF_VSOCK", 40), socket.SOCK_STREAM)):
    must_deny(lambda: socket.socket(family, kind))
must_deny(lambda: socket.socketpair(socket.AF_INET))
pair = socket.socketpair(socket.AF_UNIX)
for end in pair:
    end.close()
for endpoint in (os.environ["CRAFTOS_QA_PROBE_TARGET"], os.environ["CRAFTOS_QA_GATEWAY"], os.environ["CRAFTOS_QA_HOST_IP"], "192.0.2.1"):
    must_deny(lambda: socket.create_connection((endpoint, 6092), timeout=1))
# Independently verify the filter also denies io_uring and pidfd FD stealing.
libc = ctypes.CDLL(None, use_errno=True)
for nr in (425, 426, 427, 438):
    ctypes.set_errno(0)
    assert libc.syscall(nr, -1, 0, 0, 0, 0, 0) == -1
    assert ctypes.get_errno() == errno.EPERM
status = dict(line.split(":", 1) for line in open("/proc/self/status") if ":" in line)
for cap in ("CapEff", "CapBnd", "CapPrm", "CapInh", "CapAmb"):
    assert int(status[cap].strip(), 16) == 0
assert status["NoNewPrivs"].strip() == "1"
assert status["Seccomp"].strip() == "2"
assert int(status["Seccomp_filters"].strip()) >= 2
print("Cap-free seccomp proof: AF_INET/INET6 TCP+UDP, NETLINK/PACKET/VSOCK and new TCP blocked; AF_UNIX allowed; io_uring and pidfd_getfd denied", flush=True)
WebSocketProxy(listen_fd=listener.fileno(), unix_target="/view/probe.sock",
               web="/usr/share/novnc", file_only=True).start_server()

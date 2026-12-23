"""Cap-free local viewer with one prebound TCP listener.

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


def require(condition, message):
    if not condition:
        raise RuntimeError(message)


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
    ):
        policy.add_rule(seccomp.ERRNO(errno.EPERM), syscall)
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


close_inherited()
listener = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
listener.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
listener.bind(("0.0.0.0", 6080))
listener.listen(128)
socket_fds = []
for item in os.listdir("/proc/self/fd"):
    try:
        if os.readlink("/proc/self/fd/" + item).startswith("socket:"):
            socket_fds.append(int(item))
    except FileNotFoundError:
        pass
require(socket_fds == [listener.fileno()], "unexpected network descriptors")
restrict()
from websockify.websocketproxy import WebSocketProxy
require(importlib.metadata.version("websockify") == "0.10.0", "unsupported websockify version")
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
# Prove a new connection cannot even allocate an IPv4 socket. The
# endpoint is our own prebound local listener, never a remote service.
must_deny(lambda: socket.create_connection(("127.0.0.1", 6080), timeout=1))
# Independently verify the filter also denies io_uring and pidfd FD stealing.
libc = ctypes.CDLL(None, use_errno=True)
for nr in (425, 426, 427, 438):
    ctypes.set_errno(0)
    require(libc.syscall(nr, -1, 0, 0, 0, 0, 0) == -1 and ctypes.get_errno() == errno.EPERM,
            "restricted syscall was not denied")
status = dict(line.split(":", 1) for line in open("/proc/self/status") if ":" in line)
for cap in ("CapEff", "CapBnd", "CapPrm", "CapInh", "CapAmb"):
    require(int(status[cap].strip(), 16) == 0, "viewer capability not zero")
require(status["NoNewPrivs"].strip() == "1", "no-new-privileges not enforced")
require(status["Seccomp"].strip() == "2" and int(status["Seccomp_filters"].strip()) >= 2,
        "engine and viewer seccomp filters not both present")
print("Cap-free seccomp proof: AF_INET/INET6 TCP+UDP, NETLINK/PACKET/VSOCK and new TCP blocked; AF_UNIX allowed; io_uring and pidfd_getfd denied", flush=True)
proxy = WebSocketProxy(listen_fd=listener.fileno(), unix_target="/view/vnc.sock",
                       web="/usr/share/novnc", file_only=True)
# Host readiness additionally requires the actual loopback HTTP response.
with open("/home/mobile/viewer-ready", "x"):
    pass
proxy.start_server()

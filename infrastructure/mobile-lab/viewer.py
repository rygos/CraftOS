"""Cap-free local viewer with one prebound TCP listener.

No network socket creation is permitted after seccomp is loaded. The proxy
uses an existing listener and a fixed private Unix socket target.
"""
import ctypes
import errno
import os
import socket
import stat
import sys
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


def landlock_tcp():
    libc = ctypes.CDLL(None, use_errno=True)
    libc.syscall.restype = ctypes.c_long
    abi = libc.syscall(444, ctypes.c_void_p(), ctypes.c_size_t(0), 1)
    if abi < 4:
        raise RuntimeError(f"Landlock ABI >=4 is required (Linux 6.7+, enabled; errno={ctypes.get_errno()})")
    # ABI4 ruleset: handled_access_fs, handled_access_net. An empty
    # ruleset denies both TCP bind and TCP connect, including reconnects
    # on an already-existing listening/accepted TCP descriptor.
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
    # TCP Fast Open can initiate an active connection from sendto().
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


preflight = sys.argv[1:] == ["--preflight"]
require(preflight or not sys.argv[1:], "unsupported viewer invocation")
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
landlock_tcp()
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
# The listener cannot be repurposed via TCP Fast Open; the test uses
# the already-local endpoint and the seccomp rule denies it before routing.
must_deny(lambda: listener.sendto(b"probe", 0x20000000, ("127.0.0.1", 6080)))
print("Cap-free seccomp proof: AF_INET/INET6 TCP+UDP, NETLINK/PACKET/VSOCK and new TCP blocked; AF_UNIX allowed; io_uring and pidfd_getfd denied", flush=True)
if preflight:
    listener.close()
    print("Viewer isolation preflight passed", flush=True)
    sys.exit(0)
proxy = WebSocketProxy(listen_fd=listener.fileno(), unix_target="/view/vnc.sock",
                       web="/usr/share/novnc", file_only=True)
# Host readiness additionally requires the actual loopback HTTP response.
with open("/home/mobile/viewer-ready", "x"):
    pass
proxy.start_server()

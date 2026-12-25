"""Unregistered, test-only opaque TLS channel in the own net-none backend.

The future reviewed supervisor supplies the exact per-run TLS fixture in memory,
starts only its synthetic Kestrel listener and invokes this component. Importing
this module does not open a file, socket or listener.
"""
from contextlib import contextmanager
import os
import re
import select
import socket
import ssl
import stat
import struct
import threading
import time

import tls_identity

OWNER = (1654, 1654)
DIRECTORY = "/run/craftos-mobile-qa"
SOCKET_NAME = "channel.sock"
SOCKET_PATH = DIRECTORY + "/" + SOCKET_NAME
TARGET = ("127.0.0.1", 5443)
TARGET_HEX = "0100007F:1543"
MAX_TABLE = 65536
MAX_BYTES = 1024 * 1024  # per direction per initial synthetic probe connection
MAX_CONNECTIONS = 16
LIFETIME = 600
CONNECTION_TIME = 30
IDLE_TIME = 5
PEER = struct.Struct("iII")  # Linux struct ucred: pid_t, uid_t, gid_t


class ChannelError(ValueError):
    """Fixed diagnostic only; no request, TLS, paths or peer values."""


def require(condition, stage):
    if not condition:
        raise ChannelError(stage)


def listeners(data, width):
    """Read-only parser for Linux proc TCP table; report only local listeners."""
    require(type(data) is bytes and 0 < len(data) <= MAX_TABLE and width in (8, 32),
            "Invalid local TCP listener evidence")
    try:
        lines = data.decode("ascii").splitlines()
    except UnicodeError:
        raise ChannelError("Invalid local TCP listener evidence") from None
    require(bool(lines), "Invalid local TCP listener evidence")
    header = lines[0].split()
    require(len(header) >= 4 and header[0] == "sl" and header[1] == "local_address"
            and header[2] in ("rem_address", "remote_address") and header[3] == "st",
            "Invalid local TCP listener evidence")
    result = []
    for line in lines[1:]:
        fields = line.split()
        require(len(fields) >= 4 and re.fullmatch(r"[0-9]+:", fields[0]) is not None
                and re.fullmatch(r"[0-9A-Fa-f]{" + str(width) + r"}:[0-9A-Fa-f]{4}", fields[1]) is not None
                and re.fullmatch(r"[0-9A-Fa-f]{" + str(width) + r"}:[0-9A-Fa-f]{4}", fields[2]) is not None
                and re.fullmatch(r"[0-9A-Fa-f]{2}", fields[3]) is not None,
                "Invalid local TCP listener evidence")
        if fields[3].upper() == "0A":
            result.append(fields[1].upper())
    return result


def exact_backend_listener(tcp4, tcp6):
    require(listeners(tcp4, 8) == [TARGET_HEX] and listeners(tcp6, 32) == [],
            "Only the owned IPv4 loopback HTTPS listener is permitted")


def read_table(ipv6, udp=False):
    # Only fixed kernel proc paths; no path parameter.
    require(type(ipv6) is bool and type(udp) is bool, "Invalid local socket evidence")
    path = ("/proc/net/udp6" if ipv6 else "/proc/net/udp") if udp else ("/proc/net/tcp6" if ipv6 else "/proc/net/tcp")
    with open(path, "rb") as stream:
        return stream.read(MAX_TABLE + 1)


def empty_udp(data):
    require(type(data) is bytes and 0 < len(data) <= MAX_TABLE, "Invalid local UDP evidence")
    try:
        lines = data.decode("ascii").splitlines()
    except UnicodeError:
        raise ChannelError("Invalid local UDP evidence") from None
    require(len(lines) == 1, "No UDP sockets allowed in synthetic backend")
    header = lines[0].split()
    require(len(header) >= 4 and header[0] == "sl" and header[1] == "local_address"
            and header[2] in ("rem_address", "remote_address") and header[3] == "st",
            "Invalid local UDP evidence")


def verify_namespace():
    require((os.geteuid(), os.getegid()) == OWNER, "Exact unprivileged backend identity required")
    require(socket.if_nameindex() == [(1, "lo")], "Backend network namespace must contain only loopback")
    exact_backend_listener(read_table(False), read_table(True))
    empty_udp(read_table(False, udp=True))
    empty_udp(read_table(True, udp=True))


def exact_peer(raw):
    if type(raw) is not bytes or len(raw) != PEER.size:
        return False
    pid, uid, gid = PEER.unpack(raw)
    # Across separate PID namespaces Linux may report PID 0. Identity is
    # established by the actual kernel UID/GID plus the separately verified
    # exact run-owned read-only socket mount, never by a supplied PID.
    return pid >= 0 and (uid, gid) == OWNER


def socket_stamp(value):
    require(stat.S_ISSOCK(value.st_mode) and stat.S_IMODE(value.st_mode) == 0o600
            and (value.st_uid, value.st_gid) == OWNER and value.st_nlink == 1,
            "Exact private channel socket required")
    return value.st_dev, value.st_ino, value.st_mode, value.st_uid, value.st_gid, value.st_nlink


def directory_stamp(value):
    require(stat.S_ISDIR(value.st_mode) and stat.S_IMODE(value.st_mode) == 0o700
            and (value.st_uid, value.st_gid) == OWNER,
            "Exact private run socket directory required")
    # Directory metadata changes when the socket is bound and removed; its
    # stable identity still must agree with the separate no-follow traversal.
    return value.st_dev, value.st_ino, value.st_mode, value.st_uid, value.st_gid


@contextmanager
def open_directory():
    fd = os.open("/", os.O_RDONLY | os.O_DIRECTORY | os.O_NOFOLLOW)
    try:
        for component in ("run", "craftos-mobile-qa"):
            child = os.open(component, os.O_RDONLY | os.O_DIRECTORY | os.O_NOFOLLOW, dir_fd=fd)
            os.close(fd)
            fd = child
        directory_stamp(os.fstat(fd))
        yield fd
    finally:
        os.close(fd)


def check_directory(fd, before):
    require(directory_stamp(os.fstat(fd)) == before, "Run socket directory identity changed")
    with open_directory() as again:
        require(directory_stamp(os.fstat(again)) == before, "Run socket directory identity changed")


def check_socket(fd, directory, expected):
    check_directory(fd, directory)
    require(os.listdir(fd) == [SOCKET_NAME]
            and socket_stamp(os.stat(SOCKET_NAME, dir_fd=fd, follow_symlinks=False)) == expected,
            "Run socket identity changed")


@contextmanager
def private_listener():
    """Never remove an old path or make permissions less restrictive."""
    with open_directory() as fd:
        before = directory_stamp(os.fstat(fd))
        require(os.listdir(fd) == [], "Run socket directory must be newly empty")
        check_directory(fd, before)
        listener = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
        identity = None
        try:
            # Kernel creates 0600; no chmod/chown, no permissive fallback.
            previous = os.umask(0o177)
            try:
                listener.bind(SOCKET_PATH)
            finally:
                os.umask(previous)
            observed = os.stat(SOCKET_NAME, dir_fd=fd, follow_symlinks=False)
            identity = socket_stamp(observed)
            check_socket(fd, before, identity)
            listener.listen(4)
            listener.settimeout(.25)
            yield listener, fd, before, identity
        finally:
            listener.close()
            # If binding or identity proof failed, do not unlink an unknown
            # object; exact owned volume teardown is the supervisor's job.
            if identity is not None:
                check_socket(fd, before, identity)
                os.unlink(SOCKET_NAME, dir_fd=fd)
                check_directory(fd, before)
                require(os.listdir(fd) == [], "Run socket cleanup could not be verified")


def backend_socket():
    # Literal IPv4 only, no DNS, proxy, alternate host or port.
    target = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    try:
        target.settimeout(IDLE_TIME)
        target.connect(TARGET)
        require(target.getpeername() == TARGET, "Unexpected local backend peer")
        return target
    except BaseException:
        target.close()
        raise


def verify_backend_tls(run, bundle, expected_ca_digest):
    tls_identity.verify(run, bundle, expected_ca_digest)
    verify_namespace()
    context = ssl.SSLContext(ssl.PROTOCOL_TLS_CLIENT)
    context.minimum_version = ssl.TLSVersion.TLSv1_2
    context.check_hostname = True
    context.verify_mode = ssl.CERT_REQUIRED
    # Private in-memory trust only; no system roots loaded, no trust file change.
    context.load_verify_locations(cadata=bundle[0].decode("ascii"))
    with backend_socket() as target:
        with context.wrap_socket(target, server_hostname=tls_identity.hostname(run)) as peer:
            require(peer.getpeercert(binary_form=True) == ssl.PEM_cert_to_DER_cert(bundle[1].decode("ascii")),
                    "Owned Kestrel TLS certificate mismatch")


def relay_bytes(client, target, deadline, stop):
    """Opaque bounded full-duplex relay; never parse, return or log payload."""
    client.settimeout(IDLE_TIME)
    target.settimeout(IDLE_TIME)
    remaining = {client: MAX_BYTES, target: MAX_BYTES}
    readers = {client, target}
    peers = {client: target, target: client}
    idle = time.monotonic() + IDLE_TIME
    while readers:
        if stop.is_set():
            raise ChannelError("Channel stopped")
        now = time.monotonic()
        require(now < deadline and now < idle, "Channel connection deadline exceeded")
        ready, _, _ = select.select(list(readers), [], [], min(.25, deadline - now, idle - now))
        for source in ready:
            data = source.recv(min(16384, remaining[source] + 1))
            if not data:
                readers.remove(source)
                peers[source].shutdown(socket.SHUT_WR)
                continue
            require(len(data) <= remaining[source], "Channel transfer bound exceeded")
            remaining[source] -= len(data)
            peers[source].sendall(data)
            idle = time.monotonic() + IDLE_TIME


def serve_verified(run, bundle, expected_ca_digest, stop):
    """Only invoked by the later reviewed disposable supervisor.

    The transport forwards TLS bytes to one fixed synthetic backend; it does
    not implement HTTP, routes, authentication or a general-purpose proxy.
    A wrong peer or other observed violation stops this entire channel.
    """
    require(isinstance(stop, threading.Event) and not stop.is_set(), "Fresh bounded channel stop token required")
    count = 0
    try:
        verify_backend_tls(run, bundle, expected_ca_digest)
        deadline = time.monotonic() + LIFETIME
        with private_listener() as (listener, fd, directory, identity):
            print("Synthetic HTTPS channel socket ready; exact backend TLS verified.", flush=True)
            while not stop.is_set():
                require(time.monotonic() < deadline, "Channel lifetime exceeded")
                check_socket(fd, directory, identity)
                try:
                    client, _ = listener.accept()
                except socket.timeout:
                    continue
                with client:
                    require(count < MAX_CONNECTIONS, "Channel connection count exceeded")
                    raw = client.getsockopt(socket.SOL_SOCKET, socket.SO_PEERCRED, PEER.size)
                    require(exact_peer(raw), "Unexpected channel peer identity")
                    verify_namespace()
                    check_socket(fd, directory, identity)
                    count += 1
                    print("Synthetic HTTPS channel peer UID/GID verified.", flush=True)
                    with backend_socket() as target:
                        relay_bytes(client, target, min(deadline, time.monotonic() + CONNECTION_TIME), stop)
        print("Exact synthetic HTTPS channel socket removed.", flush=True)
        return count
    except ChannelError:
        raise
    except (OSError, ValueError, TypeError, UnicodeError):
        raise ChannelError("Isolated synthetic HTTPS channel failed") from None

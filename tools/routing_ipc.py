"""Inert private regional wire V1 on one already-connected Unix stream.

Linux receiver with an explicit peer pin. No listener, activation, public
endpoint or fallback. Application authorization remains with the host.
"""
from __future__ import annotations

from dataclasses import dataclass
import json
import os
from pathlib import Path
import socket
import struct
import sys
import time
from decimal import Decimal
from threading import Event

from tools.routing_activation import Activation, RegionalRuntime
from tools.routing_region import Address, RegionError, fields, parse, require

MAX_FRAME = 16 * 1024
DEADLINE = 3.0
STATES = frozenset({"complete", "missing", "ambiguous", "invalid", "stale", "unavailable"})


def _generation(value):
    fields(value, ("profile", "manifestSha256", "instance"))
    result = Activation(value["profile"], value["manifestSha256"], value["instance"])
    require(result.valid(), "invalid generation")
    return result


def _wire_generation(handle):
    require(type(handle) is Activation and handle.valid(), "invalid generation")
    return {"profile": handle.profile, "manifestSha256": handle.revision, "instance": handle.instance}


def _address(value):
    fields(value, ("postcode", "city", "street", "houseNumber"))
    address = Address(value["postcode"], value["city"], value["street"], value["houseNumber"])
    require(address.valid(), "invalid address")
    return address


def decode(raw):
    require(type(raw) is bytes and 0 < len(raw) <= MAX_FRAME, "invalid frame")
    request = parse(raw)
    require(isinstance(request, dict) and type(request.get("v")) is int and request["v"] == 1,
            "unsupported version")
    op = request.get("op")
    if op == "status":
        fields(request, ("v", "op"))
        return op, None, ()
    if op == "lookup":
        fields(request, ("v", "op", "generation", "address"))
        return op, _generation(request["generation"]), (_address(request["address"]),)
    if op == "matrix":
        fields(request, ("v", "op", "generation", "addresses"))
        addresses = request["addresses"]
        require(type(addresses) is list and 2 <= len(addresses) <= 6, "invalid matrix addresses")
        return op, _generation(request["generation"]), tuple(_address(a) for a in addresses)
    raise RegionError("unsupported operation")


def dispatch(runtime: RegionalRuntime, request):
    op, handle, addresses = request

    def reply(state, **extra):
        require(state in STATES, "invalid result")
        return {"v": 1, "op": op, "state": state, **extra}

    current = runtime.status()
    if current.state != "complete" or current.info is None:
        return reply("unavailable")
    active = current.info.generation
    if op == "status":
        payload = reply("complete", generation=_wire_generation(active), source={
            "name": current.info.source_name, "version": current.info.source_version,
            "license": current.info.source_license})
        return payload if runtime.status() == current else reply("unavailable")
    if handle != active:
        return reply("stale")
    if op == "lookup":
        result = runtime.lookup(handle, addresses[0])
        if result.state in ("complete", "missing", "ambiguous"):
            require(result.generation == handle, "invalid lookup generation")
            payload = reply(result.state, generation=_wire_generation(handle))
        else:
            payload = reply(result.state)
    elif op == "matrix":
        result = runtime.matrix(handle, addresses)
        if result.state == "complete":
            rows = result.durations
            require(type(rows) is tuple and len(rows) == len(addresses), "invalid matrix rows")
            durations = []
            for i, row in enumerate(rows):
                require(type(row) is tuple and len(row) == len(addresses), "invalid matrix columns")
                output = []
                for j, value in enumerate(row):
                    if value is None:
                        require(i != j and addresses[i] != addresses[j], "invalid absent leg")
                        output.append(None)
                    else:
                        require(type(value) is Decimal and value.is_finite() and 0 <= value <= 86400
                                and value * 10 == int(value * 10), "invalid duration")
                        require((i != j and addresses[i] != addresses[j]) or value == 0,
                                "invalid same-address leg")
                        output.append(int(value * 10))
                durations.append(output)
            payload = reply("complete", generation=_wire_generation(handle), deciseconds=durations)
        elif result.state in ("missing", "ambiguous"):
            payload = reply(result.state, generation=_wire_generation(handle))
        else:
            payload = reply(result.state)
    else:
        raise RegionError("unsupported operation")
    return payload if runtime.status() == current else reply("unavailable")


def _remaining(end, cancelled):
    if cancelled.is_set() or (left := end - time.monotonic()) <= 0:
        raise TimeoutError("regional exchange ended")
    return left


@dataclass(frozen=True)
class RegionalPeer:
    """Operator pin in the receiver's user namespace, never from a request."""
    uid: int
    gid: int


_CREDENTIALS = struct.Struct("=iII")


def _authenticate(sock, peer):
    require(sys.platform == "linux" and type(peer) is RegionalPeer, "missing regional peer")
    for actual, name in ((peer.uid, "overflowuid"), (peer.gid, "overflowgid")):
        overflow = int((Path("/proc/sys/kernel") / name).read_text(encoding="ascii"))
        require(type(actual) is int and 0 < actual < 0xffffffff and actual not in (65534, overflow),
                "invalid regional peer")
    # Verify kernel properties of the descriptor, not just Python's socket
    # constructor arguments. SO_PASSCRED must already cover the first byte.
    require(sock.getsockopt(socket.SOL_SOCKET, socket.SO_DOMAIN) == socket.AF_UNIX and
            sock.getsockopt(socket.SOL_SOCKET, socket.SO_TYPE) == socket.SOCK_STREAM and
            sock.getsockopt(socket.SOL_SOCKET, socket.SO_PASSCRED) == 1, "invalid regional transport")
    sock.getpeername()
    credentials = sock.getsockopt(socket.SOL_SOCKET, socket.SO_PEERCRED, _CREDENTIALS.size)
    pid, uid, gid = _CREDENTIALS.unpack(credentials)
    require(pid > 0 and uid == peer.uid and gid == peer.gid, "unexpected regional peer")
    return credentials


def _receive(sock, size, peer_credentials):
    # SO_PEERCRED alone identifies the original connection, including when
    # someone else later inherits its descriptor. Check every payload fragment.
    data, ancillary, flags, _ = sock.recvmsg(size, socket.CMSG_LEN(_CREDENTIALS.size), socket.MSG_CMSG_CLOEXEC)
    for level, kind, payload in ancillary:
        if level == socket.SOL_SOCKET and kind == socket.SCM_RIGHTS:
            # Never keep an unexpected descriptor, even on a malformed frame.
            for fd, in struct.iter_unpack("=i", payload[:len(payload) // 4 * 4]):
                os.close(fd)
    require(not flags & (socket.MSG_CTRUNC | socket.MSG_TRUNC), "truncated regional message")
    if data:
        require(ancillary == [(socket.SOL_SOCKET, socket.SCM_CREDENTIALS, peer_credentials)],
                "unexpected regional sender")
    else:
        # A zero-byte EOF may carry kernel placeholder credentials.
        require(not ancillary or (len(ancillary) == 1 and ancillary[0][:2] ==
                (socket.SOL_SOCKET, socket.SCM_CREDENTIALS)), "unexpected regional ancillary data")
    return data


def _read(sock, size, end, cancelled, credentials):
    result = bytearray()
    while len(result) < size:
        sock.settimeout(min(0.05, _remaining(end, cancelled)))
        try:
            part = _receive(sock, size - len(result), credentials)
        except socket.timeout:
            continue
        if not part:
            raise EOFError("short regional frame")
        result.extend(part)
    return bytes(result)


def _eof(sock, end, cancelled, credentials):
    while True:
        sock.settimeout(min(0.05, _remaining(end, cancelled)))
        try:
            require(_receive(sock, 1, credentials) == b"", "extra regional frame")
            return
        except socket.timeout:
            continue


def _write(sock, raw, end, cancelled):
    view = memoryview(raw)
    while view:
        sock.settimeout(min(0.05, _remaining(end, cancelled)))
        try:
            count = sock.send(view)
        except socket.timeout:
            continue
        if not count:
            raise EOFError("broken regional stream")
        view = view[count:]


def serve_connected(sock: socket.socket, runtime: RegionalRuntime, cancelled: Event, peer: RegionalPeer):
    """Own and close one pre-established stream. Invalid input closes silently.

    Deadline bounds transport and result release, not arbitrary runtime lock
    acquisition. This does not start detached workers or interrupt activation.
    An eventual listener must bound concurrent acceptance/activation separately.
    """
    end = time.monotonic() + DEADLINE
    with sock:
        try:
            credentials = _authenticate(sock, peer)
            size, = struct.unpack("!I", _read(sock, 4, end, cancelled, credentials))
            require(0 < size <= MAX_FRAME, "invalid frame")
            request = decode(_read(sock, size, end, cancelled, credentials))
            _eof(sock, end, cancelled, credentials)
            _remaining(end, cancelled)
            result = dispatch(runtime, request)
            raw = json.dumps(result, ensure_ascii=False, separators=(",", ":"), allow_nan=False).encode("utf-8")
            require(0 < len(raw) <= MAX_FRAME, "invalid response")
            # A switch during serialization must not release a previous handle.
            if "generation" in result:
                status = runtime.status()
                if (status.state != "complete" or status.info is None
                        or _wire_generation(status.info.generation) != result["generation"]):
                    raw = json.dumps({"v": 1, "op": request[0], "state": "unavailable"},
                                     separators=(",", ":")).encode("utf-8")
            _write(sock, struct.pack("!I", len(raw)) + raw, end, cancelled)
            _remaining(end, cancelled)
            sock.shutdown(socket.SHUT_WR)
        except (RegionError, OSError, EOFError, ArithmeticError, TypeError, ValueError, struct.error):
            return

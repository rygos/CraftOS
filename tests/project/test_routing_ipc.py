import json
import os
import subprocess
import sys
from decimal import Decimal
from pathlib import Path
import socket
import struct
import threading
import time
import unittest

from tools.routing_activation import Activation, Lookup, Matrix, RegionInfo, RegionStatus
from tools.routing_ipc import MAX_FRAME, RegionalPeer, decode, dispatch, serve_connected
from tools.routing_region import RegionError

VECTORS = json.loads((Path(__file__).with_name("routing_ipc_vectors.json")).read_text(encoding="utf-8"))
HANDLE = Activation("region-test", "a" * 64, "b" * 32)


PEER = RegionalPeer(os.geteuid(), os.getegid())


def connected_pair():
    client, server = socket.socketpair()
    server.setsockopt(socket.SOL_SOCKET, socket.SO_PASSCRED, 1)
    return client, server


class SyntheticRuntime:
    def __init__(self):
        self.current = HANDLE
        self.calls = []
        self.revoke = False

    def status(self):
        return RegionStatus("complete", RegionInfo(self.current, "Synthetic fixture", "2026-01-01",
                                                    "synthetic")) if self.current else RegionStatus("unavailable")

    def lookup(self, handle, address):
        self.calls.append(("lookup", handle, address))
        state = ("missing" if address.city == "Zweitort" else
                 {"2": "ambiguous", "9": "unavailable"}.get(address.house_number, "complete"))
        if self.revoke:
            self.current = Activation(HANDLE.profile, HANDLE.revision, "d" * 32)
        return Lookup(state, handle if state != "unavailable" else None)

    def matrix(self, handle, addresses):
        self.calls.append(("matrix", handle, addresses))
        if self.revoke:
            self.current = None
        values = ((Decimal(0), None), (Decimal("716.1"), Decimal(0))) if addresses[1].house_number == "4" else (
            (Decimal(0), Decimal("193.1")), (Decimal("720.3"), Decimal(0)))
        return Matrix("complete", values)


def raw(value):
    return json.dumps(value, separators=(",", ":"), ensure_ascii=False).encode()


def frame(body):
    return struct.pack("!I", len(body)) + body


def drain(sock):
    result = bytearray()
    while part := sock.recv(4096):
        result.extend(part)
    return bytes(result)


class PeerTests(unittest.TestCase):
    @staticmethod
    def rejected(client, server, peer):
        class NeverRead:
            def status(self):
                raise AssertionError("unauthenticated request reached the runtime")
        serve_connected(server, NeverRead(), threading.Event(), peer)
        if server.fileno() != -1:
            raise AssertionError("receiver retained")
        client.settimeout(1)
        try:
            if client.recv(1):
                raise AssertionError("unauthenticated reply")
        except ConnectionResetError:
            pass

    def test_wrong_missing_or_unsafe_operator_pin_never_reaches_status(self):
        for peer in (None, RegionalPeer(PEER.uid + 1, PEER.gid), RegionalPeer(PEER.uid, PEER.gid + 1),
                     RegionalPeer(0, PEER.gid), RegionalPeer(PEER.uid, 65534),
                     RegionalPeer(True, PEER.gid), RegionalPeer(PEER.uid, -1)):
            client, server = connected_pair()
            with self.subTest(peer=peer), client, server:
                client.sendall(frame(raw(VECTORS[0]["request"])))
                client.shutdown(socket.SHUT_WR)
                self.rejected(client, server, peer)

    def test_wire_cannot_supply_identity_or_replace_an_address_with_an_assignment(self):
        lookup = VECTORS[1]["request"]
        for extra in ({"uid": PEER.uid, "gid": PEER.gid}, {"assignmentId": "synthetic"},
                      {"tenant": "synthetic", "company": "foreign", "branch": "other"}):
            client, server = connected_pair()
            with self.subTest(extra=extra), client, server:
                client.sendall(frame(raw({**lookup, **extra})))
                client.shutdown(socket.SHUT_WR)
                self.rejected(client, server, PEER)

    def test_no_implicit_trust_for_unarmed_or_already_queued_bytes(self):
        for late in (False, True):
            client, server = socket.socketpair()
            with self.subTest(late=late), client, server:
                client.sendall(frame(raw(VECTORS[1]["request"])))
                client.shutdown(socket.SHUT_WR)
                if late:
                    server.setsockopt(socket.SOL_SOCKET, socket.SO_PASSCRED, 1)
                self.rejected(client, server, PEER)

    def test_inherited_sender_after_header_is_not_the_connected_process(self):
        client, server = connected_pair()
        with client, server:
            request = raw(VECTORS[1]["request"])
            client.sendall(struct.pack("!I", len(request)))
            # Same uid/gid as the parent. Only the per-fragment PID differs.
            subprocess.run([sys.executable, "-B", "-c",
                            "import os,sys; data=sys.stdin.buffer.read(); "
                            "assert os.write(int(sys.argv[1]), data)==len(data)", str(client.fileno())],
                           input=request, pass_fds=(client.fileno(),), check=True, timeout=3)
            client.shutdown(socket.SHUT_WR)
            self.rejected(client, server, PEER)

    def test_unexpected_descriptors_fail_closed_without_leak(self):
        client, server = connected_pair()
        with client, server, open(os.devnull, "rb") as unused:
            body = frame(raw(VECTORS[0]["request"]))
            rights = struct.pack("=i", unused.fileno()) * 8
            self.assertEqual(len(body), client.sendmsg([body], [(socket.SOL_SOCKET, socket.SCM_RIGHTS, rights)]))
            client.shutdown(socket.SHUT_WR)
            count = len(os.listdir("/proc/self/fd"))
            self.rejected(client, server, PEER)
            self.assertEqual(count - 1, len(os.listdir("/proc/self/fd")))


class RoutingIpcTests(unittest.TestCase):
    def exchange(self, data, runtime=None, cancel=None):
        runtime = runtime or SyntheticRuntime()
        cancel = cancel or threading.Event()
        client, server = connected_pair()
        with client:
            client.settimeout(6)
            worker = threading.Thread(target=serve_connected, args=(server, runtime, cancel, PEER))
            worker.start()
            try:
                # A hostile request may be closed before its final byte is sent.
                try:
                    client.sendall(data)
                    client.shutdown(socket.SHUT_WR)
                except (BrokenPipeError, OSError):
                    pass
                try:
                    response = drain(client)
                except ConnectionResetError:
                    response = b""
            finally:
                worker.join(6)
                self.assertFalse(worker.is_alive())
                self.assertEqual(-1, server.fileno())
            return response, runtime.calls

    def test_shared_vectors_using_actual_connected_stream(self):
        for vector in VECTORS:
            with self.subTest(vector=vector["request"]["op"]):
                request = raw(vector["request"])
                self.assertEqual(vector["response"], dispatch(SyntheticRuntime(), decode(request)))
                response, _ = self.exchange(frame(request))
                self.assertGreaterEqual(len(response), 4)
                self.assertEqual(len(response) - 4, struct.unpack("!I", response[:4])[0])
                self.assertEqual(vector["response"], json.loads(response[4:]))

    def test_strict_requests_never_dispatch(self):
        status = raw(VECTORS[0]["request"])
        lookup = VECTORS[1]["request"]
        tests = [b"", b"\x00\x00\x00\x00", struct.pack("!I", MAX_FRAME + 1),
                 frame(status)[:-1], frame(status) + b"x",
                 frame(b'{"v":1,"v":1,"op":"status"}'),
                 frame(b'{"v":1,"op":"status","path":"/tmp"}'),
                 frame(b'{"v":1.0,"op":"status"}'), frame(b'{"v":true,"op":"status"}'),
                 frame(b'{"v":1,"op":"activate"}'), frame(b'{"v":1,"op":"\xff"}'),
                 frame(raw({**lookup, "address": {**lookup["address"], "city": "Testort "}})),
                 frame(raw({**lookup, "address": {**lookup["address"], "city": "A\u0308"}})),
                 frame(raw({**lookup, "address": {**lookup["address"], "city": "A\u0000"}})),
                 frame(raw({**lookup, "generation": {**lookup["generation"], "instance": "f" * 31}}))]
        for data in tests:
            with self.subTest(length=len(data)):
                self.assertEqual((b"", []), self.exchange(data))
        with self.assertRaises(RegionError):
            decode(raw({"v": 1, "op": "status", "activation": "other"}))

    def test_revocation_during_lookup_or_matrix_never_releases_old_handle(self):
        for vector in (VECTORS[1], VECTORS[4]):
            runtime = SyntheticRuntime()
            runtime.revoke = True
            response, calls = self.exchange(frame(raw(vector["request"])), runtime)
            self.assertEqual({"v": 1, "op": vector["request"]["op"], "state": "unavailable"},
                             json.loads(response[4:]))
            self.assertEqual(1, len(calls))
        runtime = SyntheticRuntime()
        runtime.current = Activation(HANDLE.profile, HANDLE.revision, "d" * 32)
        response, calls = self.exchange(frame(raw(VECTORS[1]["request"])), runtime)
        self.assertEqual("stale", json.loads(response[4:])["state"])
        self.assertEqual([], calls)

    def test_invalid_matrix_is_not_serialized(self):
        class Wrong(SyntheticRuntime):
            def matrix(self, handle, addresses):
                self.calls.append(("matrix", handle, addresses))
                return Matrix("complete", ((Decimal(1), Decimal("2.01")), (None, Decimal(0))))
        response, calls = self.exchange(frame(raw(VECTORS[4]["request"])), Wrong())
        self.assertEqual(b"", response)
        self.assertEqual(1, len(calls))

    def test_runtime_late_return_never_releases_result(self):
        class Slow(SyntheticRuntime):
            def lookup(self, handle, address):
                time.sleep(3.2)
                return super().lookup(handle, address)
        response, calls = self.exchange(frame(raw(VECTORS[1]["request"])), Slow())
        self.assertEqual(b"", response)
        self.assertEqual(1, len(calls))

    def test_runtime_cancellation_does_not_release_result(self):
        entered = threading.Event()
        release = threading.Event()
        cancelled = threading.Event()

        class Held(SyntheticRuntime):
            def lookup(self, handle, address):
                entered.set()
                if not release.wait(5):
                    raise AssertionError("synthetic runtime not released")
                return super().lookup(handle, address)

        runtime = Held()
        client, server = connected_pair()
        worker = threading.Thread(target=serve_connected, args=(server, runtime, cancelled, PEER))
        worker.start()
        with client:
            client.settimeout(5)
            try:
                client.sendall(frame(raw(VECTORS[1]["request"])))
                client.shutdown(socket.SHUT_WR)
                self.assertTrue(entered.wait(2))
                cancelled.set()
                release.set()
                self.assertEqual(b"", drain(client))
            finally:
                release.set()
                worker.join(5)
        self.assertFalse(worker.is_alive())
        self.assertEqual(-1, server.fileno())
        self.assertEqual(1, len(runtime.calls))

    def test_slow_drip_cannot_renew_deadline(self):
        client, server = connected_pair()
        runtime = SyntheticRuntime()
        worker = threading.Thread(target=serve_connected, args=(server, runtime, threading.Event(), PEER))
        start = time.monotonic()
        worker.start()
        with client:
            client.settimeout(4)
            # Every byte arrives before a typical per-read timeout, but never a complete frame.
            try:
                for byte in struct.pack("!I", 1024) + b" " * 1024:
                    client.sendall(bytes([byte]))
                    time.sleep(0.075)
                    if time.monotonic() - start > 4:
                        self.fail("regional stream stayed open past its deadline")
            except (BrokenPipeError, ConnectionResetError):
                pass
            worker.join(1)
        self.assertFalse(worker.is_alive())
        self.assertLess(time.monotonic() - start, 4)
        self.assertEqual([], runtime.calls)

    def test_missing_eof_has_absolute_deadline_and_cancel_closes(self):
        client, server = connected_pair()
        runtime = SyntheticRuntime()
        cancelled = threading.Event()
        start = time.monotonic()
        worker = threading.Thread(target=serve_connected, args=(server, runtime, cancelled, PEER))
        worker.start()
        with client:
            client.settimeout(4)
            # Valid request bytes without request EOF. The server must not call runtime.
            client.sendall(frame(raw(VECTORS[1]["request"])))
            self.assertEqual(b"", drain(client))
            worker.join(1)
        self.assertFalse(worker.is_alive())
        self.assertLess(time.monotonic() - start, 4)
        self.assertEqual([], runtime.calls)

        client, server = connected_pair()
        cancelled = threading.Event()
        worker = threading.Thread(target=serve_connected, args=(server, runtime, cancelled, PEER))
        worker.start()
        with client:
            client.settimeout(1)
            cancelled.set()
            self.assertEqual(b"", drain(client))
            worker.join(1)
        self.assertFalse(worker.is_alive())
        self.assertEqual([], runtime.calls)


if __name__ == "__main__":
    unittest.main()

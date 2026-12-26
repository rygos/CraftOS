"""Actual offline operator CLI and activation lifecycle using synthetic packages only."""
from contextlib import contextmanager
from concurrent.futures import ThreadPoolExecutor
from http.server import BaseHTTPRequestHandler, HTTPServer
import json
import os
import socket
import struct
import threading
from pathlib import Path
import subprocess
import sys
import unittest
from unittest.mock import Mock, patch

from tests.project import test_routing_region as fixtures
from tools.routing_activation import RegionalRuntime
from tools.routing_ipc import RegionalPeer, serve_connected
from tools.routing_region import RegionError, open_region, selected_package


SCRIPT = Path(__file__).resolve().parents[2] / "tools" / "routing_region.py"
OFF = {"schema": 1, "enabled": False}


class SelectionTests(unittest.TestCase):
    def setUp(self):
        fixture = fixtures.RoutingRegionTests()
        fixture.setUp()
        self.addCleanup(fixture.doCleanups)
        self.fixture = fixture
        self.base = fixture.root / "operator"
        self.base.mkdir(mode=0o700)
        self.package = fixture.a.rename(self.base / "package")
        self.file = self.base / "selection.json"
        self.policy = dict(schema=1, enabled=True, profile="hamburg-test", manifest_sha256=fixture.a_pin)
        self.write(self.policy)

    def write(self, data):
        temp = self.base / "next"
        temp.write_bytes(data if isinstance(data, bytes) else fixtures.json_bytes(data))
        temp.chmod(0o400)
        temp.replace(self.file)

    def cli(self, *args, expected=0):
        result = subprocess.run([sys.executable, "-B", str(SCRIPT), *map(str, args)], text=True,
                                capture_output=True, timeout=5, cwd=self.fixture.root)
        self.assertEqual(expected, result.returncode, result.stderr)
        for sensitive in ("Teststraße", "20095", "10.1", str(self.base), "Traceback"):
            self.assertNotIn(sensitive, result.stdout + result.stderr)
        if expected:
            self.assertEqual("", result.stdout)
        return result.stdout

    def test_offline_entry_point_and_existing_direct_package_mode(self):
        pin = self.fixture.a_pin
        expected = f"Verified package hamburg-test {pin} (2 address rows); not activated.\n"
        self.assertEqual(expected, self.cli("--selection", self.base))
        self.assertEqual(expected, self.cli(self.package, "--profile", "hamburg-test", "--manifest-sha256", pin))
        for args in ([self.package], ["--profile", "hamburg-test"], ["--manifest-sha256", pin]):
            self.cli("--selection", self.base, *args, expected=2)
        self.cli("--selection", self.base, "--selection", self.base, expected=2)
        self.write(OFF)
        self.package.rename(self.fixture.a)
        self.assertIn("disabled", self.cli("--selection", self.base))
        self.file.unlink()
        self.cli("--selection", self.base, expected=1)

    def test_two_distinct_manifests_no_discovery_or_fallback(self):
        self.write({**self.policy, "manifest_sha256": self.fixture.b_pin})
        self.cli("--selection", self.base, expected=1)
        self.package.rename(self.fixture.a)
        self.fixture.b.rename(self.package)
        self.assertIn(self.fixture.b_pin, self.cli("--selection", self.base))
        (self.package / "region.osrm.cells").write_bytes(b"other graph")
        self.cli("--selection", self.base, expected=1)
        self.write(self.policy)
        self.cli("--selection", self.base, expected=1)

    def reject(self, path=None):
        with self.assertRaises(RegionError):
            with selected_package(path or self.base) as choice:
                if choice:
                    open_region(*choice)

    def test_policy_is_small_exact_and_independent(self):
        for bad in ([], {}, {"enabled": False}, dict(OFF, schema=True), dict(OFF, enabled=0),
                    dict(OFF, profile="hidden"), dict(self.policy, enabled=False),
                    dict(self.policy, schema=1.0), dict(self.policy, profile="../other"),
                    dict(self.policy, manifest_sha256="A" * 64), dict(self.policy, manifest_sha256=""),
                    dict(self.policy, url="https://example.invalid"), dict(self.policy, package="../b"),
                    b'{"schema":1,"enabled":true,"enabled":false}', b"\xff", b"", b" " * 1025):
            with self.subTest(bad=bad):
                self.write(bad)
                self.reject()

    def test_private_operator_path_and_files_only(self):
        self.reject(Path("operator"))
        self.reject(self.base / ".." / self.base.name)
        link = self.fixture.root / "link"
        link.symlink_to(self.base)
        self.reject(link)
        link.unlink()
        link.symlink_to(self.fixture.root)
        self.reject(link / self.base.name)
        self.fixture.root.chmod(0o770)
        try:
            self.reject()
        finally:
            self.fixture.root.chmod(0o700)
        self.base.chmod(0o750)
        self.reject()
        self.base.chmod(0o700)
        self.file.chmod(0o440)
        self.reject()
        self.file.chmod(0o400)
        with patch("tools.routing_region.os.geteuid", return_value=os.geteuid() + 1):
            self.reject()
        extra = self.fixture.root / "copy"
        os.link(self.file, extra)
        self.reject()
        self.file.unlink()
        self.file.symlink_to(extra)
        self.reject()
        self.file.unlink()
        os.mkfifo(self.file, mode=0o400)
        self.cli("--selection", self.base, expected=1)
        self.write(self.policy)
        self.package.rename(self.fixture.a)
        self.package.symlink_to(self.fixture.a)
        self.cli("--selection", self.base, expected=1)

    @contextmanager
    def simulated_router(self, directory=None):
        # Only the pinned binary and its readiness are simulated. Real policy,
        # package admission, private copy, lookup, revocation and cleanup run.
        children = []

        def child(*args, **kwargs):
            process = Mock()
            process.poll.return_value = None
            children.append(process)
            return process

        with patch("tools.routing_activation._check_router"), \
                patch("tools.routing_activation._listening", side_effect=[False, True] * 4), \
                patch("tools.routing_activation.subprocess.Popen", side_effect=child), \
                RegionalRuntime(Path("/build/osrm-routed"), publication_directory=directory) as runtime:
            yield runtime, children

    def test_publication_fence_serializes_switch_and_erases_failed_generation(self):
        import fcntl
        folder = self.fixture.root / "private"
        folder.mkdir()
        folder.chmod(0o750)
        stamp = folder / "generation"
        stamp.touch()
        stamp.chmod(0o640)
        attempted = threading.Event()
        lock = fcntl.flock

        def observe(fd, mode):
            if mode & fcntl.LOCK_EX:
                attempted.set()
            return lock(fd, mode)

        with self.simulated_router(folder) as (runtime, _), ThreadPoolExecutor(1) as pool:
            first = runtime.activate_selected(self.base)
            snapshot = stamp.read_text().splitlines()
            self.assertEqual(snapshot[0], str(os.getpid()))
            self.assertEqual(snapshot[2:], [first.profile, first.revision, first.instance])
            with stamp.open("rb") as reader, patch("fcntl.flock", side_effect=observe):
                lock(reader, fcntl.LOCK_SH)
                pending = pool.submit(runtime.activate_selected, self.base)
                self.assertTrue(attempted.wait(1))
                self.assertFalse(pending.done())
                self.assertEqual(first, runtime.status().info.generation)
            second = pending.result(2)
            self.assertNotEqual(second, first)
            self.assertEqual(stamp.read_text().splitlines()[-1], second.instance)
            self.write(dict(self.policy, manifest_sha256=self.fixture.b_pin))
            with self.assertRaises(RegionError):
                runtime.activate_selected(self.base)
            self.assertEqual(b"", stamp.read_bytes())
            self.write(self.policy)
            with patch("tools.routing_activation._listening", side_effect=[False, True]):
                runtime.activate_selected(self.base)
            self.assertTrue(stamp.read_bytes())
        self.assertEqual(b"", stamp.read_bytes())

    def test_disable_failure_and_return_never_revive_old_references(self):
        with self.simulated_router() as (runtime, children):
            first = runtime.activate_selected(self.base)
            self.assertEqual("complete", runtime.lookup(first, self.fixture.address).state)
            self.write(OFF)
            self.assertIsNone(runtime.activate_selected(self.base))
            children[0].terminate.assert_called_once()
            self.assertEqual("unavailable", runtime.status().state)
            self.write(self.policy)
            current = runtime.activate_selected(self.base)
            self.assertNotEqual(first, current)
            self.assertEqual("stale", runtime.lookup(first, self.fixture.address).state)
            self.assertEqual("complete", runtime.lookup(current, self.fixture.address).state)
            self.file.unlink()
            with self.assertRaises(RegionError):
                runtime.activate_selected(self.base)
            children[1].terminate.assert_called_once()
            self.assertEqual("unavailable", runtime.lookup(current, self.fixture.address).state)
            self.write(dict(self.policy, manifest_sha256=self.fixture.b_pin))
            with self.assertRaises(RegionError):
                runtime.activate_selected(self.base)
            self.assertEqual(2, len(children))
            self.assertEqual("unavailable", runtime.status().state)

    def test_policy_replacement_during_start_disposes_unpublished_process(self):
        with self.simulated_router() as (runtime, children):
            def readiness():
                if not children:
                    return False
                self.write(OFF)
                return True

            with patch("tools.routing_activation._listening", side_effect=readiness), self.assertRaises(RegionError):
                runtime.activate_selected(self.base)
            children[0].terminate.assert_called_once()
            children[0].wait.assert_called_once()
            self.assertEqual("unavailable", runtime.status().state)
            self.assertIsNone(runtime.activate_selected(self.base))

    def test_selected_generation_via_connected_stream_and_loopback_http(self):
        requests = []

        class Handler(BaseHTTPRequestHandler):
            def do_GET(self):
                requests.append(self.path)
                ways = [{"location": [10.1, 53.55], "distance": 0}, {"location": [10, 53.51], "distance": 0}]
                response = fixtures.json_bytes({"code": "Ok", "sources": ways, "destinations": ways,
                                                "durations": [[0, 15.1], [39.4, 0]]})
                self.send_response_only(200)
                self.send_header("Content-Type", "application/json")
                self.send_header("Content-Length", str(len(response)))
                self.end_headers()
                self.wfile.write(response)

        def exchange(**query):
            client, server = socket.socketpair()
            with client, server:
                server.setsockopt(socket.SOL_SOCKET, socket.SO_PASSCRED, 1)
                client.settimeout(4)
                request = fixtures.json_bytes(dict(v=1, **query))
                client.sendall(struct.pack("!I", len(request)) + request)
                client.shutdown(socket.SHUT_WR)
                serve_connected(server, live, threading.Event(), RegionalPeer(os.geteuid(), os.getegid()))
                response = bytearray()
                while chunk := client.recv(4096):
                    response.extend(chunk)
                self.assertEqual(len(response) - 4, struct.unpack("!I", response[:4])[0])
                return json.loads(response[4:])

        with self.simulated_router() as (live, _), HTTPServer(("127.0.0.1", 0), Handler) as http, \
                patch("tools.routing_activation.PORT", http.server_port):
            live.activate_selected(self.base)
            generation = exchange(op="status")["generation"]
            address = dict(postcode="20095", city="Hamburg", street="Teststraße", houseNumber="8")
            self.assertEqual(exchange(op="lookup", generation=generation, address=address),
                             dict(v=1, op="lookup", state="complete", generation=generation))
            query = dict(op="matrix", generation=generation, addresses=[address, dict(address, houseNumber="9")])
            http.timeout = 3
            worker = threading.Thread(target=http.handle_request)
            worker.start()
            try:
                self.assertEqual(exchange(**query), dict(v=1, op="matrix", generation=generation,
                                                         state="complete", deciseconds=[[0, 151], [394, 0]]))
            finally:
                worker.join(4)
            self.assertFalse(worker.is_alive())
            self.assertEqual(requests, ["/table/v1/driving/10.1000000,53.5500000;10.0000000,53.5100000"
                                        "?annotations=duration&radiuses=60;60&skip_waypoints=false&generate_hints=false"])
            http.server_close()
            self.assertEqual(exchange(**query), dict(v=1, op="matrix", state="unavailable"))
            self.package.rename(self.fixture.a)
            self.fixture.b.rename(self.package)
            self.write(dict(self.policy, manifest_sha256=self.fixture.b_pin))
            live.activate_selected(self.base)
            self.assertEqual(exchange(**query), dict(v=1, op="matrix", state="stale"))
            self.write(OFF)
            live.activate_selected(self.base)
            self.assertEqual(exchange(op="status"), dict(v=1, op="status", state="unavailable"))

"""Deterministic helper regressions; real OSRM proof runs separately in QA."""
from decimal import Decimal
from dataclasses import asdict, replace
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
import threading
import socket
import time
from unittest.mock import patch, Mock

from tools.routing_activation import RegionalRuntime, Matrix, Lookup, RegionStatus, _matrix, _copy_package, _check_router, _request
from tools.routing_region import Address, Point, Region, RegionError, open_region
from tests.project import test_routing_region as fixtures


class ActivationTests(unittest.TestCase):
    def setUp(self):
        fixture = fixtures.RoutingRegionTests()
        fixture.setUp()
        self.addCleanup(fixture.doCleanups)
        self.fixture = fixture
        self.a, self.b = fixture.a, fixture.b
        self.pin_a, self.pin_b = fixture.a_pin, fixture.b_pin
        self.profile = 'hamburg-test'
        self.addresses = (fixture.address, fixture.extra)

    def test_private_copy_is_independent_and_revalidated(self):
        with TemporaryDirectory() as folder:
            path = Path(folder)
            _copy_package(self.a, path)
            try:
                self.assertEqual(open_region(path, self.profile, self.pin_a).address_count, 2)
                self.assertEqual(path.stat().st_mode & 0o777, 0o500)
                self.assertEqual((path/'addresses.json').stat().st_mode & 0o777, 0o400)
                (self.a/'addresses.json').write_bytes(b'changed elsewhere')
                self.assertEqual(open_region(path, self.profile, self.pin_a).address_count, 2)
                with self.assertRaises(RegionError):
                    open_region(path, self.profile, self.pin_b)
            finally:
                path.chmod(0o700)

    def test_copy_rejects_symlink_before_admission(self):
        name = 'region.osrm.cells'
        (self.a/name).unlink()
        (self.a/name).symlink_to(self.b/name)
        with TemporaryDirectory() as folder, self.assertRaises(OSError):
            _copy_package(self.a, Path(folder))

    def test_wrong_executable_and_foreign_port_never_start(self):
        with TemporaryDirectory() as folder:
            router = Path(folder)/'fake'
            router.write_bytes(b'not the pinned source build')
            with self.assertRaises(RegionError):
                _check_router(router)
        with RegionalRuntime(Path('/untrusted')) as live, patch('tools.routing_activation._listening', return_value=True), \
             patch('tools.routing_activation.subprocess.Popen') as start:
            with self.assertRaises(RegionError):
                live.activate(self.a, self.profile, self.pin_a)
            start.assert_not_called()
            self.assertEqual(live.matrix(None, self.addresses).state, 'unavailable')

    def test_mock_process_switch_and_failure_invalidates_handles(self):
        # Only lifecycle/control and exact index, no claim of actual router.
        children = []
        def construct(*args, **kwargs):
            child = Mock()
            child.poll.return_value = None
            children.append(child)
            return child
        with RegionalRuntime(Path('/build/osrm-routed')) as live, \
             patch('tools.routing_activation._check_router'), \
             patch('tools.routing_activation._listening', side_effect=[False, True, False, True, False]), \
             patch('tools.routing_activation.subprocess.Popen', side_effect=construct), \
             patch('tools.routing_activation._request', return_value=Matrix('complete')) as route:
            first = live.activate(self.a, self.profile, self.pin_a)
            self.assertEqual(live.matrix(first, self.addresses).state, 'complete')
            self.assertEqual(live.matrix(first, (Address('20095','Berlin','Teststraße','8'), self.addresses[1])).state, 'missing')
            second = live.activate(self.b, self.profile, self.pin_b)
            children[0].terminate.assert_called_once()
            self.assertEqual(live.matrix(first, self.addresses).state, 'unavailable')
            self.assertEqual(live.matrix(replace(second, revision=first.revision), self.addresses).state, 'unavailable')
            self.assertEqual(live.matrix(second, self.addresses).state, 'complete')
            with self.assertRaises(RegionError):
                live.activate(self.a, self.profile, self.pin_b)
            children[1].terminate.assert_called_once()
            self.assertEqual(live.matrix(second, self.addresses).state, 'unavailable')
            self.assertEqual(live.status(), RegionStatus('unavailable'))
            self.assertEqual(live.lookup(second, self.addresses[0]), Lookup('unavailable'))
            self.assertEqual(route.call_count, 2)

    def test_switch_revokes_an_inflight_matrix_before_releasing_result(self):
        child = Mock()
        child.poll.return_value = None
        started, release = threading.Event(), threading.Event()
        results = []
        def pending(_):
            started.set()
            self.assertTrue(release.wait(2))
            return Matrix('complete')
        with RegionalRuntime(Path('/build/osrm-routed')) as live, \
             patch('tools.routing_activation._check_router'), \
             patch('tools.routing_activation._listening', side_effect=[False, True, False, True]), \
             patch('tools.routing_activation.subprocess.Popen', return_value=child), \
             patch('tools.routing_activation._request', side_effect=pending):
            first = live.activate(self.a, self.profile, self.pin_a)
            query = threading.Thread(target=lambda: results.append(live.matrix(first,self.addresses)))
            switch = threading.Thread(target=lambda: live.activate(self.b,self.profile,self.pin_b))
            query.start()
            try:
                self.assertTrue(started.wait(1))
                switch.start()
                end = time.monotonic() + 1
                while not live._revoked.is_set() and time.monotonic() < end:
                    time.sleep(.01)
                self.assertTrue(live._revoked.is_set())
            finally:
                release.set()
                query.join(2)
                if switch.ident is not None:
                    switch.join(2)
            self.assertFalse(query.is_alive() or switch.is_alive())
            self.assertEqual(results, [Matrix('unavailable')])

    def test_status_and_lookup_are_exact_current_private_generation_only(self):
        # Actual admission of synthetic bytes, mock router lifecycle only.
        children = []
        def construct(*args, **kwargs):
            child = Mock()
            child.poll.return_value = None
            children.append(child)
            return child
        # A second OSM node at the same exact address is still ambiguous.
        self.fixture.a_index['addresses'].append(dict(self.fixture.a_index['addresses'][0]))
        ambiguous_pin = self.fixture.repin(index=self.fixture.a_index)
        with RegionalRuntime(Path('/build/osrm-routed')) as live, \
             patch('tools.routing_activation._check_router'), \
             patch('tools.routing_activation._listening', side_effect=[False, True, False, True, False, True]), \
             patch('tools.routing_activation.subprocess.Popen', side_effect=construct), \
             patch('tools.routing_activation._request') as route:
            self.assertEqual(live.status(), RegionStatus('unavailable'))
            self.assertEqual(live.lookup(None, self.addresses[0]), Lookup('unavailable'))
            first = live.activate(self.a, self.profile, ambiguous_pin)
            self.assertEqual(asdict(live.status()), {'state': 'complete', 'info': {
                'generation': asdict(first), 'source_name': 'Synthetic QA',
                'source_version': '2026-01-01', 'source_license': 'synthetic'}})
            self.assertEqual(asdict(live.lookup(first, self.addresses[0])),
                             {'state': 'ambiguous', 'generation': asdict(first)})
            self.assertEqual(live.lookup(first, self.addresses[1]), Lookup('complete', first))
            self.assertEqual(live.lookup(first, Address('20095','Berlin','Teststraße','8')), Lookup('missing', first))
            self.assertEqual(live.lookup(first, Address('20095','','Teststraße','8')), Lookup('invalid', first))
            self.assertEqual(live.lookup(first, None), Lookup('invalid'))
            self.assertEqual(live.lookup(replace(first, instance='broken'), self.addresses[0]), Lookup('invalid'))
            second = live.activate(self.b, self.profile, self.pin_b)
            self.assertEqual(live.lookup(first, self.addresses[0]), Lookup('stale'))
            self.assertEqual(live.lookup(second, self.addresses[0]), Lookup('complete', second))
            third = live.activate(self.a, self.profile, ambiguous_pin)
            self.assertNotEqual(first, third)
            self.assertEqual(live.lookup(first, self.addresses[0]), Lookup('stale'))
            self.assertEqual(live.lookup(third, self.addresses[0]), Lookup('ambiguous', third))
            children[-1].poll.return_value = 1
            self.assertEqual(live.status(), RegionStatus('unavailable'))
            self.assertEqual(live.lookup(third, self.addresses[0]), Lookup('unavailable'))
            route.assert_not_called()

    def test_switch_revokes_an_inflight_lookup_without_releasing_match(self):
        child = Mock()
        child.poll.return_value = None
        started, release = threading.Event(), threading.Event()
        results = []
        original = Region.exact
        def pending(region, profile, revision, address):
            started.set()
            if not release.wait(2):
                raise RuntimeError('Test lookup did not resume')
            return original(region, profile, revision, address)
        with RegionalRuntime(Path('/build/osrm-routed')) as live, \
             patch('tools.routing_activation._check_router'), \
             patch('tools.routing_activation._listening', side_effect=[False, True, False, True]), \
             patch('tools.routing_activation.subprocess.Popen', return_value=child), \
             patch.object(Region, 'exact', pending):
            first = live.activate(self.a, self.profile, self.pin_a)
            query = threading.Thread(target=lambda: results.append(live.lookup(first, self.addresses[0])))
            switch = threading.Thread(target=lambda: live.activate(self.b,self.profile,self.pin_b))
            query.start()
            try:
                self.assertTrue(started.wait(1))
                switch.start()
                end = time.monotonic() + 1
                while not live._revoked.is_set() and time.monotonic() < end:
                    time.sleep(.01)
                self.assertTrue(live._revoked.is_set())
            finally:
                release.set()
                query.join(2)
                if switch.ident is not None:
                    switch.join(2)
            self.assertFalse(query.is_alive() or switch.is_alive())
            self.assertEqual(results, [Lookup('unavailable')])
            self.assertEqual(live.lookup(first, self.addresses[0]), Lookup('stale'))

    def test_actual_slow_fragmented_header_and_body_cannot_hold_absolute_deadline(self):
        points = [Point(Decimal('0.001'), Decimal('0.002')), Point(Decimal('0.019'), Decimal('0.002'))]
        header = b'HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: 100\r\nConnection: close\r\n\r\n'
        for slow_header in (True, False):
            with self.subTest(slow_header=slow_header), socket.socket() as listener:
                listener.bind(('127.0.0.1', 0))
                listener.listen(1)
                listener.settimeout(3)
                stop = threading.Event()
                started = threading.Event()
                errors = []
                def serve():
                    try:
                        conn, _ = listener.accept()
                        with conn:
                            conn.settimeout(2)
                            request = bytearray()
                            while b'\r\n\r\n' not in request and len(request) < 4096:
                                data = conn.recv(1024)
                                if not data:
                                    return
                                request.extend(data)
                            started.set()
                            if not slow_header:
                                conn.sendall(header)
                            # Keep sending bytes frequently enough that the
                            # ordinary one-second inactivity timeout cannot fire.
                            for byte in header if slow_header else b' ' * 100:
                                if stop.wait(.65 if slow_header else .075):
                                    return
                                conn.sendall(bytes([byte]))
                    except (BrokenPipeError, ConnectionResetError):
                        pass
                    except OSError as error:
                        errors.append(error)
                server = threading.Thread(target=serve)
                server.start()
                try:
                    with patch('tools.routing_activation.PORT', listener.getsockname()[1]):
                        before = time.monotonic()
                        result = _request(points)
                        elapsed = time.monotonic() - before
                    self.assertTrue(started.is_set())
                    self.assertEqual(result.state, 'unavailable')
                    self.assertLess(elapsed, 2.8)
                    self.assertGreater(elapsed, 1.2)
                    print(f'activation_deadline {"header" if slow_header else "body"} elapsed_s={elapsed:.3f}')
                finally:
                    stop.set()
                    server.join(3)
                self.assertFalse(server.is_alive())
                self.assertEqual(errors, [])

    def test_actual_normal_http_response_stays_usable_after_deadline_guard(self):
        points = [Point(Decimal('0.001'), Decimal('0.002')), Point(Decimal('0.019'), Decimal('0.002'))]
        ways = [{'location':[0.001,0.002],'distance':0}, {'location':[0.019,0.002],'distance':0}]
        body = json.dumps({'code':'Ok','sources':ways,'destinations':ways,
                           'durations':[[0,193.1],[720.3,0]]}).encode()
        for truncated in (False, True):
            with self.subTest(truncated=truncated), socket.socket() as listener:
                listener.bind(('127.0.0.1',0))
                listener.listen(1)
                listener.settimeout(3)
                def serve():
                    conn, _ = listener.accept()
                    with conn:
                        conn.settimeout(2)
                        request = bytearray()
                        while b'\r\n\r\n' not in request:
                            data = conn.recv(1024)
                            if not data:
                                return
                            request.extend(data)
                        declared = len(body) + int(truncated)
                        conn.sendall(f'HTTP/1.1 200 OK\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: {declared}\r\nConnection: close\r\n\r\n'.encode() + body)
                server = threading.Thread(target=serve)
                server.start()
                try:
                    with patch('tools.routing_activation.PORT', listener.getsockname()[1]):
                        result = _request(points)
                    self.assertEqual(result.state, 'invalid' if truncated else 'complete')
                    if not truncated:
                        self.assertEqual(result.durations[0][1], Decimal('193.1'))
                finally:
                    server.join(3)
                self.assertFalse(server.is_alive())

    def test_matrix_requires_real_snap_metadata_directed_values_no_fallback(self):
        points = [Point(Decimal('0.001'), Decimal('0.002')), Point(Decimal('0.019'), Decimal('0.002'))]
        ways = [{'location':[0.001,0.002],'distance':0}, {'location':[0.019,0.002],'distance':0}]
        def body(**updates):
            return json.dumps({'code':'Ok', 'durations':[[0,193.1],[720.3,0]],
                               'sources':ways, 'destinations':ways, **updates}).encode()
        result = _matrix(body(), points)
        self.assertEqual(result.durations, ((Decimal(0),Decimal('193.1')),(Decimal('720.3'),Decimal(0))))
        self.assertEqual(_matrix(body(durations=[[0,None],[None,0]]),points).durations[0][1], None)
        for raw in [body(fallback_speed_cells=[]), body(sources=[]),
                    body(destinations=[ways[0], {'location':[0.02,0.002],'distance':0}]),
                    body(durations=[[0,0],[1,0]]), body(durations=[[0,1.01],[1,0]]),
                    b'{"code":"Ok","code":"Ok"}']:
            self.assertEqual(_matrix(raw, points).state, 'invalid')

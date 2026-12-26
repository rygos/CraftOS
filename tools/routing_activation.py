"""Private operator activation of verified local regional routing packages.

Run only in an exclusive, network-isolated, operator-owned namespace. This
module is not an API or an authorization source. The existing public Monaco
profile remains independent. A future host adapter must authorize each use.
"""
from __future__ import annotations

from contextlib import contextmanager, nullcontext
from dataclasses import dataclass
from decimal import Decimal
from hashlib import sha256
from http.client import HTTPConnection, HTTPException
import math
import os
import re
from pathlib import Path
import socket
import stat
import subprocess
import tempfile
import threading
import time
from uuid import uuid4

from tools.routing_region import (Address, RegionError, FILES,
    MAX_MANIFEST, MAX_INDEX, MAX_PBF, MAX_GRAPH, MAX_PACKAGE, PROFILE, sha, open_region, parse,
    point, require, selected_package)

ROUTER_SHA = '2c8f3cf3a6f48f6b07cf9b39d3a93e76a6c5721e0e5d61048b2a46eb149e6d6c'
HOST = '127.0.0.1'
PORT = 5318
MAX_RESPONSE = 16384


@dataclass(frozen=True)
class Activation:
    profile: str
    revision: str
    instance: str

    def valid(self):
        return (isinstance(self.profile, str) and PROFILE.fullmatch(self.profile) is not None
                and sha(self.revision) and isinstance(self.instance, str)
                and re.fullmatch(r'[0-9a-f]{32}', self.instance, re.ASCII) is not None)


@dataclass(frozen=True)
class RegionInfo:
    # Metadata from the very same admitted snapshot, never its index or path.
    generation: Activation
    source_name: str
    source_version: str
    source_license: str


@dataclass(frozen=True)
class RegionStatus:
    state: str
    info: RegionInfo | None = None


@dataclass(frozen=True)
class Lookup:
    # Only the requested generation may be echoed; no point or alternate hit.
    state: str
    generation: Activation | None = None


@dataclass(frozen=True)
class Matrix:
    state: str
    durations: tuple[tuple[Decimal | None, ...], ...] | None = None


def _limit(name):
    return {'manifest.json': MAX_MANIFEST, 'addresses.json': MAX_INDEX,
            'region.osm.pbf': MAX_PBF}.get(name, MAX_GRAPH)


def _copy_package(source, destination):
    """Copy only ordinary fixed files, bounded; admit the *copied* bytes later."""
    root = os.open(source, os.O_RDONLY | os.O_DIRECTORY | os.O_NOFOLLOW)
    try:
        require(set(os.listdir(root)) == FILES, 'unexpected or missing package files')
        total = 0
        for name in sorted(FILES):
            fd = os.open(name, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK, dir_fd=root)
            try:
                before = os.fstat(fd)
                require(stat.S_ISREG(before.st_mode) and 0 < before.st_size <= _limit(name),
                        'invalid package file')
                total += before.st_size
                require(total <= MAX_PACKAGE, 'region too large')
                size = 0
                with os.fdopen(fd, 'rb', closefd=False) as inp, (destination / name).open('xb') as out:
                    while chunk := inp.read(1024 * 1024):
                        size += len(chunk)
                        require(size <= before.st_size, 'package file changed')
                        out.write(chunk)
                after = os.fstat(fd)
                require(size == before.st_size == after.st_size and
                        before.st_mtime_ns == after.st_mtime_ns and before.st_ctime_ns == after.st_ctime_ns,
                        'package file changed')
                (destination / name).chmod(0o400)
            finally:
                os.close(fd)
        require(set(os.listdir(root)) == FILES, 'package file set changed')
        destination.chmod(0o500)
    finally:
        os.close(root)


def _check_router(path):
    # The binary path is trusted operator configuration, never request input.
    # The enclosing source-build image also pins libraries and their SBOM.
    require(path.is_absolute(), 'absolute router path required')
    fd = os.open(path, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK)
    try:
        before = os.fstat(fd)
        require(stat.S_ISREG(before.st_mode) and 0 < before.st_size <= 64 * 1024 * 1024,
                'invalid router executable')
        with os.fdopen(fd, 'rb', closefd=False) as stream:
            digest = sha256()
            size = 0
            while chunk := stream.read(1024 * 1024):
                size += len(chunk)
                require(size <= before.st_size, 'router executable changed')
                digest.update(chunk)
        after = os.fstat(fd)
        require(size == before.st_size == after.st_size and
                before.st_mtime_ns == after.st_mtime_ns and before.st_ctime_ns == after.st_ctime_ns and
                digest.hexdigest() == ROUTER_SHA, 'router digest mismatch')
    finally:
        os.close(fd)


def _listening():
    try:
        with socket.create_connection((HOST, PORT), timeout=0.1):
            return True
    except ConnectionRefusedError:
        return False
    except OSError as err:
        raise RegionError('local transport unavailable') from err


def _distance(a, b):
    lat1, lat2 = math.radians(float(a.latitude)), math.radians(float(b.latitude))
    dlat = lat2 - lat1
    dlon = math.radians(float(b.longitude - a.longitude))
    h = math.sin(dlat / 2) ** 2 + math.cos(lat1) * math.cos(lat2) * math.sin(dlon / 2) ** 2
    return 6371000 * 2 * math.asin(min(1, math.sqrt(max(0, h))))


def _matrix(raw, points):
    try:
        body = parse(raw)
        require(isinstance(body, dict) and body.get('code') == 'Ok' and
                'fallback_speed_cells' not in body, 'invalid matrix')
        count = len(points)
        for name in ('sources', 'destinations'):
            ways = body.get(name)
            require(isinstance(ways, list) and len(ways) == count, 'missing waypoints')
            for way, original in zip(ways, points):
                require(isinstance(way, dict) and isinstance(way.get('location'), list) and
                        len(way['location']) == 2, 'invalid waypoint')
                snap = point(*way['location'])
                distance = way.get('distance')
                require(type(distance) in (int, Decimal) and 0 <= distance <= 60, 'invalid waypoint distance')
                require(_distance(original, snap) <= 60, 'waypoint outside snap radius')
        rows = body.get('durations')
        require(isinstance(rows, list) and len(rows) == count, 'invalid matrix rows')
        result = []
        for i, row in enumerate(rows):
            require(isinstance(row, list) and len(row) == count, 'invalid matrix columns')
            values = []
            for j, value in enumerate(row):
                if value is None and points[i] != points[j]:
                    values.append(None)
                    continue
                require(type(value) in (int, Decimal) and 0 <= value <= 86400,
                        'invalid duration')
                value = Decimal(value)
                require(value == value.quantize(Decimal('0.1')) and
                        (value == 0) == (points[i] == points[j]), 'invalid duration precision')
                values.append(value)
            result.append(tuple(values))
        return Matrix('complete', tuple(result))
    except (RegionError, ArithmeticError, TypeError, ValueError):
        return Matrix('invalid')


def _request(points):
    locations = ';'.join(f'{p.longitude:.7f},{p.latitude:.7f}' for p in points)
    radiuses = ';'.join('60' for _ in points)
    path = (f'/table/v1/driving/{locations}?annotations=duration&radiuses={radiuses}'
            '&skip_waypoints=false&generate_hints=false')
    # http.client is direct (no proxy, redirect, cookies, or arbitrary URL).
    connection = HTTPConnection(HOST, PORT, timeout=1)
    deadline = time.monotonic() + 2
    watchdog = None
    try:
        # Connect explicitly (literal loopback and bounded connect). The
        # standard HTTP parser has per-recv timeouts, not an absolute header
        # deadline. Keep the *exact* connected socket to interrupt a stalled
        # header or body even after HTTPConnection detaches it on close.
        connection.connect()
        sock = connection.sock
        remaining = deadline - time.monotonic()
        if sock is None or remaining <= 0:
            return Matrix('unavailable')

        def expire():
            try:
                sock.shutdown(socket.SHUT_RDWR)
            except OSError:
                pass  # The exact socket may already have closed normally.

        watchdog = threading.Timer(remaining, expire)
        watchdog.daemon = True
        try:
            watchdog.start()
        except RuntimeError:
            watchdog = None
            return Matrix('unavailable')
        connection.request('GET', path, headers={'Connection': 'close'})
        with connection.getresponse() as response:
            if time.monotonic() >= deadline:
                return Matrix('unavailable')
            media = response.headers.get_all('Content-Type') or []
            if (response.status != 200 or len(media) != 1 or not re.fullmatch(
                    r'application/json(?:[ \t]*;[ \t]*charset=(?:utf-8|"utf-8"))?', media[0], re.IGNORECASE | re.ASCII)):
                return Matrix('unavailable')
            data = bytearray()
            while len(data) <= MAX_RESPONSE:
                if time.monotonic() >= deadline:
                    return Matrix('unavailable')
                chunk = response.read1(min(4096, MAX_RESPONSE + 1 - len(data)))
                if not chunk:
                    break
                data.extend(chunk)
            if time.monotonic() >= deadline:
                return Matrix('unavailable')
            if len(data) > MAX_RESPONSE or response.length not in (0, None):
                return Matrix('invalid')
            return _matrix(bytes(data), points)
    except (OSError, HTTPException):
        return Matrix('unavailable')
    finally:
        # At most one watchdog per active read. Always cancel and join it;
        # never signal an unrelated or later generation's connection.
        if watchdog is not None:
            watchdog.cancel()
            watchdog.join()
        connection.close()


@contextmanager
def _generation_write(directory):
    """Serialize a switch with final consumption in the trusted client.

    Only the operator provisions this stable inode, never replace or create
    it from request data. Existing standalone graph tests have no client.
    """
    if directory is None:
        yield None
        return
    import fcntl

    require(directory.is_absolute(), "invalid regional directory")
    root = os.open(directory, os.O_DIRECTORY | os.O_RDONLY | os.O_NOFOLLOW)
    try:
        def owned(info, mode):
            return (info.st_uid == os.geteuid() == os.getuid() != 0 and
                    info.st_gid == os.getegid() == os.getgid() != 0 and info.st_mode == mode)

        require(owned(os.fstat(root), stat.S_IFDIR | 0o750), "invalid regional directory")
        fd = os.open("generation", os.O_WRONLY | os.O_NOFOLLOW | os.O_NONBLOCK, dir_fd=root)
        try:
            info = os.fstat(fd)
            require(owned(info, stat.S_IFREG | 0o640) and info.st_nlink == 1, "invalid generation file")
            end = time.monotonic() + 1
            while True:
                try:
                    fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
                    break
                except BlockingIOError:
                    require(time.monotonic() < end, "regional publication busy")
                    time.sleep(0.01)
            # Linearization point: a failed admission now also leaves no valid stamp.
            os.ftruncate(fd, 0)

            def publish(handle):
                require(handle.valid() and os.path.samestat(info, os.stat(
                    "generation", dir_fd=root, follow_symlinks=False)), "generation file changed")
                start = Path("/proc/self/stat").read_text(encoding="ascii").rsplit(")", 1)[1].split()[19]
                raw = (f"{os.getpid()}\n{start}\n{handle.profile}\n{handle.revision}\n"
                       f"{handle.instance}\n").encode("ascii")
                require(len(raw) <= 224 and os.write(fd, raw) == len(raw), "incomplete generation stamp")

            yield publish
        finally:
            os.close(fd)
    finally:
        os.close(root)


class RegionalRuntime:
    """Own exactly one graph process and its admitted immutable index.

    Callers never submit coordinates, endpoints, executable paths, or file
    names in a route request. The operator owns the namespace and supplies
    independent manifest pins. Switch revokes old handles before waiting for
    a bounded in-flight read; no old result can be released after activation.
    """
    def __init__(self, router: Path, *, publication_directory: Path | None = None):
        self._publication_directory = publication_directory
        self._router = router
        self._guard = threading.Lock()
        self._switch = threading.Lock()
        self._revoked = threading.Event()
        self._handle = self._region = self._child = self._stage = None

    def __enter__(self):
        return self

    def __exit__(self, *_):
        self.close()

    def _stop(self):
        self._handle = self._region = None
        if self._child is not None:
            child, self._child = self._child, None
            if child.poll() is None:
                child.terminate()
                try:
                    child.wait(timeout=3)
                except subprocess.TimeoutExpired:
                    child.kill()
                    child.wait(timeout=3)
            else:
                child.wait()
        if self._stage is not None:
            stage, self._stage = self._stage, None
            Path(stage.name).chmod(0o700)
            stage.cleanup()

    def close(self):
        with self._switch, _generation_write(self._publication_directory):
            self._revoked.set()
            with self._guard:
                self._stop()

    def activate(self, source: Path, profile: str, manifest_sha: str):
        return self._replace(nullcontext((source, profile, manifest_sha)))

    def activate_selected(self, root: Path) -> Activation | None:
        """Apply the operator selection, including an explicit disable."""
        return self._replace(selected_package(root))

    def _replace(self, selection):
        with self._switch, _generation_write(self._publication_directory) as publish:
            self._revoked.set()
            with self._guard:
                self._stop()  # No fallback to the old region even if new admission fails.
                try:
                    # Resolve only after revocation. Finish the selection recheck
                    # before unlocking the runtime for any status, lookup or matrix.
                    with selection as candidate:
                        if candidate is None:
                            return None
                        handle = self._start(*candidate)
                    if publish is not None:
                        publish(handle)
                    return handle
                except (OSError, RegionError, subprocess.SubprocessError) as err:
                    self._stop()
                    raise RegionError('regional activation unavailable') from err

    def _start(self, source, profile, manifest_sha):
        require(not _listening(), 'local router port already in use')
        _check_router(self._router)
        # Reject wrong pin before copying up to the package size limit.
        open_region(source, profile, manifest_sha)
        self._stage = tempfile.TemporaryDirectory(prefix='craftos-region-')
        path = Path(self._stage.name)
        _copy_package(source, path)
        region = open_region(path, profile, manifest_sha)
        # Both resolver and process now use exactly this private snapshot.
        self._child = subprocess.Popen([str(self._router), '--ip', HOST, '--port', str(PORT),
            '--threads', '1', '--algorithm', 'mld', '--max-table-size', '6',
            '--verbosity', 'NONE', str(path / 'region.osrm')], stdin=subprocess.DEVNULL,
            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, env={'LC_ALL': 'C'},
            start_new_session=True)
        end = time.monotonic() + 10
        while time.monotonic() < end:
            require(self._child.poll() is None, 'router failed to start')
            if _listening():
                require(self._child.poll() is None, 'router failed to start')
                self._region = region
                self._handle = Activation(profile, manifest_sha, uuid4().hex)
                self._revoked = threading.Event()
                return self._handle
            time.sleep(0.05)
        raise RegionError('router did not become ready')

    def _current(self, handle):
        return (handle is not None and handle == self._handle and self._region is not None and
                self._child is not None and self._child.poll() is None and not self._revoked.is_set())

    def status(self):
        """Describe only the live private activation; not an authorization API."""
        with self._guard:
            handle = self._handle
            if not self._current(handle):
                return RegionStatus('unavailable')
            region = self._region
            info = RegionInfo(handle, region.source_name, region.source_version, region.source_license)
            return RegionStatus('complete', info) if self._current(handle) else RegionStatus('unavailable')

    def lookup(self, handle: Activation, address: Address):
        """One exact key on the current handle, never coordinates or a list."""
        with self._guard:
            current = self._handle
            if not self._current(current):
                return Lookup('unavailable')
            if type(handle) is not Activation or not handle.valid():
                return Lookup('invalid')
            if handle != current:
                return Lookup('stale')
            if type(address) is not Address:
                return Lookup('invalid')
            match = self._region.exact(handle.profile, handle.revision, address)
            return Lookup(match.state, handle) if self._current(handle) else Lookup('unavailable')

    def matrix(self, handle: Activation, addresses: tuple[Address, ...]):
        with self._guard:
            if not self._current(handle):
                return Matrix('unavailable')
            if not isinstance(addresses, tuple) or not 2 <= len(addresses) <= 6 or not all(
                    isinstance(a, Address) for a in addresses):
                return Matrix('invalid')
            points = []
            for address in addresses:
                match = self._region.exact(handle.profile, handle.revision, address)
                if match.state != 'complete':
                    return Matrix(match.state)
                points.append(match.point)
            result = _request(points)
            return result if self._current(handle) else Matrix('unavailable')

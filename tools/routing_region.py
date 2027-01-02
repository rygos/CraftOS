"""Offline admission checks for a locally built OSRM regional package.

The expected manifest hash is an *independent* operator pin, not a value
learned from the package. This is not a router, a source-provenance signature,
or a claim that arbitrary graph bytes are valid OSRM data.
"""

from __future__ import annotations

from contextlib import contextmanager
from dataclasses import dataclass
from datetime import date
from decimal import Decimal
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import stat
from types import MappingProxyType
from typing import Mapping
import unicodedata


GRAPH_SUFFIXES = frozenset("""
    fileIndex mldgr tld cnbg_to_ebg enw ramIndex timestamp restrictions
    maneuver_overrides turn_weight_penalties datasource_names cells properties
    nbg_nodes names ebg turn_duration_penalties geometry icd tls turn_penalties_index
    partition cnbg cell_metrics ebg_nodes edges
""".split())
GRAPH_FILES = frozenset("region.osrm." + suffix for suffix in GRAPH_SUFFIXES)
FILES = GRAPH_FILES | {"manifest.json", "region.osm.pbf", "addresses.json"}
MAX_MANIFEST = 32 * 1024
MAX_INDEX = 16 * 1024 * 1024
MAX_PBF = 256 * 1024 * 1024
MAX_GRAPH = 512 * 1024 * 1024
MAX_PACKAGE = 2 * 1024 * 1024 * 1024
MAX_ADDRESSES = 100_000
ROUTER = "osrm-backend 26.5.0+dfsg1-3"
PROFILE = re.compile(r"[a-z0-9][a-z0-9-]{0,62}[a-z0-9]", re.ASCII)
SHA = re.compile(r"[0-9a-f]{64}", re.ASCII)


class RegionError(ValueError):
    """Invalid or inconsistent local package; never silently substitute one."""


def require(condition, message):
    if not condition:
        raise RegionError(message)


def sha(value):
    return isinstance(value, str) and SHA.fullmatch(value) is not None


def fields(value, expected):
    require(isinstance(value, dict) and value.keys() == set(expected), "unexpected object fields")


def json_object(pairs):
    value = {}
    for key, item in pairs:
        require(key not in value, "duplicate JSON property")
        value[key] = item
    return value


def parse(raw):
    try:
        return json.loads(raw.decode("utf-8"), object_pairs_hook=json_object,
                          parse_float=Decimal, parse_constant=lambda _: require(False, "nonfinite JSON"))
    except (UnicodeError, ValueError, RecursionError, ArithmeticError) as error:
        raise RegionError("invalid package JSON") from error


def field(value, maximum):
    return (isinstance(value, str) and 0 < len(value) <= maximum and value == value.strip()
            and unicodedata.normalize("NFC", value) == value
            and all(not unicodedata.category(char).startswith("C") for char in value))


@dataclass(frozen=True)
class Address:
    postcode: str
    city: str
    street: str
    house_number: str

    def valid(self):
        return all(field(value, limit) for value, limit in
                   ((self.postcode, 12), (self.city, 120), (self.street, 120), (self.house_number, 16)))


@dataclass(frozen=True)
class Point:
    longitude: Decimal
    latitude: Decimal


@dataclass(frozen=True)
class Match:
    state: str
    point: Point | None = None


@dataclass(frozen=True)
class Region:
    profile: str
    revision: str  # Full externally pinned manifest SHA-256, not just a reusable regional name.
    source_version: str
    address_count: int
    _index: Mapping[Address, Point | None]
    source_name: str
    source_license: str

    def exact(self, profile: str, revision: str, address: Address) -> Match:
        """One exact key; no listing, fuzzy matching, truncation or hidden first result.

        None denotes multiple rows, including two distinct OSM nodes at the same
        coordinates. A caller must first authorize the request and its scope.
        """
        if self.profile != profile or self.revision != revision or not address.valid():
            return Match("invalid")
        if address not in self._index:
            return Match("missing")
        point = self._index[address]
        return Match("complete", point) if point is not None else Match("ambiguous")


def number(value, lower, upper):
    require(type(value) in (int, Decimal) and lower <= value <= upper, "coordinate out of bounds")
    value = Decimal(value)
    require(-7 <= value.as_tuple().exponent <= 3, "coordinate precision")
    return value


def point(longitude, latitude):
    return Point(number(longitude, -180, 180), number(latitude, -90, 90))


def load_bytes(directory, name, maximum, expected=None, keep=False):
    """Read bounded ordinary files from a trusted read-only directory.

    Use directory-relative no-follow opens; even a manifest never supplies an
    arbitrary file name. Hash streamed contents; reject changes during reading.
    """
    fd = os.open(name, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK, dir_fd=directory)
    try:
        before = os.fstat(fd)
        require(stat.S_ISREG(before.st_mode) and 0 < before.st_size <= maximum, "invalid package file")
        with os.fdopen(fd, "rb", closefd=False) as stream:
            digest = hashlib.sha256()
            buffer = bytearray() if keep else None
            size = 0
            while chunk := stream.read(1024 * 1024):
                size += len(chunk)
                require(size <= maximum, "package file too large")
                digest.update(chunk)
                if buffer is not None:
                    buffer.extend(chunk)
            after = os.fstat(fd)
            require(size == before.st_size == after.st_size and
                    before.st_mtime_ns == after.st_mtime_ns and before.st_ctime_ns == after.st_ctime_ns,
                    "package file modified")
            require(expected is None or digest.hexdigest() == expected, "package digest mismatch")
            return (bytes(buffer) if buffer is not None else None), size
    finally:
        os.close(fd)


def open_region(path: Path, expected_profile: str, expected_manifest_sha: str) -> Region:
    """Verify one explicitly selected, immutable package; return a bounded exact index.

    No installation, graph activation or network access occurs. A subsequent
    deployment must bind its actual read-only OSRM graph to the same pin.
    """
    require(isinstance(expected_profile, str) and PROFILE.fullmatch(expected_profile)
            and sha(expected_manifest_sha), "explicit profile and manifest digest required")
    try:
        directory = os.open(path, os.O_RDONLY | os.O_DIRECTORY | os.O_NOFOLLOW)
        try:
            return load_region(directory, expected_profile, expected_manifest_sha)
        finally:
            os.close(directory)
    except OSError as error:
        raise RegionError("package unavailable") from error


def load_region(directory, profile, manifest_sha):
    require(set(os.listdir(directory)) == FILES, "unexpected or missing package files")
    raw, total = load_bytes(directory, "manifest.json", MAX_MANIFEST, manifest_sha, keep=True)
    manifest = parse(raw)
    fields(manifest, {"schema", "profile", "source", "bounds", "index_sha256", "graph"})
    require(type(manifest["schema"]) is int and manifest["schema"] == 1 and
            manifest["profile"] == profile, "profile or schema mismatch")
    source = manifest["source"]
    fields(source, {"name", "version", "original_sha256", "filtered_pbf_sha256", "license"})
    require(field(source["name"], 120) and field(source["version"], 10) and
            sha(source["original_sha256"]) and sha(source["filtered_pbf_sha256"]) and
            source["license"] in ("ODbL-1.0", "synthetic"), "invalid source information")
    try:
        require(date.fromisoformat(source["version"]).isoformat() == source["version"], "invalid date")
    except ValueError as error:
        raise RegionError("invalid source date") from error
    bounds = manifest["bounds"]
    fields(bounds, {"west", "south", "east", "north"})
    southwest, northeast = point(bounds["west"], bounds["south"]), point(bounds["east"], bounds["north"])
    require(southwest.longitude < northeast.longitude and southwest.latitude < northeast.latitude,
            "invalid regional bounds")
    graph = manifest["graph"]
    fields(graph, {"router", "algorithm", "profile", "filtered_pbf_sha256", "files"})
    require(graph["router"] == ROUTER and graph["algorithm"] == "mld" and graph["profile"] == "car"
            and graph["filtered_pbf_sha256"] == source["filtered_pbf_sha256"], "graph source/version mismatch")
    fields(graph["files"], GRAPH_FILES)
    require(all(sha(digest) for digest in graph["files"].values()) and sha(manifest["index_sha256"]),
            "invalid artifact digest")

    _, size = load_bytes(directory, "region.osm.pbf", MAX_PBF, source["filtered_pbf_sha256"])
    total += size
    for name in sorted(GRAPH_FILES):
        _, size = load_bytes(directory, name, MAX_GRAPH, graph["files"][name])
        total += size
        require(total <= MAX_PACKAGE, "region too large")
    raw, size = load_bytes(directory, "addresses.json", MAX_INDEX, manifest["index_sha256"], keep=True)
    require(total + size <= MAX_PACKAGE, "region too large")
    data = parse(raw)
    fields(data, {"filtered_pbf_sha256", "addresses"})
    require(data["filtered_pbf_sha256"] == source["filtered_pbf_sha256"], "index source mismatch")
    rows = data["addresses"]
    require(isinstance(rows, list) and 0 < len(rows) <= MAX_ADDRESSES, "address count limit")
    index = {}
    for row in rows:
        fields(row, {"postcode", "city", "street", "house_number", "longitude", "latitude"})
        address = Address(row["postcode"], row["city"], row["street"], row["house_number"])
        require(address.valid(), "invalid address")
        location = point(row["longitude"], row["latitude"])
        require(southwest.longitude <= location.longitude <= northeast.longitude and
                southwest.latitude <= location.latitude <= northeast.latitude, "outside regional bounds")
        index[address] = None if address in index else location
    # The directory must remain immutable through service lifetime; this check
    # also detects a changed directory entry set during the admission read.
    require(set(os.listdir(directory)) == FILES, "package file set changed")
    return Region(profile, manifest_sha, source["version"], len(rows), MappingProxyType(index),
                  source["name"], source["license"])


@contextmanager
def _operator_directory(path):
    """Pin an absolute Linux directory without following any path symlink."""
    require(path.is_absolute() and path.anchor == "/" and ".." not in path.parts, "invalid selection directory")
    flags = os.O_RDONLY | os.O_DIRECTORY | os.O_NOFOLLOW
    directory = os.open("/", flags)
    try:
        for part in path.parts[1:]:
            parent = os.fstat(directory)
            # A sticky shared parent such as /tmp protects each child entry
            # only when both parent and child have trusted owners.
            require(parent.st_uid in (0, os.geteuid()) and
                    (not parent.st_mode & 0o022 or parent.st_mode & stat.S_ISVTX),
                    "unprotected selection path")
            child = os.open(part, flags, dir_fd=directory)
            os.close(directory)
            directory = child
        info = os.fstat(directory)
        require(info.st_uid == os.geteuid() and stat.S_IMODE(info.st_mode) in (0o500, 0o700),
                "private selection directory required")
        yield directory
    finally:
        os.close(directory)


def _identity(info):
    return info.st_dev, info.st_ino, info.st_ctime_ns


def _selection(directory):
    # No user-supplied filenames. The policy must come from the operator,
    # separately from the graph build. Never learn a pin from the package.
    name = "selection.json"
    before = os.stat(name, dir_fd=directory, follow_symlinks=False)
    require(stat.S_ISREG(before.st_mode) and before.st_uid == os.geteuid()
            and stat.S_IMODE(before.st_mode) == 0o400 and before.st_nlink == 1,
            "private read-only selection required")
    raw, _ = load_bytes(directory, name, 1024, keep=True)
    require(_identity(before) == _identity(os.stat(name, dir_fd=directory, follow_symlinks=False)),
            "selection changed")
    return _identity(os.fstat(directory)), _identity(before), raw


@contextmanager
def selected_package(root: Path):
    """One explicit operator switch. Keep the directory pinned through admission."""
    try:
        with _operator_directory(root) as directory:
            snapshot = _selection(directory)
            policy = parse(snapshot[2])
            require(isinstance(policy, dict) and type(policy.get("schema")) is int and policy["schema"] == 1
                    and type(policy.get("enabled")) is bool, "invalid selection")
            if policy["enabled"]:
                fields(policy, ("schema", "enabled", "profile", "manifest_sha256"))
                profile, pin = policy["profile"], policy["manifest_sha256"]
                require(isinstance(profile, str) and PROFILE.fullmatch(profile) and sha(pin),
                        "invalid operator pin")
                # open_region and _copy_package open the final component with O_NOFOLLOW.
                yield Path("/proc/self/fd") / str(directory) / "package", profile, pin
            else:
                fields(policy, ("schema", "enabled"))
                yield None
            # Re-open the operator path as well, detecting replacement of a parent.
            with _operator_directory(root) as current:
                require(_selection(current) == snapshot, "selection changed during admission")
    except OSError as error:
        raise RegionError("selection unavailable") from error


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("package", type=Path, nargs="?")
    parser.add_argument("--profile")
    parser.add_argument("--manifest-sha256")
    parser.add_argument("--selection", type=Path, action="append",
                        help="Check a private operator directory without starting OSRM")
    args = parser.parse_args()
    try:
        if args.selection is not None:
            if any(value is not None for value in (args.package, args.profile, args.manifest_sha256)):
                parser.error("--selection cannot be combined with package, profile or digest overrides")
            if len(args.selection) != 1:
                parser.error("exactly one selection directory required")
            with selected_package(args.selection[0]) as selected:
                region = open_region(*selected) if selected else None
            if region is None:
                print("Regional routing disabled by selection. No activation.")
                return
        else:
            if args.package is None or args.profile is None or args.manifest_sha256 is None:
                parser.error("package, --profile and --manifest-sha256 required")
            region = open_region(args.package, args.profile, args.manifest_sha256)
    except RegionError as error:
        parser.exit(1, f"Region rejected: {error}\n")
    print(f"Verified package {region.profile} {region.revision} ({region.address_count} address rows); not activated.")


if __name__ == "__main__":
    main()

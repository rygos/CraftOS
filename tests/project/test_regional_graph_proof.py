"""Reproducible regional coverage fixture and fail-closed proof validation."""

import hashlib
import importlib.util
import json
from pathlib import Path
import struct
import subprocess
import unittest

from tests.integration.regional_graph_proof import FIXTURE, FILES, ROUTER, verify_proof


spec = importlib.util.spec_from_file_location("regional_fixture", FIXTURE.parent / "regional_fixture.py")
fixture = importlib.util.module_from_spec(spec)
spec.loader.exec_module(fixture)


# Independent, small protobuf reader for these synthetic uncompressed fixture
# bytes. The actual OSRM native parser is exercised separately in the graph stage.
def varint(data, position):
    value, shift = 0, 0
    while position < len(data) and shift < 70:
        byte = data[position]
        position += 1
        value |= (byte & 127) << shift
        if byte < 128:
            return value, position
        shift += 7
    raise ValueError("invalid varint")


def fields(data):
    position = 0
    result = {}
    while position < len(data):
        key, position = varint(data, position)
        tag, wire = key >> 3, key & 7
        value, position = varint(data, position)
        if wire == 2:
            if position + value > len(data):
                raise ValueError("truncated field")
            value, position = data[position:position + value], position + value
        elif wire != 0:
            raise ValueError("unexpected wire type")
        result.setdefault(tag, []).append(value)
    return result


def unzigzag(value):
    return (value >> 1) ^ -(value & 1)


def packed(data):
    position = 0
    result = []
    while position < len(data):
        value, position = varint(data, position)
        result.append(value)
    return result


def read_pbf(data):
    position = 0
    blocks = {}
    while position < len(data):
        size, = struct.unpack_from(">I", data, position)
        position += 4
        header = fields(data[position:position + size])
        position += size
        length, = header[3]
        kind, = header[1]
        blob = fields(data[position:position + length])
        position += length
        blocks[kind] = fields(blob[1][0])
    if blocks[b"OSMHeader"][4] != [b"OsmSchema-V0.6"]:
        raise ValueError("wrong feature")
    block = blocks[b"OSMData"]
    strings = [item.decode() for item in fields(block[1][0])[1]]

    def tags(item):
        if 2 not in item:
            return {}
        return {strings[key]: strings[value] for key, value in zip(packed(item[2][0]), packed(item[3][0]))}

    nodes, ways = {}, {}
    for group in block[2]:
        group = fields(group)
        for node in group.get(1, []):
            raw = fields(node)
            nodes[unzigzag(raw[1][0])] = ((unzigzag(raw[9][0]), unzigzag(raw[8][0])), tags(raw))
        for way in group.get(3, []):
            raw = fields(way)
            refs, current = [], 0
            for delta in packed(raw[8][0]):
                current += unzigzag(delta)
                refs.append(current)
            ways[raw[1][0]] = (tuple(refs), tags(raw))
    return nodes, ways


def proof(covered="100 450", clipped="450 450", negative="null"):
    lines = ["schema=2", f"router_sha256={ROUTER}", f"covered={covered}", f"clipped={clipped}",
             "snap_verified=both-arrays-at-1m", "missing=NoSegment",
             f"disconnected={negative}", "stopped=unavailable"]
    return ("\n".join(lines) + "\n" + (FIXTURE / "SHA256SUMS").read_text()).encode("ascii")


class RegionalGraphProofTests(unittest.TestCase):
    def test_fixtures_are_reproducible_small_and_independently_decoded(self):
        for name, data in fixture.fixture_files().items():
            self.assertEqual((FIXTURE / name).read_bytes(), data, name)
            self.assertLess(len(data), 1024)
        control_nodes, control_ways = read_pbf((FIXTURE / "covered.osm.pbf").read_bytes())
        clipped_nodes, clipped_ways = read_pbf((FIXTURE / "clipped.osm.pbf").read_bytes())
        self.assertEqual(set(control_nodes) - set(clipped_nodes), {7, 8})
        self.assertEqual(set(control_ways) - set(clipped_ways), {105})
        self.assertEqual(control_ways[105][0], (2, 7, 8, 3))
        self.assertEqual(control_ways[105][1]["oneway"], "yes")
        self.assertEqual(control_ways[105][1]["maxspeed"], "90")
        for identifier, name in ((101, "QA approach A"), (102, "QA approach B"), (104, "QA island")):
            self.assertEqual(control_ways[identifier][1]["name"], name)
        for identifier, value in clipped_ways.items():
            self.assertEqual(control_ways[identifier], value)
        for identifier, value in clipped_nodes.items():
            self.assertEqual(control_nodes[identifier], value)
        self.assertTrue(all(fixture.inside(value[0]) for value in clipped_nodes.values()))
        self.assertFalse(fixture.inside(control_nodes[7][0]))
        self.assertEqual(control_nodes[7][1]["addr:street"], "Aussenweg")

    def test_address_index_excludes_outside_even_when_graph_contains_it(self):
        indexes = []
        for name in ("covered", "clipped"):
            pbf = (FIXTURE / f"{name}.osm.pbf").read_bytes()
            index = json.loads((FIXTURE / f"{name}.addresses.json").read_bytes())
            self.assertEqual(index["filtered_pbf_sha256"], hashlib.sha256(pbf).hexdigest())
            self.assertEqual([(row["street"], row["house_number"]) for row in index["addresses"]],
                             [("Innenweg", "1"), ("Innenweg", "2")])
            nodes, _ = read_pbf(pbf)
            for identifier, row in zip((1, 4), index["addresses"]):
                point = nodes[identifier][0]
                self.assertEqual((row["longitude"], row["latitude"]),
                                 tuple(coordinate / fixture.SCALE for coordinate in point))
            indexes.append(index)
        self.assertEqual(indexes[0]["addresses"], indexes[1]["addresses"])
        self.assertNotEqual(indexes[0]["filtered_pbf_sha256"], indexes[1]["filtered_pbf_sha256"])

    def test_runtime_evidence_verification_is_bounded_and_directional(self):
        self.assertEqual(verify_proof(proof()), ((100, 450), (450, 450)))

        for data in (
            proof(covered="500 450"),
            proof(covered="100 100"),
            proof(covered="100 450", clipped="450 500"),
            proof(covered="0 450"),
            proof(covered="NaN 450"),
            proof(negative="estimated"),
            proof(negative="NoTable"),  # no returned waypoints to certify disconnected snap
            proof().replace(b"schema=2", b"schema=1"),
            proof().replace(b"snap_verified=both-arrays-at-1m", b"snap_verified=unchecked"),
            proof().replace(b"missing=NoSegment", b"missing=Ok"),
            proof().replace(b"stopped=unavailable", b"stopped=complete"),
            proof().replace(ROUTER.encode(), b"0" * 64),
            proof() + b"extra\n",
            b"x" * 1025,
            proof().replace((FIXTURE / FILES[0]).name.encode(), b"foreign.json"),
        ):
            with self.subTest(data=data[:100]), self.assertRaises((ValueError, UnicodeError)):
                verify_proof(data)

    def test_netless_probe_requires_structured_waypoint_parser_and_self_tests(self):
        shell = FIXTURE / "prove.sh"
        subprocess.run(["bash", "-n", str(shell)], check=True)
        script = shell.read_text()
        # The structured parser's executable self-tests run in the actual
        # graph stage with pinned RapidJSON. No shell regex can stand in for
        # returned waypoints, and no response body may leave the proof stage.
        self.assertIn("g++ -std=c++17 -O2 -Wall -Wextra verify_table.cpp -o verify_table", script)
        self.assertIn("./verify_table self-test", script)
        self.assertIn('radiuses=60;60&skip_waypoints=false&generate_hints=false', script)
        self.assertIn('check_table connected "$result"', script)
        self.assertIn('check_table disconnected "$response"', script)
        self.assertIn('check_table missing "$response"', script)
        self.assertIn("snap_verified=both-arrays-at-1m", script)
        self.assertNotIn("fallback_speed=", script)
        self.assertNotIn('skip_waypoints=true', script)


if __name__ == "__main__":
    unittest.main()

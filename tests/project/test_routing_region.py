"""Offline admission, exact matching and generation isolation for regional packages."""

from copy import deepcopy
import hashlib
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from tools.routing_region import Address, GRAPH_FILES, RegionError, ROUTER, open_region


def digest(data):
    return hashlib.sha256(data).hexdigest()


def json_bytes(data):
    return json.dumps(data, ensure_ascii=False).encode("utf-8")


class RoutingRegionTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.a = self.root / "a"
        self.b = self.root / "b"
        self.address = Address("20095", "Hamburg", "Teststraße", "8")
        self.extra = Address("20095", "Hamburg", "Teststraße", "9")
        self.a_pin, self.a_manifest, self.a_index = self.make(self.a, "hamburg-test", 10.1)
        self.b_pin, self.b_manifest, self.b_index = self.make(self.b, "hamburg-test", 10.2)

    def write(self, folder, name, data):
        (folder / name).write_bytes(data)
        return digest(data)

    def make(self, folder, profile, longitude):
        folder.mkdir()
        # Explicitly synthetic byte fixtures: hashing is verified, not OSRM parsing.
        source = self.write(folder, "region.osm.pbf", f"synthetic PBF {longitude}".encode())
        index = {"filtered_pbf_sha256": source, "addresses": [
            {"postcode": "20095", "city": "Hamburg", "street": "Teststraße",
             "house_number": "8", "longitude": longitude, "latitude": 53.55},
            {"postcode": "20095", "city": "Hamburg", "street": "Teststraße",
             "house_number": "9", "longitude": 10.0, "latitude": 53.51}]}
        manifest = {"schema": 1, "profile": profile,
                    "source": {"name": "Synthetic QA", "version": "2026-01-01",
                               "original_sha256": digest(b"synthetic"),
                               "filtered_pbf_sha256": source, "license": "synthetic"},
                    "bounds": {"west": 9.0, "south": 53.0, "east": 11.0, "north": 54.0},
                    "index_sha256": self.write(folder, "addresses.json", json_bytes(index)),
                    "graph": {"router": ROUTER, "algorithm": "mld", "profile": "car",
                              "filtered_pbf_sha256": source,
                              "files": {name: self.write(folder, name, f"graph {name} {source}".encode())
                                        for name in sorted(GRAPH_FILES)}}}
        pin = self.write(folder, "manifest.json", json_bytes(manifest))
        return pin, manifest, index

    def load(self, folder=None, pin=None, profile="hamburg-test"):
        return open_region(folder or self.a, profile, pin or self.a_pin)

    def repin(self, manifest=None, index=None):
        manifest = deepcopy(self.a_manifest if manifest is None else manifest)
        if index is not None:
            manifest["index_sha256"] = self.write(self.a, "addresses.json", json_bytes(index))
        return self.write(self.a, "manifest.json", json_bytes(manifest))

    def test_exact_and_immutable_generation(self):
        first, second = self.load(), self.load(self.b, self.b_pin)
        self.assertEqual(first.address_count, 2)
        self.assertEqual("complete", first.exact(first.profile, first.revision, self.address).state)
        self.assertNotEqual(first.exact(first.profile, first.revision, self.address).point,
                            second.exact(second.profile, second.revision, self.address).point)
        self.assertEqual("invalid", second.exact(first.profile, first.revision, self.address).state)
        self.assertEqual("invalid", second.exact("foreign-test", second.revision, self.address).state)
        self.assertEqual("missing", first.exact(first.profile, first.revision,
                                                Address("20096", "Hamburg", "Teststraße", "8")).state)
        self.assertEqual("missing", first.exact(first.profile, first.revision,
                                                Address("20095", "Hamburg", "teststraße", "8")).state)
        self.assertEqual("missing", first.exact(first.profile, first.revision,
                                                Address("20095", "Berlin", "Teststraße", "8")).state)
        self.assertEqual("invalid", first.exact(first.profile, first.revision,
                                                Address("20095", "", "Teststraße", "8")).state)

    def test_ambiguity_even_when_same_coordinates_and_city_is_part_of_identity(self):
        records = self.a_index["addresses"]
        records.extend([deepcopy(records[0]), {**records[1], "city": "Testort"}])
        pin = self.repin(index=self.a_index)
        region = self.load(pin=pin)
        self.assertEqual("ambiguous", region.exact(region.profile, pin, self.address).state)
        self.assertIsNone(region.exact(region.profile, pin, self.address).point)
        self.assertEqual("complete", region.exact(region.profile, pin, self.extra).state)
        self.assertEqual("complete", region.exact(region.profile, pin,
                                                 Address("20095", "Testort", "Teststraße", "9")).state)

    def test_manifest_digest_is_independent_pin(self):
        with self.assertRaises(RegionError):
            self.load(pin=self.b_pin)
        with self.assertRaises(RegionError):
            self.load(profile="foreign-test")
        with self.assertRaises(RegionError):
            self.load(profile="../hamburg-test")
        with self.assertRaises(RegionError):
            self.load(pin="x")
        with self.assertRaises(RegionError):
            self.load(self.b, self.a_pin)

    def test_mismatched_artifacts_fail_even_if_other_files_remain_valid(self):
        for name in ("region.osm.pbf", "addresses.json", "region.osrm.cells"):
            with self.subTest(name=name):
                original = (self.a / name).read_bytes()
                (self.a / name).write_bytes((self.b / name).read_bytes())
                with self.assertRaisesRegex(RegionError, "digest mismatch"):
                    self.load()
                (self.a / name).write_bytes(original)

    def test_explicit_graph_version_and_source_binding(self):
        for field, invalid in (("router", "different"), ("algorithm", "ch"), ("profile", "foot"),
                               ("filtered_pbf_sha256", "0" * 64)):
            with self.subTest(field=field):
                manifest = deepcopy(self.a_manifest)
                manifest["graph"][field] = invalid
                with self.assertRaisesRegex(RegionError, "graph source/version mismatch"):
                    self.load(pin=self.repin(manifest))
        self.a_index["filtered_pbf_sha256"] = "0" * 64
        with self.assertRaisesRegex(RegionError, "index source mismatch"):
            self.load(pin=self.repin(index=self.a_index))

    def test_missing_extra_and_symlink_files_rejected(self):
        graph = self.a / "region.osrm.cells"
        data = graph.read_bytes()
        graph.unlink()
        with self.assertRaises(RegionError):
            self.load()
        graph.symlink_to(self.b / graph.name)
        with self.assertRaises(RegionError):
            self.load()
        graph.unlink()
        graph.write_bytes(data)
        (self.a / "region.osrm.other").touch()
        with self.assertRaises(RegionError):
            self.load()

    def test_duplicate_fields_and_invalid_addresses_or_coordinates(self):
        original = (self.a / "manifest.json").read_bytes()
        raw = original.replace(b'"schema": 1', b'"schema": 1, "schema": 1')
        with self.assertRaises(RegionError):
            self.load(pin=self.write(self.a, "manifest.json", raw))
        for field, invalid in (("latitude", 54.1), ("longitude", 181), ("longitude", 10.12345678),
                               ("city", " "), ("street", "x" * 121), ("house_number", "8\n"),
                               ("postcode", None), ("longitude", True)):
            with self.subTest(field=field):
                index = deepcopy(self.a_index)
                index["addresses"][0][field] = invalid
                with self.assertRaises(RegionError):
                    self.load(pin=self.repin(index=index))

    def test_all_size_and_row_caps_reject_oversized_packages(self):
        for limit in ("MAX_MANIFEST", "MAX_INDEX", "MAX_PBF", "MAX_GRAPH",
                      "MAX_PACKAGE", "MAX_ADDRESSES"):
            with self.subTest(limit=limit), patch("tools.routing_region." + limit, 1):
                with self.assertRaises(RegionError):
                    self.load()

    def test_directory_and_fifo_are_not_admitted_as_graph_file(self):
        graph = self.a / "region.osrm.cells"
        graph.unlink()
        graph.mkdir()
        with self.assertRaises(RegionError):
            self.load()
        graph.rmdir()
        os.mkfifo(graph)
        with self.assertRaises(RegionError):
            self.load()

    def test_missing_graph_manifest_entry_and_unexpected_schema_field(self):
        manifest = deepcopy(self.a_manifest)
        manifest["graph"]["files"].pop("region.osrm.cells")
        with self.assertRaises(RegionError):
            self.load(pin=self.repin(manifest))
        manifest = deepcopy(self.a_manifest)
        manifest["url"] = "https://invalid.example/"
        with self.assertRaises(RegionError):
            self.load(pin=self.repin(manifest))


if __name__ == "__main__":
    unittest.main()

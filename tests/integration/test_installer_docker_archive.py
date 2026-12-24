#!/usr/bin/env python3
"""Synthetic archive-projection fixtures; no engine or real artifact needed."""
import copy
import hashlib
import io
import json
import os
from pathlib import Path
import tarfile
import tempfile
import unittest

import installer_docker_archive as archive

REV = "a" * 40
TAG = "localhost/craftos-host:" + REV


def encoded(value):
    return json.dumps(value, separators=(",", ":"), sort_keys=True).encode("utf-8")


def sha(data):
    return hashlib.sha256(data).hexdigest()


def layer(value):
    target = io.BytesIO()
    with tarfile.open(fileobj=target, mode="w:", format=tarfile.USTAR_FORMAT) as out:
        item = tarfile.TarInfo("fixed")
        item.size = len(value)
        out.addfile(item, io.BytesIO(value))
    return target.getvalue()


def regular(name, data):
    return (name, b"0", "", data, 0o444, {})


def symbolic(name, target):
    return (name, b"2", target, b"", 0, {})


def valid_members():
    contents = [layer(b"synthetic first"), layer(b"synthetic second")]
    digests = ["sha256:" + sha(data) for data in contents]
    physical = [digest[7:] + ".tar" for digest in digests]
    config = {"architecture": "amd64", "os": "linux",
              "config": {"Labels": {"org.opencontainers.image.revision": REV}},
              "rootfs": {"type": "layers", "diff_ids": digests}}
    raw = encoded(config)
    backend = sha(raw)
    members = [regular(name, data) for name, data in zip(physical, contents)]
    members.append(regular(backend + ".json", raw))
    legacy_ids = ["b" * 64, "c" * 64]
    for index, (layer_id, name) in enumerate(zip(legacy_ids, physical)):
        prefix = layer_id + "/"
        legacy = {"id": layer_id}
        if index:
            legacy["parent"] = legacy_ids[index - 1]
            legacy.update({field: config.get(field) for field in archive.TOP_FIELDS})
        members += [symbolic(prefix + "layer.tar", "../" + name),
                    regular(prefix + "VERSION", b"1.0"), regular(prefix + "json", encoded(legacy))]
    members += [regular("manifest.json", encoded([{"Config": backend + ".json", "RepoTags": [TAG], "Layers": physical}])),
                regular("repositories", encoded({"localhost/craftos-host": {REV: legacy_ids[-1]}}))]
    return members, backend, digests


def pack(root, members, *, pax=False):
    path = root / "backend-docker.tar"
    with path.open("xb") as target, tarfile.open(fileobj=target, mode="w:",
                                                format=tarfile.PAX_FORMAT if pax else tarfile.USTAR_FORMAT) as out:
        for name, kind, link, data, mode, headers in members:
            item = tarfile.TarInfo(name)
            item.type, item.linkname, item.mode, item.size = kind, link, mode, len(data)
            item.pax_headers = headers
            out.addfile(item, io.BytesIO(data) if kind == b"0" else None)
    return path


def replace_member(members, index, *, name=None, kind=None, link=None, data=None, mode=None, headers=None):
    original = members[index]
    members[index] = tuple(old if new is None else new for old, new in zip(original, (name, kind, link, data, mode, headers)))


def edit_json(members, index, change):
    value = json.loads(members[index][3])
    change(value)
    replace_member(members, index, data=encoded(value))


class ProjectionFixtures(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix="docker-archive-fixture-")
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name).resolve()
        os.chmod(self.root, 0o700)
        self.members, self.backend, self.layers = valid_members()
        self.output = self.root / "backend-docker-verified.tar"

    def run_projection(self, path, digest=None):
        return archive.project(self.root, digest or sha(path.read_bytes()), self.backend, REV)

    def rejected(self, members=None, *, pax=False, stage=None, modify=None, digest=None):
        path = pack(self.root, members if members is not None else self.members, pax=pax)
        if modify:
            modify(path)
        with self.assertRaises(archive.ArchiveError) as error:
            self.run_projection(path, digest)
        if stage:
            self.assertEqual(str(error.exception), stage)
        self.assertFalse(self.output.exists())

    def test_exact_canonical_projection(self):
        path = pack(self.root, self.members)
        before = sha(path.read_bytes())
        result, digest = self.run_projection(path)
        self.assertEqual(result, self.layers)
        self.assertEqual(digest, sha(self.output.read_bytes()))
        self.assertEqual(before, sha(path.read_bytes()))
        self.assertEqual(self.output.stat().st_mode & 0o777, 0o600)
        with tarfile.open(self.output, "r:") as actual:
            names = ["manifest.json", self.backend + ".json", *[d[7:] + ".tar" for d in self.layers]]
            self.assertEqual(actual.getnames(), names)
            for item in actual:
                self.assertTrue(item.isfile())
                self.assertFalse(item.issym() or item.islnk())
                self.assertEqual(item.pax_headers, {})
            for selected in names:
                self.assertEqual(actual.extractfile(selected).read(), next(member[3] for member in self.members if member[0] == selected))

    def test_bad_producer_digest(self):
        self.rejected(digest="0" * 64, stage="exact producer Docker derivative SHA")

    def test_bad_physical_layer_hash(self):
        replace_member(self.members, 0, data=b"wrong")
        self.rejected(stage="exact physical Docker layer diff ID")

    def test_bad_original_config_hash(self):
        replace_member(self.members, 2, data=b"{}")
        self.rejected(stage="exact original OCI config digest")

    def test_bad_manifest_tag(self):
        edit_json(self.members, -2, lambda x: x[0].update(RepoTags=["localhost/foreign:" + REV]))
        self.rejected(stage="exact modern Docker config and tag")

    def test_bad_manifest_extra_field(self):
        edit_json(self.members, -2, lambda x: x[0].update(Parent="foreign"))
        self.rejected(stage="exact single modern Docker manifest")

    def test_bad_manifest_reordered_layers(self):
        edit_json(self.members, -2, lambda x: x[0]["Layers"].reverse())
        self.rejected(stage="exact ordered physical Docker layers")

    def test_bad_manifest_duplicate_json(self):
        replace_member(self.members, -2, data=b'[{"Config":"one","Config":"two"}]')
        self.rejected(stage="unique Docker JSON properties")

    def test_bad_legacy_link_absolute(self):
        replace_member(self.members, 3, link="/" + self.members[0][0])
        self.rejected(stage="only exact Podman legacy leaf link")

    def test_bad_legacy_link_parent_escape(self):
        replace_member(self.members, 3, link="../../" + self.members[0][0])
        self.rejected(stage="only exact Podman legacy leaf link")

    def test_bad_legacy_link_alias_name(self):
        replace_member(self.members, 3, name="../" + self.members[3][0])
        self.rejected(stage="only exact Podman legacy leaf link")

    def test_bad_legacy_hardlink(self):
        replace_member(self.members, 3, kind=b"1")
        self.rejected(stage="only canonical Docker USTAR member headers")

    def test_bad_legacy_symlink_directory(self):
        replace_member(self.members, 3, name="b" * 64)
        self.rejected(stage="only exact Podman legacy leaf link")

    def test_bad_legacy_link_unknown_target(self):
        replace_member(self.members, 3, link="../" + "0" * 64 + ".tar")
        self.rejected(stage="unique Podman legacy layer alias")

    def test_bad_legacy_duplicate_target(self):
        replace_member(self.members, 6, link=self.members[3][2])
        self.rejected(stage="unique Podman legacy layer alias")

    def test_bad_legacy_missing_link(self):
        self.members.pop(3)
        self.rejected(stage="complete Podman legacy layer aliases")

    def test_bad_legacy_wrong_id(self):
        edit_json(self.members, 5, lambda x: x.update(id="0" * 64))
        self.rejected(stage="exact Podman legacy JSON parent chain")

    def test_bad_legacy_wrong_parent(self):
        edit_json(self.members, 8, lambda x: x.update(parent="0" * 64))
        self.rejected(stage="exact Podman legacy JSON parent chain")

    def test_bad_legacy_top_config_mismatch(self):
        edit_json(self.members, 8, lambda x: x.update(os="windows"))
        self.rejected(stage="exact Podman legacy JSON parent chain")

    def test_bad_legacy_version(self):
        replace_member(self.members, 4, data=b"2.0")
        self.rejected(stage="exact Podman legacy VERSION")

    def test_bad_legacy_repository(self):
        edit_json(self.members, -1, lambda x: x.update(foreign={REV: "c" * 64}))
        self.rejected(stage="exact Podman legacy repository tag")

    def test_bad_duplicate_member(self):
        self.members.append(self.members[0])
        self.rejected(stage="canonical unique Docker archive member")

    def test_bad_extra_regular(self):
        self.members.append(regular("0" * 64 + ".tar", b"extra"))
        self.rejected(stage="exact Podman archive member set")

    def test_bad_dot_prefixed_regular(self):
        replace_member(self.members, 0, name="./" + self.members[0][0])
        self.rejected(stage="only exact Docker regular members")

    def test_bad_pax_headers(self):
        replace_member(self.members, 0, headers={"comment": "synthetic"})
        self.rejected(pax=True, stage="only canonical Docker USTAR member headers")

    def test_bad_trailing_nonzero(self):
        def modify(path):
            with path.open("r+b") as stream:
                stream.seek(-1, os.SEEK_END)
                stream.write(b"x")
        self.rejected(modify=modify, stage="canonical Docker archive terminator")

    def test_preexisting_output_preserved(self):
        path = pack(self.root, self.members)
        self.output.write_bytes(b"untouched")
        with self.assertRaises(FileExistsError):
            self.run_projection(path)
        self.assertEqual(self.output.read_bytes(), b"untouched")

    def test_preexisting_output_symlink_preserved(self):
        path = pack(self.root, self.members)
        sentinel = self.root / "sentinel"
        sentinel.write_bytes(b"untouched")
        self.output.symlink_to(sentinel)
        with self.assertRaises(FileExistsError):
            self.run_projection(path)
        self.assertTrue(self.output.is_symlink())
        self.assertEqual(sentinel.read_bytes(), b"untouched")

    def test_input_hardlink_rejected(self):
        def modify(path):
            os.link(path, self.root / "extra")
        self.rejected(modify=modify, stage="owned regular Docker archive")

    def test_input_symlink_rejected(self):
        def modify(path):
            target = self.root / "real"
            path.rename(target)
            path.symlink_to(target)
        self.rejected(modify=modify, stage="owned regular Docker archive")


if __name__ == "__main__":
    suite = unittest.defaultTestLoader.loadTestsFromTestCase(ProjectionFixtures)
    expected = 30
    if suite.countTestCases() != expected:
        raise SystemExit(1)
    result = unittest.TextTestRunner(verbosity=0).run(suite)
    if not result.wasSuccessful() or result.testsRun != expected or result.skipped:
        raise SystemExit(1)
    print("Docker archive projection fixtures: exactly 30 passed.")

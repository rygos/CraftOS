"""Synthetic fixtures for immutable candidate index generation/verification."""
import hashlib
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

from tools import installer_index as index

ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / "tools/installer_index.py"
REVISION = "a" * 40


def digest(data):
    return hashlib.sha256(data).hexdigest()


def candidate(folder, kind, suffix, revision=REVISION):
    archive = f"craftos-{kind}-{revision}.{suffix}"
    content = b"synthetic unopened archive bytes"
    info = f"version={revision}\ncommit={revision}\nartifact={archive}\n".encode()
    sums = f"{digest(content)}  {archive}\n{digest(info)}  BUILD-INFO.txt\n".encode()
    (folder / archive).write_bytes(content)
    (folder / "BUILD-INFO.txt").write_bytes(info)
    (folder / "SHA256SUMS").write_bytes(sums)
    return archive


class CandidateIndexTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory(prefix="craftos-installer-index-")
        self.addCleanup(temp.cleanup)
        self.parent = Path(temp.name).resolve()
        self.bundle = self.parent / "candidate bundle"
        self.bundle.mkdir()
        self.backend = self.bundle / "backend"
        self.web = self.bundle / "web"
        self.backend.mkdir()
        self.web.mkdir()
        self.backend_archive = candidate(self.backend, "backend-linux-amd64", "oci.tar")
        self.web_archive = candidate(self.web, "web", "tar.gz")
        self.index = self.parent / "INDEX.txt"

    def run_tool(self, command, *args, revision=REVISION):
        return subprocess.run(
            [sys.executable, str(SCRIPT), command, "--root", str(self.bundle),
             "--revision", revision, *args],
            capture_output=True, timeout=10, check=False,
        )

    def generate(self):
        result = self.run_tool("generate")
        self.assertEqual(result.returncode, 0, result.stderr)
        return result.stdout

    def verify(self, content, expected=None, revision=REVISION):
        self.index.write_bytes(content)
        return self.run_tool(
            "verify", "--index", str(self.index), "--expected-index-sha256",
            expected if expected is not None else digest(content), revision=revision,
        )

    def refuse(self, result):
        self.assertNotEqual(result.returncode, 0)
        self.assertEqual(result.stdout, b"")
        self.assertNotIn(str(self.parent).encode(), result.stderr)

    def test_exact_deterministic_index_and_external_digest(self):
        before = {str(p.relative_to(self.bundle)): p.read_bytes()
                  for p in self.bundle.rglob("*") if p.is_file()}
        actual = self.generate()
        expected = ["format=craftos-install-index-v1", "profile=candidate-only",
                    f"revision={REVISION}", "platform=linux/amd64"]
        for folder, archive in (("backend", self.backend_archive), ("web", self.web_archive)):
            for name in (archive, "BUILD-INFO.txt", "SHA256SUMS"):
                path = f"{folder}/{name}"
                data = before[path]
                expected.append(f"member={path}\t{len(data)}\t{digest(data)}")
        self.assertEqual(actual, ("\n".join(expected) + "\n").encode())
        self.assertEqual(self.generate(), actual)
        checked = self.verify(actual)
        self.assertEqual(checked.returncode, 0, checked.stderr)
        self.assertIn(b"not a signature or release approval", checked.stdout)
        self.assertEqual(before, {str(p.relative_to(self.bundle)): p.read_bytes()
                                  for p in self.bundle.rglob("*") if p.is_file()})
        self.refuse(self.verify(actual, expected="b" * 64))
        self.refuse(self.verify(actual, revision="b" * 40))

    def test_index_tamper_even_with_recomputed_expected_digest(self):
        original = self.generate()
        lines = original.splitlines(keepends=True)
        for bad in (
            original.replace(b"candidate-only", b"approved"),
            original.replace(b"index-v1", b"index-v2"),
            original.replace(b"member=backend/", b"member=../backend/", 1),
            original.replace(b"\n", b"\r\n"),
            original[:-1],
            original + lines[-1],
            b"".join(lines[:4] + [lines[5], lines[4]] + lines[6:]),
            original.replace(b"\t", b"\t0", 1),
        ):
            with self.subTest(bad=bad):
                self.refuse(self.verify(bad))

    def test_mixed_revision_or_corrupt_archive_never_emits_index(self):
        for file in self.web.iterdir():
            file.unlink()
        candidate(self.web, "web", "tar.gz", revision="b" * 40)
        self.refuse(self.run_tool("generate"))
        for file in self.web.iterdir():
            file.unlink()
        candidate(self.web, "web", "tar.gz")
        (self.backend / self.backend_archive).write_bytes(b"tamper")
        self.refuse(self.run_tool("generate"))

    def test_inner_manifest_injection_or_extra_line_rejected(self):
        manifest = self.backend / "SHA256SUMS"
        old = manifest.read_bytes()
        manifest.write_bytes(old.replace(self.backend_archive.encode(), b"../outside"))
        self.refuse(self.run_tool("generate"))
        manifest.write_bytes(old + b"\n")
        self.refuse(self.run_tool("generate"))

    def test_bundle_and_member_extras_or_missing(self):
        extra = self.bundle / ".unexpected"
        extra.mkdir()
        self.refuse(self.run_tool("generate"))
        extra.rmdir()
        extra = self.web / ".unexpected"
        extra.write_bytes(b"fixture")
        self.refuse(self.run_tool("generate"))
        extra.unlink()
        (self.web / "BUILD-INFO.txt").unlink()
        self.refuse(self.run_tool("generate"))

    def test_symbolic_member_folder_and_hardlink_refused(self):
        archive = self.backend / self.backend_archive
        outside = self.parent / "outside"
        archive.rename(outside)
        archive.symlink_to(outside)
        self.refuse(self.run_tool("generate"))
        archive.unlink()
        os.link(outside, archive)
        self.refuse(self.run_tool("generate"))
        archive.unlink()
        outside.rename(archive)
        actual = self.parent / "backend-real"
        self.backend.rename(actual)
        self.backend.symlink_to(actual, target_is_directory=True)
        self.refuse(self.run_tool("generate"))

    def test_bounds_and_index_path_refusal(self):
        original = self.generate()
        self.refuse(self.verify(b"x" * (index.MAX_METADATA + 1)))
        self.refuse(self.verify(b""))
        self.index.write_bytes(original)
        self.index.unlink()
        actual = self.parent / "actual"
        actual.write_bytes(original)
        self.index.symlink_to(actual)
        self.refuse(self.run_tool("verify", "--index", str(self.index),
                                  "--expected-index-sha256", digest(original)))
        # Sparse fixture tests the upper bound without allocating/reading GiB.
        with (self.backend / self.backend_archive).open("wb") as file:
            file.truncate(index.MAX_ARCHIVE + 1)
        self.refuse(self.run_tool("generate"))

    def test_no_production_override_or_short_revision(self):
        self.refuse(self.run_tool("generate", revision="main"))
        result = self.run_tool("generate", "--profile", "production")
        self.assertNotEqual(result.returncode, 0)
        self.assertEqual(result.stdout, b"")


if __name__ == "__main__":
    unittest.main()

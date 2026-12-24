import gzip
import io
from pathlib import Path
import subprocess
import shutil
import sys
import tarfile
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "tools"))
import web_candidate as candidate

REVISION = "a" * 40
INDEX = b'<div id="root"></div><script type="module" src="/assets/app.js"></script><link rel="stylesheet" href="/assets/app.css">'


class WebCandidateTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.directory = Path(self.temp.name)
        self.archive = self.directory / f"craftos-web-{REVISION}.tar.gz"

    def fixture(self, extras=(), index=INDEX, omit=()):
        with tarfile.open(self.archive, "w:gz", format=tarfile.USTAR_FORMAT) as tar:
            for name in (".", "./assets", "./licenses", "./vorlagen"):
                item = tarfile.TarInfo(name)
                item.type = tarfile.DIRTYPE
                tar.addfile(item)
            for name in sorted(candidate.PUBLIC_FILES | {"assets/app.js", "assets/app.css"}):
                if name in omit:
                    continue
                self.add(tar, "./" + name, index if name == "index.html" else b"fixture")
            for name, kind in extras:
                self.add(tar, name, b"" if kind != tarfile.REGTYPE else b"x", kind)

    @staticmethod
    def add(tar, name, data, kind=tarfile.REGTYPE):
        item = tarfile.TarInfo(name)
        item.type = kind
        if kind in {tarfile.LNKTYPE, tarfile.SYMTYPE}:
            item.linkname = "./index.html"
        item.size = len(data)
        tar.addfile(item, io.BytesIO(data))

    def test_real_gnu_tar_ustar(self):
        root = self.directory / "dist"
        for name in candidate.PUBLIC_FILES | {"assets/app.js", "assets/app.css"}:
            path = root / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(INDEX if name == "index.html" else b"fixture")
        data = subprocess.check_output(["tar", "--format=ustar", "--sort=name", "--mtime=@0",
                                        "--owner=0", "--group=0", "--numeric-owner",
                                        "-C", str(root), "-cf", "-", "."])
        self.archive.write_bytes(gzip.compress(data, mtime=0))
        candidate.validate(self.archive, REVISION)

    def test_bundle_entry_point(self):
        repo = self.directory / "fixture-repo"
        tools = repo / "tools"
        tools.mkdir(parents=True)
        for name in ("ci_bundle.sh", "web_candidate.py"):
            shutil.copyfile(Path(candidate.__file__).parent / name, tools / name)
        subprocess.run(["git", "init", "-q"], cwd=repo, check=True)
        subprocess.run(["git", "-c", "user.name=Fixture", "-c",
                        "user.email=fixture@example.invalid", "commit", "--allow-empty",
                        "-qm", "fixture"], cwd=repo, check=True)
        revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=repo,
                                           text=True).strip()
        dist = repo / "apps/web/dist"
        for name in candidate.PUBLIC_FILES | {"assets/app.js", "assets/app.css"}:
            path = dist / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(INDEX if name == "index.html" else b"fixture")
        command = ["bash", "tools/ci_bundle.sh", "web"]
        result = subprocess.run(command + ["candidate"], cwd=repo, capture_output=True)
        self.assertEqual(result.returncode, 0, result.stderr)
        output = repo / "candidate"
        candidate.validate(output / f"craftos-web-{revision}.tar.gz", revision)
        self.assertEqual(set(x.name for x in output.iterdir()),
                         {f"craftos-web-{revision}.tar.gz", "BUILD-INFO.txt", "SHA256SUMS"})
        (dist / "assets/link.js").symlink_to("app.js")
        result = subprocess.run(command + ["rejected"], cwd=repo, capture_output=True)
        self.assertNotEqual(result.returncode, 0)
        self.assertEqual(list((repo / "rejected").iterdir()), [])
        (dist / "assets/link.js").unlink()
        # A previous directory or symlink to one must never become a nested target.
        blocked = repo / "blocked"
        blocked.mkdir()
        target = blocked / f"craftos-web-{revision}.tar.gz"
        target.mkdir()
        sentinel = target / "sentinel"
        sentinel.write_bytes(b"untouched")
        result = subprocess.run(command + ["blocked"], cwd=repo, capture_output=True)
        self.assertNotEqual(result.returncode, 0)
        self.assertEqual(list(blocked.iterdir()), [target])
        self.assertEqual(list(target.iterdir()), [sentinel])
        self.assertEqual(sentinel.read_bytes(), b"untouched")
        elsewhere = repo / "existing-dir"
        target.rename(elsewhere)
        target.symlink_to(elsewhere, target_is_directory=True)
        result = subprocess.run(command + ["blocked"], cwd=repo, capture_output=True)
        self.assertNotEqual(result.returncode, 0)
        self.assertTrue(target.is_symlink())
        self.assertEqual(target.readlink(), elsewhere)
        self.assertEqual(list(blocked.iterdir()), [target])
        self.assertEqual(list(elsewhere.iterdir()), [elsewhere / "sentinel"])
        self.assertEqual((elsewhere / "sentinel").read_bytes(), b"untouched")

    def test_valid(self):
        self.fixture()
        candidate.validate(self.archive, REVISION)

    def test_invalid_names_types_and_duplicates(self):
        for name, kind in (
            ("./assets/app.js", tarfile.REGTYPE),
            ("../escape", tarfile.REGTYPE),
            ("/escape", tarfile.REGTYPE),
            ("./assets/../escape", tarfile.REGTYPE),
            ("./assets//escape", tarfile.REGTYPE),
            ("./assets/ambiguous//", tarfile.DIRTYPE),
            ("./assets/.secret", tarfile.REGTYPE),
            ("./assets/no\\name", tarfile.REGTYPE),
            ("./assets/x", tarfile.SYMTYPE),
            ("./assets/x", tarfile.LNKTYPE),
            ("./assets/x", tarfile.FIFOTYPE),
            ("./private.txt", tarfile.REGTYPE),
            ("./assets/not-created/x", tarfile.REGTYPE),
            ("./assets/x", tarfile.XHDTYPE),
        ):
            with self.subTest(name=name, kind=kind):
                self.fixture(extras=[(name, kind)])
                with self.assertRaises((ValueError, tarfile.TarError)):
                    candidate.validate(self.archive, REVISION)

    def test_index_references(self):
        for index in (b"nothing", INDEX.replace(b"/assets/app.js", b"/assets/missing.js"),
                      INDEX.replace(b"/assets/app.css", b"https://example.invalid/x.css"),
                      INDEX.replace(b'type="module"', b'type="module" type="module"'),
                      b"\xff"):
            with self.subTest(index=index):
                self.fixture(index=index)
                with self.assertRaises(candidate.InvalidCandidate):
                    candidate.validate(self.archive, REVISION)

    def test_required_public_file(self):
        self.fixture(omit=["licenses/lucide.txt"])
        with self.assertRaises(candidate.InvalidCandidate):
            candidate.validate(self.archive, REVISION)

    def test_limits(self):
        self.fixture()
        for name, limit in (("MAX_COMPRESSED", 1), ("MAX_EXPANDED", 1024),
                            ("MAX_MEMBERS", 1), ("MAX_FILE", 1),
                            ("MAX_INDEX", 1)):
            with self.subTest(name=name), patch.object(candidate, name, limit):
                with self.assertRaises(candidate.InvalidCandidate):
                    candidate.validate(self.archive, REVISION)

    def test_trailing_archive_or_truncation(self):
        self.fixture()
        original = self.archive.read_bytes()
        raw = gzip.decompress(original)
        self.archive.write_bytes(gzip.compress(raw + b"hidden"))
        with self.assertRaises(candidate.InvalidCandidate):
            candidate.validate(self.archive, REVISION)
        self.archive.write_bytes(original[:len(original) // 2])
        with self.assertRaises((ValueError, EOFError, OSError, tarfile.TarError)):
            candidate.validate(self.archive, REVISION)

    def test_expected_revision_and_link(self):
        self.fixture()
        with self.assertRaises(candidate.InvalidCandidate):
            candidate.validate(self.archive, "b" * 40)
        link = self.directory / "elsewhere"
        self.archive.rename(link)
        self.archive.symlink_to(link)
        with self.assertRaises(OSError):
            candidate.validate(self.archive, REVISION)


if __name__ == "__main__":
    unittest.main()

"""Check the P00-02 checkout against the approved tree in § 4.3."""

import re
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch


ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "docs" / "requirements" / "MASTER-PROMPT.md"
TREE_ROW = re.compile(r"((?:│   |    )*)(?:├── |└── )([A-Za-z0-9._-]+)/")


def expected_directories():
    source = SOURCE.read_text(encoding="utf-8")
    section = source.split("### 4.3 Repository-Struktur\n", 1)[1]
    tree = section.split("```text\n", 1)[1].split("```", 1)[0].splitlines()
    if not tree or tree[0] != "handwerk-erp/":
        raise ValueError("§ 4.3: unerwartete Wurzel im Repository-Baum")
    parents = []
    directories = set()
    for line in tree[1:]:
        match = TREE_ROW.fullmatch(line)
        if match is None:
            raise ValueError(f"§ 4.3: ungültige Zeile im Repository-Baum: {line!r}")
        depth = len(match[1]) // 4
        if depth > len(parents):
            raise ValueError(f"§ 4.3: fehlendes Elternverzeichnis für {line!r}")
        parents[depth:] = [match[2]]
        path = Path(*parents)
        if path in directories:
            raise ValueError(f"§ 4.3: doppelter Pfad {path}")
        directories.add(path)
    if not directories:
        raise ValueError("§ 4.3: kein Repository-Pfad gefunden")
    return directories


class RepositoryLayoutTests(unittest.TestCase):
    def test_all_directories_from_the_master_prompt_exist_with_exact_names(self):
        for path in sorted(expected_directories()):
            with self.subTest(path=path.as_posix()):
                parent = ROOT / path.parent
                exact_names = set()
                if not parent.is_symlink() and parent.is_dir():
                    exact_names = {child.name for child in parent.iterdir() if not child.is_symlink() and child.is_dir()}
                self.assertIn(path.name, exact_names, f"Verzeichnis fehlt: {path.as_posix()}")

    def test_placeholders_in_the_layout_only_reserve_leaf_directories(self):
        directories = expected_directories()
        parents = {path.parent for path in directories}
        for path in directories & parents:
            marker = ROOT / path / ".gitkeep"
            self.assertFalse(marker.is_symlink() or marker.exists(), f"Unnötiger Platzhalter: {path}")


class RepositoryLayoutRegressionTests(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory()
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name)
        for path in expected_directories():
            (self.root / path).mkdir(parents=True, exist_ok=True)

    def verify_rejected(self, check, message):
        result = unittest.TestResult()
        with patch(f"{__name__}.ROOT", self.root):
            RepositoryLayoutTests(check).run(result)
        self.assertFalse(result.errors)
        self.assertEqual(len(result.failures), 1)
        self.assertIn(message, result.failures[0][1])

    def symlink(self, link, target, *, directory=False):
        try:
            link.symlink_to(target, target_is_directory=directory)
        except (NotImplementedError, PermissionError):
            self.skipTest("Symlinks sind in dieser Testumgebung nicht verfügbar")

    def test_substituting_a_directory_with_a_symlink_is_rejected(self):
        (self.root / "apps/web").rmdir()
        self.symlink(self.root / "apps/web", self.root / "apps/mobile", directory=True)
        self.verify_rejected(
            "test_all_directories_from_the_master_prompt_exist_with_exact_names", "Verzeichnis fehlt: apps/web",
        )

    def test_dangling_gitkeep_in_a_parent_directory_is_rejected(self):
        self.symlink(self.root / "src/.gitkeep", self.root / "missing")
        self.verify_rejected(
            "test_placeholders_in_the_layout_only_reserve_leaf_directories", "Unnötiger Platzhalter: src",
        )

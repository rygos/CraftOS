"""Local acceptance tests for the P00-01 document baseline (stdlib only)."""

import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]
TOOL = ROOT / "tools" / "project_baseline.py"
SOURCE = "docs/requirements/MASTER-PROMPT.md"
DEPENDENCIES = "docs/project/phase-dependencies.json"
OUTPUTS = ("docs/project/FEATURE-MATRIX.md", "docs/project/BACKLOG.md")


class RequirementsBaselineTests(unittest.TestCase):
    def setUp(self):
        self.scratch = tempfile.TemporaryDirectory()
        self.addCleanup(self.scratch.cleanup)
        self.root = Path(self.scratch.name)
        for path in (SOURCE, DEPENDENCIES):
            target = self.root / path
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(ROOT / path, target)

    def run_tool(self, *args, root=None):
        return subprocess.run(
            [sys.executable, str(TOOL), "--root", str(root or self.root), *args],
            capture_output=True, text=True, check=False,
        )

    def generate(self):
        result = self.run_tool("--generate")
        self.assertEqual(result.returncode, 0, result.stderr)
        return result.stdout

    def test_exact_baseline_generates_complete_outputs(self):
        report = self.generate()
        self.assertIn("37 Module", report)
        self.assertIn("20 Phasen", report)
        self.assertIn("337 Arbeitspakete", report)
        matrix, backlog = [(self.root / name).read_text(encoding="utf-8") for name in OUTPUTS]
        for number in range(1, 38):
            with self.subTest(module=number):
                self.assertIn(f"\n## M{number:02d} – ", matrix)
        self.assertIn("Jede Buchung muss ausgeglichen sein.", matrix)
        self.assertIn("Produktive Freigabe erst nach erforderlichen fachlichen", backlog)
        self.assertIn("\n### p00-01\n", backlog)
        self.assertIn("\n### p19-22\n", backlog)
        self.assertNotIn("| 01.01 |", matrix)  # Original-ID-Zuordnung liegt nicht vor.

    def test_backlog_keeps_source_priority_when_dependencies_allow_it(self):
        self.generate()
        lines = (self.root / OUTPUTS[1]).read_text(encoding="utf-8").splitlines()
        p00 = [line for line in lines if line.startswith("### p00-")]
        self.assertEqual(p00, [f"### p00-{number:02d}" for number in range(1, 19)])

    def test_list_introduction_is_not_a_feature(self):
        self.generate()
        matrix = (self.root / OUTPUTS[0]).read_text(encoding="utf-8")
        self.assertNotIn("Implementiere folgende Funktionen:", matrix)
        self.assertIn("Integrierter KI-Chat.", matrix)

    def test_every_module_links_to_the_product_acceptance_phase(self):
        self.generate()
        matrix, backlog = [(self.root / name).read_text(encoding="utf-8") for name in OUTPUTS]
        module_sections = matrix.split("\n## M")[1:]
        self.assertEqual(len(module_sections), 37)
        for section in module_sections:
            self.assertIn("BACKLOG.md#p19", section)
        self.assertIn("\nAlle Module.\n", backlog.split("\n## P19\n", 1)[1])

    def test_check_rejects_modified_source(self):
        target = self.root / SOURCE
        target.write_bytes(target.read_bytes().replace(b"37 freigegebenen", b"36 freigegebenen", 1))
        result = self.run_tool("--check")
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("SHA-256", result.stderr)

    def test_check_rejects_unknown_dependency(self):
        self.generate()
        path = self.root / DEPENDENCIES
        path.write_text(path.read_text(encoding="utf-8").replace('"P00-01"],', '"P99-99"],', 1), encoding="utf-8")
        result = self.run_tool("--check")
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("P99-99", result.stderr)

    def test_check_rejects_cyclic_phase_dependencies(self):
        self.generate()
        path = self.root / DEPENDENCIES
        path.write_text(path.read_text(encoding="utf-8").replace('"P00": []', '"P00": ["P01"]', 1), encoding="utf-8")
        result = self.run_tool("--check")
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("Zyklus", result.stderr)

    def test_check_rejects_a_shadowed_duplicate_json_key(self):
        self.generate()
        path = self.root / DEPENDENCIES
        data = path.read_text(encoding="utf-8").replace('"P00": []', '"P00": ["P99-99"], "P00": []', 1)
        path.write_text(data, encoding="utf-8")
        result = self.run_tool("--check")
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("Doppelter JSON-Schlüssel: P00", result.stderr)

    def test_check_does_not_rewrite_stale_output(self):
        self.generate()
        target = self.root / OUTPUTS[0]
        target.write_text("Veralteter Stand\n", encoding="utf-8")
        result = self.run_tool("--check")
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("FEATURE-MATRIX.md", result.stderr)
        self.assertEqual(target.read_text(encoding="utf-8"), "Veralteter Stand\n")

    def test_checked_in_outputs_match_generator(self):
        result = self.run_tool("--check", root=ROOT)
        self.assertEqual(result.returncode, 0, result.stderr)


if __name__ == "__main__":
    unittest.main()

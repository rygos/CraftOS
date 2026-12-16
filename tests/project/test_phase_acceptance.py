"""Check traceability, not the outcome of an acceptance decision."""

import json
from pathlib import Path
import re
import unittest


DOCS = Path(__file__).resolve().parents[2] / 'docs'
TESTING = DOCS / 'testing'


class PhaseAcceptanceTests(unittest.TestCase):
    def test_p00_matrix_links_each_package_to_its_own_report_once(self):
        packages = json.loads((DOCS / 'project/phase-dependencies.json').read_text())['p00_packages']
        matrix = (TESTING / 'ACCEPTANCE-MATRIX.md').read_text()
        rows = re.findall(r'^\| \[(P00-\d+)\]\(([^)]+)\) \|', matrix, re.MULTILINE)
        self.assertCountEqual([package for package, _ in rows], packages.keys())
        for package, target in rows:
            with self.subTest(package=package):
                self.assertEqual(target, f'{package}-ACCEPTANCE.md')
                self.assertIn(package, (TESTING / target).read_text().splitlines()[0])

    def test_architecture_decision_covers_the_original_p00_criteria(self):
        source = (DOCS / 'requirements/MASTER-PROMPT.md').read_text()
        phase = source.split('## P00 –', 1)[1].split('## P01 –', 1)[0]
        criteria = re.findall(r'^- (.+)$', phase.split('Abnahmekriterien:', 1)[1], re.MULTILINE)
        report = (TESTING / 'P00-18-ACCEPTANCE.md').read_text()
        rows = re.findall(r'^\| ([^|]+) \| (?:Bestanden|Offen|Nicht bestanden) \| .+ \|$', report, re.MULTILINE)
        self.assertTrue(criteria)
        self.assertCountEqual(rows, criteria)

"""Exercise the read-only feature backlog check against the actual baseline."""

import json
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
TOOL = ROOT / 'tools/feature_backlog.py'
DATA = Path('docs/project/feature-backlog')


class FeatureBacklogCliTests(unittest.TestCase):
    def test_full_export_matches_every_checked_in_requirement_once(self):
        result = subprocess.run([sys.executable, '-B', str(TOOL), '--json'], cwd=ROOT,
                                text=True, capture_output=True, check=False)
        self.assertEqual(result.returncode, 0, result.stderr)
        entries = json.loads(result.stdout)['entries']
        matrix = (ROOT / 'docs/project/FEATURE-MATRIX.md').read_text(encoding='utf-8')
        expected = re.findall(r'^\| \[(REQ-M\d+-L\d+)\]\(.*?\) \| (.*?) \|$', matrix, re.M)
        self.assertEqual(len(expected), 779)
        self.assertEqual([(e['requirement'], e['sourceText']) for e in entries],
                         [(key, text.replace(r'\|', '|')) for key, text in expected])
        self.assertEqual({e['module'] for e in entries}, {f'M{i:02d}' for i in range(1, 38)})
        for entry in entries:
            self.assertEqual(entry['requirement'], f"REQ-{entry['module']}-L{entry['sourceLine']}")
            self.assertNotEqual(entry['positiveTest'], entry['negativeTest'])

    def setUp(self):
        scratch = tempfile.TemporaryDirectory()
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name)
        for name in ('docs/requirements/MASTER-PROMPT.md', 'docs/project/phase-dependencies.json',
                     'docs/architecture/module-registry.json',
                     DATA / 'M01.json'):
            if (ROOT / name).is_file():
                destination = self.root / name
                destination.parent.mkdir(parents=True, exist_ok=True)
                shutil.copyfile(ROOT / name, destination)
        self.progress = self.root / DATA.parent / 'feature-progress.json'
        self.progress.write_text('{"version":1,"requirements":{}}', encoding='utf-8')

    def run_check(self, *args):
        return subprocess.run([sys.executable, '-B', str(TOOL), '--root', str(self.root), *args],
                              capture_output=True, text=True, check=False)

    def change_first_group(self, change):
        path = self.root / DATA / 'M01.json'
        data = json.loads(path.read_text(encoding='utf-8'))
        change(data['groups'][0])
        path.write_text(json.dumps(data), encoding='utf-8')

    def test_partial_module_check_passes_but_full_check_rejects_missing_modules(self):
        selected = self.run_check('--check', '--module', 'M01')
        self.assertEqual(selected.returncode, 0, selected.stderr)
        self.assertIn('11', selected.stdout)
        full = self.run_check('--check')
        self.assertNotEqual(full.returncode, 0)
        self.assertIn('M02.json', full.stderr)

    def test_check_rejects_missing_line(self):
        self.change_first_group(lambda group: group['lines'].clear())
        result = self.run_check('--check', '--module', 'M01')
        self.assertNotEqual(result.returncode, 0)
        self.assertIn('lines', result.stderr)

    def test_check_rejects_duplicate_line(self):
        self.change_first_group(lambda group: group['lines'].append(group['lines'][0]))
        result = self.run_check('--check', '--module', 'M01')
        self.assertNotEqual(result.returncode, 0)
        self.assertIn('doppelt', result.stderr)

    def test_check_rejects_unknown_package(self):
        self.change_first_group(lambda group: group.update(ownerPackage='P99-99'))
        result = self.run_check('--check', '--module', 'M01')
        self.assertNotEqual(result.returncode, 0)
        self.assertIn('P99-99', result.stderr)

    def test_acceptance_phase_cannot_replace_implementation(self):
        self.change_first_group(lambda group: group.update(ownerPackage='P19-01', contributors=[]))
        result = self.run_check('--check', '--module', 'M01')
        self.assertNotEqual(result.returncode, 0)
        self.assertIn('P19-01', result.stderr)

    def test_foreign_line_is_rejected(self):
        self.change_first_group(lambda group: group.update(lines=[1357]))
        result = self.run_check('--check', '--module', 'M01')
        self.assertNotEqual(result.returncode, 0)
        self.assertIn('1357', result.stderr)

    def test_progress_cannot_disappear_or_overwrite_keys(self):
        self.progress.unlink()
        missing = self.run_check('--check', '--module', 'M01')
        self.assertNotEqual(missing.returncode, 0)
        self.assertIn('feature-progress.json', missing.stderr)
        self.progress.write_text('{"version":0,"version":1,"requirements":{}}', encoding='utf-8')
        duplicate = self.run_check('--check', '--module', 'M01')
        self.assertNotEqual(duplicate.returncode, 0)
        self.assertIn('Doppelter JSON-Schlüssel', duplicate.stderr)

    def test_check_rejects_fabricated_legacy_id(self):
        self.change_first_group(lambda group: group.update(legacyId='01.01'))
        result = self.run_check('--check', '--module', 'M01')
        self.assertNotEqual(result.returncode, 0)
        self.assertIn('legacyId', result.stderr)

    def test_json_report_contains_exact_back_reference_and_is_read_only(self):
        path = self.root / DATA / 'M01.json'
        before = path.read_bytes()
        result = self.run_check('--json', '--module', 'M01')
        self.assertEqual(result.returncode, 0, result.stderr)
        entries = json.loads(result.stdout)['entries']
        entry = next(item for item in entries if item['requirement'] == 'REQ-M01-L363')
        self.assertIn('Privat- und Geschäftskunden', entry['sourceText'])
        self.assertEqual(entry['ownerPackage'], 'P02-01')
        self.assertEqual(entry['goal'], 'Kundenstamm')
        self.assertEqual(entry['priorPhases'], ['P01'])
        self.assertEqual(entry['priorPackages'], [])
        self.assertEqual(entry['technicalOwner'], 'CRM')
        self.assertIn('CRM führt Kunden und Objekte', entry['technicalBoundary'])
        self.assertEqual(entry['status'], 'PLANNED')
        self.assertEqual(entry['implementations'], [])
        self.assertEqual(entry['executedEvidence'], [])
        self.assertEqual(path.read_bytes(), before)

    def test_reverse_lookup_returns_only_the_owning_package(self):
        result = self.run_check('--json', '--module', 'M01', '--package', 'P02-03')
        self.assertEqual(result.returncode, 0, result.stderr)
        entries = json.loads(result.stdout)['entries']
        self.assertEqual([entry['requirement'] for entry in entries], ['REQ-M01-L365', 'REQ-M01-L374'])

    def write_progress(self, requirement, progress):
        path = self.root / DATA.parent / 'feature-progress.json'
        path.write_text(json.dumps({'version': 1, 'requirements': {requirement: progress}}), encoding='utf-8')

    def test_completed_rows_require_real_implementation_and_test_records(self):
        self.write_progress('REQ-M01-L363', {'status': 'TECHNICALLY_COMPLETE',
                                            'implementations': [], 'executedEvidence': []})
        result = self.run_check('--check', '--module', 'M01')
        self.assertNotEqual(result.returncode, 0)
        self.assertIn('TECHNICALLY_COMPLETE', result.stderr)

    def test_completed_row_needs_code_and_a_specific_result_not_a_readme_or_symlink(self):
        code = self.root / 'src/Customer.cs'
        code.parent.mkdir()
        code.write_text('class Customer {}', encoding='utf-8')
        report = self.root / 'docs/testing/P02-01-ACCEPTANCE.md'
        report.parent.mkdir()
        report.write_text('| Prüfung | Ergebnis |\n| --- | --- |\n| Anlage | bestanden |\n', encoding='utf-8')
        (self.root / 'README.md').write_text('Text', encoding='utf-8')
        (code.parent / 'Alias.cs').symlink_to(self.root / 'README.md')
        ref = {'path': 'docs/testing/P02-01-ACCEPTANCE.md', 'result': 'Anlage', 'limits': 'Nur Anlage'}
        for impl, evidence in [('src/Customer.cs', 'README.md'), ('README.md', ref), ('src/Alias.cs', ref),
                               ('src/Customer.cs', dict(ref, result='Löschung')),
                               ('src/Customer.cs', dict(ref, result='Prüfung'))]:
            with self.subTest(implementation=impl, evidence=evidence):
                self.write_progress('REQ-M01-L363', {'status': 'DONE', 'implementations': [impl],
                                                    'executedEvidence': [evidence]})
                result = self.run_check('--check', '--module', 'M01')
                self.assertNotEqual(result.returncode, 0)
        self.write_progress('REQ-M01-L363', {'status': 'DONE', 'implementations': ['src/Customer.cs'],
                                            'executedEvidence': [ref]})
        result = self.run_check('--check', '--module', 'M01')
        self.assertEqual(result.returncode, 0, result.stderr)

    def test_valid_progress_is_exported_without_marking_other_rows_complete(self):
        self.write_progress('REQ-M01-L363', {'status': 'IN_PROGRESS', 'implementations': [],
                                            'executedEvidence': []})
        result = self.run_check('--json', '--module', 'M01')
        self.assertEqual(result.returncode, 0, result.stderr)
        entries = json.loads(result.stdout)['entries']
        self.assertEqual(entries[0]['status'], 'IN_PROGRESS')
        self.assertTrue(all(entry['status'] == 'PLANNED' for entry in entries[1:]))

    def test_progress_rejects_references_outside_the_repository(self):
        self.write_progress('REQ-M01-L363', {'status': 'IN_PROGRESS', 'implementations': ['../outside'],
                                            'executedEvidence': []})
        result = self.run_check('--check', '--module', 'M01')
        self.assertNotEqual(result.returncode, 0)
        self.assertIn('../outside', result.stderr)


if __name__ == '__main__':
    unittest.main()

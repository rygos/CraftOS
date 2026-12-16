import json
from datetime import date
from pathlib import Path
import re
import unittest
from urllib.parse import urlsplit

ROOT = Path(__file__).resolve().parents[2]
REGISTER = ROOT / 'docs/compliance/compliance-register.json'


def unique_fields(pairs):
    fields = {}
    for key, value in pairs:
        if key in fields:
            raise ValueError(f'duplicate field: {key}')
        fields[key] = value
    return fields


class ComplianceRegisterTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        if not REGISTER.is_file():
            raise AssertionError('P00-15 compliance register is missing')
        cls.register = json.loads(REGISTER.read_text(encoding='utf-8'), object_pairs_hook=unique_fields)
        cls.entries = cls.register['entries']

    def test_requirements_baseline_is_covered(self):
        self.assertEqual(set(self.register), {'version', 'entries'})
        self.assertEqual(self.register['version'], 1)
        baseline = (ROOT / 'docs/requirements/MASTER-PROMPT.md').read_text(encoding='utf-8').splitlines()
        lines = {row['baselineLine'] for row in self.entries}
        self.assertEqual(lines, {i for i in range(1622, 1647) if baseline[i - 1].startswith('- ')})
        formats = [row['title'].split(' – ', 1)[0] for row in self.entries if row['baselineLine'] == 1629]
        self.assertCountEqual(formats, ['XRechnung', 'ZUGFeRD'])
        ids = [row['id'] for row in self.entries]
        self.assertEqual(len(ids), len(set(ids)))
        for key in ids:
            self.assertRegex(key, r'^CMP-\d{2}$')

    def test_json_duplicate_fields_are_rejected(self):
        with self.assertRaisesRegex(ValueError, 'duplicate field'):
            json.loads('{"scope":"first","scope":"second"}', object_pairs_hook=unique_fields)

    def test_entries_have_all_required_fields(self):
        for row in self.entries:
            with self.subTest(id=row['id']):
                self.assertEqual(set(row), {'id', 'baselineLine', 'title', 'sources', 'scope',
                                           'validity', 'modules', 'implementation', 'testEvidence',
                                           'review', 'openQuestions'})
                for field in ('title', 'scope'):
                    self.assertTrue(row[field].strip())
                for field in ('sources', 'modules', 'openQuestions'):
                    self.assertTrue(row[field])
                    self.assertEqual(len(row[field]), len(set(row[field])))
                for url in row['sources']:
                    parsed = urlsplit(url)
                    self.assertEqual(parsed.scheme, 'https')
                    self.assertTrue(parsed.hostname)
                    self.assertIsNone(parsed.username)
                self.assertTrue(all(question.strip() for question in row['openQuestions']))

    def test_modules_and_follow_up_packages_exist(self):
        modules = json.loads((ROOT / 'docs/architecture/module-registry.json').read_text(encoding='utf-8'))['modules']
        backlog = (ROOT / 'docs/project/BACKLOG.md').read_text(encoding='utf-8')
        packages = {key.upper() for key in re.findall(r'^#{2,3} (p\d{2}(?:-\d{2})?)$', backlog, re.M | re.I)}
        for row in self.entries:
            with self.subTest(id=row['id']):
                self.assertLessEqual(set(row['modules']), modules.keys())
                self.assertTrue(row['implementation']['followUp'])
                self.assertLessEqual(set(row['implementation']['followUp']), packages)

    def test_dates_distinguish_sources_from_expert_reviews(self):
        for row in self.entries:
            with self.subTest(id=row['id']):
                validity, review = row['validity'], row['review']
                self.assertEqual(set(validity), {'kind', 'date', 'basis'})
                self.assertEqual(set(review), {'role', 'assignee', 'status',
                                               'lastSourceCheckOn', 'lastExpertReviewOn'})
                self.assertIn(validity['kind'], {'start', 'edition', 'case_specific'})
                self.assertTrue(validity['basis'].strip())
                if validity['kind'] == 'case_specific':
                    self.assertIsNone(validity['date'])
                else:
                    self.assertEqual(date.fromisoformat(validity['date']).isoformat(), validity['date'])
                checked = date.fromisoformat(review['lastSourceCheckOn'])
                self.assertEqual(checked.isoformat(), review['lastSourceCheckOn'])
                self.assertTrue(review['role'].strip())
                if review['assignee'] is not None:
                    self.assertTrue(review['assignee'].strip())
                if review['status'] == 'pending':
                    self.assertIsNone(review['lastExpertReviewOn'])
                else:
                    self.assertIn(review['status'], {'reviewed', 'needs_recheck'})
                    self.assertTrue(review['assignee'])
                    expert = date.fromisoformat(review['lastExpertReviewOn'])
                    self.assertEqual(expert.isoformat(), review['lastExpertReviewOn'])

    def test_evidence_is_separate_from_planned_acceptance(self):
        for row in self.entries:
            with self.subTest(id=row['id']):
                state, evidence = row['implementation'], row['testEvidence']
                self.assertIn(state['status'], {'planned', 'conditional', 'partial', 'implemented'})
                self.assertTrue(state['summary'].strip())
                self.assertTrue(evidence['acceptance'].strip())
                if state['status'] in {'planned', 'conditional'}:
                    self.assertEqual(evidence['executed'], [])
                else:
                    self.assertTrue(evidence['executed'])
                for item in evidence['executed']:
                    self.assertEqual(set(item), {'path', 'result', 'limits'})
                    self.assertTrue(item['limits'].strip())
                    relative = Path(item['path'])
                    self.assertFalse(relative.is_absolute() or '..' in relative.parts, relative)
                    path = (ROOT / relative).resolve()
                    self.assertTrue(path.is_relative_to(ROOT) and path.is_file(), item['path'])
                    self.assertTrue(path.is_relative_to(ROOT / 'docs/testing'))
                    self.assertTrue(path.name.endswith('-ACCEPTANCE.md'))
                    lines = path.read_text(encoding='utf-8').splitlines()
                    result = item['result'].strip()
                    self.assertTrue(result and any(line.startswith(f'| {result} |') for line in lines), result)

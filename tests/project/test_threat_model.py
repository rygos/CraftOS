import copy
import json
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[2]
REGISTER = ROOT / 'docs/security/risk-register.json'
MODEL = ROOT / 'docs/security/THREAT-MODEL.md'
BACKLOG = ROOT / 'docs/project/BACKLOG.md'


def unique_fields(pairs):
    fields = {}
    for key, value in pairs:
        if key in fields:
            raise ValueError(f'duplicate field: {key}')
        fields[key] = value
    return fields


def validate(register):
    if set(register) != {'version', 'boundaries', 'risks'} or register['version'] != 1:
        raise ValueError('invalid register envelope')
    boundaries = register['boundaries']
    model = MODEL.read_text(encoding='utf-8')
    model_boundaries = re.findall(r'^\| (G\d{2}) ', model, re.M)
    if boundaries != model_boundaries or not boundaries or len(set(boundaries)) != len(boundaries):
        raise ValueError('boundary inventory disagrees with model')
    packages = set(re.findall(r'^#{2,3} (p\d{2}(?:-\d{2})?)\s*$', BACKLOG.read_text(encoding='utf-8'), re.M | re.I))
    packages = {package.upper() for package in packages}
    seen, covered = set(), set()
    for risk in register['risks']:
        if set(risk) != {'id', 'boundary', 'priority', 'status', 'risk', 'owner', 'control', 'acceptance', 'evidence'}:
            raise ValueError('invalid risk fields')
        key = risk['id']
        if not re.fullmatch(r'TM-\d{2}', key) or key in seen:
            raise ValueError(f'invalid or duplicate risk ID: {key}')
        seen.add(key)
        boundary = risk['boundary']
        if boundary not in boundaries:
            raise ValueError(f'unknown boundary: {boundary}')
        covered.add(boundary)
        if risk['priority'] not in {'critical', 'high', 'medium'}:
            raise ValueError(f'invalid priority: {key}')
        status = risk['status']
        if status not in {'local', 'reference', 'candidate', 'planned', 'external'}:
            raise ValueError(f'invalid status: {key}')
        if not risk['owner'] or any(p not in packages for p in risk['owner']):
            raise ValueError(f'unknown or missing owner: {key}')
        if any(not isinstance(risk[f], str) or not risk[f].strip() for f in ('risk', 'control', 'acceptance')):
            raise ValueError(f'incomplete control or acceptance: {key}')
        evidence = risk['evidence']
        if status in {'local', 'reference'} and not evidence:
            raise ValueError(f'missing evidence: {key}')
        for name in evidence:
            path = Path(name)
            if path.is_absolute() or '..' in path.parts or not (ROOT / path).is_file():
                raise ValueError(f'invalid evidence path: {key}')
    if covered != set(boundaries):
        raise ValueError('uncovered boundary')
    if set(re.findall(r'\bTM-\d{2}\b', model)) != seen:
        raise ValueError('risk IDs in the model disagree with the register')


class ThreatModelTests(unittest.TestCase):
    def setUp(self):
        self.register = json.loads(REGISTER.read_text(encoding='utf-8'), object_pairs_hook=unique_fields)

    def test_register_matches_model_backlog_and_evidence(self):
        validate(self.register)

    def test_rejects_duplicate_fields(self):
        with self.assertRaisesRegex(ValueError, 'duplicate field'):
            json.loads('{"version":1,"version":1}', object_pairs_hook=unique_fields)

    def test_rejects_duplicate_risk_id(self):
        self.register['risks'].append(copy.deepcopy(self.register['risks'][0]))
        with self.assertRaisesRegex(ValueError, 'duplicate risk ID'):
            validate(self.register)

    def test_rejects_missing_boundary_coverage(self):
        self.register['risks'] = [r for r in self.register['risks'] if r['boundary'] != 'G10']
        with self.assertRaisesRegex(ValueError, 'uncovered boundary'):
            validate(self.register)

    def test_rejects_unknown_backlog_owner(self):
        self.register['risks'][0]['owner'] = ['P99-99']
        with self.assertRaisesRegex(ValueError, 'unknown or missing owner'):
            validate(self.register)

    def test_rejects_empirical_claim_without_evidence(self):
        risk = next(r for r in self.register['risks'] if r['status'] == 'local')
        risk['evidence'] = []
        with self.assertRaisesRegex(ValueError, 'missing evidence'):
            validate(self.register)

    def test_rejects_evidence_outside_checkout(self):
        self.register['risks'][0]['evidence'] = ['../README.md']
        with self.assertRaisesRegex(ValueError, 'invalid evidence path'):
            validate(self.register)

"""Exercise the first executable step verbatim, without contacting GitHub or a container engine."""

from copy import deepcopy
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
from textwrap import dedent
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools/probes/p05-11'))
import public_420 as qa


WORKFLOW = (ROOT / '.github/workflows/rapidjson-420-measure.yml').read_text()
REF = 'refs/heads/qa/p05-11-rapidjson-420-4e0345fdced3'
AFTER = 'd' * 40
EVENT = dict(repository={'full_name': 'rygos/CraftOS'}, ref=REF, created=True, forced=False,
             deleted=False, before='0' * 40, after=AFTER, head_commit={'id': AFTER})
ENV = dict(GITHUB_REPOSITORY='rygos/CraftOS', GITHUB_REF=REF, GITHUB_SHA=AFTER, GITHUB_EVENT_NAME='push',
           GITHUB_RUN_ATTEMPT='1', CANDIDATE=qa.CANDIDATE, EXPECTED_TREE=qa.TREE)


class QaGuard(unittest.TestCase):
    def guard(self, event=EVENT, env=ENV):
        script = dedent(WORKFLOW.split('        run: |\n', 1)[1].split('      - uses:', 1)[0])
        with tempfile.TemporaryDirectory() as temp:
            payload = Path(temp) / 'event.json'
            payload.write_text(json.dumps(event))
            status = subprocess.run(['bash', '-eo', 'pipefail', '-c', script], cwd=temp, timeout=5,
                                    env=dict(env, PATH=os.environ['PATH'], GITHUB_EVENT_PATH=str(payload)),
                                    capture_output=True)
            self.assertEqual([payload], list(Path(temp).iterdir()))
            return status.returncode

    def test_first_creation_only_before_checkout(self):
        self.assertEqual(self.guard(), 0)
        self.assertLess(WORKFLOW.index("env['GITHUB_RUN_ATTEMPT']"), WORKFLOW.index('uses:'))
        self.assertIn("branches: ['" + REF[11:] + "']", WORKFLOW)
        for key, value in [('created', False), ('created', 1), ('forced', True), ('forced', 0),
                           ('deleted', True), ('before', '0' * 39), ('before', 'f' * 40),
                           ('after', 'e' * 40), ('ref', REF + '-other'), ('head_commit', {'id': 'e' * 40}),
                           ('repository', {'full_name': 'other/repo'})]:
            with self.subTest(event=key):
                self.assertNotEqual(self.guard(EVENT | {key: value}), 0)
        for key, value in [('GITHUB_RUN_ATTEMPT', '2'), ('GITHUB_RUN_ATTEMPT', '01'),
                           ('GITHUB_EVENT_NAME', 'workflow_dispatch'), ('GITHUB_SHA', 'f' * 40),
                           ('GITHUB_REF', 'refs/heads/main'), ('CANDIDATE', AFTER), ('EXPECTED_TREE', AFTER)]:
            with self.subTest(env=key):
                self.assertNotEqual(self.guard(env=ENV | {key: value}), 0)

    def test_ancestry_and_no_general_artifact_or_override(self):
        self.assertIn('test "$(git rev-parse HEAD)" = "$GITHUB_SHA"', WORKFLOW)
        self.assertIn('test "$(git show -s --format=%P HEAD)" = d010cceff7bf4c61b0fbfe159db45e6ad8730060', WORKFLOW)
        self.assertIn('test "$(git show -s --format=%P HEAD^)" = "$CANDIDATE"', WORKFLOW)
        self.assertLess(WORKFLOW.index('git switch --detach'), WORKFLOW.index('sudo apt-get'))
        self.assertIn("podman --remote=false info --format '{{.Host.Security.Rootless}}' | grep -Fx true", WORKFLOW)
        self.assertNotIn('workflow_dispatch', WORKFLOW)
        self.assertNotIn('continue-on-error', WORKFLOW)
        self.assertEqual(WORKFLOW.count('actions/upload-artifact@'), 1)
        self.assertEqual([s.strip() for s in WORKFLOW.splitlines() if s.strip().startswith('path:')],
                         ['path: ${{ runner.temp }}/public/measurement.json'])
        self.assertLess(WORKFLOW.index('check_private "$RUNNER_TEMP/reports"'), WORKFLOW.index('public_420.py" collect'))
        self.assertLess(WORKFLOW.index('check_private "$RUNNER_TEMP/public"'), WORKFLOW.index('actions/upload-artifact'))
        self.assertIn("steps.scans.outcome == 'failure'", WORKFLOW)
        self.assertIn("steps.audit.outcome == 'success'", WORKFLOW)
        self.assertIn('bash tools/ci_scan.sh routing-images', WORKFLOW)

    def test_partial_measurement_or_different_failure_never_exports(self):
        with tempfile.TemporaryDirectory() as temp:
            work = Path(temp)
            (work / 'reports').mkdir()
            log = work / 'private-scan.log'
            for reason in (b'other error', qa.BLOCK + b'\nsubsequent failure', qa.BLOCK):
                log.write_bytes(reason + b'\n')
                with self.assertRaises((ValueError, FileNotFoundError)):
                    qa.collect(work, 'docker', qa.job_id(AFTER, '1', '1'))
                self.assertFalse((work / 'public').exists())

    def test_scan_projection_excludes_free_text_and_rejects_unreviewed_inputs(self):
        private = 'SYNTHETIC PRIVATE REPORT TEXT'
        db = {k: '2026-12-27T23:30:00Z' for k in ('DownloadedAt', 'UpdatedAt', 'NextUpdate')}
        summary = dict(created=db['UpdatedAt'], database=db | {'extra': private},
                       sha256='a' * 64, sbomSha256='b' * 64, extra=private)
        report = {'Metadata': {'OS': {'Family': 'ubuntu', 'Name': '26.04'}},
                  'Results': [{'Type': 'ubuntu', 'Packages': [dict(Name=private, Arch='amd64', Version='1')],
                               'Licenses': [dict(Name=private)], 'Vulnerabilities': [
                                   dict(Severity='MEDIUM', Description=private)]}]}
        filtered = qa.scan_view('native', summary, report)
        self.assertNotIn(private, json.dumps(filtered))
        self.assertEqual(filtered['findings'], {'MEDIUM': 1})
        for changes in ({'sha256': private}, {'created': private}):
            with self.assertRaises(ValueError):
                qa.scan_view('native', summary | changes, report)
        for severity in ('HIGH', 'CRITICAL', private):
            altered = deepcopy(report)
            altered['Results'][0]['Vulnerabilities'][0]['Severity'] = severity
            with self.assertRaises(ValueError):
                qa.scan_view('native', summary, altered)
        with self.assertRaises(ValueError):
            qa.source_view({'private.h': 'f' * 64}, {})
        with self.assertRaises(ValueError):
            qa.elf_view({}, private.encode())
        with self.assertRaises(ValueError):
            qa.job_id(AFTER, '1', '2')

    def test_public_comparison_requires_five_scans_and_all_records(self):
        summaries = dict.fromkeys(qa.SCANS, {})
        records = dict.fromkeys(qa.RECORDS, 'e' * 64)
        for missing in [*summaries, *records]:
            with self.subTest(missing=missing), self.assertRaisesRegex(ValueError, 'incomplete scan summary'):
                qa.check_summary(dict(trivy='0.77.0',
                                      scans={k: v for k, v in summaries.items() if k != missing},
                                      records={k: v for k, v in records.items() if k != missing}))

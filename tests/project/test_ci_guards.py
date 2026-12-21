import json
import subprocess
import tempfile
import unittest
from pathlib import Path

from tools.check_workflow import problems
from tools.nuget_audit import vulnerable
from tools.secret_scan import findings_in_text, scan_repository


class SecretScanTests(unittest.TestCase):
    def test_private_key_and_token_markers_are_rejected(self):
        text = '-----BEGIN ' + 'OPENSSH ' + 'PRIVATE KEY-----\n' + 'AKIA' + 'ABCDEFGHIJKLMNOP'
        self.assertEqual(len(findings_in_text('fixture', text)), 2)

    def test_ordinary_test_strings_are_not_credentials(self):
        self.assertEqual(findings_in_text('fixture', 'http://user:secret@127.0.0.1 db-password-should-not-surface'), [])

    def test_tracked_tree_has_no_credential_markers(self):
        self.assertEqual(scan_repository(), [])


class WorkflowPinTests(unittest.TestCase):
    BASE = ('on: {pull_request: {}}\npermissions: {contents: read}\n'
            'jobs:\n  example:\n    runs-on: ubuntu-24.04\n')

    def test_floating_and_third_party_actions_are_rejected(self):
        sample = (self.BASE + '    steps:\n'
                  '      - uses: actions/checkout@v4\n'
                  '      - {\'uses\': some/action@0123456789abcdef0123456789abcdef01234567}\n')
        found = problems(sample)
        self.assertTrue(any('checkout@v4' in item for item in found))
        self.assertTrue(any('some/action' in item for item in found))

    def test_job_permissions_must_not_override_contents_read(self):
        for override in ('read-all', 'write-all', '{contents: read, id-token: write}'):
            with self.subTest(override=override):
                sample = self.BASE + f'    "permissions": {override}\n    steps: [{{run: date}}]\n'
                self.assertIn('example: job permissions must not override workflow permissions', problems(sample))

    def test_checkout_must_not_persist_the_token(self):
        sample = (self.BASE + '    steps:\n'
                  '      - uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1\n')
        self.assertIn('example: checkout must disable persist-credentials', problems(sample))

    def test_checked_in_workflow_is_pinned(self):
        text = Path('.github/workflows/ci.yml').read_text(encoding='utf-8')
        self.assertEqual(problems(text), [])

    @staticmethod
    def workflow_with_jobs(names):
        jobs = {name: {'runs-on': 'ubuntu-24.04', 'steps': [{'run': 'date'}]} for name in names}
        return json.dumps({'on': {'pull_request': {}}, 'permissions': {'contents': 'read'}, 'jobs': jobs})

    def test_each_required_job_must_be_present(self):
        names = ('source', 'backend', 'web', 'flutter')
        for missing in names:
            with self.subTest(missing=missing):
                sample = self.workflow_with_jobs(name for name in names if name != missing)
                self.assertEqual(problems(sample), [f'missing required job: {missing}'])

    def test_missing_jobs_are_reported_in_order(self):
        sample = self.workflow_with_jobs(['web'])
        self.assertEqual(problems(sample), [
            'missing required job: source', 'missing required job: backend', 'missing required job: flutter'
        ])

    def test_additional_valid_job_is_allowed(self):
        sample = self.workflow_with_jobs(['source', 'backend', 'web', 'flutter', 'extra'])
        self.assertEqual(problems(sample), [])

    def test_public_image_pulls_use_an_empty_job_private_registry_config(self):
        parsed = subprocess.run(['ruby', 'tools/ci_yaml.rb'], text=True, capture_output=True,
                                input=Path('.github/workflows/ci.yml').read_text(), check=True)
        steps = json.loads(parsed.stdout)['jobs']['backend']['steps']
        smoke = next(i for i, step in enumerate(steps) if 'host_smoke.py' in step.get('run', ''))
        setup = [step['run'] for step in steps[:smoke] if 'REGISTRY_AUTH_FILE' in step.get('run', '')]
        self.assertEqual(len(setup), 1)
        with tempfile.TemporaryDirectory() as work:
            exports = Path(work) / 'github-env'
            subprocess.run(['bash', '-eu', '-c', setup[0]], cwd=work, check=True, timeout=5,
                           env={'RUNNER_TEMP': work, 'GITHUB_ENV': str(exports),
                                'DOCKER_CONFIG': '/unused', 'REGISTRY_AUTH_FILE': '/unused/auth.json'})
            env = dict(line.split('=', 1) for line in exports.read_text().splitlines())
            directory = Path(env['DOCKER_CONFIG'])
            self.assertEqual(directory.resolve().parent, Path(work).resolve())
            self.assertEqual(directory.stat().st_mode & 0o077, 0)
            self.assertEqual(Path(env['REGISTRY_AUTH_FILE']), directory / 'config.json')
            self.assertEqual(json.loads((directory / 'config.json').read_text()), {'auths': {}})


class NugetAuditTests(unittest.TestCase):
    def test_missing_projects_is_not_a_clean_report(self):
        with self.assertRaisesRegex(ValueError, 'missing projects'):
            vulnerable({'version': 1})

    def test_projects_without_extra_fields_are_clean(self):
        self.assertEqual(vulnerable({'projects': [{'path': 'a.csproj'}]}), [])

    def test_a_framework_entry_is_a_finding(self):
        self.assertEqual(vulnerable({'projects': [{'path': 'a.csproj', 'frameworks': []}]}), ['a.csproj'])


class ScanGateTests(unittest.TestCase):
    def test_require_the_expected_package_inventory(self):
        from tools.ci_scan_gate import blocking_findings
        with self.assertRaisesRegex(ValueError, 'missing package inventory: ubuntu'):
            blocking_findings({'Results': [{'Type': 'dotnet-core', 'Packages': [{}]}]}, ['ubuntu'])

    def test_high_and_critical_findings_block_even_without_a_fix(self):
        from tools.ci_scan_gate import blocking_findings
        report = {'Results': [{'Type': 'ubuntu', 'Packages': [{}], 'Vulnerabilities': [
            {'VulnerabilityID': 'fixture-low', 'Severity': 'LOW'},
            {'VulnerabilityID': 'fixture-high', 'Severity': 'HIGH'},
            {'VulnerabilityID': 'fixture-critical', 'Severity': 'CRITICAL'},
        ]}]}
        self.assertCountEqual(blocking_findings(report, ['ubuntu']), ['fixture-high', 'fixture-critical'])


if __name__ == '__main__':
    unittest.main()

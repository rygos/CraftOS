"""Exercise the developer CLI without a running engine or touching real local state."""
import json
import hashlib
import os
from pathlib import Path
import shutil
import stat
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]


class DevInitTests(unittest.TestCase):
    def run_init(self, root, command='init', env=None, engine=None):
        cli = ROOT / 'tools/dev.py'
        self.assertTrue(cli.is_file(), 'dev CLI is missing')
        (root / 'tools').mkdir(exist_ok=True)
        shutil.copyfile(cli, root / 'tools/dev.py')
        options = ['--engine', engine] if engine else []
        return subprocess.run([sys.executable, str(root / 'tools/dev.py'), *options, command], env=env,
                              capture_output=True, text=True, timeout=5)

    def test_init_creates_private_random_secrets_without_overwriting_them(self):
        with tempfile.TemporaryDirectory() as work:
            root = Path(work)
            result = self.run_init(root)
            self.assertEqual(result.returncode, 0, result.stderr)
            state = root / '.craftos-dev'
            self.assertEqual(stat.S_IMODE(state.stat().st_mode), 0o700)
            self.assertEqual({p.name for p in state.iterdir()},
                             {'postgres-password', 'valkey-users.acl', 's3.json'})
            snapshot = {p.name: p.read_bytes() for p in state.iterdir()}
            pg = snapshot['postgres-password'].decode().strip()
            config = json.loads(snapshot['s3.json'])
            key = config['identities'][0]['credentials'][0]['secretKey']
            self.assertGreaterEqual(len(pg), 32)
            self.assertGreaterEqual(len(key), 32)
            self.assertNotEqual(pg, key)
            self.assertNotIn(pg, result.stdout + result.stderr)
            self.assertNotIn(key, result.stdout + result.stderr)
            self.assertEqual(self.run_init(root).returncode, 0)
            self.assertEqual({p.name: p.read_bytes() for p in state.iterdir()}, snapshot)
            another_root = root / 'second'
            another_root.mkdir()
            self.assertEqual(self.run_init(another_root).returncode, 0)
            self.assertNotEqual((another_root / '.craftos-dev/postgres-password').read_bytes(),
                                snapshot['postgres-password'])

    def test_init_rejects_an_existing_incomplete_state_without_replacing_it(self):
        with tempfile.TemporaryDirectory() as work:
            root = Path(work)
            state = root / '.craftos-dev'
            state.mkdir(mode=0o700)
            marker = state / 'postgres-password'
            marker.write_text('leave intact', encoding='utf-8')
            result = self.run_init(root)
            self.assertNotEqual(result.returncode, 0)
            self.assertEqual(marker.read_text(encoding='utf-8'), 'leave intact')

    def test_up_rejects_non_numeric_port_before_using_container_engine(self):
        with tempfile.TemporaryDirectory() as work:
            root = Path(work)
            env = os.environ | {'PATH': '', 'CRAFTOS_POSTGRES_PORT': '0.0.0.0:5432'}
            result = self.run_init(root, 'up', env)
            self.assertNotEqual(result.returncode, 0)
            self.assertIn('CRAFTOS_POSTGRES_PORT', result.stderr)
            self.assertFalse((root / '.craftos-dev').exists())

    def fake_engine(self, root, name, behavior):
        binary = root / name
        binary.write_text('#!/bin/sh\n' + behavior, encoding='utf-8')
        binary.chmod(0o700)
        return os.environ | {'PATH': str(root)}

    def test_down_fails_when_provider_reports_success_but_resources_remain(self):
        for resource in ('ps', 'network'):
            with self.subTest(resource=resource), tempfile.TemporaryDirectory() as work:
                root = Path(work).resolve()
                project = 'craftos-dev-' + hashlib.sha256(os.fsencode(root)).hexdigest()[:16]
                self.fake_engine(root, 'podman-compose', 'exit 0\n')
                output = f'{project}_default' if resource == 'network' else 'af1234567890'
                env = self.fake_engine(root, 'podman', f'if [ "$1" = {resource} ]; then printf "%s\\n" {output}; fi\n')
                result = self.run_init(root, 'down', env)
                self.assertNotEqual(result.returncode, 0)
                self.assertIn('nicht vollständig entfernt', result.stderr)

    def test_docker_up_rejects_old_or_prerelease_server_before_compose(self):
        for version in ('27.5.1', '28.0.0-rc.3', 'unbekannt'):
            with self.subTest(version=version), tempfile.TemporaryDirectory() as work:
                root = Path(work)
                env = self.fake_engine(root, 'docker', 'case "$1" in\n'
                                       '  --version) printf "Docker version 29.10.2\\n" ;;\n'
                                       f'  version) printf "{version}\\n" ;;\n'
                                       '  *) exit 88 ;;\nesac\n')
                result = self.run_init(root, 'up', env, 'docker')
                self.assertNotEqual(result.returncode, 0)
                self.assertIn('Docker Engine ab 28.0.0', result.stderr)
                self.assertFalse((root / '.craftos-dev').exists())


if __name__ == '__main__':
    unittest.main()

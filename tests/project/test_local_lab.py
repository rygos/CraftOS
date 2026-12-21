"""Exercise the launcher with a local engine substitute. No network or development state."""

import os
from pathlib import Path
import signal
import subprocess
import tempfile
import time
import unittest

ROOT = Path(__file__).resolve().parents[2]

# Nothing in this PATH can run an application toolchain or a real container.
ENGINE = r"""#!/bin/bash
set -eu
cd "$(dirname "$0")"
[[ $1 == --remote=false ]]
shift
echo "$*" >> calls
case "$1" in
    info) echo true ;;
    build)
        tar -tf - > inputs
        echo fixture > "$3" ;;
    image) ;;
    network)
        case "$2" in
            create) echo "$5" > owner ;;
            inspect) cat owner ;;
            rm) [[ $3 == "$(cat owner)" ]] ;;
        esac ;;
    run) [[ $* == *"--label org.craftos.lab=$(cat owner)"* ]] ;;
    port) echo 127.0.0.1:51002 ;;
    exec)
        if [[ $* == *'psql '* ]]; then cat >/dev/null; fi
        if [[ $* == *'roles.sql'* ]]; then echo synthetic; fi
        if [[ $* == *'/ready'* && -e fail ]]; then exit 1; fi ;;
    inspect)
        if [[ $* == *'State.Running'* ]]; then
            if [[ -e fail ]]; then echo false; else echo true; echo true; echo ready > ready; fi
        elif [[ -e foreign && $* == *'-pg' ]]; then echo another-run
        else cat owner; fi ;;
    logs|rm) ;;
    *) exit 1 ;;
esac
"""


class LocalLabTests(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory()
        self.addCleanup(scratch.cleanup)
        self.path = Path(scratch.name)
        for name in ('bash', 'env', 'dirname', 'find', 'tar', 'mktemp', 'mkdir', 'awk', 'sleep', 'rm', 'cat'):
            (self.path / name).symlink_to('/usr/bin/' + name)
        engine = self.path / 'podman'
        engine.write_text(ENGINE)
        engine.chmod(0o700)

    def launch(self):
        return subprocess.Popen([ROOT / 'test.sh'], cwd=self.path, text=True,
                                stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                                env={'PATH': str(self.path), 'HOME': str(self.path)})

    def test_interactive_start_and_interrupt_without_host_developer_tools(self):
        with self.launch() as process:
            try:
                for _ in range(100):
                    if (self.path / 'ready').exists() or process.poll() is not None:
                        break
                    time.sleep(.05)
                process.send_signal(signal.SIGINT)
                output, _ = process.communicate(timeout=10)
            finally:
                if process.poll() is None:
                    process.kill()
        self.assertEqual(process.returncode, 0, output)
        self.assertIn('http://127.0.0.1:51002/mandanten', output)
        self.assertIn('cat /tmp/lab/accounts/a', output)
        self.assertNotIn('synthetic', output)
        inputs = (self.path / 'inputs').read_text()
        self.assertIn('apps/web/package-lock.json', inputs)
        self.assertIn('src/Host/Web/Program.cs', inputs)
        self.assertNotIn('.craftos-dev', inputs)
        self.assertNotIn('.env', inputs)
        calls = (self.path / 'calls').read_text()
        name = (self.path / 'owner').read_text().strip()
        self.assertIn('-p 127.0.0.1::4173', calls)
        self.assertIn(f'--network container:{name}-pg', calls)
        self.assertIn(f'rm -fv {name}-app\n', calls)
        self.assertIn(f'rm -fv {name}-pg\n', calls)
        self.assertIn(f'network rm {name}\n', calls)

    def test_start_failure_removes_only_matching_resources(self):
        (self.path / 'fail').touch()
        (self.path / 'foreign').touch()
        with self.launch() as process:
            output, _ = process.communicate(timeout=10)
        self.assertNotEqual(process.returncode, 0)
        self.assertNotIn('Testlabor bereit', output)
        calls = (self.path / 'calls').read_text()
        name = (self.path / 'owner').read_text().strip()
        self.assertIn(f'rm -fv {name}-app', calls)
        self.assertNotIn(f'rm -fv {name}-pg', calls)
        self.assertIn(f'network rm {name}', calls)

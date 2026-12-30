"""Run the isolated stage wrapper with inert fixtures and no engine on PATH."""

from pathlib import Path
import shutil
import subprocess
import sys
from tempfile import TemporaryDirectory
import unittest

ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / 'tools/probes/p05-11/build_stage.sh'
MARKER = b'CraftOS-Routing-Failure: prepare.index\n'
REPORT = b'CraftOS-Routing-Stage: reported_phase=prepare.index\n'


class StageFailureTests(unittest.TestCase):
    def setUp(self):
        folder = TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.bin = Path(folder.name)
        self.logs = self.bin / 'logs'
        self.logs.mkdir()
        for name in ('dirname', 'mktemp', 'rm', 'cat'):
            (self.bin / name).symlink_to(shutil.which(name))
        (self.bin / 'python3').symlink_to(sys.executable)
        self.stub('uname', 'echo x86_64')
        self.stub('git', '[[ $* == "diff --quiet HEAD" ]]')
        self.stub('tar', 'exit "$ARCHIVE"')
        self.stub('docker', r'''
[[ $1 == --host && $2 == unix:///var/run/docker.sock ]]
if [[ $3 == version ]]; then echo 28.0; exit 0; fi
[[ $3 == build && $7 == --iidfile ]]
echo 'untrusted build output'
cat "$PATH/fixture" >&2
if [[ $STATUS == 0 ]]; then printf '%064d\n' 1 > "$8"; fi
exit "$STATUS"
''')

    def stub(self, name, body):
        path = self.bin / name
        path.write_text('#!/bin/bash\nset -eu\n' + body + '\n')
        path.chmod(0o700)

    def check_stage(self, log, expected=b'', status=100, archive=0):
        (self.bin / 'fixture').write_bytes(log)
        target = self.bin / 'id'
        env = dict(PATH=str(self.bin), TMPDIR=str(self.logs), STATUS=str(status), ARCHIVE=str(archive))
        run = subprocess.run(['bash', SCRIPT, 'docker', target], executable='/bin/bash',
                             env=env, capture_output=True, timeout=5)
        self.assertEqual((run.returncode, run.stdout, run.stderr), (status or archive, b'', expected))
        self.assertEqual(list(self.logs.iterdir()), [])
        if status == 0:
            self.assertEqual(target.read_text(), '1'.zfill(64) + '\n')
            target.unlink()

    def test_exact_phase_only(self):
        for phase in (b'prepare.setup', b'prepare.index', b'prepare.install', b'prepare.sources',
                      b'prepare.download', b'prepare.verify', b'prepare.headers', b'compile.extract',
                      b'compile.configure', b'compile.ninja', b'compile.verify'):
            with self.subTest(phase=phase):
                self.check_stage(b'private\nCraftOS-Routing-Failure: ' + phase + b'\nprivate\n',
                                 b'CraftOS-Routing-Stage: reported_phase=' + phase + b'\n')

    def test_download_slots_keep_legacy_phase(self):
        for slot in (b'one', b'two', b'three', b'four', b'five', b'six'):
            with self.subTest(slot=slot):
                marker = b'CraftOS-Routing-Failure: prepare.download.' + slot + b'\n'
                self.check_stage(marker, b'CraftOS-Routing-Stage: reported_phase=prepare.download reported_slot=' + slot + b'\n')
                self.check_stage(marker + marker)
                self.check_stage(b'CraftOS-Routing-Failure: prepare.download\n' + marker)
                self.check_stage(marker[:-1])
                self.check_stage(marker + b'x' * 65536)
        for phase in (b'prepare.download.seven', b'prepare.download.', b'prepare.download.1',
                      b'prepare.index.one', b'prepare.verify.one', b'compile.ninja.one',
                      b'prepare.download.attacker', b'prepare.download.one.two'):
            self.check_stage(b'CraftOS-Routing-Failure: ' + phase + b'\n')

    def test_silent_on_missing_ambiguous_injected_or_oversized(self):
        other = b'CraftOS-Routing-Failure: compile.verify\n'
        for index, log in enumerate((
            b'', b'private\n', MARKER * 2, MARKER + other, b'prefix ' + MARKER,
            b'private\r' + MARKER, b'\x1b[31m' + MARKER, MARKER[:-1], MARKER[:-1] + b'\r\n',
            MARKER[:-1] + b'\x00private\n', MARKER + REPORT, MARKER + b'CraftOS-Routing-Failure: x\n',
            MARKER + b'CraftOS-Lab-RoutingCause: compile.verify\n', b'CraftOS-Routing-Failure: prepare.other\n',
            b'CraftOS-Routing-Failure: ' + b'a' * 65536 + b'\n', MARKER + b'x' * 65536,
            other + b'x' * 65536 + b'\n' + MARKER, b'x' * 8388608 + b'\n' + MARKER,
        )):
            with self.subTest(index=index):
                self.check_stage(log)

    def test_success_pipefail_and_unavailable_diagnostic(self):
        self.check_stage(MARKER, status=0)
        self.check_stage(MARKER, status=0, archive=19)
        self.check_stage(MARKER, REPORT, status=42, archive=19)
        (self.bin / 'python3').unlink()
        self.check_stage(MARKER, status=125)

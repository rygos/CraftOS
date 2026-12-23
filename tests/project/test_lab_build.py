"""Synthetic Buildah progress only. No daemon, account or external log required."""

from contextlib import redirect_stdout
from io import StringIO
import os
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from tests.integration.lab_build import BuildObservation, STEPS
from tests.integration import local_lab_smoke as smoke

HEADER = b'[2/4] STEP 5/5: RUN private arguments\n'
LAYER = b'--> abcdef012345\n'
HIT = b'--> Using cache ' + b'abcdef012345' + b'0' * 52 + b'\n'


def report(observation, first=True):
    stream = StringIO()
    with redirect_stdout(stream):
        observation.report(first)
    return stream.getvalue().splitlines()


class LabBuildTests(unittest.TestCase):
    def setUp(self):
        self.folder = Path('/tmp/craftos-lab.' + os.urandom(5).hex())

    def make_directory(self):
        self.folder.mkdir(mode=0o700)
        self.addCleanup(self.folder.rmdir)
        self.addCleanup((self.folder / 'build.log').unlink, missing_ok=True)

    def test_observed_steps_match_current_lab_recipe(self):
        # Buildah numbers FROM as step 1 and counts a continued command only once.
        recipe = Path(__file__).resolve().parents[2] / 'infrastructure/docker/Lab.Containerfile'
        stages = []
        for line in recipe.read_text().replace('\\\n', ' ').splitlines():
            if line.startswith('FROM '):
                stages.append([])
            if line.strip() and not line.lstrip().startswith('#'):
                stages[-1].append(line)
        observed = {}
        for stage, instructions in enumerate(stages, 1):
            for index, command in enumerate(instructions, 1):
                header = f'[{stage}/{len(stages)}] STEP {index}/{len(instructions)}: {command.split()[0]}'
                if name := STEPS.get(header.encode()):
                    observed[name] = command
        self.assertIn('npm ci ', observed['web.dependencies'])
        self.assertIn('npm run build', observed['web.build'])
        self.assertIn('COPY src/', observed['code.source'])
        self.assertIn('dotnet publish src/Host/Web', observed['backend.publish'])
        self.assertIn('find /lab', observed['runtime.assemble'])

    def test_observations_are_incremental_and_report_only_fixed_fields(self):
        self.make_directory()
        log = self.folder / 'build.log'
        announcement = f'Build-Fortschritt in einem zweiten Terminal: tail -f {log}\n'
        sample = BuildObservation()
        sample.poll(announcement)
        log.touch(mode=0o600)
        with patch('time.monotonic', side_effect=[1, 3, 4.5]):
            log.write_bytes(b'[1/4] STEP 4/6: RUN private\n' + HIT[:29])
            sample.poll(announcement)
            with log.open('ab') as writer:
                writer.write(HIT[29:] + LAYER + HEADER + b'  Determining projects to restore...\n')
            sample.poll(announcement)
            with log.open('ab') as writer:
                writer.write(b'raw /path/never-emit\n' + LAYER)
            sample.poll(announcement)
        self.assertEqual(report(sample, False), [
            'lab_build run=2 step=web.dependencies cache=hit observed_s=2.0',
            'lab_build run=2 step=web.build cache=unknown observed_s=unknown',
            'lab_build run=2 step=code.source cache=unknown observed_s=unknown',
            'lab_build run=2 step=backend.publish cache=ran observed_s=1.5',
            'lab_build run=2 step=runtime.assemble cache=unknown observed_s=unknown',
        ])

    def test_single_poll_no_cache_marker_is_not_a_proven_miss(self):
        sample = BuildObservation()
        for line in (b'[1/4] STEP 6/6: RUN private\n> craftos-web@0.1.0 build\n' + LAYER +
                     b'[2/4] STEP 4/5: COPY private\n' + LAYER +
                     b'[4/4] STEP 11/14: RUN private\n' + HIT + LAYER).splitlines():
            sample.observe(line, 3)
        rows = report(sample)
        self.assertEqual(rows[1], 'lab_build run=1 step=web.build cache=ran observed_s=unknown')
        self.assertEqual(rows[2], 'lab_build run=1 step=code.source cache=unmarked observed_s=unknown')
        self.assertEqual(rows[4], 'lab_build run=1 step=runtime.assemble cache=hit observed_s=unknown')

    def test_malformed_ambiguous_and_token_like_input_is_never_printed(self):
        untouched = report(BuildObservation())
        self.assertEqual(len(untouched), 5)
        for chunk in (b'\xffsecret /tmp/hidden\n[7/9] STEP 3/3: RUN private\n' + HIT + LAYER,
                      HEADER + b'Bearer ' + b'9' * 64 + b'\n' + HIT,
                      HEADER + HIT + b'--> 111111111111\n',
                      HEADER + b'[1/4] STEP 6/6: RUN simultaneous\n' + HIT + LAYER,
                      HEADER + HIT + LAYER + HEADER + LAYER):
            sample = BuildObservation()
            for line in chunk.splitlines():
                sample.observe(line, 8)
            self.assertEqual(report(sample), untouched)

    def test_two_smoke_iterations_only_observe_podman(self):
        output = b'Zugang privat halten\nTestlabor \xc2\xb7 Build 1 s \xc2\xb7 Start bis Bereitschaft 2 s\n'
        for engine, expected in [('docker', 0), ('podman', 2)]:
            stream = StringIO()
            with (patch.object(smoke, 'subprocess') as commands, patch.object(smoke, 'inspect_lab', return_value='lab'),
                  patch.object(smoke.os, 'pread', return_value=output), patch.object(BuildObservation, 'poll') as poll,
                  redirect_stdout(stream)):
                process = commands.Popen.return_value.__enter__.return_value
                process.poll.return_value = None
                process.returncode = 0
                commands.check_output.return_value = ''
                smoke.verify_lab(engine)
            self.assertEqual(poll.call_count, expected)
            self.assertEqual(stream.getvalue().count('lab_build run='), 5 * expected)
            self.assertEqual(stream.getvalue().count('build_s=1 startup_s=2'), 2)
            self.assertEqual(process.send_signal.call_count, 2)

    def test_unsafe_log_inputs_are_skipped(self):
        with TemporaryDirectory(dir='/tmp') as other:
            folder = self.folder
            source = Path(other) / 'build.log'
            source.touch(mode=0o600)
            source.write_bytes(HEADER + HIT + LAYER)
            log = folder / 'build.log'
            output = f'Build-Fortschritt in einem zweiten Terminal: tail -f {log}\n'

            def skipped():
                sample = BuildObservation()
                sample.poll(output)
                self.assertIsNone(sample.identity)
                self.assertEqual(report(sample), report(BuildObservation()))

            folder.symlink_to(other)
            try:
                skipped()
            finally:
                folder.unlink()
            self.make_directory()
            log.symlink_to(source)
            skipped()
            log.unlink()
            os.mkfifo(log, 0o600)
            skipped()
            log.unlink()
            os.link(source, log)
            skipped()
            log.unlink()
            log.write_bytes(source.read_bytes())
            log.chmod(0o644)
            skipped()
            log.chmod(0o600)
            folder.chmod(0o755)
            skipped()
            folder.chmod(0o700)
            with log.open('ab') as writer:
                writer.truncate(262145)
            skipped()

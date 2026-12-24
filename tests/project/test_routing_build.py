"""Synthetic timing observation only, without executing container recipes."""
from contextlib import redirect_stdout
from io import StringIO
import os
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from tests.integration.routing_build import RoutingObservation, STAGE_LENGTHS, STEPS
from tests.integration import local_lab_smoke as smoke
from tests.integration.lab_build import BuildObservation

PREPARE, COMPILE, PACKAGE, GRAPH, PROOF, TRIAL = [key + b' private args\n' for key in STEPS]
LAYER = b'--> abcdef012345\n'
HIT = b'--> Using cache ' + b'abcdef012345' + b'0' * 52 + b'\n'


def report(observer):
    stream = StringIO()
    with redirect_stdout(stream):
        observer.report()
    return stream.getvalue().splitlines()


class RoutingBuildTests(unittest.TestCase):
    def setUp(self):
        self.folder = Path('/tmp/craftos-lab.' + os.urandom(5).hex())
        self.start = f'Build-Fortschritt in einem zweiten Terminal: tail -f {self.folder / "build.log"}\n'
        self.route = f'OSRM-Fortschritt: tail -f {self.folder / "router.log"}\n'
        self.log = self.folder / 'router.log'
        self.unknown = report(RoutingObservation())

    def make_directory(self):
        self.folder.mkdir(mode=0o700)
        self.addCleanup(self.folder.rmdir)
        self.addCleanup(self.log.unlink, missing_ok=True)

    def test_failure_report_preserves_only_active_fixed_label(self):
        observer = RoutingObservation()
        observer.observe(PREPARE.rstrip(), 1)
        stream = StringIO()
        with redirect_stdout(stream):
            observer.failure_report()
        self.assertEqual(stream.getvalue().splitlines()[0], 'routing_build active=prepare')
        observer.stop()
        stream = StringIO()
        with redirect_stdout(stream):
            observer.failure_report()
        self.assertEqual(stream.getvalue().splitlines()[0], 'routing_build active=unknown')

    def test_exact_recipe_positions(self):
        recipe = Path(__file__).resolve().parents[2] / 'infrastructure/routing/Containerfile'
        stages = []
        for line in recipe.read_text().replace('\\\n', ' ').splitlines():
            if line.startswith('FROM '):
                stages.append([])
            if line.strip() and not line.lstrip().startswith('#'):
                stages[-1].append(line)
        self.assertEqual(tuple(map(len, stages)), STAGE_LENGTHS)
        observed = {}
        for stage, instructions in enumerate(stages, 1):
            for index, command in enumerate(instructions, 1):
                key = f'[{stage}/{len(stages)}] STEP {index}/{len(instructions)}: {command.split()[0]}'
                if name := STEPS.get(key.encode()):
                    observed[name] = command
        for phase, marker in [('prepare', 'bash prepare.sh'), ('compile', 'bash build.sh'),
                              ('package', 'bash package.sh'), ('graph', 'osrm-extract'),
                              ('graph.proof', 'bash /build/region-proof/prove.sh'),
                              ('assemble.trial', '--trial=1')]:
            self.assertIn(marker, observed[phase])

    def test_incremental_private_observation_fixed_output(self):
        self.make_directory()
        observer = RoutingObservation()
        observer.poll(self.start)
        observer.poll(self.start + self.route)  # log not created yet
        self.log.touch(mode=0o600)
        with patch('time.monotonic', side_effect=[1, 3, 5, 6, 8, 11, 13]):
            self.log.write_bytes(PREPARE + b'Bearer secret /tmp/never-emit\n' + HIT[:23])
            observer.poll(self.start + self.route)
            for part in (HIT[23:] + LAYER + COMPILE, LAYER + PACKAGE,
                         LAYER + GRAPH, LAYER + PROOF, LAYER + TRIAL, LAYER):
                with self.log.open('ab') as writer:
                    writer.write(part)
                observer.poll(self.start + self.route)
        self.assertEqual(report(observer), [
            'routing_build step=prepare cache=hit observed_s=2.0',
            'routing_build step=compile cache=unmarked observed_s=2.0',
            'routing_build step=package cache=unmarked observed_s=1.0',
            'routing_build step=graph cache=unmarked observed_s=2.0',
            'routing_build step=graph.proof cache=unmarked observed_s=3.0',
            'routing_build step=assemble.trial cache=unmarked observed_s=2.0',
        ])

    def test_missing_malformed_duplicate_and_overlap_are_neutral(self):
        for chunk in (b'', PREPARE, PREPARE + b'--> Using cache malformed\n' + LAYER,
                      PREPARE + HIT + b'--> 111111111111\n',
                      PREPARE + b'--> malformed\n' + LAYER,
                      PREPARE + COMPILE + LAYER,
                      PREPARE + LAYER + PREPARE + LAYER,
                      PREPARE.rstrip() + b'\n' + LAYER + b'[2/4] STEP 7/10: RUN\n',
                      PREPARE + LAYER + b'[3/4] STEP 4/4: RUN outdated graph\n' + LAYER,
                      PREPARE + LAYER + b'[4/4] STEP 6/7: RUN outdated trial\n' + LAYER,
                      b'\xff /tmp/private\n[8/9] STEP 7/10: RUN unknown\n' + LAYER):
            observer = RoutingObservation()
            for index, line in enumerate(chunk.splitlines()):
                observer.observe(line, index)
            self.assertEqual(report(observer), self.unknown)
        observer = RoutingObservation()
        for line in (PREPARE + LAYER).splitlines():
            observer.observe(line, 1)
        self.assertEqual(report(observer)[0], 'routing_build step=prepare cache=unmarked observed_s=unknown')

    def test_serial_order_and_unmeasured_layers(self):
        copy = b'[2/4] STEP 3/10: COPY synthetic\n'
        unknown = b'[2/4] STEP 5/10: USER synthetic\n'
        for chunk in (copy + PREPARE + LAYER + b'--> 123456789abc\n',
                      PREPARE + unknown + LAYER + b'--> 123456789abc\n',
                      copy + LAYER + copy + LAYER + PREPARE + LAYER,
                      copy + LAYER + LAYER + PREPARE + LAYER,
                      COMPILE + LAYER + PREPARE + LAYER,
                      copy):
            sample = RoutingObservation()
            for index, line in enumerate(chunk.splitlines()):
                sample.observe(line, index)
            self.assertEqual(report(sample), self.unknown)
        # FROM can be followed by the next step without a layer announcement.
        # Ordinary COPY must complete first; its duration is never reported.
        sample = RoutingObservation()
        serial = (b'[1/4] STEP 1/1: FROM base\n'
                  b'[2/4] STEP 1/10: FROM builder\n'
                  b'[2/4] STEP 2/10: WORKDIR synthetic\n' + LAYER +
                  copy + LAYER + PREPARE + LAYER + unknown + HIT + LAYER +
                  COMPILE + LAYER)
        for index, line in enumerate(serial.splitlines()):
            sample.observe(line, index)
        self.assertEqual(report(sample)[:2], [
            'routing_build step=prepare cache=unmarked observed_s=1.0',
            'routing_build step=compile cache=unmarked observed_s=1.0',
        ])
        self.assertFalse(sample.stopped)

    def test_only_same_private_run_and_safe_file(self):
        self.make_directory()
        self.log.touch(mode=0o600)
        self.log.write_bytes(PREPARE + LAYER)
        for output in (self.route, self.start + self.route + self.route,
                       self.start + self.route + "OSRM-Fortschritt: malformed\n",
                       self.start + self.route.replace(self.folder.name, 'craftos-lab.AAAAAAAAAA')):
            observer = RoutingObservation()
            observer.poll(output)
            self.assertIsNone(observer.identity)
            self.assertEqual(report(observer), self.unknown)
        self.log.chmod(0o644)
        observer = RoutingObservation()
        observer.poll(self.start + self.route)
        self.assertIsNone(observer.identity)
        self.assertEqual(report(observer), self.unknown)
        self.log.unlink()
        with TemporaryDirectory(dir='/tmp') as other:
            file = Path(other) / 'router.log'
            file.touch(mode=0o600)
            self.log.symlink_to(file)
            observer = RoutingObservation()
            observer.poll(self.start + self.route)
            self.assertIsNone(observer.identity)
            self.assertEqual(report(observer), self.unknown)
            self.log.unlink()
            os.mkfifo(self.log, 0o600)
            observer = RoutingObservation()
            observer.poll(self.start + self.route)
            self.assertIsNone(observer.identity)
            self.assertEqual(report(observer), self.unknown)
            self.log.unlink()
            os.link(file, self.log)
            observer = RoutingObservation()
            observer.poll(self.start + self.route)
            self.assertIsNone(observer.identity)
            self.assertEqual(report(observer), self.unknown)

    def test_only_first_real_podman_lab_observes_route(self):
        output = b'Zugang privat halten\nTestlabor \xc2\xb7 Build 1 s \xc2\xb7 Start bis Bereitschaft 2 s\n'
        for engine, expected in [('docker', 0), ('podman', 1)]:
            stream = StringIO()
            with (patch.object(smoke, 'subprocess') as commands, patch.object(smoke, 'inspect_lab', return_value='lab'),
                  patch.object(smoke.os, 'pread', return_value=output), patch.object(BuildObservation, 'poll'),
                  patch.object(RoutingObservation, 'poll') as poll, redirect_stdout(stream)):
                process = commands.Popen.return_value
                process.poll.return_value = None
                process.returncode = 0
                commands.check_output.return_value = ''
                smoke.verify_lab(engine)
            self.assertEqual(poll.call_count, expected)
            self.assertEqual(stream.getvalue().count('routing_build step='), 6 * expected)
            self.assertEqual(stream.getvalue().count('build_s=1 startup_s=2'), 2)
            self.assertEqual(process.send_signal.call_count, 2)

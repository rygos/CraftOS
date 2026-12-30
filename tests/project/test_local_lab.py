"""Exercise the launcher with a local engine substitute. No network or development state."""

import os
from pathlib import Path
import shlex
import re
import select
import signal
import subprocess
import sys
import tempfile
import time
import unittest
from unittest.mock import Mock, patch

from tests.integration.local_lab_smoke import LabReadinessBudget, lab_phase, lab_start_failure, lab_tail, lab_timing, stop_lab, verify_lab

ROOT = Path(__file__).resolve().parents[2]

# Nothing in this PATH can run an application toolchain or a real container.
ENGINE = r"""#!/bin/bash
set -eu
cd "$(dirname "$0")"
[[ $1 == --remote=false ]]
shift
echo "$*" >> calls
case "$1" in
    info)
        printf '%s\n' "PATH=$PATH" "HOME=$HOME" "XDG_RUNTIME_DIR=$XDG_RUNTIME_DIR" \
            "DOCKER_CONFIG=$DOCKER_CONFIG" "REGISTRY_AUTH_FILE=$REGISTRY_AUTH_FILE" > profile
        echo true ;;
    build)
        tar -tf - > inputs
        echo fixture > "$3" ;;
    image) [[ $2 == inspect && ! -e missing-image ]] ;;
    pull)
        if [[ -e pull-fails ]]; then
            echo synthetic-stdout
            echo synthetic-stderr >&2
            exit 1
        fi ;;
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
        if [[ $* == *'cat /tmp/lab/review-day' ]]; then echo 31.10.2027; fi
        if [[ $* == *'cat /tmp/lab/period-month' ]]; then echo 2027-09; fi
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


class LabTimingTests(unittest.TestCase):
    def test_only_phase_durations_are_extracted(self):
        line = 'Testlabor · Build 37 s · Start bis Bereitschaft 0 s'
        self.assertEqual(lab_timing(f'other output\n{line}\nlocal details'), (37, 0))

    def test_missing_ambiguous_or_invalid_timing_fails_without_echoing_output(self):
        line = 'Testlabor · Build 12 s · Start bis Bereitschaft 5 s'
        for output in ('', line + '\n' + line, line.replace('12', '-1'), line + ' extra'):
            with self.subTest(output=output), self.assertRaisesRegex(RuntimeError, '^Expected one lab timing summary$'):
                lab_timing('local details\n' + output)


class LabStartFailureTests(unittest.TestCase):
    def test_fixed_failures_report_only_neutral_stage_and_visible_exit_code(self):
        for line, stage in (
            ('CraftOS: OSRM-Build fehlgeschlagen.', 'routing-build'),
            ('CraftOS: Container-Build fehlgeschlagen. Paketquellen und Speicherplatz prüfen.', 'application-build'),
            ('CraftOS: Start von craftos-lab-abcde12345-osrm fehlgeschlagen.', 'routing-start'),
            ('CraftOS: Start von craftos-lab-abcde12345-pg fehlgeschlagen.', 'database-start'),
        ):
            with self.subTest(stage=stage):
                output = f'private test access and arbitrary stderr\n{line}\nprivate tail'
                self.assertEqual(lab_start_failure(output, 1),
                                 f'Lab stopped before readiness (exit=1, stage={stage})')

    def test_unrecognized_malformed_or_conflicting_markers_stay_neutral(self):
        fixed = 'CraftOS: OSRM-Build fehlgeschlagen.'
        for output in ('', 'an arbitrary private log', fixed + ' secret',
                       '\x1b[31m' + fixed, 'prefix ' + fixed,
                       'CraftOS: Start von private-name-osrm fehlgeschlagen.',
                       fixed + '\nCraftOS: Datenbankeinrichtung fehlgeschlagen.'):
            with self.subTest(output=output):
                self.assertEqual(lab_start_failure(output, -15),
                                 'Lab stopped before readiness (exit=-15, stage=unknown)')
        self.assertEqual(lab_start_failure(fixed, 'private'),
                         'Lab stopped before readiness (exit=unknown, stage=routing-build)')
        self.assertEqual(lab_start_failure(fixed, None),
                         'Lab stopped before readiness (exit=unknown, stage=routing-build)')

    def test_routing_cause_is_exact_unique_and_bound_to_routing_failure(self):
        fixed = 'CraftOS: OSRM-Build fehlgeschlagen.'
        marker = 'CraftOS-Lab-RoutingCause: prepare.download'
        self.assertEqual(lab_start_failure(marker + '\nprivate\n' + fixed, 1),
                         'Lab stopped before readiness (exit=1, stage=routing-build, routing_phase=prepare.download)')
        for candidate in (marker + ' secret', marker + '\n' + marker, marker + '\nCraftOS-Lab-RoutingCause: private',
                          'CraftOS-Routing-Failure: prepare.download'):
            self.assertEqual(lab_start_failure(candidate + '\n' + fixed, 1),
                             'Lab stopped before readiness (exit=1, stage=routing-build)')

    def test_download_slot_is_fixed_and_preserves_phase(self):
        fixed = 'CraftOS: OSRM-Build fehlgeschlagen.'
        prefix = 'CraftOS-Lab-RoutingCause: '
        for slot in ('one', 'two', 'three', 'four', 'five', 'six'):
            marker = prefix + 'prepare.download.' + slot
            self.assertEqual(lab_start_failure(marker + '\n' + fixed, 1),
                             f'Lab stopped before readiness (exit=1, stage=routing-build, routing_phase=prepare.download, routing_slot={slot})')
            for invalid in (marker + '\n' + marker, marker + '\n' + prefix + 'prepare.download',
                            marker + ' private'):
                self.assertEqual(lab_start_failure(invalid + '\n' + fixed, 1),
                                 'Lab stopped before readiness (exit=1, stage=routing-build)')
        for phase in ('prepare.download.seven', 'prepare.download.', 'prepare.download.1',
                      'prepare.verify.one', 'compile.ninja.one', 'prepare.download.attacker',
                      'prepare.download.one.two'):
            self.assertEqual(lab_start_failure(prefix + phase + '\n' + fixed, 1),
                             'Lab stopped before readiness (exit=1, stage=routing-build)')

    def test_download_slot_cutoff_does_not_infer_ordinal(self):
        fixed = 'CraftOS: OSRM-Build fehlgeschlagen.'
        marker = 'CraftOS-Lab-RoutingCause: prepare.download.one\n'
        tail = marker + 'x' * (65536 - len(marker) - len(fixed) - 1) + '\n' + fixed
        self.assertEqual(len(tail), 65536)
        self.assertEqual(lab_start_failure('prefix' + tail, 1),
                         'Lab stopped before readiness (exit=1, stage=routing-build, routing_phase=prepare.download)')

    def test_actual_lab_tail_marks_whole_log_byte_completeness(self):
        fixed = 'CraftOS: OSRM-Build fehlgeschlagen.'
        marker = 'CraftOS-Lab-RoutingCause: prepare.download.one\n'
        expected = 'Lab stopped before readiness (exit=1, stage=routing-build, routing_phase=prepare.download)'
        for data, complete, slot in (
            ((marker + fixed).encode(), True, True),
            ((marker + 'x'*65536 + '\n' + marker + fixed).encode(), False, False),
            (('prefix' + 'x'*65536 + '\n' + marker + fixed).encode(), False, False),
            (('é'*33000 + '\n' + marker + fixed).encode(), False, False),
            (b'\xff\n' + (marker + fixed).encode(), False, False),
            ((marker.rstrip('\n') + '\r\n' + fixed).encode(), True, False),
        ):
            with tempfile.TemporaryFile() as log:
                log.write(data)
                log.flush()
                tail, actual_complete = lab_tail(log, include_completeness=True)
                self.assertEqual(actual_complete, complete)
                self.assertEqual(lab_start_failure(tail, 1, complete=actual_complete),
                                 expected[:-1] + ', routing_slot=one)' if slot else expected)

    def test_download_slot_is_bound_to_exact_lock_order(self):
        source = (ROOT / 'infrastructure/routing/prepare.sh').read_text()
        # Run the actual lock-loop lines with fake client and verifier. Never
        # run package setup, network, extraction or host path operations.
        prefix = '\n'.join(source.splitlines()[:5])
        loop = source[source.index('routing_slots=('):source.index('routing_phase=prepare.headers')]
        loop = loop.replace('/usr/lib/apt/apt-helper download-file', 'fixture_download')
        loop = loop.replace('sha256sum --strict -c -', 'fixture_verify')
        script = prefix + '\n' + """
snapshot=https://invalid.test/
fixture_index=0
fixture_download() {
    fixture_index=$((fixture_index+1))
    if (( fixture_index == FAIL_SLOT )); then return 100; fi
}
fixture_verify() { cat >/dev/null; }
""" + loop
        lock = (ROOT / 'infrastructure/routing/sources.lock').read_bytes()
        rows = lock.splitlines(keepends=True)
        self.assertEqual(len(rows), 6)
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / 'sources.lock'
            for data, known in ((lock, True), (b''.join(rows[::-1]), False),
                                (b''.join(rows[:5]), False), (lock + rows[0], False)):
                path.write_bytes(data)
                for index in range(1, min(len(data.splitlines()), 6) + 1):
                    result = subprocess.run(['bash', '-c', script], cwd=folder,
                                            env=dict(os.environ, FAIL_SLOT=str(index)),
                                            capture_output=True, text=True, timeout=5)
                    slot = ('one', 'two', 'three', 'four', 'five', 'six')[index - 1]
                    phase = 'prepare.download' + ('.' + slot if known else '')
                    self.assertEqual((result.returncode, result.stdout, result.stderr),
                                     (100, '', f'CraftOS-Routing-Failure: {phase}\n'))

    def test_shell_failure_markers_and_normalization_preserve_status(self):
        for name, phase in [('prepare', 'prepare.download'), ('build', 'compile.ninja')]:
            source = (ROOT / 'infrastructure/routing' / f'{name}.sh').read_text()
            hook = '\n'.join(source.splitlines()[:5]) + f'\nrouting_phase={phase}\nexit 17\n'
            result = subprocess.run(['bash'], input=hook, text=True, capture_output=True)
            self.assertEqual((result.returncode, result.stderr),
                             (17, f'CraftOS-Routing-Failure: {phase}\n'))
        source = (ROOT / 'test.sh').read_text()
        program = re.search(r"tail -c 65536 .*? \| awk -v clipped=.*? '([\s\S]*?)' >&2", source)[1]
        for output, expected in [('private\nCraftOS-Routing-Failure: prepare.download\n',
                                  'CraftOS-Lab-RoutingCause: prepare.download\n'),
                                 ('CraftOS-Routing-Failure: prepare.download.one\n',
                                  'CraftOS-Lab-RoutingCause: prepare.download.one\n'),
                                 ('CraftOS-Routing-Failure: prepare.download.seven\n', ''),
                                 ('CraftOS-Routing-Failure: compile.ninja.one\n', ''),
                                 ('CraftOS-Routing-Failure: prepare.download.one\nCraftOS-Routing-Failure: prepare.download\n', ''),
                                 ('CraftOS-Routing-Failure: prepare.download\n' * 2, ''),
                                 ('CraftOS-Routing-Failure: private\n', ''),
                                 ('CraftOS-Routing-Failure: prepare.download\nCraftOS-Routing-Failure: private\n', ''),
                                 ('CraftOS-Routing-Failure: prepare.download\nCraftOS-Lab-RoutingCause: compile.ninja\n', ''),
                                 ('prefix CraftOS-Routing-Failure: prepare.download\n', ''),
                                 ('CraftOS-Routing-Failure: prepare.download\nCraftOS-Routing-Failure: prepare.index extra\n', '')]:
            result = subprocess.run(['awk', '-v', f'clipped={len(output.encode())}', program], input=output, text=True,
                                    capture_output=True, check=True)
            self.assertEqual(result.stdout, expected)
        for size in ('65537', '', 'invalid'):
            cut = subprocess.run(['awk', '-v', f'clipped={size}', program],
                                 input='private\nCraftOS-Routing-Failure: prepare.download.one\n',
                                 text=True, capture_output=True, check=True)
            self.assertEqual(cut.stdout, 'CraftOS-Lab-RoutingCause: prepare.download\n')
        raw_filter = re.search(r"tail -15 .*? \| awk '([^']*)' >&2", source)[1]
        hostile = ('useful local output\nCraftOS-Lab-RoutingCause: compile.ninja\n'
                   'embedded\rCraftOS-Lab-RoutingCause: prepare.index\n'
                   'embedded\x0bCraftOS-Lab-RoutingCause: prepare.verify\n'
                   'other local output\n')
        result = subprocess.run(['awk', raw_filter], input=hostile, text=True,
                                capture_output=True, check=True)
        self.assertEqual(result.stdout, 'useful local output\nother local output\n')

    def test_shell_actual_tail_rejects_unknown_size_and_hidden_duplicate(self):
        source = (ROOT / 'test.sh').read_text()
        start = source.index('tail -c 65536 "$scratch/router.log"')
        end = source.index(' >&2 || true', start) + len(' >&2 || true')
        pipeline = source[start:end]
        marker = b'CraftOS-Routing-Failure: prepare.download.one\n'
        expected = b'CraftOS-Lab-RoutingCause: prepare.download\n'
        with tempfile.TemporaryDirectory() as folder:
            log = Path(folder) / 'router.log'
            for data, stub, result in (
                (marker, '', b'CraftOS-Lab-RoutingCause: prepare.download.one\n'),
                (marker + b'x'*65536 + b'\n' + marker, '', expected),
                (marker, 'wc() { printf "23"; return 1; }', expected),
                (marker, 'wc() { printf "invalid"; }', expected),
                (marker, 'wc() { return 127; }', expected),
            ):
                log.write_bytes(data)
                run = subprocess.run(['bash', '-c', stub + '\n' + pipeline],
                                     env=dict(os.environ, scratch=folder),
                                     capture_output=True, timeout=5)
                self.assertEqual((run.returncode, run.stdout, run.stderr), (0, b'', result))

    def test_only_bounded_tail_is_classified(self):
        fixed = 'CraftOS: OSRM-Build fehlgeschlagen.'
        self.assertEqual(lab_start_failure(fixed + '\n' + 'x' * 65536, 1),
                         'Lab stopped before readiness (exit=1, stage=unknown)')


class LabShutdownTests(unittest.TestCase):
    def test_phase_is_fixed_and_latest_known(self):
        self.assertEqual(lab_phase('CraftOS-Lab-Phase: engine\nprivate\n'
                                   'CraftOS-Lab-Phase: routing-build\nsecret'), 'routing-build')
        for line in ('CraftOS-Lab-Phase: private', 'CraftOS-Lab-Phase: routing-build secret',
                     'prefix CraftOS-Lab-Phase: engine'):
            self.assertEqual(lab_phase(line), 'unknown')

    def test_running_startup_interrupt_targets_only_own_session(self):
        process = Mock(pid=4711)
        process.poll.return_value = None
        with patch('tests.integration.local_lab_smoke.os.killpg') as kill:
            stop_lab(process, startup_failed=True)
        kill.assert_called_once_with(4711, signal.SIGINT)
        process.wait.assert_called_once_with(timeout=60)
        process.send_signal.assert_not_called()

    def test_ready_lab_uses_normal_interrupt(self):
        process = Mock(pid=4711)
        process.poll.return_value = None
        with patch('tests.integration.local_lab_smoke.os.killpg') as kill:
            stop_lab(process, startup_failed=False)
        kill.assert_not_called()
        process.send_signal.assert_called_once_with(signal.SIGINT)
        process.wait.assert_called_once_with(timeout=60)

    def test_shutdown_timeout_escalates_only_own_session_without_raw_command(self):
        process = Mock(pid=4711)
        process.poll.return_value = None
        process.wait.side_effect = [subprocess.TimeoutExpired('private command', 60), -9]
        with patch('tests.integration.local_lab_smoke.os.killpg') as kill:
            with self.assertRaisesRegex(RuntimeError, '^Lab shutdown timed out; graceful cleanup not verified$'):
                stop_lab(process, startup_failed=True)
        self.assertEqual([call.args for call in kill.call_args_list],
                         [(4711, signal.SIGINT), (4711, signal.SIGKILL)])
        self.assertEqual([call.kwargs for call in process.wait.call_args_list],
                         [{'timeout': 60}, {'timeout': 5}])

    def test_os_error_is_sanitized(self):
        process = Mock(pid=4711)
        process.poll.return_value = None
        with patch('tests.integration.local_lab_smoke.os.killpg', side_effect=PermissionError('private path')):
            with self.assertRaisesRegex(RuntimeError, '^Lab shutdown failed; graceful cleanup not verified$'):
                stop_lab(process, startup_failed=True)

    def test_actual_startup_session_interrupts_blocked_child_and_reaps_launcher(self):
        # Both processes have an explicit handler. The child alone announces
        # readiness, after its handler is installed and it shares our test
        # launcher's new session. The launcher waits for the child to end;
        # signalling only the launcher cannot make the test pass.
        child = ("import signal, sys; "
                 "signal.signal(signal.SIGINT, lambda *_: sys.exit(0)); "
                 "print('child-ready', flush=True); signal.pause()")
        launcher = ("import signal, subprocess, sys; "
                    "signal.signal(signal.SIGINT, lambda *_: None); "
                    "p = subprocess.Popen([sys.executable, '-c', sys.argv[1]]); "
                    "sys.exit(p.wait())")
        with subprocess.Popen([sys.executable, '-c', launcher, child], stdout=subprocess.PIPE,
                              stderr=subprocess.PIPE, start_new_session=True, text=True) as process:
            try:
                self.assertTrue(select.select([process.stdout], [], [], 5)[0],
                                'Synthetic child did not install its handler')
                self.assertEqual(process.stdout.readline().strip(), 'child-ready')
                stop_lab(process, startup_failed=True, timeout=5)
                self.assertEqual(process.returncode, 0)
                output, error = process.communicate(timeout=5)
                self.assertEqual((output, error), ('', ''))
            finally:
                # The process group is owned by this test. Never signal others.
                if process.poll() is None:
                    os.killpg(process.pid, signal.SIGKILL)

    def test_actual_unresponsive_launcher_is_bounded(self):
        launcher = ("import signal; signal.signal(signal.SIGINT, signal.SIG_IGN); "
                    "print('ready', flush=True); signal.pause()")
        with subprocess.Popen([sys.executable, '-c', launcher], stdout=subprocess.PIPE,
                              stderr=subprocess.PIPE, start_new_session=True, text=True) as process:
            try:
                self.assertTrue(select.select([process.stdout], [], [], 5)[0])
                self.assertEqual(process.stdout.readline().strip(), 'ready')
                with self.assertRaisesRegex(RuntimeError, '^Lab shutdown timed out; graceful cleanup not verified$'):
                    stop_lab(process, startup_failed=True, timeout=.2)
                self.assertEqual(process.returncode, -signal.SIGKILL)
                self.assertEqual(process.communicate(timeout=5), ('', ''))
            finally:
                if process.poll() is None:
                    os.killpg(process.pid, signal.SIGKILL)

    def test_routing_budget_extension_is_fixed_and_startup_is_independently_bounded(self):
        budget = LabReadinessBudget(100, True)
        budget.observe(180, 'application-build')
        self.assertEqual(budget.deadline, 1300)
        budget.observe(200, 'routing-build')
        self.assertEqual(budget.deadline, 1900)
        budget.observe(1100, 'routing-build')
        self.assertEqual(budget.deadline, 1900)
        budget.observe(1250, 'database-image')
        self.assertEqual(budget.deadline, 1850)
        budget.observe(1700, 'test-seed')
        budget.observe(1800, 'routing-build')
        self.assertEqual(budget.deadline, 1850)

    def test_routing_budget_never_extends_other_runs_or_expired_and_total_cap(self):
        ordinary = LabReadinessBudget(0, False)
        ordinary.observe(100, 'routing-build')
        ordinary.observe(200, 'database-image')
        self.assertEqual(ordinary.deadline, 1200)
        expired = LabReadinessBudget(0, True)
        expired.observe(1200, 'routing-build')
        self.assertEqual(expired.deadline, 1200)
        late = LabReadinessBudget(0, True)
        late.observe(100, 'routing-build')
        late.observe(1700, 'database-image')
        self.assertEqual(late.deadline, 1800)
        early = LabReadinessBudget(0, True)
        early.observe(200, 'database-image')
        early.observe(300, 'routing-build')
        self.assertEqual(early.deadline, 800)

    def test_nonzero_exit_reports_last_observation_and_fixed_cause(self):
        process = Mock()
        process.poll.return_value = 1
        tail = 'CraftOS-Lab-RoutingCause: prepare.index\nCraftOS: OSRM-Build fehlgeschlagen.'
        with patch('tests.integration.local_lab_smoke.subprocess.run'), \
             patch('tests.integration.local_lab_smoke.subprocess.Popen', return_value=process), \
             patch('tests.integration.local_lab_smoke.tempfile.TemporaryFile'), \
             patch('tests.integration.local_lab_smoke.os.pread', return_value=b''), \
             patch('tests.integration.local_lab_smoke.lab_tail', return_value=(tail, True)), \
             patch('tests.integration.lab_build.BuildObservation.report') as build, \
             patch('tests.integration.routing_build.RoutingObservation.failure_report') as routing, \
             patch('tests.integration.local_lab_smoke.stop_lab'):
            with self.assertRaisesRegex(RuntimeError, r'routing_phase=prepare.index'):
                verify_lab('podman')
        build.assert_called_once_with(True)
        routing.assert_called_once_with()

    def test_original_startup_timeout_survives_cleanup_timeout(self):
        process = Mock()
        with patch('tests.integration.local_lab_smoke.subprocess.run'), \
             patch('tests.integration.local_lab_smoke.subprocess.Popen', return_value=process), \
             patch('tests.integration.local_lab_smoke.time.monotonic', side_effect=[0, 1201]), \
             patch('tests.integration.local_lab_smoke.lab_tail', return_value='CraftOS-Lab-Phase: routing-build'), \
             patch('tests.integration.local_lab_smoke.stop_lab',
                   side_effect=RuntimeError('Lab shutdown timed out; graceful cleanup not verified')):
            with self.assertRaisesRegex(RuntimeError, r'^Lab startup timed out \(stage=routing-build\)$') as result:
                verify_lab('docker')
        self.assertEqual(result.exception.__notes__, ['Lab shutdown timed out; graceful cleanup not verified'])


class LocalLabTests(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(prefix='craftos lab ')
        self.addCleanup(scratch.cleanup)
        self.path = Path(scratch.name)
        for name in ('bash', 'env', 'dirname', 'find', 'tar', 'mktemp', 'mkdir', 'awk', 'sleep', 'rm', 'cat'):
            (self.path / name).symlink_to('/usr/bin/' + name)
        engine = self.path / 'podman'
        engine.write_text(ENGINE)
        engine.chmod(0o700)

    def launch(self, **settings):
        return subprocess.Popen([ROOT / 'test.sh'], cwd=self.path, text=True,
                                stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                                env={'PATH': str(self.path), 'HOME': str(self.path), **settings})

    def start_and_interrupt(self, **settings):
        with self.launch(**settings) as process:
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
        self.assertEqual(lab_phase(output), 'test-metadata')
        self.assertIn('Prüfeinsatz Nordhafen · 31.10.2027 · 11:00–12:00 Uhr in Berlin', output)
        self.assertIn('Eigene Zeiten am 15.01.2026', output)
        self.assertIn('Zeitwerk · Vier Augen', output)
        self.assertIn('Monatswerk · Monatsfreigabe', output)
        self.assertIn('Eigene Monatszeiten → 2027-09', output)
        self.assertIn('Wochenwerk · Wochenmodell', output)
        self.assertIn('Warnwerk · Arbeitszeitwarnungen', output)
        self.assertIn('Arbeitszeitwarnungen prüfen → 03.02.2025 → Warnungen laden', output)
        self.assertIn('Eigene Zeiten → Tagesauswertung → 18.01.2027 → Tag auswerten', output)
        self.assertIn('Kim Beispiel (WW-01) → Wochenmodell → Korrigieren → Version 2', output)
        self.assertIn('--show-access', output)
        self.assertIn('--show-review-access', output)
        self.assertIn('--renew-access', output)
        self.assertNotIn('synthetic', output)
        build, startup = lab_timing(output)
        self.assertGreaterEqual(build, 0)
        self.assertGreaterEqual(startup, 0)
        inputs = (self.path / 'inputs').read_text()
        self.assertIn('apps/web/package-lock.json', inputs)
        self.assertIn('src/Host/Web/Program.cs', inputs)
        self.assertIn('tools/lab_warning_review.py', inputs)
        self.assertNotIn('.craftos-dev', inputs)
        self.assertNotIn('.env', inputs)
        calls = (self.path / 'calls').read_text()
        name = (self.path / 'owner').read_text().strip()
        self.assertIn('-p 127.0.0.1::4173', calls)
        self.assertIn(f'--network container:{name}-pg', calls)
        self.assertIn(f'rm -fv {name}-app\n', calls)
        self.assertIn(f'rm -fv {name}-pg\n', calls)
        self.assertIn(f'network rm {name}\n', calls)
        return calls.splitlines(), output

    def test_interactive_start_and_interrupt_without_host_developer_tools(self):
        calls, _ = self.start_and_interrupt()
        self.assertTrue(any(c.startswith('image inspect docker.io/library/postgres@sha256:') for c in calls))
        self.assertFalse(any(c.startswith('pull ') for c in calls))

    def test_access_command_keeps_local_profile_and_paths_with_spaces(self):
        _, output = self.start_and_interrupt(DOCKER_API_VERSION='1.39', DOCKER_CONFIG='synthetic-config',
                                             XDG_RUNTIME_DIR=str(self.path / 'runtime dir'))
        profile = (self.path / 'profile').read_text().splitlines()
        name = (self.path / 'owner').read_text().strip()
        commands = [shlex.split(line) for line in output.splitlines() if line.strip().startswith('env -i ')]
        prefix = ['env', '-i', *profile, 'podman', '--remote=false', 'exec', f'{name}-app',
                  'python3', '-IB', '/lab/tools/test_lab.py']
        self.assertEqual(commands, [[*prefix, action, name] for action in
                                    ('--show-access', '--show-review-access', '--renew-access')])
        calls = (self.path / 'calls').read_text()
        self.assertIn(f'-e CRAFTOS_LAB_RUN={name}', calls)
        for action in ('--show-access', '--show-review-access', '--renew-access'):
            self.assertNotIn(action, calls)

    def test_missing_image_is_pulled_once_before_start(self):
        (self.path / 'missing-image').touch()
        calls, _ = self.start_and_interrupt()
        image = next(c.removeprefix('image inspect ') for c in calls if c.startswith('image inspect '))
        self.assertEqual([c for c in calls if c.startswith('pull ')], ['pull ' + image])
        network = next(i for i, c in enumerate(calls) if c.startswith('network create '))
        self.assertLess(calls.index('pull ' + image), network)

    def test_failed_pull_stops_before_creating_resources(self):
        (self.path / 'missing-image').touch()
        (self.path / 'pull-fails').touch()
        with self.launch() as process:
            output, _ = process.communicate(timeout=10)
        self.assertNotEqual(process.returncode, 0)
        self.assertIn('PostgreSQL-Image konnte nicht geladen werden.', output)
        self.assertIn('Netzwerk, Zugriff auf Docker Hub und freien Speicherplatz prüfen.', output)
        self.assertNotIn('synthetic-', output)
        self.assertNotIn('Testlabor bereit', output)
        self.assertNotIn('Start bis Bereitschaft', output)
        calls = (self.path / 'calls').read_text().splitlines()
        self.assertEqual(sum(c.startswith('pull ') for c in calls), 1)
        self.assertFalse(any(c.startswith(('network ', 'run ')) for c in calls))

    def test_start_failure_removes_only_matching_resources(self):
        (self.path / 'fail').touch()
        (self.path / 'foreign').touch()
        with self.launch() as process:
            output, _ = process.communicate(timeout=10)
        self.assertNotEqual(process.returncode, 0)
        self.assertNotIn('Testlabor bereit', output)
        self.assertNotIn('Start bis Bereitschaft', output)
        calls = (self.path / 'calls').read_text()
        name = (self.path / 'owner').read_text().strip()
        self.assertIn(f'rm -fv {name}-app', calls)
        self.assertNotIn(f'rm -fv {name}-pg', calls)
        self.assertIn(f'network rm {name}', calls)

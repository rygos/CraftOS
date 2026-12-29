"""Synthetic preflight only. Never invoke an SDK or a real simulator."""
import io, json, os, subprocess, unittest
from pathlib import Path
from contextlib import redirect_stdout
from unittest.mock import Mock, patch

import ios2
import session


class Probe(unittest.TestCase):
    @patch('ios2.platform.mac_ver', return_value=('15.8.3',))
    @patch('ios2.platform.system', return_value='Darwin')
    @patch('ios2.platform.machine', return_value='x86_64')
    @patch('session.baseline', return_value={1})
    @patch('session.call', return_value='1'*40)
    def test_guards(self, call, *_):
        env = dict(GITHUB_ACTIONS='true', RUNNER_ENVIRONMENT='github-hosted',
                   GITHUB_REPOSITORY=ios2.REPO, GITHUB_EVENT_NAME='push', GITHUB_REF=ios2.REF,
                   GITHUB_WORKFLOW_REF=ios2.REPO+'/.github/workflows/'+ios2.NAME+'.yml@'+ios2.REF,
                   GITHUB_SHA='1'*40, GITHUB_EVENT_PATH='synthetic', GITHUB_RUN_NUMBER='1',
                   GITHUB_RUN_ATTEMPT='1', RUNNER_OS='macOS')
        event = dict(created=True, forced=False, deleted=False, after='1'*40, before='0'*40,
                     ref=ios2.REF, repository=dict(private=False, visibility='public', full_name=ios2.REPO))
        with patch.dict(os.environ, env, clear=True), patch('ios2.Path.read_text', return_value=json.dumps(event)):
            steps = []
            self.assertEqual(ios2.preflight(steps.append), {1})
            self.assertEqual(steps[-1], 'MAC_VERSION')
            call.assert_called_once_with('git', 'rev-parse', 'HEAD')
            for key, value, step in [('GITHUB_REF', 'other', 'GITHUB_REF'),
                                     ('GITHUB_RUN_ATTEMPT', '2', 'ATTEMPT'),
                                     ('RUNNER_OS', 'Linux', 'RUNNER_OS')]:
                with patch.dict(os.environ, {key: value}), self.assertRaises(ValueError):
                    ios2.preflight(steps.append)
                self.assertEqual(steps[-1], step)

    @patch('session.sp.Popen')
    @patch('session.finish')
    def test_first_error_survives_cleanup(self, finish, popen):
        report = ios2.Report()
        with patch('session.diagnose', report), redirect_stdout(io.StringIO()):
            report.at('HEAD')
            with self.assertRaises(KeyError):
                with session.child('synthetic'):
                    session.mark('LEADER_PRESENT')
                    raise KeyError('private detail')
            finish.assert_called_once_with(popen.return_value)
            self.assertEqual(report.first, 'FAIL HEAD.LEADER_PRESENT MISSING')
        report = ios2.Report()
        with patch('session.diagnose', report), patch('builtins.print', side_effect=BrokenPipeError()):
            with session.child('synthetic'):
                pass
        self.assertEqual(finish.call_count, 2)
        self.assertTrue(report.first.startswith('FAIL '))

    @patch('session.os.getpid', return_value=359001)
    @patch('session.os.getsid')
    @patch('session.sp.Popen')
    def test_observer(self, ps, sid, getpid):
        pid = 359001
        ps.return_value.pid = pid+1
        ps.return_value.returncode = 0
        row = f'{pid} 1 {pid} {os.getuid()} Zs'.encode()
        ps.return_value.communicate.return_value = (row, None)
        sid.side_effect = ProcessLookupError()
        self.assertEqual(session.snapshot()[pid].sid, None)
        for data, exc, expected in [(b'private detail', None, 'PS_FIELDS INVALID'),
                                    (row, PermissionError('private detail'), 'PS_GETSID DENIED')]:
            ps.return_value.communicate.return_value = (data, None)
            sid.side_effect = exc
            report, output = ios2.Report(), io.StringIO()
            with patch('session.diagnose', report), redirect_stdout(output):
                report.at('BASELINE')
                try:
                    session.snapshot()
                except Exception as error:
                    report(None, error)
                report.at('CLEANUP')
                report(None, RuntimeError())
            self.assertEqual(report.first, 'FAIL BASELINE.'+expected)
            self.assertNotIn('private detail', output.getvalue())
            self.assertNotIn(str(pid), output.getvalue())

    @patch('session.sys.platform', 'darwin')
    @patch('session.os.killpg')
    @patch('session.time.sleep')
    @patch('session.snapshot')
    def test_leader_gap(self, snap, sleep, send):
        p = Mock(pid=359001, returncode=None)
        row = session.Row(os.getpid(), p.pid, os.getuid(), p.pid, True)
        valid = {p.pid: row}
        snap.side_effect = [{}, valid]
        self.assertEqual(session.observe(p), (valid, {p.pid}))
        sleep.assert_called_once_with(.05)
        self.assertTrue(0 < snap.call_args.kwargs['timeout'] <= .5)
        for bad in (row._replace(parent=os.getpid()+1), row._replace(uid=row.uid+1),
                    row._replace(sid=1), row._replace(group=1)):
            for frames in ([{p.pid: bad}], [{}, {p.pid: bad}]):
                snap.side_effect = frames
                with self.assertRaises(ValueError):
                    session.observe(p)
        snap.side_effect = [{p.pid+1: row._replace(uid=row.uid+1)}]
        with self.assertRaises(ValueError):
            session.observe(p)
        snap.side_effect = [{}, {}]
        with self.assertRaises(KeyError):
            session.finish(p)
        snap.side_effect = [{}]
        with self.assertRaises(ValueError):
            session.observe(p, deadline=0)
        with patch('session.sys.platform', 'linux'), self.assertRaises(KeyError):
            snap.side_effect = [{}]
            session.observe(p)
        snap.side_effect = [{}]
        sleep.side_effect = InterruptedError()
        with self.assertRaises(InterruptedError):
            session.observe(p)
        p.returncode = 0
        snap.side_effect = [{}]
        with self.assertRaises(ValueError):
            session.observe(p)
        send.assert_not_called()
        p.poll.assert_not_called()
        p.wait.assert_not_called()

    @patch('session.sys.platform', 'darwin')
    @patch('session.os.killpg')
    @patch('session.time.sleep')
    @patch('session.snapshot')
    @patch('session.sp.Popen')
    def test_cleanup_cannot_turn_missing_leader_into_success(self, start, snap, sleep, send):
        p = start.return_value
        p.pid, p.returncode = 359001, None
        valid = {p.pid: session.Row(os.getpid(), p.pid, os.getuid(), p.pid, True)}
        def reap(timeout):
            p.returncode = 0
        p.wait.side_effect = reap
        # Observation fails twice. Cleanup independently recovers its own leader.
        snap.side_effect = [{}, {}, {}, valid, valid, {}]
        with self.assertRaises(KeyError):
            session.call('synthetic')
        start.assert_called_once()
        p.wait.assert_called_once_with(2)
        p.poll.assert_not_called()
        send.assert_not_called()
        self.assertEqual(snap.call_count, 6)
        start.reset_mock()
        p.returncode = None
        snap.side_effect = [{}, valid, valid, valid, {}]
        self.assertEqual(session.call('synthetic'), '')
        start.assert_called_once()
        p.wait.assert_called_once_with(2)
        p.poll.assert_not_called()
        send.assert_not_called()

    def test_bounded_labels(self):
        report, output = ios2.Report(), io.StringIO()
        with redirect_stdout(output):
            for _ in range(1000):
                report.at('CLONE')
                report('PS_START')
            report.at('private/path')
            report('private detail')
        self.assertEqual(output.getvalue().splitlines(), ['CHECK CLONE.CHECK', 'CHECK CLONE.PS_START'])
        self.assertEqual(report.first, 'FAIL ENTRY UNKNOWN_PHASE')
        for error, kind in [(UnicodeError('private'), 'UNICODE'), (Exception('private'), 'OTHER'),
                            (subprocess.CalledProcessError(1, 'private'), 'EXIT')]:
            self.assertEqual(ios2.category(error), kind)

    @patch('ios2.run.call')
    @patch('ios2.Path.read_text', return_value=ios2.run.ENGINE)
    def test_setup_first_error(self, read, call):
        for failure, expected in [(subprocess.TimeoutExpired('private', 1), 'CLONE.CHECK TIMEOUT'),
                                  ('private', 'VERSION_JSON.CHECK JSON')]:
            report, output = ios2.Report(), io.StringIO()
            call.side_effect = [failure] if isinstance(failure, Exception) else ['', ios2.run.SDK, failure]
            with patch.dict(os.environ), patch('session.diagnose', report), redirect_stdout(output):
                try:
                    ios2.run.setup(Path('private'), False)
                except Exception as error:
                    report(None, error)
                report.at('REMOVE')
                report(None, RuntimeError())
            self.assertEqual(report.first, 'FAIL '+expected)
            self.assertNotIn('private', output.getvalue())

    @patch('run.socket.socket')
    @patch('run.source')
    def test_logging_failure_does_not_skip_owned_cleanup(self, source, sock):
        report, devices, actions = ios2.Report(), [], []
        uid = '00000000-0000-4000-8000-000000000359'

        def fake(*args, **kw):
            if args[0] == 'flutter':
                return ''
            action = args[2]
            if action == 'list':
                return json.dumps({'devices': {'com.apple.CoreSimulator.SimRuntime.iOS-18-5': devices}})
            if action == 'create':
                devices.append(dict(udid=uid, name=args[3], deviceTypeIdentifier=args[4], state='Shutdown'))
                return uid
            self.assertEqual(args[3], uid)
            actions.append(action)
            if action == 'bootstatus':
                devices[0]['state'] = 'Booted'
                raise RuntimeError('private detail')
            if action == 'shutdown':
                devices[0]['state'] = 'Shutdown'
            if action == 'delete':
                devices.clear()

        def log(*args, **kw):
            if args[-1] == 'STOP_OWNER.CHECK':
                raise BrokenPipeError()

        with patch('session.diagnose', report), patch('run.call', side_effect=fake), patch('builtins.print', side_effect=log):
            with self.assertRaises(RuntimeError):
                ios2.run.ios(Path('private'))
        self.assertEqual(report.first, 'FAIL BOOT.CHECK STATE')
        self.assertEqual(actions, ['bootstatus', 'shutdown', 'delete'])
        self.assertEqual(devices, [])


if __name__ == '__main__':
    unittest.main()

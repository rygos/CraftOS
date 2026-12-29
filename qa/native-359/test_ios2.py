"""Synthetic preflight only. Never invoke an SDK or a real simulator."""
import io, json, os, unittest
from contextlib import redirect_stdout
from unittest.mock import patch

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


if __name__ == '__main__':
    unittest.main()

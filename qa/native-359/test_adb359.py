"""Synthetic initial handshake only. No sockets, ADB, device or ACL calls."""
import io, os, signal, unittest
from contextlib import redirect_stdout
from types import SimpleNamespace as NS
from unittest.mock import mock_open, patch

import run, session
from adb359 import BuildSteps, Trace


class Handshake(unittest.TestCase):
    def setUp(self):
        self.log = self.enterContext(redirect_stdout(io.StringIO()))
        self.trace = Trace()
        self.server = NS(pid=359)
        self.wait = self.enterContext(patch('adb359.os.waitid', return_value=None))
        self.enterContext(patch('run.os.getpgid', return_value=359))
        self.sid = self.enterContext(patch('run.os.getsid', return_value=359))
        self.enterContext(patch('run.os.readlink', return_value='socket:[42]'))
        self.enterContext(patch('run.Path.iterdir', return_value=['private']))
        self.table = self.enterContext(patch('run.Path.read_text', return_value='header'))
        self.sleep = self.enterContext(patch('run.time.sleep'))

    def test_binary_and_cli(self):
        tmp = run.Path('/private')
        binary = tmp/'sdk/platform-tools/adb'
        elf = b'\x7fELF\x02\x01\x01' + bytes(11) + b'\x3e\x00'
        help_text = ('Android Debug Bridge version 1.0.41\nVersion 37.0.3-123\nprivate\n'
                     ' -L SOCKET  listen on given socket for adb server [default=tcp:localhost:5037]')
        with (patch('run.shutil.which', return_value=str(binary)) as which,
              patch('run.Path.is_file', return_value=True), patch('run.Path.is_symlink', return_value=False) as link,
              patch('run.Path.open', mock_open(read_data=elf)) as read, patch('run.call', return_value=help_text) as call):
            run.adb_preflight(tmp, self.trace)
            call.assert_called_once_with(binary, 'help', limit=15)
            for bad, label in [(help_text.replace('37.0.3', '37.0.30'), 'ADB_VERSION'),
                               (help_text.replace('localhost', '0.0.0.0'), 'ADB_CLI'),
                               (help_text+'\n-L SOCKET', 'ADB_CLI')]:
                call.return_value = bad
                with self.assertRaises(ValueError):
                    run.adb_preflight(tmp, self.trace)
                self.assertEqual(self.trace.current, label)
            call.reset_mock()
            read.return_value.read.return_value = elf[:18]+b'\xb7\x00'
            for path, symlink, label in [(str(binary), False, 'ADB_ABI'), (str(binary), True, 'ADB_PATH'),
                                         ('private', False, 'ADB_PATH')]:
                which.return_value, link.return_value = path, symlink
                with self.assertRaises(ValueError):
                    run.adb_preflight(tmp, self.trace)
                self.assertEqual(self.trace.current, label)
            call.assert_not_called()
        self.assertNotIn('private', self.log.getvalue())

    def test_signals(self):
        for code, kind in [(os.CLD_KILLED, 'SERVER_KILLED'), (os.CLD_DUMPED, 'SERVER_DUMPED')]:
            for sig in (signal.SIGABRT, signal.SIGSEGV, signal.SIGILL, signal.SIGBUS,
                        signal.SIGSYS, signal.SIGKILL, signal.SIGTERM, 98765):
                trace = Trace()
                self.wait.return_value = NS(si_pid=359, si_code=code, si_status=sig)
                with self.assertRaises(RuntimeError) as caught:
                    run.await_adb(self.server, trace)
                trace.failure(caught.exception)
                self.assertIn('CHECK '+kind, trace.seen)
                self.assertEqual(trace.first, 'FAIL '+getattr(sig, 'name', 'SIGOTHER')+' STATE')
                self.wait.assert_called_with(os.P_PID, 359, os.WEXITED | os.WNOHANG | os.WNOWAIT)
        self.assertNotIn('98765', self.log.getvalue())

    def test_build_evidence(self):
        with (patch('run.Path.mkdir'), patch('run.Path.exists', return_value=False) as exists,
              patch('run.Path.is_file', return_value=True), patch('run.Path.stat', return_value=NS(st_size=1)),
              patch('run.digest') as digest, patch('run.call') as call):
            tmp = run.Path('/private')
            for ref, prefix in [(run.BASE, 'BASE_'), (run.PRODUCT, 'PRODUCT_')]:
                call.reset_mock()
                digest.side_effect = ['lock', 'lock', 'pin', 'pin', 'script', 'script', 'jar', 'jar']
                run.apk(tmp, ref, self.trace)
                self.assertEqual(self.trace.current, prefix+'APK_FILE')
                self.assertEqual(call.call_args_list[2].args, ('flutter', 'pub', 'get', '--enforce-lockfile'))
                self.assertEqual(call.call_args_list[3].args, ('flutter', 'build', 'apk', '--debug', '--no-pub'))
                for label in ('ARCHIVE', 'EXTRACT', 'LOCK_READ', 'PUB', 'PIN_READ', 'APK', 'JAR_CACHE'):
                    self.assertIn('CHECK '+prefix+label, self.trace.seen)
            for index, label in [(1, 'LOCK_MATCH'), (3, 'PIN_MATCH'), (5, 'SCRIPT_MATCH'), (7, 'JAR_MATCH')]:
                digest.side_effect = ['same']*index + ['private']
                with self.assertRaises(ValueError):
                    run.apk(tmp, run.BASE, self.trace)
                self.assertEqual(self.trace.current, 'BASE_'+label)
            exists.return_value = True
            digest.side_effect = ['lock', 'lock', 'pin']
            with self.assertRaises(ValueError):
                run.apk(tmp, run.PRODUCT, self.trace)
            self.assertEqual(self.trace.current, 'PRODUCT_WRAPPER_ABSENT')
        self.assertNotIn('private', self.log.getvalue())

    def test_command_outcomes(self):
        with (patch('session.ctypes.CDLL') as lib, patch('session.sp.Popen') as spawn,
              patch('session.snapshot', return_value={359: NS(zombie=True)}),
              patch('session.members') as members, patch('session.finish') as finish):
            lib.return_value.prctl.return_value = 0
            for code, label in [(1, 'EXIT CHECK'), (-9, 'SIGNAL CHECK'), (0, 'WAIT TIMEOUT')]:
                trace = Trace()
                spawn.return_value = NS(pid=359, returncode=code)
                members.side_effect = None if code else session.sp.TimeoutExpired('private', 1)
                finish.side_effect = None if code else OSError('private')
                with self.assertRaises(ValueError if code else OSError) as caught:
                    session.call('private', trace=BuildSteps(trace, 'BASE_').step('PUB'))
                trace.failure(caught.exception)
                self.assertEqual(trace.first, 'FAIL BASE_PUB_'+label)
                if not code:
                    self.assertIn('ALSO FAIL BASE_PUB_CLEANUP OS', trace.seen)
            self.assertEqual(finish.call_count, 3)
        self.assertNotIn('private', self.log.getvalue())

    def test_observer_categories(self):
        with patch('session.sp.Popen') as spawn, patch('session.os.getsid') as sid:
            ps = spawn.return_value
            ps.pid = 900001
            for data, code, error, reason in [
                    (b'', 1, None, 'PS_EXIT'), (b'', 0, None, 'PS_SELF'),
                    (b'private', 0, None, 'PS_FIELDS'), (b'private 1 2 3 S', 0, None, 'PS_NUMBER'),
                    (b'900002 1 2 3 S', 0, PermissionError(), 'PS_SID'),
                    (b'900002 1 2 3 S', 0, ProcessLookupError(), 'ANCHOR_LOOKUP')]:
                ps.communicate.return_value = (data, None)
                ps.returncode, sid.side_effect = code, error
                with self.assertRaises(session.ObservationError) as caught:
                    session.snapshot(900002)
                self.assertEqual(caught.exception.args, (session.Fault[reason],))
            ps.communicate.side_effect = session.sp.TimeoutExpired('private', 5)
            with self.assertRaises(session.ObservationError) as caught:
                session.snapshot()
            self.assertEqual(caught.exception.args, (session.Fault.PS_TIMEOUT,))
            ps.kill.assert_called_once()
            ps.wait.assert_called_once_with(3)
        self.trace.failure(session.ObservationError('private'))
        self.assertEqual(self.trace.first, 'FAIL ENTRY CHECK')
        self.assertNotIn('private', self.log.getvalue())

    def test_wait_and_cleanup_never_signal_uncertain_family(self):
        leader = 900002
        anchor = session.Row(os.getpid(), leader, os.getuid(), leader, False)
        member = anchor._replace(parent=leader)
        outside = member._replace(group=900003, sid=900003)
        with (patch('session.ctypes.CDLL') as lib, patch('session.sp.Popen') as spawn,
              patch('session.snapshot') as snapshot, patch('session.os.killpg') as send):
            lib.return_value.prctl.return_value = 0
            spawn.return_value = NS(pid=leader)
            for row, child, reason in [
                    (None, None, 'ANCHOR_MISSING'), (anchor._replace(parent=0), None, 'ANCHOR_PARENT'),
                    (anchor._replace(group=1), None, 'ANCHOR_GROUP'),
                    (anchor._replace(uid=anchor.uid+1), None, 'ANCHOR_UID'),
                    (anchor._replace(sid=1), None, 'ANCHOR_SID'),
                    (anchor, member._replace(group=1), 'MEMBER_GROUP'),
                    (anchor, member._replace(uid=anchor.uid+1), 'MEMBER_UID'),
                    (anchor, member._replace(sid=1), 'MEMBER_SID'),
                    (anchor, outside, 'CHILD_OUTSIDE'),
                    (anchor, outside._replace(zombie=True, sid=None), 'CHILD_ZOMBIE')]:
                trace = Trace()
                snapshot.return_value = {leader: row} if row else {}
                if child:
                    snapshot.return_value[900003] = child
                with self.assertRaises(session.ObservationError) as caught:
                    session.call('private', trace=BuildSteps(trace, 'BASE_').step('APK'))
                trace.failure(caught.exception)
                self.assertEqual(trace.first, 'FAIL BASE_APK_WAIT '+reason)
                self.assertIn('ALSO FAIL BASE_APK_CLEANUP '+reason, trace.seen)
                self.assertNotIn('CHECK BASE_APK_CLEAN', trace.seen)
            send.assert_not_called()
        for raw in ('private', '900002', '900003'):
            self.assertNotIn(raw, self.log.getvalue())

    def test_cleanup_rechecks(self):
        leader = 900002
        row = session.Row(os.getpid(), leader, os.getuid(), leader, False)
        with (patch('session.snapshot', return_value={leader: row}),
              patch('session.os.getpgid') as group, patch('session.os.getsid') as sid,
              patch('session.os.killpg') as send):
            for pg, session_id, reason in [(1, leader, 'CLEAN_GROUP'), (leader, 1, 'CLEAN_SID'),
                                           (leader, None, 'CLEAN_LOOKUP')]:
                group.return_value, sid.return_value = pg, session_id
                sid.side_effect = ProcessLookupError() if session_id is None else None
                with self.assertRaises(session.ObservationError) as caught:
                    session.finish(NS(pid=leader))
                self.assertEqual(caught.exception.args, (session.Fault[reason],))
            send.assert_not_called()

    def test_window(self):
        run.await_adb(self.server, self.trace)
        self.assertEqual(self.sleep.call_count, 50)
        self.assertEqual(self.trace.current, 'WINDOW_END')
        self.assertEqual(self.log.getvalue().count('CHECK NO_LISTENER'), 1)
        self.assertNotIn('private', self.log.getvalue())

    def test_aborted_wait(self):
        self.sleep.side_effect = InterruptedError('private')
        with self.assertRaises(InterruptedError):
            run.await_adb(self.server, self.trace)
        self.sleep.assert_called_once()
        self.assertNotIn('WINDOW_END', self.log.getvalue())

    def test_exit_and_identity(self):
        for code, label in [(os.CLD_EXITED, 'SERVER_EXIT'), (os.CLD_STOPPED, 'SERVER_UNKNOWN')]:
            self.wait.return_value = NS(si_pid=359, si_code=code)
            with self.assertRaises(RuntimeError):
                run.await_adb(self.server, self.trace)
            self.assertEqual(self.trace.current, label)
            self.wait.assert_called_with(os.P_PID, 359, os.WEXITED | os.WNOHANG | os.WNOWAIT)
        self.wait.return_value = None
        self.sid.return_value = 360
        with self.assertRaises(ValueError):
            run.await_adb(self.server, self.trace)
        self.assertEqual(self.trace.current, 'SID')
        self.table.assert_not_called()

    def test_listener(self):
        for addr, inode, label in [('0100007F', 42, 'OWNED'), ('0100007F', 43, 'UNOWNED'),
                                   ('00000000', 42, 'LOOPBACK'), ('0100007F', 0, 'INODE')]:
            self.table.side_effect = [f'header\n0: {addr}:13AD private 0A x x x x x {inode}', 'header']
            if label in ('OWNED', 'UNOWNED'):
                self.assertEqual(run.listens({'socket:[42]'}, 5037, self.trace), label == 'OWNED')
            else:
                with self.assertRaises(ValueError):
                    run.listens({'socket:[42]'}, 5037, self.trace)
            self.assertEqual(self.trace.current, label)
        self.assertNotIn('private', self.log.getvalue())

    @patch('run.socket.socket')
    @patch('run.listeners', return_value=['private'])
    def test_ports(self, listeners, socket):
        with self.assertRaises(ValueError):
            run.free_ports(self.trace)
        self.assertEqual(self.trace.current, 'FREE_ADB')
        socket.assert_not_called()

    def test_shape(self):
        header = 'List of devices attached'
        self.trace.empty(header)
        for value, label in [('', 'EMPTY'), ('private', 'BAD_HEADER'), (header+'\nprivate', 'ONE_ROW'),
                             (header+'\nprivate\nprivate', 'MANY_ROWS')]:
            with self.assertRaises(ValueError):
                self.trace.empty(value)
            self.assertEqual(self.trace.current, label)
        self.trace.mark('private')
        self.assertEqual(self.trace.first, 'FAIL ENTRY LABEL')
        self.assertNotIn('private', self.log.getvalue())

    @patch('session.ctypes.CDLL')
    @patch('session.sp.Popen')
    @patch('session.finish')
    def test_first_and_cleanup(self, finish, spawn, lib):
        lib.return_value.prctl.return_value = 0
        spawn.return_value = self.server
        for broken in (False, True):
            trace = Trace()
            finish.side_effect = OSError('private') if broken else None
            with self.assertRaises(OSError if broken else ValueError) as caught:
                with session.child('synthetic', trace=trace, cleanup='SERVER_CLEANUP'):
                    trace.empty('private')
            trace.failure(caught.exception)
            self.assertEqual(trace.first, 'FAIL BAD_HEADER CHECK')
            self.assertEqual('CHECK SERVER_CLEAN' in trace.seen, not broken)
            self.assertEqual('ALSO FAIL SERVER_CLEANUP OS' in trace.seen, broken)
        self.assertNotIn('private', self.log.getvalue())

    @patch('session.ctypes.CDLL')
    @patch('session.sp.Popen')
    @patch('session.finish')
    def test_logging_failure(self, finish, spawn, lib):
        lib.return_value.prctl.return_value = 0
        with patch('builtins.print', side_effect=BrokenPipeError()):
            with session.child('synthetic', trace=self.trace, cleanup='SERVER_CLEANUP'):
                pass
        finish.assert_called_once_with(spawn.return_value)
        self.assertEqual(self.trace.first, 'FAIL ENTRY LOG')


if __name__ == '__main__':
    unittest.main()

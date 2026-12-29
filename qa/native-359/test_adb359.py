"""Synthetic initial handshake only. No sockets, ADB, device or ACL calls."""
import io, os, unittest
from contextlib import redirect_stdout
from types import SimpleNamespace as NS
from unittest.mock import patch

import run, session
from adb359 import Trace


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
        for code, label in [(os.CLD_EXITED, 'SERVER_EXIT'), (os.CLD_KILLED, 'SERVER_SIGNAL')]:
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

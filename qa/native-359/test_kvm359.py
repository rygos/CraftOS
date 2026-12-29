"""Synthetic only. All device, process and identity operations replaced."""
import contextlib, os, signal, stat, subprocess, unittest
import session
from types import SimpleNamespace as NS
from unittest.mock import patch

import kvm359 as k
import run


class Lease(unittest.TestCase):
    def setUp(self):
        self.node = NS(st_mode=stat.S_IFCHR | 0o660, st_ino=9, st_dev=1, st_nlink=1,
                       st_uid=0, st_gid=110, st_rdev=os.makedev(10, 232))
        self.path = NS(**vars(self.node))
        self.acl = k.BASE
        self.access = False
        self.actions = []
        self.hooks = {}
        self.mode = ''
        self.output = self.enterContext(patch('builtins.print'))
        self.enterContext(patch.object(k, 'pwd', getpwuid=lambda n: NS(pw_name='runner'),
                                       getpwnam=lambda n: NS(pw_uid=1001)))
        self.sys = self.enterContext(patch.object(k, 'os', wraps=os))
        self.sys.environ = dict(RUNNER_ENVIRONMENT='github-hosted', RUNNER_ARCH='X64', RUNNER_OS='Linux')
        self.sys.getuid.return_value = 1001
        self.sys.getresuid.return_value = (1001,)*3
        self.sys.makedev = os.makedev
        for key in ('P_PID', 'CLD_EXITED', 'CLD_KILLED', 'WEXITED', 'WNOWAIT'):
            setattr(self.sys, key, getattr(os, key))
        for key in ('O_NOFOLLOW', 'O_PATH', 'O_CLOEXEC', 'R_OK', 'W_OK', 'X_OK'):
            setattr(self.sys, key, getattr(os, key))
        self.sys.open.return_value = 12
        self.sys.close.return_value = None
        self.sys.fstat.return_value = self.node
        self.sys.access.side_effect = lambda p, m: self.access if p == k.DEVICE else True
        self.sys.lstat.side_effect = self.info
        self.reads = 0
        self.family = self.enterContext(patch.object(k, 'children', return_value={77}))
        self.enterContext(patch.object(k, 'subprocess', run=self.command, Popen=self.writer))
        self.enterContext(patch.object(session.signal, 'signal', side_effect=self.install))
        self.accel = self.enterContext(patch.object(run, 'call', return_value='KVM'))
        self.expected = k.preflight()

    def info(self, p):
        if p == k.DEVICE:
            return self.path
        return NS(st_uid=0, st_mode=(stat.S_IFDIR if p in ('/', '/dev') else stat.S_IFREG) | 0o755)

    def install(self, sig, handler):
        old = self.hooks.get(sig)
        self.hooks[sig] = handler
        return old

    def command(self, args, **kw):
        self.assertTrue(kw['check'])
        self.assertEqual(args, [k.GET, '-cpnE', '--', '/dev/kvm'])
        self.reads += 1
        return NS(stdout=('\n'.join(self.acl)+'\n\n').encode())

    def writer(self, args, **kw):
        self.assertNotIn('timeout', kw)
        self.assertTrue(kw['start_new_session'])
        grant = self.acl == k.BASE
        target = ('user::rw-', 'user:1001:rw-', 'group::rw-', 'mask::rw-', 'other::---') if grant else k.BASE
        self.assertEqual(args, ['/usr/bin/sudo', '-n', '--', '/usr/bin/setfacl', '--no-mask',
                                '--set='+','.join(target), '--', '/dev/kvm'])
        self.actions.append(grant)
        rc = int(grant and self.mode == 'partial')
        status = NS(si_pid=44, si_code=self.sys.CLD_EXITED, si_status=rc)

        def waitid(which, pid, flags):
            self.assertEqual((which, pid, flags), (self.sys.P_PID, 44, self.sys.WEXITED | self.sys.WNOWAIT))
            self.before_wait = self.reads
            if grant and self.mode == 'late':
                raise subprocess.TimeoutExpired('synthetic', 1)
            if not grant and self.mode == 'restore':
                raise OSError()
            if grant and self.mode == 'signal':
                status.si_code = self.sys.CLD_KILLED
                status.si_status = 9
            if grant and self.mode == 'other':
                status.si_status = 127
            if grant and self.mode == 'adopted':
                self.family.return_value = {77, 78}
            if grant or self.mode != 'unchanged':
                self.acl = target
                self.access = grant and self.mode != 'denied'
            if self.mode == 'interrupt':
                self.hooks[signal.SIGTERM]()
            return status

        self.sys.waitid.side_effect = waitid
        return NS(pid=44, wait=lambda: -9 if self.mode == 'signal' else status.si_status)

    @contextlib.contextmanager
    def probe(self):
        with session.deferred_stops(), run.accelerated(self.expected):
            yield

    def test_uncertain_writer(self):
        for mode in ('late', 'signal', 'other', 'adopted'):
            with self.subTest(mode=mode):
                self.mode, self.acl, self.access = mode, k.BASE, False
                self.actions.clear()
                with self.assertRaises(subprocess.TimeoutExpired if mode == 'late' else ValueError), self.probe():
                    self.fail()
                self.assertEqual(self.actions, [True])
                self.assertEqual(self.reads, self.before_wait)
                if mode == 'late':
                    self.acl = k.granted(1001)  # simulated completion after lost wait
                self.output.assert_not_called()
                self.accel.assert_not_called()

    def test_uncertain_restore(self):
        self.mode = 'restore'
        with self.assertRaises(OSError), self.probe():
            pass
        self.assertEqual(self.actions, [True, False])
        self.assertEqual(self.reads, self.before_wait)
        self.output.assert_not_called()

    def test_cleanup_stops(self):
        events = []

        @contextlib.contextmanager
        def owned(name):
            try:
                yield
            finally:
                self.hooks[signal.SIGTERM]()
                events.append(name)

        def probe(tmp, expected, trace):
            with owned('adb'), run.accelerated(expected), owned('emulator'):
                if tmp:
                    raise RuntimeError('first')

        with patch('run.free_ports'), patch('run.android_probe', side_effect=probe):
            for fail in (True, False):
                events.clear()
                self.actions.clear()
                with self.assertRaises(RuntimeError if fail else InterruptedError) as caught:
                    run.android(fail, self.expected)
                if fail:
                    self.assertEqual(str(caught.exception), 'first')
                self.assertEqual(events, ['emulator', 'adb'])
                self.assertEqual(self.actions, [True, False])
                self.assertTrue(all(h is None for h in self.hooks.values()))

    def test_exact(self):
        with self.probe():
            self.assertTrue(self.access)
        self.accel.assert_called_once_with('emulator', '-accel-check')
        self.assertEqual(self.actions, [True, False])
        self.assertEqual(self.acl, k.BASE)
        self.assertFalse(self.access)
        self.sys.close.assert_called_with(12)

    @patch('run.adb_preflight')
    def test_apk_checks_preserve_preflight(self, preflight):
        # Reach the real lease after both DEX checks, stop before emulator spawn.
        with (patch('run.android_sdk') as sdk, patch('run.uuid.uuid4') as uuid,
              patch('run.free_ports'), patch('run.child') as child, patch('run.apk'),
              patch('run.descriptors'), patch('run.listens', return_value=True),
              patch('run.manifests'), patch('run.dex') as dex, patch('run.Path') as tmp):
            uuid.return_value.hex = 'fixture'
            test_dir = tmp/run.PRODUCT/'apps/mobile/build/app/outputs/apk/androidTest/debug/app-debug-androidTest.apk'
            test_dir.stat.return_value.st_size = 1
            avd = sdk.return_value
            (avd/'fixture').read_text.return_value = 'path='+str(avd/'fixture')
            self.accel.side_effect = ['', 'craftos359_fixture', 'List of devices attached',
                                      '', '', '', '', '', '', 'List of devices attached', 'KVM']
            child.side_effect = [child.return_value, RuntimeError('stop before spawn')]
            with self.assertRaisesRegex(RuntimeError, 'stop before spawn'):
                run.android(tmp, self.expected)
            preflight.assert_called_once()
            self.assertEqual(child.call_args_list[0].args, ('adb', '-L', 'tcp:localhost:5037', 'nodaemon', 'server'))
            self.assertEqual(self.accel.call_args_list[2].args[:5], ('adb', '-H', '127.0.0.1', '-P', '5037'))
            self.assertEqual([c.args[1] for c in dex.call_args_list], [False, True])
            self.assertEqual(self.actions, [True, False])

    def test_identity(self):
        for key, value in [('st_mode', stat.S_IFREG | 0o660), ('st_mode', stat.S_IFLNK | 0o660),
                           ('st_mode', stat.S_IFCHR | 0o666), ('st_rdev', 0), ('st_ino', 77),
                           ('st_uid', 1001), ('st_gid', 7), ('st_nlink', 2)]:
            self.path = NS(**{**vars(self.node), key: value})
            with self.assertRaises(ValueError), self.probe():
                self.fail()
        self.assertEqual(self.actions, [])

    def test_foreign(self):
        for uid in (0, 1002):
            self.sys.getuid.return_value = uid
            self.sys.getresuid.return_value = (uid,)*3
            with self.assertRaises(ValueError), self.probe():
                self.fail()
        self.assertEqual(self.actions, [])

    def test_acl(self):
        for entry in ('mask::r--', 'mask::rwx', 'user:1002:rw-', 'group:77:r--'):
            self.acl = (*k.BASE[:2], entry, k.BASE[2])
            with self.assertRaises(ValueError), self.probe():
                self.fail()
        self.assertEqual(self.actions, [])

    def test_changed_during_probe(self):
        with self.assertRaises(ValueError), self.probe():
            self.path.st_ino += 1
        self.assertEqual(self.actions, [True])
        self.output.assert_not_called()

    def test_signal(self):
        with self.assertRaises(InterruptedError), self.probe():
            self.hooks[signal.SIGINT]()
        self.assertEqual(self.actions, [True, False])
        self.assertTrue(all(h is None for h in self.hooks.values()))

    def test_transitions(self):
        for mode, failure in [('interrupt', InterruptedError), ('partial', OSError), ('denied', ValueError)]:
            self.mode = mode
            self.actions.clear()
            with self.assertRaises(failure), self.probe():
                self.fail()
            self.assertEqual(self.actions, [True, False])
            self.assertEqual(self.acl, k.BASE)
        self.accel.assert_not_called()

    def test_other_owner_or_acl_during_probe(self):
        with self.assertRaises(ValueError), self.probe():
            self.acl = k.granted(1002)
        self.assertEqual(self.actions, [True])
        self.output.assert_not_called()

    def test_runner_and_tool_gate(self):
        with patch.dict(self.sys.environ, RUNNER_ENVIRONMENT='self-hosted'):
            with self.assertRaises(ValueError):
                k.preflight()
        self.sys.lstat.side_effect = FileNotFoundError()
        with self.assertRaises(FileNotFoundError):
            k.preflight()
        self.assertEqual(self.actions, [])

    def test_probe_failure(self):
        with self.assertRaises(RuntimeError), self.probe():
            raise RuntimeError()
        self.assertEqual(self.actions, [True, False])
        self.output.assert_called_once()

    def test_cleanup_error(self):
        for mode, failure in [('restore', OSError), ('unchanged', ValueError)]:
            self.mode, self.acl, self.access = mode, k.BASE, False
            with self.assertRaises(failure), self.probe():
                pass
        self.output.assert_not_called()


if __name__ == '__main__':
    unittest.main()

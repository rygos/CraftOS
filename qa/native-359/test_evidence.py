"""Synthetic parser and teardown tests only. No platform commands."""
import json, os, signal, subprocess as sp, sys, tempfile
from pathlib import Path
import session
import unittest
from unittest.mock import patch

import run
from evidence import APP, TEST, RUNNER, NS, dex, instrumentation, manifests, xcresult

BASE = f'<manifest xmlns:a="{NS[1:-1]}" package="{APP}"><application/></manifest>'
APP_XML = BASE.replace('<application', '<uses-permission a:name="android.permission.INTERNET"/><application')
TAG = f'<instrumentation a:name="{RUNNER}" a:targetPackage="{APP}"/>'
TEST_XML = BASE.replace(APP, TEST).replace('<application', TAG+'<application')
PASS = 'INSTRUMENTATION_RESULT: profile359=PASS\nINSTRUMENTATION_CODE: -1'


class Proof(unittest.TestCase):
    def test_manifests(self):
        manifests(APP_XML, APP_XML, TEST_XML)
        for app, test in [(BASE, TEST_XML), (APP_XML.replace('<application', TAG+'<application'), TEST_XML),
                          (APP_XML, TEST_XML.replace(TAG, TAG*2)), (APP_XML, TEST_XML.replace(TAG, '')),
                          (APP_XML, TEST_XML.replace(RUNNER, APP)), (APP_XML, TEST_XML.replace(TEST, APP)),
                          (APP_XML, TEST_XML.replace('targetPackage="de.', 'targetPackage="x.')),
                          (APP_XML.replace('INTERNET', 'CAMERA'), TEST_XML)]:
            with self.assertRaises(ValueError):
                manifests(APP_XML, app, test)

    def test_security_attributes(self):
        for attr in ('permission="x"', 'exported="true"', 'allowBackup="true"'):
            with self.assertRaises(ValueError):
                manifests(APP_XML, APP_XML.replace('<application', '<application a:'+attr), TEST_XML)

    def test_dex(self):
        main = 'C d 1 1 80 '+APP+'.MainActivity'
        classes = 'C d 2 4 120 '+RUNNER+'\nC d 1 2 51 '+APP+'.OfflineProfileFiles'
        dex(main, False)
        dex(classes, True)
        for report in ('', 'dex corrupt', 'Lde/craftos/craftos_mobile/ProfileFiles359;',
                       classes.replace('C d', 'C r'), classes.replace(RUNNER, RUNNER+'Other'),
                       classes+'\n'+classes):
            with self.assertRaises(ValueError):
                dex(report, True)
        with self.assertRaises(ValueError):
            dex(main+'\n'+classes, False)

    def test_markers(self):
        instrumentation(PASS)
        for text in ['', PASS*2, PASS.replace('PASS', 'FAIL'), PASS.replace('-1', '0'), PASS+'\nskipped']:
            with self.assertRaises(ValueError):
                instrumentation(text)

    def test_xcresult(self):
        device = dict(deviceId='synthetic', architecture='x86_64', platform='iOS Simulator', osVersion='18.5')
        summary = dict(result='Passed', totalTestCount=1, passedTests=1, failedTests=0, expectedFailures=0,
                       skippedTests=0, testFailures=[], devicesAndConfigurations=[dict(device=device,
                       passedTests=1, failedTests=0, skippedTests=0, expectedFailures=0)])
        case = dict(nodeType='Test Case', name='noCreationOrRepair()', result='Passed',
                    nodeIdentifier='ProfileFiles359/noCreationOrRepair()')
        node = case
        for kind, name in [('Test Suite', 'ProfileFiles359'), ('Unit test bundle', 'RunnerTests'),
                           ('Test Plan', 'Runner')]:
            node = dict(name=name, nodeType=kind, result='Passed', children=[node])
        tree = dict(devices=[device], testNodes=[node])
        xcresult(summary, tree, 'synthetic')
        for bad in [dict(passedTests=0), dict(expectedFailures=1), dict(skippedTests=1), dict(result='Failed')]:
            with self.assertRaises(ValueError):
                xcresult(summary | bad, tree, 'synthetic')
        for nodes in [[], [node, node]]:
            with self.assertRaises(ValueError):
                xcresult(summary, tree | dict(testNodes=nodes), 'synthetic')
        with self.assertRaises(ValueError):
            xcresult(summary, tree, 'other')
        for key, value in [('nodeIdentifier', 'wrong'), ('result', 'Skipped'), ('name', 'other')]:
            with patch.dict(case, {key: value}), self.assertRaises(ValueError):
                xcresult(summary, tree, 'synthetic')

    def test_no_foreign_listener(self):
        row = '0: 0100007F:15B2 remote 0A x x x x x 359'
        def table(path):
            return 'header\n'+row if path.name == 'tcp' else 'header'
        with patch('run.Path.read_text', new=table):
            self.assertTrue(run.listens({'socket:[359]'}, 5554))
            self.assertFalse(run.listens({'socket:[999]'}, 5554))
            self.assertFalse(run.listens({'socket:[359]'}, 5555))
            for address in ('00000000', '0100000A'):
                with patch('run.Path.read_text', return_value='header\n'+row.replace('0100007F', address)):
                    with self.assertRaises(ValueError):
                        run.listens({'socket:[359]'}, 5554)

    @patch('run.socket.socket')
    @patch('run.stage')
    @patch('run.source')
    def test_simulator_cleanup(self, source, stage, sock):
        uid = '00000000-0000-4000-8000-000000000359'
        for case in ('lost', 'ambiguous', 'wrong_model', 'boot_failure'):
            inventory, deleted = [], []

            def fake(*args, **kw):
                if args[0] == 'flutter':
                    return ''
                action = args[2]
                if action == 'create':
                    _, _, _, name, model, runtime = args
                    inventory.append(dict(name=name, udid=uid, state='Shutdown',
                                          deviceTypeIdentifier='other' if case == 'wrong_model' else model))
                    if case == 'lost':
                        raise RuntimeError()
                    if case == 'ambiguous':
                        inventory.append(dict(name='other', udid='00000000-0000-4000-8000-000000000360'))
                    return uid
                if action == 'list':
                    return json.dumps({'devices': {'com.apple.CoreSimulator.SimRuntime.iOS-18-5': inventory}})
                if action == 'bootstatus':
                    self.assertEqual(case, 'boot_failure')
                    raise RuntimeError()
                self.assertEqual(action, 'delete')
                deleted.append(args[3])
                inventory.clear()

            with patch('run.call', side_effect=fake), self.assertRaises((RuntimeError, ValueError)):
                run.ios(Path('synthetic'))
            self.assertEqual(deleted, [uid] if case == 'boot_failure' else [])

    @patch('run.socket.socket')
    @patch('run.stage')
    @patch('run.source')
    def test_duplicate_simulator_uuid(self, source, stage, sock):
        uid = '00000000-0000-4000-8000-00000000035A'
        runtime = 'com.apple.CoreSimulator.SimRuntime.iOS-18-5'
        for case in ('same_group', 'other_runtime', 'teardown'):
            inventory, actions = [], []

            def fake(*args, **kw):
                if args[0] == 'flutter':
                    return ''
                action = args[2]
                if action == 'list':
                    groups = {runtime: inventory}
                    if inventory and (case != 'teardown' or 'bootstatus' in actions):
                        if case == 'same_group':
                            groups[runtime] = inventory * 2
                        else:
                            # Put the matching entry last to catch silent overwrites.
                            groups = {'other': [dict(udid=uid)], **groups}
                    return json.dumps({'devices': groups})
                actions.append(action)
                if action == 'create':
                    inventory.append(dict(name=args[3], udid=uid, state='Shutdown',
                                          deviceTypeIdentifier=args[4]))
                    return uid
                if action == 'bootstatus':
                    inventory[0]['state'] = 'Booted'
                    raise RuntimeError('interrupted')
                self.fail(action)

            with self.subTest(case=case), patch('run.call', side_effect=fake):
                with self.assertRaises(ValueError):
                    run.ios(Path('synthetic'))
                self.assertEqual(actions, ['create', 'bootstatus'] if case == 'teardown' else ['create'])

    @patch('run.socket.socket')
    @patch('run.stage')
    @patch('run.source')
    @patch('run.baseline', return_value={359})
    @patch('run.xcresult')
    def test_worker_failure_still_tears_down(self, result, baseline, source, stage, sock):
        uid = '00000000-0000-4000-8000-000000000359'
        runtime = 'com.apple.CoreSimulator.SimRuntime.iOS-18-5'
        for combined in (False, True):
            inventory, actions = [], []

            def fake(*args, **kw):
                if args[0] == 'xcodebuild' and combined:
                    raise RuntimeError('build')
                if args[:2] != ('xcrun', 'simctl'):
                    return '{}'
                action = args[2]
                if action == 'list':
                    return json.dumps({'devices': {runtime: inventory}})
                if action == 'create':
                    inventory.append(dict(name=args[3], udid=uid, state='Shutdown',
                                          deviceTypeIdentifier=args[4]))
                    return uid
                self.assertEqual(args[3], uid)
                if action == 'bootstatus':
                    inventory[0]['state'] = 'Booted'
                elif action == 'listapps':
                    return ''
                elif action == 'shutdown':
                    actions.append(action)
                    inventory[0]['state'] = 'Shutdown'
                else:
                    self.assertEqual(action, 'delete')
                    actions.append(action)
                    inventory.clear()
                    if combined:
                        raise RuntimeError('delete')

            def check(before):
                self.assertEqual(before, {359})
                actions.append('quiet')
                if len(actions) == 1:
                    raise RuntimeError('workers')

            with patch('run.call', side_effect=fake), patch('run.quiet', side_effect=check):
                with self.assertRaises(RuntimeError) as caught:
                    run.ios(Path('synthetic'))
            self.assertEqual(actions, ['quiet', 'shutdown', 'delete', 'quiet'])
            errors, error = [], caught.exception
            while error is not None:
                errors.append(str(error))
                error = error.__context__
            self.assertEqual(errors, ['delete', 'workers', 'build'] if combined else ['workers'])
        result.assert_called_once()

    def test_event(self):
        ref = 'refs/heads/test/native-profile-359-f236d80-once'
        repo = dict(full_name='rygos/CraftOS', private=False, visibility='public')
        event = dict(created=True, deleted=False, forced=False, ref=ref, before='0'*40,
                     after='1'*40, repository=repo)
        with patch.dict(run.ENV, GITHUB_SHA='1'*40, GITHUB_REF=ref):
            run.check_event(event)
            for bad in [dict(before='2'*40), dict(after='2'*40), dict(ref='other'),
                        dict(repository=repo | dict(visibility='private')), dict(forced=True)]:
                with self.assertRaises(ValueError):
                    run.check_event(event | bad)

    def test_ambiguous_ownership(self):
        leader = 123456
        row = session.Row(os.getpid(), leader, os.getuid(), leader, True)
        for bad in [row._replace(uid=row.uid+1), row._replace(sid=1), row._replace(group=1)]:
            with self.assertRaises(ValueError):
                session.members({leader: bad}, leader)
        escaped = session.Row(leader, 123457, row.uid, 123457, False)
        with self.assertRaises(ValueError):
            session.members({leader: row, 123457: escaped}, leader)
        with patch('session.baseline', return_value={42}), patch('session.time.sleep'):
            with self.assertRaises(RuntimeError):
                session.quiet(set())

    @unittest.skipUnless(sys.platform == 'linux', 'Linux orphan reaping')
    def test_fork_and_timeout(self):
        code = """
import json, os, signal, sys, time
r, w = os.pipe()
if os.fork() == 0:
    if sys.argv[2] == 'timeout':
        signal.signal(signal.SIGTERM, signal.SIG_IGN)
    with open(sys.argv[1], 'x') as f:
        print(os.getppid(), os.getpid(), file=f)
    os.write(w, b'1')
    time.sleep(9)
    os._exit(0)
os.read(r, 1)
if sys.argv[2] == 'timeout':
    time.sleep(9)
"""
        for kind in ('early', 'timeout'):
            with tempfile.TemporaryDirectory() as tmp, patch('session.os.killpg', wraps=os.killpg) as sent:
                marker = Path(tmp)/'ids'
                args = [sys.executable, '-B', '-c', code, marker, kind]
                if kind == 'timeout':
                    with self.assertRaises(sp.TimeoutExpired):
                        run.call(*args, limit=1)
                else:
                    self.assertEqual(run.call(*args, limit=2), '')
                leader, worker = map(int, marker.read_text().split())
                expected = [signal.SIGTERM] + ([signal.SIGKILL] if kind == 'timeout' else [])
                self.assertEqual([c.args for c in sent.call_args_list], [(leader, sig) for sig in expected])
                self.assertFalse({leader, worker}.intersection(session.snapshot()))


if __name__ == '__main__':
    unittest.main()

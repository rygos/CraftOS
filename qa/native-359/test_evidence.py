"""Synthetic parser and teardown tests only. No platform commands."""
import io
import unittest
from unittest.mock import patch
from zipfile import ZipFile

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

    def test_dex(self):
        apk = io.BytesIO()
        with ZipFile(apk, 'w') as z:
            z.writestr('classes.dex', b'synthetic')
            z.writestr('classes2.dex', b'Lde/craftos/craftos_mobile/ProfileFiles359;'
                       b'Lde/craftos/craftos_mobile/OfflineProfileFiles;')
        dex(apk, True)
        with self.assertRaises(ValueError):
            dex(apk, False)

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
        with patch('run.Path.read_text', return_value='header\n'+row):
            self.assertTrue(run.listens({'socket:[359]'}, 5554))
            self.assertFalse(run.listens({'socket:[999]'}, 5554))
            self.assertFalse(run.listens({'socket:[359]'}, 5555))

    @patch('run.sp.Popen')
    def test_owned_child_on_error(self, popen):
        p = popen.return_value
        p.poll.side_effect = [None, 0]
        with self.assertRaises(ValueError), run.child('synthetic'):
            raise ValueError()
        p.terminate.assert_called_once()
        p.wait.assert_called_once_with(20)


if __name__ == '__main__':
    unittest.main()

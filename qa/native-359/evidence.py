"""Offline checks on captured tool output. No SDK or device calls."""
import xml.etree.ElementTree as ET
from zipfile import ZipFile
import re

APP = 'de.craftos.craftos_mobile'
TEST = APP + '.test'
RUNNER = APP + '.ProfileFiles359'
NS = '{http://schemas.android.com/apk/res/android}'


def require(ok):
    if not ok:
        raise ValueError('missing QA evidence')


def manifests(base, app, test):
    old, new, probe = map(ET.fromstring, (base, app, test))
    for root, package in ((old, APP), (new, APP), (probe, TEST)):
        require(root.tag == 'manifest' and root.get('package') == package)
        require(len(root.findall('application')) == 1 and NS+'sharedUserId' not in root.attrib)
    for root in (old, new):
        require(not list(root.iter('instrumentation')))
    require('ProfileFiles359' not in app and 'OfflineProfileFiles' not in app)
    runner, = probe.iter('instrumentation')
    require(runner in list(probe) and runner.get(NS+'name') == RUNNER)
    require(runner.get(NS+'targetPackage') == APP and NS+'targetProcesses' not in runner.attrib)

    def permissions(root):
        return sorted((e.tag, sorted(e.items())) for e in root.iter() if 'permission' in e.tag)
    require(permissions(old) == permissions(new))
    require(any(e.get(NS+'name') == 'android.permission.INTERNET' for e in new.findall('uses-permission')))
    require(not permissions(probe))


def dex(apk, expected):
    with ZipFile(apk) as z:
        files = [n for n in z.namelist() if re.fullmatch(r'classes(?:[1-9][0-9]*)?\.dex', n)]
        require(files)
        for name in ('ProfileFiles359', 'OfflineProfileFiles'):
            prefix = ('L' + APP.replace('.', '/') + '/' + name).encode()
            require(any(prefix in z.read(f) for f in files) == expected)


def instrumentation(output):
    require(output.strip().splitlines() == [
        'INSTRUMENTATION_RESULT: profile359=PASS', 'INSTRUMENTATION_CODE: -1'])


def xcresult(summary, tree, udid):
    require(summary['result'] == 'Passed')
    for key, value in dict(totalTestCount=1, passedTests=1, failedTests=0,
                           skippedTests=0, expectedFailures=0).items():
        require(type(summary[key]) is int and summary[key] == value)
    config, = summary['devicesAndConfigurations']
    for counter in ('passedTests', 'failedTests', 'expectedFailures', 'skippedTests'):
        require(config[counter] == summary[counter])
    require(summary['testFailures'] == [])
    device, = tree['devices']
    for d in (device, config['device']):
        require(d['deviceId'] == udid and d['platform'] == 'iOS Simulator')
        require(d['osVersion'] == '18.5' and d['architecture'] == 'x86_64')
    node, = tree['testNodes']
    for kind, name in [('Test Plan', None), ('Unit test bundle', 'RunnerTests'),
                       ('Test Suite', 'ProfileFiles359')]:
        require(node['nodeType'] == kind and node['result'] == 'Passed')
        require(name is None or node['name'] == name)
        node, = node['children']
    require(node['nodeType'] == 'Test Case' and node['result'] == 'Passed')
    require(node['name'] == 'noCreationOrRepair()' and
            node['nodeIdentifier'] == 'ProfileFiles359/noCreationOrRepair()')
    require(not node.get('children'))

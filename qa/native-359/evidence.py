"""Offline checks on captured tool output. No SDK or device calls."""
import xml.etree.ElementTree as ET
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

    def normalized(e):
        return (e.tag, sorted(e.items()), (e.text or '').strip(), (e.tail or '').strip(),
                [normalized(child) for child in e])
    require(normalized(old) == normalized(new))
    require(any(e.get(NS+'name') == 'android.permission.INTERNET' for e in new.findall('uses-permission')))
    require(not any('permission' in e.tag for e in probe.iter()))


def dex(report, expected):
    # apkanalyzer dex packages --defined-only: type, state, counts, size, name.
    classes = []
    for line in report.splitlines():
        row = line.split(maxsplit=5)
        require(len(row) == 6 and row[0] in ('P', 'C', 'M', 'F') and row[1] == 'd')
        require(all(n.isdecimal() for n in row[2:5]))
        if row[0] == 'C':
            require(not re.search(r'\s', row[5]))
            classes.append(row[5])
    require(classes and len(classes) == len(set(classes)))
    for name in (RUNNER, APP+'.OfflineProfileFiles'):
        require((name in classes) == expected)
        if not expected:
            require(not any(c.startswith(name+'$') for c in classes))
    if not expected:
        require(APP+'.MainActivity' in classes)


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

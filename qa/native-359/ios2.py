"""iOS-only, single-use diagnostic. No user-selectable target."""
import json, os, platform, signal, subprocess, sys, tempfile
from pathlib import Path

import run
import session
from evidence import require

NAME = 'native-profile-359-f236d80-ios-run3'
REF = 'refs/heads/test/' + NAME
REPO = 'rygos/CraftOS'


class Report:
    def __init__(self):
        self.phase = self.current = 'ENTRY'
        self.first = None
        self.seen = set()

    def at(self, phase):
        self.phase = phase
        self('CHECK')

    def __call__(self, code, error=None):
        if error is not None:
            if self.first is None:
                kind = {KeyError: 'MISSING', ValueError: 'INVALID', FileNotFoundError: 'ABSENT',
                        PermissionError: 'DENIED', ProcessLookupError: 'GONE', AttributeError: 'API',
                        subprocess.TimeoutExpired: 'TIMEOUT', RuntimeError: 'STATE',
                        InterruptedError: 'STOP', OSError: 'OS'}.get(type(error), 'OTHER')
                self.first = 'FAIL ' + self.current + ' ' + kind
            return
        self.current = self.phase + '.' + code
        # Bound output independently of process count and polling duration.
        if self.current not in self.seen:
            self.seen.add(self.current)
            try:
                print('CHECK', self.current, flush=True)
            except (OSError, ValueError) as error:
                # Broken logging must not interrupt command cleanup or yield PASS.
                self(None, error)


def preflight(at):
    env = os.environ
    at('BASELINE')
    original = session.baseline()
    at('ARCH')
    require(platform.machine() == 'x86_64')
    at('SYSTEM')
    require(platform.system() == 'Darwin')
    at('OPTIMIZE')
    require(sys.flags.optimize == 0)
    at('PYTHON')
    require(sys.version_info >= (3, 11))
    for key, value in [('GITHUB_ACTIONS', 'true'), ('RUNNER_ENVIRONMENT', 'github-hosted'),
                       ('GITHUB_REPOSITORY', REPO), ('GITHUB_EVENT_NAME', 'push'),
                       ('GITHUB_REF', REF),
                       ('GITHUB_WORKFLOW_REF', REPO+'/.github/workflows/'+NAME+'.yml@'+REF)]:
        at(key)
        require(env[key] == value)
    at('EVENT_READ')
    raw = Path(env['GITHUB_EVENT_PATH']).read_text()
    at('EVENT_PARSE')
    event = json.loads(raw)
    for key, value in [('created', True), ('forced', False), ('deleted', False)]:
        at('EVENT_'+key.upper())
        require(event[key] is value)
    at('PUBLIC')
    require(event['repository']['private'] is False)
    at('AFTER')
    require(event['after'] == env['GITHUB_SHA'])
    at('BEFORE')
    require(event['before'] == '0'*40)
    at('VISIBILITY')
    require(event['repository']['visibility'] == 'public')
    at('REPOSITORY')
    require(event['repository']['full_name'] == REPO)
    at('REF')
    require(event['ref'] == REF)
    at('NONZERO_SHA')
    require(event['after'] != event['before'])
    at('SHA_AND_EVENT')
    run.check_event(event)
    at('ATTEMPT')
    require(env['GITHUB_RUN_ATTEMPT'] == '1')
    at('NUMBER')
    require(env['GITHUB_RUN_NUMBER'] == '1')
    at('HEAD')
    head = session.call('git', 'rev-parse', 'HEAD')
    at('HEAD_MATCH')
    require(head == env['GITHUB_SHA'])
    for index, key in enumerate(('ADB_SERVER_SOCKET', 'ANDROID_SERIAL', 'ANDROID_ADB_SERVER_PORT',
                                 'ANDROID_ADB_SERVER_ADDRESS', 'ADB_VENDOR_KEYS',
                                 'FLUTTER_STORAGE_BASE_URL', 'PUB_HOSTED_URL')):
        at('OVERRIDE_'+str(index))
        require(not env.get(key))
    at('RUNNER_OS')
    require(env['RUNNER_OS'] == 'macOS')
    at('MAC_VERSION')
    require(platform.mac_ver()[0].startswith('15.'))
    return original


def main(report):
    session.diagnose = report
    try:
        original = preflight(report.at)
        report.at('XCODE_DIR')
        os.environ['DEVELOPER_DIR'] = '/Applications/Xcode_16.4.app/Contents/Developer'
        require(Path(os.environ['DEVELOPER_DIR']).is_dir())
        report.at('XCODE')
        version = session.call('xcodebuild', '-version')
        report.at('XCODE_MATCH')
        require(version.splitlines() == ['Xcode 16.4', 'Build version 16F6'])
        report.at('SDK')
        sdk = session.call('xcrun', '--sdk', 'iphonesimulator', '--show-sdk-version')
        report.at('SDK_MATCH')
        require(sdk == '18.5')
    finally:
        session.diagnose = None
    require(report.first is None)
    report.at('SCRATCH')
    os.umask(0o077)
    with tempfile.TemporaryDirectory(prefix='native359-', dir=os.environ['RUNNER_TEMP']) as scratch:
        tmp = Path(scratch)
        report.at('SETUP')
        run.setup(tmp, False)
        report.at('IOS')
        run.ios(tmp)
        report.at('REMOVE')
    require(not tmp.exists())
    report.at('QUIET')
    session.quiet(original)
    require(report.first is None)
    run.stage('PASS: native fixture, teardown and scratch verified')


if __name__ == '__main__':
    def stop(*_):
        raise InterruptedError()
    report = Report()
    try:
        report.at('TERM')
        signal.signal(signal.SIGTERM, stop)
        report.at('INT')
        signal.signal(signal.SIGINT, stop)
        main(report)
    except Exception as error:
        report(None, error)
        sys.exit(report.first)

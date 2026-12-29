"""iOS-only, single-use diagnostic. No user-selectable target."""
import json, os, platform, signal, subprocess, sys, tempfile
from pathlib import Path

import run
import session
from evidence import require

NAME = 'native-profile-359-f236d80-ios-run4'
REF = 'refs/heads/test/' + NAME
REPO = 'rygos/CraftOS'


PHASES = frozenset("""
AFTER APPS APPS_JSON ARCH ARCHIVE ATTEMPT BASELINE BEFORE BOOT BOOT_OWNER BUILD CLEANUP CLONE
CREATE DART DELETE DELETE_OWNER DELTA DOWNLOAD ENGINE ENTRY EVENT_CREATED EVENT_DELETED
EVENT_FORCED EVENT_PARSE EVENT_READ EXTRACT FLUTTER_ENV FRAMEWORK FRESH GITHUB_ACTIONS
GITHUB_EVENT_NAME GITHUB_REF GITHUB_REPOSITORY GITHUB_WORKFLOW_REF HEAD HEAD_MATCH INT
INVENTORY_AFTER INVENTORY_BEFORE IOS LOCK LOCK_MATCH MAC_VERSION NEW_OWNER NEW_UUID NONZERO_SHA
NUMBER OPTIMIZE OVERRIDE_0 OVERRIDE_1 OVERRIDE_2 OVERRIDE_3 OVERRIDE_4 OVERRIDE_5 OVERRIDE_6
PLIST PORT PRECACHE PUB PUBLIC PYTHON QUIET REF REMOVE REPOSITORY RESULT_CHECK RESULT_OWNER
REVISION REVISION_MATCH RUNNER_ENVIRONMENT RUNNER_OS SCRATCH SDK SDK_MATCH SETUP SHA_AND_EVENT
SHUTDOWN SOURCE STOP_OWNER SUMMARY SUMMARY_JSON SYSTEM TERM TESTS TESTS_JSON TEST_OWNER
UNCONFIRMED VERSION VERSION_JSON VISIBILITY WORKERS WORKERS_AFTER WORKERS_BEFORE XCODE
XCODE_DIR XCODE_MATCH XCTEST
""".split())
DETAILS = frozenset("""
BASELINE_UID CHECK CLEANUP_LIMIT COMMAND_CLEANUP COMMAND_EXIT COMMAND_FILES COMMAND_LIMIT
COMMAND_OUTPUT COMMAND_START COMMAND_STATE IDENTITY INVENTORY LEADER_GAP LEADER_GROUP LEADER_ID
LEADER_PARENT LEADER_PRESENT LEADER_RECHECK LEADER_UID LEADER_WAIT LEADER_WINDOW MEMBER_GROUP
MEMBER_SESSION MEMBER_UID PS_EXIT PS_FIELDS PS_GETSID PS_GROUP PS_PARENT PS_PID PS_SELF
PS_START PS_UID PS_WAIT SESSION_EMPTY SIGNAL_GROUP SIGNAL_SEND SIGNAL_SESSION WORKER_WAIT
""".split())


def category(error):
    for cls, label in ((json.JSONDecodeError, 'JSON'), (UnicodeError, 'UNICODE'),
                       (subprocess.TimeoutExpired, 'TIMEOUT'), (subprocess.CalledProcessError, 'EXIT'),
                       (subprocess.SubprocessError, 'PROCESS'), (InterruptedError, 'STOP'),
                       (PermissionError, 'DENIED'), (FileNotFoundError, 'ABSENT'),
                       (ProcessLookupError, 'GONE'), (TimeoutError, 'TIMEOUT'), (OSError, 'OS'),
                       (KeyError, 'MISSING'), (IndexError, 'INDEX'), (TypeError, 'TYPE'),
                       (AttributeError, 'API'), (ValueError, 'INVALID'), (RuntimeError, 'STATE')):
        if isinstance(error, cls):
            return label
    return 'OTHER'


class Report:
    def __init__(self):
        self.phase = self.current = 'ENTRY'
        self.first = None
        self.seen = set()

    def at(self, phase):
        if phase not in PHASES:
            self.first = self.first or 'FAIL ENTRY UNKNOWN_PHASE'
            return
        self.phase = phase
        self('CHECK')

    def __call__(self, code, error=None):
        if error is not None:
            if self.first is None:
                self.first = 'FAIL ' + self.current + ' ' + category(error)
            return
        if code not in DETAILS:
            self.first = self.first or 'FAIL ENTRY UNKNOWN_CHECK'
            return
        self.current = self.phase + '.' + code
        # Print each phase once. After preflight, deduplicate repeated observer
        # checks across commands while retaining the exact failing pair.
        key = self.current if code == 'CHECK' or self.phase in ('BASELINE', 'HEAD', 'XCODE', 'SDK') else code
        if key not in self.seen:
            self.seen.add(key)
            try:
                print('CHECK', self.current, flush=True)
            except Exception as error:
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
        require(report.first is None)
        report.at('SCRATCH')
        os.umask(0o077)
        with tempfile.TemporaryDirectory(prefix='native359-', dir=os.environ['RUNNER_TEMP']) as scratch:
            try:
                tmp = Path(scratch)
                report.at('SETUP')
                run.setup(tmp, False)
                require(report.first is None)
                report.at('IOS')
                run.ios(tmp)
            except Exception as error:
                report(None, error)
                raise
            finally:
                report.at('REMOVE')
        require(not tmp.exists())
        report.at('QUIET')
        session.quiet(original)
        require(report.first is None)
    finally:
        session.diagnose = None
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

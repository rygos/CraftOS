"""Synthetic classifier checks against real locked-built and published Host artifacts."""
from copy import deepcopy
from pathlib import Path
import shutil
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools'))
from recovery.source import (application_id, restore_profile, REQUIRED_TABLES,
                             PORTAL_BASE_TABLES, FEEDBACK_TABLES_CURRENT,
                             FEEDBACK_TABLES_GATE)
from recovery.vault import RecoveryError, digest
PROFILE = 'portal-inert-feedback-revisions-v1'
MIGRATIONS = ['20261217041948_ReleasedCases', '20261217144052_OrderPost',
              '20261225120000_FeedbackLinkHistory', '20261226001000_FeedbackDerivedReleaseGate',
              '20261226002000_FeedbackInvitationRevisions']
MARKER = 'portal-recovery-profile.json'
EXPECTED = (b'{"format":2,"portal_migrations":["20261217041948_ReleasedCases",'
            b'"20261217144052_OrderPost","20261225120000_FeedbackLinkHistory",'
            b'"20261226001000_FeedbackDerivedReleaseGate","20261226002000_FeedbackInvitationRevisions"],'
            b'"portal_profile":"portal-inert-feedback-revisions-v1"}\n')


def require(value):
    if not value:
        raise RuntimeError('bounded artifact/classifier assertion failed')


def reject(manifest, application):
    try:
        restore_profile(manifest, application)
    except RecoveryError:
        return
    raise RuntimeError('invalid synthetic profile accepted')


def fixture(build, publish, work):
    for app in (build, publish):
        require((app / MARKER).read_bytes() == EXPECTED)
    print('M01: PASS', flush=True)
    require(build.resolve() != publish.resolve())
    original = application_id(publish)
    require(application_id(build) and original)
    app = work / 'private-app'
    app.mkdir(mode=0o700)
    for path in publish.iterdir():
        if path.suffix in ('.dll', '.json'):
            shutil.copyfile(path, app / path.name)
    require(application_id(app) == original)
    empty = '0|' + digest(b'[]')
    manifest = dict(format=2, set='0' * 20 + '-' + '0' * 32 + '.cob',
                    snapshot=1, site='synthetic', tenants=['synthetic'],
                    rows={name: empty for name in REQUIRED_TABLES | PORTAL_BASE_TABLES | FEEDBACK_TABLES_CURRENT},
                    application=original, portal_profile=PROFILE, portal_migrations=MIGRATIONS.copy())
    require(restore_profile(manifest, app) == PROFILE)
    require(restore_profile(manifest, publish) == PROFILE)
    print('M02: PASS', flush=True)
    marker = app / MARKER
    marker.unlink()
    without_marker = application_id(app)
    require(without_marker != original)
    reject(manifest, app)
    changed = deepcopy(manifest)
    changed['application'] = without_marker
    reject(changed, app)
    print('M03: PASS', flush=True)
    marker.write_bytes(EXPECTED + b' ')
    wrong_marker = application_id(app)
    require(wrong_marker not in (original, without_marker))
    reject(manifest, app)
    changed['application'] = wrong_marker
    reject(changed, app)
    print('M04: PASS', flush=True)
    marker.write_bytes(EXPECTED)
    require(application_id(app) == original)
    for i, name in enumerate(sorted(FEEDBACK_TABLES_CURRENT), 1):
        changed = deepcopy(manifest)
        del changed['rows'][name]
        reject(changed, app)
        print(f'M05-D{i}: PASS', flush=True)
    changed = deepcopy(manifest)
    for name in FEEDBACK_TABLES_CURRENT:
        del changed['rows'][name]
    reject(changed, app)
    print('M06: PASS', flush=True)
    changed = deepcopy(manifest)
    changed['rows']['portal.unexpected'] = empty
    reject(changed, app)
    print('M07: PASS', flush=True)
    for i, name in enumerate(sorted(FEEDBACK_TABLES_CURRENT), 1):
        changed = deepcopy(manifest)
        changed['rows'][name] = '1|' + digest(b'[{}]')
        reject(changed, app)
        print(f'M08-D{i}: PASS', flush=True)
    changed = deepcopy(manifest)
    changed['format'] = 1
    del changed['portal_profile'], changed['portal_migrations']
    reject(changed, app)
    print('M09: PASS', flush=True)
    # A hypothetical stripped copy is only a negative classifier fixture.
    # This is NOT a historical app or an independently authenticated archive.
    marker.unlink()
    changed['application'] = without_marker
    for name in FEEDBACK_TABLES_CURRENT - FEEDBACK_TABLES_GATE:
        del changed['rows'][name]
    reject(changed, app)
    print('M10: PASS', flush=True)
    require(marker.exists() is False and application_id(publish) == original)
    print('M11: PASS', flush=True)


def main():
    try:
        build, publish, tmp = map(Path, sys.argv[1:])
        if not tmp.is_dir() or tmp.is_symlink() or tmp.resolve() != tmp:
            return 1
        with tempfile.TemporaryDirectory(prefix='profile-check-', dir=tmp) as path:
            fixture(build, publish, Path(path))
        return 0
    except Exception:
        print('Artifact/classifier diagnostic failed', flush=True)
        return 1


if __name__ == '__main__':
    sys.exit(main())

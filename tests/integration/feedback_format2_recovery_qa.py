"""Isolated QA: execute the exact synthetic Host/recovery entry point, not normal CI."""
import hashlib
import json
import math
import os
from pathlib import Path
import re
import selectors
import signal
import subprocess
import sys
import time

ROOT = Path(__file__).resolve().parents[2]
PODMAN = ['podman', '--remote=false']
MAX_OUTPUT = 16 * 1024 * 1024
MARKERS = {
    'fresh exact Portal migration journal': ('Portal records the exact current migration IDs', 1),
    'fresh operator guard': ('Five private feedback tables are empty, owner-only and inert on fresh installation', 1),
    'actual portal account feedback': ('CRM evaluation attributes a single private portal response to its original order', 1),
    'exact canonical gate cascade': ('Release gate requires the exact canonical revocation cascade', 1),
    'exact generated expression and drift rejection': ('Exact generated receipt origin is accepted and altered expression rejected', 1),
    'all current catalog and historical rejection calls': ('Exact catalog drift and predecessor controls observed', 1),
    'actual built canonical marker': ('Actual built and copied Host carries the exact current recovery marker', 1),
    'encrypted original capture': ('Encrypted set is pending until an isolated restore has actually passed', 1),
    'actual original format-2 archive rejected by pinned old Vault': ('Exact older Vault rejected the genuine current format-2 archive without changing it', 1),
    'genuine exact current profile and Host': ('Genuine current encrypted snapshot binds the exact format-2 profile, five migrations, inventory and built Host', 1),
    'populated source and private empty history': ('Set contains object, necessary configuration, multiple tenants and populated CRM, catalog, media and asset tables', 1),
    'exact private artifact identity copy': ('Private identity-file copy binds the exact actual built Host and profile bytes', 1),
    'removed marker changes identity': ('Removing the sole marker changes application identity', 1),
    'changed marker changes identity': ('Changing only the marker bytes changes application identity', 1),
    'original archive and application unchanged': ('All deliberately malformed copies are isolated and cleaned; original application and archive remain byte-exact', 1),
    'full offline recovered Host and fingerprints': ('Offline restore verifies all tables, tenants, binary objects and Host', 1),
    'actual scheduled recovery generations': ('Scheduled backup verifies each generation before keeping exactly the two newest verified sets', 1),
    'scoped portable export unchanged': ('Staging restores only scoped business rows and files, excluding credentials and platform accounts', 1),
    'unhealthy recovered Host denied': ('An intact archive whose restored Host fails readiness never receives a successful proof', 1),
    'original final Host secret exclusion': ('No database secret in Host log', 1),
    'original disposable volume cleanup': ('Disposable integration volumes removed', 1),
}

COPY_GROUPS = {
    'authenticated exact row inventory negatives': (
        'all-private-missing', 'prior-three-only', 'gate-four-only', 'empty',
        'missing-predecessor', 'missing-current', 'bogus-name', 'malformed-name',
        'malformed-value', 'wrong-fingerprint', 'nonstring-value', 'unexpected-portal',
        'nonempty-private-receipt', 'wrong-empty-private-invitation',
        'nonempty-private-gate', 'nonempty-private-terminal',
        'partial-feedback_invitation', 'partial-feedback_receipt', 'partial-feedback_release_gate',
        'partial-feedback_revocation', 'partial-feedback_terminal_claim',
    ),
    'authenticated exact metadata negatives': (
        'missing-profile', 'missing-migrations', 'wrong-profile', 'wrong-migrations', 'short-migrations',
    ),
    'format-1 with actual current marker negatives': (
        'format1-current-app-current', 'format1-current-app-no-private', 'format1-current-app-prior-three',
    ),
    'matching-hash marker and unsupported historical gate negatives': (
        'removed-marker-matching-hash', 'unsupported-four-table-format1', 'changed-marker-matching-hash',
    ),
}
COPY_PREFIX = 'ok - Invalid authenticated feedback profile is rejected before target creation: '
ORIGINAL_PREFIX = 'ok - Invalid actual archive/application pair is rejected before target creation: '
ORIGINAL_CASES = ('removed-marker-hash', 'changed-marker-hash')


def child_env():
    # Keep only local runtime/cache context; never pass Actions credentials,
    # inherited provider configuration, engine endpoints or arbitrary CRAFTOS_*.
    allowed = ('PATH', 'HOME', 'USER', 'LOGNAME', 'LANG', 'LC_ALL', 'XDG_RUNTIME_DIR',
               'DOTNET_ROOT', 'DOTNET_CLI_HOME', 'NUGET_PACKAGES', 'TMPDIR',
               'REGISTRY_AUTH_FILE', 'DOCKER_CONFIG')
    return {key: os.environ[key] for key in allowed if key in os.environ} | {
        'CI': 'true', 'DOTNET_CLI_TELEMETRY_OPTOUT': '1', 'DOTNET_NOLOGO': '1'}


def checked(command, timeout=15):
    result = subprocess.run(command, capture_output=True, timeout=timeout, env=child_env())
    if result.returncode or len(result.stdout) > 1024 * 1024:
        raise RuntimeError('local observation failed')
    return result.stdout.decode('utf-8', errors='strict')


def resources():
    values = []
    for query in (['ps', '-aq'], ['volume', 'ls', '-q'], ['network', 'ls', '--format', '{{.ID}}']):
        rows = checked([*PODMAN, *query]).splitlines()
        if len(rows) != len(set(rows)) or not all(re.fullmatch(r'[A-Za-z0-9_.-]+', row) for row in rows):
            raise RuntimeError('local inventory invalid')
        values.append(frozenset(rows))
    return tuple(values)


def source_version(tmp):
    # The only candidate is a source directory freshly created by the exact
    # native smoke under this QA's private TMPDIR. No other project is queried.
    roots = list(tmp.glob('craftos-host-smoke-*'))
    if not roots:
        return None
    if len(roots) != 1:
        raise RuntimeError('source project ambiguous')
    root = roots[0]
    if root.is_symlink() or not root.is_dir() or root.stat().st_uid != os.getuid() or root.stat().st_mode & 0o777 != 0o700 or root.resolve() != root:
        raise RuntimeError('source project invalid')
    label = 'craftos-dev-' + hashlib.sha256(os.fsencode(root)).hexdigest()[:16]
    candidate = checked([*PODMAN, 'ps', '-q', '--filter', 'label=com.docker.compose.project=' + label,
                         '--filter', 'label=com.docker.compose.service=postgres']).strip()
    if not candidate:
        return None
    if re.fullmatch(r'[a-f0-9]{12,64}', candidate) is None:
        raise RuntimeError('source database ambiguous')
    # Existing disposable bootstrap/operator context; no grants, changes or
    # credentials. The read either observes the real local server or waits
    # for the original smoke to finish startup.
    result = subprocess.run([*PODMAN, 'exec', '--user', 'postgres', candidate,
                             'psql', '-X', '-qAt', '-w', '-v', 'ON_ERROR_STOP=1',
                             '-U', 'postgres', '-d', 'craftos', '-c', 'SHOW server_version_num'],
                            capture_output=True, timeout=5, env=child_env())
    if result.returncode:
        return None
    value = result.stdout.decode('ascii', errors='strict').strip()
    if value != '180007':
        raise RuntimeError('source database version mismatch')
    return value


def exact_pairs(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError('duplicate metric')
        result[key] = value
    return result


def proof(lines):
    all_ok = True
    for name, (label, expected) in MARKERS.items():
        count = lines.count('ok - ' + label)
        valid = count == expected
        print(f'{name}: {"PASS" if valid else "FAIL"}', flush=True)
        all_ok &= valid
    expected_copy = set()
    for name, cases in COPY_GROUPS.items():
        expected = {COPY_PREFIX + case for case in cases}
        valid = len(expected) == len(cases) and not expected_copy.intersection(expected) and all(lines.count(label) == 1 for label in expected)
        print(f'{name} ({len(cases)}): {"PASS" if valid else "FAIL"}', flush=True)
        all_ok &= valid
        expected_copy.update(expected)
    observed_copy = [line for line in lines if line.startswith(COPY_PREFIX)]
    valid = len(expected_copy) == len(observed_copy) == 32 and set(observed_copy) == expected_copy
    print('exact authenticated negative inventory: ' + ('PASS' if valid else 'FAIL'), flush=True)
    all_ok &= valid
    observed_original = [line for line in lines if line.startswith(ORIGINAL_PREFIX)]
    valid = len(observed_original) == 2 and set(observed_original) == {ORIGINAL_PREFIX + case for case in ORIGINAL_CASES}
    print('exact actual archive/application hash mismatches (2): ' + ('PASS' if valid else 'FAIL'), flush=True)
    all_ok &= valid
    metrics = [line.removeprefix('Recovery metrics: ') for line in lines if line.startswith('Recovery metrics: ')]
    valid = False
    if len(metrics) == 1 and len(metrics[0]) <= 1024:
        try:
            row = json.loads(metrics[0], object_pairs_hook=exact_pairs,
                             parse_constant=lambda _: (_ for _ in ()).throw(ValueError()))
            fields = {'tables', 'tenants', 'objects', 'dataAgeSeconds', 'recoverySeconds'}
            if set(row) == fields:
                valid = (type(row['tables']) is int and 160 <= row['tables'] <= 10000
                         and type(row['tenants']) is int and 2 <= row['tenants'] <= 10000
                         and type(row['objects']) is int and 13 <= row['objects'] <= 10000
                         and all(type(row[key]) in (int, float) and math.isfinite(row[key]) and 0 <= row[key] <= bound
                                 for key, bound in (('dataAgeSeconds', 900), ('recoverySeconds', 14400))))
        except (ValueError, TypeError, OverflowError):
            valid = False
    print('bounded actual recovery metrics: ' + ('PASS' if valid else 'FAIL'), flush=True)
    return all_ok and valid


def execute(tmp, predecessor):
    before = resources()
    data = bytearray()
    excessive = False
    observed = False
    deadline = time.monotonic() + 2300
    check_at = time.monotonic()
    try:
        return native_run(tmp, predecessor, before, data, excessive, observed, deadline, check_at)
    finally:
        clean = before == resources()
        print('final local resource inventory: ' + ('PASS' if clean else 'FAIL'), flush=True)
        if not clean:
            raise RuntimeError('local inventory changed')


def native_run(tmp, predecessor, before, data, excessive, observed, deadline, check_at):
    with subprocess.Popen(['/usr/bin/python3', '-B', '-u', str(Path(__file__).resolve()), '--native-current', str(predecessor)],
                          cwd=ROOT, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE,
                          stderr=subprocess.STDOUT, start_new_session=True, env=child_env()) as process:
        try:
            with selectors.DefaultSelector() as selector:
                selector.register(process.stdout, selectors.EVENT_READ)
                while True:
                    now = time.monotonic()
                    if now >= deadline:
                        raise TimeoutError('native smoke timeout')
                    if not observed and now >= check_at and process.poll() is None:
                        try:
                            observed = source_version(tmp) == '180007'
                        except subprocess.TimeoutExpired:
                            pass
                        check_at = time.monotonic() + 2
                    if selector.select(min(1, max(0, deadline - now))):
                        block = os.read(process.stdout.fileno(), 65536)
                        if not block:
                            break
                        if len(data) + len(block) <= MAX_OUTPUT and not excessive:
                            data.extend(block)
                        else:
                            excessive = True
                status = process.wait(timeout=15)
        finally:
            if process.poll() is None:
                os.killpg(process.pid, signal.SIGTERM)
                try:
                    process.wait(timeout=45)
                except subprocess.TimeoutExpired:
                    os.killpg(process.pid, signal.SIGKILL)
                    process.wait(timeout=10)
    # Own project cleanup remains the native smoke's responsibility; compare
    # actual inventory but never prune or remove a preexisting resource.
    clean = before == resources()
    print('native synthetic smoke exit: ' + ('PASS' if status == 0 else 'FAIL'), flush=True)
    print('actual source PostgreSQL 18.7: ' + ('PASS' if observed else 'FAIL'), flush=True)
    print('local container/volume/network inventory unchanged: ' + ('PASS' if clean else 'FAIL'), flush=True)
    if excessive:
        print('bounded native report: FAIL', flush=True)
        return False
    try:
        lines = bytes(data).decode('utf-8', errors='strict').splitlines()
    except UnicodeError:
        print('bounded native report: FAIL', flush=True)
        return False
    print('bounded native report: PASS', flush=True)
    proved = proof(lines)
    return status == 0 and observed and clean and proved


def observe_archive(frame, predecessor):
    # Read-only observation of the genuine first archive after the original
    # native fixture's Vault.load, never a fake/resealed copy or a later set.
    from recovery.source import application_id, application_profile_marker, restore_profile, FEEDBACK_TABLES_CURRENT
    from recovery.vault import (digest, read_file, private_directory, SET_NAME, LIMIT,
                                PORTAL_PROFILE_CURRENT, PORTAL_MIGRATIONS_CURRENT)
    from recovery_manifest_format_test import predecessor as load_predecessor
    local = frame.f_locals
    work, source, app = (local[name] for name in ('work', 'source', 'app'))
    manifest, files, identifier = (local[name] for name in ('manifest', 'files', 'identifier'))
    archive, key, policy = (local[name] for name in ('path', 'key_path', 'config'))
    settings = local['settings']
    tmp = Path(os.environ['TMPDIR'])
    private_directory(work)
    private_directory(source)
    if (work.parent != tmp or source.parent != tmp or not work.name.startswith('craftos-recovery-')
            or not source.name.startswith('craftos-host-smoke-')
            or archive != work / 'vault' / identifier or key != work / 'keys' / 'aes'
            or policy != work / 'policy.json' or app != source / 'artifacts' / 'Web'
            or SET_NAME.fullmatch(identifier) is None):
        raise RuntimeError('exact original capture scope required')
    private_directory(archive.parent)
    private_directory(key.parent)
    if (type(manifest['format']) is not int or manifest['format'] != 2 or manifest['set'] != identifier
            or manifest['site'] != settings['installation'] or settings['anchor'] not in manifest['tenants']
            or manifest['portal_profile'] != PORTAL_PROFILE_CURRENT
            or manifest['portal_migrations'] != list(PORTAL_MIGRATIONS_CURRENT)
            or not FEEDBACK_TABLES_CURRENT <= manifest['rows'].keys()
            or any(manifest['rows'][name] != '0|' + digest(b'[]') for name in FEEDBACK_TABLES_CURRENT)
            or application_id(app) != manifest['application'] or not application_profile_marker(app)
            or restore_profile(manifest, app) != PORTAL_PROFILE_CURRENT):
        raise RuntimeError('exact current application and archive required')
    raw = read_file(archive, private=True, limit=LIMIT + 1024)
    if raw != local['raw'] or digest(raw) != local['fingerprint']:
        raise RuntimeError('original archive bytes disagree')
    original_entries = {p.name for p in archive.parent.iterdir()}
    if identifier + '.ok' in original_entries or local['vault'].latest() != identifier:
        raise RuntimeError('original native fixture proof must still be pending')
    # The reviewed predecessor is the exact f433db48 blob; its own existing
    # constructor reads only this fixture's fresh ephemeral key. No transfer,
    # disclosure or other credentials; this is the same authenticated archive.
    old = load_predecessor(predecessor)
    old_vault = old.Vault(archive.parent, key, settings)
    payload, fingerprint = old_vault.open(identifier)
    old_manifest, old_files = old.unpack(payload)
    if (fingerprint != local['fingerprint'] or old_manifest != manifest or old_files != files):
        raise RuntimeError('old envelope or inventory did not authenticate the same archive')
    del payload, old_files, old_manifest
    try:
        old_vault.load(identifier)
    except old.RecoveryError as error:
        if str(error) != 'Installation oder Mandantenkontext stimmt nicht.':
            raise RuntimeError('old Vault rejected for an unexpected reason') from None
    else:
        raise RuntimeError('old Vault incorrectly accepted format 2')
    if (read_file(archive, private=True, limit=LIMIT + 1024) != raw
            or {p.name for p in archive.parent.iterdir()} != original_entries
            or local['vault'].latest() != identifier or (archive.parent / (identifier + '.ok')).exists()):
        raise RuntimeError('original sealed source or proof changed')
    print('ok - Exact older Vault rejected the genuine current format-2 archive without changing it', flush=True)


def native_current(predecessor):
    # Same native Host main and permanent smoke, with read-only observation
    # of the pinned function/line and already executed rejection calls only.
    import types
    sys.path.insert(0, str(ROOT / 'tests/integration'))
    sys.path.insert(0, str(ROOT / 'tools'))
    import host_smoke
    import recovery_smoke
    from recovery.source import PORTAL_LEGACY, PORTAL_INERT
    from recovery.vault import PORTAL_PROFILE_CURRENT
    code = recovery_smoke.verify_recovery.__code__
    expected = ROOT / 'tests/integration/recovery_smoke.py'
    source = expected.read_text(encoding='utf-8').splitlines()
    points = [index + 2 for index, line in enumerate(source)
              if line.strip() == 'manifest, files, fingerprint = vault.load(identifier)']
    rejected = [item for item in code.co_consts
                if isinstance(item, types.CodeType) and item.co_name == 'rejected_feedback']
    if (Path(code.co_filename).resolve() != expected or len(points) != 1
            or not source[points[0] - 1].strip().startswith("require(type(manifest['format']) is int")
            or len(rejected) != 1 or Path(rejected[0].co_filename).resolve() != expected):
        raise RuntimeError('native observation point changed')
    expected_drifts = [PORTAL_LEGACY, PORTAL_INERT] + [PORTAL_PROFILE_CURRENT] * 11
    drifts = []
    seen = False

    def trace_line(frame, event, arg):
        nonlocal seen
        if event == 'line' and frame.f_lineno == points[0]:
            if seen or drifts != expected_drifts:
                raise RuntimeError('missing or duplicate native observation')
            seen = True
            sys.settrace(None)
            print('ok - Exact catalog drift and predecessor controls observed', flush=True)
            observe_archive(frame, predecessor)
            return None
        return trace_line

    def trace_call(frame, event, arg):
        if event == 'call':
            if frame.f_code is code:
                return trace_line
            if frame.f_code is rejected[0]:
                drifts.append(frame.f_locals['profile'])
        return None

    sys.argv = ['host_smoke.py', '--recovery']
    sys.settrace(trace_call)
    try:
        host_smoke.main()
    finally:
        sys.settrace(None)
    if not seen or drifts != expected_drifts:
        raise RuntimeError('native observations missing')
    return 0


def main():
    try:
        tmp = Path(os.environ['TMPDIR'])
        if (os.getuid() == 0 or tmp != tmp.resolve() or not tmp.is_dir() or tmp.is_symlink()
                or tmp.stat().st_uid != os.getuid() or tmp.stat().st_mode & 0o777 != 0o700
                or any(tmp.glob('craftos-host-smoke-*'))):
            raise RuntimeError('private scratch not fresh')
        if checked([*PODMAN, 'info', '--format', '{{.Host.Security.Rootless}}']).strip() != 'true':
            raise RuntimeError('rootless engine required')
        if len(sys.argv) != 2:
            raise RuntimeError('exact predecessor Vault source required')
        predecessor = Path(sys.argv[1])
        if (predecessor.resolve() != predecessor or not predecessor.is_file() or predecessor.is_symlink()
                or predecessor.stat().st_uid != os.getuid() or predecessor.stat().st_mode & 0o777 != 0o600
                or predecessor.parent != tmp.parent):
            raise RuntimeError('private predecessor source invalid')
        return 0 if execute(tmp, predecessor) else 1
    except Exception:
        # Never publish exception text, process output, paths, keys or SQL.
        print('isolated recovery harness failed', flush=True)
        return 1


if __name__ == '__main__':
    if len(sys.argv) == 3 and sys.argv[1] == '--native-current':
        try:
            sys.exit(native_current(Path(sys.argv[2])))
        except Exception:
            print('native current format-2 proof failed', flush=True)
            sys.exit(1)
    sys.exit(main())

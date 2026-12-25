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
    'fresh operator guard': ('Feedback history is empty, owner-only and inert on fresh installation', 1),
    'exact generated expression and drift rejection': ('Exact generated receipt origin is accepted and altered expression rejected', 1),
    'invalid authenticated inventories before target': ('Invalid feedback profile is rejected before target creation', 11),
    'actual portal account feedback': ('CRM evaluation attributes a single private portal response to its original order', 1),
    'authentic matched predecessor archive': ('Historical Format 1 profile 3 archive and predecessor binary are authenticated', 1),
    'current authenticated profile 3 classifier': ('Exact historical profile 3 classifier by current tooling', 1),
    'mismatched current binary denied before target': ('Historical profile 3 mismatch rejected before target creation', 1),
    'current tooling verifies old binary and full archive': ('Historical profile 3 actual archive restored with exact predecessor binary by current tooling', 1),
    'private copied inputs untouched': ('Historical profile 3 original and copied sealed inputs unchanged', 1),
    'encrypted original capture': ('Encrypted set is pending until an isolated restore has actually passed', 1),
    'populated predecessor source': ('Set contains object, necessary configuration, multiple tenants and populated CRM, catalog, media and asset tables', 1),
    'full offline recovered Host and fingerprints': ('Offline restore verifies all tables, tenants, binary objects and Host', 1),
    'actual scheduled recovery generations': ('Scheduled backup verifies each generation before keeping exactly the two newest verified sets', 1),
    'scoped portable export unchanged': ('Staging restores only scoped business rows and files, excluding credentials and platform accounts', 1),
    'unhealthy recovered Host denied': ('An intact archive whose restored Host fails readiness never receives a successful proof', 1),
    'original final Host secret exclusion': ('No database secret in Host log', 1),
    'original disposable volume cleanup': ('Disposable integration volumes removed', 1),
}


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


def execute(tmp, old, proof_root):
    before = resources()
    data = bytearray()
    excessive = False
    observed = False
    deadline = time.monotonic() + 2300
    check_at = time.monotonic()
    try:
        return native_run(tmp, old, proof_root, before, data, excessive, observed, deadline, check_at)
    finally:
        clean = before == resources()
        print('final local resource inventory: ' + ('PASS' if clean else 'FAIL'), flush=True)
        if not clean:
            raise RuntimeError('local inventory changed')


def native_run(tmp, old, proof_root, before, data, excessive, observed, deadline, check_at):
    with subprocess.Popen(['/usr/bin/python3', '-B', '-u', str(Path(__file__).resolve()), '--native-old', str(old), str(proof_root)],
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


def observe_archive(frame, old, proof_root):
    # This runs only after the original old fixture's real Vault.load returned.
    from recovery.source import application_id
    from recovery.vault import Vault, digest, read_file, write_file, private_directory, scope, LIMIT, SET_NAME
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
    old_app = old / 'src/Host/Web/bin/Release/net10.0'
    current_app = ROOT / 'src/Host/Web/bin/Release/net10.0'
    rows = manifest['rows']
    private = {'portal.feedback_invitation', 'portal.feedback_receipt', 'portal.feedback_revocation'}
    base = {'portal.__ef_migrations_history', 'portal.case_grant', 'portal.case_rating', 'portal.order_confirmation'}
    empty = '0|' + digest(b'[]')
    marker_name = 'portal-recovery-profile.json'
    marker = (b'{"format":2,"portal_migrations":["20261217041948_ReleasedCases",'
              b'"20261217144052_OrderPost","20261225120000_FeedbackLinkHistory",'
              b'"20261226001000_FeedbackDerivedReleaseGate","20261226002000_FeedbackInvitationRevisions"],'
              b'"portal_profile":"portal-inert-feedback-revisions-v1"}\n')
    if (type(manifest['format']) is not int or manifest['format'] != 1
            or set(manifest) != {'format','set','snapshot','site','tenants','rows','application'}
            or {name for name in rows if name.startswith('portal.')} != base | private
            or any(rows[name] != empty for name in private)
            or os.path.lexists(old_app / marker_name) or os.path.lexists(app / marker_name)
            or read_file(current_app / marker_name, limit=1024) != marker
            or not rows or 'portal.case_rating' not in rows
            or int(rows['portal.case_rating'].split('|')[0]) <= 0
            or application_id(old_app) != manifest['application']
            or application_id(app) != manifest['application']
            or application_id(current_app) == manifest['application']):
        raise RuntimeError('exact matching historic binary and legacy archive required')
    if os.path.lexists(archive.parent / (identifier + '.ok')):
        raise RuntimeError('historical original is not pending')
    raw = read_file(archive, private=True, limit=LIMIT + 1024)
    if raw != local['raw'] or digest(raw) != local['_']:
        raise RuntimeError('original archive bytes disagree')
    key_bytes = read_file(key, private=True, limit=32)
    policy_bytes = read_file(policy, private=True, limit=1024 * 1024)
    if len(key_bytes) != 32 or json.loads(policy_bytes) != settings:
        raise RuntimeError('original scope mismatch')
    proof_root.mkdir(mode=0o700)
    private_directory(proof_root)
    copied_vault, copied_keys = proof_root / 'vault', proof_root / 'keys'
    copied_vault.mkdir(mode=0o700)
    copied_keys.mkdir(mode=0o700)
    copied_archive = copied_vault / identifier
    copied_key = copied_keys / 'aes'
    copied_policy = proof_root / 'policy.json'
    for path, data in ((copied_archive, raw), (copied_key, key_bytes), (copied_policy, policy_bytes)):
        write_file(path, data)
        if read_file(path, private=True, limit=LIMIT + 1024) != data:
            raise RuntimeError('copied private bytes differ')
    vault = Vault(copied_vault, copied_key, settings)
    copied_manifest, copied_files, copied_fingerprint = vault.load(identifier)
    if copied_manifest != manifest or copied_files != files or copied_fingerprint != digest(raw):
        raise RuntimeError('copied archive authentication failed')
    del copied_files
    # Current modules are imported in a separate process, never replacing the
    # exact old smoke's loaded recovery modules. It authenticates the unchanged
    # copied archive and classifies profile 3 using the actual matching app.
    classifier = """import json, sys
from pathlib import Path
sys.path.insert(0, sys.argv[1])
from recovery.source import restore_profile, PORTAL_INERT
from recovery.vault import Vault
root, identifier, app = Path(sys.argv[2]), sys.argv[3], Path(sys.argv[4])
settings = json.loads((root / 'policy.json').read_bytes())
manifest, _, _ = Vault(root / 'vault', root / 'keys' / 'aes', settings).load(identifier)
if manifest['format'] != 1 or restore_profile(manifest, app) != PORTAL_INERT:
    raise RuntimeError('unexpected historical profile')
"""
    classified = subprocess.run(['/usr/bin/python3', '-B', '-c', classifier, str(ROOT / 'tools'),
                                 str(proof_root), identifier, str(old_app)],
                                capture_output=True, timeout=60, env=child_env())
    if classified.returncode or classified.stdout or classified.stderr:
        raise RuntimeError('current authenticated historical classifier failed')
    print('ok - Exact historical profile 3 classifier by current tooling', flush=True)
    print('ok - Historical Format 1 profile 3 archive and predecessor binary are authenticated', flush=True)
    common = ['/usr/bin/python3', '-B', str(ROOT / 'tools/backup.py')]
    options = ['--key', str(copied_key), '--policy', str(copied_policy), '--vault', str(copied_vault),
               '--source', str(proof_root / 'offline'), '--archive', identifier]
    wrong = proof_root / 'wrong-target'
    denied = subprocess.run([*common, 'restore', *options, '--application', str(current_app),
                             '--destination', str(wrong)], capture_output=True, timeout=60, env=child_env())
    if (denied.returncode != 1 or denied.stdout or denied.stderr.strip() != 'Hostversion stimmt nicht.'.encode()
            or os.path.lexists(wrong) or os.path.lexists(copied_vault / (identifier + '.ok'))):
        raise RuntimeError('mismatched application was not denied before target creation')
    print('ok - Historical profile 3 mismatch rejected before target creation', flush=True)
    restored = subprocess.run([*common, 'drill', *options, '--application', str(old_app)],
                              capture_output=True, timeout=240, env=child_env())
    if restored.returncode or restored.stderr or len(restored.stdout) > 16384:
        raise RuntimeError('actual legacy drill failed')
    result = json.loads(restored.stdout, object_pairs_hook=exact_pairs,
                        parse_constant=lambda _: (_ for _ in ()).throw(ValueError()))
    fields = {'set', 'sha256', 'scope', 'snapshot', 'verifiedAt', 'dataAgeSeconds',
              'recoverySeconds', 'tenants', 'tables', 'objects', 'result'}
    expected = {'set': identifier, 'sha256': copied_fingerprint, 'scope': scope(settings),
                'snapshot': manifest['snapshot'], 'tenants': len(manifest['tenants']),
                'tables': len(rows), 'objects': sum(name.startswith('objects/') for name in files), 'result': 'verified'}
    if (set(result) != fields or any(result[k] != v for k, v in expected.items())
            or not all(type(result[k]) in (int, float) and math.isfinite(result[k]) and 0 <= result[k] <= bound
                       for k, bound in (('dataAgeSeconds', 900), ('recoverySeconds', 14400)))
            or vault.verified(identifier) != result):
        raise RuntimeError('actual authenticated legacy verification proof mismatch')
    print('ok - Historical profile 3 actual archive restored with exact predecessor binary by current tooling', flush=True)
    for original, copy, data in ((archive, copied_archive, raw), (key, copied_key, key_bytes),
                                 (policy, copied_policy, policy_bytes)):
        if (read_file(original, private=True, limit=LIMIT + 1024) != data
                or read_file(copy, private=True, limit=LIMIT + 1024) != data):
            raise RuntimeError('sealed source input changed')
    if os.path.lexists(archive.parent / (identifier + '.ok')) or os.path.lexists(wrong):
        raise RuntimeError('original native fixture proof was modified')
    print('ok - Historical profile 3 original and copied sealed inputs unchanged', flush=True)


def native_old(old, proof_root):
    # Import the exact predecessor modules from their own checkout. No old
    # source edits, monkeypatches, replacement return values or resealing.
    sys.path.insert(0, str(old / 'tests/integration'))
    sys.path.insert(0, str(old / 'tools'))
    import host_smoke
    import recovery_smoke
    code = recovery_smoke.verify_recovery.__code__
    expected = old / 'tests/integration/recovery_smoke.py'
    source = expected.read_text(encoding='utf-8').splitlines()
    if (Path(code.co_filename).resolve() != expected or source[144].strip() != 'manifest, files, _ = vault.load(identifier)'
            or not source[145].strip().startswith("for calendar_table in (")):
        raise RuntimeError('old native observation point changed')
    seen = False

    def trace_line(frame, event, arg):
        nonlocal seen
        if event == 'line' and frame.f_lineno == 146:
            if seen:
                raise RuntimeError('duplicate old capture observation')
            seen = True
            sys.settrace(None)
            observe_archive(frame, old, proof_root)
            return None
        return trace_line

    def trace_call(frame, event, arg):
        if event == 'call' and frame.f_code is code:
            return trace_line
        return None

    sys.argv = ['host_smoke.py', '--recovery']
    sys.settrace(trace_call)
    try:
        host_smoke.main()
    finally:
        sys.settrace(None)
    if not seen:
        raise RuntimeError('old capture observation missing')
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
        if len(sys.argv) != 3:
            raise RuntimeError('exact old worktree and proof root required')
        old, proof_root = map(Path, sys.argv[1:])
        if (old.resolve() != old or not old.is_dir() or old.is_symlink() or old.stat().st_uid != os.getuid()
                or proof_root.resolve() != proof_root or proof_root.exists() or proof_root.is_symlink()
                or old.parent != tmp.parent or proof_root.parent != tmp.parent):
            raise RuntimeError('private predecessor paths invalid')
        return 0 if execute(tmp, old, proof_root) else 1
    except Exception:
        # Never publish exception text, process output, paths, keys or SQL.
        print('isolated recovery harness failed', flush=True)
        return 1


if __name__ == '__main__':
    if len(sys.argv) == 4 and sys.argv[1] == '--native-old':
        try:
            sys.exit(native_old(Path(sys.argv[2]), Path(sys.argv[3])))
        except Exception:
            print('legacy native proof failed', flush=True)
            sys.exit(1)
    sys.exit(main())

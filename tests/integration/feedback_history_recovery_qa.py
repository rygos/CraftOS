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
    'actual portal account feedback': ('CRM evaluation attributes a single private portal response to its original order', 1),
    'exact generated expression and drift rejection': ('Exact generated receipt origin is accepted and altered expression rejected', 1),
    'encrypted original capture': ('Encrypted set is pending until an isolated restore has actually passed', 1),
    'populated source and private empty history': ('Set contains object, necessary configuration, multiple tenants and populated CRM, catalog, media and asset tables', 1),
    'invalid authenticated inventories before target': ('Invalid feedback profile is rejected before target creation', 11),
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


def execute(tmp):
    before = resources()
    data = bytearray()
    excessive = False
    observed = False
    deadline = time.monotonic() + 2300
    check_at = time.monotonic()
    try:
        return native_run(tmp, before, data, excessive, observed, deadline, check_at)
    finally:
        clean = before == resources()
        print('final local resource inventory: ' + ('PASS' if clean else 'FAIL'), flush=True)
        if not clean:
            raise RuntimeError('local inventory changed')


def native_run(tmp, before, data, excessive, observed, deadline, check_at):
    with subprocess.Popen(['/usr/bin/python3', '-B', '-u', str(ROOT / 'tests/integration/host_smoke.py'), '--recovery'],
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


def main():
    try:
        tmp = Path(os.environ['TMPDIR'])
        if (os.getuid() == 0 or tmp != tmp.resolve() or not tmp.is_dir() or tmp.is_symlink()
                or tmp.stat().st_uid != os.getuid() or tmp.stat().st_mode & 0o777 != 0o700
                or any(tmp.glob('craftos-host-smoke-*'))):
            raise RuntimeError('private scratch not fresh')
        if checked([*PODMAN, 'info', '--format', '{{.Host.Security.Rootless}}']).strip() != 'true':
            raise RuntimeError('rootless engine required')
        return 0 if execute(tmp) else 1
    except Exception:
        # Never publish exception text, process output, paths, keys or SQL.
        print('isolated recovery harness failed', flush=True)
        return 1


if __name__ == '__main__':
    sys.exit(main())

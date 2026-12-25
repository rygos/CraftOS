"""Read-only diagnostic of exact current inactive-feedback guard on a newly migrated PG18.7."""
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import time

ROOT = Path(__file__).resolve().parents[2]
PODMAN = ['podman', '--remote=false']
LIMIT = 4 * 1024 * 1024
def env():
    allowed = ('PATH', 'HOME', 'USER', 'LOGNAME', 'LANG', 'LC_ALL', 'XDG_RUNTIME_DIR',
               'DOTNET_ROOT', 'DOTNET_CLI_HOME', 'NUGET_PACKAGES', 'TMPDIR',
               'REGISTRY_AUTH_FILE', 'DOCKER_CONFIG')
    return {key: os.environ[key] for key in allowed if key in os.environ} | {
        'CI': 'true', 'DOTNET_CLI_TELEMETRY_OPTOUT': '1', 'DOTNET_NOLOGO': '1'}


def execute(args, environment, cwd=ROOT, timeout=30, data=None):
    run = subprocess.run(args, cwd=cwd, env=environment, input=data, capture_output=True, timeout=timeout)
    if len(run.stdout) + len(run.stderr) > LIMIT:
        raise RuntimeError('private command result exceeded limit')
    return run


def checked(args, environment, cwd=ROOT, timeout=30):
    result = execute(args, environment, cwd, timeout)
    if result.returncode:
        raise RuntimeError('local operation failed')
    return result.stdout.decode('utf-8', errors='strict').strip()


def inventory(environment):
    values = []
    for query in (['ps', '-aq'], ['volume', 'ls', '-q'], ['network', 'ls', '--format', '{{.ID}}']):
        rows = checked([*PODMAN, *query], environment).splitlines()
        if len(rows) != len(set(rows)) or not all(re.fullmatch(r'[A-Za-z0-9_.-]+', row) for row in rows):
            raise RuntimeError('local inventory invalid')
        values.append(frozenset(rows))
    return tuple(values)


def label_state(project, environment):
    label = 'label=com.docker.compose.project=' + project
    return tuple(checked([*PODMAN, *query, '--filter', label], environment).splitlines()
                 for query in (['ps', '-aq'], ['volume', 'ls', '-q'], ['network', 'ls', '-q']))


def sqlstate(result):
    # VERBOSITY=sqlstate for direct psql, known Migrator fixed SQLSTATE tag.
    # No raw message, detail, SQL text or identifier may be printed.
    text = result.stderr.decode('ascii', errors='ignore')
    candidates = set(re.findall(r'(?:ERROR:|FATAL:|SQLSTATE)\s+([0-9A-Z]{5})(?=\s|$)', text))
    return next(iter(candidates)) if len(candidates) == 1 else 'UNKNOWN'


def probe(db, query, environment):
    result = execute([*db, 'psql', '-X', '-qAt', '-w', '-v', 'ON_ERROR_STOP=1', '-v', 'VERBOSITY=sqlstate',
                      '-U', 'postgres', '-d', 'craftos', '-f', '-'],
                     environment, data=(query.rstrip().removesuffix(';') + ';\n').encode())
    if result.returncode:
        return 'SQLSTATE-' + sqlstate(result)
    value = result.stdout.decode('ascii', errors='strict').strip()
    return {'t': 'PASS', 'f': 'FAIL', '': 'NULL'}.get(value, 'UNEXPECTED')


def split_guard():
    from recovery.feedback_current import verify_current_feedback_catalog
    query = verify_current_feedback_catalog()
    boundary = '        SELECT (SELECT count(*) FROM private_tables'
    if query.count(boundary) != 1:
        raise RuntimeError('guard query shape changed')
    offset = query.index(boundary)
    prefix = query[:offset]
    body = query[offset + len('        SELECT '):].strip()
    pieces = []
    quote = None
    depth = 0
    start = 0
    i = 0
    while i < len(body):
        ch = body[i]
        if quote:
            if ch == quote:
                if i + 1 < len(body) and body[i + 1] == quote:
                    i += 2
                    continue
                quote = None
        elif ch in ("'", '"'):
            quote = ch
        elif ch in '([':
            depth += 1
        elif ch in ')]':
            depth -= 1
            if depth < 0:
                raise RuntimeError('unbalanced guard')
        elif (depth == 0 and body[i:i + 3] == 'AND' and i > 0 and body[i - 1].isspace()
              and i + 3 < len(body) and body[i + 3].isspace()):
            pieces.append(body[start:i].strip())
            start = i + 3
            i += 3
            continue
        i += 1
    pieces.append(body[start:].strip())
    if quote or depth or len(pieces) != 34 or not all(pieces):
        raise RuntimeError('guard predicate boundaries changed')
    return query, prefix, pieces


def report_guard(db, environment):
    from recovery.source import verify_feedback_history, PORTAL_PROFILE_CURRENT
    from recovery.vault import RecoveryError
    passed = False
    try:
        verify_feedback_history(db, PORTAL_PROFILE_CURRENT)
        passed = True
    except RecoveryError:
        pass
    print('G00: ' + ('PASS' if passed else 'FAIL'), flush=True)
    query, prefix, parts = split_guard()
    history = probe(db, """SELECT array_agg("MigrationId"::text ORDER BY "MigrationId") =
        ARRAY['20261217041948_ReleasedCases','20261217144052_OrderPost','20261225120000_FeedbackLinkHistory',
              '20261226001000_FeedbackDerivedReleaseGate','20261226002000_FeedbackInvitationRevisions']
        FROM portal.__ef_migrations_history""", environment)
    whole = probe(db, query, environment)
    print('G01: ' + history, flush=True)
    print('G02: ' + whole, flush=True)
    outcomes = []
    for index, expression in enumerate(parts, 1):
        outcome = probe(db, prefix + 'SELECT (' + expression + ')', environment)
        outcomes.append(outcome)
        print(f'P{index:02d}: {outcome}', flush=True)
    # Scope failed exact clauses to named expected catalog objects only. Never
    # substitute diagnostic clauses for the full, unmodified operator guard.
    def scoped(index, names, needle, replacement):
        if outcomes[index - 1] == 'PASS':
            return
        expression = parts[index - 1]
        if expression.count(needle) != 1:
            raise RuntimeError('diagnostic boundary changed')
        for n, name in enumerate(names, 1):
            altered = expression.replace(needle, replacement(name))
            print(f'P{index:02d}-D{n:02d}: ' + probe(db, prefix + 'SELECT (' + altered + ')', environment), flush=True)
    scoped(7, ('ck_feedback_invitation_ids', 'ck_feedback_invitation_digest', 'ck_feedback_invitation_validity',
              'ck_feedback_receipt_payload', 'ck_feedback_revocation_payload', 'ck_feedback_invitation_revision',
              'ck_feedback_terminal_payload', 'ck_feedback_revocation_terminal'),
           "WHERE k.contype='c' AND pg_catalog.pg_get_expr",
           lambda name: "WHERE k.contype='c' AND k.conname='" + name + "' AND pg_catalog.pg_get_expr")
    if outcomes[7] != 'PASS':
        expression = parts[7]
        needle = 'SELECT FROM expected_generated e WHERE NOT EXISTS('
        if expression.count(needle) != 1:
            raise RuntimeError('generated boundary changed')
        for n, name in enumerate(('rating_origin','predecessor_revision','predecessor_kind',
                                  'successor_revision','receipt_invitation_id','revocation_invitation_id'), 1):
            altered = expression.replace(needle, "SELECT FROM expected_generated e WHERE e.col='" + name + "' AND NOT EXISTS(")
            print(f'P08-D{n:02d}: ' + probe(db, prefix + 'SELECT (' + altered + ')', environment), flush=True)
    scoped(5, ['ck_feedback_invitation_ids','ck_feedback_invitation_digest','ck_feedback_invitation_validity','ck_feedback_receipt_payload','ck_feedback_revocation_payload','ck_feedback_invitation_revision','ck_feedback_terminal_payload','ck_feedback_revocation_terminal'],
           'SELECT FROM expected_checks e WHERE NOT EXISTS(',
           lambda name: "SELECT FROM expected_checks e WHERE e.name='" + name + "' AND NOT EXISTS(")
    scoped(10, ['fk_feedback_invitation_release','fk_feedback_receipt_invitation','fk_feedback_revocation_invitation','fk_feedback_receipt_rating','fk_feedback_invitation_gate','fk_feedback_gate_release','fk_feedback_invitation_predecessor','fk_feedback_terminal_invitation','fk_feedback_terminal_successor','fk_feedback_invitation_replacement','fk_feedback_receipt_terminal','fk_feedback_terminal_receipt','fk_feedback_revocation_terminal','fk_feedback_terminal_revocation'],
           'SELECT FROM expected_fks e WHERE NOT EXISTS(',
           lambda name: "SELECT FROM expected_fks e WHERE e.name='" + name + "' AND NOT EXISTS(")
    scoped(18, ['ak_feedback_release_scope','ak_rating_feedback_origin','feedback_invitation_pkey','uq_feedback_invitation_digest','ak_feedback_invitation_period','feedback_receipt_pkey','ak_feedback_receipt_origin','feedback_revocation_pkey','ak_feedback_release_active_scope','feedback_release_gate_pkey','uq_feedback_invitation_revision','uq_feedback_invitation_predecessor','uq_feedback_invitation_issue_request','ak_feedback_invitation_revision','ak_feedback_invitation_revision_period','ak_feedback_invitation_successor','ak_feedback_receipt_decision','uq_feedback_revocation_request','ak_feedback_revocation_decision','feedback_terminal_claim_pkey','uq_feedback_terminal_request','ak_feedback_terminal_decision','ak_feedback_terminal_replacement','pk_case_grant','pk_case_rating'],
           'SELECT FROM expected_unique e WHERE NOT EXISTS(',
           lambda name: "SELECT FROM expected_unique e WHERE e.name='" + name + "' AND NOT EXISTS(")
    if outcomes[10] != 'PASS':
        expression = parts[10]
        needle = 'SELECT FROM private_fks k WHERE'
        if expression.count(needle) != 1:
            raise RuntimeError('RI boundary changed')
        for n, name in enumerate(['fk_feedback_invitation_release','fk_feedback_receipt_invitation','fk_feedback_revocation_invitation','fk_feedback_receipt_rating','fk_feedback_invitation_gate','fk_feedback_gate_release','fk_feedback_invitation_predecessor','fk_feedback_terminal_invitation','fk_feedback_terminal_successor','fk_feedback_invitation_replacement','fk_feedback_receipt_terminal','fk_feedback_terminal_receipt','fk_feedback_revocation_terminal','fk_feedback_terminal_revocation'], 1):
            # Scope both original disjuncts.
            altered = expression.replace(needle, needle + " k.conname='" + name + "' AND (") + ')'
            print(f'P11-D{n:02d}: ' + probe(db, prefix + 'SELECT (' + altered + ')', environment), flush=True)
    return passed and history == whole == 'PASS' and all(outcome == 'PASS' for outcome in outcomes)


def fixture(work, environment):
    from recovery.source import database, project
    from recovery.drill import service_ports
    checkout = work / 'source'
    checkout.mkdir(mode=0o700)
    for name in ('tools/dev.py', 'tools/bootstrap_host_db.py', 'infrastructure/docker/compose.dev.yaml',
                 'infrastructure/docker/host-roles.sql'):
        target = checkout / name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(ROOT / name, target)
    project_name = project(checkout)
    if any(label_state(project_name, environment)):
        raise RuntimeError('fresh project already occupied')
    for kind in ('volume', 'network'):
        if checked([*PODMAN, kind, 'ls', '-q', '--filter', 'name=^' + project_name + '_'], environment):
            raise RuntimeError('old project resource present')
    ports = service_ports()
    provider = shutil.which('podman-compose')
    if not provider:
        raise RuntimeError('locked local compose required')
    local = environment | ports | {'PODMAN_COMPOSE_PROVIDER': provider}
    cli = ['/usr/bin/python3', '-B', str(checkout / 'tools/dev.py')]
    compose = [*PODMAN, 'compose', '--env-file', os.devnull, '-f',
               str(checkout / 'infrastructure/docker/compose.dev.yaml'), '-p', project_name]
    started = False
    try:
        checked([*cli, 'init'], local, checkout)
        print('original private init: PASS', flush=True)
        started = True
        checked([*compose, 'up', '-d', 'postgres'], local, checkout, timeout=150)
        for _ in range(90):
            container = checked([*PODMAN, 'ps', '-q', '--filter', 'label=com.docker.compose.project=' + project_name,
                                 '--filter', 'label=com.docker.compose.service=postgres'], local)
            if re.fullmatch(r'[a-f0-9]{12,64}', container or ''):
                status = checked([*PODMAN, 'inspect', '--format', '{{.State.Status}} {{.State.Health.Status}}', container], local)
                if status == 'running healthy':
                    break
            time.sleep(1)
        else:
            raise RuntimeError('original PostgreSQL health failed')
        if checked([*PODMAN, 'ps', '-q', '--filter', 'label=com.docker.compose.project=' + project_name], local) != container:
            raise RuntimeError('unexpected service started')
        db = database(checkout)
        if probe(db, "SELECT current_setting('server_version_num')='180007'", local) != 'PASS':
            raise RuntimeError('source PostgreSQL version mismatch')
        print('actual pinned PostgreSQL 18.7 only: PASS', flush=True)
        checked(['/usr/bin/python3', '-B', str(checkout / 'tools/bootstrap_host_db.py')], local, checkout)
        print('original role bootstrap: PASS', flush=True)
        state = checkout / '.craftos-dev'
        local |= {'CRAFTOS_DB_RUNTIME_FILE': str(state / 'host-runtime.conn'),
                  'CRAFTOS_DB_MIGRATION_FILE': str(state / 'host-migration.conn')}
        result = execute(['dotnet', str(ROOT / 'src/Host/Migrator/bin/Release/net10.0/CraftOS.Host.Migrator.dll')],
                         local, checkout, timeout=180)
        print('actual full Migrator: ' + ('PASS' if result.returncode == 0 else 'FAIL-' + sqlstate(result)), flush=True)
        if result.returncode:
            return False
        return report_guard(db, local)
    finally:
        if started:
            checked([*cli, 'down'], local, checkout, timeout=90)
            containers, volumes, networks = label_state(project_name, local)
            if containers or networks or not set(volumes) <= {project_name + '_pgdata', project_name + '_s3data'}:
                raise RuntimeError('unexpected project resources; no deletion')
            if volumes:
                checked([*PODMAN, 'volume', 'rm', *volumes], local)
            if any(label_state(project_name, local)):
                raise RuntimeError('project resource cleanup failed')
            print('original project cleanup: PASS', flush=True)


def main():
    before = None
    clean = False
    environment = env()
    # The unmodified source SQL helper inherits its caller environment.
    os.environ.clear()
    os.environ.update(environment)
    success = False
    try:
        tmp = Path(environment['TMPDIR'])
        if (os.getuid() == 0 or tmp != tmp.resolve() or not tmp.is_dir()
                or tmp.stat().st_uid != os.getuid() or tmp.stat().st_mode & 0o777 != 0o700):
            raise RuntimeError('private scratch not valid')
        if checked([*PODMAN, 'info', '--format', '{{.Host.Security.Rootless}}'], environment) != 'true':
            raise RuntimeError('rootless engine required')
        before = inventory(environment)
        # exact imported source; no monkeypatching, no product change
        sys.path.insert(0, str(ROOT / 'tools'))
        try:
            with tempfile.TemporaryDirectory(prefix='feedback-guard-', dir=tmp) as path:
                success = fixture(Path(path), environment)
        finally:
            sys.path.pop(0)
    except Exception:
        print('isolated guard diagnostic failed', flush=True)
    finally:
        if before is not None:
            try:
                clean = before == inventory(environment)
            except Exception:
                pass
        print('original local resource inventory unchanged: ' + ('PASS' if clean else 'FAIL'), flush=True)
    return 0 if success and clean else 1


if __name__ == '__main__':
    sys.exit(main())

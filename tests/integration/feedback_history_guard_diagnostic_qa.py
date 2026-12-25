"""Read-only diagnostic of exact inert-feedback guard on a newly migrated PG18.7."""
import ast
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
PREDICATES = (
    "private owner/ACL/RLS", "private column count", "exact columns",
    "private check count", "exact check keys", "private default/generation shape",
    "private CHECK deparser", "FK count", "exact FK tuples/actions",
    "FK trigger shape", "extra private triggers", "constraint kinds",
    "NOT NULL count", "NOT NULL exact columns", "PK/unique count",
    "exact PK/unique tuples", "empty invitations", "empty receipts", "empty revocations",
    "account-only values", "account-origin check", "account-origin default",
    "canonical rating column count", "canonical rating column names",
    "restrictive account policy", "generated receipt origin", "prior portal grant guard",
    "prior confirmation grant guard",
)
CHECK_NAMES = (
    'ck_feedback_invitation_ids', 'ck_feedback_invitation_digest', 'ck_feedback_invitation_validity',
    'ck_feedback_receipt_payload', 'ck_feedback_revocation_payload',
)
FK_NAMES = (
    'fk_feedback_invitation_release', 'fk_feedback_receipt_invitation',
    'fk_feedback_revocation_invitation', 'fk_feedback_receipt_rating',
)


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


def split_guard(path):
    tree = ast.parse(path.read_text(encoding='utf-8'))
    functions = [node for node in tree.body if isinstance(node, ast.FunctionDef) and node.name == 'verify_feedback_history']
    if len(functions) != 1:
        raise RuntimeError('guard source ambiguous')
    queries = [node.value for node in ast.walk(functions[0]) if isinstance(node, ast.Constant)
               and isinstance(node.value, str) and node.value.lstrip().startswith('WITH expected_columns')]
    if len(queries) != 1:
        raise RuntimeError('guard query ambiguous')
    query = queries[0]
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
    if quote or depth or len(pieces) != len(PREDICATES) or not all(pieces):
        raise RuntimeError('guard predicate boundaries changed')
    return query, prefix, pieces


def report_guard(db, environment):
    # The unmodified operator function remains the authoritative assertion.
    from recovery.source import verify_feedback_history, PORTAL_INERT
    from recovery.vault import RecoveryError
    passed = False
    try:
        verify_feedback_history(db, PORTAL_INERT)
        passed = True
    except RecoveryError:
        pass
    print('original operator guard: ' + ('PASS' if passed else 'FAIL'), flush=True)
    query, prefix, parts = split_guard(ROOT / 'tools/recovery/source.py')
    history = probe(db, """SELECT array_agg("MigrationId"::text ORDER BY "MigrationId") =
        ARRAY['20261217041948_ReleasedCases','20261217144052_OrderPost','20261225120000_FeedbackLinkHistory']
        FROM portal.__ef_migrations_history""", environment)
    whole = probe(db, query, environment)
    print('exact portal migration history: ' + history, flush=True)
    print('exact original guard SQL: ' + whole, flush=True)
    outcomes = []
    for index, (name, expression) in enumerate(zip(PREDICATES, parts, strict=True), 1):
        outcome = probe(db, prefix + 'SELECT (' + expression + ')', environment)
        outcomes.append(outcome)
        print(f'P{index:02d} {name}: {outcome}', flush=True)
    # Scope only failed metadata predicates to fixed existing constraint names.
    # This never changes the acceptance of the original guard.
    if outcomes[6] != 'PASS':
        expression = parts[6]
        needle = "AND k.contype='c' AND pg_catalog.pg_get_expr"
        if expression.count(needle) != 1:
            raise RuntimeError('CHECK probe shape changed')
        for index, name in enumerate(CHECK_NAMES, 1):
            scoped = expression.replace(needle, "AND k.contype='c' AND k.conname='" + name
                                        + "' AND pg_catalog.pg_get_expr")
            outcome = probe(db, prefix + "SELECT (SELECT count(*) FROM keys WHERE conname='" + name
                            + "' AND contype='c')=1 AND (" + scoped + ')', environment)
            print(f'P07-C{index} exact CHECK expression: {outcome}', flush=True)
        # Compare *only* the known, public schema expression with its exact
        # named shape; a diagnostic match is never an acceptance alternative.
        check = probe(db, """SELECT pg_catalog.pg_get_expr(k.conbin,k.conrelid) =
            '(isfinite(issued_at) AND isfinite(expires_at) AND (expires_at = (issued_at + ''7 days''::interval)))'
            FROM pg_catalog.pg_constraint k WHERE k.conrelid='portal.feedback_invitation'::regclass
              AND k.conname='ck_feedback_invitation_validity'""", environment)
        print('P07-C3 diagnostic interval-day spelling: ' + check, flush=True)
    if outcomes[9] != 'PASS':
        expression = parts[9]
        needle = 'SELECT FROM private_fks k WHERE'
        if expression.count(needle) != 1:
            raise RuntimeError('RI probe shape changed')
        for index, name in enumerate(FK_NAMES, 1):
            scoped = expression.replace(needle, needle + " k.conname='" + name + "' AND (") + ')'
            # The added parentheses scope both original disjuncts.
            outcome = probe(db, prefix + "SELECT (SELECT count(*) FROM private_fks WHERE conname='" + name
                            + "')=1 AND (" + scoped + ')', environment)
            print(f'P10-F{index} exact RI trigger predicate: {outcome}', flush=True)
    if outcomes[25] != 'PASS':
        alternative = probe(db, """SELECT btrim(regexp_replace(pg_catalog.pg_get_expr(d.adbin,d.adrelid),
            '[[:space:]]+', ' ', 'g')) = 'CASE WHEN (outcome = ''stars''::text) THEN ''feedback-link''::text ELSE NULL::text END'
            FROM pg_catalog.pg_attribute a JOIN pg_catalog.pg_attrdef d
              ON d.adrelid=a.attrelid AND d.adnum=a.attnum
            WHERE a.attrelid='portal.feedback_receipt'::regclass AND a.attname='rating_origin'""", environment)
        print('P26 diagnostic boundary whitespace only: ' + alternative, flush=True)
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

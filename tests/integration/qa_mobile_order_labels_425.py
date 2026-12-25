#!/usr/bin/env python3
"""One-run synthetic HTTP/PG proof for current assigned customer/site labels (#425)."""
import argparse
import contextlib
import os
from pathlib import Path
import secrets
import selectors
import re
import signal
import subprocess
import sys
import tempfile
import time

from mobile_personal_https_smoke import (ROOT, free_port, issue, postgres_cluster,
                                       provision_sql, run, write_private)
from host_smoke import get
from mobile_orders_smoke import verify_mobile_orders

# All exact existing and new fixture assertions in execution order, including
# repeated per-right/row/tenant checks and actual lock-wait scenarios.
EXPECTED = (
    "No mobile data from existing project access, direct responsibility, calendar titles or bookings alone",
    "Only a matching task, package, order, site, user and branch-bound allocation can grant access",
    "Concurrent retries return the same revision of one explicit assignment",
    "Different requests for one revision cannot both succeed",
    "Two minimal personal orders and no foreign, calendar, customer or staff details",
    "The opaque cursor must still belong to a released assignment",
    "Index and detail expose only the approved fields and the current project revision",
    "Exact assigned customer and object labels use only the separately versioned online detail",
    "Exact assigned customer and object labels use only the separately versioned online detail",
    "Customer and property renames return their exact names and revisions without changing the existing v1 detail",
    "Unknown assignment cannot be used to enumerate labels",
    "Each independently required mobile or CRM permission denies labels without a response payload",
    "Each independently required mobile or CRM permission denies labels without a response payload",
    "Each independently required mobile or CRM permission denies labels without a response payload",
    "Each independently required mobile or CRM permission denies labels without a response payload",
    "Each independently required mobile or CRM permission denies labels without a response payload",
    "Each independently required mobile or CRM permission denies labels without a response payload",
    "Removed company grant exposes no labels",
    "Each right, membership and company is independently rechecked on reads and retries",
    "A named team member can see the booked task but a later joiner cannot acquire it from the roster",
    "No roster inheritance in the index",
    "Foreign personal account cannot read labels of a team assignment",
    "Current personal unavailability hides only the overlapping booking",
    "Absent team member sees only other bookings",
    "The effective absence revision, not the historical interval, applies",
    "Runtime row scope includes branch, person, revision and account",
    "Runtime cannot inspect audit fields, alter or delete mobile assignments",
    "Runtime cannot inspect audit fields, alter or delete mobile assignments",
    "Runtime cannot inspect audit fields, alter or delete mobile assignments",
    "Runtime cannot inspect audit fields, alter or delete mobile assignments",
    "Runtime cannot inspect audit fields, alter or delete mobile assignments",
    "RLS rejects an invalid self append without changing the ledger",
    "RLS rejects an invalid assign append without changing the ledger",
    "RLS rejects an invalid withdraw append without changing the ledger",
    "Withdrawing a booking is itself replay safe",
    "No replay or obsolete head reopens the withdrawn order, both revisions remain",
    "A withdrawn team assignment disappears immediately",
    "A second dispatcher cannot reuse another receipt or assign a booking led outside the branch",
    "A waiting mobile read observes the committed staff transfer",
    "Staff transfer invalidates all prior assignments in the index",
    "Changed personal revision and branch/team context invalidate label detail",
    "Team re-entry cannot resurrect an old assignment",
    "The same account in another valid branch sees no old orders",
    "No cross-branch assignments",
    "A return to the former branch still requires a new assignment",
    "A later booking revision immediately invalidates the previous grant",
    "Changed booking revision exposes no old labels",
    "A moved booking requires a new allocation link",
    "Only the explicitly relinked booking revision is released",
    "Cancellation removes the order without modifying the assignment history",
    "Archived CRM properties disappear without a project edit",
    "Archived property reveals no labels",
    "Both the plan and the current CRM status must allow the site",
    "Restored active property is observed with its exact current revision",
    "A new project revision cannot inherit the prior release",
    "Stale project revision and newly restricted site expose no labels",
    "An assigned person loses access when the project changes, including task transfers",
    "Withdrawal after deactivation persists across a new personnel link",
    "Only the newly linked first project",
    "The first page ends at the last visible assignment",
    "All 28 distinct assignments across customers appear once, with no project navigation",
    "The selected booking resolves only its own project",
    "A different assigned customer and site return only their own exact labels",
    "Inactive or restricted second-customer site exposes no labels",
    "Skipping a full batch of archived sites preserves the other customer",
    "The current active site is checked again",
    "A changed project and restricted site cannot supply a cursor or detail",
    "Gap first page must count only visible assignments",
    "Gap suffix must remain reachable without duplicates",
    "A real expired synthetic appointment cannot be selected as detail or cursor",
    "Withdrawal of a deterministic boundary assignment during lookup",
    "Held label lookup sees actual withdrawal after discovery and emits no labels",
    "Final combined check must remove the withdrawn hit and refill the page",
    "Gap first page must count only visible assignments",
    "Gap suffix must remain reachable without duplicates",
    "Second real personal account sees only its explicit booking",
    "Separate real personal sessions obtain only their own assigned customer and site labels",
    "Archived customer exposes no assigned labels",
    "Restored active customer is observed with its exact new revision",
    "Label request waiting on actual personnel lock rejects suspended account",
    "Revoked session exposes no labels",
    "Four explicit withdrawals are durable without overwriting earlier releases",
)

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--pg-bin', type=Path, required=True)
    parser.add_argument('--pg-share', type=Path, required=True)
    args = parser.parse_args()
    pg = args.pg_bin.resolve(strict=True)
    # This entire disposable fixture is private even when a test raises.
    os.umask(0o077)
    phase = 'setup'
    seen = []
    try:
        with tempfile.TemporaryDirectory(prefix='craftos-assigned-labels-425-') as name:
            work = Path(name)
            with (work / 'fixture.log').open('x') as raw, contextlib.redirect_stdout(raw), contextlib.redirect_stderr(raw):
                state = work / 'state'
                state.mkdir(mode=0o700)
                admin = secrets.token_hex(32)
                pwd = work / 'postgres.pwd'
                write_private(pwd, admin + '\n')
                pgport, hostport = free_port(), free_port()
                if pgport == hostport:
                    raise RuntimeError('Distinct private loopback ports required')
                pglog = work / 'postgres.log'
                pgenv = {k: os.environ[k] for k in ('PATH', 'HOME', 'LC_ALL') if k in os.environ}
                pgenv['PGCONNECT_TIMEOUT'] = '5'
                phase = 'initdb'
                run([pg/'initdb', '-U', 'postgres', '-D', work/'data', '-L', args.pg_share.resolve(strict=True),
                     '--no-locale', '-E', 'UTF8', '--auth-local=reject', '--auth-host=scram-sha-256',
                     '--pwfile=' + str(pwd)], env=pgenv)
                phase = 'postgres'
                with postgres_cluster(pg, work/'data', pgport, pglog, pgenv, admin):
                    def sql_db(statement, db='craftos'):
                        # Bootstrap stays on stdin, not command-line arguments.
                        return run([pg/'psql', '-h', '127.0.0.1', '-p', str(pgport), '-U', 'postgres',
                                    '-d', db, '-X', '-q', '-w', '-v', 'ON_ERROR_STOP=1', '-At', '-f', '-'],
                                   env=pgenv | {'PGPASSWORD': admin}, data=statement)

                    def sql(statement, role='postgres', *, allow_error=False):
                        if role not in ('postgres', 'craftos_host_runtime'):
                            raise ValueError('Unexpected synthetic fixture role')
                        password = admin if role == 'postgres' else (state/'host-runtime.conn').read_text().split('Password=')[1].strip()
                        # Exact host_smoke flags/output semantics for the existing RLS tests.
                        return run([pg/'psql', '-X', '-w', '-h', '127.0.0.1', '-p', str(pgport), '-d', 'craftos',
                                    '-U', role, '-v', 'ON_ERROR_STOP=1', '-Atc', statement],
                                   env=pgenv | {'PGPASSWORD': password}, check=not allow_error)

                    phase = 'migration'
                    sql_db('CREATE DATABASE craftos', 'postgres')
                    sql_db('BEGIN;\n' + provision_sql(state, pgport) + '\nCOMMIT;')
                    issue(state/'accounts')
                    env = {k: os.environ[k] for k in ('PATH', 'HOME', 'DOTNET_ROOT', 'DOTNET_CLI_HOME') if k in os.environ}
                    env['DOTNET_CLI_TELEMETRY_OPTOUT'] = '1'
                    migrator = ROOT / 'src/Host/Migrator/bin/Release/net10.0/CraftOS.Host.Migrator.dll'
                    host = ROOT / 'src/Host/Web/bin/Release/net10.0/CraftOS.Host.dll'
                    if not migrator.is_file() or not host.is_file():
                        raise RuntimeError('Built Release artifacts required')
                    run(['dotnet', migrator], env=env | {'CRAFTOS_DB_MIGRATION_FILE': str(state/'host-migration.conn')})
                    sql_db('BEGIN;\n' + provision_sql(state, pgport) + '\nCOMMIT;')
                    settings = env | {'CRAFTOS_DB_RUNTIME_FILE': str(state/'host-runtime.conn'),
                                      'ASPNETCORE_ENVIRONMENT': 'Development', 'DOTNET_ENVIRONMENT': 'Development',
                                      'CRAFTOS_DEV_ACCOUNTS': str(state/'accounts/accounts.json'),
                                      'CRAFTOS_DEMO_CREDIT': 'synthetic-v1'}
                    base = f'http://127.0.0.1:{hostport}'
                    hostlog = work/'host.log'
                    phase = 'host'
                    with hostlog.open('x') as output:
                        proc = subprocess.Popen(['dotnet', str(host), '--urls', base], cwd=work, env=settings,
                                                stdout=output, stderr=subprocess.STDOUT, start_new_session=True)
                        try:
                            deadline = time.monotonic() + 30
                            while time.monotonic() < deadline and proc.poll() is None:
                                try:
                                    if get(base + '/health/ready') == (200, b'Healthy') and proc.poll() is None:
                                        break
                                except OSError:
                                    pass
                                time.sleep(.15)
                            else:
                                raise RuntimeError('Synthetic loopback HTTP readiness failed')
                            phase = 'fixture'
                            def check(condition, label):
                                # No raw assertion labels, data or exceptions reach the CI log.
                                if not condition:
                                    raise RuntimeError('Fixture assertion failed')
                                if len(seen) >= len(EXPECTED) or label != EXPECTED[len(seen)]:
                                    raise RuntimeError('Unexpected fixture proof sequence')
                                seen.append(label)
                            @contextlib.contextmanager
                            def hold_writes(key, *, project=False):
                                # Exact existing host_smoke two-component key, either
                                # personnel or project-plan lock only. No data writes.
                                if not re.fullmatch(r'[a-f0-9]{32}/[a-f0-9]{32}', key):
                                    raise ValueError('Expected one exact synthetic lock key')
                                namespace = 'craftos.project_plan' if project else 'craftos.personnel'
                                statement = f"SELECT 1 FROM pg_advisory_xact_lock(hashtext('{namespace}'), hashtext('{key}'));"
                                command = [str(pg/'psql'), '-X', '-w', '-qAt', '-h', '127.0.0.1',
                                           '-p', str(pgport), '-d', 'craftos', '-U', 'postgres',
                                           '-v', 'ON_ERROR_STOP=1']
                                holder = subprocess.Popen(command, env=pgenv | {'PGPASSWORD': admin},
                                                          stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                                          stderr=raw, start_new_session=True)
                                try:
                                    assert holder.stdin is not None and holder.stdout is not None
                                    query = "BEGIN; SET LOCAL lock_timeout = '3s'; " + statement + "\n"
                                    holder.stdin.write(query.encode('ascii'))
                                    holder.stdin.flush()
                                    # Bounded exact readiness, no sleep or raw output.
                                    deadline = time.monotonic() + 4
                                    received = b''
                                    with selectors.DefaultSelector() as selector:
                                        selector.register(holder.stdout, selectors.EVENT_READ)
                                        while b'\n' not in received:
                                            remaining = deadline - time.monotonic()
                                            if remaining <= 0 or not selector.select(remaining):
                                                raise RuntimeError('Lock holder readiness timeout')
                                            chunk = os.read(holder.stdout.fileno(), 64)
                                            if not chunk or len(received) + len(chunk) > 64:
                                                raise RuntimeError('Lock holder readiness invalid')
                                            received += chunk
                                    if received != b'1\n' or holder.poll() is not None:
                                        raise RuntimeError('Exact synthetic lock was not held')
                                    yield
                                finally:
                                    close_failed = False
                                    try:
                                        holder.stdin.close()
                                    except OSError:
                                        close_failed = True
                                    try:
                                        status = holder.wait(timeout=5)
                                    except subprocess.TimeoutExpired:
                                        # Never claim cleanup after a stuck holder; bound
                                        # both signal waits and fail the whole proof.
                                        with contextlib.suppress(ProcessLookupError):
                                            os.killpg(holder.pid, signal.SIGTERM)
                                        try:
                                            holder.wait(timeout=3)
                                        except subprocess.TimeoutExpired:
                                            with contextlib.suppress(ProcessLookupError):
                                                os.killpg(holder.pid, signal.SIGKILL)
                                            holder.wait(timeout=3)
                                        raise RuntimeError('Lock holder needed forced cleanup')
                                    finally:
                                        holder.stdout.close()
                                    if close_failed or status != 0:
                                        raise RuntimeError('Lock holder did not exit cleanly')
                            private = verify_mobile_orders(base, state/'accounts', sql, check, hold_writes)
                            phase = 'counts'
                            if tuple(seen) != EXPECTED or len(seen) != 82:
                                raise RuntimeError('Incomplete original or online label proof')
                            if sql('SELECT count(*) FROM scheduling.mobile_order_assignment WHERE withdrawn').stdout.strip() != '4':
                                raise RuntimeError('Unexpected total withdrawal cardinality')
                            if get(base + '/health/ready') != (200, b'Healthy') or proc.poll() is not None:
                                raise RuntimeError('Post-fixture readiness required')
                        finally:
                            if proc.poll() is None:
                                with contextlib.suppress(ProcessLookupError):
                                    os.killpg(proc.pid, signal.SIGTERM)
                                try:
                                    proc.wait(timeout=8)
                                except subprocess.TimeoutExpired:
                                    with contextlib.suppress(ProcessLookupError):
                                        os.killpg(proc.pid, signal.SIGKILL)
                                    proc.wait(timeout=8)
                    phase = 'cleanup'
                # postgres_cluster requires its owned postmaster stopped.
                phase = 'log-check'
                raw.flush()
                values = list(private) + [admin] + [(state/'accounts'/user).read_text().strip()
                                                  for user in ('a', 'b')]
                values += [(state/filename).read_text().split('Password=')[1].strip()
                           for filename in ('host-runtime.conn', 'host-migration.conn')]
                if not values or any(not isinstance(value, str) or not value for value in values):
                    raise RuntimeError('Missing private leak-check values')
                values += ['Test Mobilbau', 'Werkstatt B', 'Werkstatt C', 'Halle 01', 'Halle 02', 'Halle B', 'Halle C']
                for log in (hostlog, pglog, work/'fixture.log'):
                    content = log.read_text()
                    if any(value in content for value in values):
                        raise RuntimeError('Private value appeared in test log')
                phase = 'cleanup'
            # TemporaryDirectory must remove all fixture logs, credentials and data.
        if work.exists():
            raise RuntimeError('Temporary fixture was not removed')
    except Exception:
        print(f'HTTP/PG assigned-label proof failed (phase={phase}, proofs={len(seen)}); all details kept private', flush=True)
        return 1
    print('Actual local Development Kestrel HTTP + PostgreSQL 18.7: original assigned-order assertions 56/56; new label assertions 26/26', flush=True)
    print('Exact old v1 shape, distinct assigned accounts and customers, label revisions and denied/held contexts proved; four durable withdrawals', flush=True)
    print('Post-fixture Host ready; no private values in logs; owned Host and PostgreSQL stopped; private fixture removed', flush=True)
    return 0


if __name__ == '__main__':
    sys.exit(main())

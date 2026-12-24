#!/usr/bin/env python3
"""One-run synthetic HTTP/PG proof of lock-ordered permission withdrawal. No device or HTTPS claim."""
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
from mobile_attendance_claim_smoke import verify_mobile_attendance

# Actual fixture assertions, in execution order. Dynamic duplicate-header
# result is limited to two fixed accepted labels; all other labels are exact.
EXPECTED = (
    "Strict bounded JSON rejects duplicates, unknown case, excessive bodies and unsupported media",
    "Exact JSON media type rejects alternate or ambiguous parameter/header values",
    "Exact JSON media type rejects alternate or ambiguous parameter/header values",
    "Exact JSON media type rejects alternate or ambiguous parameter/header values",
    "Exact JSON media type rejects alternate or ambiguous parameter/header values",
    "Exact JSON media type rejects alternate or ambiguous parameter/header values",
    "Exact JSON media type rejects alternate or ambiguous parameter/header values",
    "Exact JSON media type rejects alternate or ambiguous parameter/header values",
    "duplicate-wire",
    "One terminal conflict after concurrent lost responses",
    "One valid quoted UTF-8 charset accepts exact JSON and returns the original receipt",
    "Initial overlapping mobile operation yields a stable terminal conflict, not a timesheet",
    "Real approved correction removes the overlap",
    "Terminal mobile X cannot become a web or mobile booking after correction",
    "A different current person has no access to or effect from the original claim",
    "One applied timesheet after concurrent lost responses",
    "Only explicit new operation Y applies exactly once",
    "Mobile replay and existing matched own web replay confirm the same original time without duplicate",
    "A direct-web collision does not disclose or manufacture a mobile receipt",
    "Exactly three own sheets: original corrected, applied new Y and direct web; no mobile conflict duplicates",
    "Synthetic ordinary expiry is not a revocation",
    "Same-key fresh online grant delivers eligible original capture after ordinary login expiry",
    "Ordinary expiry does not change original applied receipt or operation digest",
    "Current second grant can create its own receipt",
    "Explicit capture-session revoke blocks first delivery and receipt replay despite same-key new grant",
    "Two distinct current operations serialize: one new time, one terminal conflict",
    "Current workplace change and transfer back cannot revive old pending or applied receipt access",
    "Retired device cannot first-deliver or recover an old receipt",
    "Exactly four original applied receipts and two terminal claims; denied operations never create receipts",
    "Fresh synthetic device grants have original revision one",
    "Fresh synthetic device grants have original revision one",
    "Fresh synthetic device grants have original revision one",
    "Two independent permitted personal accounts and three distinct fresh device histories",
    "Exact canonical adjacent nonzero 100ns UTC intervals",
    "First own 100ns mobile operation applies with exact account/device binding",
    "Same person second device cannot adopt or disclose the first device receipt",
    "Second account has no foreign own-time rows",
    "Second device applies exactly adjacent 100ns interval without overlap",
    "Same operation UUID across two permitted employees creates independent receipts",
    "Exact own replay from each independent device returns only its original receipt",
    "Actual own HTTP readback preserves the exact single 100ns work tick",
    "Actual own HTTP readback preserves the exact single 100ns work tick",
    "Actual own HTTP readback preserves the exact single 100ns work tick",
    "Exactly three independently bound persisted receipts and zero claims for these two operation IDs",
    "Fresh expiry-wait device has an original grant",
    "Actual signed delivery is waiting on its own person lock before any receipt or time write",
    "Original personal session actually expires while the signed delivery remains blocked",
    "Post-wait 401 leaves no receipt, conflict claim or timesheet for the operation",
    "Fresh personal login retains exact scope without reusing the expired session",
    "Same existing device and key receive a fresh second grant",
    "Renewal changes only transport authorization; the original capture digest remains immutable",
    "Original capture applies exactly once after fresh authorization and replays the same actual receipt",
    "Fresh role-ordering device has an original grant",
    "Authorized signed delivery actually waits on its own person lock without effects",
    "Owner withdrawal is actually blocked on the same tenant tuple while delivery holds authority",
    "Already authorized delivery serializes first and the real owner withdrawal commits afterward",
    "After withdrawal the original receipt is retained but replay and new pending delivery are denied",
    "Owner restores only the original synthetic direct permissions for reverse ordering",
    "Fresh role-ordering device has an original grant",
    "Owner withdrawal first is actually waiting on the exact tenant tuple",
    "Mobile shared tenant waiter is actually blocked by the earlier owner exclusive waiter",
    "Withdrawal first wins before delivery scope and commits no new receipt, claim or timesheet",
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
        with tempfile.TemporaryDirectory(prefix='craftos-scoped-ticks-328-') as name:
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
                    def sql(statement, db='craftos'):
                        return run([pg/'psql', '-h', '127.0.0.1', '-p', str(pgport), '-U', 'postgres',
                                    '-d', db, '-X', '-q', '-w', '-v', 'ON_ERROR_STOP=1', '-At', '-f', '-'],
                                   env=pgenv | {'PGPASSWORD': admin}, data=statement)
                    phase = 'migration'
                    sql('CREATE DATABASE craftos', 'postgres')
                    sql('BEGIN;\n' + provision_sql(state, pgport) + '\nCOMMIT;')
                    issue(state/'accounts')
                    env = {k: os.environ[k] for k in ('PATH', 'HOME', 'DOTNET_ROOT', 'DOTNET_CLI_HOME') if k in os.environ}
                    env['DOTNET_CLI_TELEMETRY_OPTOUT'] = '1'
                    migrator = ROOT / 'src/Host/Migrator/bin/Release/net10.0/CraftOS.Host.Migrator.dll'
                    host = ROOT / 'src/Host/Web/bin/Release/net10.0/CraftOS.Host.dll'
                    if not migrator.is_file() or not host.is_file():
                        raise RuntimeError('Built Release artifacts required')
                    run(['dotnet', migrator], env=env | {'CRAFTOS_DB_MIGRATION_FILE': str(state/'host-migration.conn')})
                    sql('BEGIN;\n' + provision_sql(state, pgport) + '\nCOMMIT;')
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
                                if label in ('Duplicate wire Content-Type rejected by actual Host (HTTP 400)',
                                             'Duplicate wire Content-Type rejected by actual Host (HTTP 415)'):
                                    label = 'duplicate-wire'
                                if len(seen) >= len(EXPECTED) or label != EXPECTED[len(seen)]:
                                    raise RuntimeError('Unexpected fixture proof sequence')
                                seen.append(label)
                            @contextlib.contextmanager
                            def hold_writes(key=None, *, tenant=None):
                                # Exact existing host_smoke lock-only statements,
                                # either one person advisory key or one tenant row.
                                if tenant is not None:
                                    if key is not None or not re.fullmatch(
                                            r'[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}', tenant):
                                        raise ValueError('Expected one exact synthetic tenant UUID')
                                    statement = f"SELECT count(*) FROM (SELECT id FROM tenancy.tenant WHERE id='{tenant}' FOR UPDATE) rows;"
                                else:
                                    if key is None or not re.fullmatch(r'[a-f0-9]{32}/[a-f0-9]{32}/[a-f0-9]{32}', key):
                                        raise ValueError('Expected one synthetic person lock key')
                                    statement = ("SELECT 1 FROM pg_advisory_xact_lock(hashtext('craftos.time_tracking'), "
                                                 f"hashtext('{key}'));")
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
                            private = verify_mobile_attendance(base, state/'accounts', sql, check, hold_writes)
                            phase = 'counts'
                            if tuple(seen) != EXPECTED or len(seen) != 62:
                                raise RuntimeError('Incomplete original or scoped tick proof')
                            if sql('SELECT count(*), count(timesheet_id), count(*) FILTER (WHERE timesheet_id IS NULL) '
                                   'FROM time_tracking.mobile_attendance_receipt').stdout.strip() != '11|9|2':
                                raise RuntimeError('Unexpected total receipt cardinality')
                            if sql('SELECT count(*) FROM time_tracking.mobile_attendance_conflict_claim').stdout.strip() != '2':
                                raise RuntimeError('Unexpected total claim cardinality')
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
                for log in (hostlog, pglog, work/'fixture.log'):
                    content = log.read_text()
                    if any(value in content for value in values):
                        raise RuntimeError('Private value appeared in test log')
                phase = 'cleanup'
            # TemporaryDirectory must remove all fixture logs, credentials and data.
        if work.exists():
            raise RuntimeError('Temporary fixture was not removed')
    except Exception:
        print(f'HTTP/PG role-ordering proof failed (phase={phase}, proofs={len(seen)}); all details kept private', flush=True)
        return 1
    print('Actual local Development Kestrel HTTP + PostgreSQL 18.7: original assertions 29/29; scoped ticks assertions 15/15; expiry-after-wait assertions 8/8; permission-ordering assertions 10/10', flush=True)
    print('Persisted receipts 11 (9 applied, 2 terminal); claims 2; both actual permission-withdrawal serial orderings proved', flush=True)
    print('Post-fixture Host ready; no private values in logs; owned Host and PostgreSQL stopped; private fixture removed', flush=True)
    return 0


if __name__ == '__main__':
    sys.exit(main())

"""Interrupt a synthetic receipt before ACK, then restore and dispatch on a second disposable database."""
import contextlib
import os
import signal
import subprocess
import time
from concurrent.futures import ThreadPoolExecutor
from http.client import RemoteDisconnected
from urllib.error import URLError
from uuid import UUID, uuid4

from host_smoke import browser_process, free_ports, get
from tenancy_smoke import client


def verify_period_restore(command, db, archive, work, app, runtime, accounts, scope, require, *,
                          verify_cutoff, crm_number_scope=None, assembly_number_scope=None):
    # Reuse the disposable cluster's roles. Never write to the source database.
    def psql(name):
        return [*db, 'psql', '-X', '-qAt', '-w', '-v', 'ON_ERROR_STOP=1', '-U', 'postgres', '-d', name]

    def query(name, statement):
        return command([*psql(name), '-c', statement]).decode().strip()

    @contextlib.contextmanager
    def restored(data):
        name = 'period_test_' + uuid4().hex
        query('postgres', 'CREATE DATABASE ' + name)
        try:
            query(name, f'REVOKE ALL ON DATABASE {name} FROM PUBLIC; REVOKE ALL ON SCHEMA public FROM PUBLIC; '
                        f'GRANT CONNECT ON DATABASE {name} TO craftos_host_runtime')
            command([*db, 'pg_restore', '-w', '-U', 'postgres', '-d', name, '-1', '--exit-on-error'], data=data)
            connection = runtime.read_text()
            if connection.count('Database=craftos;') != 1:
                raise RuntimeError('Expected the disposable runtime connection')
            secret = work / (name + '.conn')
            with os.fdopen(os.open(secret, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600), 'w') as stream:
                stream.write(connection.replace('Database=craftos;', f'Database={name};'))
            env = {k: os.environ[k] for k in ('PATH', 'HOME', 'DOTNET_ROOT', 'DOTNET_CLI_HOME') if k in os.environ}
            env.update(CRAFTOS_DB_RUNTIME_FILE=str(secret), CRAFTOS_DEV_ACCOUNTS=str(accounts / 'accounts.json'),
                       DOTNET_ENVIRONMENT='Development', ASPNETCORE_ENVIRONMENT='Development')
            base = 'http://127.0.0.1:' + str(free_ports(1)[0])
            with browser_process(['dotnet', str(app / 'CraftOS.Host.dll'), '--urls', base], cwd=work, env=env,
                                 stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, interrupt=signal.SIGTERM) as host:
                deadline = time.monotonic() + 30
                readiness = 'no-response'
                while time.monotonic() < deadline and host.poll() is None:
                    try:
                        status, body = get(base + '/health/ready')
                        readiness = 'unhealthy' if status == 503 else 'unexpected-response'
                        if (status, body) == (200, b'Healthy'):
                            break
                    except OSError:
                        pass
                    time.sleep(.15)
                else:
                    process = 'running' if host.poll() is None else 'exited'
                    if assembly_number_scope is not None:
                        from restore_diagnostics import assembly_restore_diagnostic
                        def diagnostic_query(database, statement):
                            return command([*psql(database), '-c', statement], timeout=3).decode().strip()

                        print('Restore readiness diagnostic:',
                              assembly_restore_diagnostic(diagnostic_query, 'craftos', name))
                    raise RuntimeError(f'Restored receipt host did not become ready (process={process}, probe={readiness})')
                yield name, host, client(base, accounts), base
        finally:
            query('postgres', 'DROP DATABASE ' + name)

    # Full backup must retain exact internal device receipts and terminal claim
    # bindings without granting them to business exports. Reuse these existing
    # isolated restore databases; no additional restore or credential access.
    mobile_tables = ('time_tracking.mobile_attendance_receipt', 'time_tracking.mobile_attendance_conflict_claim')
    def mobile_content(name):
        return tuple(query(name, f"SELECT count(*), coalesce(encode(sha256(convert_to(string_agg(to_jsonb(r)::text, '' ORDER BY "
                                 f"r.tenant_id,r.company_id,r.employee_id,r.operation_id),'UTF8')),'hex'),'') FROM {table} r")
                     for table in mobile_tables)
    # Verify the complete immutable metadata sets, not just row counts or
    # the receiver ACK inserted after restore. The exact catalog contract
    # is also checked by the restored Host readiness above.
    transfer_tables = ('time_tracking.period_transfer_seal_pin', 'time_tracking.period_transfer_approval_pin',
                       'time_tracking.period_transfer_receipt_pin')
    def transfer_content(name):
        return tuple(query(name, f"SELECT count(*), coalesce(encode(sha256(convert_to(string_agg(to_jsonb(r)::text, '' ORDER BY "
                                 f"r.tenant_id,r.company_id,r.period_id,r.recipient),'UTF8')),'hex'),'') FROM {table} r")
                     for table in transfer_tables)
    # The proof/intent journals are deliberately empty in the actual Host
    # fixture (there is no runtime writer). The private PG fixture separately
    # restores populated synthetic structural rows. Compare all seven tables
    # here, including exact actual generation and workplace contents.
    private_tables = ('identity.personal_session_generation', 'identity.period_transfer_vote_proof',
                      'personnel.transfer_workplace_head', 'time_tracking.period_transfer_id',
                      'time_tracking.period_transfer_request', 'time_tracking.period_transfer_vote',
                      'time_tracking.period_transfer_recheck_intent')

    def private_content(name):
        return tuple(query(name, f"""SELECT count(*), coalesce(encode(sha256(convert_to(
            string_agg(to_jsonb(r)::text, '' ORDER BY to_jsonb(r)::text COLLATE "C"),'UTF8')),'hex'),'')
            FROM {table} r""") for table in private_tables)

    def verify_private(name):
        require(private_content(name) == private_source, 'Full restore preserves exact seven private transfer foundation tables')
        for role, guard in (('craftos_identity_owner', 'identity.period_transfer_vote_proof_grants_ok()'),
                            ('craftos_personnel_owner', 'personnel.transfer_workplace_head_grants_ok()'),
                            ('craftos_time_tracking_owner', 'time_tracking.period_transfer_vote_journal_grants_ok()')):
            require(query(name, f'SET ROLE {role}; SELECT {guard}').splitlines()[-1] == 't',
                    'Restored exact owner-scoped transfer metadata contract remains intact')
        require(query(name, 'SET ROLE craftos_host_runtime; SELECT identity.permission_grants_ok()').splitlines()[-1] == 't',
                'Restored permission revision policy and runtime ACL remain intact')
        for guard in ('time_tracking.period_transfer_vote_journal_structure_ok()',
                      'time_tracking.period_transfer_vote_journal_grants_ok()',
                      'identity.period_transfer_vote_proof_grants_ok()'):
            require(query(name, f'SET ROLE craftos_host_runtime; SELECT {guard}').splitlines()[-1] == 't',
                    'Restored exact runtime-callable transfer metadata check remains intact')
        for table in ('identity.period_transfer_vote_proof', 'time_tracking.period_transfer_id',
                      'time_tracking.period_transfer_request', 'time_tracking.period_transfer_vote',
                      'time_tracking.period_transfer_recheck_intent'):
            require(query(name, f"""SET ROLE craftos_host_runtime;
                SELECT NOT has_table_privilege(current_user, '{table}',
                    'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                    AND NOT has_any_column_privilege(current_user, '{table}', 'SELECT,INSERT,UPDATE,REFERENCES')""").splitlines()[-1] == 't',
                    'Restored runtime retains no private journal or proof table/column access')
        require(query(name, "SELECT to_regclass('personnel.transfer_workplace_source_contract') IS NULL") == 't',
                'Restored source excludes temporary workplace contract table')

    private_source = private_content('craftos')
    require(int(private_source[0].split('|')[0]) > 0 and int(private_source[2].split('|')[0]) > 0
            and all(int(private_source[index].split('|')[0]) == 0 for index in (1, 3, 4, 5, 6)),
            'Actual personal generation and workplace mirror are populated; proof journal remains inert')

    transfer_source = transfer_content('craftos')
    require(all(int(value.split('|')[0]) > 0 for value in transfer_source), 'All three transfer metadata sets have actual fixtures')
    from dispatch_preview_smoke import restored_heads
    heads = restored_heads(query, 'craftos')
    require(heads.endswith('\nt'), 'Original mobile history exposes exactly its latest selected head')
    mobile_source = mobile_content('craftos')
    require(all(int(item.split('|')[0]) > 0 for item in mobile_source), 'Original backup contains applied and conflict mobile evidence')

    assembly_tables = ('catalog.assembly_number_edition', 'catalog.assembly_number_floor',
                       'catalog.assembly_number_claim', 'catalog.assembly_create_receipt')

    def assembly_content(name):
        return tuple(query(name, f"""SELECT count(*), coalesce(encode(sha256(convert_to(
            string_agg(to_jsonb(r)::text, '' ORDER BY to_jsonb(r)::text COLLATE "C"),'UTF8')),'hex'),'')
            FROM {table} r""") for table in assembly_tables)

    assembly_source = assembly_content('craftos') if assembly_number_scope is not None else None
    if assembly_source is not None:
        require(all(int(item.split('|')[0]) > 0 for item in assembly_source),
                'Original backup contains all four populated assembly number ledgers')

    prefix = scope + '/handoffs/'

    def send(call, recipient, item):
        return call('b', prefix + recipient + '/' + item['id'], method='POST', body={'version': item['version']})

    def check_existing(call):
        prior = []
        for recipient in ('payroll', 'projects'):
            items = call('b', prefix + recipient)['items']
            for row in items:
                if row['month'] != '2025-01':
                    continue
                actual = send(call, recipient, row)
                assert actual == {k: row[k] for k in ('id', 'version', 'receiptId', 'receivedAt')}
                prior.append(actual)
        assert len(prior) == 4
        return prior

    with restored(archive) as (name, host, call, _):
        verify_cutoff(call, query, name)
        require(restored_heads(query, name) == heads, 'Restored mobile history hash, protected head and runtime RLS')
        require(mobile_content(name) == mobile_source, 'Restored exact mobile receipts and claims match original source')
        require(transfer_content(name) == transfer_source, 'Restored exact transfer seal, approval and receipt metadata match original source')
        verify_private(name)
        require(query(name, 'SELECT time_tracking.period_transfer_metadata_grants_ok()') == 't',
                'Restored metadata catalog contract retains exact policies, constraints, indexes and grants')
        if crm_number_scope is not None:
            from crm_number_series_recovery import verify_crm_number_restore
            verify_crm_number_restore(call, query, name, crm_number_scope, require)
        if assembly_number_scope is not None:
            require(assembly_content(name) == assembly_source,
                    'Restored exact assembly editions, floors, claims and private receipts match source')
            require(query(name, 'SELECT catalog.assembly_number_ledger_ok()') == 't',
                    'Restored assembly ledger semantic readiness exact')
            from types import SimpleNamespace
            from assembly_number_ledger_smoke import verify_restored_ledger

            def restored_runtime(statement, role='postgres', *, allow_error=False):
                assert role == 'craftos_host_runtime' and not allow_error
                return SimpleNamespace(returncode=0, stdout=query(name, 'SET ROLE craftos_host_runtime; ' + statement))

            verify_restored_ledger(restored_runtime)
            endpoint, request, exact_reply = assembly_number_scope
            require(call('a', endpoint, method='POST', body=request) == exact_reply,
                    'Restored exact original assembly receipt survives later allocations and replays unchanged')
            require(assembly_content(name) == assembly_source and assembly_content('craftos') == assembly_source,
                    'Restored assembly replay changes neither restored nor original protected ledger')
        previous = check_existing(call)
        item, = (r for r in call('b', prefix + 'payroll')['items'] if r['month'] == '2025-02')
        assert item['receiptId'] is None
        key = str(UUID(item['id']))
        receipt = f"SELECT receipt_id FROM payroll.period_receipt WHERE period_id='{key}'"
        project = f"SELECT receipt_id FROM projects.period_receipt WHERE period_id='{key}'"
        with subprocess.Popen(psql(name), stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True) as lock:
            try:
                lock.stdin.write('BEGIN; LOCK TABLE time_tracking.period_ack IN SHARE MODE; SELECT 1;\n')
                lock.stdin.flush()
                if lock.stdout.readline().strip() != '1':
                    raise RuntimeError('Could not hold the acknowledgement lock')
                with ThreadPoolExecutor(2) as pool:
                    pending = [pool.submit(send, call, recipient, item) for recipient in ('payroll', 'projects')]
                    deadline = time.monotonic() + 4
                    while time.monotonic() < deadline and not any(f.done() for f in pending):
                        state = query(name, f"""SELECT ({receipt}), ({project}),
                            (SELECT count(*) FROM time_tracking.period_ack WHERE period_id='{key}'),
                            (SELECT count(*) FROM pg_locks WHERE relation='time_tracking.period_ack'::regclass
                             AND mode='RowExclusiveLock' AND NOT granted)""")
                        if state.endswith('|0|2'):
                            original, counterpart = (str(UUID(value)) for value in state.split('|')[:2])
                            assert original != counterpart
                            break
                        time.sleep(.04)
                    else:
                        raise RuntimeError('Expected both committed receipts with blocked acknowledgements')
                    host.kill()
                    host.wait(timeout=5)
                    for future in pending:
                        try:
                            future.result()
                        except (RemoteDisconnected, URLError, ConnectionError):
                            pass
                        else:
                            raise RuntimeError('An interrupted receipt unexpectedly succeeded')
            finally:
                lock.stdin.close()
        interrupted = command([*db, 'pg_dump', '-Fc', '-w', '-U', 'postgres', '-d', name])

    with restored(interrupted) as (name, _, call, base):
        require(mobile_content(name) == mobile_source, 'Second restore preserves the original mobile receipt and terminal claim bindings')
        verify_private(name)
        require(check_existing(call) == previous, 'The four earlier authenticated receipts survive both restores')
        deadline = time.monotonic() + 35
        for recipient, expected in (('payroll', original), ('projects', counterpart)):
            while True:
                row, = (r for r in call('b', prefix + recipient)['items'] if r['id'] == key)
                assert row['receiptId'] is None
                if not row['retryAfter']:
                    break
                if time.monotonic() > deadline:
                    raise RuntimeError('The database lease did not expire after restore')
                time.sleep(.5)
            renewed = send(call, recipient, item)
            assert renewed == send(call, recipient, item) and renewed['receiptId'] == expected
        count = query(name, f"""SELECT ({receipt}), ({project}),
            (SELECT sum(work) FROM payroll.period_receipt WHERE period_id='{key}'),
            (SELECT count(*) FROM time_tracking.period_attempt WHERE period_id='{key}'),
            (SELECT count(*) FROM time_tracking.period_ack WHERE period_id='{key}'),
            (SELECT count(*) FROM time_tracking.period_transfer_receipt_pin pin JOIN time_tracking.period_ack a
                USING (tenant_id,company_id,period_id,recipient,receipt_id) WHERE pin.period_id='{key}')""")
        require(count == original + '|' + counterpart + '|36000000000|4|2|2',
                'The restored attempts retain one payroll hour, both original receipts, two independent ACKs and exact metadata pins')
        verify_moved_branch(base, accounts, require)


def verify_moved_branch(base, accounts, require):
    # Exercise a separate synthetic tenant on the disposable restore. One destination
    # already holds the previous receipt. The other cannot skip its missing predecessor.
    from period_handoffs_smoke import PAY, PROJECT, uid
    from staffing_fixture import Staffing
    from time_periods_smoke import DECIDE, READ, REVIEW

    shop = Staffing(base, accounts, 'Monatsübergabe · Niederlassungswechsel')
    shop.crew()
    owner = next(a['membershipId'] for a in shop.call('a', shop.staff)['workplace']['accounts']
                 if a['membershipId'] != shop.member)
    person = shop.add('U-02', 'Test Werk', 'Montage', membershipId=owner, changeAccount=True)
    shop.allow(READ, REVIEW, DECIDE, PAY, *PROJECT)
    scope = shop.root + '/time-tracking/companies/' + shop.company
    period = scope + '/me/periods/2025-03'
    inbox = scope + '/handoffs/'

    def confirm(day):
        start, end = f'2025-03-{day}T08:00:00Z', f'2025-03-{day}T09:00:00Z'
        shop.post(scope + '/me/timesheets', {'requestId': uid(), 'start': start, 'end': end,
                  'intervals': [{'kind': 'Work', 'start': start, 'end': end}]}, 201)
        approved = shop.post(period, {'requestId': uid(), 'preview': shop.call('a', period)['preview']}, 201)
        shop.post(scope + '/periods/' + approved['id'] + '/decision',
                  {'requestId': uid(), 'approved': True}, 201, 'b')
        return approved

    def send(target, item, expected=200):
        return shop.post(inbox + target + '/' + item['id'], {'version': item['version']}, expected, 'b')

    first = confirm('04')
    earlier = send('payroll', first)
    for entry in (person, shop.lead):
        details = {k: entry[k] for k in ('name', 'job', 'active')}
        shop.post(shop.staff + '/' + entry['id'], {'revision': entry['revision'],
                  'details': details | {'branchId': shop.other, 'teamId': None}})
    next_period = confirm('05')
    for target in ('payroll', 'projects'):
        send(target, first, 404)
        item, = shop.call('b', inbox + target)['items']
        assert item['id'] == next_period['id'] and item['version'] == 2 and item['previousId'] is None
    send('projects', next_period, 409)
    current = send('payroll', next_period)
    require(current['receiptId'] != earlier['receiptId'] and send('payroll', next_period) == current and
            shop.call('b', inbox + 'projects')['items'][0]['receiptId'] is None,
            'A branch transfer conceals the old reference and blocks only the missing predecessor')

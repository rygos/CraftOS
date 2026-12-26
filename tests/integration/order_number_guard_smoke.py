"""Use only an isolated, disposable PostgreSQL database and synthetic development accounts."""
from concurrent.futures import ThreadPoolExecutor
from contextlib import contextmanager
from subprocess import PIPE, Popen
from time import monotonic, sleep
from uuid import UUID

from order_number_fixture import OrderFixture, uid


def verify_order_guards(sql, require, saved):
    tenant, company, actor = (str(UUID(saved[k])) for k in ('tenant', 'company', 'actor'))
    order = str(UUID(saved['final']['id']))
    customer = str(UUID(saved['final']['customerId']))
    binding = str(UUID(sql(f"SELECT id FROM tenancy.membership WHERE tenant_id='{tenant}' AND user_id='{actor}';")
                       .stdout.strip()))

    def runtime(statement, reject=False):
        return sql(statement, role='craftos_host_runtime', allow_error=reject)

    def scope(org=tenant, co=company, mode='edit', identity=actor, member=binding):
        return f"""BEGIN; SET LOCAL craftos.tenant_id='{org}'; SET LOCAL craftos.actor_id='{identity}';
            SET LOCAL craftos.membership_id='{member}'; SET LOCAL craftos.companies='{co}';
            SET LOCAL craftos.projects='{mode}';"""

    tables = ['order_series', 'customer_order', 'order_origin', 'number_assignment']
    counts = 'SELECT ' + ', '.join(f'(SELECT count(*) FROM projects.{name})' for name in tables) + ';'
    for settings in ('BEGIN;', scope(uid()), scope(co=uid()), scope(mode='register'), scope(identity=''), scope(member='')):
        assert runtime(settings + counts + ' ROLLBACK;').stdout.strip() == '0|0|0|0'
    require(all(int(value) > 0 for value in runtime(scope(mode='read') + counts + 'ROLLBACK;').stdout.strip().split('|')),
            'RLS on all four existing order tables requires the right tenant, actor, membership, company and activity')
    for name in tables:
        for command in (f'DELETE FROM projects.{name}', f'UPDATE projects.{name} SET tenant_id = tenant_id',
                        f'TRUNCATE projects.{name}'):
            denied = runtime(scope() + command + '; ROLLBACK;', True)
            assert denied.returncode != 0 and 'permission denied' in denied.stderr
    require(runtime("SELECT NOT has_function_privilege('projects.enforce_order_mode()', 'EXECUTE');")
            .stdout.strip() == 't', 'Runtime retains no update, deletion, truncation or direct trigger execution authority')

    def check_rejected(label, statement, expected):
        failure = runtime(statement + ' ROLLBACK;', True)
        require(failure.returncode != 0 and expected in failure.stderr, label)

    declaration = f"""INSERT INTO projects.order_series
        (tenant_id, company_id, revision, pattern, digits, first, actor_id, occurred_at, reason, mode)
        VALUES ('{tenant}', '{company}', 6, 'X-{{NR}}', 12, 1000000000000, '{actor}', now(), 'Test', 'manual');"""
    check_rejected('The runtime cannot append a revision without the settings context',
                   scope() + declaration, 'row-level security')
    check_rejected('Even an authorized settings context cannot roll the recorded floor backwards',
                   scope() + "SET LOCAL craftos.order_settings='allow';" + declaration.replace('1000000000000', '1'),
                   'check_violation')
    row = uid()
    insert = f"""INSERT INTO projects.customer_order VALUES ('{tenant}', '{row}', '{customer}', '{company}',
        'TEST-ROW', 'Test', '{actor}', now());"""
    check_rejected('Configured orders cannot commit without an assignment',
                   scope() + insert + 'SET CONSTRAINTS ALL IMMEDIATE;', 'check_violation')
    assign = f"""INSERT INTO projects.number_assignment(tenant_id,company_id,order_id,customer_id,sequence,
        series_revision,actor_id,request_id) VALUES ('{tenant}','{company}','{row}','{customer}',NULL,5,'{actor}',NULL);"""
    check_rejected('A forged automatic sequence under manual configuration is rejected',
                   scope() + insert + assign.replace('NULL,5', '1,5'), 'check_violation')
    check_rejected('A stale revision cannot be attached to a new order',
                   scope() + insert + assign.replace('NULL,5', 'NULL,2'), 'check_violation')
    link = f"""INSERT INTO projects.order_origin
        (tenant_id,order_id,company_id,customer_id,quote_id,revision,acceptance_id,release_id,variant_id,
        accepted_at,digest,currency,net,sequence)
        VALUES ('{tenant}','{order}','{company}','{customer}','{uid()}',1,'{uid()}','{uid()}','{uid()}',
        now(), repeat('A',64), 'EUR', '1.00', NULL);"""
    check_rejected('A manual origin cannot be attached to an automatic number',
                   scope() + link, 'check_violation')

    drift = {
        'different company key': """DROP INDEX projects.ux_company_order;
            CREATE UNIQUE INDEX ux_company_order ON projects.customer_order (tenant_id,company_id,customer_id,number)""",
        'partial retry key': """DROP INDEX projects.ux_assignment_retry;
            CREATE UNIQUE INDEX ux_assignment_retry ON projects.number_assignment
                (tenant_id,company_id,actor_id,request_id) WHERE request_id IS NOT NULL""",
        'absent serial index': 'DROP INDEX projects.ux_assignment_serial',
        'extra column permission': 'GRANT SELECT (mode) ON projects.order_series TO PUBLIC',
        'foreign table permission': 'GRANT SELECT ON projects.order_origin TO craftos_crm_owner',
        'altered company boundary': 'ALTER POLICY context ON projects.order_series USING (true)',
        'altered assignment predicate': 'ALTER POLICY authorized_append ON projects.number_assignment WITH CHECK (true)',
        'different origin recipient': 'ALTER POLICY details ON projects.order_origin TO PUBLIC',
        'executable trigger': 'GRANT EXECUTE ON FUNCTION projects.enforce_order_mode() TO craftos_host_runtime',
        'inactive trigger': 'ALTER TABLE projects.number_assignment DISABLE TRIGGER assignment_mode',
        'different trigger binding': """DROP TRIGGER series_floor ON projects.order_series;
            CREATE TRIGGER series_floor BEFORE INSERT ON projects.customer_order
                FOR EACH ROW EXECUTE FUNCTION projects.enforce_order_mode()""",
        'altered mode validation': """CREATE OR REPLACE FUNCTION projects.enforce_order_mode() RETURNS trigger
            LANGUAGE plpgsql SECURITY INVOKER SET search_path=pg_catalog AS $$ BEGIN RETURN NEW; END $$""",
    }
    for label, changes in drift.items():
        result = sql('BEGIN; SET LOCAL ROLE craftos_projects_owner; ' + changes +
                     '; RESET ROLE; SET LOCAL ROLE craftos_host_runtime; SELECT projects.order_documents_grants_ok(); ROLLBACK;')
        require(result.stdout.strip() == 'f', 'Readiness detects ' + label)
    require(runtime('SELECT projects.order_documents_grants_ok();').stdout.strip() == 't',
            'All isolated drift probes roll back without changing runtime permissions or test data')


@contextmanager
def hold_number_lock(lock_client, lock_env, query):
    with Popen(lock_client, env=lock_env, stdin=PIPE, stdout=PIPE, text=True) as locker:
        try:
            locker.stdin.write("BEGIN; SET LOCAL lock_timeout='3s'; " + query + '\n')
            locker.stdin.flush()
            assert locker.stdout.readline().strip() == '1'
            yield
        finally:
            locker.stdin.close()


def verify_order_contention(base, accounts, sql, require, recipient, lock_client, lock_env):
    t = OrderFixture(base, accounts, recipient)
    actor = str(UUID(t.call('a')['userId']))
    tenant, company = str(UUID(t.tenant)), str(UUID(t.north))
    customer = str(UUID(t.customer['id']))
    member = str(UUID(sql(f"SELECT id FROM tenancy.membership WHERE tenant_id='{tenant}' AND user_id='{actor}'")
                      .stdout.strip()))
    role = 'craftos_host_runtime'
    scope = f"""BEGIN; SET LOCAL craftos.tenant_id='{tenant}'; SET LOCAL craftos.actor_id='{actor}';
        SET LOCAL craftos.membership_id='{member}'; SET LOCAL craftos.companies='{company}';
        SET LOCAL craftos.projects='edit';"""
    sql(scope + f"""INSERT INTO projects.customer_order
        SELECT '{tenant}', gen_random_uuid(), '{customer}', '{company}', 'AU-' || lpad(n::text,6,'0'),
            'Altbestand', '{actor}', now()
        FROM generate_series(1,2001) n WHERE n <> 2000; COMMIT;""", role=role)
    require(t.series()['next'] == 2000 and t.series()['example'] == 'AU-002000',
            'The mixed default finds the first exact gap in two thousand carried-over manual numbers')
    t.post(t.orders, {'companyId': company, 'title': 'Übernahme', 'number': 'ALT.2008-07-002411'})
    for pattern, first in (('OST-{NR}', 2001), ('ALT.{JJJJ}-{MM}-{NR}', 2411),
                           ('ALT.(.*)-{NR}', 9999), ('ALT.{JJ}-{JJJJ}-{NR}', 9999)):
        result = sql(scope + f"""SET LOCAL craftos.order_settings='allow';
            INSERT INTO projects.order_series
                (tenant_id,company_id,revision,pattern,digits,first,actor_id,occurred_at,reason)
                VALUES ('{tenant}', '{company}', 1, '{pattern}', 6, {first}, '{actor}', now(), 'Altbestand');
            ROLLBACK;""", role=role, allow_error=True)
        assert result.returncode != 0 and 'check_violation' in result.stderr
    require(t.series()['revision'] == 0,
            'The database rejects unsafe first revisions from older clients for both old and proposed masks')
    draft = {'pattern': 'OST-{NR}', 'mode': 'automatic', 'digits': 4, 'first': 2030, 'revision': 0,
             'reason': 'Bestandsübernahme'}
    plan = t.preview(draft)
    require(plan['minimum'] == 2002 and t.configure(draft, plan)['next'] == 2030,
            'First opt-in carries forward the high-water mark, including numbers beyond the first gap')
    generic = {'title': 'Abnahme', 'companyId': company, 'requestId': uid()}
    t.post(t.orders, generic | {'companyId': uid(), 'number': 'BAD', 'requestId': None}, 403)
    for label, desired in (('BAD', 2030), ('OST-2029', 2029)):
        row = uid()
        result = sql(scope + f"""INSERT INTO projects.customer_order VALUES (
            '{tenant}', '{row}', '{customer}', '{company}', '{label}', 'Fehler', '{actor}', now());
            INSERT INTO projects.number_assignment (tenant_id,company_id,order_id,customer_id,sequence,
                series_revision,actor_id,request_id) VALUES
                ('{tenant}','{company}','{row}','{customer}',{desired},1,'{actor}','{uid()}'); ROLLBACK;""",
            role=role, allow_error=True)
        assert result.returncode != 0 and 'check_violation' in result.stderr
    fallback = sql(scope + f"""SET LOCAL craftos.order_settings='allow';
        INSERT INTO projects.order_series
            (tenant_id,company_id,revision,pattern,digits,first,actor_id,occurred_at,reason)
            VALUES ('{tenant}', '{company}', 2, 'OLD-{{NR}}', 6, 2030, '{actor}', now(), 'Test');
        ROLLBACK;""", role=role, allow_error=True)
    require(fallback.returncode != 0 and 'check_violation' in fallback.stderr and t.series()['next'] == 2030,
            'An older writer cannot revert explicit mode, forge a formatted number or issue below the active seed')

    def queued(fragment, expected):
        until = monotonic() + 3.5
        while monotonic() < until:
            pending = sql("SELECT count(*) FROM pg_stat_activity WHERE usename='craftos_host_runtime' "
                          f"AND wait_event_type='Lock' AND query LIKE '%{fragment}%'").stdout.strip()
            if pending == str(expected):
                return
            sleep(.05)
        raise RuntimeError('Orders did not queue at the expected lock')

    gate = t.config + '/modules/M36'

    def deactivate():
        return t.call('a', gate, method='PUT', body={'revision': revision, 'enabled': False}, timeout=15)

    advisory = f"SELECT 1 FROM pg_advisory_xact_lock(hashtext('craftos.projects.orders'),hashtext('{tenant}/{company}'));"
    revision = t.call('a', t.root)['revision']
    with ThreadPoolExecutor(max_workers=2) as pool:
        with hold_number_lock(lock_client, lock_env, advisory):
            write = pool.submit(t.post, t.orders, generic)
            queued('pg_advisory_xact_lock', 1)
            pause = pool.submit(deactivate)
            queued('FROM tenancy.tenant', 1)
        assert write.result()['number'] == 'OST-2030'
        pause.result()
        require(not t.series()['licensed'] and t.series()['next'] == 2031 and
                t.post(t.orders, generic) == write.result(),
                'An in-flight allocator holds the tenant read lock through commit before suspension')
        t.change(gate, {'enabled': True}, 'PUT')
        revision = t.call('a', t.root)['revision']
        late = generic | {'requestId': uid()}
        with hold_number_lock(lock_client, lock_env, f"SELECT 1 FROM tenancy.tenant WHERE id='{tenant}' FOR UPDATE;"):
            pause = pool.submit(deactivate)
            queued('FROM tenancy.tenant', 1)
            blocked = pool.submit(t.post, t.orders, late, None)
            queued('FROM tenancy.tenant', 2)
        pause.result()
        require(blocked.result() == 403 and t.series()['next'] == 2031,
                'An allocator queued after an M36 suspension observes the new state without consuming a number')
    t.change(gate, {'enabled': True}, 'PUT')
    with hold_number_lock(lock_client, lock_env, advisory):
        t.post(t.orders, late, 409)
    require(t.series()['next'] == 2031 and t.post(t.orders, late)['number'] == 'OST-2031',
            'A timed-out company lock leaves neither an assignment nor an idempotency record')

    rollover = draft | {'revision': 1, 'pattern': 'JA-{JJJJ}.{MM}-{NR}', 'first': 2032}
    assert t.configure(rollover, t.preview(rollover))['revision'] == 2

    def dated(label, at, value):
        row = uid()
        return f"""INSERT INTO projects.customer_order VALUES (
            '{tenant}','{row}','{customer}','{company}','{label}','UTC','{actor}','{at}');
            INSERT INTO projects.number_assignment(tenant_id,company_id,order_id,customer_id,sequence,
                series_revision,actor_id,request_id) VALUES
                ('{tenant}','{company}','{row}','{customer}',{value},2,'{actor}','{uid()}');"""

    session = scope + "SET LOCAL TIME ZONE 'Pacific/Auckland';"
    old = '2027-01-01 00:15:00+01'
    new = '2026-12-31 23:45:00-01'
    wrong = sql(session + dated('JA-2027.01-2032', old, 2032) + 'ROLLBACK;', role=role, allow_error=True)
    assert wrong.returncode != 0 and 'check_violation' in wrong.stderr
    sql(session + dated('JA-2026.12-2032', old, 2032) + dated('JA-2027.01-2033', new, 2033) + 'COMMIT;', role=role)
    require(t.series()['next'] == 2034 and
            t.post(t.orders, generic | {'requestId': uid()})['number'].endswith('-2034'),
            'Both sides of midnight use the UTC year and month regardless of session zone and keep one sequence')

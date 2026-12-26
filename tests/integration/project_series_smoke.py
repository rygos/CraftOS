"""Project-only checks on an isolated Development host. No real accounts, files or external database."""
import argparse
import json
import os
from pathlib import Path
from uuid import UUID

from host_smoke import require
from order_number_fixture import OrderFixture, uid
from order_number_guard_smoke import hold_number_lock
from order_number_modes_smoke import simultaneous
from order_number_smoke import connection, private
from tenancy_smoke import client


def draft(revision=0, mode='automatic', pattern='P.{JJJJ}-{MM}-{NR}', digits=3, first=1):
    return dict(revision=revision, mode=mode, pattern=pattern, digits=digits, first=first, reason='Bestand geprüft')


def approve(body, plan):
    return body | dict(confirmed=True, preview=plan['digest'])


def capture_legacy(base, accounts):
    t = OrderFixture(base, accounts, (None, None))
    path = t.root + '/projects/customers/' + t.customer['id'] + '/projects'
    # Project data is entered through the actual manual path. There is no project-file importer.
    keys = ('P.2020-12-099', 'P.0001-01-107', 'P.2023-00-988', 'P.2023-13-974', 'P.0000-11-923',
            'P.2023-11-0998', 'PX2023-11-951', 'P.2023-11-987-S', 'ALT-00325', 'P.2023-11-90')
    old = [t.post(path, dict(name='Bestandsprojekt', companyId=t.north, number=k)) for k in keys]
    t.post(path, dict(name='Andere Gesellschaft', companyId=t.south, number='P.2022-11-985'))
    t.post(t.orders, dict(companyId=t.north, number='P.2022-11-889', title='Auftrag'))
    require([p['number'] for p in old] == list(keys), 'Historic projects retain their exact internal numbers')
    return dict(path=path, tenant=t.tenant, company=t.north, old=old, orders=t.series())


def upgrade(call, sql, saved):
    path, company, tenant = saved['path'], saved['company'], saved['tenant']
    root = '/' + tenant + '/projects/companies/' + company
    settings = root + '/project-series'
    current = call('a', settings)
    rows = call('a', path)['items']
    require(all(p in rows for p in saved['old']) and current['revision'] == 0 and current['mode'] == 'manual' and
            sql(f"SELECT count(*) FROM projects.project WHERE tenant_id='{UUID(tenant)}' AND "
                "(sequence IS NOT NULL OR series_revision IS NOT NULL)").stdout.strip() == '0',
            'Upgrade retains every historical key, customer, name and ID without inventing a sequence or edition')
    order = call('a', root + '/order-series')
    body = draft()
    plan = call('a', settings + '/preview', method='POST', body=body)
    require(plan['minimum'] == 108 and not plan['canApply'], 'Only canonical historical numbers in this company advance the start')
    call('a', settings, method='PUT', body=approve(body, plan), expected=409)
    body = draft(first=325)
    plan = call('a', settings + '/preview', method='POST', body=body)
    call('a', settings, method='PUT', body=approve(body, plan))
    request = dict(companyId=company, requestId=uid(), name='Nach Übernahme', seriesRevision=1)
    created = call('a', path, method='POST', body=request)
    require(created['number'] == plan['example'] and created['number'].endswith('-325') and
            call('a', root + '/order-series') == order and saved['orders']['next'] == order['next'],
            'Confirmed start after carry-over affects no order series')
    manual = draft(1, 'manual', 'ALT-{NR}', 5, 326)
    call('a', settings, method='PUT', body=approve(manual, call('a', settings + '/preview', method='POST', body=manual)))
    original = call('a', path, method='POST', body=dict(companyId=company, requestId=uid(),
                    number='ALT-00498', name='Manuelle Übernahme', seriesRevision=2))
    resume = draft(2, 'automatic', 'R-{JJ}-{NR}', 4, 499)
    confirm = call('a', settings + '/preview', method='POST', body=resume)
    require(confirm['minimum'] == 499, 'An outgoing manual pattern contributes its highest occupied key')
    state = call('a', settings, method='PUT', body=approve(resume, confirm))
    return saved | dict(request=request, created=created, manual=original, state=state,
                        cluster=sql('SELECT system_identifier FROM pg_control_system()').stdout.strip())


def restored(call, sql, saved):
    path, company, tenant = saved['path'], saved['company'], saved['tenant']
    settings = '/' + tenant + '/projects/companies/' + company + '/project-series'
    require(sql('SELECT system_identifier FROM pg_control_system()').stdout.strip() != saved['cluster'] and
            sql('SELECT projects.directory_grants_ok()', 'craftos_host_runtime').stdout.strip() == 't',
            'Restore uses a distinct cluster with the protected rights and trigger contract')
    rows = call('a', path)['items']
    require(all(p in rows for p in saved['old'] + [saved['manual']]) and
            call('a', path, method='POST', body=saved['request']) == saved['created'] and
            call('a', settings) == saved['state'], 'Restore retains manual history, settings and the original exact retry')
    request = saved['request'] | dict(requestId=uid(), seriesRevision=3)
    new = call('a', path, method='POST', body=request)
    require(new['number'].endswith('-0499') and call('a', settings)['next'] == 500 and
            call('a', path, method='POST', body=request) == new, 'A new project continues once above the restored manual key')


def verify_project_database(sql, t, actor):
    tenant, company, customer, actor = (str(UUID(v)) for v in (t.tenant, t.north, t.customer['id'], actor))
    member = str(UUID(sql(f"SELECT id FROM tenancy.membership WHERE tenant_id='{tenant}' AND user_id='{actor}'")
                      .stdout.strip()))
    owner, runtime = 'craftos_projects_owner', 'craftos_host_runtime'
    table = 'projects.project_series'
    columns = ['tenant_id', 'company_id', 'revision', 'mode', 'pattern', 'digits', 'first']
    expected = sorted(f'{name}|{op}|{owner}|{runtime}|f'
                      for op, fields in [('SELECT', columns), ('INSERT', columns + ['reason'])] for name in fields)
    observed = sql(f"""SELECT a.attname,g.privilege_type,g.grantor::regrole,g.grantee::regrole,g.is_grantable
             FROM pg_attribute a CROSS JOIN LATERAL aclexplode(a.attacl) g
             WHERE a.attrelid='{table}'::regclass""", runtime)
    require(sorted(observed.stdout.splitlines()) == expected and
            sql("""SELECT NOT rolsuper AND NOT rolbypassrls AND NOT pg_has_role('craftos_projects_owner','SET')
                AND NOT has_function_privilege('projects.enforce_project_number()','EXECUTE')
                AND NOT has_database_privilege(current_database(),'CREATE,TEMPORARY')
                AND projects.directory_grants_ok() AND projects.order_documents_grants_ok()
                FROM pg_roles WHERE rolname=current_user""", runtime).stdout.strip() == 't',
            'Seven SELECT and eight INSERT columns are owner-issued with no delegation or direct trigger execution')

    def scope(org=tenant, co=company, selection=company, identity=actor, membership=member, action='read', mode='directory'):
        return f"""BEGIN; SET LOCAL craftos.tenant_id='{org}'; SET LOCAL craftos.actor_id='{identity}';
            SET LOCAL craftos.membership_id='{membership}'; SET LOCAL craftos.companies='{co}';
            SET LOCAL craftos.project_company='{selection}'; SET LOCAL craftos.projects='{mode}';
            SET LOCAL craftos.project_series='{action}';"""

    def deny(statement, state='42501'):
        result = sql('\\set VERBOSITY sqlstate\n' + statement + '; ROLLBACK;', runtime, allow_error=True)
        return result.returncode == 3 and result.stderr.rstrip().endswith(' ' + state)

    def value(statement):
        return sql(statement, runtime).stdout.strip().splitlines()[-1]

    nil = str(UUID(int=0))
    count = f'SELECT count(revision) FROM {table}; ROLLBACK;'
    require(value(scope() + count) == '3' and all(value(start + count) == '0' for start in (
        'BEGIN;', scope(org=''), scope(org=nil), scope(org=uid()), scope(co=uid()), scope(selection=uid()),
        scope(selection=''), scope(co=nil, selection=nil), scope(identity=''),
        scope(membership=''), scope(mode='register'), scope(action=''), scope(action='issue'), scope(mode='edit'))),
        'Forced RLS requires the intended company in the eligible list, project action and current context')
    require(all(deny(scope() + statement) for statement in (
        f'SELECT * FROM {table}', f'SELECT reason FROM {table}', f'SELECT actor_id FROM {table}',
        f'SELECT membership_id FROM {table}', f'SELECT occurred_at FROM {table}', f'DELETE FROM {table}',
        f'UPDATE {table} SET first=1', f'TRUNCATE {table}', 'UPDATE projects.project SET sequence=1',
        'UPDATE projects.project SET series_revision=1', 'DELETE FROM projects.project')),
        'Runtime cannot read internal edition details, overwrite allocations, or erase either history')
    insert = (f"INSERT INTO {table} (tenant_id,company_id,revision,mode,pattern,digits,first,reason) "
              f"VALUES ('{tenant}','{company}',4,'manual','N-{{NR}}',4,601,'Abgleich')")
    settings = scope(action='configure')
    # Supply matching nil values in the row, selection and eligible list. A mere
    # comparison between these inputs would accept this otherwise valid first edition.
    initial = insert.replace(",4,'manual'", ",1,'manual'").replace(',601,', ',1,')
    require(deny(scope(org=nil, action='configure') + initial.replace(tenant, nil)) and
            deny(scope(co=nil, selection=nil, action='configure') + initial.replace(company, nil)) and
            all(deny(scope(action='configure', **fault) + insert)
                for fault in (dict(org=''), dict(org=uid()), dict(selection=''), dict(co=''))),
            'Absent, foreign and nil scopes cannot install project editions')
    require(deny(scope() + insert) and deny(scope(action='configure', co=uid()) + insert) and
            deny(scope(action='configure', selection=uid()) + insert) and
            deny(settings + insert.replace(',601,', ',600,'), '23514') and
            deny(settings + insert.replace(',4,\'manual\'', ',5,\'manual\''), '23514') and
            deny(settings + insert.replace('N-{NR}', 'NO-{XX}'), '23514') and
            value(settings + insert + '; ' + count) == '4' and value(scope() + count) == '3',
            'Only the exact configuration scope appends a safe successive edition and rollback preserves the prior state')
    attributed = sql(f"""SELECT count(*)=3 AND bool_and(actor_id='{actor}' AND membership_id='{member}' AND
                    occurred_at<=clock_timestamp()) FROM {table} WHERE tenant_id='{tenant}' AND company_id='{company}'""")
    require(attributed.stdout.strip() == 't', 'The database recorded actor, membership and timestamp without client columns')

    def allocation(number, sequence, year, revision=3):
        return f"""INSERT INTO projects.project
            (tenant_id,id,customer_id,company_id,number,name,actor_id,occurred_at,request_id,request_membership_id,
             series_revision,sequence) VALUES ('{tenant}','{uid()}','{customer}','{company}','{number}','UTC',
            '{actor}','{year}','{uid()}','{member}',{revision},{sequence});"""

    issue = scope(mode='register', action='issue')
    # The other company is still manual, so no automatic-allocation check can
    # mask a broken request pair. The valid control also rolls back on disconnect.
    south = str(UUID(t.south))
    manual = scope(co=south, selection=south, mode='register', action='issue')
    def register(request, binding):
        return f"""INSERT INTO projects.project
            (tenant_id,id,customer_id,company_id,number,name,actor_id,occurred_at,request_id,request_membership_id)
            VALUES ('{tenant}','{uid()}','{customer}','{south}','CHECK-01','Test','{actor}',now(),{request},{binding});"""

    key, binding = f"'{uid()}'", f"'{member}'"
    require(value(manual + register(key, binding) +
                  "SELECT count(*) FROM projects.project WHERE number='CHECK-01'; ROLLBACK;") == '1' and
            deny(manual + register(f"'{nil}'", binding), '23514') and
            deny(manual + register('NULL', binding), '23514') and
            deny(manual + register(key, 'NULL')) and deny(manual + register(key, f"'{nil}'")),
            'A valid manual request succeeds while nil or incomplete request pairs are rejected')
    require(deny(scope(org=nil, co=south, selection=south, mode='register', action='issue') +
                 register(key, binding).replace(tenant, nil)) and
            deny(scope(co=nil, selection=nil, mode='register', action='issue') +
                 register(key, binding).replace(south, nil)),
            'Project issuance also rejects nil tenant or company even when the row matches the supplied scope')
    dec = allocation('BAU-25-0601', 601, '2025-12-31 23:59:59+00')
    jan = allocation('BAU-26-0602', 602, '2026-01-01 00:00:00+00')
    require(deny(issue + jan, '23514') and deny(issue + dec.replace('BAU-25', 'BAU-26'), '23514') and
            deny(issue + allocation('ALT', 'NULL', '2025-12-31 22:00:00+00', 2), '23514') and
            deny(scope(mode='register', action='read') + dec) and
            value(issue + dec + jan + 'SELECT max(sequence) FROM projects.project; ROLLBACK;') == '602',
            'Two actual insertions around UTC New Year keep a single sequence and reject jumps, wrong years or modes')
    require(sql(f"""SELECT max(sequence)=600 AND count(sequence)=count(DISTINCT sequence) FROM projects.project
            WHERE tenant_id='{tenant}' AND company_id='{company}'""").stdout.strip() == 't',
            'Rolled-back year transition consumes no sequence')

    for label, change in {
        'owner': f'ALTER TABLE {table} OWNER TO craftos_crm_owner',
        'trigger owner': 'ALTER FUNCTION projects.enforce_project_number() OWNER TO craftos_crm_owner',
        'table-wide access': f'GRANT SELECT ON {table} TO {runtime}',
        'grantee': f'GRANT SELECT(first) ON {table} TO craftos_crm_owner',
        'public': f'GRANT INSERT(mode) ON {table} TO PUBLIC',
        'same count substitution': f'REVOKE SELECT(mode) ON {table} FROM {runtime}; GRANT SELECT(mode) ON {table} TO PUBLIC',
        'grant option': f'GRANT SELECT(first) ON {table} TO {runtime} WITH GRANT OPTION',
        'extra project right': f'GRANT INSERT(sequence) ON projects.project TO {runtime}',
        'trigger invocation': f'GRANT EXECUTE ON FUNCTION projects.enforce_project_number() TO {runtime}',
        'default': 'ALTER DEFAULT PRIVILEGES FOR ROLE craftos_projects_owner IN SCHEMA projects GRANT SELECT ON TABLES TO PUBLIC',
        'foreign binding': 'CREATE TEMP TABLE hold(id int); CREATE TRIGGER extra AFTER INSERT ON hold '
                           'FOR EACH ROW EXECUTE FUNCTION projects.enforce_project_number()',
        'disabled trigger': 'ALTER TABLE projects.project DISABLE TRIGGER check_project_number',
        'routine body': "CREATE OR REPLACE FUNCTION projects.enforce_project_number() RETURNS trigger "
                        "LANGUAGE plpgsql SECURITY INVOKER SET search_path=pg_catalog AS 'BEGIN RETURN NEW; END'",
        'scope': f'ALTER POLICY project_company ON {table} USING (true)',
        'actor': f'ALTER POLICY project_series_append ON {table} WITH CHECK (true)',
        'forced isolation': f'ALTER TABLE {table} NO FORCE ROW LEVEL SECURITY',
        'sequence uniqueness': 'DROP INDEX projects.ux_project_sequence',
        'edition association': 'ALTER TABLE projects.project DROP CONSTRAINT fk_project_series',
        'issuance constraint': 'ALTER TABLE projects.project DROP CONSTRAINT ck_project_allocation',
        'missing request binding': 'ALTER TABLE projects.project DROP CONSTRAINT ck_project_request',
        'substituted request binding': 'ALTER TABLE projects.project DROP CONSTRAINT ck_project_request, '
                                       'ADD CONSTRAINT ck_project_request CHECK (request_id IS NULL OR request_membership_id IS NOT NULL)',
        'unvalidated request binding': 'ALTER TABLE projects.project DROP CONSTRAINT ck_project_request, '
            'ADD CONSTRAINT ck_project_request CHECK ((request_id IS NULL AND request_membership_id IS NULL) OR '
            f"(request_id IS NOT NULL AND request_membership_id IS NOT NULL AND request_id <> '{nil}'::uuid AND "
            f"request_membership_id <> '{nil}'::uuid)) NOT VALID",
        'project name check': 'ALTER TABLE projects.project DROP CONSTRAINT ck_project_name, '
                              'ADD CONSTRAINT ck_project_name CHECK (length(name)>0)',
        'project number check': 'ALTER TABLE projects.project DROP CONSTRAINT ck_project_number, '
                                'ADD CONSTRAINT ck_project_number CHECK (length(number)>0)',
        'primary key order': 'ALTER TABLE projects.project DROP CONSTRAINT pk_project, '
                             'ADD CONSTRAINT pk_project PRIMARY KEY (id,tenant_id)',
        'primary key timing': 'ALTER TABLE projects.project DROP CONSTRAINT pk_project, '
                              'ADD CONSTRAINT pk_project PRIMARY KEY (tenant_id,id) DEFERRABLE',
        'attribution': f'ALTER TABLE {table} ALTER COLUMN actor_id DROP DEFAULT'
    }.items():
        observed = sql('BEGIN; ' + change + '; SELECT projects.directory_grants_ok(); ROLLBACK;').stdout.strip()
        require(observed == 'f', 'Readiness detects changed ' + label)
    require(value('SELECT projects.directory_grants_ok()') == 't', 'All isolated contract deviations rolled back')


def verify_new(base, accounts, sql, lock):
    t = OrderFixture(base, accounts, (None, None))
    series = t.settings.replace('order-series', 'project-series')
    south = series.replace(t.north, t.south)
    path = t.root + '/projects/customers/' + t.customer['id'] + '/projects'
    other = path.replace(t.customer['id'], t.other['id'])
    legacy = dict(companyId=t.north, name='Übernahme', number='P.2023-02-099', requestId=uid())
    actor = t.call('a')['userId']
    get = lambda: t.call('a', series)
    preview = lambda body: t.post(series + '/preview', body)

    def configure(body, plan, status=200, who='a', target=series):
        return t.call(who, target, method='PUT', body=approve(body, plan), expected=status)

    def issue(revision, **data):
        return dict(companyId=t.north, name='Vorhaben', seriesRevision=revision, requestId=uid()) | data

    require(get() == dict(revision=0, mode='manual', pattern='P-{NR}', digits=6, first=1, next=1,
                          example=None, canChange=True, licensed=True), 'The original company starts manual with no allocation')
    t.call('b', series, expected=403)
    t.permit('crm.customers.read', 'projects.directory.read')
    require(not t.call('b', series)['canChange'], 'Reading a project never grants configuration')
    t.post(path, legacy, 403, 'b')
    t.permit('crm.customers.read', 'projects.directory.read', 'projects.directory.edit')
    t.call('b', south, expected=404)
    t.post(series + '/preview', draft(), 403, 'b')
    t.post(path, legacy | {'companyId': t.south}, 403, 'b')
    old = t.post(path, legacy)
    require(t.post(path, legacy) == old, 'A manual request replays in the same company and membership')
    for invalid in (draft(pattern='{NR}{NR}'), draft(pattern='BAD/NUM'), draft(pattern='{JJJJ}-{JJ}-{NR}'),
                    draft(pattern='X' * 21 + '{NR}'), draft(digits=0), draft(digits=13), draft(mode='standard'),
                    draft(first=0), draft(first=1000000000000), draft() | {'tenantId': t.tenant}):
        t.post(series + '/preview', invalid, 400)
    confirmed = draft(first=100)
    plan = preview(confirmed)
    require(plan['canApply'] and plan['minimum'] == 100 and get()['revision'] == 0,
            'The validated company preview sees the exact old UTC period and reserves nothing')
    t.call('a', series, method='PUT', body=confirmed, expected=400)
    configure(confirmed, plan, 403, 'b')
    configure(confirmed, plan, 409, target=south)
    configure(confirmed | {'reason': 'Anderer Anlass'}, plan, 409)
    t.post(path, issue(0, number='FREMD-11'))
    configure(confirmed, plan, 409)
    require(get()['revision'] == 0, 'Different company, changed draft or new nonmatching project invalidates confirmation')
    gate = t.config + '/modules/M36'
    t.change(gate, {'enabled': False}, 'PUT')
    t.post(series + '/preview', confirmed, 403)
    configure(confirmed, plan, 403)
    t.post(path, issue(0, number='ALT-0007'))
    require(not get()['canChange'], 'Suspended M36 blocks configuration while the original manual path remains available')
    t.change(gate, {'enabled': True}, 'PUT')
    plan = preview(confirmed)
    results = simultaneous(*(lambda: configure(confirmed, plan, None) for _ in range(2)))
    require(sorted(results) == [200, 409] and get()['revision'] == 1, 'Concurrent confirmations install exactly one edition')
    t.post(path, issue(1, requestId=None), 400)
    t.post(path, issue(1, number='P-101'), 400)
    t.post(path, issue(0), 409)
    request = issue(1)
    winners = simultaneous(*(lambda: t.post(path, request) for _ in range(6)))
    require(all(p == winners[0] for p in winners) and winners[0]['number'] == plan['example'] and get()['next'] == 101,
            'Six simultaneous retries have one ID, one sequence and one project')
    t.post(path, request | {'name': 'Anders'}, 409)
    t.post(path, request | {'seriesRevision': 0}, 409)
    t.post(path, request | {'number': winners[0]['number']}, 409)
    t.post(other, request, 409)
    peer = t.post(path, request, account='b')
    require(peer['id'] != winners[0]['id'] and peer['number'].endswith('-101'),
            'The same request ID for a different authorized actor cannot expose the original allocation')
    tasks = [lambda i=i: t.post(path if i % 2 else other, issue(1), account='a' if i % 2 else 'b') for i in range(12)]
    rows = simultaneous(*tasks)
    require(sorted(int(p['number'][-3:]) for p in rows) == list(range(102, 114)) and get()['next'] == 114,
            'Independent concurrent projects across two customers and editors use consecutive unique sequences')
    t.change(gate, {'enabled': False}, 'PUT')
    t.post(path, issue(1), 403)
    require(t.post(path, request) == winners[0] and get()['next'] == 114 and not get()['example'],
            'M36 suspension blocks new automatic issuance, with no consumption on an exact prior retry')
    t.change(gate, {'enabled': True}, 'PUT')
    blocking = f"SELECT 1 FROM pg_advisory_xact_lock(hashtext('craftos.projects.projects'),hashtext('{t.tenant}/{t.north}'));"
    pending = issue(1)
    upcoming = draft(1, 'manual', 'M-{NR}', 4, 114)
    checked = preview(upcoming)
    with hold_number_lock(lock, os.environ.copy(), blocking):
        t.post(path, pending, 409)
        other_company = t.post(path, issue(0, companyId=t.south, number=winners[0]['number']))
        order = t.post(t.orders, dict(companyId=t.north, requestId=uid(), title='Unabhängig'))
    require(other_company['number'] == winners[0]['number'] and order['number'] == 'AU-000001' and
            t.post(path, pending)['number'].endswith('-114'), 'Timeout leaves no partial project and blocks no other series')
    configure(upcoming, checked, 409)
    upcoming['first'] = 115
    configure(upcoming, preview(upcoming))
    t.post(path, issue(2), 400)
    t.post(path, issue(1), 409)
    t.post(path, issue(2, number=old['number']), 409)
    manual = issue(2, number='M-0401')
    carried = t.post(path, manual)
    t.post(other, issue(2, number='BAU-21-0585'))
    attempt = draft(2, 'automatic', 'BAU-{JJ}-{NR}', 4, 115)
    rejected = preview(attempt)
    require(rejected['minimum'] == 586 and not rejected['canApply'], 'Both outgoing and incoming patterns set the safe floor')
    configure(attempt, rejected, 409)
    attempt['first'] = 600
    configure(attempt, preview(attempt))
    require(t.post(path, manual) == carried and t.post(path, legacy) == old and t.post(path, request) == winners[0] and
            t.post(path, issue(3))['number'].endswith('-0600'), 'Earlier manual and automatic requests survive mode and prefix changes')
    verify_project_database(sql, t, actor)
    previous = issue(3)
    t.post(path, previous, account='b')
    path_member = t.root + '/members/' + t.peer
    for method in ('DELETE', 'PUT'):
        t.call('a', path_member + '?revision=' + str(t.call('a', t.root)['revision']), method=method)
    permissions = t.call('a', t.root + '/permissions')
    renewed = permissions['members'][0]['membershipId']
    require(renewed != t.member, 'Rejoining the same tenant creates a distinct membership')
    t.member, t.revision = renewed, permissions['revision']
    t.change(t.companies + '/' + t.north + '/members/' + t.peer, {}, 'PUT')
    t.permit('crm.customers.read', 'projects.directory.read', 'projects.directory.edit')
    t.post(path, previous, 409, 'b')
    require(t.post(path, previous | {'requestId': uid()}, account='b')['number'].endswith('-0602'),
            'A reauthorized member can create at the same revision but cannot reclaim the earlier request')
    limit = draft(3, 'automatic', 'LAST-{NR}', 1, 999999999999)
    configure(limit, preview(limit))
    final = issue(4)
    last = t.post(path, final)
    t.post(path, issue(4), 409)
    require(last['number'] == 'LAST-999999999999' and t.post(path, final) == last and
            get()['next'] == 1000000000000 and get()['example'] is None, 'The last legal allocation remains replayable without wraparound')
    off = draft(4, 'manual', 'X-{NR}', 4, 1000000000000)
    configure(off, preview(off))
    t.post(path, issue(5, number='FREI'))
    require(not preview(draft(5))['canApply'], 'Changing to manual after exhaustion cannot restart the sequence')


def run(args):
    checkpoint = private(args.checkpoint)
    base, accounts, sql, lock = connection(args)
    call = client(base, accounts)
    if args.phase == 'fresh':
        verify_new(base, accounts, sql, lock)
        return
    if args.phase == 'restore':
        restored(call, sql, json.loads((checkpoint / 'series-after.json').read_text()))
        return
    output = checkpoint / ('series-before.json' if args.phase == 'before' else 'series-after.json')
    with output.open('x') as stream:
        data = capture_legacy(base, accounts) if args.phase == 'before' else upgrade(
            call, sql, json.loads((checkpoint / 'series-before.json').read_text()))
        json.dump(data, stream)


if __name__ == '__main__':
    os.umask(0o077)
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('phase', choices=('before', 'fresh', 'upgrade', 'restore'))
    parser.add_argument('--disposable-synthetic-only', action='store_true', required=True)
    parser.add_argument('--engine', choices=('docker', 'podman'), default='podman')
    parser.add_argument('--container', required=True)
    parser.add_argument('--http-port', required=True, type=int)
    parser.add_argument('--state', required=True, type=Path)
    parser.add_argument('--checkpoint', required=True, type=Path)
    run(parser.parse_args())

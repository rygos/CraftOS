"""Manual project numbers use the existing company key and a separate, immutable retry identity."""
from uuid import UUID

from order_number_fixture import OrderFixture, uid
from order_number_guard_smoke import hold_number_lock
from order_number_modes_smoke import simultaneous


def verify_project_requests(base, accounts, sql, require, recipient, lock_client, lock_env):
    t = OrderFixture(base, accounts, recipient)
    path = t.root + '/projects/customers/' + t.customer['id'] + '/projects'
    other = path.replace(t.customer['id'], t.other['id'])
    initial = {'companyId': t.north, 'number': ' P-001 ', 'name': '  Planung  '}
    old = t.post(path, initial)
    t.post(path, initial, 409)
    t.post(path, initial | {'requestId': uid()}, 409)
    for missing in (None, ' ', 'P/01', 'O' * 33):
        t.post(path, initial | {'number': missing, 'requestId': uid()}, 400)
    t.post(path, initial | {'number': 'TEST', 'requestId': str(UUID(int=0))}, 400)
    require(old['number'] == 'P-001' and old['name'] == 'Planung' and
            t.post(t.orders, {'companyId': t.north, 'title': 'Separater Auftrag',
                              'number': old['number']})['number'] == old['number'],
            'Legacy project callers still receive a duplicate conflict and may use the same number as an order')
    request = initial | {'number': 'p-002', 'requestId': uid()}
    t.post(path, request, 403, 'b')
    rights = ('crm.customers.read', 'projects.directory.read')
    t.permit(*rights)
    t.post(path, request, 403, 'b')
    t.permit(*rights, 'projects.directory.edit')
    t.post(path, request | {'companyId': t.south}, 403, 'b')
    t.post(path, request | {'companyId': uid()}, 403)
    rows = simultaneous(*(lambda: t.post(path, request) for _ in range(6)))
    created = rows[0]
    require(all(row == created for row in rows) and created['number'] == 'P-002' and
            set(created) == {'id', 'number', 'companyId', 'customerId', 'name'} and
            len(t.call('a', path)['items']) == 2,
            'Six simultaneous saves of the same project request return one project and expose no retry metadata')
    for change in ({'name': 'Änderung'}, {'number': 'NEW'}, {'requestId': uid()}):
        t.post(path, request | change, 409)
    t.post(other, request, 409)
    t.post(path, request, 409, 'b')
    peer = t.post(path, request | {'number': 'P-003'}, account='b')
    second = t.post(path, request | {'companyId': t.south})
    require(peer['id'] != created['id'] != second['id'] and second['number'] == created['number'] and
            t.post(path, request | {'name': 'Planung', 'number': 'P-002'}) == created,
            'Request identity is bound to actor, membership, company, customer and normalized project data')
    t.permit(*rights)
    t.post(path, request | {'number': 'P-003'}, 403, 'b')
    mixed = request | {'requestId': uid(), 'number': 'T-7'}
    results = simultaneous(lambda: t.post(path, mixed, None),
                           lambda: t.post(other, mixed | {'requestId': uid()}, None))
    require(sorted(results) == [200, 409], 'Different customers still compete for one company project number')

    def lock(kind):
        return (f"SELECT 1 FROM pg_advisory_xact_lock(hashtext('craftos.projects.{kind}'),"
                f" hashtext('{t.tenant}/{t.north}'));")

    pending = request | {'number': 'P-004', 'requestId': uid()}
    with hold_number_lock(lock_client, lock_env, lock('projects')):
        t.post(path, pending, 409)
        order = t.post(t.orders, {'title': 'Fortsetzung', 'companyId': t.north, 'requestId': uid()})
        south = t.post(path, pending | {'companyId': t.south})
    with hold_number_lock(lock_client, lock_env, lock('orders')):
        north = t.post(path, pending)
    require(order['number'] == 'AU-000001' and north['id'] != south['id'] and t.post(path, pending) == north,
            'A project lock times out cleanly without blocking orders or other companies and can be retried')
    saved = dict(path=path, request=request, created=created, tenant=t.tenant, company=t.north, old=old,
                 actor=t.call('a')['userId'], entries=t.call('a', path)['items'])
    verify_project_guards(sql, require, saved)
    return saved


def verify_project_guards(sql, require, saved):
    tenant, company, actor = (str(UUID(saved[k])) for k in ('tenant', 'company', 'actor'))
    customer = str(UUID(saved['created']['customerId']))
    member = str(UUID(sql(f"SELECT id FROM tenancy.membership WHERE tenant_id='{tenant}' AND user_id='{actor}'")
                      .stdout.strip()))

    def scope(org=tenant, active=company, permission='register'):
        return f"""BEGIN; SET LOCAL craftos.tenant_id='{org}'; SET LOCAL craftos.actor_id='{actor}';
            SET LOCAL craftos.membership_id='{member}'; SET LOCAL craftos.companies='{active}';
            SET LOCAL craftos.projects='{permission}';"""

    def runtime(statement, failure=False):
        return sql(statement, role='craftos_host_runtime', allow_error=failure)

    query = 'SELECT count(*) FROM projects.project; ROLLBACK;'
    for setup in ('BEGIN;', scope(uid()), scope(active=uid()), scope(permission='edit')):
        assert runtime(setup + query).stdout.strip() == '0'
    require(int(runtime(scope() + query).stdout.strip()) >= 3,
            'Project requests remain isolated by company, tenant and the existing project action')
    insert = f"""INSERT INTO projects.project
        (tenant_id,id,customer_id,company_id,number,name,actor_id,occurred_at,request_id,request_membership_id)
        VALUES ('{tenant}','{uid()}','{customer}','{company}','WRONG','Probe','{actor}',now(),'{uid()}','{uid()}');"""
    denial = runtime(scope() + insert + ' ROLLBACK;', True)
    require(denial.returncode != 0 and 'row-level security' in denial.stderr,
            'The runtime role cannot bind a retry identity to another membership')
    for command in ('DELETE FROM projects.project', 'TRUNCATE projects.project',
                    'UPDATE projects.project SET request_id=NULL', 'UPDATE projects.project SET number=number'):
        denied = runtime(scope() + command + '; ROLLBACK;', True)
        assert denied.returncode != 0 and 'permission denied' in denied.stderr
    require(runtime('SELECT projects.directory_grants_ok();').stdout.strip() == 't',
            'Neither project numbers nor retries allow runtime update, deletion or truncation')
    for change in ('ALTER POLICY tenant_scope ON projects.project USING (true)',
                   'ALTER POLICY project_request_binding ON projects.project WITH CHECK (true)',
                   'GRANT SELECT (request_id) ON projects.project TO PUBLIC',
                   'DROP INDEX projects.ux_company_project',
                   'DROP INDEX projects.ux_project_request; CREATE UNIQUE INDEX ux_project_request ON '
                   'projects.project (tenant_id,company_id,customer_id,actor_id,request_id)'):
        result = sql('BEGIN; SET LOCAL ROLE craftos_projects_owner; ' + change +
                     '; RESET ROLE; SET LOCAL ROLE craftos_host_runtime; SELECT projects.directory_grants_ok(); ROLLBACK;')
        assert result.stdout.strip() == 'f'
    require(runtime('SELECT projects.directory_grants_ok();').stdout.strip() == 't',
            'Project readiness rejects changes to either policy, grants and company or request keys and recovers on rollback')


def verify_project_restore(call, sql, require, saved):
    path = saved['path']
    require(call('a', path, method='POST', body=saved['request']) == saved['created'] and
            call('a', path)['items'] == saved['entries'] and saved['old'] in saved['entries'],
            'All project numbers, old entries and retry identities survive a database round trip')
    verify_project_guards(sql, require, saved)

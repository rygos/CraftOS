"""Organization API and database checks against the disposable host."""
from uuid import uuid4


def verify_organization(call, sql, require):
    def tenant(account):
        return call(account, method='POST', expected=201, body={'requestId': str(uuid4()), 'name': 'Montage'})

    first, other = tenant('a'), tenant('b')
    root = '/' + first['id']
    base = root + '/organization'
    foreign = '/' + other['id'] + '/organization'
    reader = other['members'][0]
    call('a', root + '/members/' + reader + '?revision=1', method='PUT')
    state = call('a', base)
    require(state == {'revision': 2, 'groups': [], 'companies': [], 'selected': None},
            'A new tenant has its own empty directory')

    def change(path, data, method='POST', expected=200):
        nonlocal state
        response = call('a', base + path, method=method, body={'revision': state['revision'], **data}, expected=expected)
        if expected == 200:
            if response['revision'] != state['revision'] + 1:
                raise RuntimeError('Organization revision mismatch')
            state = response

    change('/groups', {'name': '   '}, expected=400)
    change('/groups', {'name': 'Montagegruppe'})
    group = state['groups'][0]['id']
    change('/groups/' + group, {'name': 'Nordverbund'}, 'PUT')
    outsider = call('b', foreign + '/groups', method='POST', body={'name': 'Fremde Gruppe', 'revision': 1})
    alien = outsider['groups'][0]['id']
    details = {'name': 'Montage GmbH', 'legalForm': 'GmbH', 'seat': 'Bonn', 'groupId': group}
    change('/companies', details | {'groupId': alien}, expected=404)
    change('/companies', details | {'seat': ''}, expected=400)
    change('/companies', details)
    north = state['selected']['id']
    company = '/companies/' + north
    branch = {'code': ' HQ ', 'name': 'Hauptstelle'}
    change(company + '/branches', branch)
    branch_id = state['selected']['branches'][0]['id']
    change(company + '/branches', branch, expected=409)
    change(company + '/branches/' + branch_id, {'code': 'HQ', 'name': 'Rhein'}, 'PUT')
    change('/companies', details | {'name': 'Solar KG', 'legalForm': 'KG', 'seat': 'Kiel'})
    south = state['selected']['id']
    second = '/companies/' + south
    change(second + '/branches', branch)
    change(second + '/branches/' + branch_id, branch, 'PUT', expected=404)
    require(len(state['companies']) == 2 and all(c['groupId'] == group for c in state['companies'])
            and state['selected']['branches'][0]['name'] == 'Hauptstelle',
            'Two independent companies share one group and may reuse a branch code')

    before = call('a', base + company)
    change(company, details | {'groupId': alien}, 'PUT', expected=404)
    call('b', foreign + company, method='PUT', body=details | {'groupId': alien, 'revision': 2}, expected=404)
    call('b', base + company, expected=404)
    call('b', base + '/groups', method='POST', body={'name': 'Fremd', 'revision': state['revision']}, expected=403)
    require(call('a', base + company) == before and not call('b', base)['companies']
            and call('b', base)['groups'] == [{'id': group, 'name': 'Nordverbund'}],
            'Neither group visibility nor a foreign tenant grants company access')
    change(company, details | {'groupId': None, 'seat': 'Köln'}, 'PUT')
    require(len(state['companies']) == 2 and state['selected']['seat'] == 'Köln'
            and state['selected']['groupId'] is None and state['selected']['branches'][0]['name'] == 'Rhein'
            and call('a', base + second)['selected']['seat'] == 'Kiel',
            'Detaching one company preserves both profiles and their respective branches')
    change(company, details | {'revision': 1}, 'PUT', expected=409)
    path = company + '/members/' + reader
    change(path, {}, 'PUT')
    shared = call('b', base + company)
    require(state['selected']['access'] == [{'userId': reader, 'canRead': True, 'legalFormAccess': 'read', 'seatAccess': 'read'}]
            and [c['id'] for c in shared['companies']] == [north] and shared['selected']['access'] == []
            and shared['selected']['seat'] == 'Köln', 'A grant reveals one company and hides its access list')
    call('b', base + second, expected=404)
    call('b', base + company + '/branches', method='POST', body=branch | {'revision': state['revision']}, expected=403)
    for path_segment in ('/departments', '/teams'):
        call('b', base + company + path_segment, method='POST',
             body={'name': 'Fremd', 'revision': state['revision']}, expected=403)
    require(call('a', base + company) == state, 'Company read access cannot create organizational units')
    change(path, {}, 'DELETE')
    call('b', base + company, expected=404)
    change(path, {}, 'PUT')
    member = root + '/members/' + reader + '?revision='
    removed = call('a', member + str(state['revision']), method='DELETE')
    call('a', member + str(removed['revision']), method='PUT')
    require(call('b', base)['companies'] == [], 'Rejoining the tenant does not restore prior company grants')
    tenant_id = first['id']
    role = 'craftos_host_runtime'
    scope = f"BEGIN; SET LOCAL craftos.tenant_id = '{tenant_id}'; "
    require(sql(scope + 'SELECT count(*) FROM tenancy.branch; ROLLBACK', role).stdout.splitlines()
            == ['BEGIN', 'SET', '0', 'ROLLBACK'],
            'Company data requires an explicit company context')
    allowed = scope + f"SET LOCAL craftos.company_id = '{north}'; "
    require(sql(allowed + 'SELECT name FROM tenancy.branch; SELECT seat FROM tenancy.company_profile; ROLLBACK', role)
            .stdout.splitlines() == ['BEGIN', 'SET', 'SET', 'Rhein', 'Köln', 'ROLLBACK'],
            'RLS enforces tenant and company on branches and legal details')
    cross = f"INSERT INTO tenancy.branch(tenant_id,company_id,id,code,name) VALUES ('{tenant_id}','{south}','{uuid4()}','NEW','Test')"
    require(sql(allowed + cross, role, allow_error=True).returncode != 0,
            'Company scope also restricts inserted branches')
    final = call('a', base + company)
    require(sql(f"SELECT count(*) FROM tenancy.audit WHERE tenant_id='{tenant_id}'").stdout.strip() == str(final['revision']),
            'Every committed organization change has exactly one audit entry')

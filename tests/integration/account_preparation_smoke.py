"""Personal onboarding with entirely synthetic accounts; never print any credential."""
from secrets import token_urlsafe
from uuid import uuid4


def verify_account_preparation(call, sql, require):
    suffix = uuid4().hex[:8]
    handle = 'firstlogin.' + suffix
    user = {'handle': handle, 'displayName': 'Erstzugang Muster'}
    call('b', collection='users', expected=403)
    call('b', collection='users', method='POST', expected=403, body=user)
    created = call('a', collection='users', method='POST', expected=201, body=user)
    uid = created['id']
    require(created['enabled'] and sql(f"SELECT count(*) FROM tenancy.membership WHERE user_id='{uid}'").stdout.strip() == '0',
            'Account creation enables no implicit membership or personal login')
    call('a', collection='users', method='POST', expected=409, body=user)
    require(call('a', '?search=' + handle, collection='users')['accounts'] == [created],
            'Resuming by exact handle finds only the existing account; no duplicate')
    tenant = call('a', method='POST', expected=201, body={'requestId': str(uuid4()), 'name': 'Erstzugang'})
    path = '/' + tenant['id']
    company = call('a', path + '/organization/companies', method='POST', body={
        'revision': tenant['revision'], 'name': 'Werkstatt GmbH', 'legalForm': 'GmbH', 'seat': 'Bonn', 'groupId': None})
    cid = company['selected']['id']
    workplace = call('a', path + '/organization/companies/' + cid + '/branches', method='POST', body={
        'revision': company['revision'], 'name': 'Werkstatt', 'code': 'PREP'})
    branch = workplace['selected']['branches'][0]['id']
    staff = path + '/personnel/companies/' + cid + '/employees'
    employee = call('a', staff, method='POST', body={'number': 'PREP-' + suffix.upper(), 'details': {
        'name': user['displayName'], 'job': 'Monteur', 'active': True, 'branchId': branch, 'teamId': None}})
    require(not employee['membershipId'], 'An existing employee with the same display name remains explicitly unlinked')

    def employee_state():
        return tuple(sql(f"SELECT to_jsonb(r)::text FROM personnel.{table} r WHERE tenant_id='{tenant['id']}' "
                         f"ORDER BY {order}").stdout for table, order in (
            ('employee', 'id'), ('employee_revision', 'employee_id, revision')))

    employee_before = employee_state()
    member = path + '/members/' + uid + '?revision=' + str(workplace['revision'])
    call('b', member, method='PUT', expected=404)
    selected = call('a', member, method='PUT')
    require(uid in selected['members'] and {'id': uid, **user} in selected['memberIdentities'],
            'Explicit authorized membership before activation returns the same exact named account')
    call('a', path + '/members/' + uid + '?revision=' + str(selected['revision']), method='PUT', expected=409)
    require(sql(f"SELECT count(*) FROM tenancy.company_access WHERE user_id='{uid}'").stdout.strip() == '0'
            and employee_state() == employee_before,
            'Membership did not grant company access or produce an employee link')
    password = token_urlsafe(27)
    call(None, '/login', collection='auth', method='POST', expected=401,
         body={'handle': handle, 'password': password, 'device': 'Montage'})
    invitation = '/' + uid + '/activation'
    call('b', invitation, collection='users', method='POST', expected=403)
    previous = call('a', invitation, collection='users', method='POST')['code']
    code = call('a', invitation, collection='users', method='POST')['code']
    def activation(value, expected=200):
        return call(None, '/activate', collection='auth', method='POST', expected=expected,
                    body={'code': value, 'password': password, 'device': 'Montage'})
    require(previous != code, 'An explicit new activation code replaces the previous code')
    activation(previous, 401)
    personally = activation(code)
    activation(code, 401)
    access = personally['access']
    require(call(None, collection='tenants', access=access) == {'userId': uid, 'tenantIds': [tenant['id']]},
            'A second personal login activates exactly once and sees only its existing membership')
    view = call(None, path, access=access)
    require(not view['canManage'] and not view['members'] and not view['memberIdentities']
            and not any(call(None, path + '/workspace', access=access).values()),
            'The new user gains no administration, member directory or operation shortcuts')
    call(None, path + '/organization/companies/' + cid, access=access, expected=404)
    call(None, collection='users', access=access, expected=403)
    call(None, collection='users', access=access, method='POST', expected=403, body=user)
    call(None, path + '/members/' + uid + '?revision=' + str(selected['revision']), access=access, method='DELETE', expected=403)
    require(call('a', path) == selected and
            employee_state() == employee_before,
            'Activation, denied changes and repeat requests leave exact membership and employee state unchanged')
    return (password, previous, code, access)

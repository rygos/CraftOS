"""Business acceptance for login, device retirement and read-only tenant API credentials."""
from uuid import uuid4
from secrets import token_urlsafe


def verify_access(call, sql, require):
    def public(operation, payload, expected=200):
        return call(None, '/' + operation, collection='auth', method='POST', body=payload, expected=expected)

    def signed(access, collection='sessions', path='', method='GET', expected=200, body=None):
        return call(None, path, collection=collection, access=access, method=method, expected=expected, body=body)

    handle = 'betrieb.test'
    user = call('a', collection='users', method='POST', expected=201, body={'handle': handle, 'displayName': 'Betrieb'})
    uid = user['id']
    invitation = '/' + uid + '/activation'
    call('b', invitation, collection='users', method='POST', expected=403)
    code = call('a', invitation, collection='users', method='POST')['code']
    phrase = token_urlsafe(27)
    activation = {'code': code, 'password': phrase, 'device': 'Büro'}
    public('activate', activation | {'password': ''}, 400)
    first = public('activate', activation)
    public('activate', activation, 401)
    call('a', invitation, collection='users', method='POST', expected=409)
    login = {'handle': handle, 'password': phrase, 'device': 'Tablet'}
    second = public('login', login)
    a, b = first['access'], second['access']
    devices = signed(a)
    require({d['device'] for d in devices} == {'Büro', 'Tablet'} and sum(d['current'] for d in devices) == 1
            and all('access' not in d and 'digest' not in d for d in devices),
            'Two independent sessions are listed without any authentication material')
    call('b', '/' + second['sessionId'], collection='sessions', method='DELETE', expected=404)
    signed(a, path='/' + second['sessionId'], method='DELETE', expected=204)
    signed(b, 'users', '/me', expected=401)
    signed(b, path='/renew', method='POST', expected=401)
    require(len(signed(a)) == 1, 'Retiring one device removes its access and renewal without affecting the other')
    renewed = signed(a, path='/renew', method='POST')
    signed(a, expected=401)
    access = renewed['access']
    require(access != a and renewed['sessionId'] == first['sessionId']
            and renewed['absoluteEnd'] == first['absoluteEnd'], 'Renewal preserves the absolute session deadline')

    tenant = call('a', method='POST', expected=201, body={'name': 'Projektbüro', 'requestId': str(uuid4())})
    path = '/' + tenant['id']
    member = path + '/members/' + uid + '?revision='
    call('a', member + '1', method='PUT')
    private = signed(access, 'tenants', method='POST', expected=201, body={'name': 'Eigenbetrieb', 'requestId': str(uuid4())})
    require(private['memberIdentities'] == [{'id': uid, 'displayName': user['displayName'], 'handle': user['handle']}],
            'A current ordinary personal session receives its own authorized tenant labels')
    api = path + '/tokens'
    data = {'name': 'Stammdaten', 'hours': 24}
    signed(access, 'tenants', api, 'POST', 400, data | {'hours': 0})
    signed(access, 'tenants', api, 'POST', 400, data | {'scope': 'write'})
    issued = signed(access, 'tenants', api, 'POST', body=data)
    old = issued['secret']
    token_id = issued['token']['id']
    token = api + '/' + token_id
    grant = signed(old, 'tenants', path)
    require(grant['name'] == 'Projektbüro' and not grant['canManage'] and not grant['members'] and not grant['memberIdentities'],
            'API access reveals only one tenant summary without the member directory')
    listing = signed(access, 'tenants', api)
    require(len(listing) == 1 and set(listing[0]) == {'id', 'tenantId', 'name', 'scope', 'expiresAt'}
            and listing[0]['scope'] == 'tenant:read', 'The token list contains no secret')
    require(listing[0]['expiresAt'] == issued['token']['expiresAt'], 'Stored expiry matches the token creation response')
    require(listing == [issued['token']], 'The listed API grant matches the original summary')
    signed(old, 'tenants', '/' + private['id'], expected=403)
    signed(old, 'tenants', path + '/organization', expected=403)
    signed(old, 'tenants', path, 'PUT', 403, {'name': 'Verboten', 'revision': 2})
    signed(old, 'users', '/me', expected=403)
    signed(old, expected=403)
    rotated = signed(access, 'tenants', token + '/rotate', 'POST')
    signed(old, 'tenants', path, expected=401)
    require(signed(rotated['secret'], 'tenants', path) == grant,
            'API rotation changes authorization material without broadening the grant')
    signed(access, 'tenants', token, 'DELETE', 204)
    signed(rotated['secret'], 'tenants', path, expected=401)

    stale = signed(access, 'tenants', api, 'POST', body=data)['secret']
    call('a', member + '2', method='DELETE')
    call('a', member + '3', method='PUT')
    signed(stale, 'tenants', path, expected=404)
    require(signed(access, 'tenants', api) == [], 'A new membership cannot recover an old API grant')
    timed = signed(access, 'tenants', api, 'POST', body=data)
    sql("UPDATE identity.access_grant SET issued_at=now()-interval '2 hours', expires_at=now()-interval '1 hour' "
        f"WHERE id='{timed['token']['id']}'")
    signed(timed['secret'], 'tenants', path, expected=401)
    valid = signed(access, 'tenants', api, 'POST', body=data)['secret']
    status = {'displayName': user['displayName'], 'enabled': False, 'revision': user['revision']}
    suspended = call('a', '/' + uid, collection='users', method='PUT', body=status)
    signed(access, 'tenants', expected=401)
    call('a', '/' + uid, collection='users', method='PUT', body=status | {'enabled': True, 'revision': suspended['revision']})
    signed(access, expected=401)
    signed(valid, 'tenants', path, expected=401)
    require(sql(f"SELECT count(*) FROM identity.access_grant WHERE user_id='{uid}' AND revoked_at IS NULL").stdout.strip() == '0',
            'Suspension retires all sessions and API grants even after reactivation')
    expired = public('login', login)
    sql("UPDATE identity.access_grant SET issued_at=now()-interval '2 hours', expires_at=now()-interval '1 hour' "
        f"WHERE id='{expired['sessionId']}'")
    signed(expired['access'], expected=401)
    signed(expired['access'], path='/renew', method='POST', expected=401)
    require(sql(f"SELECT count(*) FROM identity.access_audit WHERE user_id='{uid}' "
                "AND action IN ('login.activated','session.renewed','session.revoked','token.rotated','token.revoked','access.suspended')").stdout.strip() == '6',
            'Activation, renewal, rotation, revocations and suspension produce scoped audit events')
    from account_preparation_smoke import verify_account_preparation
    preparation = verify_account_preparation(call, sql, require)
    return (phrase, code, a, b, access, old, rotated['secret'], valid) + preparation

"""P06-01. Real logins, ephemeral device identities, no external connections."""
from base64 import b64decode, b64encode
from hashlib import sha256
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timedelta
import secrets
from uuid import uuid4

from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import ec

from staffing_fixture import Staffing
from time_periods_smoke import queued


READ = ('scheduling.personal.read', 'scheduling.mobile.read', 'crm.customers.read',
        'crm.properties.read', 'projects.directory.read', 'projects.orders.read')


def uid():
    return str(uuid4())


def authorize(key, scope, device, revision=0):
    """Normal client signature. No private material crosses the HTTP boundary."""
    request = uid()
    public = key.public_key().public_bytes(serialization.Encoding.DER, serialization.PublicFormat.SubjectPublicKeyInfo)
    fields = ('tenantId', 'companyId', 'userId', 'membershipId')
    profile = '/'.join([*(scope[k] for k in fields), device])
    message = f"CraftOS offline v1\n{profile}\n{scope['sessionId']}/{request}/{revision}".encode()
    signature = key.sign(message, ec.ECDSA(hashes.SHA256()))
    return {'requestId': request, 'revision': revision, 'publicKey': b64encode(public).decode(),
            'signature': b64encode(signature).decode()}


def verify_offline_access(base, accounts, sql, require, hold_writes):
    shop = Staffing(base, accounts, 'Montage · Geräte')
    call = shop.call
    handle = 'geraet.' + uuid4().hex[:12]
    shop.peer = call('a', collection='users', method='POST', expected=201,
                     body={'handle': handle, 'displayName': 'Test Montage'})['id']
    code = call('a', '/' + shop.peer + '/activation', collection='users', method='POST')['code']
    phrase = secrets.token_urlsafe(28)
    login = {'password': phrase, 'device': 'Lokale Probe'}
    first = call(None, '/activate', collection='auth', method='POST', body=login | {'code': code})
    secret = [phrase, code, first['access']]
    tenant = shop.root[1:]
    path = shop.root + '/identity/companies/' + shop.company + '/offline-access'

    def visit(session, suffix='', body=None, status=200, route=path):
        return call(None, route + suffix, access=session['access'], expected=status,
                    method='POST' if body is not None else 'GET', body=body)

    def signin():
        session = call(None, '/login', collection='auth', method='POST', body=login | {'handle': handle})
        secret.append(session['access'])
        return session

    call(None, path, expected=401)
    call('a', path, expected=403)
    visit(first, status=404)
    revision = call('a', shop.root)['revision']
    call('a', shop.root + '/members/' + shop.peer + f'?revision={revision}', method='PUT')
    shop.member = next(m['membershipId'] for m in call('a', shop.permissions)['members'] if m['userId'] == shop.peer)
    shop.allow(*READ)
    visit(first, status=403)
    call('a', shop.organization + '/members/' + shop.peer, method='PUT',
         body={'revision': call('a', shop.organization)['revision']})
    visit(first, status=403)
    person = shop.add('M-293', 'Test Montage', 'Montage', changeAccount=True, membershipId=shop.member,
                      branchId=None, teamId=None)

    def revise(row, **changes):
        fields = {k: row[k] for k in ('name', 'job', 'branchId', 'teamId', 'active')}
        return shop.post(shop.staff + '/' + row['id'], {'revision': row['revision'], 'details': fields | changes})

    visit(first, status=403)
    person = revise(person, branchId=shop.branch)
    for right in READ:
        shop.allow(*(r for r in READ if r != right))
        visit(first, status=403)
    shop.allow(*READ)
    visit(first, status=403, route=path.replace(shop.company, uid()))
    visit(first, status=404, route=path.replace(tenant, uid()))
    grant = call(None, shop.root + '/tokens', access=first['access'], body={'name': 'Probe', 'hours': 1}, method='POST')
    secret.append(grant['secret'])
    visit({'access': grant['secret']}, status=403)
    first = signin()
    info = visit(first)
    scope = info['scope']
    require(scope == {'tenantId': tenant, 'companyId': shop.company, 'membershipId': shop.member,
                      'userId': shop.peer, 'sessionId': first['sessionId']} and info['devices'] == []
            and info['next'] is None and info['hours'] == 72, 'Only a current personal mobile login has an offline scope')

    device = uid()
    key = ec.generate_private_key(ec.SECP256R1())
    issue = '/' + device + '/authorizations'
    revoke = '/' + device + '/revocations'
    command = authorize(key, scope, device)
    secret.extend([command['publicKey'], command['signature']])
    visit(first, issue, command | {'hours': 24}, 400)
    visit(first, issue, {k: v for k, v in command.items() if k != 'revision'}, 400)
    visit(first, issue, authorize(key, scope, uid()), 403)
    visit(first, issue, authorize(key, scope | {'membershipId': uid()}, device), 403)
    visit(first, issue, authorize(key, scope | {'companyId': uid()}, device), 403)
    visit(first, issue, authorize(key, scope | {'userId': uid()}, device), 403)
    visit(first, issue, authorize(key, scope | {'tenantId': uid()}, device), 403)
    visit(first, issue, authorize(key, scope | {'sessionId': uid()}, device), 403)
    require(not visit(first)['devices'], 'No receipt for a different scope, login or device')
    with ThreadPoolExecutor(2) as pool:
        responses = list(pool.map(lambda _: visit(first, issue, command), range(2)))
    old = responses[0]['grant']
    require(all(r['grant'] == old and r['requestId'] == command['requestId'] and r['scope'] == scope for r in responses)
            and old['state'] == 'active' and old['revision'] == 1 and old['deviceId'] == device
            and datetime.fromisoformat(old['expiresAt']) - datetime.fromisoformat(old['recordedAt']) == timedelta(hours=72)
            and visit(first)['devices'] == [old] and visit(first, '?after=' + device)['devices'] == [],
            'Concurrent receipt recovery preserves one exact 72-hour interval and one device')
    # Two other *authorized* contexts for the same login. Both must begin
    # empty and neither can consume a proof from the first device profile.
    companies = shop.root + '/organization/companies'
    context = shop.post(companies, {'revision': call('a', shop.organization)['revision'],
                                    'name': 'Montage West', 'legalForm': 'GmbH', 'seat': 'Bonn'})
    company = context['selected']['id']
    office = companies + '/' + company
    context = call('a', office + '/members/' + shop.peer, method='PUT', body={'revision': context['revision']})
    branch = shop.post(office + '/branches', {'revision': context['revision'], 'code': 'W', 'name': 'West'})
    shop.post(shop.root + '/personnel/companies/' + company + '/employees', {'number': 'MW-293', 'details': {
        'name': 'Test Montage', 'job': 'Montage', 'active': True, 'membershipId': shop.member, 'changeAccount': True,
        'branchId': branch['selected']['branches'][0]['id']}})
    other_shop = Staffing(base, accounts, 'Geräte · Zweiter Betrieb')
    other_shop.peer = shop.peer
    rev = call('a', other_shop.root)['revision']
    call('a', other_shop.root + '/members/' + shop.peer + f'?revision={rev}', method='PUT')
    call('a', other_shop.organization + '/members/' + shop.peer, method='PUT',
         body={'revision': call('a', other_shop.organization)['revision']})
    other_shop.member = next(m['membershipId'] for m in call('a', other_shop.permissions)['members']
                             if m['userId'] == shop.peer)
    other_shop.allow(*READ)
    other_shop.add('MT-293', 'Test Montage', 'Montage', membershipId=other_shop.member, changeAccount=True)
    for alternate in (path.replace(shop.company, company),
                      other_shop.root + '/identity/companies/' + other_shop.company + '/offline-access'):
        visit(first, issue, command, 403, route=alternate)
        require(not visit(first, route=alternate)['devices'], 'Device receipts remain isolated across valid contexts')
    renewed = call(None, '/renew', collection='sessions', method='POST', access=first['access'])
    secret.append(renewed['access'])
    visit(first, status=401)
    online_replay = visit(renewed, issue, command)
    require(renewed['sessionId'] == first['sessionId'] and online_replay['grant'] == old
            and online_replay['scope'] == scope and online_replay['requestId'] == command['requestId'],
            'Online bearer renewal preserves exact issuing session, request and offline expiry')
    visit(renewed, issue, authorize(key, scope, device, 1), 403)
    replacement = uid()
    other = ec.generate_private_key(ec.SECP256R1())
    visit(renewed, '/' + replacement + '/authorizations', authorize(other, scope, replacement), 403)

    second = signin()
    visit(second, issue, command, 403)
    observed = visit(second)
    current = observed['scope']
    require(current['sessionId'] == second['sessionId'] and current['sessionId'] != scope['sessionId']
            and observed['devices'] == [old],
            'Fresh directory scope describes the current login, not the original grant session')
    call(None, '/' + first['sessionId'], collection='sessions', method='DELETE', access=second['access'], expected=204)
    require(visit(second)['devices'] == [old | {'state': 'reauthorization-required'}],
            'Explicit revocation of the issuing login is visible to a fresh login')
    visit(second, issue, authorize(other, current, device, 1), 403)
    visit(second, '/' + replacement + '/authorizations', authorize(key, current, replacement), 409)
    confirm = authorize(key, current, device, 1)
    shop.allow(*(r for r in READ if r != 'scheduling.mobile.read'))
    visit(second, issue, confirm, 403)
    shop.allow(*READ)
    person, _ = queued(shop, None, sql, hold_writes, lambda: revise(person, active=False),
                       lambda: visit(second, issue, confirm, 403))
    person = revise(person, active=True)
    require(visit(second)['devices'][0]['revision'] == 1, 'Rights and active workplace are current after the personnel lock')
    visit(second, issue, confirm, 403)
    second = signin()
    current = visit(second)['scope']
    confirm = authorize(key, current, device, 1)
    receipt = visit(second, issue, confirm)
    replayed = visit(second, issue, confirm)
    require(receipt['grant']['revision'] == 2 and receipt['grant']['state'] == 'active'
            and receipt['grant']['recordedAt'] > old['recordedAt']
            and receipt['scope'] == current and receipt['requestId'] == confirm['requestId']
            and replayed['grant'] == receipt['grant'] and replayed['scope'] == current
            and replayed['requestId'] == confirm['requestId'],
            'Fresh sign-in and same device proof renew exact session, request and revision')

    spare = signin()
    spare_scope = visit(spare)['scope']
    person = revise(person, branchId=shop.other)
    changed = receipt['grant'] | {'state': 'reauthorization-required'}
    require(visit(second)['devices'] == [changed], 'A branch transfer requires renewed authorization')
    visit(second, issue, confirm, 409)
    visit(second, issue, authorize(key, current, device, 2), 403)
    visit(spare, issue, authorize(key, spare_scope, device, 2), 403)
    bypass = uid()
    visit(spare, "/" + bypass + "/authorizations", authorize(ec.generate_private_key(ec.SECP256R1()), spare_scope, bypass), 403)
    person = revise(person, branchId=shop.branch)
    require(visit(second)['devices'] == [changed], 'Transfer back does not reactivate an earlier device receipt')
    visit(second, issue, confirm, 409)
    visit(spare, issue, authorize(key, spare_scope, device, 2), 403)

    third = signin()
    current = visit(third)['scope']
    reconfirm = authorize(key, current, device, 2)
    receipt = visit(third, issue, reconfirm)
    require(receipt['grant']['revision'] == 3 and receipt['grant']['state'] == 'active'
            and visit(third, issue, reconfirm)['grant'] == receipt['grant'],
            'A fresh login and same device proof renew after transfer without resetting the history')
    spare_person = signin()
    spare_person_scope = visit(spare_person)['scope']
    person = revise(person, membershipId=None, changeAccount=True)
    visit(third, status=403)
    shop.add('M-293B', 'Test Montage Ersatz', 'Montage', membershipId=shop.member,
             changeAccount=True, branchId=shop.branch, teamId=None)
    require(visit(third)['devices'] == [receipt['grant'] | {'state': 'reauthorization-required'}],
            'Changing the person behind the same membership and branch invalidates the previous grant')
    visit(third, issue, reconfirm, 409)
    visit(spare_person, issue, authorize(key, spare_person_scope, device, 3), 403)
    retired = {'requestId': uid(), 'revision': 3}
    visit(third, revoke, retired | {'revision': 2}, 409)
    with ThreadPoolExecutor(2) as pool:
        responses = list(pool.map(lambda _: visit(third, revoke, retired), range(2)))
    removed = responses[0]['grant']
    require(removed == responses[1]['grant'] and removed['state'] == 'revoked' and removed['revision'] == 4
            and removed['expiresAt'] is None and visit(third)['devices'] == [removed],
            'The user can retire a lost device once without the device in hand, even after a workplace change')
    visit(third, issue, reconfirm, 409)
    fourth = signin()
    final = visit(fourth)['scope']
    visit(fourth, issue, authorize(key, final, device, 4), 409)
    register = '/' + replacement + '/authorizations'
    visit(fourth, register, authorize(key, final, replacement), 409)
    candidates = [authorize(other, final, replacement) for _ in range(2)]
    with ThreadPoolExecutor(2) as pool:
        outcomes = list(pool.map(lambda message: visit(fourth, register, message, None), candidates))
    require(sorted(outcomes) == [200, 409], 'Only one distinct request can register the replacement')
    accepted = candidates[outcomes.index(200)]
    next_grant = visit(fourth, register, accepted)
    require(next_grant['requestId'] == accepted['requestId'] and next_grant['grant']['deviceId'] == replacement,
            'Recovery returns the receipt of the winning request for the same device')
    require(next_grant['grant']['revision'] == 1 and len(visit(fourth)['devices']) == 2 and
            removed in visit(fourth)['devices'], 'A replacement has a separate identity and does not reset the old one')
    table = "identity.offline_revision"
    rows = sql(f"SELECT revision FROM {table} WHERE device_id='{device}' ORDER BY revision").stdout.splitlines()
    require(rows == ['1', '2', '3', '4'] and sql(f"SELECT count(*) FROM {table}", 'craftos_host_runtime').stdout.strip() == '0'
            and sql("SELECT identity.offline_grants_ok()", 'craftos_host_runtime').stdout.strip() == 't',
            'Append-only offline history is isolated and readable only in verified scope')
    # A disposable database fixture represents a genuine proof whose original
    # 72-hour interval has just ended. No system clock changes or waiting.
    alternate = path.replace(shop.company, company)
    alt_scope = visit(fourth, route=alternate)['scope']
    alt_id = uid()
    alt_key = ec.generate_private_key(ec.SECP256R1())
    visit(fourth, '/' + alt_id + '/authorizations', authorize(alt_key, alt_scope, alt_id), route=alternate)
    boundary_id = uid()
    boundary = authorize(ec.generate_private_key(ec.SECP256R1()), alt_scope, boundary_id)
    digest = sha256(b64decode(boundary['publicKey'])).hexdigest().upper()
    sql(f"""INSERT INTO {table} (user_id, tenant_id, membership_id, company_id, device_id,
             revision, request_id, session_id, key_digest, workplace_stamp, recorded_at, expires_at)
             SELECT user_id, tenant_id, membership_id, company_id, '{boundary_id}', 1,
                    '{boundary['requestId']}', session_id, '{digest}', workplace_stamp,
                    stamp.at - interval '72 hours', stamp.at
             FROM {table} CROSS JOIN (SELECT clock_timestamp() AS at) AS stamp
             WHERE device_id = '{alt_id}' AND revision = 1""")
    expired = next(r for r in visit(fourth, route=alternate)['devices'] if r['deviceId'] == boundary_id)
    replay = visit(fourth, '/' + boundary_id + '/authorizations', boundary, route=alternate)
    require(expired['state'] == 'expired' and replay['grant'] == expired
            and datetime.fromisoformat(expired['expiresAt']) - datetime.fromisoformat(expired['recordedAt']) == timedelta(hours=72)
            and datetime.fromisoformat(replay['serverTime']) >= datetime.fromisoformat(expired['expiresAt']),
            'At the original 72-hour cutoff, exact signed replay cannot reactivate a device')

    # Readiness must reject an altered predicate or policy role, and even an
    # extra policy. Roll back each deliberately injected drift in isolation.
    for drift in (
        f"CREATE POLICY offline_drift_probe ON {table} FOR SELECT TO craftos_host_runtime USING (true)",
        f"ALTER POLICY own_offline_history ON {table} TO PUBLIC",
        f"ALTER POLICY own_offline_history ON {table} USING (true)",
        f"ALTER POLICY append_offline_entry ON {table} WITH CHECK (true)",
        f"ALTER POLICY append_offline_entry ON {table} TO PUBLIC",
    ):
        result = sql("BEGIN;" + drift + ";SELECT identity.offline_grants_ok();ROLLBACK").stdout.splitlines()
        require('f' in result and 't' not in result, 'Readiness rejects offline policy drift')
    require(sql("SELECT identity.offline_grants_ok()", 'craftos_host_runtime').stdout.strip() == 't',
            'Original policy definitions remain valid after rolling back drift probes')
    return tuple(secret)

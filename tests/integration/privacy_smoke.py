"""Verified own-data access, limited erasure, retention decisions and atomic accountability."""
import json
import time
from concurrent.futures import ThreadPoolExecutor
from secrets import token_urlsafe
from uuid import uuid4

from factors_smoke import totp
from tenancy_smoke import client


def verify_privacy(base, directory, sql, require):
    call = client(base, directory)
    handle = 'auskunft.test'
    phrase = token_urlsafe(27)
    uid = call('a', collection='users', method='POST', expected=201,
               body={'handle': handle, 'displayName': 'Datenprobe Privat'})['id']
    code = call('a', '/' + uid + '/activation', collection='users', method='POST')['code']
    access = call(None, '/activate', collection='auth', method='POST', body={
        'code': code, 'password': phrase, 'device': 'Prüfplatz'})['access']
    second = call(None, '/login', collection='auth', method='POST', body={
        'handle': handle, 'password': phrase, 'device': 'Zweites Gerät'})['access']

    def create(name, account=None):
        data = {'name': name, 'requestId': str(uuid4())}
        return '/' + call(account, method='POST', expected=201, access=access if not account else None, body=data)['id']

    root, other, foreign = create('Auskunft Nord'), create('Auskunft Süd'), create('Ohne Mitgliedschaft', 'a')

    call('a', foreign + '/privacy/disclose', method='POST', body={'scope': 'tenant'}, expected=403)

    def token(path, name):
        return call(None, path + '/tokens', method='POST', expected=200, access=access, body={'name': name, 'hours': 1})

    free = token(root, 'Zu entfernen')
    held = token(root, 'Vorgang mit Sperre')
    outside = token(other, 'Anderer Betrieb')
    grant = held['token']['id']
    sql(f"INSERT INTO identity.privacy_hold(grant_id, reason, review_on) VALUES ('{grant}','legal-claim','2031-02-01')")
    profile = call(None, '/me', access=access, collection='users')
    call(None, '/me', collection='users', method='PUT', access=access, body={
        'revision': profile['account']['revision'], 'displayName': 'Datenprobe Privat', 'theme': 'dark', 'density': 'compact'})
    path = root + '/privacy'
    data = {'scope': 'tenant-and-profile', 'password': phrase}
    call(None, foreign + '/privacy/disclose', access=access, method='POST', body=data, expected=404)
    call(None, path + '/disclose', access=free['secret'], method='POST', body=data, expected=403)
    call(None, path + '/disclose', access=access, method='POST', body=data | {'userId': uid}, expected=400)
    call(None, path + '/disclose', access=access, method='POST', body=data | {'password': ''}, expected=403)
    call(None, path + '/disclose', access=access, method='POST', body=data | {'scope': 'audit'}, expected=400)

    def disclose(scope='tenant-and-profile'):
        return call(None, path + '/disclose', access=access, method='POST', body=data | {'scope': scope})

    limited = disclose('tenant')
    require(not limited['copy']['profile'] and handle not in json.dumps(limited) and 'Datenprobe' not in json.dumps(limited),
            'Narrow selection excludes the global profile')
    first = disclose()
    copy = first['copy']
    require(copy['profile']['displayName'] == 'Datenprobe Privat' and copy['membership']['tenantName'] == 'Auskunft Nord'
            and {item['label'] for item in copy['tokens']} == {'Zu entfernen', 'Vorgang mit Sperre'}
            and [item['hold'] for item in copy['tokens'] if item['hold']] == [{'reason': 'legal-claim', 'reviewOn': '2031-02-01'}],
            'Verified disclosure joins profile, selected membership, grants and actual retention decisions')
    require(all(value not in json.dumps(copy) for value in (phrase, access, code, free['secret'], other[1:], 'Anderer Betrieb',
                                                            'passwordHash', 'digest', 'ticket', 'protectedKey')),
            'Copy excludes authentication material, confirmation and unrelated tenants')

    def erase(ticket, status=200, key=access, base_path=root, extra=None):
        payload = {'ticket': ticket, 'scope': data['scope'], 'confirm': True} | (extra or {})
        return call(None, base_path + '/privacy/erase', access=key, method='POST', body=payload, expected=status)

    erase(first['ticket'], 403, key=second)
    erase(first['ticket'], 409, base_path=other)
    erase(first['ticket'], 400, extra={'confirm': False})
    erase(first['ticket'], 400, extra={'includeAudit': True})
    erase(limited['ticket'], 409)
    changed = token(root, 'Neu hinzugefügt')
    erase(first['ticket'], 409)
    require(len(call(None, root + '/tokens', access=access)) == 3,
            'No deletion with a foreign device, changed scope, new data or missing confirmation')
    fresh = disclose()
    sql("ALTER TABLE identity.access_audit ADD CONSTRAINT test_privacy CHECK (action <> 'privacy.erased') NOT VALID")
    try:
        erase(fresh['ticket'], 503)
    finally:
        sql('ALTER TABLE identity.access_audit DROP CONSTRAINT test_privacy')
    require(len(call(None, root + '/tokens', access=access)) == 3
            and call(None, '/me', collection='users', access=access)['theme'] == 'dark',
            'Failed audit rolls back token removal, profile change, hold enforcement and proof consumption')
    with ThreadPoolExecutor(max_workers=2) as pool:
        results = list(pool.map(lambda _: erase(fresh['ticket'], None), range(2)))
    require(sorted(results) == [200, 409], 'Concurrent erasure commits exactly once')
    require(not call(None, root + '/tokens', access=access)
            and call(None, other, access=outside['secret'])['name'] == 'Auskunft Süd',
            'Erasure retires access here without changing the other tenant')
    for item in (free, held, changed):
        call(None, root, access=item['secret'], expected=401)
    latest = disclose()
    after = latest['copy']
    require(after['profile']['theme'] == 'system' and after['profile']['density'] == 'standard'
            and 'Datenprobe Privat' not in json.dumps(after) and len(after['tokens']) == 1
            and after['tokens'][0]['revokedAt'] and after['tokens'][0]['hold']['reason'] == 'legal-claim',
            'Only the documented blocked token remains and optional profile values are gone')
    require(sql(f"SELECT count(*) FROM identity.access_grant WHERE id IN ('{free['token']['id']}','{changed['token']['id']}')").stdout.strip() == '0'
            and sql(f"SELECT count(*) FROM identity.access_grant WHERE id='{grant}' AND revoked_at IS NOT NULL").stdout.strip() == '1',
            'Physical removal of free grants, retained inactive grant under hold')
    require(sql(f"SELECT removed, blocked FROM identity.privacy_receipt WHERE user_id='{uid}' AND action='erase'").stdout.strip() == '2|1'
            and sql(f"SELECT count(*) FROM identity.access_audit WHERE user_id='{uid}' AND action='privacy.erased'").stdout.strip() == '1',
            'One immutable scoped receipt and audit record survive erasure')
    role = 'craftos_host_runtime'
    require(sql("SELECT count(*) FROM identity.privacy_receipt", role).stdout.strip() == '0'
            and sql("DELETE FROM identity.privacy_hold WHERE false", role, allow_error=True).returncode
            and sql("DELETE FROM identity.privacy_receipt WHERE false", role, allow_error=True).returncode
            and sql("DELETE FROM identity.access_grant WHERE false", role, allow_error=True).returncode,
            'Ordinary database role cannot remove holds, receipts or grants directly')
    narrow = call(None, other + '/privacy/disclose', access=access, method='POST', body=data | {'scope': 'tenant'})
    before = call(None, '/me', access=access, collection='users')
    receipt = erase(narrow['ticket'], base_path=other, extra={'scope': 'tenant'})
    require(receipt['removed'] == 1 and not receipt['profileReset']
            and call(None, '/me', access=access, collection='users') == before,
            'Narrow erasure leaves global profile and revision unchanged')
    enrollment = call(None, '/totp/start', access=access, collection='factors', method='POST', body={'password': phrase})
    otp = totp(enrollment['key'], int(time.time()) // 30)
    call(None, '/totp/enable', access=access, collection='factors', method='POST', body={
        'state': enrollment['state'], 'code': otp})
    erase(latest['ticket'], 409)
    call(None, path + '/disclose', access=access, method='POST', body=data, expected=403)
    call(None, path + '/disclose', access=access, method='POST', body=data | {'code': otp}, expected=403)
    require(sql(f"SELECT count(*) FROM identity.privacy_receipt WHERE user_id='{uid}' AND action='disclose'").stdout.strip() == '5',
            'Missing or consumed app proof cannot authorize another disclosure')
    return (phrase, code, enrollment['key'], access, second, first['ticket'], fresh['ticket'], free['secret'], held['secret'], changed['secret'])

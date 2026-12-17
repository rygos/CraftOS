"""Exercise second-factor enrollment, session retirement and recovery on disposable accounts."""
import base64
import hashlib
import hmac
from secrets import token_urlsafe
import time


def totp(key, step):
    digest = hmac.new(base64.b32decode(key), step.to_bytes(8, 'big'), hashlib.sha1).digest()
    offset = digest[-1] & 15
    value = int.from_bytes(digest[offset:offset + 4], 'big') & 0x7fffffff
    return f'{value % 1000000:06d}'


def verify_factors(call, sql, require):
    def public(operation, payload, expected=200):
        return call(None, '/' + operation, collection='auth', method='POST', body=payload, expected=expected)

    def factors(access, operation='', payload=None, expected=200):
        return call(None, operation, collection='factors', access=access, method='POST' if payload is not None else 'GET',
                    body=payload, expected=expected)

    handle = 'faktor.test'
    uid = call('a', collection='users', method='POST', expected=201, body={'handle': handle, 'displayName': 'Faktor'})['id']
    invitation = call('a', '/' + uid + '/activation', collection='users', method='POST')['code']
    phrase = token_urlsafe(27)
    login = {'handle': handle, 'password': phrase, 'device': 'Werkstatt'}
    access = public('activate', {'code': invitation, 'password': phrase, 'device': 'Büro'})['access']
    other = public('login', login)['access']
    call('a', collection='factors', expected=403)
    require(not factors(access)['totpEnabled'], 'A newly activated account has no automatic TOTP enrollment')
    setup = factors(access, '/totp/start', {'password': phrase})
    key, state = setup['key'], setup['state']
    require(len(base64.b32decode(key)) == 20 and not factors(access)['totpEnabled'],
            'The setup key alone leaves the account unchanged')
    factors(other, '/totp/enable', {'state': state, 'code': '123456'}, 401)
    factors(access, '/totp/enable', {'state': state, 'code': 'XX'}, 401)
    step = int(time.time()) // 30
    previous = totp(key, step - 1)
    if int(time.time()) % 30 >= 28:
        time.sleep(2.1)
        step = int(time.time()) // 30
        previous = totp(key, step - 1)
    recovery = factors(access, '/totp/enable', {'state': state, 'code': previous})['code']
    require(factors(access)['totpEnabled'] and recovery.startswith('rc_'), 'TOTP starts only after proof and returns recovery once')
    factors(other, expected=401)
    stored = sql(f"SELECT encode(protected_key,'hex'),recovery_digest FROM identity.second_factor WHERE user_id='{uid}'").stdout.strip()
    require(bool(stored) and base64.b32decode(key).hex() not in stored and recovery[3:] not in stored.lower()
            and hashlib.sha256(recovery.encode()).hexdigest() in stored.lower(), 'Only protected keys and a recovery digest persist')
    public('login', login, 401)
    public('login', login | {'code': previous}, 401)
    current = totp(key, step)
    second = public('login', login | {'code': current})['access']
    public('login', login | {'code': current}, 401)
    require(len(call(None, collection='sessions', access=second)) == 2, 'Only the unused second factor creates a session')
    factors(access, '/totp/disable', {'password': phrase, 'code': current}, 401)
    restore = {'handle': handle, 'password': phrase, 'recoveryCode': recovery}
    public('recover', restore | {'password': token_urlsafe(27)}, 401)
    public('recover', restore, 204)
    public('recover', restore, 401)
    factors(access, expected=401)
    factors(second, expected=401)
    final = public('login', login)['access']
    require(not factors(final)['totpEnabled'] and len(call(None, collection='sessions', access=final)) == 1,
            'Single-use recovery retires sessions and requires a fresh login')
    public('passkeys/start', {}, 403)
    require(sql(f"SELECT count(*) FROM identity.access_audit WHERE user_id='{uid}' "
                "AND action IN ('totp.enabled','factors.recovered')").stdout.strip() == '2',
            'Account audit records both factor changes')
    replacement = factors(final, '/totp/start', {'password': phrase})
    replacement_key = replacement['key']
    if int(time.time()) % 30 >= 28:
        time.sleep(2.1)
    step = int(time.time()) // 30
    second_recovery = factors(final, '/totp/enable', {
        'state': replacement['state'], 'code': totp(replacement_key, step - 1)})['code']
    factors(final, '/totp/disable', {'password': phrase, 'code': totp(replacement_key, step)}, 204)
    require(not factors(final)['totpEnabled'] and
            sql(f"SELECT count(*) FROM identity.access_audit WHERE user_id='{uid}' AND action='totp.disabled'").stdout.strip() == '1',
            'Disabling a new app requires a fresh proof and records the change')
    public('recover', restore | {'recoveryCode': second_recovery}, 401)
    return (phrase, invitation, access, other, key, state, recovery, second, final,
            replacement_key, replacement['state'], second_recovery)

"""P06-05 scoped real HTTP proof, synthetic accounts and a local database.

Uses the actual synthetic personal login/device and ordinary correction APIs.
No database deletion, test authority bypass or simulated server receipt.
"""

from base64 import b64encode
from concurrent.futures import ThreadPoolExecutor
import contextlib
import json
import re
import secrets
from datetime import datetime, timedelta, timezone
from hashlib import sha256
from http.client import HTTPConnection
import time as clock
from urllib.error import HTTPError
from urllib.request import build_opener, ProxyHandler, Request
from urllib.parse import urlsplit
from uuid import UUID, uuid4

from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import ec
from offline_access_smoke import READ as OFFLINE_RIGHTS, authorize
from staffing_fixture import Staffing

OWN_RIGHTS = ('timetracking.self.read', 'timetracking.self.write', 'timetracking.self.correct')


_EPOCH = datetime(1, 1, 1, tzinfo=timezone.utc)


def _ticks(value):
    # Python datetime retains only six fractional digits; preserve the seventh
    # separately to sign and verify the exact .NET 100ns UTC timestamp.
    match = re.fullmatch(r'[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(?:\.([0-9]{1,7}))?(?:Z|[+-][0-9]{2}:[0-9]{2})', value)
    if match is None:
        raise ValueError('Noncanonical attendance instant')
    fraction = (match.group(1) or '').ljust(7, '0')
    delta = datetime.fromisoformat(value).astimezone(timezone.utc) - _EPOCH
    return delta.days * 864_000_000_000 + delta.seconds * 10_000_000 + delta.microseconds * 10 + int(fraction[-1])


def _work(operation, start, end):
    return {'requestId': operation, 'start': start.isoformat(), 'end': end.isoformat(),
            'intervals': [{'kind': 'Work', 'start': start.isoformat(), 'end': end.isoformat()}]}


def _signed(scope, device, grant, key, time, capture, *, current_revision=None):
    current_revision = grant['revision'] if current_revision is None else current_revision
    captured = capture.isoformat()
    profile = '/'.join(scope[name] for name in ('tenantId', 'companyId', 'userId', 'membershipId')) + '/' + device
    intervals = time['intervals']
    lines = ['CraftOS mobile own-attendance operation v1', profile,
             f"{time['requestId']}/{grant['revision']}/0",
             f"{_ticks(captured)}/{_ticks(time['start'])}/{_ticks(time['end'])}/{len(intervals)}"]
    lines += [f"{item['kind']}/{_ticks(item['start'])}/{_ticks(item['end'])}" for item in intervals]
    digest = sha256('\n'.join(lines).encode('ascii')).hexdigest().upper()
    proof = f"CraftOS mobile own-attendance delivery v1\n{scope['sessionId']}/{current_revision}\n{digest}".encode('ascii')
    return ({'userId': scope['userId'], 'membershipId': scope['membershipId'], 'deviceId': device,
             'captureRevision': grant['revision'], 'currentRevision': current_revision, 'expectedVersion': 0,
             'capturedAt': captured, 'time': time,
             'publicKey': b64encode(key.public_key().public_bytes(serialization.Encoding.DER,
                                                                 serialization.PublicFormat.SubjectPublicKeyInfo)).decode(),
             'signature': b64encode(key.sign(proof, ec.ECDSA(hashes.SHA256()))).decode()}, digest)


def verify_mobile_claims(shop, session, scope, device, grant, key, visit, deliver, raw, require, offline_rights, route, owner_member):
    """deliver(body, http_status) must call the actual authenticated HTTP endpoint.

    Return the original receipt, not a local fake. The intended endpoint returns
    201 for a first terminal receipt and 200 for its exact replay; a generic
    collision is 409 with no receipt. Call after the real device grant exists,
    before this personal fixture changes any personnel revision.
    """
    own = shop.root + '/time-tracking/companies/' + shop.company + '/me/timesheets'
    review = shop.root + '/time-tracking/companies/' + shop.company + '/corrections'
    shop.add('MA-328', 'Test Review', 'Montage', membershipId=owner_member, changeAccount=True)
    shop.allow(*offline_rights, 'timetracking.self.read', 'timetracking.self.write', 'timetracking.self.correct')

    def web(body, status):
        return visit(session, body=body, status=status, route=own)

    # All times are inside the actual grant. Use a short real interval so this
    # fixture does not sleep for hours or falsify a server/body clock.
    instant = datetime.fromisoformat(grant['recordedAt'])
    start = instant + timedelta(milliseconds=1)
    mid = start + timedelta(milliseconds=10)
    end = mid + timedelta(milliseconds=10)
    capture = end + timedelta(milliseconds=1)
    deadline = clock.monotonic() + 3
    while datetime.fromisoformat(visit(session)['serverTime']) <= capture + timedelta(milliseconds=3):
        if clock.monotonic() >= deadline:
            raise RuntimeError('Real server clock did not pass the synthetic attendance interval')
        clock.sleep(.02)
    previous = web(_work(str(uuid4()), start, end), 201)
    collision = _work(str(uuid4()), mid, end)
    signed_x, digest_x = _signed(scope, device, grant, key, collision, capture)
    for invalid in (signed_x | {'unknown': 1}, signed_x | {'expectedVersion': '0'},
                    signed_x | {'expectedVersion': 1}, signed_x | {'capturedAt': '2026-01-01'},
                    signed_x | {'time': collision | {'unknown': 1}},
                    {k: v for k, v in signed_x.items() if k != 'expectedVersion'}):
        deliver(invalid, 400)
    encoded = json.dumps(signed_x, separators=(',', ':'))
    require(raw(encoded[:-1] + ',"expectedVersion":0}', 'application/json') == 400
            and raw(encoded.replace('"requestId":', '"requestId":"' + collision['requestId'] + '","requestId":', 1), 'application/json') == 400
            and raw(encoded.replace('"expectedVersion":', '"ExpectedVersion":', 1), 'application/json') == 400
            and raw(' ' * 65537, 'application/json') == 413 and raw(encoded, 'text/plain') == 415,
            'Strict bounded JSON rejects duplicates, unknown case, excessive bodies and unsupported media')
    for media in ('application/vnd.craftos+json', 'application/json; charset=iso-8859-1',
                  'application/json; charset=utf-8; charset=utf-8', 'application/json; charset=utf-8; charset=iso-8859-1',
                  'application/json; boundary=x', 'application/json; charset=utf-8;', 'application/json, application/json'):
        require(raw(encoded, media) == 415, 'Exact JSON media type rejects alternate or ambiguous parameter/header values')
    duplicate_header_status = raw(encoded, ('application/json', 'application/json; charset=utf-8'))
    require(duplicate_header_status in (400, 415), f'Duplicate wire Content-Type rejected by actual Host (HTTP {duplicate_header_status})')
    for invalid in (signed_x | {'userId': str(uuid4())}, signed_x | {'membershipId': str(uuid4())},
                    signed_x | {'deviceId': str(uuid4())}, signed_x | {'currentRevision': grant['revision'] + 1},
                    signed_x | {'signature': authorize(key, scope, device)['signature']},
                    signed_x | {'time': collision | {'requestId': str(uuid4())}}):
        deliver(invalid, 403)
    shop.call(None, route, method='POST', body=signed_x, expected=401)
    shop.post(route, signed_x, 403)
    for missing in ('timetracking.self.read', 'timetracking.self.write'):
        shop.allow(*offline_rights, *(r for r in OWN_RIGHTS if r != missing))
        deliver(signed_x, 403)
    shop.allow(*offline_rights, *OWN_RIGHTS)
    with ThreadPoolExecutor(4) as pool:
        statuses = list(pool.map(lambda _: deliver(signed_x, None), range(4)))
    require(sorted(statuses) == [200, 200, 200, 201], 'One terminal conflict after concurrent lost responses')
    first = deliver(signed_x, 200)
    require(raw(encoded, 'Application/JSON; charset="UTF-8"') == 200,
            'One valid quoted UTF-8 charset accepts exact JSON and returns the original receipt')
    require(first['state'] == 'conflict' and first['version'] == 0 and first['timesheetId'] is None
            and first['operationId'] == collision['requestId'] and first['digest'] == digest_x,
            'Initial overlapping mobile operation yields a stable terminal conflict, not a timesheet')
    altered_x, _ = _signed(scope, device, grant, key,
                           _work(collision['requestId'], mid + timedelta(microseconds=1), end), capture)
    deliver(altered_x, 409)  # valid proof, changed immutable operation
    web(collision, 409)

    # Ordinary approved time correction removes the initial overlap; the
    # immutable original recording remains and no test deletes history.
    correction_path = own + '/' + previous['id'] + '/corrections'
    change = visit(session, route=correction_path, status=201,
                   body={'requestId': str(uuid4()), 'baseVersion': 0, 'end': mid.isoformat(),
                         'reason': 'Einsatz früher beendet'})
    shop.post(review + '/' + change['id'] + '/decision', {'requestId': str(uuid4()), 'approved': True}, 201)
    effective = visit(session, route=own + '/' + previous['id'])
    require(datetime.fromisoformat(effective['end']) == mid, 'Real approved correction removes the overlap')

    web(collision, 409)
    require(deliver(signed_x, 200) == first, 'Terminal mobile X cannot become a web or mobile booking after correction')
    # The same operation ID remains person-scoped, not a global reservation.
    other = shop.post(own, collision, 201)
    require(other['id'] != previous['id'], 'A different current person has no access to or effect from the original claim')

    replacement = collision | {'requestId': str(uuid4())}
    signed_y, digest_y = _signed(scope, device, grant, key, replacement, capture)
    with ThreadPoolExecutor(4) as pool:
        statuses = list(pool.map(lambda _: deliver(signed_y, None), range(4)))
    require(sorted(statuses) == [200, 200, 200, 201], 'One applied timesheet after concurrent lost responses')
    applied = deliver(signed_y, 200)
    require(applied['state'] == 'applied' and applied['version'] == 1 and applied['timesheetId'] is not None
            and applied['operationId'] == replacement['requestId'] and applied['digest'] == digest_y,
            'Only explicit new operation Y applies exactly once')
    require(deliver(signed_y, 200) == applied and web(replacement, 200)['id'] == applied['timesheetId'],
            'Mobile replay and existing matched own web replay confirm the same original time without duplicate')
    altered_y, _ = _signed(scope, device, grant, key,
                           _work(replacement['requestId'], mid + timedelta(microseconds=1), end), capture)
    deliver(altered_y, 409)
    web(_work(replacement['requestId'], mid + timedelta(microseconds=1), end), 409)
    direct = _work(str(uuid4()), end, end + timedelta(milliseconds=1))
    web(direct, 201)
    signed_direct, _ = _signed(scope, device, grant, key, direct, capture + timedelta(milliseconds=2))
    denied = deliver(signed_direct, 409)
    require(not isinstance(denied, dict) or not {'operationId', 'timesheetId', 'state'}.intersection(denied),
            'A direct-web collision does not disclose or manufacture a mobile receipt')
    require(len(visit(session, route=own)['items']) == 3,
            'Exactly three own sheets: original corrected, applied new Y and direct web; no mobile conflict duplicates')
    return (replacement, capture, applied), [item[field] for item in (signed_x, signed_y, signed_direct, altered_x, altered_y)
                                             for field in ('publicKey', 'signature')]


def verify_mobile_attendance(base, accounts, sql, require, hold_writes):
    shop = Staffing(base, accounts, 'Montage · Offline-Anwesenheit')
    call = shop.call
    # Staffing starts with exactly the owner and dev peer. Capture the owner
    # before adding a third real account; never choose an arbitrary other member.
    owner_member = next(member['membershipId'] for member in call('a', shop.staff)['workplace']['accounts']
                        if member['membershipId'] != shop.member)
    handle = 'anwesenheit.' + uuid4().hex[:12]
    shop.peer = call('a', collection='users', method='POST', expected=201,
                     body={'handle': handle, 'displayName': 'Test Anwesenheit'})['id']
    code = call('a', '/' + shop.peer + '/activation', collection='users', method='POST')['code']
    phrase = secrets.token_urlsafe(28)
    login = {'password': phrase, 'device': 'Lokale Anwesenheit'}
    activation = call(None, '/activate', collection='auth', method='POST', body=login | {'code': code})
    private_values = [phrase, code, activation['access']]
    revision = call('a', shop.root)['revision']
    call('a', shop.root + '/members/' + shop.peer + f'?revision={revision}', method='PUT')
    shop.member = next(m['membershipId'] for m in call('a', shop.permissions)['members'] if m['userId'] == shop.peer)
    call('a', shop.organization + '/members/' + shop.peer, method='PUT', body={'revision': call('a', shop.organization)['revision']})
    shop.allow(*OFFLINE_RIGHTS, *OWN_RIGHTS)
    person = shop.add('MA-01', 'Test Anwesenheit', 'Montage', changeAccount=True, membershipId=shop.member)
    path = shop.root + '/identity/companies/' + shop.company + '/offline-access'
    route = shop.root + '/time-tracking/companies/' + shop.company + '/me/mobile-attendance'

    def signin():
        session = call(None, '/login', collection='auth', method='POST', body=login | {'handle': handle})
        private_values.append(session['access'])
        return session

    def visit(session, suffix='', body=None, status=200, route=path, timeout=5):
        return call(None, route + suffix, access=session['access'], expected=status,
                    method='POST' if body is not None else 'GET', body=body, timeout=timeout)

    first = signin()
    scope = visit(first)['scope']
    device = str(uuid4())
    key = ec.generate_private_key(ec.SECP256R1())
    issue = '/' + device + '/authorizations'

    def grant(session, grant_scope, expected):
        command = authorize(key, grant_scope, device, expected)
        private_values.extend([command['publicKey'], command['signature']])
        return visit(session, issue, command)['grant']

    def deliver(session, body, status, *, timeout=5):
        return visit(session, route=route, body=body, status=status, timeout=timeout)

    def raw(text, media):
        if isinstance(media, tuple):
            # http.client emits these as separate wire header fields; a normal
            # dictionary would silently discard duplicates before the test.
            url = urlsplit(base)
            data = text.encode()
            with contextlib.closing(HTTPConnection(url.hostname, url.port, timeout=5)) as connection:
                connection.putrequest('POST', '/api/v1/tenants' + route, skip_accept_encoding=True)
                connection.putheader('Authorization', 'Bearer ' + first['access'])
                for value in media:
                    connection.putheader('Content-Type', value)
                connection.putheader('Content-Length', str(len(data)))
                connection.endheaders(data)
                response = connection.getresponse()
                response.read()
                return response.status
        headers = {'Content-Type': media, 'Authorization': 'Bearer ' + first['access']}
        request = Request(base + '/api/v1/tenants' + route, data=text.encode(), headers=headers, method='POST')
        try:
            response = build_opener(ProxyHandler({})).open(request, timeout=5)
        except HTTPError as error:
            response = error
        with response:
            return response.status

    first_grant = grant(first, scope, 0)
    token = call(None, shop.root + '/tokens', access=first['access'], body={'name': 'Probe', 'hours': 1}, method='POST')
    private_values.append(token['secret'])
    deliver({'access': token['secret']}, {}, 403)
    (original, captured, original_receipt), proofs = verify_mobile_claims(shop, first, scope, device, first_grant, key, visit,
        lambda body, status: deliver(first, body, status), raw, require, OFFLINE_RIGHTS, route, owner_member)
    private_values.extend(proofs)

    def next_time(session, current_grant):
        # Real server-clock window; not a simulated device clock or expiry.
        info = visit(session)
        now = datetime.fromisoformat(info['serverTime'])
        start = max(now, datetime.fromisoformat(current_grant['recordedAt'])) + timedelta(milliseconds=1)
        end = start + timedelta(milliseconds=2)
        captured_at = end + timedelta(milliseconds=1)
        deadline = clock.monotonic() + 3
        while datetime.fromisoformat(visit(session)['serverTime']) <= captured_at:
            if clock.monotonic() >= deadline:
                raise RuntimeError('Real server clock did not pass the synthetic attendance interval')
            clock.sleep(.02)
        return _work(str(uuid4()), start, end), captured_at

    def signed(current_scope, capture_grant, current_grant, attendance, captured_at):
        payload, digest = _signed(current_scope, device, capture_grant, key, attendance, captured_at,
                                  current_revision=current_grant['revision'])
        private_values.extend([payload['publicKey'], payload['signature']])
        return payload, digest

    pending, pending_at = next_time(first, first_grant)
    # Isolated synthetic ordinary online expiry. No revoked_at change, no
    # device-grant extension, no system clock change. The capture is original.
    sql(f"UPDATE identity.access_grant SET expires_at=clock_timestamp() WHERE id='{first['sessionId']}' AND revoked_at IS NULL")
    require(sql(f"SELECT count(*) FROM identity.access_grant WHERE id='{first['sessionId']}' AND expires_at <= clock_timestamp() AND revoked_at IS NULL").stdout.strip() == '1',
            'Synthetic ordinary expiry is not a revocation')
    deliver(first, {}, 401)
    second = signin()
    scope2 = visit(second)['scope']
    second_grant = grant(second, scope2, 1)
    restored, digest = signed(scope2, first_grant, second_grant, pending, pending_at)
    actual = deliver(second, restored, 201)
    require(actual['state'] == 'applied' and actual['digest'] == digest and actual['captureRevision'] == 1,
            'Same-key fresh online grant delivers eligible original capture after ordinary login expiry')
    replay, _ = signed(scope2, first_grant, second_grant, original, captured)
    require(deliver(second, replay, 200) == original_receipt,
            'Ordinary expiry does not change original applied receipt or operation digest')

    pending2, pending2_at = next_time(second, second_grant)
    applied2, applied2_at = next_time(second, second_grant)
    payload2, _ = signed(scope2, second_grant, second_grant, applied2, applied2_at)
    require(deliver(second, payload2, 201)['state'] == 'applied', 'Current second grant can create its own receipt')
    third = signin()
    call(None, '/' + second['sessionId'], collection='sessions', method='DELETE', access=third['access'], expected=204)
    scope3 = visit(third)['scope']
    third_grant = grant(third, scope3, 2)
    denied, _ = signed(scope3, second_grant, third_grant, pending2, pending2_at)
    denied_replay, _ = signed(scope3, second_grant, third_grant, applied2, applied2_at)
    deliver(third, denied, 403)
    deliver(third, denied_replay, 403)
    require(sql(f"SELECT count(*) FROM time_tracking.mobile_attendance_receipt WHERE operation_id='{pending2['requestId']}'").stdout.strip() == '0',
            'Explicit capture-session revoke blocks first delivery and receipt replay despite same-key new grant')

    fresh, fresh_at = next_time(third, third_grant)
    fresh_other = fresh | {'requestId': str(uuid4())}
    candidates = [signed(scope3, third_grant, third_grant, time, fresh_at)[0] for time in (fresh, fresh_other)]
    with ThreadPoolExecutor(2) as pool:
        outcomes = list(pool.map(lambda body: deliver(third, body, 201), candidates))
    require(sorted(value['state'] for value in outcomes) == ['applied', 'conflict'],
            'Two distinct current operations serialize: one new time, one terminal conflict')
    accepted = candidates[next(i for i, value in enumerate(outcomes) if value['state'] == 'applied')]
    pending3, pending3_at = next_time(third, third_grant)
    pending_retired, _ = signed(scope3, third_grant, third_grant, pending3, pending3_at)

    def transfer(row, branch, team):
        details = {name: row[name] for name in ('name', 'job', 'active')}
        return shop.post(shop.staff + '/' + row['id'], {'revision': row['revision'],
                         'details': details | {'branchId': branch, 'teamId': team}})
    person = transfer(person, shop.other, None)
    deliver(third, pending_retired, 403)
    deliver(third, accepted, 403)
    person = transfer(person, shop.branch, shop.team)
    deliver(third, pending_retired, 403)
    deliver(third, accepted, 403)
    require(sql(f"SELECT count(*) FROM time_tracking.mobile_attendance_receipt WHERE operation_id='{pending3['requestId']}'").stdout.strip() == '0',
            'Current workplace change and transfer back cannot revive old pending or applied receipt access')
    visit(third, '/' + device + '/revocations', {'requestId': str(uuid4()), 'revision': 3})
    deliver(third, pending_retired, 403)
    deliver(third, accepted, 403)
    require(sql(f"SELECT count(*) FROM time_tracking.mobile_attendance_receipt WHERE operation_id='{pending3['requestId']}'").stdout.strip() == '0',
            'Retired device cannot first-deliver or recover an old receipt')
    counts = sql(f"""SELECT count(*), count(timesheet_id), count(*) FILTER (WHERE timesheet_id IS NULL)
        FROM time_tracking.mobile_attendance_receipt WHERE tenant_id='{scope['tenantId']}' AND company_id='{scope['companyId']}'""").stdout.strip()
    require(counts == '6|4|2' and
            sql(f"SELECT count(*) FROM time_tracking.mobile_attendance_conflict_claim WHERE tenant_id='{scope['tenantId']}' AND company_id='{scope['companyId']}'").stdout.strip() == '2',
            'Exactly four original applied receipts and two terminal claims; denied operations never create receipts')
    private_values.extend(verify_scoped_ticks(shop, signin, visit, deliver, sql, require, person))
    private_values.extend(verify_expiry_after_wait(person, signin, visit, deliver, next_time, sql, require, hold_writes))
    private_values.extend(verify_role_withdrawal_order(shop, person, signin, visit, deliver, next_time, sql, require, hold_writes))
    return tuple(private_values)


def verify_scoped_ticks(shop, signin, visit, deliver, sql, require, primary_person):
    """Two genuine personal accounts, two fresh devices of the first account.
    This proof is deliberately after the original fixture's exact counts and
    workplace/revocation checks. Only ordinary synthetic API setup is used.
    """
    call = shop.call
    handle = 'anwesenheit.zweit.' + uuid4().hex[:12]
    peer = call('a', collection='users', method='POST', expected=201,
                body={'handle': handle, 'displayName': 'Test Anwesenheit Zweit'})['id']
    code = call('a', '/' + peer + '/activation', collection='users', method='POST')['code']
    phrase = secrets.token_urlsafe(28)
    login = {'password': phrase, 'device': 'Lokale Zweitprobe'}
    activation = call(None, '/activate', collection='auth', method='POST', body=login | {'code': code})
    private_values = [phrase, code, activation['access']]
    revision = call('a', shop.root)['revision']
    call('a', shop.root + '/members/' + peer + f'?revision={revision}', method='PUT')
    member = next(m['membershipId'] for m in call('a', shop.permissions)['members'] if m['userId'] == peer)
    call('a', shop.organization + '/members/' + peer, method='PUT',
         body={'revision': call('a', shop.organization)['revision']})
    call('a', shop.permissions + '/members/' + peer, method='PUT', body={
        'membershipId': member, 'revision': call('a', shop.permissions)['revision'],
        'roleIds': [], 'allow': [*OFFLINE_RIGHTS, *OWN_RIGHTS], 'deny': []})
    secondary_person = shop.add('MA-329', 'Test Anwesenheit Zweit', 'Montage',
                                changeAccount=True, membershipId=member)
    secondary_session = call(None, '/login', collection='auth', method='POST', body=login | {'handle': handle})
    private_values.append(secondary_session['access'])

    def provision(session):
        scope = visit(session)['scope']
        device = str(uuid4())
        key = ec.generate_private_key(ec.SECP256R1())
        command = authorize(key, scope, device)
        private_values.extend([command['publicKey'], command['signature']])
        grant = visit(session, '/' + device + '/authorizations', command)['grant']
        require(grant['revision'] == 1, 'Fresh synthetic device grants have original revision one')
        return session, scope, device, grant, key

    first = provision(signin())
    second = provision(signin())
    other = provision(secondary_session)
    require(first[1]['userId'] == second[1]['userId'] != other[1]['userId']
            and first[1]['membershipId'] == second[1]['membershipId'] != other[1]['membershipId']
            and first[1]['tenantId'] == second[1]['tenantId'] == other[1]['tenantId']
            and first[1]['companyId'] == second[1]['companyId'] == other[1]['companyId']
            and len({row[1]['sessionId'] for row in (first, second, other)}) == 3
            and len({row[2] for row in (first, second, other)}) == 3,
            'Two independent permitted personal accounts and three distinct fresh device histories')
    # Both accounts and both primary devices already have real grants. This
    # short future window is passed by the real server clock before delivery.
    anchor = max(datetime.fromisoformat(row[3]['recordedAt']) for row in (first, second, other))
    anchor = max(anchor, datetime.fromisoformat(visit(first[0])['serverTime'])) + timedelta(milliseconds=1)
    anchor = anchor.astimezone(timezone.utc)
    prefix, offset = anchor.isoformat(timespec='microseconds').rsplit('+', 1)
    start, middle, end = (prefix + str(tick) + '+' + offset for tick in (0, 1, 2))
    capture = anchor + timedelta(milliseconds=1)
    deadline = clock.monotonic() + 3
    while datetime.fromisoformat(visit(first[0])['serverTime']) <= capture:
        if clock.monotonic() >= deadline:
            raise RuntimeError('Real server clock did not pass the scoped tick interval')
        clock.sleep(.02)
    require(_ticks(middle) - _ticks(start) == _ticks(end) - _ticks(middle) == 1,
            'Exact canonical adjacent nonzero 100ns UTC intervals')

    def body(operation, begin, finish):
        return {'requestId': operation, 'start': begin, 'end': finish,
                'intervals': [{'kind': 'Work', 'start': begin, 'end': finish}]}

    def sign(profile, time):
        session, scope, device, grant, key = profile
        payload, digest = _signed(scope, device, grant, key, time, capture)
        private_values.extend([payload['publicKey'], payload['signature']])
        return payload, digest

    shared = body(str(uuid4()), start, middle)
    adjacent = body(str(uuid4()), middle, end)
    original, digest = sign(first, shared)
    receipt = deliver(first[0], original, 201)
    require(receipt['state'] == 'applied' and receipt['digest'] == digest
            and receipt['operationId'] == shared['requestId'] and receipt['deviceId'] == first[2]
            and receipt['userId'] == first[1]['userId'] and receipt['membershipId'] == first[1]['membershipId']
            and receipt['captureRevision'] == 1 and receipt['version'] == 1 and receipt['timesheetId'] is not None,
            'First own 100ns mobile operation applies with exact account/device binding')

    # A foreign transport proof cannot replay the first device's receipt.
    deliver(second[0], original, 403)
    deliver(other[0], original, 403)
    same_person_collision, _ = sign(second, shared)
    denied = deliver(second[0], same_person_collision, 409)
    require(not isinstance(denied, dict) or not {'operationId', 'timesheetId', 'state', 'digest'}.intersection(denied),
            'Same person second device cannot adopt or disclose the first device receipt')
    own = shop.root + '/time-tracking/companies/' + shop.company + '/me/timesheets'
    visit(other[0], route=own + '/' + receipt['timesheetId'], status=404)
    require(not visit(other[0], route=own)['items'], 'Second account has no foreign own-time rows')

    second_body, second_digest = sign(second, adjacent)
    second_receipt = deliver(second[0], second_body, 201)
    require(second_receipt['state'] == 'applied' and second_receipt['digest'] == second_digest
            and second_receipt['deviceId'] == second[2] and second_receipt['operationId'] == adjacent['requestId']
            and second_receipt['timesheetId'] != receipt['timesheetId'],
            'Second device applies exactly adjacent 100ns interval without overlap')

    # Operation IDs are employee-scoped, not globally reserved. A separately
    # authorized other account may create its OWN operation under the same UUID.
    foreign_body, foreign_digest = sign(other, shared)
    foreign = deliver(other[0], foreign_body, 201)
    require(foreign['state'] == 'applied' and foreign['digest'] == foreign_digest != digest
            and foreign['operationId'] == shared['requestId'] and foreign['deviceId'] == other[2]
            and foreign['userId'] == other[1]['userId'] and foreign['membershipId'] == other[1]['membershipId']
            and foreign['timesheetId'] not in (receipt['timesheetId'], second_receipt['timesheetId']),
            'Same operation UUID across two permitted employees creates independent receipts')
    require(deliver(first[0], original, 200) == receipt
            and deliver(second[0], second_body, 200) == second_receipt
            and deliver(other[0], foreign_body, 200) == foreign,
            'Exact own replay from each independent device returns only its original receipt')
    visit(first[0], route=own + '/' + foreign['timesheetId'], status=404)

    for profile, result, time in ((first, receipt, shared), (second, second_receipt, adjacent), (other, foreign, shared)):
        sheet = visit(profile[0], route=own + '/' + result['timesheetId'])
        require(_ticks(sheet['start']) == _ticks(time['start']) and _ticks(sheet['end']) == _ticks(time['end'])
                and sheet['totalsTicks'] == {'work': '1', 'travel': '0', 'break': '0'}
                and len(sheet['intervals']) == 1 and sheet['intervals'][0]['kind'] == 'Work'
                and _ticks(sheet['intervals'][0]['start']) == _ticks(time['start'])
                and _ticks(sheet['intervals'][0]['end']) == _ticks(time['end']),
                'Actual own HTTP readback preserves the exact single 100ns work tick')
    tenant, company = (str(UUID(first[1][name])) for name in ('tenantId', 'companyId'))
    operation, next_operation = (str(UUID(row['requestId'])) for row in (shared, adjacent))
    people = [str(UUID(row['id'])) for row in (primary_person, secondary_person)]
    scope_filter = f"tenant_id='{tenant}' AND company_id='{company}' AND operation_id IN ('{operation}', '{next_operation}')"
    expected = {(people[0], operation, first[2], receipt['timesheetId']),
                (people[0], next_operation, second[2], second_receipt['timesheetId']),
                (people[1], operation, other[2], foreign['timesheetId'])}
    actual = sql(f"""SELECT employee_id, operation_id, device_id, timesheet_id
        FROM time_tracking.mobile_attendance_receipt WHERE {scope_filter}""").stdout.strip()
    require(set(tuple(line.split('|')) for line in actual.splitlines()) == expected
            and len(actual.splitlines()) == 3
            and sql(f"SELECT count(*) FROM time_tracking.mobile_attendance_conflict_claim WHERE {scope_filter}").stdout.strip() == '0',
            'Exactly three independently bound persisted receipts and zero claims for these two operation IDs')
    return private_values


def verify_expiry_after_wait(person, signin, visit, deliver, next_time, sql, require, hold_writes):
    """Actual ordinary session expiry after the real person-lock wait.

    The synthetic database fixture shortens only the actual personal session
    expiry exactly as the earlier ordinary-expiry test does. No revocation,
    permission change, backdated grant or system clock change is simulated.
    """
    first = signin()
    scope = visit(first)['scope']
    device = str(uuid4())
    key = ec.generate_private_key(ec.SECP256R1())
    private_values = []

    def authorize_device(session, current_scope, expected):
        command = authorize(key, current_scope, device, expected)
        private_values.extend([command['publicKey'], command['signature']])
        return visit(session, '/' + device + '/authorizations', command)['grant']

    grant = authorize_device(first, scope, 0)
    require(grant['revision'] == 1, 'Fresh expiry-wait device has an original grant')
    time, captured = next_time(first, grant)
    body, digest = _signed(scope, device, grant, key, time, captured)
    private_values.extend([body['publicKey'], body['signature']])
    tenant, company, employee = (UUID(value) for value in (scope['tenantId'], scope['companyId'], person['id']))
    operation = str(UUID(time['requestId']))
    session_id = str(UUID(first['sessionId']))
    lock_key = f'{tenant.hex}/{company.hex}/{employee.hex}'

    def waiting():
        # A waiter is counted only if the matching two-int advisory lock
        # actually has a granted holder in this disposable database and
        # PostgreSQL itself says that holder blocks this specific waiter.
        return sql(f"""SELECT count(*) FROM pg_catalog.pg_locks w
            JOIN pg_catalog.pg_locks h ON h.locktype=w.locktype AND h.database=w.database
                AND h.classid=w.classid AND h.objid=w.objid AND h.objsubid=w.objsubid
                AND h.granted AND h.pid=ANY(pg_catalog.pg_blocking_pids(w.pid))
            WHERE w.locktype='advisory' AND NOT w.granted AND w.objsubid=2
                AND w.database=(SELECT oid FROM pg_catalog.pg_database WHERE datname=current_database())
                AND w.classid=hashtext('craftos.time_tracking')::oid
                AND w.objid=hashtext('{lock_key}')::oid""").stdout.strip()

    def counts():
        bound = f"tenant_id='{tenant}' AND company_id='{company}' AND employee_id='{employee}'"
        return sql(f"""SELECT
            (SELECT count(*) FROM time_tracking.mobile_attendance_receipt WHERE {bound} AND operation_id='{operation}'),
            (SELECT count(*) FROM time_tracking.mobile_attendance_conflict_claim WHERE {bound} AND operation_id='{operation}'),
            (SELECT count(*) FROM time_tracking.timesheet WHERE {bound} AND request_id='{operation}')""").stdout.strip()

    # The existing helper owns a bounded independent disposable lock holder;
    # always exit its context before waiting for the HTTP future to finish.
    # No sleep is used as evidence: PostgreSQL reports the exact blocker.
    with ThreadPoolExecutor(1) as pool:
        with hold_writes(lock_key):
            future = pool.submit(deliver, first, body, 401)
            deadline = clock.monotonic() + 3
            while waiting() != '1':
                if future.done() or clock.monotonic() >= deadline:
                    raise RuntimeError('Expected an actual blocked mobile person-lock waiter')
                clock.sleep(.02)
            require(not future.done() and counts() == '0|0|0',
                    'Actual signed delivery is waiting on its own person lock before any receipt or time write')
            sql(f"UPDATE identity.access_grant SET expires_at=clock_timestamp() WHERE id='{session_id}' AND revoked_at IS NULL AND expires_at>clock_timestamp()")
            require(sql(f"SELECT count(*) FROM identity.access_grant WHERE id='{session_id}' AND expires_at<=clock_timestamp() AND revoked_at IS NULL").stdout.strip() == '1'
                    and waiting() == '1' and not future.done(),
                    'Original personal session actually expires while the signed delivery remains blocked')
        future.result(timeout=6)  # Actual HTTP must have returned exactly 401.
    require(counts() == '0|0|0', 'Post-wait 401 leaves no receipt, conflict claim or timesheet for the operation')

    # The original capture is unchanged. Ordinary expiry does not revoke it;
    # a real same-key fresh login and next grant must authorize delivery.
    second = signin()
    next_scope = visit(second)['scope']
    require(all(next_scope[field] == scope[field] for field in ('tenantId', 'companyId', 'userId', 'membershipId'))
            and next_scope['sessionId'] != scope['sessionId'],
            'Fresh personal login retains exact scope without reusing the expired session')
    renewed = authorize_device(second, next_scope, 1)
    require(renewed['revision'] == 2, 'Same existing device and key receive a fresh second grant')
    retry, retry_digest = _signed(next_scope, device, grant, key, time, captured,
                                  current_revision=renewed['revision'])
    private_values.extend([retry['publicKey'], retry['signature']])
    require(retry_digest == digest and retry['captureRevision'] == 1 and retry['currentRevision'] == 2,
            'Renewal changes only transport authorization; the original capture digest remains immutable')
    receipt = deliver(second, retry, 201)
    require(receipt['state'] == 'applied' and receipt['version'] == 1 and receipt['digest'] == digest
            and receipt['operationId'] == operation and receipt['deviceId'] == device
            and receipt['captureRevision'] == 1 and receipt['timesheetId'] is not None
            and deliver(second, retry, 200) == receipt and counts() == '1|0|1',
            'Original capture applies exactly once after fresh authorization and replays the same actual receipt')
    return private_values


def verify_role_withdrawal_order(shop, person, signin, visit, deliver, next_time, sql, require, hold_writes):
    """Owner permission removal and mobile delivery serialize on one actual tenant row.

    The test uses normal owner/member APIs. If delivery already holds the
    shared tenant authority, withdrawal cannot retroactively abort that
    authorized write. If withdrawal is queued first, delivery must see the
    reduced permissions and reject without creating any business record.
    """
    call = shop.call
    private_values = []
    tenant = str(UUID(shop.root[1:]))
    company = str(UUID(shop.company))
    employee = str(UUID(person['id']))
    person_key = '/'.join(UUID(value).hex for value in (tenant, company, employee))
    rights = (*OFFLINE_RIGHTS, *OWN_RIGHTS)
    reduced = tuple(right for right in rights if right != 'timetracking.self.write')
    permissions_path = shop.permissions + '/members/' + shop.peer

    def has_permissions(view, expected):
        member = next(row for row in view['members'] if row['membershipId'] == shop.member and row['userId'] == shop.peer)
        return (set(member['allow']) == set(expected) and not member['roleIds'] and not member['deny']
                and set(member['effective']) == set(expected))

    def permission_command():
        current = call('a', shop.permissions)
        # Exact existing synthetic direct allow-list, no roles or broad grants.
        if not has_permissions(current, rights):
            raise RuntimeError('Unexpected prior synthetic permission binding')
        return {'membershipId': shop.member, 'revision': current['revision'], 'roleIds': [],
                'allow': list(reduced), 'deny': []}

    def withdraw(command):
        return call('a', permissions_path, method='PUT', body=command, timeout=12)

    def removed(view):
        return has_permissions(view, reduced)

    def provision():
        session = signin()
        scope = visit(session)['scope']
        if (scope['tenantId'] != tenant or scope['companyId'] != company
                or scope['membershipId'] != shop.member or scope['userId'] != shop.peer):
            raise RuntimeError('Unexpected synthetic mobile scope')
        device = str(uuid4())
        key = ec.generate_private_key(ec.SECP256R1())
        command = authorize(key, scope, device)
        private_values.extend([command['publicKey'], command['signature']])
        grant = visit(session, '/' + device + '/authorizations', command)['grant']
        require(grant['revision'] == 1, 'Fresh role-ordering device has an original grant')
        return session, scope, device, key, grant

    def capture(profile):
        session, scope, device, key, grant = profile
        time, captured = next_time(session, grant)
        payload, digest = _signed(scope, device, grant, key, time, captured)
        private_values.extend([payload['publicKey'], payload['signature']])
        return payload, digest

    def counts(payload):
        operation = str(UUID(payload['time']['requestId']))
        bound = f"tenant_id='{tenant}' AND company_id='{company}' AND employee_id='{employee}'"
        return sql(f"""SELECT
            (SELECT count(*) FROM time_tracking.mobile_attendance_receipt WHERE {bound} AND operation_id='{operation}'),
            (SELECT count(*) FROM time_tracking.mobile_attendance_conflict_claim WHERE {bound} AND operation_id='{operation}'),
            (SELECT count(*) FROM time_tracking.timesheet WHERE {bound} AND request_id='{operation}')""").stdout.strip()

    def persisted(payload, receipt):
        operation = str(UUID(payload['time']['requestId']))
        return (sql(f"""SELECT digest, timesheet_id FROM time_tracking.mobile_attendance_receipt
            WHERE tenant_id='{tenant}' AND company_id='{company}' AND employee_id='{employee}'
                AND operation_id='{operation}'""").stdout.strip() == f"{receipt['digest']}|{receipt['timesheetId']}")

    def person_waiting():
        return sql(f"""SELECT count(*) FROM pg_catalog.pg_locks w
            JOIN pg_catalog.pg_locks h ON h.locktype=w.locktype AND h.database=w.database
                AND h.classid=w.classid AND h.objid=w.objid AND h.objsubid=w.objsubid
                AND h.granted AND h.pid=ANY(pg_catalog.pg_blocking_pids(w.pid))
            WHERE w.locktype='advisory' AND NOT w.granted AND w.objsubid=2
                AND w.database=(SELECT oid FROM pg_catalog.pg_database WHERE datname=current_database())
                AND w.classid=hashtext('craftos.time_tracking')::oid
                AND w.objid=hashtext('{person_key}')::oid""").stdout.strip() == '1'

    def tenant_waiting(*, both=False):
        # Observe heavyweight tuple locks for this exact existing tenant row,
        # not query text or arbitrary activity. PostgreSQL maps FOR UPDATE to
        # AccessExclusiveLock and FOR SHARE to RowShareLock at tuple scope (PG18.7).
        # Reverse ordering additionally requires the reader to be blocked by
        # the already-observed exclusive waiter itself, not just the holder.
        reader = """ AND EXISTS (SELECT FROM waiters reader
                        WHERE reader.mode='RowShareLock' AND owner.pid=ANY(reader.blockers))""" if both else ""
        return sql(f"""WITH target AS (
                SELECT split_part(trim(both '()' FROM ctid::text), ',', 1)::int AS page,
                       split_part(trim(both '()' FROM ctid::text), ',', 2)::int AS tuple
                FROM tenancy.tenant WHERE id='{tenant}'
            ), waiters AS (
                SELECT DISTINCT l.pid, l.mode, pg_catalog.pg_blocking_pids(l.pid) AS blockers
                FROM pg_catalog.pg_locks l JOIN target t ON t.page=l.page AND t.tuple=l.tuple
                WHERE l.locktype='tuple' AND l.relation='tenancy.tenant'::regclass
                    AND l.database=(SELECT oid FROM pg_catalog.pg_database WHERE datname=current_database())
                    AND l.pid IS NOT NULL AND cardinality(pg_catalog.pg_blocking_pids(l.pid))>0
            )
            SELECT count(*) FROM waiters owner WHERE owner.mode='AccessExclusiveLock'{reader}""").stdout.strip() == '1'

    def until(predicate, *futures):
        deadline = clock.monotonic() + 3
        while not predicate():
            if any(future.done() for future in futures) or clock.monotonic() >= deadline:
                raise RuntimeError('Expected observed lock ordering in the synthetic role fixture')
            clock.sleep(.02)
        if any(future.done() for future in futures):
            raise RuntimeError('Synthetic role fixture request finished before lock observation')

    # Delivery first: it holds the shared tenant row while blocked on its
    # own person lock. The ordinary owner PUT cannot overtake that authority.
    first = provision()
    original, digest = capture(first)
    pending, _ = capture(first)
    request = permission_command()  # Read revision before either waiter starts.
    with ThreadPoolExecutor(2) as pool:
        with hold_writes(person_key):
            delivery = pool.submit(deliver, first[0], original, 201, timeout=12)
            until(person_waiting, delivery)
            require(counts(original) == '0|0|0',
                    'Authorized signed delivery actually waits on its own person lock without effects')
            withdrawal = pool.submit(withdraw, request)
            until(tenant_waiting, delivery, withdrawal)
            require(person_waiting() and counts(original) == '0|0|0',
                    'Owner withdrawal is actually blocked on the same tenant tuple while delivery holds authority')
        receipt = delivery.result(timeout=12)
        removed_view = withdrawal.result(timeout=12)
    require(removed(removed_view) and receipt['state'] == 'applied' and receipt['version'] == 1
            and receipt['operationId'] == original['time']['requestId'] and receipt['digest'] == digest
            and receipt['deviceId'] == first[2] and receipt['userId'] == shop.peer
            and receipt['membershipId'] == shop.member and receipt['tenantId'] == tenant
            and receipt['companyId'] == company and receipt['captureRevision'] == 1
            and receipt['timesheetId'] is not None and counts(original) == '1|0|1' and persisted(original, receipt),
            'Already authorized delivery serializes first and the real owner withdrawal commits afterward')
    deliver(first[0], original, 403)
    deliver(first[0], pending, 403)
    require(counts(original) == '1|0|1' and persisted(original, receipt) and counts(pending) == '0|0|0',
            'After withdrawal the original receipt is retained but replay and new pending delivery are denied')

    # Reverse ordering: restore only the original synthetic allow-list, then
    # arrange a new actual grant and signed capture while still authorized.
    # An external disposable transaction holds the exact tenant row; observe
    # the owner permission change queued FIRST and the mobile reader behind it.
    shop.allow(*rights)
    require(has_permissions(call('a', shop.permissions), rights),
            'Owner restores only the original synthetic direct permissions for reverse ordering')
    later = provision()
    denied, _ = capture(later)
    request = permission_command()
    with ThreadPoolExecutor(2) as pool:
        with hold_writes(tenant=tenant):
            withdrawal = pool.submit(withdraw, request)
            until(tenant_waiting, withdrawal)
            require(counts(denied) == '0|0|0',
                    'Owner withdrawal first is actually waiting on the exact tenant tuple')
            delivery = pool.submit(deliver, later[0], denied, 403, timeout=12)
            until(lambda: tenant_waiting(both=True), withdrawal, delivery)
            require(counts(denied) == '0|0|0',
                    'Mobile shared tenant waiter is actually blocked by the earlier owner exclusive waiter')
        removed_view = withdrawal.result(timeout=12)
        delivery.result(timeout=12)
    require(removed(removed_view) and counts(denied) == '0|0|0' and counts(pending) == '0|0|0'
            and counts(original) == '1|0|1' and persisted(original, receipt),
            'Withdrawal first wins before delivery scope and commits no new receipt, claim or timesheet')
    return private_values

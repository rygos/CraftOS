"""Prepared #328 regression; wire only with the real mobile delivery route.

Uses the actual synthetic personal login/device and ordinary correction APIs.
No database deletion, test authority bypass or simulated server receipt.
"""

from base64 import b64encode
from datetime import datetime, timedelta, timezone
from hashlib import sha256
import time as clock
from uuid import uuid4

from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import ec


_EPOCH = datetime(1, 1, 1, tzinfo=timezone.utc)


def _ticks(value):
    delta = datetime.fromisoformat(value).astimezone(timezone.utc) - _EPOCH
    return delta.days * 864_000_000_000 + delta.seconds * 10_000_000 + delta.microseconds * 10


def _work(operation, start, end):
    return {'requestId': operation, 'start': start.isoformat(), 'end': end.isoformat(),
            'intervals': [{'kind': 'Work', 'start': start.isoformat(), 'end': end.isoformat()}]}


def _signed(scope, device, grant, key, time, capture):
    captured = capture.isoformat()
    profile = '/'.join(scope[name] for name in ('tenantId', 'companyId', 'userId', 'membershipId')) + '/' + device
    intervals = time['intervals']
    lines = ['CraftOS mobile own-attendance operation v1', profile,
             f"{time['requestId']}/{grant['revision']}/0",
             f"{_ticks(captured)}/{_ticks(time['start'])}/{_ticks(time['end'])}/{len(intervals)}"]
    lines += [f"{item['kind']}/{_ticks(item['start'])}/{_ticks(item['end'])}" for item in intervals]
    digest = sha256('\n'.join(lines).encode('ascii')).hexdigest().upper()
    proof = f"CraftOS mobile own-attendance delivery v1\n{scope['sessionId']}/{grant['revision']}\n{digest}".encode('ascii')
    return ({'userId': scope['userId'], 'membershipId': scope['membershipId'], 'deviceId': device,
             'captureRevision': grant['revision'], 'currentRevision': grant['revision'], 'expectedVersion': 0,
             'capturedAt': captured, 'time': time,
             'publicKey': b64encode(key.public_key().public_bytes(serialization.Encoding.DER,
                                                                 serialization.PublicFormat.SubjectPublicKeyInfo)).decode(),
             'signature': b64encode(key.sign(proof, ec.ECDSA(hashes.SHA256()))).decode()}, digest)


def verify_mobile_claims(shop, session, scope, device, grant, key, visit, deliver, require, offline_rights):
    """deliver(body, http_status) must call the actual authenticated HTTP endpoint.

    Return the original receipt, not a local fake. The intended endpoint returns
    201 for a first terminal receipt and 200 for its exact replay; a generic
    collision is 409 with no receipt. Call after the real device grant exists,
    before this personal fixture changes any personnel revision.
    """
    own = shop.root + '/time-tracking/companies/' + shop.company + '/me/timesheets'
    review = shop.root + '/time-tracking/companies/' + shop.company + '/corrections'
    owner_member = next(member['membershipId'] for member in shop.call('a', shop.staff)['workplace']['accounts']
                        if member['membershipId'] != shop.member)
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
    first = deliver(signed_x, 201)
    require(first['state'] == 'conflict' and first['version'] == 0 and first['timesheetId'] is None
            and first['operationId'] == collision['requestId'] and first['digest'] == digest_x,
            'Initial overlapping mobile operation yields a stable terminal conflict, not a timesheet')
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
    applied = deliver(signed_y, 201)
    require(applied['state'] == 'applied' and applied['version'] == 1 and applied['timesheetId'] is not None
            and applied['operationId'] == replacement['requestId'] and applied['digest'] == digest_y,
            'Only explicit new operation Y applies exactly once')
    require(deliver(signed_y, 200) == applied and web(replacement, 200)['id'] == applied['timesheetId'],
            'Mobile replay and existing matched own web replay confirm the same original time without duplicate')
    web(_work(replacement['requestId'], mid + timedelta(microseconds=1), end), 409)
    direct = _work(str(uuid4()), end, end + timedelta(milliseconds=1))
    web(direct, 201)
    signed_direct, _ = _signed(scope, device, grant, key, direct, capture + timedelta(milliseconds=2))
    denied = deliver(signed_direct, 409)
    require(not isinstance(denied, dict) or not {'operationId', 'timesheetId', 'state'}.intersection(denied),
            'A direct-web collision does not disclose or manufacture a mobile receipt')
    require(len(visit(session, route=own)['items']) == 3,
            'Exactly three own sheets: original corrected, applied new Y and direct web; no mobile conflict duplicates')

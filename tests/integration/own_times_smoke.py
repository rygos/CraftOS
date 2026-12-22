"""Own time recordings through the migrated host with synthetic memberships."""

from concurrent.futures import ThreadPoolExecutor
from uuid import uuid4

from staffing_fixture import Staffing


READ = 'timetracking.self.read'
WRITE = 'timetracking.self.write'


def verify_own_times(base, accounts, require):
    shop = Staffing(base, accounts, 'Zeiterfassung · Testwerk')
    call = shop.call
    path = shop.root + '/time-tracking/companies/' + shop.company + '/me/timesheets'

    def work(start, end):
        return {'requestId': str(uuid4()), 'start': start, 'end': end,
                'intervals': [{'kind': 'Work', 'start': start, 'end': end}]}

    def record(body, status=201, account='b'):
        return shop.post(path, body, status, account)

    start = '2026-10-25T02:30:00+02:00'
    switch = '2026-10-25T02:30:00+01:00'
    end = '2026-10-25T02:45:00+01:00'
    body = work(start, switch)
    body['end'] = end
    body['intervals'] += [
        {'kind': 'Travel', 'start': switch, 'end': '2026-10-25T02:30:00.0000001+01:00'},
        {'kind': 'Break', 'start': '2026-10-25T02:35:00+01:00', 'end': end}]
    call(None, path, expected=401)
    call('a', path, expected=403)
    record(body, 403, 'a')
    shop.allow('personnel.staff.read', 'scheduling.personal.read')
    call('b', path, expected=403)
    shop.allow(READ, WRITE)
    call('b', path, expected=403)
    shop.crew()
    shop.allow(WRITE)
    record(body, 403)
    shop.allow(READ)
    require(call('b', path) == {'items': [], 'next': None, 'canRecord': False},
            'A mapped reader sees only the empty personal list')
    record(body, 403)
    shop.allow(READ, WRITE)
    other = shop.post(shop.root + '/organization/companies', {
        'revision': 8, 'name': 'Zweites Werk', 'legalForm': 'KG', 'seat': 'Ulm'})['selected']['id']
    outside = path.replace(shop.company, other)
    call('b', outside, expected=404)
    shop.post(outside, body, 404, 'b')
    foreign = shop.post('', {'name': 'Getrennter Betrieb', 'requestId': str(uuid4())}, 201)
    call('b', path.replace(shop.root, '/' + foreign['id']), expected=404)

    record(body | {'employeeId': shop.lead['id']}, 400)
    record(body | {'start': '2026-10-25T02:30:00'}, 400)
    record(body | {'end': '2026-10-25T02:45:00.00000001+01:00'}, 400)
    record(body | {'intervals': []}, 400)
    with ThreadPoolExecutor(6) as pool:
        statuses = list(pool.map(lambda _: record(body, None), range(6)))
    require(sorted(statuses) == [200] * 5 + [201], 'Six parallel requests create one complete recording')
    sheet = record(body | {'start': '2026-10-25T00:30:00Z'}, 200)
    detail = path + '/' + sheet['id']
    require(set(sheet) == {'id', 'start', 'end', 'intervals', 'totalsTicks'}
            and sheet['start'] == '2026-10-25T00:30:00Z' and sheet['end'] == '2026-10-25T01:45:00Z'
            and sheet['intervals'][1]['end'] == '2026-10-25T01:30:00.0000001Z'
            and sheet['totalsTicks'] == {'work': '36000000000', 'travel': '1', 'break': '6000000000'},
            'The autumn hour, tick, gap and break are preserved in UTC')
    record(body | {'intervals': list(reversed(body['intervals']))}, 409)
    record(work('2026-10-25T01:31:00Z', '2026-10-25T01:32:00Z'), 409)
    require(call('b', detail) == sheet and len(call('b', path)['items']) == 1,
            'Rejected repeats and overlaps leave the original unchanged')
    record(work(end, '2026-10-25T02:00:00Z'))
    candidates = [work('2027-01-04T23:00:00Z', '2027-01-05T00:00:00.0000001Z'),
                  work('2027-01-05T00:00:00Z', '2027-01-05T00:30:00Z')]
    with ThreadPoolExecutor(2) as pool:
        statuses = list(pool.map(lambda item: record(item, None), candidates))
    require(sorted(statuses) == [201, 409] and len(call('b', path)['items']) == 3,
            'Adjacent sheets are allowed. One tick of overlap has exactly one winner')

    shop.allow(READ)
    record(body, 403)
    require(call('b', detail) == sheet, 'Read access still works after removal of the write grant')
    shop.allow(READ, WRITE)
    owner = next(a['membershipId'] for a in call('a', shop.staff)['workplace']['accounts']
                 if a['membershipId'] != shop.member)
    shop.add('NH-045', 'Robin Wester', 'Montage', membershipId=owner, changeAccount=True)
    call('a', detail, expected=404)
    separate = record(body, 201, 'a')
    require(separate['id'] != sheet['id'], 'A mapped owner records time only in a distinct personal scope')

    def revise(person, **changes):
        details = {k: person[k] for k in ('name', 'job', 'branchId', 'teamId', 'active')}
        return shop.post(shop.staff + '/' + person['id'],
                         {'revision': person['revision'], 'details': details | changes})

    inactive = revise(shop.lead, active=False)
    call('b', detail, expected=403)
    record(body, 403)
    revise(inactive, membershipId=None, changeAccount=True)
    revise(shop.second, membershipId=shop.member, changeAccount=True)
    call('b', detail, expected=404)
    require(not call('b', path)['items'] and call('b', shop.root + '/workspace')['ownTimes'],
            'Reassignment changes the accessible employee and leaves an empty list for the browser')

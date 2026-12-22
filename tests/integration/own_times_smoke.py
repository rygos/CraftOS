"""Own time recordings through the migrated host with synthetic memberships."""

from concurrent.futures import ThreadPoolExecutor
import time
from uuid import UUID, uuid4

from staffing_fixture import Staffing


READ = 'timetracking.self.read'
WRITE = 'timetracking.self.write'


def verify_own_times(base, accounts, sql, require, hold_writes):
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
    shop.post(shop.staff, {'number': 'NH-046', 'details': {
        'name': 'Avery West', 'job': 'Montage', 'active': True,
        'membershipId': shop.member, 'changeAccount': True}}, 409)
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
    company_grant = shop.organization + '/members/' + shop.peer
    revision = call('a', shop.organization)['revision']
    withdrawn = call('a', company_grant, method='DELETE', body={'revision': revision})
    call('b', detail, expected=404)
    record(body, 404)
    call('a', company_grant, method='PUT', body={'revision': withdrawn['revision']})
    require(record(body, 200) == sheet, 'An identical retry still requires a current company grant')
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

    staff = UUID(shop.root[1:]).hex + '/' + UUID(shop.company).hex

    def wait_for_queue(count):
        deadline = time.monotonic() + 2
        while time.monotonic() < deadline:
            waiting = sql("SELECT count(*) FROM pg_locks WHERE locktype='advisory' AND NOT granted "
                          f"AND classid=hashtext('craftos.personnel')::oid AND objid=hashtext('{staff}')::oid")
            if waiting.stdout.strip() == str(count):
                return
            time.sleep(.05)
        raise RuntimeError('Staff assignment and recording did not queue in the expected order')

    # Hold only this test company's lock. Let a real HR revision commit first, then
    # verify the waiting HTTP request checks the latest assignment before writing.
    pending = work('2027-01-06T08:00:00Z', '2027-01-06T09:00:00Z')
    with ThreadPoolExecutor(2) as pool:
        with hold_writes(staff):
            change = pool.submit(revise, shop.lead, active=False)
            wait_for_queue(1)
            queued = pool.submit(record, pending, None)
            wait_for_queue(2)
        inactive = change.result()
        require(queued.result() == 403, 'Recording waits for HR and declines the deactivated assignment')
    call('b', detail, expected=403)
    record(body, 403)
    active = revise(inactive, active=True)
    require(len(call('b', path)['items']) == 3, 'No stale recording appears after reactivation')
    inactive = revise(active, active=False)
    revise(inactive, membershipId=None, changeAccount=True)
    revise(shop.second, membershipId=shop.member, changeAccount=True)
    call('b', detail, expected=404)
    require(not call('b', path)['items'] and call('b', shop.root + '/workspace')['ownTimes'],
            'Reassignment changes the accessible employee and leaves an empty list for the browser')
    require(sql('SELECT time_tracking.own_grants_ok(), (SELECT count(*) FROM time_tracking.timesheet), '
                '(SELECT count(*) FROM time_tracking.time_entry)', 'craftos_host_runtime').stdout.strip() == 't|0|0',
            'The runtime sees no personal records outside a scoped transaction')

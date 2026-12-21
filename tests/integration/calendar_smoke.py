from concurrent.futures import ThreadPoolExecutor
from json import dumps
from uuid import uuid4

from schedule_fixture import Schedule


def verify_calendar(base, accounts, sql, require):
    shop = Schedule(base, accounts)
    call, calendar = shop.call, shop.calendar
    call(None, calendar, expected=401)
    call('b', calendar, expected=403)
    call('b', shop.planning + '/access', expected=403)
    call('a', calendar.replace(shop.company, str(uuid4())), expected=403)
    require(not call('b', shop.root + '/workspace')['calendar'], 'No calendar access without a grant')
    shop.allow('scheduling.personal.read', 'scheduling.personal.edit')
    personal = call('b', calendar)
    require(len(personal['people']) == 1 and personal['people'][0]['self'] and not personal['entries'],
            'Personal access includes the linked employee only')
    date = '2027-03-21'
    path = calendar + '?from=2027-03-20&days=22'
    team = shop.plan('Werkstattbesprechung', date)
    make = shop.book
    make(team, expected=403, account='b')
    make(team | {'employeeId': shop.second['id']}, expected=403, account='b')
    make(team | {'private': True}, expected=400)
    make(team | {'branchId': str(uuid4())}, expected=400)
    make(team | {'at': '02:30'}, count=2, expected=400)
    make(team, count=2, weeks=0, expected=400)
    require(not call('a', path)['entries'], 'Invalid recurrence and a DST gap reject every occurrence atomically')
    make(team)
    private = team | {'title': 'Vertraulicher Einzeltermin', 'employeeId': shop.lead['id'], 'private': True}
    make(private, expected=403)
    series = make(private, 3, account='b')
    require([entry['startUtc'][11:16] for entry in series] == ['08:00', '07:00', '07:00'] and
            [entry['plan']['at'] for entry in series] == ['09:00'] * 3 and
            len(call('b', path)['entries']) == 3, 'Weekly local times survive DST and personal views exclude company events')
    overview = call('a', path)
    masked = [entry for entry in overview['entries'] if entry['plan'] is None]
    require(len(masked) == 3 and all(not slot['id'] and not slot['seriesId'] and not slot['canEdit'] for slot in masked)
            and private['title'] not in dumps(overview) and series[0]['id'] not in dumps(overview),
            'Even the owner sees only occupancy of another employee’s private appointments')
    shop.revise(series[0], 404, at='11:00')
    make(team | {'employeeId': shop.lead['id']}, expected=409)
    changed = shop.revise(series[1], account='b', day='2027-03-29', at='12:30')
    shop.revise(series[1], 409, 'b', at='14:00')
    after = call('b', path)['entries']
    require(after[0] == series[0] and after[2] == series[2] and after[1]['originalDay'] == '2027-03-28' and
            after[1]['plan']['day'] == '2027-03-29', 'Moving one occurrence keeps its identity and leaves siblings unchanged')
    shop.revise(changed, account='b', status='cancelled')
    require(len(call('a', path)['entries']) == 3, 'A cancelled private exception leaves no occupied slot')
    shop.allow('scheduling.company.read', 'scheduling.company.edit')
    require(len(call('b', path)['entries']) == 1 and not call('b', path)['people'],
            'Company-only readers cannot enumerate other calendars or employees')

    members = shop.contact()
    channel = members['Frau Altmann']
    booking = shop.plan('Intern · Ansicht Nord', date, '13:00', employeeId=shop.second['id'],
                        channel=channel, status='confirmed')
    make(booking | {'employeeId': None}, expected=403, account='b')
    make(booking | {'channel': channel | {'contactId': str(uuid4())}}, expected=400)
    request_id = str(uuid4())
    row, = make(booking, request_id=request_id)
    make(booking | {'at': '14:00'}, expected=409, request_id=request_id)
    require(make(booking, request_id=request_id) == [row] and row['receipt']['kind'] == 'confirmation' and
            row['receipt']['destination'] == 'altmann@example.test' and '13:00' in row['receipt']['message'],
            'An idempotent confirmation reaches exactly the selected test contact')
    updated = shop.revise(row, at='14:20')
    shop.revise(row, 409, at='14:20')
    shop.allow('scheduling.dispatch.read', 'scheduling.dispatch.edit')
    redacted = next(item for item in call('b', path)['entries'] if item['id'] == row['id'])
    require(redacted['receipt']['kind'] == 'change' and redacted['receipt']['status'] == 'delivered'
            and not redacted['receipt']['destination'] and not redacted['receipt']['message']
            and not redacted['plan']['channel'] and not redacted['canEdit'],
            'Someone without channel rights sees a result but no message or contact')
    shop.revise(updated, 403, 'b', at='14:30')
    cancelled = shop.revise(updated, status='cancelled')
    require('14:20' in updated['receipt']['message'] and cancelled['receipt']['kind'] == 'cancellation' and
            '14:20' in cancelled['receipt']['message'] and all('Intern' not in x['receipt']['message'] and
            'Joris' not in x['receipt']['message'] for x in (row, updated, cancelled)),
            'Change and cancellation use the latest time and exclude private planning details')
    for candidate, status in ((channel | {'enabled': False}, 'disabled'), (members['Herr Berg'], 'blocked'),
                              (members['Büro'], 'failed'), (channel | {'revision': 79}, 'blocked')):
        test, = make(booking | {'employeeId': None, 'channel': candidate})
        require(test['receipt']['status'] == status and not test['receipt']['destination']
                and not test['receipt']['message'], 'Non-delivery leaves no outgoing message for ' + status)
    tenant = shop.root[1:]
    require(sql(f"SELECT count(*) FROM scheduling.test_envelope WHERE tenant_id='{tenant}' AND status='delivered'")
            .stdout.strip() == '3', 'One local envelope per confirmed, moved and cancelled version')
    require(sql("SELECT count(*) FROM scheduling.appointment", role='craftos_host_runtime').stdout.strip() == '0',
            'Calendar policies require active tenant, membership, company and operation')

    clash = shop.plan('Montage', '2027-06-11', employeeId=shop.third['id'])
    with ThreadPoolExecutor(max_workers=2) as pool:
        results = list(pool.map(lambda hour: make(clash | {'at': hour}, expected=None), ['09:00', '09:30']))
    require(sorted(results) == [200, 409], 'Concurrent overlapping employee bookings reserve only one interval')
    # calendar.spec.ts selects this fixed window even if Berlin midnight passes after seeding.
    make(shop.plan('Morgenrunde', '2031-05-05', '07:30', status='confirmed'))
    make(shop.plan('Heizkreis prüfen', '2031-05-06', '10:00', employeeId=shop.second['id']))

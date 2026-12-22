from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timezone
from json import dumps
from uuid import uuid4

from absence_smoke import absence
from resource_fixture import ResourceLab


def verify_duties(lab, require):
    day = '2031-04-19'  # Saturday, Berlin UTC+02

    def duty(person, kind):
        work = lab.work(person=person)
        work['requirements']['dutyType'] = kind
        return work

    def view(account='a'):
        return lab.capacity(day, '04:00', 240, account=account)

    def gap(start, end):
        return {'startUtc': f'{day}T{start - 2:02}:00:00Z', 'endUtc': f'{day}T{end - 2:02}:00:00Z'}

    first, second = lab.window(day, '04:00', 120), lab.window(day, '06:00', 120)
    invalid = duty(lab.lead, 'unknown')
    lab.preview(invalid, first, expected=400)
    lab.reserve(invalid, first, expected=400)
    early = duty(lab.lead, 'standby')
    early['requirements']['teamId'] = lab.team
    require(lab.preview(early, first)['suggestions'] and view()['dutyGaps']['standby'] == [gap(4, 8)],
            'Preview leaves the Saturday window free')
    key = str(uuid4())
    a = lab.reserve(early, first, title='Frühdienst', key=key)
    require(lab.reserve(early, first, title='Frühdienst', key=key) == a, 'Duty booking is idempotent')
    lab.reserve(lab.work(crew=True), first, title='Frühdienst', key=key, expected=409)
    lab.reserve(duty(lab.second, 'emergency'), first, expected=409)
    late = duty(lab.third, 'standby') | {'branchId': lab.other}
    b = lab.reserve(late, second, title='Folgedienst')
    page = view()
    require(page['dutyGaps'] == {'standby': [], 'emergency': [gap(4, 8)]} and
            [(r['lead'], r['dutyType']) for r in page['reservations']] ==
            [('Mira Thiel', 'standby'), ('Alva Hansen', 'standby')] and page['reservations'][0]['team'] == 'Montage Nord',
            'The team hands standby over to the next lead at 06:00 without a gap')
    local = view('b')
    require(local.get('dutyGaps') is None and lab.capacity(day, '12:00', account='b').get('dutyGaps') is None
            and [r['id'] for r in local['reservations']] == [a['id']]
            and all(value not in dumps(local) for value in (b['id'], 'Folgedienst', 'Alva Hansen')),
            'Local dispatch cannot infer company coverage or see another branch’s booking')
    moved = lab.move(b, day, '07:00')
    lab.reserve(lab.work(), lab.window(day, '06:00'), title='Reguläre Arbeit')
    lab.reserve(duty(lab.second, 'emergency'), lab.window(day, '06:00'), title='Notdienst')
    page = view()
    require(page['dutyGaps'] == {'standby': [gap(6, 7)], 'emergency': [gap(4, 6), gap(7, 8)]}
            and page['reservations'][-1]['dutyType'] == 'standby',
            'Neither ordinary work nor emergency duty covers the 06:00–07:00 standby gap after moving')
    lab.revise(moved, status='cancelled')
    require(view()['dutyGaps']['standby'] == [gap(6, 8)], 'Cancellation reopens the rest of the window')


def verify_team_handover(base, accounts, require):
    lab = ResourceLab(base, accounts, 'Bereitschaft · Teamwechsel')
    day = '2031-04-19'  # Saturday, Berlin UTC+02
    company = lab.call('a', lab.organization)
    department = next(t['departmentId'] for t in company['selected']['teams'] if t['id'] == lab.team)
    teams = lab.post(lab.organization + '/teams', {
        'revision': company['revision'], 'name': 'Montage Süd', 'departmentId': department})['selected']['teams']
    south = next(t['id'] for t in teams if t['name'] == 'Montage Süd')
    lead = lab.add('NH-041', 'Kim Beispiel', 'Montage', teamId=south)
    helper = lab.add('NH-042', 'Robin Beispiel', 'Montage', teamId=south)

    def standby(person, team):
        work = lab.work(person)
        work['requirements'].update(teamId=team, dutyType='standby')
        return work

    def busy(page):
        return {(p['id'], p['teamId']) for p in page['people'] if not p['free']}

    first, second = lab.window(day, '04:00', 120), lab.window(day, '06:00', 120)
    early = lab.reserve(standby(lab.lead, lab.team), first, title='Frühdienst Nord')
    relief = standby(lead, south)
    start, change, end = [f'{day}T{hour}:00:00Z' for hour in ('02', '04', '06')]
    gap = [{'startUtc': change, 'endUtc': end}]
    vacant = lab.capacity(day, '06:00', 120)
    require(not vacant['reservations'] and vacant['dutyGaps']['standby'] == gap and
            vacant['dutyGaps'].get('uncertain', []) == [] and
            lab.preview(relief, second)['suggestions'], 'The second shift is open before confirmation')

    # Only the second member becomes busy between preview and confirmation.
    blocker, = lab.book(lab.plan('Einzeltermin', day, '06:30', employeeId=helper['id']))
    lab.reserve(relief, second, expected=409)
    blocked = lab.capacity(day, '06:00', 120)
    require(busy(blocked) == {(helper['id'], south)} and not blocked['reservations'] and
            any(p['id'] == lead['id'] and p['free'] for p in blocked['people']) and
            blocked['dutyGaps']['standby'] == gap and blocked['dutyGaps'].get('uncertain', []) == [] and
            lab.capacity(day, '04:00', 240)['dutyGaps']['standby'] == gap,
            'A busy helper prevents the handover without assigning the free lead or closing the gap')

    lab.revise(blocker, status='cancelled')
    late = lab.reserve(relief, second, title='Ablösung Süd')
    north_page, south_page = (lab.capacity(day, at, 120) for at in ('04:00', '06:00'))
    require(busy(north_page) == {(lab.lead['id'], lab.team), (lab.second['id'], lab.team)} and
            busy(south_page) == {(lead['id'], south), (helper['id'], south)} and
            [r['id'] for r in north_page['reservations']] == [early['id']] and
            [r['id'] for r in south_page['reservations']] == [late['id']],
            'At 06:00 both northern members are released and both southern members take over')
    page = lab.capacity(day, '04:00', 240)
    shifts = [(r['team'], r['lead'], r['dutyType'], r['startUtc'], r['endUtc']) for r in page['reservations']]
    gaps = page['dutyGaps']
    require(shifts == [('Montage Nord', 'Mira Thiel', 'standby', start, change),
                       ('Montage Süd', 'Kim Beispiel', 'standby', change, end)] and
            gaps['standby'] == [] and gaps.get('uncertain', []) == [] and
            gaps['emergency'] == [{'startUtc': start, 'endUtc': end}],
            'Two adjacent teams cover Saturday standby and leave emergency duty uncovered')

    # The same helper becoming unavailable after confirmation changes the review, not the booking.
    path = lab.staff + '/' + helper['id'] + '/absences'
    record = lab.post(path, absence(day, 'school', '06:30', '07:30'))
    review = lab.capacity(day, '04:00', 240)
    require(review['dutyGaps']['standby'] == [] and review['dutyGaps']['uncertain'] == ['standby'] and
            review['dutyGaps']['emergency'] == gaps['emergency'] and
            lab.capacity(day, '04:00', 120)['dutyGaps'].get('uncertain', []) == [],
            'The later absence makes standby uncertain only during the second team’s shift, without a gap')
    north, south_booking = page['reservations']
    require(review['reservations'] == [north, south_booking | {'availabilityReview': True}] and
            lab.call('a', lab.calendar + '/' + late['id']) == late | {'availabilityReview': True},
            'Only the second team needs review and the confirmed appointment retains its revision')
    lab.post(path + '/' + record['id'] + '/revoke', {'revision': record['revision']})
    require(lab.capacity(day, '04:00', 240) == page,
            'Withdrawing the absence restores the original handover without rebooking')


def verify_private_capacity(base, accounts, require):
    lab = ResourceLab(base, accounts, 'Disposition · Fleetweg')
    lab.allow('scheduling.personal.read', 'scheduling.personal.edit')
    day = '2031-04-22'
    before, during, after = [lab.window(day, at) for at in ('08:00', '09:00', '10:00')]
    title = 'Persönlicher Termin 22'
    slot, = lab.book(lab.plan(title, day, employeeId=lab.lead['id'], private=True), account='b')

    def busy(at):
        return {p['id'] for p in lab.capacity(day, at)['people'] if not p['free']}

    require(not busy('08:00') and busy('08:30') == busy('09:00') == {lab.lead['id']} and not busy('10:00'),
            'Only the linked employee is occupied on overlap, with both adjacent hours free')
    # Keep the team lead free so that only a second member causes the conflict.
    def demand(crew, kind):
        work = lab.work(person=lab.second if crew else lab.lead, crew=crew)
        if kind:
            work['requirements']['dutyType'] = kind
        return work

    for crew in (False, True):
        for kind in (None, 'standby', 'emergency'):
            work = demand(crew, kind)
            preview = lab.preview(work, before, count=3)
            require([p['window'] for p in preview['suggestions']] == [before, after] and
                    [(p['window'], p['conflict']) for p in preview['excluded']] == [(during, 'person')] and
                    title not in dumps(preview) and slot['id'] not in dumps(preview),
                    f'Private occupancy excludes only the middle proposal for {kind or "regular"} (team={crew})')
            lab.reserve(work, during, expected=409)

    page = lab.capacity(day, '09:00')
    gap = [{'startUtc': slot['startUtc'], 'endUtc': slot['endUtc']}]
    require(page['dutyGaps'] == {'standby': gap, 'emergency': gap} and not page['reservations'] and
            title not in dumps(page) and slot['id'] not in dumps(page),
            'Private time and rejected bookings leave both duty types uncovered without appointment details')
    team = demand(True, 'emergency')
    booking = lab.reserve(team, after)
    lab.move(booking, day, '09:00', expected=409)
    require(lab.call('a', lab.calendar + '/' + booking['id']) == booking,
            'A rejected move keeps the duty at the exclusive end of the private slot')
    lab.revise(slot, account='b', status='cancelled')
    require(not busy('09:00') and lab.preview(team, during)['suggestions'],
            'Cancelling the personal appointment restores team capacity and proposals')
    lab.reserve(team, during)
    require(lab.capacity(day, '09:00')['dutyGaps'] == {'standby': gap, 'emergency': []},
            'The new emergency booking covers only emergency duty')


def verify_resources(base, accounts, sql, require):
    verify_private_capacity(base, accounts, require)
    verify_team_handover(base, accounts, require)
    lab = ResourceLab(base, accounts)
    call, pool = lab.call, lab.pool
    call(None, pool, expected=401)
    call('b', pool, expected=403)
    call('a', pool.replace(lab.company, str(uuid4())), expected=403)
    require(not call('b', lab.root + '/workspace')['resources'], 'No equipment list without dispatch and resource rights')
    lab.stock()
    lab.resource('Bohrhammer', 'tool', expected=409)
    lab.resource('Zwei Fahrzeuge', 'vehicle', 2, expected=400)
    day = '2031-04-17'
    first = lab.window(day, '08:00')
    combined = lab.work(items=lab.picks, crew=True, job='Elektromeisterin')
    lab.allow('scheduling.dispatch.read', 'scheduling.resources.read')
    verify_duties(lab, require)
    require(call('b', lab.root + '/workspace')['resources'], 'Dispatch can view equipment separately from booking')
    lab.resource('Ohne Recht', 'tool', expected=403, account='b')
    lab.reserve(combined, first, expected=403, account='b')
    lab.preview(lab.work(items=[lab.need(lab.tool)] * 2), first, expected=400)
    lab.preview(lab.work(items=[{'resourceId': str(uuid4()), 'quantity': 1}]), first, expected=404)
    lab.preview(lab.work(person=lab.third, crew=True), first, expected=400)
    require(lab.preview(lab.work(job='Fahrdienst'), first)['excluded'][0]['conflict'] == 'job',
            'A trade requirement is checked before suggesting a responsible employee')
    lab.reserve(lab.work(job='Fahrdienst'), first, expected=409)
    require(all(r['used'] == 0 for r in lab.capacity(day, '08:00')['resources']),
            'All capacities start free and invalid requests reserve nothing')
    key = str(uuid4())
    booked = lab.reserve(combined, first, key=key)
    require(lab.reserve(combined, first, key=key) == booked, 'A repeated booking returns one appointment')
    lab.reserve(combined, first, key=key, title='Geändert', expected=409)
    current = lab.capacity(day, '08:00')
    require({r['name']: r['free'] for r in current['resources']} ==
            {'Bohrhammer': 1, 'Montageplatz': 1, 'Transporter HH 31': 0} and
            [r['name'] for r in current['people'] if r['free']] == ['Alva Hansen'] and
            current['reservations'][0]['team'] == 'Montage Nord',
            'Team, vehicle, tools and work bay consume capacity in one atomic operation')
    lead_path = lab.calendar + '/' + booked['id']
    require(not call('b', lead_path)['canEdit'], 'A resource booking needs separate editing rights on the board')
    lab.allow('scheduling.dispatch.read', 'scheduling.dispatch.edit', 'scheduling.resources.read')
    require(not call('b', lead_path)['canEdit'], 'Dispatch edit alone does not unlock a reserved team')
    lab.reserve(lab.work(), lab.window(day, '16:00'), account='b', expected=403)
    lab.move(booked, day, '11:00', account='b', expected=403)
    minutes = call('a', lab.calendar + '?from=' + day + '&days=1')['entries']
    require(len(minutes) == 2 and any(e['employeeId'] == lab.second['id'] and e['plan'] is None for e in minutes),
            'The second team member is occupied on the same board without a second writable copy')
    lab.book(lab.plan('Kein Zeitfenster', day, '08:30', employeeId=lab.second['id']), expected=409)
    independent = lab.work(person=lab.third, items=[lab.need(lab.van)])
    lab.reserve(independent, lab.window(day, '08:50'), expected=409)
    lab.reserve(lab.work(person=lab.third, items=[lab.need(lab.tool, 2)]), first, expected=409)
    blocker = lab.reserve(independent, lab.window(day, '09:00'))
    lab.move(booked, day, '09:00', expected=409)
    lab.revise(booked, expected=409, at='09:00')
    require(call('a', lead_path) == booked, 'Calendar and board preserve the full previous booking after a collision')
    moved = lab.move(booked, day, '10:00')
    require(all(r['free'] == r['capacity'] for r in lab.capacity(day, '08:00')['resources']) and
            not any(r['free'] for r in lab.capacity(day, '10:00')['people'] if r['id'] == lab.second['id']),
            'Moving the lead releases and rebooks every member and item')
    lab.revise(moved, status='cancelled')
    lab.revise(blocker, status='cancelled')
    require(all(r['free'] for r in lab.capacity(day, '10:00')['people']), 'Cancellation releases team capacity')
    lab.book(lab.plan('Einzeltermin', day, '13:00', employeeId=lab.second['id']))
    lab.reserve(combined, lab.window(day, '13:00'), expected=409)
    weather = lab.work(items=lab.picks, crew=True, weather=True)
    windows = [lab.window(day, at) for at in ('14:00', '15:00', '16:00', '17:00')]
    local_time = datetime.now(timezone.utc).replace(tzinfo=None).isoformat()
    lab.post(pool + '/weather', {'window': windows[0], 'branchId': lab.branch, 'rain': True, 'wind': 20,
                                 'temperature': 10, 'issuedUtc': local_time}, 400)
    lab.report(windows[0], rain=True)
    lab.report(windows[1], age=1)
    lab.report(windows[2], age=361)
    result = lab.preview(weather, windows[0], 4)
    require([p['window'] for p in result['suggestions']] == [windows[1]] and
            [p['weather'] for p in result['excluded']] == ['unsuitable', 'unknown', 'unknown'] and
            not lab.capacity(day, '15:00')['reservations'],
            'Rain, stale and missing weather leave just one suggestion with no reservation')
    lab.report(windows[1], wind=60)
    lab.reserve(weather, windows[1], expected=409)
    lab.reserve(weather, windows[2], expected=409)
    lab.report(windows[1])
    safe = lab.reserve(weather, windows[1])
    lab.move(safe, day, '17:00', expected=409)
    require(call('a', lab.calendar + '/' + safe['id']) == safe, 'Weather is rechecked on confirmation and board moves')
    lab.partner()
    shared = lab.resource('Hubsteiger L32', 'vehicle', path=lab.fleet)
    demand = [lab.need(shared)]
    borrow = lab.work(items=demand)
    own = lab.work(person=lab.driver, items=demand, partner=True)
    lab.reserve(borrow, first, expected=404)
    grant = lab.fleet + '/' + shared['id'] + '/share'
    lab.post(grant, {'revision': 1, 'sharedWith': [str(uuid4())]}, 403)
    lab.post(grant, {'revision': 1, 'sharedWith': [lab.company]})
    lab.post(grant, {'revision': 1, 'sharedWith': []}, 409)
    lab.allow('scheduling.dispatch.read', 'scheduling.dispatch.edit', 'scheduling.resources.read',
              'scheduling.resources.book', 'scheduling.resources.manage')
    call('b', lab.fleet, expected=403)
    lab.reserve(borrow, first, account='b', expected=404)
    require('Hubsteiger' not in dumps(lab.capacity(day, '08:00', account='b')),
            'Sharing never substitutes for the operator’s permission in both companies')
    external = lab.reserve(borrow, first, title='Adresse am Elbhang')
    receiver = lab.capacity(day, '08:00')
    owner = lab.capacity(day, '08:00', path=lab.fleet)
    require(any(r['id'] == shared['id'] and r['owner']['id'] == lab.partner_id and r['used'] == 1
                for r in receiver['resources']) and owner['resources'][0]['free'] == 0 and
            all(fragment not in dumps(owner) for fragment in ('Adresse am Elbhang', 'Mira Thiel', external['id'])),
            'Both authorized companies see the occupied unit without exposing the other company’s job or person')
    lab.reserve(own, first, path=lab.fleet, expected=409)
    lab.post(grant, {'revision': 2, 'sharedWith': []})
    lab.move(external, day, '09:00', expected=404)
    lab.revise(external, status='cancelled')
    require('Hubsteiger' not in dumps(lab.capacity(day, '08:00')) and
            lab.capacity(day, '08:00', path=lab.fleet)['resources'][0]['free'] == 1,
            'Withdrawal hides the item, prevents moves and still permits cancellation')
    lab.post(grant, {'revision': 3, 'sharedWith': [lab.company]})
    with ThreadPoolExecutor(max_workers=2) as workers:
        outcomes = list(workers.map(lambda args: lab.reserve(args[0], first, path=args[1], expected=None),
                                    [(own, lab.fleet), (borrow, pool)]))
    require(sorted(outcomes) == [200, 409] and lab.capacity(day, '08:00', path=lab.fleet)['resources'][0]['used'] == 1,
            'Only one company can reserve the same vehicle in a race')
    for table in ('resource_pool', 'allocation', 'resource_use', 'weather_report'):
        require(sql('SELECT count(*) FROM scheduling.' + table, role='craftos_host_runtime').stdout.strip() == '0',
                'No resource rows outside an authorized scope on ' + table)

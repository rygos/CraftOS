"""P05-08: synthetic HR records and existing scheduling actions on a migrated host."""
from concurrent.futures import ThreadPoolExecutor
from json import dumps
from uuid import uuid4

from resource_fixture import ResourceLab


READ = 'personnel.absences.read'
EDIT = 'personnel.absences.edit'
STAFF = ('personnel.staff.read', 'personnel.staff.edit')
DISPATCH = ('scheduling.dispatch.read', 'scheduling.dispatch.edit')
PLAN = (*DISPATCH, 'scheduling.resources.read', 'scheduling.resources.book')
PERSONAL = ('scheduling.personal.read', 'scheduling.personal.edit')


def absence(day, kind='school', start=None, end=None, through=None):
    return {'kind': kind, 'allDay': start is None, 'from': day, 'through': through or day,
            'startAt': start, 'endAt': end}


def duty(lab, kind, **options):
    work = lab.work(**options)
    work['requirements']['dutyType'] = kind
    return work


def verify_absences(base, accounts, sql, require):
    lab = ResourceLab(base, accounts, 'Disposition · Fehlzeiten')
    lab.partner()
    other = ResourceLab(base, accounts, 'Disposition · Zweitbetrieb')
    lead = lab.staff + '/' + lab.lead['id'] + '/absences'
    helper = lab.staff + '/' + lab.second['id'] + '/absences'
    spring, autumn = '2031-03-30', '2031-10-26'
    first = absence(spring, 'vacation')
    lab.allow(*STAFF)
    lab.call('b', lead, expected=403)
    lab.allow(*STAFF, EDIT)
    lab.post(lead, first, 403, 'b')
    lab.allow(STAFF[0], READ, EDIT)
    lab.post(lead, first, 403, 'b')
    lab.allow(*STAFF, READ, EDIT)
    lab.call('b', lab.pool, expected=403)
    lab.call('b', lead.replace(lab.company, lab.partner_id), expected=403)
    lab.call('a', lead.replace(lab.company, lab.partner_id), expected=404)
    other.call('a', other.staff + '/' + lab.lead['id'] + '/absences', expected=404)
    for invalid in (first | {'kind': 'other'}, first | {'note': 'Test'}, first | {'endAt': '10:00'},
                    absence(spring, 'school', '02:15', '03:00'), absence(autumn, 'school', '01:00', '02:15')):
        lab.post(lead, invalid, 400, 'b')
    vacation = lab.post(lead, first, account='b')
    lab.post(lead, first, 409, 'b')
    lab.post(lead, absence(autumn, 'illness'), account='b')
    lab.allow(STAFF[0], READ)
    access = lab.call('b', lab.root + '/personnel/access')
    require(access['canReadAbsences'] and not access['canEditAbsences'] and
            all(v['actorMembershipId'] == lab.member for v in lab.call('b', lead)),
            'Separate HR reader sees only the authorized history, with the recording membership')
    lab.post(lead + '/' + vacation['id'] + '/revoke', {'revision': 1}, 403, 'b')
    lab.allow(*PLAN)
    lab.call('b', lead, expected=403)
    for day, prior, following in ((spring, '2031-03-29', '2031-03-31'), (autumn, '2031-10-25', '2031-10-27')):
        for date, at, free in ((prior, '23:00', True), (day, '00:00', False),
                               (day, '23:00', False), (following, '00:00', True)):
            page = lab.capacity(date, at, account='b')
            require({p['id']: p['free'] for p in page['people']} ==
                    {lab.lead['id']: free, lab.second['id']: True} and page['dutyGaps'] is None,
                    f'Berlin {date} {at} and local roster respect entire days and exclusive ends')
        require(lab.capacity(day, '09:00', path=lab.fleet)['people'][0]['free'] and
                all(p['free'] for p in other.capacity(day, '09:00')['people']),
                'Other company and tenant retain their own capacity')
    lab.call('b', lab.fleet, expected=403)
    lab.post(lab.staff + '/' + lab.third['id'] + '/absences', first)
    require(lab.third['id'] not in dumps(lab.capacity(spring, '09:00', account='b')) and
            not next(p for p in lab.capacity(spring, '09:00')['people'] if p['id'] == lab.third['id'])['free'],
            'Only the central planner sees the unavailable employee of the second branch')

    day = '2031-04-22'
    before, during, after = [lab.window(day, at) for at in ('08:00', '09:00', '10:00')]
    school = absence(day, 'school', '09:00', '10:00')
    crew = duty(lab, 'standby', crew=True)
    require(lab.preview(crew, during, account='b')['suggestions'], 'Team initially available')
    second = lab.post(helper, school)
    key = str(uuid4())
    lab.reserve(crew, during, expected=409, account='b', key=key)
    for work in (lab.work(lab.second), lab.work(crew=True), crew, duty(lab, 'emergency', crew=True)):
        proposed = lab.preview(work, before, count=3, account='b')
        require([p['window'] for p in proposed['suggestions']] == [before, after] and
                [(p['window'], p['conflict']) for p in proposed['excluded']] == [(during, 'person')],
                'Neutral conflict for individuals, helpers and both duties, with adjacent slots free')
        lab.reserve(work, during, expected=409, account='b')
    require(not lab.capacity(day, '09:00')['reservations'] and
            lab.preview(lab.work(), during, account='b')['suggestions'],
            'Rejected team duty leaves the lead and all unrelated resources available')
    lab.allow(*DISPATCH)
    employee = lab.plan('Werkstatt', day, employeeId=lab.second['id'])
    lab.book(employee, account='b', expected=409)
    lab.book(employee | {'day': '2031-04-15'}, count=2, account='b', expected=409)
    require(not lab.call('b', lab.calendar + '?from=2031-04-15&days=8')['entries'],
            'An overlapping occurrence prevents the entire employee series')
    plain, = lab.book(employee | {'at': '10:00'}, account='b')
    lab.move(plain, day, '09:15', expected=409, account='b')
    lab.revise(plain, at='09:15', expected=409, account='b')
    require(lab.call('b', lab.calendar + '/' + plain['id']) == plain, 'Rejected moves leave the appointment untouched')
    lab.book(lab.plan('Betrieb', day))
    third = lab.post(helper, absence(day, 'vacation', '10:15', '10:30'))
    require(lab.call('b', lab.calendar + '/' + plain['id']) == plain | {'availabilityReview': True},
            'Dispatch without resource or qualification grants sees the neutral review for an ordinary appointment')
    lab.revise(plain, account='b', status='cancelled')
    lab.post(helper + '/' + third['id'] + '/revoke', {'revision': 1})
    lab.post(helper + '/' + second['id'] + '/revoke', {'revision': 1})
    lab.allow(*PLAN)
    booked = lab.reserve(crew, during, key=key, account='b')
    handoff = lab.reserve(duty(lab, 'standby'), after, account='b', title='Übergabe')
    emergency = lab.reserve(duty(lab, 'emergency', person=lab.third), during)
    record = lab.post(helper, absence(day, 'school', '09:15', '09:30'))
    path = helper + '/' + record['id']
    overlap = lab.post(helper, absence(day, 'illness', '09:20', '09:45'))

    def check(review, *, first_quarter=False):
        page = lab.capacity(day, '09:00', 120)
        local = lab.call('b', lab.calendar + '?from=' + day + '&days=1')
        current = lab.call('b', lab.calendar + '/' + booked['id'])
        for entries in (local['entries'], page['reservations']):
            require({x['id'] for x in entries if x.get('availabilityReview')} == ({booked['id']} if review else set()),
                    'Only the affected duty needs review, with the stored helper and the next shift unchanged')
        require(current == (booked | {'availabilityReview': True} if review else booked) and
                lab.call('a', lab.calendar + '/' + emergency['id']) == emergency and
                lab.call('b', lab.calendar + '/' + handoff['id']) == handoff and
                not any(field in dumps([page, current, local]) for field in
                        (record['id'], overlap['id'], 'illness', 'school', 'vacation', 'actorMembershipId',
                         'revoked', 'absence', 'history', 'occurredAt')),
                'The stored bookings and calendar responses contain no HR data or category')
        require(page['dutyGaps'].get('uncertain', []) == (['standby'] if review else []) and
                not page['dutyGaps']['standby'] and len(page['dutyGaps']['emergency']) == 1 and
                lab.capacity(day, '09:00', 15)['dutyGaps'].get('uncertain', []) ==
                (['standby'] if first_quarter else []),
                'Coverage distinguishes an unresolved interval from an empty post and respects the query end')

    check(True)
    lab.move(booked, day, '09:10', expected=409, account='b')
    lab.revise(booked, account='b', expected=409, title='Änderung')
    require(lab.reserve(crew, during, key=key, account='b')['availabilityReview'], 'Idempotent replay keeps review')
    correction = {'revision': 1, 'details': absence(day, 'vacation', '14:00', '15:00')}
    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(lambda _: lab.post(path, correction, None), range(2)))
    require(sorted(results) == [200, 409], 'Concurrent corrections retain one new version')
    check(True)
    lab.post(helper + '/' + overlap['id'] + '/revoke', {'revision': 1})
    check(False)
    lab.post(path + '/revoke', {'revision': 1}, 409)
    lab.post(path, {'revision': 2, 'details': school})
    check(True, first_quarter=True)
    lab.post(path + '/revoke', {'revision': 3})
    lab.post(path, correction | {'revision': 4}, 409)
    check(False)
    versions = [x for x in lab.call('a', helper) if x['id'] == record['id']]
    require([x['revision'] for x in versions] == [4, 3, 2, 1] and versions[0]['revoked'] and
            versions[2]['details'] == correction['details'] and all(x['occurredAt'] for x in versions),
            'Terminal revocation retains complete revisions without reviving old intervals')
    lab.post(helper, school)
    lab.revise(booked, account='b', status='cancelled')
    require(lab.capacity(day, '09:00')['dutyGaps']['standby'] and not lab.capacity(day, '09:00')['dutyGaps']['emergency'],
            'Cancellation releases only the standby assignment and leaves the emergency post covered')

    lab.allow(*PERSONAL)
    for i, release_hr_first in enumerate((True, False), 23):
        date = f'2031-04-{i}'
        window = lab.window(date, '09:00')
        hr = lab.post(lead, absence(date))
        personal, = lab.book(lab.plan('Privater Termin', date, employeeId=lab.lead['id'], private=True), account='b')
        lab.book(lab.plan('Gemeinsamer Termin', date, at='11:00', employeeId=lab.lead['id']), account='b', expected=409)

        def release_hr():
            lab.post(lead + '/' + hr['id'] + '/revoke', {'revision': 1})

        def release_private():
            lab.revise(personal, account='b', status='cancelled')

        remove, remaining = (release_hr, release_private) if release_hr_first else (release_private, release_hr)
        remove()
        require(lab.preview(lab.work(), window)['excluded'][0]['conflict'] == 'person',
                'The remaining independent source still blocks the same interval')
        lab.reserve(lab.work(), window, expected=409)
        remaining()
        require(lab.preview(lab.work(), window)['suggestions'], 'Both sources cleared, time released')

    lab.allow(*PLAN)
    race_day = '2031-05-02'
    with ThreadPoolExecutor(2) as pool:
        attempt = pool.submit(lab.reserve, lab.work(), lab.window(race_day, '09:00'), account='b', expected=None)
        addition = pool.submit(lab.post, lead, absence(race_day))
    jobs = lab.capacity(race_day, '09:00')['reservations']
    require(addition.result()['revision'] == 1 and ((attempt.result() == 409 and not jobs) or
            (attempt.result() == 200 and len(jobs) == 1 and jobs[0]['availabilityReview'])),
            'Concurrent HR edit and booking serialize to rejection or a single reviewable assignment')
    require(sql('SELECT personnel.absence_grants_ok();', role='craftos_host_runtime').stdout.strip() == 't',
            'PostgreSQL confirms forced isolation and scoped grants')
    verify_independent_reviews(lab, require)
    browser_roles(base, accounts)


def verify_independent_reviews(lab, require):
    day = '2031-05-08'
    person = lab.staff + '/' + lab.lead['id']
    kinds = lab.staff.removesuffix('/employees') + '/qualification-types'
    kind = lab.post(kinds, {'name': 'Montageprüfung'})
    qualifications = person + '/qualifications'
    coverage = {'qualificationId': kind['id'], 'kindRevision': kind['revision'], 'validFrom': day, 'validThrough': day}
    assignment = lab.post(qualifications, coverage)
    lab.allow(*PLAN, 'scheduling.qualifications.select')
    work = lab.work()
    work['requirements']['requiredQualificationId'] = kind['id']
    booking = lab.reserve(work, lab.window(day, '09:00'), account='b')

    def views():
        single = lab.call('b', lab.calendar + '/' + booking['id'])
        listed, = lab.call('b', lab.calendar + '?from=' + day + '&days=1')['entries']
        reserved, = lab.capacity(day, '09:00', account='b')['reservations']
        return single, listed, reserved

    original = views()
    require(original[0] == booking and not any('qualificationReview' in item or 'availabilityReview' in item
                                             for item in original), 'Both conditions initially satisfied')
    block = lab.post(person + '/absences', absence(day, 'illness', '09:15', '09:30'))

    def check(**flags):
        observed = views()
        require(observed == tuple(item | flags for item in original) and
                not any(value in dumps(observed) for value in (block['id'], 'illness', 'actorMembershipId', 'history')),
                'Same appointment, revision and reservations with only these review flags: ' + (', '.join(flags) or 'none'))

    check(availabilityReview=True)
    lab.post(qualifications + '/' + assignment['id'] + '/revoke', {'revision': 1})
    check(qualificationReview=True, availabilityReview=True)
    renewed = lab.post(qualifications, coverage)
    check(availabilityReview=True)
    lab.post(qualifications + '/' + renewed['id'] + '/revoke', {'revision': 1})
    check(qualificationReview=True, availabilityReview=True)
    lab.post(person + '/absences/' + block['id'] + '/revoke', {'revision': 1})
    check(qualificationReview=True)
    lab.post(qualifications, coverage)
    check()


def browser_roles(base, accounts):
    lab = ResourceLab(base, accounts, 'Disposition · Schichtwechsel')
    date = '2031-10-26'
    lab.reserve(duty(lab, 'standby', crew=True), lab.window(date, '09:00'), title='Übergabedienst')
    lab.reserve(duty(lab, 'standby'), lab.window(date, '10:00'), title='Folgedienst')
    lab.book(lab.plan('Werkstattbesprechung', date, at='14:00', employeeId=lab.second['id']))
    hr = lab.call('a', collection='users', method='POST', expected=201,
                  body={'handle': 'abwesenheiten.test', 'displayName': 'Pflege Einsatzzeiten'})['id']
    org = lab.root + '/organization'
    revision = lab.call('a', org)['revision']
    lab.call('a', lab.root + '/members/' + hr + '?revision=' + str(revision), method='PUT')
    lab.call('a', lab.organization + '/members/' + hr, method='PUT', body={'revision': lab.call('a', org)['revision']})
    for user, role, grants in ((hr, 'Personalplanung', [*STAFF, READ, EDIT]),
                               (lab.peer, 'Disposition', [*PLAN, 'scheduling.dispatch.central'])):
        policy = lab.post(lab.permissions + '/roles', {'revision': lab.call('a', lab.permissions)['revision'],
                                                       'name': role, 'permissions': grants})
        binding = next(m for m in policy['members'] if m['userId'] == user)
        rid = next(r['id'] for r in policy['roles'] if r['name'] == role)
        lab.call('a', lab.permissions + '/members/' + user, method='PUT',
                 body={'membershipId': binding['membershipId'], 'roleIds': [rid], 'allow': [], 'deny': [],
                       'revision': policy['revision']})

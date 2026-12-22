"""P05-06 · versioned working weeks and real, effective time records of synthetic members."""

from concurrent.futures import ThreadPoolExecutor
from datetime import datetime
from uuid import uuid4

from staffing_fixture import Staffing

HR = ('personnel.staff.read', 'personnel.staff.edit', 'personnel.workmodels.read', 'personnel.workmodels.edit')
SELF = ('timetracking.self.read', 'timetracking.self.evaluate')
WEEK = {'name': 'Prüfwoche', 'targets': dict(monday=110, tuesday=120, wednesday=90, thursday=75,
                                             friday=60, saturday=0, sunday=0),
        'creditWork': True, 'creditTravel': True, 'creditBreak': False,
        'maximumShiftMinutes': 120, 'minimumRestMinutes': 600}


def verify_work_models(base, accounts, sql, require):
    shop = Staffing(base, accounts, 'Zeitplanung · Wochenmodell', company_name='Testwerk')
    shop.crew()
    call, post = shop.call, shop.post
    staff = shop.staff
    models = staff.removesuffix('/employees') + '/work-models'
    assignments = staff + '/' + shop.lead['id'] + '/work-assignments'
    scope = shop.root + '/time-tracking/companies/' + shop.company
    own = scope + '/me/timesheets'
    days = scope + '/me/work-days/'
    another = Staffing(base, accounts, 'Zeitplanung · Abgrenzung')
    partner = another.post(another.root + '/organization/companies', {
        'revision': another.call('a', another.root + '/organization')['revision'], 'name': 'Nebenbetrieb',
        'seat': 'Kiel', 'legalForm': 'KG'})['selected']['id']
    foreign = another.staff.removesuffix('/employees') + '/work-models'

    def assign(model, start, end):
        return {'modelId': model['id'], 'modelRevision': model['revision'], 'from': start, 'untilExclusive': end}

    def set_active(person, active):
        details = {k: person[k] for k in ('name', 'job', 'branchId', 'teamId')}
        return post(staff + '/' + person['id'], {'revision': person['revision'], 'details': details | {'active': active}})

    def read(day):
        return call('b', days + day)

    def work(start, end):
        return post(own, {'requestId': str(uuid4()), 'start': start, 'end': end,
                          'intervals': [{'kind': 'Work', 'start': start, 'end': end}]}, 201, 'b')

    def mixed(date):
        def at(clock):
            return date + 'T' + clock + ':00Z'
        return post(own, {'requestId': str(uuid4()), 'start': at('08:00'), 'end': at('11:00'),
                          'intervals': [{'kind': kind, 'start': at(a), 'end': at(b)} for kind, a, b in (
                              ('Travel', '08:05', '08:35'), ('Break', '08:35', '08:50'),
                              ('Work', '09:00', '10:30'))]}, 201, 'b')

    for missing in HR:
        shop.allow(*(r for r in HR if r != missing))
        post(models, WEEK, 403, 'b')
    shop.allow(*HR)
    call('b', days + '2027-01-05', expected=403)
    call('a', days + '2027-01-05', expected=403)  # no personal binding yet
    post(models, WEEK | {'targets': {k: v for k, v in WEEK['targets'].items() if k != 'sunday'}}, 400, 'b')
    post(models, WEEK | {'creditWork': False, 'creditTravel': False}, 400, 'b')
    v1 = post(models, WEEK, account='b')
    require(v1['revision'] == 1 and v1['details'] == WEEK and v1['actorMembershipId'] == shop.member,
            'Explicit zero targets and the recording membership survive the first revision')
    another.allow(*HR)
    another.call('b', foreign.replace(another.company, partner), expected=403)
    require(another.call('a', foreign) == [] and another.call('a', foreign.replace(another.company, partner)) == [],
            'Other companies and tenants have their own model catalog')
    other_model = another.post(foreign, WEEK)
    post(assignments, assign(other_model, '2027-01-05', None), 404)
    partner_model = another.post(foreign.replace(another.company, partner), WEEK)
    employee = another.add('WM-02', 'Test Personal', 'Montage', membershipId=another.member, changeAccount=True)
    another.post(another.staff + '/' + employee['id'] + '/work-assignments', assign(partner_model, '2027-01-05', None), 404)
    another.allow(*SELF)
    another.call('b', another.root + '/time-tracking/companies/' + partner + '/me/work-days/2027-01-05', expected=404)
    post(assignments, assign(v1 | {'revision': 2}, '2027-01-05', None), 404)
    post(assignments, assign(v1, '2027-01-05', '2027-01-05'), 400, 'b')
    january = assign(v1, '2027-01-05', '2027-01-06')
    with ThreadPoolExecutor(2) as pool:
        statuses = list(pool.map(lambda _: post(assignments, january, None, 'b'), range(2)))
    require(sorted(statuses) == [200, 409] and len(call('b', assignments)) == 1,
            'Concurrent overlapping assignments have one winner under the personnel lock')
    post(assignments, assign(v1, '2027-01-06', '2027-01-07'), account='b')
    inactive_path = staff + '/' + shop.second['id'] + '/work-assignments'
    inactive = post(inactive_path, january)
    set_active(shop.second, False)
    post(inactive_path, assign(v1, '2027-02-01', None), 404)
    revoked = post(inactive_path + '/' + inactive['id'] + '/revoke', {'revision': 1})
    require(revoked['revoked'], 'Inactive personnel cannot receive new assignments. Revocation keeps their history')
    shop.allow(HR[0], HR[2])
    call('b', assignments)
    post(assignments, assign(v1, '2027-01-07', None), 403, 'b')
    for missing in SELF:
        shop.allow(*(r for r in SELF if r != missing))
        call('b', days + '2027-01-05', expected=403)
    shop.allow(*SELF, 'timetracking.self.write', 'timetracking.self.correct')
    call('b', models, expected=403)
    call('b', assignments, expected=403)
    require(read('2027-01-06')['status'] == 'NoActivity' and read('2027-01-06')['differenceTicks'] is None,
            'Missing records are not negative hours')
    work('2027-01-04T20:00:00Z', '2027-01-04T22:00:00Z')
    work('2027-01-05T06:00:00Z', '2027-01-05T08:00:00Z')
    prior = read('2027-01-04')
    require(prior['status'] == 'MissingModel' and prior['model'] is None and prior['overtimeTicks'] is None,
            'Real activity without a model does not produce a balance')
    tuesday = read('2027-01-05')
    require(tuesday['start'] == '2027-01-04T23:00:00Z' and tuesday['totalsTicks']['work'] == '72000000000' and
            tuesday['differenceTicks'] == '0' and tuesday['shifts'][0]['restTicks'] == '288000000000' and
            [w['kind'] for w in tuesday['shifts'][0]['warnings']] == ['MinimumRest'],
            'Only the predecessor end crosses the model and day boundary. Eight hours once, two hours worked')

    profile = models + '/' + v1['id']
    v2 = post(profile, {'revision': 1, 'details': WEEK | {'maximumShiftMinutes': 110}})
    post(profile, {'revision': 1, 'details': WEEK}, 409)
    link = post(assignments, assign(v2, '2027-01-11', '2027-01-12'))
    mixed('2027-01-11')
    v3 = post(profile, {'revision': 2, 'details': v2['details'] | {'creditTravel': False, 'creditBreak': True}})
    first = read('2027-01-11')
    require(first['model']['modelRevision'] == 2 and first['totalsTicks'] ==
            {'work': '54000000000', 'travel': '18000000000', 'break': '9000000000'} and
            first['gapsTicks'] == '27000000000' and first['creditedTicks'] == '72000000000' and
            first['differenceTicks'] == first['overtimeTicks'] == '6000000000' and
            [w['kind'] for w in first['shifts'][0]['warnings']] == ['MaximumPerShift'],
            'A new profile version leaves assigned days pinned, including the same credited limit comparison')
    path = assignments + '/' + link['id']
    post(path, {'revision': 1, 'details': link['details'] | {'modelRevision': v3['revision']}})
    post(path + '/revoke', {'revision': 1}, 409)
    changed = read('2027-01-11')
    require(changed['totalsTicks'] == first['totalsTicks'] and changed['creditedTicks'] == '63000000000' and
            changed['differenceTicks'] == '-3000000000' and changed['overtimeTicks'] == '0' and
            changed['model']['assignmentRevision'] == 2 and not changed['shifts'][0]['warnings'],
            'After explicit reassignment, work and break count instead of travel. No maximum warning')
    post(path + '/revoke', {'revision': 2})
    require(read('2027-01-11')['status'] == 'MissingModel' and
            [a['revision'] for a in call('a', assignments) if a['id'] == link['id']] == [3, 2, 1],
            'Revocation never revives an old revision. HR keeps all versions')

    owner = next(m['membershipId'] for m in call('a', staff)['workplace']['accounts'] if m['membershipId'] != shop.member)
    shop.add('WM-01', 'Prüfung Test', 'Montage', membershipId=owner, changeAccount=True)
    require(call('a', days + '2027-01-05')['model'] is None,
            'The owner with a different active employee sees only their own model')
    post(assignments, assign(v1, '2027-02-02', '2027-02-03'))
    original = work('2027-02-01T20:00:00Z', '2027-02-01T22:00:00Z')
    work('2027-02-02T08:00:00Z', '2027-02-02T10:00:00Z')
    history = own + '/' + original['id'] + '/corrections'
    proposal = post(history, {'requestId': str(uuid4()), 'baseVersion': 0, 'end': '2027-02-01T22:00:00.0000001Z',
                              'reason': 'Synthetische Zeitgrenze'}, 201, 'b')
    require(not read('2027-02-02')['shifts'][0]['warnings'], 'Pending predecessor correction leaves exact ten hours')
    post(scope + '/corrections/' + proposal['id'] + '/decision', {'requestId': str(uuid4()), 'approved': True}, 201)
    effective = read('2027-02-02')
    require(effective['shifts'][0]['warnings'][0]['actualTicks'] == '359999999999' and
            effective['totalsTicks']['work'] == '72000000000', 'Effective predecessor changed by one tick, no old hours')
    post(assignments, assign(v2, '2027-02-10', '2027-02-11'))
    post(assignments, assign(v3, '2027-02-11', '2027-02-12'))
    work('2027-02-10T21:10:00Z', '2027-02-10T23:00:00.0000001Z')
    overnight = read('2027-02-11')
    require(overnight['totalsTicks']['work'] == '1' and not overnight['shifts'][0]['rulesClear'] and
            not overnight['shifts'][0]['warnings'], 'A split day keeps the tick and flags incompatible whole-shift rules')
    post(assignments, assign(v1, '2027-03-01', None))
    for day, hours in [('2027-03-28', 23), ('2027-10-31', 25)]:
        work(day + 'T00:30:00Z', day + 'T01:30:00Z')
        report = read(day)
        length = datetime.fromisoformat(report['end']) - datetime.fromisoformat(report['start'])
        require(length.total_seconds() == hours * 3600 and report['targetTicks'] == '0' and
                report['overtimeTicks'] == '36000000000', 'Both Berlin transitions retain the exact hour and zero target')
    require(sql('SELECT personnel.work_model_grants_ok()', 'craftos_host_runtime').stdout.strip() == 't',
            'Host grants and forced isolation match the HR model contract')
    # Monthly approvals preserve actuals independently from subsequent corrections of the model assignment.
    may = post(assignments, assign(v1, '2025-05-01', '2025-06-01'))
    mixed('2025-05-05')
    shop.allow(*SELF, 'timetracking.self.submit')
    month = scope + '/me/periods/2025-05'
    receipt = post(month, {'requestId': str(uuid4()), 'preview': call('b', month)['preview']}, 201, 'b')
    post(scope + '/periods/' + receipt['id'] + '/decision', {'requestId': str(uuid4()), 'approved': True}, 201)
    approved = call('b', month)
    before = read('2025-05-05')
    post(assignments + '/' + may['id'], {'revision': 1, 'details': assign(v3, '2025-05-01', '2025-06-01')})
    after = read('2025-05-05')
    reopened = call('b', month)
    require(before['creditedTicks'] == '72000000000' and after['creditedTicks'] == '63000000000' and
            approved['items'][0]['decision']['approved'] and approved['items'] == reopened['items'] and
            approved['current'] == reopened['current'], 'Changing a model leaves the confirmed monthly actuals unchanged')
    inactive = set_active(shop.lead, False)
    call('b', days + '2027-01-05', expected=403)
    set_active(inactive, True)
    require(read('2027-01-05')['model'] == tuesday['model'], 'Only the current active personal binding can evaluate')
    shop.allow(*SELF, 'timetracking.self.write')
    mixed('2027-01-18')
    shop.allow(*SELF)

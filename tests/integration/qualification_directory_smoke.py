"""P05-05: ordinary HR and dispatch workflows on a fresh synthetic tenant."""
from concurrent.futures import ThreadPoolExecutor
from json import dumps
from uuid import UUID, uuid4

from resource_fixture import ResourceLab


STAFF = ('personnel.staff.read', 'personnel.staff.edit')
READ = 'personnel.qualifications.read'
EDIT = 'personnel.qualifications.edit'
MANAGE = 'personnel.qualifications.manage'
DISPATCH = ('scheduling.dispatch.read', 'scheduling.resources.read',
            'scheduling.dispatch.edit', 'scheduling.resources.book')
SELECT = 'scheduling.qualifications.select'


def browser_roles(base, accounts):
    """Two separate non-owner roles. Activation of the new test account happens in the browser test."""
    lab = ResourceLab(base, accounts, 'Disposition · Fachkunde')
    lab.partner()
    hr = lab.call('a', collection='users', method='POST', expected=201,
                  body={'handle': 'fachkunde.test', 'displayName': 'Pflege Fachkunde'})['id']
    lab.reserve(lab.work(), lab.window('2031-10-25', '08:00'), title='Vorbereitung')
    lab.reserve(lab.work(), lab.window('2031-10-26', '15:00'), title='Begleitfahrt')
    org = lab.root + '/organization'
    revision = lab.call('a', org)['revision']
    lab.call('a', lab.root + '/members/' + hr + '?revision=' + str(revision), method='PUT')
    lab.call('a', lab.organization + '/members/' + hr, method='PUT', body={'revision': lab.call('a', org)['revision']})
    for user, role, grants in ((hr, 'Fachkunde', [*STAFF, READ, EDIT, MANAGE]),
                               (lab.peer, 'Einteilung', [*DISPATCH, SELECT])):
        policy = lab.post(lab.permissions + '/roles', {'revision': lab.call('a', lab.permissions)['revision'],
                                                       'name': role, 'permissions': grants})
        binding = next(m for m in policy['members'] if m['userId'] == user)
        rid = next(r['id'] for r in policy['roles'] if r['name'] == role)
        lab.call('a', lab.permissions + '/members/' + user, method='PUT',
                 body={'membershipId': binding['membershipId'], 'roleIds': [rid], 'allow': [], 'deny': [],
                       'revision': policy['revision']})


def verify_qualification_directory(base, accounts, sql, require):
    lab = ResourceLab(base, accounts, 'Einsatzplanung · Tagesgrenzen')
    lab.partner()
    other = ResourceLab(base, accounts, 'Einsatzplanung · Fremdbetrieb')
    kinds = lab.staff.removesuffix('/employees') + '/qualification-types'
    history = lab.staff + '/' + lab.lead['id'] + '/qualifications'
    lab.allow(*STAFF)
    lab.call('b', history, expected=403)
    lab.call('b', kinds, expected=403)
    lab.allow(*STAFF, READ, EDIT)
    lab.post(kinds, {'name': 'Montage'}, 403, 'b')
    lab.allow(*STAFF, READ, MANAGE)
    kind = lab.post(kinds, {'name': 'Montage'}, account='b')
    lab.post(kinds, {'name': 'montage'}, 409, 'b')
    lab.post(kinds, {'name': ' '}, 400, 'b')
    second = lab.post(kinds, {'name': 'Inbetriebnahme'}, account='b')
    foreign = other.staff.removesuffix('/employees') + '/qualification-types'
    elsewhere = kinds.replace(lab.company, lab.partner_id)
    require(lab.call('a', elsewhere) == [second, kind] and not other.call('a', foreign),
            'Types are shared across permitted companies and isolated by tenant')
    lab.call('b', elsewhere, expected=403)
    lab.call('a', history.replace(lab.company, lab.partner_id), expected=404)
    lab.call('b', history.replace(lab.company, lab.partner_id), expected=403)

    def assign(start, end, entry=kind):
        return {'qualificationId': entry['id'], 'kindRevision': entry['revision'],
                'validFrom': start, 'validThrough': end}

    spring, autumn = '2031-03-30', '2031-10-26'
    lab.post(history, assign(spring, spring), 403, 'b')
    lab.allow('personnel.staff.read', READ, EDIT)
    lab.post(history, assign(spring, spring), 403, 'b')
    lab.allow(*STAFF, READ, EDIT)
    lab.post(history, assign(autumn, spring), 400, 'b')
    lab.post(history, assign(spring, spring) | {'kindRevision': 0}, 409, 'b')
    other.post(other.staff + '/' + other.lead['id'] + '/qualifications', assign(spring, spring), 404)
    lab.post(history, assign(spring, spring), account='b')
    lab.post(history, assign(spring, spring), 409, 'b')
    lab.post(history, assign(autumn, autumn), account='b')
    lab.call('b', lab.pool, expected=403)
    require(lab.call('b', history)['history'][0]['actorMembershipId'] == lab.member,
            'Assignment editing and catalog administration have independent grants')

    lab.allow('personnel.staff.read', READ)
    rights = lab.call('b', lab.root + '/personnel/access')
    require(rights['canReadQualifications'] and not rights['canEditQualifications']
            and not rights['canManageQualifications'] and len(lab.call('b', history)['history']) == 2,
            'HR read-only access includes the history without assignment or catalog write access')
    lab.post(history, assign(spring, autumn), 403, 'b')
    lab.post(kinds, {'name': 'Prüfstand'}, 403, 'b')

    def work(entry=kind):
        request = lab.work()
        request['requirements']['requiredQualificationId'] = entry['id']
        return request

    lab.allow(*DISPATCH)
    first = lab.window(spring, '23:00')
    lab.preview(work(), first, expected=403, account='b')
    lab.reserve(work(), first, expected=403, account='b')
    require('qualificationTypes' not in lab.capacity(spring, '23:00', account='b'),
            'Existing dispatch roles gain no selector or assignment access')
    lab.allow(*DISPATCH, SELECT)
    lab.call('b', history, expected=403)
    lab.call('b', kinds, expected=403)
    for date in [spring, autumn]:
        for start in ['00:00', '23:00']:
            require(lab.preview(work(), lab.window(date, start), account='b')['suggestions'],
                    'Inclusive Berlin day covers ' + date + ' at ' + start)
        late = lab.window(date, '23:00', 61)
        require(lab.preview(work(), late, account='b')['excluded'][0]['conflict'] == 'qualification',
                'One minute beyond the next local midnight is not covered')
        lab.reserve(work(), late, expected=409, account='b')

    day, following = '2091-04-17', '2091-04-18'
    assigned = lab.post(history, assign(day, following))
    path = history + '/' + assigned['id']
    slot = lab.window(following, '09:00')
    key = str(uuid4())
    booked = lab.reserve(work(), slot, key=key, account='b')
    unaffected = lab.reserve(work(), lab.window(day, '09:00'), account='b')
    plain = lab.reserve(lab.work(), lab.window(following, '11:00'), account='b')

    def check(review):
        current = lab.call('b', lab.calendar + '/' + booked['id'])
        calendar = lab.call('b', lab.calendar + '?from=' + day + '&days=2')
        capacity = lab.capacity(following, '09:00', account='b')
        marked = {e['id'] for e in calendar['entries'] if e.get('qualificationReview')}
        require(current.get('qualificationReview', False) == review and current['revision'] == booked['revision']
                and capacity['reservations'][0].get('qualificationReview', False) == review
                and marked == ({booked['id']} if review else set())
                and {e['id'] for e in calendar['entries']} == {plain['id'], booked['id'], unaffected['id']}
                and not any(field in dumps([calendar, capacity]) for field in
                            ('actorMembershipId', 'validThrough', 'validFrom', 'history', 'revoked', assigned['id'])),
                'Only affected future work needs review, no changes to the booking or HR details')

    check(False)
    shortened = {'revision': 1, 'validFrom': day, 'validThrough': day}
    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(lambda _: lab.post(path, shortened, None), range(2)))
    require(sorted(results) == [200, 409], 'Concurrent corrections advance the assignment once')
    check(True)
    lab.post(path + '/revoke', {'revision': 1}, 409)
    lab.move(booked, following, '10:00', expected=409, account='b')
    lab.revise(booked, account='b', expected=409, title='Anderer Titel')
    lab.move(booked, following, '10:00', account='b', requiredQualificationId=second['id'], expected=409)
    require(lab.reserve(work(), slot, key=key, account='b')['qualificationReview'],
            'Replaying the original reservation keeps its revision and current review flag')
    lab.post(path, shortened | {'revision': 2, 'validThrough': following})
    check(False)
    lab.post(path + '/revoke', {'revision': 3})
    lab.post(path, shortened | {'revision': 4}, 409)
    versions = [v for v in lab.call('a', history)['history'] if v['id'] == assigned['id']]
    require([v['revision'] for v in versions] == [4, 3, 2, 1] and versions[0]['revoked']
            and all(v['actorMembershipId'] and v['occurredAt'] for v in versions),
            'Correction and terminal revocation keep immutable versions with actor and time')
    replacement = lab.post(history, assign(day, day))
    check(True)
    renewed = lab.post(history, assign(following, following))
    check(False)
    lab.post(history + '/' + renewed['id'] + '/revoke', {'revision': 1})
    check(True)
    cancelled = lab.revise(booked, account='b', status='cancelled')
    require(cancelled['plan']['status'] == 'cancelled' and not cancelled.get('qualificationReview')
            and not lab.capacity(following, '09:00', account='b')['reservations'],
            'Cancellation remains possible and releases capacity after revocation')

    lab.post(history, assign(day, day, second))
    changed = lab.move(unaffected, day, '10:00', requiredQualificationId=second['id'], account='b')
    edit = {'revision': changed['revision'], 'plan': changed['plan'], 'requiredQualificationId': kind['id']}
    lab.allow(*DISPATCH)
    hidden = lab.call('b', lab.calendar + '?from=' + day + '&days=2')
    require('qualificationTypes' not in hidden and all('qualification' not in e and 'qualificationReview' not in e
            for e in hidden['entries']), 'Ordinary dispatch can still read the calendar without the selector')
    lab.post(lab.calendar + '/' + changed['id'], edit, 403, 'b')
    lab.move(changed, day, '12:00', requiredQualificationId=kind['id'], expected=403, account='b')
    lab.allow(*DISPATCH, SELECT)
    revised = lab.post(lab.calendar + '/' + changed['id'], edit, account='b')
    require(revised['revision'] == 3, 'A qualified dispatcher may replace only the requirement on an allocation')
    former = lab.post(kinds + '/' + kind['id'], {'revision': 1, 'name': 'Montage Nord', 'active': False})
    lab.post(kinds + '/' + kind['id'], {'revision': 1, 'name': 'Montage', 'active': True}, 409)
    lab.post(history, assign(following, following, former), 409)
    require(all(v['name'] == 'Montage' for v in lab.call('a', history)['history'] if v['id'] == assigned['id']),
            'A renamed type cannot rewrite the historical designation')
    require(lab.capacity(day, '10:00', account='b')['qualificationTypes'] ==
            [{'id': second['id'], 'name': second['name']}], 'Only active types are offered')
    lab.reserve(work(), lab.window(day, '12:00'), account='b', expected=409)
    lab.move(revised, day, '12:00', account='b')
    lab.post(history + '/' + replacement['id'] + '/revoke', {'revision': 1})
    require(lab.call('b', lab.calendar + '/' + revised['id'])['qualificationReview'],
            'Retiring a type preserves existing obligations and their review')

    race_day = '2091-04-19'
    race = lab.post(history, assign(race_day, race_day, second))
    with ThreadPoolExecutor(2) as pool:
        attempt = pool.submit(lab.reserve, work(second), lab.window(race_day, '09:00'), account='b', expected=None)
        revocation = pool.submit(lab.post, history + '/' + race['id'] + '/revoke', {'revision': 1})
    jobs = lab.capacity(race_day, '09:00', account='b')['reservations']
    require(revocation.result()['revoked'] and ((attempt.result() == 409 and not jobs) or
            (attempt.result() == 200 and len(jobs) == 1 and jobs[0]['qualificationReview'])),
            'A concurrent revocation either prevents the reservation or marks it for review')

    tenant = UUID(lab.root[1:])
    result = sql(f"""SELECT personnel.qualification_directory_grants_ok(),
        (SELECT count(*) FROM personnel.qualification_assignment
          WHERE tenant_id='{tenant}' AND id='{UUID(assigned['id'])}');""")
    require(result.stdout.strip() == 't|4', 'Qualification grants and four stored HR revisions confirmed')
    browser_roles(base, accounts)

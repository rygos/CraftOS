"""P05-06 · scoped knowledge of current warnings, with two ordinary synthetic memberships."""
from concurrent.futures import ThreadPoolExecutor
from uuid import uuid4

from staffing_fixture import Staffing
from time_periods_smoke import queued
from work_models_smoke import WEEK


READ = 'timetracking.self.read'
REVIEW = 'timetracking.warnings.read'
ACK = 'timetracking.warnings.acknowledge'


def uid():
    return str(uuid4())


def verify_work_warnings(base, accounts, sql, require, hold_writes):
    shop = Staffing(base, accounts, 'Zeitprüfung · Warnungen', company_name='Prüfwerk')
    call, post = shop.call, shop.post
    # A company-wide team can span branches. Its name or membership confers no review rights.
    call('a', shop.organization + '/teams/' + shop.team, method='PUT', body={
        'revision': 8, 'name': 'Werkstatt', 'departmentId': None})
    owner = next(a['membershipId'] for a in call('a', shop.staff)['workplace']['accounts']
                 if a['membershipId'] != shop.member)
    person = shop.add('WA-01', 'Beispiel Montage', 'Montage', membershipId=owner, changeAccount=True)
    reviewer = shop.add('WA-02', 'Beispiel Prüfung', 'Personal', membershipId=shop.member, changeAccount=True)
    scope = shop.root + '/time-tracking/companies/' + shop.company
    own = scope + '/me/timesheets'
    day = '2025-01-06'
    days = scope + '/me/work-days/'
    queue = scope + '/work-warnings/' + day
    action = queue + '/acknowledgements'
    models = shop.staff.removesuffix('/employees') + '/work-models'
    model = post(models, WEEK | {'maximumShiftMinutes': 110})
    links = shop.staff + '/' + person['id'] + '/work-assignments'
    link = post(links, {'modelId': model['id'], 'modelRevision': 1, 'from': day, 'untilExclusive': None})
    profile = models + '/' + model['id']

    def revise(row, **changes):
        details = {key: row[key] for key in ('name', 'job', 'branchId', 'teamId', 'active')}
        return post(shop.staff + '/' + row['id'], {'revision': row['revision'], 'details': details | changes})

    def record(start, end, account='a', expected=201):
        return post(own, {'requestId': uid(), 'start': start, 'end': end,
                          'intervals': [{'kind': 'Work', 'start': start, 'end': end}]}, expected, account)

    def own_warnings():
        return call('a', days + day)['shifts'][0]['warnings']

    def acknowledge(item):
        return {'requestId': uid(), 'subject': item['subject'], 'reference': item['warning']['reference']}

    def review():
        return call('b', queue)

    record('2025-01-05T20:00:00Z', '2025-01-05T22:00:00Z')
    shift = record(day + 'T06:00:00Z', day + 'T08:00:00Z')
    sheet = own + '/' + shift['id']
    control = '2025-01-08'
    record(control + 'T09:00:00Z', control + 'T08:00:00Z', expected=400)
    record(control + 'T08:00:00Z', control + 'T09:00:00Z')
    compliant, = call('a', days + control)['shifts']
    require(compliant['rulesClear'] and not compliant['warnings'],
            'End before start is rejected and the valid control day has no personal warning')
    # A genuine approved monthly stand must survive the entire knowledge operation.
    month = scope + '/me/periods/2025-01'
    submission = post(month, {'requestId': uid(), 'preview': call('a', month)['preview']}, 201)
    shop.allow(READ, 'timetracking.periods.read', 'timetracking.periods.decide')
    post(scope + '/periods/' + submission['id'] + '/decision',
         {'requestId': uid(), 'approved': True}, 201, 'b')
    approved = call('a', month)
    original = own_warnings()
    require([w['kind'] for w in original] == ['MinimumRest', 'MaximumPerShift'] and
            [w['actualTicks'] for w in original] == ['288000000000', '72000000000'] and
            all(not w['acknowledged'] for w in original), 'Owner sees both own warnings and their exact measured values')
    call('a', queue, expected=403)
    require('canReviewWarnings' not in call('a', own), 'Implicit owner authority is no targeted HR appointment')

    # B also has their own warning. It must never enter B's review list.
    post(links.replace(person['id'], reviewer['id']), link['details'])
    shop.allow(READ, 'timetracking.self.write', 'timetracking.self.evaluate', REVIEW, ACK)
    record(day + 'T12:00:00Z', day + 'T14:00:00Z', 'b')
    mine, = call('b', days + day)['shifts'][0]['warnings']
    page = review()
    require(not call('b', queue.replace(day, control))['items'], 'No confirmation is offered for the control day')
    rest, maximum = page['items']
    require([item['warning'] for item in page['items']] == original and page['canAcknowledge']
            and page['next'] is None and all(set(i) == {'subject', 'warning'} for i in page['items'])
            and all(set(w) == {'kind', 'start', 'end', 'actualTicks', 'limitTicks', 'reference', 'acknowledged'}
                    for w in original) and mine['reference'] != maximum['warning']['reference'],
            'Only another member’s warning metadata is visible, with no HR record, reasons or time entries')
    first, second = acknowledge(rest), acknowledge(maximum)
    post(action, first, 403)
    post(action.replace(day, control), first, 404, 'b')
    call('b', queue + '?after=unknown', expected=400)
    call('b', queue.replace(day, control) + '?after=' + first['subject'], expected=404)
    post(action, first | {'reference': mine['reference']}, 409, 'b')
    post(action, first | {'actorId': uid()}, 400, 'b')
    post(action, first | {'reference': ''}, 400, 'b')
    for rights in ((READ, ACK), (REVIEW, ACK), (READ,)):
        shop.allow(*rights)
        call('b', queue, expected=403)
        post(action, first, 403, 'b')
    shop.allow(READ, REVIEW)
    require(review() == page | {'canAcknowledge': False}, 'Reading warnings is separate from confirming them')
    post(action, first, 403, 'b')
    shop.allow(READ, REVIEW, ACK)
    call('b', shop.staff, expected=403)
    call('b', models, expected=403)
    call('b', sheet, expected=404)
    call('b', days + day, expected=403)
    call('b', scope + '/periods', expected=403)
    foreign = post('', {'name': 'Zeitprüfung · Abgrenzung', 'requestId': uid()}, 201)
    other = post(shop.root + '/organization/companies', {
        'revision': call('a', shop.organization)['revision'], 'name': 'Nebenbetrieb', 'legalForm': 'KG', 'seat': 'Ulm'
    })['selected']['id']
    for outside in (queue.replace(shop.root, '/' + foreign['id']), queue.replace(shop.company, other)):
        call('b', outside, expected=404)
        post(outside + '/acknowledgements', first, 404, 'b')

    with ThreadPoolExecutor(4) as pool:
        statuses = list(pool.map(lambda _: post(action, first, None, 'b'), range(4)))
    receipt = post(action, first, 200, 'b')
    require(sorted(statuses) == [200, 200, 200, 201] and receipt == {'reference': first['reference'], 'acknowledged': True}
            and own_warnings() == [original[0] | {'acknowledged': True}, original[1]],
            'Four simultaneous confirmations store one receipt and leave the other warning open')
    post(action, first | {'requestId': uid()}, 409, 'b')
    post(action, second | {'requestId': first['requestId']}, 409, 'b')
    require(call('a', sheet) == shift and call('a', month) == approved and approved['items'][0]['decision']['approved'],
            'No recording, allocation or confirmed monthly reference is changed')

    shop.allow(READ, REVIEW)
    post(action, first, 403, 'b')
    shop.allow(READ, REVIEW, ACK)

    def switch(row, enabled):
        return call('a', '/' + row['id'], collection='users', method='PUT',
                    body={'revision': row['revision'], 'displayName': row['displayName'], 'enabled': enabled})

    disabled = switch(call('b', '/me', collection='users')['account'], False)
    try:
        call('b', queue, expected=401)
        post(action, first, 401, 'b')
    finally:
        switch(disabled, True)
    reviewer = revise(reviewer, active=False)
    post(action, first, 403, 'b')
    reviewer = revise(reviewer, active=True)
    person = revise(person, active=False)
    post(action, first, 404, 'b')
    person = revise(person, active=True)
    grant = shop.organization + '/members/' + shop.peer
    removed = call('a', grant, method='DELETE', body={'revision': call('a', shop.organization)['revision']})
    post(action, first, 404, 'b')
    call('a', grant, method='PUT', body={'revision': removed['revision']})
    require(post(action, first, 200, 'b') == receipt,
            'Replay rechecks rights, account suspension, active people and current company access')

    # An actual HR transfer wins the personnel lock before a waiting acknowledgement.
    person, status = queued(shop, None, sql, hold_writes, lambda: revise(person, branchId=shop.other),
                            lambda: post(action, second, None, 'b'))
    post(action, first, 404, 'b')
    require(status == 404 and person['teamId'] == reviewer['teamId'] and not review()['items'],
            'Same team in a different branch grants neither read, confirmation nor replay')
    person = revise(person, branchId=shop.branch)
    require(post(action, first, 200, 'b') == receipt, 'Returning to the same active bindings reveals the same status')

    # A different model revision is irrelevant until explicitly assigned. The dates and actuals stay put.
    updated = post(profile, {'revision': 1, 'details': model['details'] | {'minimumRestMinutes': 590}})
    require(post(action, first, 200, 'b') == receipt, 'An unassigned model does not invalidate the receipt')
    _, status = queued(shop, None, sql, hold_writes,
                       lambda: post(links + '/' + link['id'], {'revision': 1, 'details': link['details'] |
                                                             {'modelRevision': updated['revision']}}),
                       lambda: post(action, second, None, 'b'))
    changed = review()['items']
    post(action, first, 409, 'b')
    require(status == 409 and all(not item['warning']['acknowledged'] and
                                  item['warning']['reference'] != original[i]['reference']
                                  for i, item in enumerate(changed)) and len(changed) == 2,
            'A waiting confirmation rechecks pinned revisions. A stale replay cannot confirm the new basis')

    # A real correction races a different confirmation on the time lock. B holds the separate
    # correction rights only during this operation. A pending correction has no effect.
    shop.allow(READ, REVIEW, ACK, 'timetracking.corrections.read', 'timetracking.corrections.decide')
    proposal = post(sheet + '/corrections', {'requestId': uid(), 'baseVersion': 0,
                    'end': day + 'T08:00:00.0000001Z', 'reason': 'Beispiel'}, 201)
    current = acknowledge(changed[0])
    post(action, current, 201, 'b')
    decision = scope + '/corrections/' + proposal['id'] + '/decision'
    _, status = queued(shop, person, sql, hold_writes,
                       lambda: post(decision, {'requestId': uid(), 'approved': True}, 201, 'b'),
                       lambda: post(action, current, None, 'b'))
    latest = own_warnings()
    require(status == 409 and latest[1]['actualTicks'] == '72000000001' and
            not any(w['acknowledged'] for w in latest) and call('a', month)['items'] == approved['items'],
            'A pending proposal leaves the warning live. A committed one-tick change reopens both warnings only')
    shop.allow(READ, REVIEW, ACK)
    require(sql('SELECT time_tracking.warning_grants_ok(), (SELECT count(*) FROM time_tracking.warning_acknowledgement)',
                'craftos_host_runtime').stdout.strip() == 't|0', 'Runtime grants and forced isolation hide unscoped receipts')
    require(sql("SELECT count(*) FROM time_tracking.warning_acknowledgement WHERE "
                f"tenant_id='{shop.root[1:]}' AND employee_id='{person['id']}' AND reviewer_id='{reviewer['id']}' "
                f"AND actor_id='{shop.peer}' AND branch_id='{shop.branch}' AND acknowledged_at IS NOT NULL "
                "AND basis->>'Kind' = 'MinimumRest' AND basis->>'ActualTicks' = '288000000000' "
                "AND basis->'Previous'->>'Version' = '0' AND jsonb_array_length(basis->'Models')=1").stdout.strip() == '2',
            'Each superseded receipt retains its actual reviewer, clock and full structural evidence')

    # A separate open case for the browser with the same actors and the normal entitlement set.
    record('2025-02-03T08:00:00Z', '2025-02-03T10:00:00Z')

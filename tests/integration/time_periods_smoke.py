"""Monthly actuals on the migrated host, using only local synthetic accounts."""
from concurrent.futures import ThreadPoolExecutor
import time
from uuid import UUID, uuid4

from staffing_fixture import Staffing


READ = 'timetracking.self.read'
WRITE = 'timetracking.self.write'
SUBMIT = 'timetracking.self.submit'
REVIEW = 'timetracking.periods.read'
DECIDE = 'timetracking.periods.decide'


def uid():
    return str(uuid4())


def queued(shop, person, sql, hold_writes, change, action):
    """Queue two ordinary HTTP calls in a known order on the actual personnel or time lock."""
    key = UUID(shop.root[1:]).hex + '/' + UUID(shop.company).hex
    namespace = 'craftos.personnel'
    if person:
        key += '/' + UUID(person['id']).hex
        namespace = 'craftos.time_tracking'

    def waiting(count):
        deadline = time.monotonic() + 3
        while time.monotonic() < deadline:
            locks = sql("SELECT count(*) FROM pg_locks WHERE locktype='advisory' AND NOT granted "
                        f"AND classid=hashtext('{namespace}')::oid AND objid=hashtext('{key}')::oid")
            if locks.stdout.strip() == str(count):
                return
            time.sleep(.05)
        raise RuntimeError('Expected a waiting change in the synthetic time fixture')

    with ThreadPoolExecutor(2) as pool:
        with hold_writes(key):
            first = pool.submit(change)
            waiting(1)
            second = pool.submit(action)
            waiting(2)
        return first.result(), second.result()


def verify_periods(base, accounts, sql, require, hold_writes):
    shop = Staffing(base, accounts, 'Monatsprüfung · Montage')
    shop.crew()
    call, post = shop.call, shop.post
    owner = next(a['membershipId'] for a in call('a', shop.staff)['workplace']['accounts']
                 if a['membershipId'] != shop.member)
    applicant = shop.add('MP-01', 'Alex Werk', 'Montage', membershipId=owner, changeAccount=True)
    scope = shop.root + '/time-tracking/companies/' + shop.company
    own = scope + '/me/timesheets'
    month = scope + '/me/periods/2025-01'
    february = scope + '/me/periods/2025-02'
    queue = scope + '/periods'

    def record(start, end, account='a', kind='Work'):
        return post(own, {'requestId': uid(), 'start': start, 'end': end,
                          'intervals': [{'kind': kind, 'start': start, 'end': end}]}, 201, account)

    def submit(path=month, account='a'):
        return {'requestId': uid(), 'preview': call(account, path)['preview']}

    def decide(approved=True):
        return {'requestId': uid(), 'approved': approved}

    def decision(receipt):
        return queue + '/' + receipt['id'] + '/decision'

    def revise(person, **changes):
        details = {k: person[k] for k in ('name', 'job', 'branchId', 'teamId', 'active')}
        return post(shop.staff + '/' + person['id'], {'revision': person['revision'], 'details': details | changes})

    def retries(path, body, account):
        with ThreadPoolExecutor(4) as pool:
            statuses = list(pool.map(lambda _: post(path, body, None, account), range(4)))
        require(sorted(statuses) == [200, 200, 200, 201], 'Four retries create one monthly receipt')
        return post(path, body, 200, account)

    call('a', month[:-2] + '13', expected=400)
    call('a', month.replace('2025', '9998'), expected=409)
    require(call('a', month)['blocked'] == 'Empty', 'The first month needs actual records')
    shop.allow(READ, WRITE)
    record('2025-01-07T08:00:00Z', '2025-01-07T09:00:00Z', 'b')
    for rights in ((READ, WRITE), (WRITE, SUBMIT)):
        shop.allow(*rights)
        call('b', month, expected=403)
    shop.allow(READ, SUBMIT)
    first = submit(month, 'b')
    shop.allow(READ)
    post(month, first, 403, 'b')
    shop.allow(READ, SUBMIT)
    own_request = post(month, first, 201, 'b')
    post(month, first | {'preview': '1' * 64}, 409, 'b')
    shop.allow(READ, REVIEW, DECIDE)
    post(month, first, 403, 'b')
    require(not call('b', queue)['items'], 'A reviewer never sees their own submission in the queue')
    post(decision(own_request), decide(), 404, 'b')
    grant = shop.organization + '/members/' + shop.peer
    revision = call('a', shop.organization)['revision']
    removed = call('a', grant, method='DELETE', body={'revision': revision})
    post(decision(own_request), decide(False), 404)
    call('b', month, expected=404)
    require(not call('a', queue)['items'], 'A lost company grant also removes the submission from review')
    call('a', grant, method='PUT', body={'revision': removed['revision']})
    post(decision(own_request), decide(False), 201)
    shop.allow(READ, SUBMIT)
    require(post(month, first, 200, 'b') == own_request and
            not call('b', month)['items'][0]['decision']['approved'],
            'A submission retry requires current rights and does not reopen a final decision')

    work = record('2025-01-31T23:30:00+01:00', '2025-01-31T23:55:00+01:00')
    record('2025-02-01T08:00:00+01:00', '2025-02-01T08:01:00+01:00', kind='Travel')
    preview = submit()
    post(month, preview | {'employeeId': shop.lead['id']}, 400)
    post(month, {'requestId': uid()}, 400)
    _, status = queued(shop, applicant, sql, hold_writes,
                       lambda: record('2025-01-02T09:00:00Z', '2025-01-02T09:00:01Z', kind='Break'),
                       lambda: post(month, preview, None))
    require(status == 409 and not call('a', month)['items'],
            'A waiting submission rechecks actual data after a new recording')
    payload = submit()
    receipt = retries(month, payload, 'a')
    action = decision(receipt)
    approval = decide()
    post(month, payload | {'requestId': uid()}, 409)
    post(february, payload, 409)
    post(action, approval, 404)
    post(action, decide(False), 404)
    require(not call('a', queue)['items'] and call('a', month)['blocked'] == 'Pending',
            'Even the tenant owner cannot approve or decline a personal month')
    for rights in ((READ, DECIDE), (REVIEW, DECIDE), (READ, SUBMIT)):
        shop.allow(*rights)
        call('b', queue, expected=403)
        post(action, approval, 403, 'b')
    shop.allow(READ, REVIEW)
    readonly = call('b', queue)
    item, = readonly['items']
    require(not readonly['canDecide'] and item['id'] == receipt['id'] and
            set(item) == {'id', 'month', 'version', 'previousId', 'submittedAt', 'report', 'stale'} and
            set(item['report']) == {'totalsTicks', 'intervals'} and
            all(set(i) == {'kind', 'start', 'end'} for i in item['report']['intervals']) and
            item['report']['totalsTicks'] == {'work': '15000000000', 'travel': '0', 'break': '10000000', 'gaps': '0'},
            'The reviewer receives only actual times, version and period references')
    post(action, approval, 403, 'b')
    shop.allow(READ, REVIEW, DECIDE)
    call('b', shop.staff, expected=403)
    call('b', own + '/' + work['id'], expected=404)
    post(action, {'requestId': uid()}, 400, 'b')
    foreign = post('', {'name': 'Anderer Monatsbetrieb', 'requestId': uid()}, 201)
    other = post(shop.root + '/organization/companies', {
        'revision': call('a', shop.organization)['revision'], 'name': 'Zweites Werk', 'legalForm': 'KG', 'seat': 'Ulm'
    })['selected']['id']
    for outside in (queue.replace(shop.root, '/' + foreign['id']), queue.replace(shop.company, other)):
        call('b', outside, expected=404)
        post(outside + '/' + receipt['id'] + '/decision', approval, 404, 'b')

    applicant, status = queued(shop, None, sql, hold_writes,
                               lambda: revise(applicant, branchId=shop.other, teamId=None),
                               lambda: post(action, approval, None, 'b'))
    require(status == 404 and not call('b', queue)['items'], 'A queued review observes the new branch')
    applicant = revise(applicant, branchId=None)
    post(action, approval, 404, 'b')
    post(month, payload, 403)
    applicant = revise(applicant, branchId=shop.branch, active=False)
    post(action, approval, 404, 'b')
    applicant = revise(applicant, active=True, membershipId=None, changeAccount=True)
    post(action, approval, 404, 'b')
    applicant = revise(applicant, membershipId=owner, changeAccount=True)
    reviewer = revise(shop.lead, branchId=None, teamId=None)
    post(action, approval, 403, 'b')
    reviewer = revise(reviewer, branchId=shop.other)
    post(action, approval, 404, 'b')
    reviewer = revise(reviewer, branchId=shop.branch)
    require(call('b', queue) == readonly | {'canDecide': True},
            'Both identities must have current, active and matching branch bindings')
    accepted = retries(action, approval, 'b')
    post(action, approval | {'approved': False}, 409, 'b')
    post(action, decide(), 409, 'b')
    shop.allow(READ, REVIEW)
    post(action, approval, 403, 'b')
    shop.allow(READ, REVIEW, DECIDE)
    reviewer = revise(reviewer, active=False)
    post(action, approval, 403, 'b')
    reviewer = revise(reviewer, active=True)
    require(post(action, approval, 200, 'b') == accepted and call('a', month)['blocked'] == 'Unchanged',
            'A final decision retry is scoped to the same authorized reviewer')
    original, = call('a', month)['items']
    post(month, payload | {'requestId': uid()}, 409)

    # A pending correction reaches a month with no existing part of the changed recording.
    feb = post(february, submit(february), 201)
    history = own + '/' + work['id'] + '/corrections'
    proposal = {'requestId': uid(), 'baseVersion': 0, 'end': '2025-02-01T00:15:00.0000001+01:00',
                'reason': 'Arbeitsende berichtigt'}
    change, status = queued(shop, applicant, sql, hold_writes, lambda: post(history, proposal, 201),
                            lambda: post(decision(feb), decide(), None, 'b'))
    require(status == 409 and call('b', queue)['items'][0]['stale'] and
            call('a', month)['blocked'] == 'Correction', 'A proposed extension also blocks February approval')
    post(decision(feb), decide(False), 201, 'b')
    require(call('a', february)['blocked'] == 'Correction', 'Both months are blocked while correction is open')
    shop.allow(READ, REVIEW, DECIDE, 'timetracking.corrections.read', 'timetracking.corrections.decide')
    post(scope + '/corrections/' + change['id'] + '/decision', decide(), 201, 'b')
    shop.allow(READ, REVIEW, DECIDE)
    jan = call('a', month)
    require(jan['items'] == [original] and jan['current']['totalsTicks']['work'] == '18000000000' and
            call('a', february)['current']['totalsTicks']['work'] == '9000000001',
            'The effective correction crosses Berlin midnight exactly without revising the previous approval')
    following = submit()
    with ThreadPoolExecutor(2) as pool:
        statuses = list(pool.map(lambda _: post(month, following | {'requestId': uid()}, None), range(2)))
    item, = call('b', queue)['items']
    require(sorted(statuses) == [201, 409] and item['version'] == 2 and item['previousId'] == receipt['id'],
            'Exactly one pending successor references the prior approval')
    _, status = queued(shop, applicant, sql, hold_writes,
                       lambda: record('2025-01-03T09:00:00Z', '2025-01-03T09:00:00.0000001Z'),
                       lambda: post(decision(item), decide(), None, 'b'))
    require(status == 409 and call('b', queue)['items'][0]['stale'], 'A later recording blocks waiting approval')
    post(decision(item), decide(False), 201, 'b')
    final = post(month, submit(), 201)
    post(decision(final), decide(), 201, 'b')
    latest, declined, prior = call('a', month)['items']
    require(prior == original and not declined['decision']['approved'] and latest['decision']['approved'] and
            latest['submission']['previousId'] == receipt['id'] and latest['submission']['version'] == 3 and
            latest['submission']['report']['totalsTicks']['work'] == '18000000001',
            'A later approved version keeps the first approval and intermediate rejection immutable')
    # Shortening can remove the last section of an already approved month.
    april = scope + '/me/periods/2025-04'
    last = record('2025-03-31T23:30:00+02:00', '2025-04-01T00:15:00+02:00')
    april_first = post(april, submit(april), 201)
    post(decision(april_first), approval, 409, 'b')  # Decision ID already used on another month.
    post(decision(april_first), decide(), 201, 'b')
    shortened = post(own + '/' + last['id'] + '/corrections',
                     proposal | {'requestId': uid(), 'end': '2025-03-31T23:55:00+02:00'}, 201)
    require(call('a', april)['blocked'] == 'Correction', 'The effective April portion blocks even a shortening')
    shop.allow(READ, REVIEW, DECIDE, 'timetracking.corrections.read', 'timetracking.corrections.decide')
    post(scope + '/corrections/' + shortened['id'] + '/decision', decide(), 201, 'b')
    shop.allow(READ, REVIEW, DECIDE)
    empty = post(april, submit(april), 201)
    post(decision(empty), decide(), 201, 'b')
    cleared, earlier = call('a', april)['items']
    require(cleared['submission']['previousId'] == april_first['id'] and
            not cleared['submission']['report']['intervals'] and
            cleared['submission']['report']['totalsTicks'] == dict.fromkeys(('work', 'travel', 'break', 'gaps'), '0')
            and earlier['submission']['report']['totalsTicks']['work'] == '9000000000'
            and all(item['decision']['approved'] for item in (cleared, earlier)),
            'A zero successor is explicit and never erases the original 15 minutes')

    def withdrawal(item):
        return scope + '/me/periods/' + item['id'] + '/withdraw'

    # Both operations serialize on the applicant. Exercise either order,
    # including a waiting withdrawal after approval and the converse.
    for index, withdraw_first in enumerate((True, False), start=5):
        stamp = '2025-0' + str(index)
        url = scope + '/me/periods/' + stamp
        record(stamp + '-05T08:00:00Z', stamp + '-05T08:30:00Z')
        pending = post(url, submit(url), 201)
        request = {'requestId': uid()}
        approval = decide()
        take_back = lambda: post(withdrawal(pending), request, None)
        accept = lambda: post(decision(pending), approval, None, 'b')
        operations = (take_back, accept) if withdraw_first else (accept, take_back)
        statuses = queued(shop, applicant, sql, hold_writes, *operations)
        entry, = call('a', url)['items']
        require(statuses == (201, 409) and not entry['canWithdraw'] and
                bool(entry['withdrawnAt']) == withdraw_first and (entry['decision'] is None) == withdraw_first and
                (withdraw_first or entry['decision']['approved']) and not call('b', queue)['items'],
                'One terminal outcome under concurrent withdrawal and approval, in either order')

    # Two requests remain in Hamburg while both people permanently transfer to Kiel.
    # The first is withdrawn by a non-owner here, the second via the ordinary web UI.
    shop.allow(READ, WRITE, SUBMIT)
    july = scope + '/me/periods/2025-07'
    record('2025-07-18T08:00:00Z', '2025-07-18T09:00:00Z', 'b')
    old = post(july, submit(july, 'b'), 201, 'b')
    original, = call('b', july)['items']
    require(original['canWithdraw'] and call('a', queue)['items'] == [original['submission']],
            'A submitted Hamburg month can originally be reviewed there')
    browser = scope + '/me/periods/2025-09'
    record('2025-09-03T08:00:00+02:00', '2025-09-03T10:00:00+02:00')
    for_browser = post(browser, submit(browser), 201)
    take_back = withdrawal(old)
    request = {'requestId': uid()}
    post(take_back, request, 404)  # The owner cannot withdraw another person's month.
    post(withdrawal(for_browser), request, 404, 'b')
    post(take_back, request | {'approved': False}, 400, 'b')
    for outside in (take_back.replace(shop.root, '/' + foreign['id']), take_back.replace(shop.company, other)):
        post(outside, request, 404, 'b')
    for rights in ((READ,), (SUBMIT,), (READ, REVIEW, DECIDE)):
        shop.allow(*rights)
        post(take_back, request, 403, 'b')
    shop.allow(READ, SUBMIT)
    revision = call('a', shop.organization)['revision']
    removed = call('a', grant, method='DELETE', body={'revision': revision})
    post(take_back, request, 404, 'b')
    call('a', grant, method='PUT', body={'revision': removed['revision']})
    reviewer = revise(reviewer, active=False)
    post(take_back, request, 403, 'b')
    reviewer = revise(reviewer, active=True, branchId=None)
    post(take_back, request, 403, 'b')
    reviewer = revise(reviewer, branchId=shop.other)
    post(decision(old), decide(), 404)
    require(not call('a', queue)['items'], 'The prior branch can no longer review the moved employee')
    applicant = revise(applicant, branchId=shop.other)
    post(decision(old), decide(False), 404)
    require(not call('a', queue)['items'] and call('b', july)['blocked'] == 'Pending',
            'The new branch cannot adjudicate an old branch submission either')
    require(retries(take_back, request, 'b') == old, 'One withdrawal closes the original request in Kiel')
    post(take_back, {'requestId': uid()}, 409, 'b')
    shop.allow(READ)
    post(take_back, request, 403, 'b')
    shop.allow(READ, SUBMIT)
    closed, = call('b', july)['items']
    require(closed['submission'] == original['submission'] and closed['withdrawnAt'] and
            not closed['canWithdraw'] and closed['decision'] is None,
            'Withdrawal leaves an immutable original and no review decision')
    new = post(july, submit(july, 'b'), 201, 'b')
    post(withdrawal(new), request, 409, 'b')  # A retry ID is bound to the original request.
    item, = call('a', queue)['items']
    require(new['id'] == item['id'] != old['id'] and item['version'] == 2 and item['previousId'] is None and
            item['report'] == original['submission']['report'], 'Only the fresh submission is reviewable in Kiel')
    post(decision(new), decide(), 201)
    post(withdrawal(new), {'requestId': uid()}, 409, 'b')
    latest, earlier = call('b', july)['items']
    require(latest['decision']['approved'] and not latest['withdrawnAt'] and earlier == closed and
            post(take_back, request, 200, 'b') == old, 'A retry cannot modify the successor approval')
    shop.allow(READ, REVIEW, DECIDE)
    post(decision(for_browser), decide(), 404, 'b')
    require(sql('SELECT time_tracking.period_grants_ok() AND time_tracking.withdrawal_grants_ok(), '
                '(SELECT count(*) FROM time_tracking.period_submission), (SELECT count(*) FROM time_tracking.period_decision), '
                '(SELECT count(*) FROM time_tracking.period_conflict), (SELECT count(*) FROM time_tracking.period_withdrawal)',
                'craftos_host_runtime').stdout.strip() == 't|0|0|0|0', 'Forced period isolation and minimal column grants')

    # One untouched month for the signed-in browser. DST fold, one tick, gap, travel and break.
    start, work_end = '2025-10-26T02:30:00+02:00', '2025-10-26T02:30:00.0000001+01:00'
    travel_end = '2025-10-26T02:40:00.0000001+01:00'
    resume, end = '2025-10-26T02:45:00.0000001+01:00', '2025-10-26T03:00:00.0000001+01:00'
    post(own, {'requestId': uid(), 'start': start, 'end': end,
               'intervals': [{'kind': kind, 'start': left, 'end': right} for kind, left, right in (
                   ('Work', start, work_end), ('Travel', work_end, travel_end), ('Break', resume, end))]}, 201)
    require(not call('b', queue)['items'], 'The monthly browser queue starts empty')

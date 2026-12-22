"""First P05-09 slice. Only ordinary operations on synthetic accounts and records."""

from concurrent.futures import ThreadPoolExecutor
import time
from uuid import UUID, uuid4

from staffing_fixture import Staffing


READ = 'timetracking.self.read'
WRITE = 'timetracking.self.write'
CORRECT = 'timetracking.self.correct'
REVIEW = 'timetracking.corrections.read'
DECIDE = 'timetracking.corrections.decide'


def uid():
    return str(uuid4())


def verify_corrections(base, accounts, sql, require, hold_writes):
    shop = Staffing(base, accounts, 'Zeitprüfung · Montage')
    shop.crew()
    call, post = shop.call, shop.post
    owner = next(member['membershipId'] for member in call('a', shop.staff)['workplace']['accounts']
                 if member['membershipId'] != shop.member)
    reviewer = shop.add('ZM-01', 'Robin Werk', 'Montage', membershipId=owner, changeAccount=True)
    scope = shop.root + '/time-tracking/companies/' + shop.company
    own = scope + '/me/timesheets'
    review = scope + '/corrections'

    def work(start, end):
        return {'requestId': uid(), 'start': start, 'end': end,
                'intervals': [{'kind': 'Work', 'start': start, 'end': end}]}

    def correction(end, version=0):
        return {'requestId': uid(), 'baseVersion': version, 'end': end, 'reason': 'Montage früher beendet'}

    def decide(approved=True):
        return {'requestId': uid(), 'approved': approved}

    def revise(person, **changes):
        details = {k: person[k] for k in ('name', 'job', 'branchId', 'teamId', 'active')}
        return post(shop.staff + '/' + person['id'], {'revision': person['revision'], 'details': details | changes})

    shop.allow(READ, WRITE)
    body = work('2027-05-04T08:00:00+02:00', '2027-05-04T10:00:00+02:00')
    original = post(own, body, 201, 'b')
    sheet = own + '/' + original['id']
    history = sheet + '/corrections'
    change = correction('2027-05-04T09:30:00+02:00')
    for rights in ((READ, WRITE), (READ, CORRECT), (WRITE, CORRECT)):
        shop.allow(*rights)
        post(history, change, 403, 'b')
    shop.allow(READ, WRITE, CORRECT)
    call('b', review, expected=403)
    call('a', history, expected=404)
    call('b', shop.staff, expected=403)
    for invalid in [change | {'reason': '  '}, change | {'reason': 'x' * 241}, change | {'end': body['end']},
                    change | {'end': body['start']}, change | {'end': '2027-05-04T08:30:00.00000001Z'},
                    {k: v for k, v in change.items() if k != 'baseVersion'}]:
        post(history, invalid, 400, 'b')
    post(history, change | {'baseVersion': 1}, 409, 'b')
    clean = call('b', history)
    require(clean['canRequest'] and clean['version'] == 0 and not clean['items'] and
            clean['effective'] == clean['original'] == original,
            'A request needs all personal rights, a reason and a valid change to the current version')
    with ThreadPoolExecutor(4) as pool:
        statuses = list(pool.map(lambda _: post(history, change, None, 'b'), range(4)))
    receipt = post(history, change | {'end': '2027-05-04T07:30:00Z'}, 200, 'b')
    post(history, change | {'reason': 'Andere Begründung'}, 409, 'b')
    post(history, correction('2027-05-04T09:00:00+02:00'), 409, 'b')
    pending = call('b', history)
    require(sorted(statuses) == [200, 200, 200, 201] and not pending['canRequest'] and
            len(pending['items']) == 1 and pending['items'][0]['decision'] is None and
            pending['effective'] == pending['original'] == call('b', sheet) == original,
            'One pending request under concurrent retries leaves the effective time unchanged')
    decision = review + '/' + receipt['id'] + '/decision'
    approval = decide()
    post(decision, approval, 403, 'b')
    queue = call('a', review)
    require(queue['canDecide'] and queue['items'] == [pending['items'][0]['request']] and
            set(queue['items'][0]) == {'id', 'baseVersion', 'start', 'previousEnd', 'proposedEnd',
                                      'reason', 'requestedAt'},
            'Only the proposal reaches the reviewer without staff lists or project data')
    post(decision, {'requestId': uid()}, 400)

    # Keep a real HR change ahead of a review. Both use the company staff lock.
    staff = UUID(shop.root[1:]).hex + '/' + UUID(shop.company).hex

    def waiting(count, key=staff, namespace='craftos.personnel'):
        deadline = time.monotonic() + 3
        while time.monotonic() < deadline:
            locks = sql("SELECT count(*) FROM pg_locks WHERE locktype='advisory' AND NOT granted "
                        f"AND classid=hashtext('{namespace}')::oid AND objid=hashtext('{key}')::oid")
            if locks.stdout.strip() == str(count):
                return
            time.sleep(.05)
        raise RuntimeError('Expecting queued changes in the synthetic company')

    with ThreadPoolExecutor(2) as pool:
        with hold_writes(staff):
            transfer = pool.submit(revise, shop.lead, branchId=shop.other, teamId=None)
            waiting(1)
            queued = pool.submit(post, decision, approval, None)
            waiting(2)
        person = transfer.result()
        require(queued.result() == 404 and not call('a', review)['items'],
                'After waiting for a branch change the pending request is no longer visible or decidable')
    person = revise(person, branchId=None)
    unassigned = call('b', history)
    require(unassigned['items'][0]['canWithdraw'] and not unassigned['canRequest'],
            'An active original applicant needs no branch for a withdrawal')
    post(decision, approval, 404)
    post(history, change, 403, 'b')
    person = revise(person, branchId=shop.branch, active=False)
    post(decision, approval, 404)
    person = revise(person, active=True, membershipId=None, changeAccount=True)
    post(decision, approval, 404)
    person = revise(person, membershipId=shop.member, changeAccount=True)
    reviewer = revise(reviewer, branchId=None, teamId=None)
    call('a', review, expected=403)
    post(decision, approval, 403)
    reviewer = revise(reviewer, branchId=shop.other)
    post(decision, approval, 404)
    reviewer = revise(reviewer, branchId=shop.branch)
    grant = shop.organization + '/members/' + shop.peer
    revision = call('a', shop.organization)['revision']
    withdrawn = call('a', grant, method='DELETE', body={'revision': revision})
    post(decision, approval, 404)
    call('b', history, expected=404)
    call('a', grant, method='PUT', body={'revision': withdrawn['revision']})
    require(call('a', review) == queue and call('b', history) == pending,
            'Restoring active company and branch bindings brings back exactly the original pending proposal')
    with ThreadPoolExecutor(4) as pool:
        statuses = list(pool.map(lambda _: post(decision, approval, None), range(4)))
    require(sorted(statuses) == [200, 200, 200, 201] and post(decision, approval) == receipt | {'approved': True},
            'Exactly one approval, including concurrent identical retries')
    post(decision, approval | {'approved': False}, 409)
    post(decision, decide(), 409)
    current = call('b', history)
    effective = call('b', sheet)
    require(current['version'] == 1 and current['effective'] == effective and current['original'] == original and
            current['items'][0]['decision']['approved'] and effective['totalsTicks']['work'] == '54000000000' and
            effective['end'] == call('b', own)['items'][0]['end'] == '2027-05-04T07:30:00Z' and
            post(own, body, 200, 'b') == original and post(history, change, 200, 'b') == receipt and
            not call('a', review)['items'], '120 to 90 minutes only on approval. Retries still confirm originals')
    post(history, correction('2027-05-04T09:00:00+02:00'), 409, 'b')
    post(own, work('2027-05-04T07:29:59.9999999Z', '2027-05-04T08:00:00Z'), 409, 'b')
    post(own, work('2027-05-04T07:30:00Z', '2027-05-04T08:00:00Z'), 201, 'b')
    post(history, correction('2027-05-04T07:30:00.0000001Z', 1), 409, 'b')
    rejected = post(history, correction('2027-05-04T07:00:00Z', 1), 201, 'b')
    post(review + '/' + rejected['id'] + '/decision', decide(False), 201)
    declined = call('b', history)
    require(declined['version'] == 1 and declined['effective'] == effective and
            declined['items'][1:] == current['items'] and not declined['items'][0]['decision']['approved'],
            'One tick of overlap is rejected in both directions. A declined proposal retains the prior version')

    # A withdrawal after an approval is a neutral event. It must not reappear
    # in either page of the 20+1 review below.
    def withdrawal(path, item):
        return path + '/' + item['id'] + '/withdraw'

    post(withdrawal(history, receipt), {'requestId': uid()}, 409, 'b')
    post(withdrawal(history, rejected), {'requestId': uid()}, 409, 'b')
    revision_request = post(history, correction('2027-05-04T07:15:00Z', 1), 201, 'b')
    take_back = withdrawal(history, revision_request)
    payload = {'requestId': uid()}
    post(take_back, payload, 404)  # Owner cannot withdraw another person's correction.
    post(take_back, payload | {'approved': False}, 400, 'b')
    post(take_back, {}, 400, 'b')
    post(take_back.replace(original['id'], uid()), payload, 404, 'b')
    for rights in ((READ, WRITE), (READ, CORRECT), (WRITE, CORRECT), (READ, REVIEW, DECIDE)):
        shop.allow(*rights)
        post(take_back, payload, 403, 'b')
    shop.allow(READ, CORRECT)
    require(not call('b', history)['items'][0]['canWithdraw'], 'Read-only history has no withdrawal action')
    shop.allow(READ, WRITE, CORRECT)
    revision = call('a', shop.organization)['revision']
    removed = call('a', grant, method='DELETE', body={'revision': revision})
    post(take_back, payload, 404, 'b')
    call('a', grant, method='PUT', body={'revision': removed['revision']})
    # HR forbids a second active binding. Changing the employee on this same
    # account must not transfer ownership of the original request.
    post(shop.staff, {'number': 'ZM-02', 'details': {'name': 'Alex Beispiel', 'job': 'Montage',
         'active': True, 'membershipId': shop.member, 'changeAccount': True}}, 409)
    person = revise(person, active=False)
    post(take_back, payload, 403, 'b')
    person = revise(person, membershipId=None, changeAccount=True)
    reviewer = revise(reviewer, membershipId=None, changeAccount=True)
    person = revise(person, active=True, membershipId=owner, changeAccount=True)
    post(take_back, payload, 404)  # Same employee but a different account and membership.
    person = revise(person, membershipId=None, changeAccount=True)
    reviewer = revise(reviewer, membershipId=owner, changeAccount=True)
    substitute = revise(shop.second, membershipId=shop.member, changeAccount=True)
    post(take_back, payload, 404, 'b')
    revise(substitute, membershipId=None, changeAccount=True)
    person = revise(person, membershipId=shop.member, changeAccount=True)
    before = call('b', history)
    require(before['items'][0]['canWithdraw'] and not before['canRequest'], 'Only the original applicant can withdraw')
    with ThreadPoolExecutor(4) as pool:
        statuses = list(pool.map(lambda _: post(take_back, payload, None, 'b'), range(4)))
    after = call('b', history)
    neutral = after['items'][0]
    require(sorted(statuses) == [200, 200, 200, 201] and neutral['withdrawnAt'] and not neutral['canWithdraw'] and
            neutral['decision'] is None and neutral['request'] == before['items'][0]['request'] and
            after['items'][1:] == declined['items'] and after['canRequest'] and after['version'] == 1 and
            after['original'] == original and after['effective'] == effective and not call('a', review)['items'],
            'One withdrawal leaves the approved work time, prior decisions and proposal unchanged')
    post(take_back, {'requestId': uid()}, 409, 'b')
    post(review + '/' + revision_request['id'] + '/decision', decide(False), 409)
    shop.allow(READ, CORRECT)
    post(take_back, payload, 403, 'b')
    shop.allow(READ, WRITE, CORRECT)
    again = post(history, correction('2027-05-04T07:15:00Z', 1), 201, 'b')
    post(withdrawal(history, again), payload, 409, 'b')
    post(review + '/' + again['id'] + '/decision', decide(False), 201)
    require(post(take_back, payload, 200, 'b') == revision_request and call('b', history)['items'][1:] == after['items'],
            'Retry confirms only the original withdrawal after a new request and decision')

    # Owner as requester. The second account gets just the review rights.
    owner_sheet = post(own, body, 201)
    owner_history = own + '/' + owner_sheet['id'] + '/corrections'
    owner_request = post(owner_history, change, 201)
    owner_decision = review + '/' + owner_request['id'] + '/decision'
    post(owner_decision, decide(), 404)
    post(owner_decision, decide(False), 404)
    require(not call('a', review)['items'], 'The tenant owner cannot act on either outcome of an own request')

    # Keep the reviewer's own request open. Interleave dates so neither work-date
    # ordering can substitute for the ascending correction IDs.
    ids = []
    for day in (*range(1, 22, 2), *range(2, 22, 2)):
        date = f'2026-01-{day:02d}T'
        entry = post(own, work(date + '08:00:00Z', date + '09:00:00Z'), 201, 'b')
        request = post(own + '/' + entry['id'] + '/corrections', correction(date + '08:45:00Z'), 201, 'b')
        ids.append(request['id'])
    ids.sort()
    first = call('a', review)
    require(len(set(ids)) == 21 and first['next'] == ids[19] and
            [item['id'] for item in first['items']] == ids[:20],
            'The first correction page contains exactly 20 eligible IDs in ascending order')
    continuation = review + '?after=' + first['next']
    last = call('a', continuation)
    require(last['next'] is None and [item['id'] for item in last['items']] == ids[20:],
            'The exclusive cursor returns only the 21st correction, without duplicates or own requests')

    moved = revise(person, branchId=shop.other)
    for url in (review, continuation):
        hidden = call('a', url)
        require(not hidden['items'] and hidden['next'] is None,
                'Neither correction page reveals requests after the applicant changes branch')
    person = revise(moved, branchId=shop.branch)
    require(call('a', review) == first and call('a', continuation) == last,
            'Restoring the branch restores the same pages and cursor')
    post(review + '/' + first['next'] + '/decision', decide(), 201)
    remaining = ids[:19] + ids[20:]
    refreshed = call('a', review)
    require(refreshed['next'] is None and [item['id'] for item in refreshed['items']] == remaining,
            'After approval at the boundary the former last correction fills slot 20')
    for item in remaining:
        post(review + '/' + item + '/decision', decide(False), 201)

    for rights in ((READ, DECIDE), (REVIEW, DECIDE)):
        shop.allow(*rights)
        call('b', review, expected=403)
        post(owner_decision, decide(), 403, 'b')
    shop.allow(READ, REVIEW, DECIDE)
    require(call('b', review)['canDecide'], 'Reviewer access is checked when opening the queue')
    shop.allow(READ, REVIEW)
    require(not call('b', review)['canDecide'] and call('b', review)['items'][0]['id'] == owner_request['id'],
            'A reader sees the proposal without decision or staff rights')
    call('b', owner_history, expected=403)
    post(owner_decision, decide(False), 403, 'b')
    shop.allow(READ, REVIEW, DECIDE)
    call('b', shop.staff, expected=403)
    foreign = post('', {'name': 'Anderes Prüfwerk', 'requestId': uid()}, 201)
    other = post(shop.root + '/organization/companies', {
        'revision': call('a', shop.organization)['revision'], 'name': 'Zweites Werk', 'legalForm': 'KG', 'seat': 'Ulm'
    })['selected']['id']
    for outside in (review.replace(shop.root, '/' + foreign['id']), review.replace(shop.company, other)):
        call('b', outside, expected=404)
        post(outside + '/' + owner_request['id'] + '/decision', decide(), 404, 'b')
    shop.allow(READ, WRITE, CORRECT)
    for outside in (take_back.replace(shop.root, '/' + foreign['id']), take_back.replace(shop.company, other)):
        post(outside, payload, 404, 'b')
    shop.allow(READ, REVIEW, DECIDE)
    with ThreadPoolExecutor(2) as pool:
        decisions = list(pool.map(lambda item: post(owner_decision, item, None, 'b'), [decide(), decide(False)]))
    final = call('a', owner_history)
    require(sorted(decisions) == [201, 409] and len(final['items']) == 1 and
            final['items'][0]['decision']['approved'] == (decisions[0] == 201) and
            final['version'] == (1 if decisions[0] == 201 else 0),
            'Opposite simultaneous decisions leave exactly one outcome in the history')

    # A later recording can fill an extension under review. Rejection remains possible.
    gap = post(own, work('2027-06-07T08:00:00Z', '2027-06-07T09:00:00Z'), 201)
    gap_history = own + '/' + gap['id'] + '/corrections'
    proposed = post(gap_history, correction('2027-06-07T09:00:00.0000001Z'), 201)
    action = review + '/' + proposed['id'] + '/decision'
    post(own, work('2027-06-07T09:00:00Z', '2027-06-07T09:30:00Z'), 201)
    post(action, decide(), 409, 'b')
    post(action, decide(False), 201, 'b')
    require(call('a', gap_history)['effective'] == gap, 'A competing recording blocks a one-tick extension')

    # Simultaneous different requests share one slot. A competing recording then
    # races for exactly the one tick being added. The winning state is observable.
    base_sheet = post(own, work('2027-06-08T08:00:00Z', '2027-06-08T09:00:00Z'), 201)
    competing = own + '/' + base_sheet['id'] + '/corrections'
    proposals = [correction('2027-06-08T09:00:00.0000001Z') | {'reason': label}
                 for label in ('Ende abgeglichen', 'Ende ergänzt')]
    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(lambda item: post(competing, item, None), proposals))
    open_items = call('a', competing)['items']
    require(sorted(results) == [201, 409] and len(open_items) == 1 and
            open_items[0]['request']['reason'] == proposals[results.index(201)]['reason'],
            'Concurrent different requests occupy one slot only')
    race_action = review + '/' + open_items[0]['request']['id'] + '/decision'
    adjacent = work('2027-06-08T09:00:00Z', '2027-06-08T09:30:00Z')
    with ThreadPoolExecutor(2) as pool:
        approve = pool.submit(post, race_action, decide(), None, 'b')
        record = pool.submit(post, own, adjacent, None)
    require(sorted([approve.result(), record.result()]) == [201, 409] and
            call('a', competing)['version'] == (1 if approve.result() == 201 else 0),
            'An extension and a recording cannot commit overlapping time concurrently')
    if approve.result() == 409:
        post(race_action, decide(False), 201, 'b')

    night = post(own, work('2027-10-30T23:55:00+02:00', '2027-10-31T03:00:00+01:00'), 201)
    night_history = own + '/' + night['id'] + '/corrections'
    for version, offset, ticks in [(0, '+02:00', '93000000001'), (1, '+01:00', '129000000001')]:
        proposed = post(night_history, correction('2027-10-31T02:30:00.0000001' + offset, version), 201)
        post(review + '/' + proposed['id'] + '/decision', decide(), 201, 'b')
        state = call('a', night_history)
        require(state['effective']['totalsTicks']['work'] == ticks and state['version'] == version + 1 and
                state['original'] == night, 'Berlin midnight and both autumn offsets preserve the exact tick')

    # Queue a withdrawal and a decision on the same person lock in both orders.
    key = staff + '/' + UUID(reviewer['id']).hex
    for day, withdraw_first in ((1, True), (2, False)):
        date = f'2027-11-{day:02d}T'
        entry = post(own, work(date + '08:00:00Z', date + '09:00:00Z'), 201)
        changes = own + '/' + entry['id'] + '/corrections'
        proposal = post(changes, correction(date + '08:45:00Z'), 201)
        take = (withdrawal(changes, proposal), {'requestId': uid()}, None)
        approve = (review + '/' + proposal['id'] + '/decision', decide(), None, 'b')
        operations = (take, approve) if withdraw_first else (approve, take)
        with ThreadPoolExecutor(2) as pool:
            with hold_writes(key):
                first = pool.submit(post, *operations[0])
                waiting(1, key, 'craftos.time_tracking')
                second = pool.submit(post, *operations[1])
                waiting(2, key, 'craftos.time_tracking')
        closed = call('a', changes)
        outcome, = closed['items']
        require((first.result(), second.result()) == (201, 409) and not call('b', review)['items'] and
                bool(outcome['withdrawnAt']) == withdraw_first and not outcome['canWithdraw'] and
                (outcome['decision'] is None if withdraw_first else outcome['decision']['approved']) and
                closed['version'] == (0 if withdraw_first else 1) and
                closed['effective']['totalsTicks']['work'] == ('36000000000' if withdraw_first else '27000000000'),
                'Only the first operation closes the request. Withdrawal first = ' + str(withdraw_first))

    # Both applicants move permanently. Keep the owner's original request for the browser.
    entry = post(own, work('2027-11-12T08:00:00+01:00', '2027-11-12T10:00:00+01:00'), 201)
    changes = own + '/' + entry['id'] + '/corrections'
    old = post(changes, correction('2027-11-12T09:30:00+01:00'), 201)
    old_decision = review + '/' + old['id'] + '/decision'
    require(call('b', review)['items'][0]['id'] == old['id'], 'Old branch initially sees the request')
    shop.allow(READ, WRITE, CORRECT)
    former = post(history, correction('2027-05-04T07:15:00Z', 1), 201, 'b')
    shop.allow(READ, REVIEW, DECIDE)
    revise(reviewer, branchId=shop.other)
    post(old_decision, decide(), 404, 'b')
    require(not call('b', review)['items'], 'No decision in Hamburg after the applicant leaves')
    revise(person, branchId=shop.other)
    post(old_decision, decide(), 404, 'b')
    post(review + '/' + former['id'] + '/decision', decide(), 404)
    shop.allow(READ, WRITE, CORRECT)
    post(withdrawal(history, former), {'requestId': uid()}, 201, 'b')
    moved = call('b', history)
    require(moved['canRequest'] and moved['effective'] == effective and moved['version'] == 1 and
            moved['items'][0]['withdrawnAt'] and moved['items'][0]['decision'] is None,
            'Withdrawal in Kiel retains the approved work end from Hamburg')
    fresh = post(history, correction('2027-05-04T07:15:00Z', 1), 201, 'b')
    require([r['id'] for r in call('a', review)['items']] == [fresh['id']],
            'Only a new request can be reviewed in Kiel')
    post(review + '/' + fresh['id'] + '/decision', decide(), 201)
    latest = call('b', history)
    require(latest['version'] == 2 and latest['items'][1:] == moved['items'] and
            latest['effective']['totalsTicks']['work'] == '45000000000',
            'New approval in Kiel retains the full earlier history')
    shop.allow(READ, REVIEW, DECIDE)
    require(sql('SELECT time_tracking.correction_grants_ok() AND time_tracking.correction_withdrawal_grants_ok(), '
                '(SELECT count(*) FROM time_tracking.correction), '
                '(SELECT count(*) FROM time_tracking.correction_withdrawal), '
                '(SELECT count(*) FROM time_tracking.correction_decision), '
                '(SELECT count(*) FROM time_tracking.correction_conflict)', 'craftos_host_runtime')
            .stdout.strip() == 't|0|0|0|0', 'No unscoped runtime rows. Column permissions and forced isolation verified')
    # A separate owner recording and a review-only second account are ready in Chromium.
    post(own, work('2028-04-25T08:00:00+02:00', '2028-04-25T10:00:00+02:00'), 201)
    require(not call('b', review)['items'], 'The browser starts with an empty review queue')
    return night_history

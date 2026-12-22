"""Allocate saved work to visible project tasks in one synthetic tenant on the migrated host."""
from concurrent.futures import ThreadPoolExecutor
import json
from uuid import UUID, uuid4

from staffing_fixture import Staffing
from time_periods_smoke import queued


READ = ('timetracking.self.read', 'timetracking.self.allocate', 'crm.customers.read',
        'crm.properties.read', 'projects.directory.read', 'projects.orders.read')
WRITE = ('timetracking.self.write', 'timetracking.billability.set')
RIGHTS = READ + WRITE


def uid():
    return str(uuid4())


def verify_own_allocations(base, accounts, sql, require, hold_writes):
    shop = Staffing(base, accounts, 'Auftragszeiten · Werkprojekt')
    shop.crew()
    call, post = shop.call, shop.post
    owner = call('a')['userId']
    shop.allow(*RIGHTS)
    root = shop.root
    times = root + '/time-tracking/companies/' + shop.company + '/me/timesheets'
    customers = root + '/crm/customers'
    customer = post(customers, {'requestId': uid(), 'customer': {
        'number': 'K-28', 'kind': 'business', 'name': 'Werkprojekt GmbH'}}, 201)['customer']['id']
    prefix = root + '/projects/customers/' + customer
    projects = prefix + '/projects'
    project = post(projects, {'companyId': shop.company, 'number': 'P-28', 'name': 'Werkumbau'})['id']
    file = projects + '/' + project + '/file'
    state = call('a', file)

    def change(**action):
        nonlocal state
        state = post(file, {'revision': state['revision']} | action)

    change(leaderId=owner)
    change(phase={'title': 'Ausbau'})
    phase = state['schedule']['phases'][0]['id']

    def add_task(spec):
        before = {row['task']['id'] for row in state['schedule']['items']}
        change(task=spec)
        key = next(row['task']['id'] for row in state['schedule']['items'] if row['task']['id'] not in before)
        return spec | {'id': key}

    def plan(number, title, location, restricted=False):
        site = post(customers + '/' + customer + '/properties', {'number': number, 'name': location})['property']['id']
        order = post(prefix + '/orders', {'companyId': shop.company, 'number': 'A-' + number, 'title': location})
        change(order={'orderId': order['id'], 'responsibleId': owner})
        change(site={'propertyId': site, 'readers': [owner] if restricted else []})
        change(package={'title': 'Paket ' + number, 'trade': 'Elektro', 'orderId': order['id'], 'siteId': site,
                        'responsibleId': owner, 'start': '2027-01-01', 'end': '2027-04-30', 'done': False})
        package = next(row['id'] for row in state['packages'] if row['siteId'] == site)
        activity = add_task({'kind': 'task', 'title': title, 'phaseId': phase, 'packageId': package,
                             'responsibleId': shop.peer, 'earliest': '2027-02-01', 'days': 1,
                             'predecessors': [], 'steps': [], 'done': False})
        return activity, site, order['id']

    mount, hall, first = plan('101', 'Montage', 'Werkhalle')
    review, office, second = plan('102', 'Prüfung', 'Büro')
    private, annex, _ = plan('103', 'Sonderauftrag', 'Nebenwerk', True)
    extra = {key: value for key, value in mount.items() if key != 'id'}
    milestone = add_task(extra | {'title': 'Übergabe', 'kind': 'milestone'})
    done = add_task(extra | {'title': 'Abgeschlossen'})
    change(task=done | {'done': True})

    def record(start, end, intervals=None, account='b'):
        return post(times, {'requestId': uid(), 'start': start, 'end': end,
                            'intervals': intervals or [{'kind': 'Work', 'start': start, 'end': end}]}, 201, account)

    start, middle, end = '2027-02-01T08:00:00Z', '2027-02-01T08:45:00Z', '2027-02-01T10:00:00Z'
    sheet = record(start, end)
    detail = times + '/' + sheet['id']
    path = detail + '/allocations'
    choices = detail + '/activities?customerId=' + customer + '&projectId=' + project

    def entry(task=mount, begin=start, finish=middle, billable=True):
        return {'requestId': uid(), 'customerId': customer, 'projectId': project, 'projectRevision': state['revision'],
                'taskId': task['id'], 'start': begin, 'end': finish, 'billable': billable}

    def save(body, status=201, url=path):
        return post(url, body, status, 'b')

    call('a', path, expected=403)
    post(path, entry(), 403)
    require(call('b', times)['canViewAllocations'], 'Only a qualified personal list offers allocations')
    options = call('b', choices)
    require(options['projectRevision'] == state['revision'] and
            [(row['taskId'], row['packageId'], row['orderId'], row['siteId']) for row in options['items']] ==
            [(mount['id'], mount['packageId'], first, hall), (review['id'], review['packageId'], second, office)],
            'Only open visible tasks have a server-derived package, suborder and site')
    save(entry(private), 404)  # Named as responsible but outside the site readers.
    save({k: v for k, v in entry().items() if k != 'billable'}, 400)
    save(entry(milestone), 404)
    save(entry(done), 409)
    other = post(projects, {'companyId': shop.company, 'number': 'P-29', 'name': 'Anbau'})['id']
    save(entry() | {'projectId': other}, 404)
    elsewhere = post(customers, {'requestId': uid(), 'customer': {
        'number': 'K-29', 'kind': 'business', 'name': 'Zweites Werk'}}, 201)['customer']['id']
    save(entry() | {'customerId': elsewhere}, 404)
    stale = entry()
    change(phase={'title': 'Übergabe'})
    save(stale, 409)
    require(not call('b', path)['items'], 'Invalid or outdated bindings leave no allocations')

    request = entry()
    with ThreadPoolExecutor(4) as pool:
        statuses = list(pool.map(lambda _: save(request, None), range(4)))
    require(sorted(statuses) == [200, 200, 200, 201], 'Four concurrent attempts append exactly one allocation')
    receipt = save(request | {'start': '2027-02-01T09:00:00+01:00'}, 200)
    for field in ({'taskId': review['id']}, {'projectRevision': state['revision'] - 1},
                  {'billable': False}, {'end': '2027-02-01T08:45:00.0000001Z'}):
        save(request | field, 409)
    save(entry(review, '2027-02-01T08:44:59.9999999Z', end), 409)
    last = '2027-02-01T09:15:00Z'
    save(entry(review, middle, last, False))
    result = call('b', path)
    totals = {'assigned': '45000000000', 'billable': '27000000000', 'nonBillable': '18000000000'}
    require(result['workTicks'] == '72000000000' and result['totalsTicks'] == totals and result['canAllocate']
            and result['projects'] == [{'id': project, 'label': 'P-28 · Werkumbau', 'totalsTicks': totals}]
            and [row['id'] for row in result['orders']] == [first, second]
            and [row['id'] for row in result['tasks']] == [mount['id'], review['id']]
            and [row['totalsTicks']['assigned'] for row in result['orders']] == ['27000000000', '18000000000']
            and [row['totalsTicks']['billable'] for row in result['tasks']] == ['27000000000', '0']
            and result['items'][0]['id'] == receipt['id'] and result['items'][1]['activity']['siteId'] == office
            and call('b', detail) == sheet and call('a', file) == state,
            '120 minutes remain work, with 75 assigned and 45 billable. Neither the sheet nor project actuals change')

    for missing in RIGHTS:
        shop.allow(*(right for right in RIGHTS if right != missing))
        save(request, 403)
        call('b', choices, expected=403)
        if missing in WRITE:
            require(call('b', path) == result | {'canAllocate': False}, 'Read-only totals survive lost write rights')
        else:
            call('b', path, expected=403)
    shop.allow(*RIGHTS)
    change(site={'propertyId': hall, 'readers': [owner]})
    partial = call('b', path)
    require([item['id'] for item in partial['orders']] == [second]
            and partial['totalsTicks'] == {'assigned': '18000000000', 'billable': '0', 'nonBillable': '18000000000'},
            'Current site restrictions also filter stored allocations and every total')
    save(request, 404)
    save(entry(review, start, middle), 409)
    change(site={'propertyId': hall, 'readers': []})
    require(call('b', path) == result and save(request, 200) == receipt,
            'Restoring site access reveals the original entries and the same receipt at a newer plan revision')

    def archive(url, revision, archived):
        call('a', url + '/archive', method='PUT', body={'revision': revision, 'archived': archived})

    location = root + '/crm/properties/' + office
    archive(location, 1, True)
    require([row['id'] for row in call('b', path)['orders']] == [first], 'Archived sites leave no selectable link')
    save(entry(review, last, end), 404)
    archive(location, 2, False)
    archive(customers + '/' + customer, 1, True)
    require(not call('b', path)['items'], 'An archived customer is outside current allocation scope')
    save(request, 404)
    archive(customers + '/' + customer, 2, False)

    other_company = post(root + '/organization/companies', {
        'revision': 8, 'name': 'Zweites Werk', 'legalForm': 'KG', 'seat': 'Ulm'})['selected']['id']
    foreign = post('', {'name': 'Separater Testbetrieb', 'requestId': uid()}, 201)['id']
    for outside in (path.replace(shop.company, other_company), path.replace(root, '/' + foreign)):
        call('b', outside, expected=404)
        save(request, 404, outside)
    membership = next(a['membershipId'] for a in call('a', shop.staff)['workplace']['accounts']
                      if a['membershipId'] != shop.member)
    shop.add('WP-28', 'Robin West', 'Montage', membershipId=membership, changeAccount=True)
    call('a', path, expected=404)
    post(path, request, 404)
    personal = record(start, end, account='a')
    personal_path = times + '/' + personal['id'] + '/allocations'
    outside_project = post(projects, {'companyId': other_company, 'number': 'P-30', 'name': 'Werk Süd'})['id']
    post(personal_path, entry() | {'projectId': outside_project}, 404)
    post(personal_path, entry(), 201)
    require(call('b', path) == result, 'Even the owner has a distinct personal scope')

    a, b = '2027-10-30T23:50:00+02:00', '2027-10-31T02:30:00+02:00'
    c, d = '2027-10-31T02:30:00+01:00', '2027-10-31T02:30:00.0000001+01:00'
    e, f, g = '2027-10-31T02:45:00+01:00', '2027-10-31T02:50:00+01:00', '2027-10-31T03:00:00+01:00'
    h = '2027-10-31T03:30:00+01:00'
    night = record(a, h, [{'kind': kind, 'start': left, 'end': right} for kind, left, right in (
        ('Work', a, b), ('Work', b, c), ('Travel', c, d), ('Work', d, e), ('Break', e, f), ('Work', g, h))])
    at_night = times + '/' + night['id'] + '/allocations'
    for left, right in ((a, d), (c, d), (d, f), (f, h), (g, '2027-10-31T03:30:00.0000001+01:00')):
        save(entry(review, left, right), 409, at_night)
    save(entry(review, a, c), 201, at_night)
    save(entry(review, d, '2027-10-31T02:30:00.0000002+01:00', False), 201, at_night)
    require(call('b', at_night)['totalsTicks'] ==
            {'assigned': '132000000001', 'billable': '132000000000', 'nonBillable': '1'},
            'Across local midnight and the repeated Berlin hour, only exact work ticks are counted')
    contenders = [entry(mount, g, '2027-10-31T03:15:00.0000001+01:00'), entry(review, '2027-10-31T03:15:00+01:00', h)]
    with ThreadPoolExecutor(2) as pool:
        statuses = list(pool.map(lambda item: save(item, None, at_night), contenders))
    require(sorted(statuses) == [201, 409] and len(call('b', at_night)['items']) == 3,
            'One tick of concurrent overlap on distinct orders has exactly one winner')
    require(sql('SELECT time_tracking.allocation_grants_ok(), (SELECT count(id) FROM time_tracking.allocation)',
                'craftos_host_runtime').stdout.strip() == 't|0', 'The unscoped runtime sees no allocations')

    # A separate approved source uses the existing project workflow. No own allocation is handed over.
    require(not state['values'], 'Own allocations did not append a project source')
    change(site={'propertyId': annex, 'readers': [owner, shop.peer]})
    change(entry={'packageId': mount['packageId'], 'stage': 'actual', 'metric': 'time', 'amount': '0.25',
                  'unit': 'H', 'source': 'Getrennter Prüffall'})
    source = state['values'][0]
    require(source['approvedBy'] is None and not call('b', file)['values'],
            'Own allocation rights do not grant access to project actuals')
    shop.allow(*RIGHTS, 'projects.time.read', 'projects.values.approve')
    post(file, {'revision': state['revision'], 'approve': source['id']}, 200, 'b')
    state = call('a', file)
    require(len(state['values']) == 1 and state['values'][0]['approvedBy'] == shop.peer
            and state['values'][0]['amount'] == '0.25' and call('b', path) == result,
            'Independent project approval leaves the own allocation totals unchanged')
    shop.allow(*RIGHTS)
    change(site={'propertyId': annex, 'readers': [owner]})
    require(call('b', choices)['items'] == options['items'], 'The browser starts with the original two visible tasks')

    # The same synthetic project supplies the time-correction coverage checks.
    shop.allow(*RIGHTS, 'timetracking.self.correct')
    queue = times.removesuffix('/me/timesheets') + '/corrections'

    def request_end(url, version, finish, status=201):
        return post(url + '/corrections', {'requestId': uid(), 'baseVersion': version,
                                           'end': finish, 'reason': 'Arbeitsende berichtigt'}, status, 'b')

    def decide(receipt, approved=True, status=201):
        return post(queue + '/' + receipt['id'] + '/decision',
                    {'requestId': uid(), 'approved': approved}, status)

    before = '2027-03-01T08:00:00+01:00'
    tail = '2027-03-01T11:30:00+01:00'
    noon = '2027-03-01T12:00:00+01:00'
    later = '2027-03-01T12:10:00+01:00'
    original = record(before, noon)
    work = times + '/' + original['id']
    assignments = work + '/allocations'
    history = work + '/corrections'
    linked = entry(mount, tail, noon)
    saved = save(linked, url=assignments)
    allocation = call('b', assignments)
    unchanged = call('b', history)
    change(site={'propertyId': hall, 'readers': [owner]})
    require(not call('b', assignments)['items'], 'The allocation is outside the new site visibility')
    shop.allow('timetracking.self.read', 'timetracking.self.write', 'timetracking.self.correct')
    call('b', assignments, expected=403)
    require(request_end(work, 0, '2027-03-01T11:59:59.9999999+01:00', 409) is None and
            call('b', history) == unchanged and unchanged['version'] == 0 and
            unchanged['original'] == unchanged['effective'] == call('b', work) == original,
            'A hidden 11:30–12:00 allocation blocks even one tick of lost coverage without disclosing project details')
    decide(request_end(work, 0, later))
    shop.allow(*RIGHTS, 'timetracking.self.correct')
    require(call('b', assignments)['workTicks'] == '150000000000', 'The approved extension changes work only')
    decide(request_end(work, 1, noon))
    change(site={'propertyId': hall, 'readers': []})
    require(call('b', history)['version'] == 2 and call('b', work) == original and
            call('b', assignments) == allocation and save(linked, 200, assignments) == saved,
            'A real correction back to the exact hidden end preserves the original allocation and receipt')
    save(entry(review, noon, '2027-03-01T12:00:00.0000001+01:00'), 409, assignments)
    pending = request_end(work, 2, later)
    subsequent = entry(review, before, '2027-03-01T08:30:00+01:00')
    save(subsequent, url=assignments)
    require(decide(pending, status=409) is None and call('b', work) == original and
            call('b', history)['version'] == 2 and len(call('b', assignments)['items']) == 2,
            'Even an otherwise covered new allocation makes the pending proposal stale')
    decide(pending, False)
    replacement = request_end(work, 2, later)
    save(subsequent, 200, assignments)
    decide(replacement)
    require(call('b', history)['version'] == 3 and call('b', assignments)['workTicks'] == '150000000000',
            'A fresh proposal works and an allocation retry makes no new entry')
    save(entry(review, noon, later), url=assignments)

    # Either the shorter work or the overlapping allocation commits, never both.
    race = record('2027-03-02T08:00:00Z', '2027-03-02T10:00:00Z')
    race_path = times + '/' + race['id']
    pending = request_end(race_path, 0, '2027-03-02T09:30:00Z')
    last_tick = entry(mount, '2027-03-02T09:30:00Z', '2027-03-02T09:30:00.0000001Z')
    with ThreadPoolExecutor(2) as pool:
        decision = pool.submit(decide, pending, True, None)
        placement = pool.submit(save, last_tick, None, race_path + '/allocations')
    require(sorted([decision.result(), placement.result()]) == [201, 409] and
            bool(call('b', race_path + '/allocations')['items']) == (placement.result() == 201) and
            (call('b', race_path)['end'] == '2027-03-02T09:30:00Z') == (decision.result() == 201),
            'A one-tick allocation and a conflicting approval have exactly one winner')
    if decision.result() == 409:
        decide(pending, False)
    require(call('a', file) == state, 'Time corrections do not change project approvals or actuals')
    shop.allow(*RIGHTS)

    # One allocation on the boundary is still a subset of work. Keep its reference
    # in both snapshots after the employee loses project and site visibility.
    periods = times.removesuffix('/me/timesheets') + '/periods'
    jan = times.removesuffix('/timesheets') + '/periods/2025-01'
    feb = times.removesuffix('/timesheets') + '/periods/2025-02'
    left, right = '2025-01-31T23:30:00+01:00', '2025-02-01T00:15:00+01:00'
    source_sheet = record(left, right)
    allocations = times + '/' + source_sheet['id'] + '/allocations'
    linked = save(entry(mount, '2025-01-31T23:45:00+01:00', '2025-02-01T00:00:00.0000001+01:00'),
                  url=allocations)
    change(site={'propertyId': hall, 'readers': [owner]})
    require(not call('b', allocations)['items'], 'The crossing assignment is hidden by the current site')
    shop.allow('timetracking.self.read', 'timetracking.self.submit')
    call('b', allocations, expected=403)

    def submit_month(url):
        return post(url, {'requestId': uid(), 'preview': call('b', url)['preview']}, 201, 'b')

    def monthly_decision(item, approved=True, status=201):
        return post(periods + '/' + item['id'] + '/decision', {'requestId': uid(), 'approved': approved}, status)

    def sources(item):
        # Fixture verification only. The application has no read grant on period_source.
        rows = sql("SELECT sources FROM time_tracking.period_source WHERE period_id = "
                   f"'{UUID(item['id'])}'").stdout
        source, = json.loads(rows)
        return source

    earlier, later = submit_month(jan), submit_month(feb)
    first_part, second_part = sources(earlier), sources(later)
    before_midnight, = first_part['Allocations']
    after_midnight, = second_part['Allocations']
    require(first_part['Sheet'] == second_part['Sheet'] == source_sheet['id'] and
            before_midnight['Id'] == after_midnight['Id'] == linked['id'] and
            before_midnight['End'] == first_part['End'] == second_part['Start'] == after_midnight['Start'] and
            before_midnight['End'] - before_midnight['Start'] == 9000000000 and
            after_midnight['End'] - after_midnight['Start'] == 1,
            'Both clipped parts reference the same hidden source with no boundary tick counted twice')
    reports = call('a', periods)['items']
    require(sorted(i['report']['totalsTicks']['work'] for i in reports) == ['18000000000', '9000000000'] and
            all(value not in json.dumps([reports, call('b', jan), call('b', feb)]) for value in
                (linked['id'], project, mount['id'], hall, 'Werkhalle', 'billable', 'Allocations')),
            'The complete snapshot contributes no additional work or project details to either view')
    shop.allow(*RIGHTS, 'timetracking.self.submit')
    additional = entry(review, left, '2025-01-31T23:31:00+01:00', False)
    _, status = queued(shop, shop.lead, sql, hold_writes,
                       lambda: save(additional, url=allocations),
                       lambda: monthly_decision(earlier, status=None))
    require(status == 409 and call('b', jan)['items'][0]['submission']['stale'] and
            not call('b', feb)['items'][0]['submission']['stale'],
            'An allocation queued before a decision invalidates only the affected submitted month')
    monthly_decision(earlier, False)
    monthly_decision(later)
    revised = submit_month(jan)
    save(additional, 200, allocations)
    monthly_decision(revised)
    prior = call('b', jan)
    save(entry(review, '2025-01-31T23:31:00+01:00', '2025-01-31T23:32:00+01:00'), url=allocations)
    current = call('b', jan)
    require(prior['blocked'] == 'Unchanged' and current['preview'] and current['current'] == prior['current'] and
            current['items'] == prior['items'], 'An allocation alone changes the source without changing work totals')
    successor = submit_month(jan)
    monthly_decision(successor)
    require(len(sources(revised)['Allocations']) == 2 and len(sources(successor)['Allocations']) == 3 and
            sources(earlier) == first_part and call('a', file) == state and
            call('b', times + '/' + source_sheet['id']) == source_sheet,
            'The new snapshot includes the hidden and visible allocations without changing project actuals')
    change(site={'propertyId': hall, 'readers': []})

    # Reuse the two tasks for a complete 120-minute month. Only the assigned
    # subset changes after submission, never the recording or its version.
    march = times.removesuffix('/timesheets') + '/periods/2025-03'
    start, middle, last, extra_end, end = [
        '2025-03-04T' + at + ':00+01:00' for at in ('08:00', '08:45', '09:15', '09:30', '10:00')]
    shift = record(start, end)
    url = times + '/' + shift['id'] + '/allocations'
    first_id = save(entry(mount, start, middle), url=url)['id']
    second_id = save(entry(review, middle, last, False), url=url)['id']
    before = call('b', url)
    submitted = submit_month(march)
    frozen = sources(submitted)
    require(before['workTicks'] == '72000000000' and before['totalsTicks'] == totals and
            [a['Id'] for a in frozen['Allocations']] == [first_id, second_id],
            'The submitted 120 minutes contain 75 assigned and 45 billable minutes')
    third_id = save(entry(mount, last, extra_end), url=url)['id']
    after = call('b', url)
    stale, = call('a', periods)['items']
    require(stale['id'] == submitted['id'] and stale['stale'] and
            stale['report']['totalsTicks']['work'] == before['workTicks'] == after['workTicks'] and
            after['totalsTicks'] == {'assigned': '54000000000', 'billable': '36000000000', 'nonBillable': '18000000000'}
            and 'billable' not in json.dumps(stale) and project not in json.dumps(stale),
            'The 09:15–09:30 entry raises assigned/billable minutes to 90/60 and marks the prior snapshot stale')
    monthly_decision(submitted, status=409)
    require(sources(submitted) == frozen and call('b', march)['items'][0]['decision'] is None,
            'Approval cannot substitute the new allocation set or confirm the old one')
    monthly_decision(submitted, False)
    replacement = submit_month(march)
    monthly_decision(replacement)
    accepted = sources(replacement)
    require(replacement['id'] != submitted['id'] and replacement['version'] == 2 and
            accepted['Version'] == frozen['Version'] == 0 and accepted['Sheet'] == frozen['Sheet'] == shift['id'] and
            [a['Id'] for a in accepted['Allocations']] == [first_id, second_id, third_id] and
            sources(submitted) == frozen and call('b', times + '/' + shift['id']) == shift and
            call('b', march)['blocked'] == 'Unchanged' and call('a', file) == state,
            'Only the new submission confirms the 90/60 references without a correction or project posting')
    shop.allow(*RIGHTS)

    # A distinct sheet remains empty for the signed-in browser in this same project and tenant.
    record('2028-02-01T08:00:00+01:00', '2028-02-01T10:00:00+01:00')

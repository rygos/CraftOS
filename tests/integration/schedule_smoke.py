"""Exercise the same project graph, calendar and contractual deadlines through the real HTTP service."""
from concurrent.futures import ThreadPoolExecutor
from json import dumps
from uuid import uuid4

from tenancy_smoke import client


def verify_schedule(base, accounts, sql, require):
    call = client(base, accounts)

    def uid():
        return str(uuid4())

    actor, peer = (call(name)['userId'] for name in ('a', 'b'))
    tenant = call('a', method='POST', expected=201, body={'requestId': uid(), 'name': 'Terminwerkstatt'})
    root = '/' + tenant['id']
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    member = call('a', root + '/permissions')['members'][0]
    version = 0

    def permit(*permissions):
        nonlocal version
        call('a', root + '/permissions/members/' + peer, method='PUT', body={'membershipId': member['membershipId'],
             'revision': version, 'roleIds': [], 'allow': list(permissions), 'deny': []})
        version += 1

    def post(path, body, expected=200, account='a'):
        return call(account, path, method='POST', body=body, expected=expected)

    org = root + '/organization/companies'
    company = post(org, {'revision': 2, 'name': 'Terminbau', 'legalForm': 'GmbH', 'seat': 'Kiel'})['selected']['id']
    call('a', org + '/' + company + '/members/' + peer, method='PUT', body={'revision': 3})
    customer = post(root + '/crm/customers', {'requestId': uid(), 'customer': {
        'number': 'P-18', 'kind': 'business', 'name': 'Terminbau Hafen'}}, 201)['customer']['id']
    prefix = root + '/projects/customers/' + customer
    parties = root + '/crm/customers/' + customer + '/properties'
    sites = [post(parties, {'number': label, 'name': label})['property']['id'] for label in ('Halle', 'Lager')]
    order = post(prefix + '/orders', {'requestId': uid(), 'companyId': company, 'title': 'Innenausbau'})
    projects = prefix + '/projects'
    record = post(projects, {'companyId': company, 'number': 'PR-18', 'name': 'Hafenausbau'})
    file = projects + '/' + record['id'] + '/file'
    state = call('a', file)

    def change(account='a', expected=200, **actions):
        nonlocal state
        result = post(file, {'revision': state['revision']} | actions, expected, account)
        if expected == 200:
            state = result
        return result

    def plan():
        return state['schedule']

    def work(identifier):
        return next(v for v in plan()['items'] if v['task']['id'] == identifier)

    def schedule(**data):
        before = {item['task']['id'] for item in plan()['items']}
        change(task=data)
        return next(item['task']['id'] for item in plan()['items'] if item['task']['id'] not in before)

    change(leaderId=actor)
    change(order={'orderId': order['id'], 'responsibleId': actor})
    packages = []
    for site, trade in zip(sites, ('Elektro', 'Heizung')):
        change(site={'propertyId': site, 'readers': []})
        package = {'title': trade, 'trade': trade, 'orderId': order['id'], 'siteId': site, 'responsibleId': actor,
                   'start': '2027-02-01', 'end': '2027-06-30', 'done': False}
        change(package=package)
        packages.append(package | {'id': next(p['id'] for p in state['packages'] if p['siteId'] == site)})
    rights = ('crm.customers.read', 'crm.properties.read', 'projects.directory.read')
    permit(*rights)
    change('b', 403, phase={'title': 'Fremder Plan'})
    for label in ('Rohinstallation', 'Übergabe'):
        change(phase={'title': label})
    installation, handover = (p['id'] for p in plan()['phases'])
    first = {'phaseId': installation, 'packageId': packages[0]['id'], 'kind': 'task', 'title': 'Trasse montieren',
             'responsibleId': actor, 'earliest': '2027-02-26', 'days': 3, 'predecessors': [], 'steps': [], 'done': False}
    aid = schedule(**first)
    second = first | {'packageId': packages[1]['id'], 'predecessors': [aid], 'days': 2, 'responsibleId': peer,
                      'title': 'Prüfung Lager', 'kind': 'checklist', 'steps': [{'title': 'Messen', 'done': False}]}
    bid = schedule(**second)
    milestone = first | {'phaseId': handover, 'predecessors': [aid, bid], 'days': 1,
                         'title': 'Inbetriebnahme', 'kind': 'milestone'}
    mid = schedule(**milestone)
    require(work(aid)['end'] == '2027-02-28' and work(bid)['start'] == '2027-03-01' and
            work(mid)['start'] == work(mid)['end'] == '2027-03-03' and len(plan()['phases']) == 2,
            'Two phases schedule the milestone after both predecessors and the checklist across month end')
    snapshot = state
    for changes, status in (({'predecessors': [mid]}, 409), ({'predecessors': [aid]}, 409),
                            ({'predecessors': [uid()]}, 404), ({'predecessors': [bid, bid]}, 400),
                            ({'earliest': '9999-12-30'}, 400), ({'responsibleId': uid()}, 404),
                            ({'phaseId': uid()}, 404), ({'packageId': packages[1]['id']}, 409)):
        change(expected=status, task=first | {'id': aid} | changes)
    change(expected=409, package=packages[0] | {'done': True})
    change(expected=409, task=second | {'id': bid, 'done': True})
    change(expected=400, task=milestone | {'id': mid, 'days': 2})
    change(expected=400, task=second | {'id': bid, 'steps': []})
    change(expected=400, task=second | {'id': bid, 'steps': [None]})
    require(snapshot == call('a', file), 'Cycles, invalid dates and missing references leave the whole schedule untouched')

    contract = {'milestoneId': mid, 'date': '2027-03-05', 'reference': 'Vertrag 18 / 2', 'reason': 'Vereinbart'}
    change('b', 403, deadline=contract)
    change(deadline=contract)
    first |= {'id': aid, 'earliest': '2027-02-28'}
    change(task=first)
    require(work(bid)['start'] == '2027-03-03' and work(mid)['end'] == '2027-03-05' and
            work(mid)['varianceDays'] == 0, 'Moving a predecessor moves the full chain without changing its duration')
    delay = {'taskId': bid, 'on': '2027-03-03', 'cause': 'Baustrom fehlt', 'days': 4}
    change('b', 403, delay=delay)
    change(expected=400, delay=delay | {'days': 0})
    change(expected=400, delay=delay | {'date': '2027-03-10'})
    change(delay=delay)
    change(delay={'taskId': mid, 'on': '2027-03-08', 'cause': 'Nachprüfung', 'days': 2})
    require(work(mid)['contractDate'] == '2027-03-05' and work(mid)['end'] == '2027-03-11' and
            work(mid)['varianceDays'] == 6 and
            [(d['cause'], d['before'], d['after']) for d in plan()['delays']] ==
            [('Baustrom fehlt', '2027-03-04', '2027-03-08'), ('Nachprüfung', '2027-03-09', '2027-03-11')],
            'Two recorded causes shift the forecast by six days while the contractual milestone remains unchanged')

    change(phase={'title': 'Sonderarbeiten'})
    hidden_phase = plan()['phases'][-1]['id']
    second |= {'phaseId': hidden_phase}
    change(task=second | {'id': bid})
    change(site={'propertyId': sites[1], 'readers': [actor]})
    permit(*rights, 'projects.directory.edit', 'projects.deadlines.edit')
    change('b', 403, task=first | {'days': 6})
    change('b', 403, deadline=contract | {'date': '2027-03-09'})
    hidden = call('b', file)
    limited = call('a', file + '?siteId=' + sites[0])
    for view in (limited, hidden):
        schedule_view = view['schedule']
        require(len(schedule_view['items']) == 2 and schedule_view['items'][-1]['task']['predecessors'] == [aid]
                and len(schedule_view['phases']) == 2 and schedule_view['items'][-1]['end'] == '2027-03-11'
                and all(term not in dumps(view, ensure_ascii=False)
                        for term in (bid, hidden_phase, 'Sonderarbeiten', 'Baustrom', 'Prüfung Lager', 'Messen')),
                'Filtering a site removes task references, checklists and delay reasons of other sites')
    other = call('a', file + '?siteId=' + sites[1])['schedule']
    require(len(other['items']) == 1 and not other['deadlines'] and not other['items'][0]['task']['predecessors']
            and not any(term in dumps(other) for term in (mid, aid, 'Inbetriebnahme', 'Vertrag 18')),
            'Another site cannot disclose contractual dates or the identity of a hidden predecessor')
    change(site={'propertyId': sites[1], 'readers': []})
    permit(*rights, 'projects.directory.edit')
    proposal = contract | {'date': '2027-03-10', 'reference': 'Vertragsänderung 1', 'reason': 'Neue Frist'}
    change('b', 403, deadline=proposal)
    change(deadline=proposal)
    decision = {'requestId': plan()['deadlines'][-1]['id'], 'approved': True, 'note': 'Nachtrag geprüft'}
    change('b', 403, reviewDeadline=decision)
    change(expected=403, reviewDeadline=decision)
    change(expected=409, deadline=proposal)
    require(work(mid)['contractDate'] == '2027-03-05', 'An unapproved amendment cannot overwrite the signed date')
    permit(*rights, 'projects.deadlines.approve')
    change('b', reviewDeadline=decision | {'approved': False, 'note': 'Beleg prüfen'})
    change(deadline=proposal | {'reference': 'Vertragsänderung 2'})
    request = decision | {'requestId': plan()['deadlines'][-1]['id']}
    change('b', reviewDeadline=request)
    change('b', 409, reviewDeadline=request)
    require(work(mid)['contractDate'] == '2027-03-10' and work(mid)['varianceDays'] == 1 and
            [r['status'] for r in plan()['deadlines']] == ['approved', 'rejected', 'approved'] and
            plan()['deadlines'][-1]['reviewerId'] == peer and plan()['deadlines'][-1]['actorId'] == actor,
            'Only an independent authorized decision updates the reference, retaining both earlier records')

    commands = [{'revision': state['revision'], 'phase': {'id': handover, 'title': title}}
                for title in ('Prüfphase', 'Endabnahme')]
    with ThreadPoolExecutor(max_workers=2) as pool:
        results = list(pool.map(lambda body: post(file, body, None), commands))
    state = call('a', file)
    require(sorted(results) == [200, 409] and state['revision'] == commands[0]['revision'] + 1,
            'One concurrent revision wins without corrupting the dependency graph')
    change(task=first | {'done': True})
    change(expected=409, task=second | {'id': bid, 'done': True})
    change(task=second | {'id': bid, 'done': True, 'steps': [{'title': 'Messen', 'done': True}]})
    change(expected=409, task=first | {'done': False})
    change(task=milestone | {'id': mid, 'done': True})
    change(expected=409, delay=delay)
    for package in packages:
        change(package=package | {'done': True})
    require(all(t['task']['done'] for t in plan()['items']) and call('a', file) == state and
            sql("SELECT count(*) FROM projects.project_revision WHERE project_id='" + record['id'] +
                "' AND kind IN ('deadline', 'deadline_review')").stdout.strip() == '5',
            'Checklists enforce completion order and deadline decisions remain in the project journal')

    from internal_task_smoke import verify_internal_tasks
    verify_internal_tasks(call, post, permit, require, sql, root, company, customer, actor, peer)

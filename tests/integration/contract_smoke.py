"""Agreement history and payment evidence against a disposable migrated HTTP host."""
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timezone, timedelta
from json import dumps
from uuid import uuid4

from tenancy_smoke import client


def verify_contracts(base, accounts, sql, require, recipients):
    call = client(base, accounts)
    today = datetime.now(timezone.utc).date()

    def day(delta):
        return (today + timedelta(days=delta)).isoformat()

    def uid():
        return str(uuid4())

    def post(path, body, expected=200, account='a'):
        return call(account, path, method='POST', body=body, expected=expected)

    actor, peer = (call(name)['userId'] for name in ('a', 'b'))
    root = '/' + post('', {'name': 'Vertragswerkstatt', 'requestId': uid()}, 201)['id']
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    member = call('a', root + '/permissions')['members'][0]
    permit_revision = 0

    def permit(*permissions):
        nonlocal permit_revision
        call('a', root + '/permissions/members/' + peer, method='PUT', body={'membershipId': member['membershipId'],
             'revision': permit_revision, 'roleIds': [], 'allow': list(permissions), 'deny': []})
        permit_revision += 1

    directory = root + '/organization/companies'
    company = post(directory, {'revision': 2, 'name': 'Vertragsbau', 'legalForm': 'GmbH', 'seat': 'Kiel'})['selected']['id']
    call('a', directory + '/' + company + '/members/' + peer, method='PUT', body={'revision': 3})
    customer = post(root + '/crm/customers', {'requestId': uid(), 'customer': {
        'number': 'VA-17', 'kind': 'business', 'name': 'Hafenbetrieb'}}, 201)['customer']['id']
    orders = root + '/projects/customers/' + customer + '/orders'

    def order(name):
        return post(orders, {'companyId': company, 'title': name, 'requestId': uid()})['id']

    original, other = order('Halle 16'), order('Anderer Auftrag')
    file = orders + '/' + original + '/contract'
    (user, session), (_, stranger) = recipients
    grants = root + '/portal/customers/' + customer + '/orders/' + original + '/grants'
    share = {'userId': user, 'label': 'Hafenausbau'}
    grant = post(grants, share)
    notices = root + '/cases/' + grant['id'] + '/changes'

    def portal(body=None, expected=200, token=session, path=notices):
        return call(None, path + ('/decision' if body is not None else ''), collection='portal',
                    access=token, expected=expected, method='POST' if body is not None else 'GET', body=body)

    state = call('a', file)

    def change(account='a', expected=200, **actions):
        nonlocal state
        data = {'revision': state['revision']} | actions
        response = post(file, data, expected, account)
        if expected == 200:
            state = call('a', file)
            if account == 'a':
                assert state == response
        return response

    def lines(amount):
        return [{'quantity': '2', 'unit': 'Stk', 'name': 'Hallentor', 'net': amount}]

    base_input = {'reference': 'Bauvertrag H-16', 'delivery': day(30), 'confirmed': True, 'lines': lines('10000')}
    access = ['crm.customers.read', 'projects.orders.read']
    permit(*access)
    call('b', file, expected=403)
    permit(*access, 'projects.contracts.read')
    change('b', 403, base=base_input)
    for extra in ({'confirmed': False}, {'lines': []}, {'lines': [None]}, {'lines': lines('0.009')},
                  {'lines': lines('-4')}, {'net': '1'}, {'delivery': None}):
        change(expected=400, base=base_input | extra)
    change(expected=400, base=base_input, draft={})
    change(base=base_input)
    change(expected=409, base=base_input)
    first = state['versions'][0]
    call('a', file.replace(customer, uid()), expected=404)
    call('a', file.replace(root, '/' + uid()), expected=404)
    require(first['number'] == 1 and first['work']['net'] == '10000.00' and first['actorId'] == actor and
            not call('a', file.replace(original, other))['versions'] and call('b', file)['balance'] is None,
            'A direct agreement belongs to one order, with customer, company and field-specific permissions')

    extension = {'name': 'Lichtschranke', 'quantity': '1', 'unit': 'Stk', 'net': '1500.00'}
    proposal = {'baseId': first['id'], 'title': 'Zusätzliche Sicherung', 'reason': 'Geänderter Zugang',
                'delivery': day(38), 'lines': first['work']['lines'] + [extension]}
    change('b', 403, draft=proposal)
    change(expected=409, draft=proposal | {'baseId': uid()})
    change(expected=400, draft=proposal | {'delivery': day(30), 'lines': lines('10000')})
    change(draft=proposal)
    change(expected=409, draft=proposal)
    change(expected=409, revision=0, draft=proposal)
    draft = state['changes'][0]
    require(draft['status'] == 'draft' and state['versions'] == [first] and not portal()['items'] and
            draft['sheet']['difference'] == '1500.00' and draft['sheet']['days'] == 8,
            'Draft and price and date differences are internal and do not bind the customer')

    def address():
        current = state['changes'][-1]
        return {'changeId': current['sheet']['id'], 'digest': current['digest'], 'userId': user,
                'grantId': grant['id'], 'confirmed': True}

    def response(accept):
        request = address()
        return {'changeId': request['changeId'], 'digest': request['digest'], 'accepted': accept,
                'confirmed': True, 'name': 'Sina Hansen', 'comment': 'Geprüft am Auftrag'}

    change('b', 403, send=address())
    for extra, code in (({'digest': '0' * 64}, 409), ({'userId': uid()}, 404), ({'grantId': uid()}, 404),
                        ({'confirmed': False}, 400)):
        change(expected=code, send=address() | extra)
    change(send=address())
    request = response(False)
    portal(expected=404, token=stranger)
    portal(request, 404, token=stranger)
    call('a', notices, collection='portal', expected=403)
    call('a', notices + '/decision', collection='portal', method='POST', body=request, expected=403)
    portal(request | {'digest': '0' * 64}, 409)
    portal(request | {'changeId': uid()}, 404)
    portal(request | {'confirmed': False}, 400)
    portal(request | {'name': ''}, 400)
    portal(request | {'net': '1.00'}, 400)
    change(expected=409, draft=proposal)
    change(expected=409, receipt={'amount': '1', 'on': day(0), 'reference': 'Kasse'})
    notice = portal()['items'][0]
    require(notice['sheet'] == draft['sheet'] and notice['digest'] == draft['digest'] and
            all(v not in dumps(notice) for v in (actor, user, 'Bauvertrag H-16', 'balance', 'preparedBy')),
            'Only the declared comparison reaches its recipient, never internal grant or payment data')

    rejected = portal(request)
    portal(request | {'accepted': True}, 409)
    state = call('a', file)
    require(rejected == portal(request) and not rejected['accepted'] and state['versions'] == [first] and
            state['changes'][0]['status'] == 'rejected', 'Rejection is final and leaves the old contract intact')

    change(draft=proposal | {'reason': 'Nach Rücksprache'})
    change(send=address())
    approval = response(True)
    with ThreadPoolExecutor(max_workers=2) as pool:
        status = list(pool.map(lambda _: portal(approval, None), range(2)))
    state = call('a', file)
    approved = portal(approval)
    version = state['versions'][-1]
    require(sorted(status) in ([200, 409], [200, 200]) and len(state['versions']) == 2 and
            state['versions'][0] == first and version['previousId'] == first['id'] and
            version['actorId'] == user and version['work']['lines'] == proposal['lines'] and
            version['work']['delivery'] == day(38) and version['work']['net'] == '11500.00' and
            state['changes'][-1]['answer'] == approved == portal()['items'][0]['answer'] and
            approved['accepted'] and approved['digest'] == state['changes'][-1]['digest'],
            'A personal decision applies the exact changed scope, price and date once, retaining the old edition')
    change(expected=409, draft=proposal)
    revision = proposal | {'baseId': version['id'], 'delivery': day(39)}
    change(draft=revision)
    change(send=address())
    stopped = response(True)
    stop = {'changeId': stopped['changeId'], 'reason': 'Interne Aufteilung'}
    change(withdraw=stop)
    portal(stopped, 409)
    require(portal()['items'][0]['status'] == 'withdrawn' and 'Interne Aufteilung' not in dumps(portal()),
            'Withdrawal blocks a later decision and keeps its internal reason private')
    change(draft=revision)
    change(send=address())
    reject = response(False)
    cancel = {'revision': state['revision'], 'withdraw': {'changeId': reject['changeId'], 'reason': 'Überschnitten'}}

    def race(customer):
        return portal(reject, None) if customer else post(file, cancel, None)

    with ThreadPoolExecutor(max_workers=2) as pool:
        status = list(pool.map(race, (True, False)))
    state = call('a', file)
    outcome = 'rejected' if status[0] == 200 else 'withdrawn'
    require(sorted(status) == [200, 409] and state['versions'] == [first, version] and
            state['changes'][-1]['status'] == portal()['items'][0]['status'] == outcome,
            'Simultaneous withdrawal and rejection produce exactly one consistent outcome on both sides')
    change(draft=revision)
    change(send=address())
    call('a', grants + '/' + grant['id'], method='DELETE', expected=204)
    portal(response(True), 404)
    portal(expected=404)
    new_link = post(grants, share)
    again = root + '/cases/' + new_link['id'] + '/changes'
    require(not portal(path=again)['items'] and call('a', file)['versions'] == [first, version],
            'Revocation cancels the customer access and a later grant cannot inherit an old notice')
    change(withdraw={'changeId': address()['changeId'], 'reason': 'Freigabe entzogen'})
    from contract_security_smoke import verify_securities
    verify_securities(call, change, permit, require, sql, access, file, original, other, day, version)

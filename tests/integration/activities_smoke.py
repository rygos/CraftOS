"""Cross-module customer activity on the real host, including an independent portal session."""
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime
from secrets import token_urlsafe
from urllib.parse import urlencode
from uuid import uuid4

from tenancy_smoke import client


def verify_activities(base, accounts, sql, require):
    call = client(base, accounts)
    peer = call('b')['userId']
    tid = call('a', method='POST', expected=201, body={'requestId': str(uuid4()), 'name': 'Vertrieb'})['id']
    root = '/' + tid
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    companies = root + '/organization/companies'

    def company(revision, name):
        return call('a', companies, method='POST', body={
            'name': name, 'legalForm': 'GmbH', 'seat': 'Eutin', 'revision': revision})['selected']['id']

    west, east = company(2, 'West'), company(3, 'Ost')
    fields = companies + '/' + west + '/members/' + peer + '/fields'
    call('a', fields, method='PUT', body={'legalForm': 'hidden', 'seat': 'read', 'revision': 4})
    matrix = root + '/permissions'
    member = call('a', matrix)['members'][0]
    crm = root + '/crm'

    def allow(revision, *grants):
        call('a', matrix + '/members/' + peer, method='PUT', body={'membershipId': member['membershipId'],
             'revision': revision, 'roleIds': [], 'allow': ['crm.customers.read', *grants], 'deny': []})

    def add_customer(code):
        return call('a', crm + '/customers', method='POST', expected=201, body={'requestId': str(uuid4()),
                    'customer': {'number': code, 'kind': 'prospect', 'name': 'Bau ' + code}})['customer']['id']

    cid, other = add_customer('A'), add_customer('B')
    customer = crm + '/customers/' + cid
    second = crm + '/customers/' + other
    feed = customer + '/activity'
    orders = root + '/projects/customers/' + cid + '/orders'
    messages = root + '/communication/customers/' + cid + '/messages'

    def post(path, body, expected=200, account='a'):
        return call(account, path, method='POST', body=body, expected=expected)

    order = {'companyId': west, 'number': 'A-7', 'title': 'Fenster West'}
    recorded = post(orders, order)
    link = orders + '/' + recorded['id']
    require(call('a', link) == recorded == post(orders, order), 'Customer order has one immutable company-scoped original')
    post(orders, order | {'title': 'Unzulässig'}, 409)
    private_order = post(orders, order | {'companyId': east, 'title': 'Türen Ost'})
    post(orders, order | {'companyId': str(uuid4())}, 403)
    call('a', link.replace(cid, other), expected=404)
    msg = {'companyId': west, 'requestId': str(uuid4()), 'subject': 'Rückruf',
           'body': 'Lieferzeit erfragt.\nAntwort folgt.', 'private': False}
    notice = post(messages, msg)
    original = messages + '/' + notice['message']['id']
    require(call('a', original) == notice == post(messages, msg), 'Message body and request identity belong to Communication')
    post(messages, msg | {'subject': 'Weiterleitung'}, 409)
    secret = post(messages, msg | {'private': True, 'requestId': str(uuid4()), 'subject': 'Vertraulicher Rückruf'})
    post(messages, msg | {'companyId': east, 'requestId': str(uuid4()), 'subject': 'Ostnachricht'})
    note = {'body': 'Erstgespräch vor Ort', 'private': False}
    shared = post(customer + '/notes', note)
    hidden = post(customer + '/notes', note | {'body': 'Persönliche Notiz', 'private': True})
    history = call('a', feed)
    events = history['events']
    require(history['total'] == len(events) == 8 and
            [datetime.fromisoformat(e['at']) for e in events] == sorted((datetime.fromisoformat(e['at']) for e in events), reverse=True) and
            any(e['kind'] == 'order' and e['id'] == recorded['id'] for e in events) and
            any(e['kind'] == 'message' and e['id'] == notice['message']['id'] for e in events) and
            all('body' not in e and e['at'].endswith('Z') for e in events) and
            call('a', second + '/activity')['total'] == 1, 'UTC history keeps order and message references on the right customer')
    allow(0, 'crm.notes.read')
    call('b', feed, expected=403)
    call('b', original, expected=403)
    call('b', link, expected=403)
    post(customer + '/notes', note, 403, 'b')
    require(call('b', customer + '/notes')['items'] == [shared], 'Team notes have an independent read permission')
    call('b', customer + '/notes/' + hidden['id'], expected=404)
    allow(1, 'crm.history.read')
    require(call('b', feed)['total'] == 1, 'No source counts or subjects for history-only readers')
    allow(2, 'crm.history.read', 'projects.orders.read', 'communication.messages.read', 'crm.notes.read')
    restricted = call('b', feed)
    require(restricted['total'] == len(restricted['events']) == 4 and [c['id'] for c in restricted['companies']] == [west]
            and {e['id'] for e in restricted['events']} == {cid, shared['id'], recorded['id'], notice['message']['id']}
            and call('b', original) == notice, 'Both totals and originals exclude private or out-of-company communication')
    call('b', messages + '/' + secret['message']['id'], expected=404)
    call('b', orders + '/' + private_order['id'], expected=404)
    post(messages, msg, 403, 'b')
    for index in range(21):
        post(customer + '/notes', note | {'body': 'Protokoll ' + str(index)})
    page = call('a', feed)
    following = call('a', feed + '?' + urlencode(page['next']))
    combined = page['events'] + following['events']
    require(len(page['events']) == 25 and page['total'] == following['total'] == 29 and following['next'] is None
            and len({(e['id'], e['revision']) for e in combined}) == 29, 'History cursor covers all visible sources exactly once')
    call('a', feed + '?beforeId=' + cid, expected=400)
    tenant_message = msg | {'companyId': None, 'subject': 'Alle Standorte', 'requestId': str(uuid4())}
    wide = post(messages, tenant_message)
    wide_url = messages + '/' + wide['message']['id']
    call('b', wide_url, expected=404)
    post(messages, {key: value for key, value in tenant_message.items() if key != 'companyId'}, 400)
    allow(3, 'communication.messages.read', 'communication.messages.edit', 'communication.tenant.read')
    require(call('b', wide_url) == wide, 'Tenant-wide communication requires a separate explicit permission')
    post(messages, tenant_message | {'requestId': str(uuid4())}, 403, 'b')
    require(sql(f"SELECT scope_kind, count(*) FROM communication.customer_message WHERE tenant_id='{tid}' "
                "GROUP BY scope_kind ORDER BY scope_kind").stdout.splitlines() == ['company|3', 'tenant|1'],
            'Explicit message scopes match company references without widening the company grant')

    groups = crm + '/groups'
    group = post(groups, {'code': 'HZ', 'label': 'Heizung'})
    rates = groups + '/' + group['id'] + '/rates'
    post(customer + '/group', {'groupId': group['id'], 'since': '2026-02-01'}, 204)
    post(customer + '/group', {'groupId': str(uuid4()), 'since': '2026-02-01'}, 404)
    rate = {'code': 'AB-12', 'currency': 'EUR', 'amount': '123.4567', 'discountBps': 750, 'since': '2026-01-01'}
    shared_rate = post(rates, rate)
    override = rate | {'since': '2026-03-01', 'until': '2026-05-01', 'amount': '100', 'discountBps': 1000}
    own_rate = post(customer + '/rates', override)
    path = customer + '/terms?code=ab-12&currency=eur&date='

    def terms(day):
        return call('a', path + day)

    during = terms('2026-03-01')
    require(terms('2026-01-31')['source'] is None and terms('2026-02-01')['source'] == 'group'
            and during['group'] == group and during['source'] == 'customer' and during['groupRate'] == shared_rate
            and during['customerRate'] == own_rate and own_rate['amount'] == '100.0000' and own_rate['discountBps'] == 1000
            and terms('2026-05-01')['source'] == 'group', 'Dated individual price and discount override only the effective group terms')
    post(customer + '/rates', rate | {'since': '2026-04-30'}, 409)
    post(customer + '/rates', rate | {'since': '2026-05-01'})
    post(rates, rate | {'amount': '0.00001'}, 400)
    post(rates, rate | {'discountBps': 10001}, 400)
    post(customer + '/group', {'groupId': None, 'since': '2027-01-01'}, 204)
    require(terms('2027-01-01')['group'] is None and terms('2026-05-01')['group'] == group,
            'Changing group membership leaves the earlier effective date intact')
    call('b', path + '2026-04-01', expected=403)
    allow(4, 'crm.prices.read', 'crm.pipeline.read', 'crm.pipeline.edit', 'crm.credit.check')
    post(rates, rate, 403, 'b')
    post(customer + '/rates', rate, 403, 'b')
    require(call('b', path + '2026-03-01') == during, 'A price reader cannot change customer or group prices')

    def concurrent_rate(day):
        return post(rates, rate | {'code': 'Z-12', 'since': day}, None)

    with ThreadPoolExecutor(max_workers=2) as pool:
        require(sorted(pool.map(concurrent_rate, ['2026-01-01', '2026-01-05'])) == [200, 409],
                'Overlapping rates cannot both be committed, including concurrent inserts')

    leads = crm + '/leads'
    lead = post(customer + '/leads', {'title': 'Austausch', 'followUp': '2026-02-01'})
    target = customer + '/leads/' + lead['id']
    advance = {'revision': 1, 'stage': 'qualified', 'qualification': 'Bedarf und Zeitraum bestätigt', 'followUp': '2026-02-10'}
    call('a', target, method='PUT', body=advance | {'stage': 'won'}, expected=400)
    call('a', target, method='PUT', body=advance | {'qualification': '   '}, expected=400)
    call('b', target, method='PUT', body=advance, expected=404)
    require(call('a', leads)['items'] == [lead] and not call('b', leads)['items'],
            'Illegal transitions preserve the original lead and a different membership cannot edit it')
    next_lead = call('a', target, method='PUT', body=advance)
    call('a', target, method='PUT', body=advance, expected=409)
    require(next_lead['stage'] == 'qualified' and call('a', leads + '?dueBy=2026-02-10')['items'] == [next_lead]
            and not call('a', leads + '?dueBy=2026-02-09')['items'], 'The owner finds qualified prospects by due date')
    upcoming = leads + '/upcoming?through=2026-02-10'
    queue = call('a', upcoming)
    require(queue['total'] == 1 and queue['items'][0]['title'] == lead['title']
            and queue['items'][0]['customerId'] == lead['customerId']
            and 'qualification' not in queue['items'][0] and not call('b', upcoming)['total'],
            'The dashboard contains only the current membership’s follow-ups and no qualification text')
    call('a', target, method='PUT', body={'revision': 2, 'stage': 'proposal', 'followUp': '2026-02-20'})
    won = call('a', target, method='PUT', body={'revision': 3, 'stage': 'won'})
    require(won['qualification'] == advance['qualification'] and not call('a', leads + '?dueBy=2026-12-31')['items'],
            'Closed opportunities keep qualification and leave the follow-up queue')
    require(not call('a', leads + '/upcoming?through=2026-12-31')['total'],
            'Completed opportunities leave the personal dashboard')

    setup = crm + '/credit'
    run = customer + '/credit'
    profile = {'revision': 0, 'enabled': True, 'provider': 'synthetic-v1', 'approval': 'REVIEW-123',
               'basis': 'BASIS-CASE1', 'purpose': 'test', 'retentionDays': 5}
    sample = {'reference': 'DEMO-OK', 'revision': 1}
    require(not call('a', setup)['enabled'], 'Credit adapter starts disabled even in a development host')
    post(run, sample, 403)
    call('b', setup, method='PUT', body=profile, expected=403)
    for invalid in ({'provider': 'other'}, {'approval': ''}, {'basis': None}, {'retentionDays': 0}, {'purpose': 'score'}):
        call('a', setup, method='PUT', body=profile | invalid, expected=400)
    post(run, sample, 403)
    call('a', setup, method='PUT', body=profile)
    post(run, sample | {'name': 'Kein Transfer'}, 400)
    post(run, sample | {'reference': 'Eigene Daten'}, 400)
    post(run, sample | {'reference': 'DEMO-OFFLINE'}, 503)
    receipt = post(run, sample, account='b')
    require(receipt == {'result': 'test-received', 'fields': ['reference']} and call('b', setup)['basis'] is None,
            'Approved local demo exchanges only a fixed synthetic reference and reports no score')
    call('a', setup, method='PUT', body={'revision': 1, 'enabled': False})
    post(run, sample, 403)
    require(sql(f"SELECT count(*) FROM crm.change_log WHERE tenant_id='{tid}' AND action='credit.checked'"
                ).stdout.strip() == '1', 'Disabled, invalid and unavailable requests never create successful checks')

    internal = customer + '/ratings'
    result = {'score': 4, 'comment': 'Termin eingehalten', 'requestId': str(uuid4())}
    post(internal, result | {'score': 6}, 400)
    post(internal, result | {'customerId': other}, 400)
    post(crm + '/customers/' + str(uuid4()) + '/ratings', result, 404)
    rated = post(internal, result)
    require(post(internal, result) == rated and call('a', internal) == {
        'items': [rated], 'count': 1, 'stars': 4, 'next': None} and not call('a', second + '/ratings')['count'],
        'Feedback scale and idempotent evaluation are confined to the target customer')
    post(second + '/ratings', result, 409)
    call('b', internal, expected=403)
    post(internal, result, 403, 'b')

    def portal_account():
        actor = call('a', collection='users', method='POST', expected=201,
                     body={'handle': 'portal.' + uuid4().hex[:12], 'displayName': 'Portalzugang'})
        code = call('a', '/' + actor['id'] + '/activation', collection='users', method='POST')['code']
        secret = token_urlsafe(27)
        access = call(None, '/activate', collection='auth', method='POST',
                      body={'code': code, 'password': secret, 'device': 'Portal'})['access']
        return actor['id'], access, code, secret

    uid, token, code, passphrase = portal_account()
    outsider, another, extra_code, extra_passphrase = portal_account()
    releases = root + '/portal/customers/' + cid
    grants = releases + '/orders/' + recorded['id'] + '/grants'
    new = {'label': 'Fenstereinbau', 'userId': uid}
    call('b', grants, expected=403)
    post(grants, new | {'userId': str(uuid4())}, 404)
    post(grants.replace(cid, other), new, 404)
    grant = post(grants, new)
    post(grants, new, 409)
    require(call('a', grants) == [grant], 'Only explicit releases bind a known account to a company order')

    def portal(login, path='', body=None, expected=200):
        return call(None, root + '/cases' + path, collection='portal', access=login, body=body,
                    method='POST' if body else 'GET', expected=expected)

    call('a', root + '/cases', collection='portal', expected=403)
    call(None, customer, access=token, expected=404)
    cases = portal(token)['items']
    require(cases == [{'id': grant['id'], 'label': grant['label'], 'sharedAt': grant['sharedAt'], 'rated': False}]
            and portal(another)['items'] == [], 'The portal exposes only the assigned projection, without CRM membership')
    review = '/' + grant['id'] + '/rating'
    feedback = {'score': 5, 'comment': 'Saubere Montage'}
    portal(another, review, feedback, 404)
    portal(token, review, feedback | {'score': 0}, 400)
    portal(token, review, feedback | {'score': 6}, 400)
    portal(token, review, feedback | {'customerId': other}, 400)
    portal(token, '/' + recorded['id'] + '/rating', feedback, 404)
    require(not call('a', releases + '/ratings')['count'], 'No rating is stored for unrelated accounts or invalid input')
    portal(token, review, feedback, 204)
    portal(token, review, feedback, 409)
    summary = call('a', releases + '/ratings')
    response = summary['items'][0]
    require(portal(token)['items'][0]['rated'] and summary['count'] == 1 and summary['stars'] == 5
            and response['orderId'] == recorded['id'] and response['companyId'] == west
            and response['comment'] == feedback['comment'] and 'userId' not in response
            and not call('a', releases.replace(cid, other) + '/ratings')['items'],
            'CRM evaluation attributes a single private portal response to its original order')
    allow(5, 'crm.feedback.read')
    call('b', releases + '/ratings', expected=403)
    require(call('b', internal)['count'] == 1, 'General feedback does not implicitly grant order-level reviews')
    allow(6, 'crm.feedback.read', 'projects.orders.read')
    other_grants = grants.replace(recorded['id'], private_order['id'])
    hidden_release = post(other_grants, new | {'userId': outsider})
    portal(another, '/' + hidden_release['id'] + '/rating', {'score': 1}, 204)
    require(call('a', releases + '/ratings')['count'] == 2 and call('b', releases + '/ratings') == summary,
            'Out-of-scope orders do not influence feedback totals or scores')
    call('a', grants + '/' + grant['id'], method='DELETE', expected=204)
    portal(token, review, feedback, 404)
    require(not portal(token)['items'] and call('b', releases + '/ratings') == summary,
            'Revocation removes portal access, leaving earlier internal reviews intact')
    pending = post(grants, new)

    def race(revoke):
        if revoke:
            return call('a', grants + '/' + pending['id'], method='DELETE', expected=None)
        return portal(token, '/' + pending['id'] + '/rating', feedback, None)

    with ThreadPoolExecutor(max_workers=2) as pool:
        removed, rated_status = pool.map(race, (True, False))
    if removed == 409:
        call('a', grants + '/' + pending['id'], method='DELETE', expected=204)
    require(removed in (204, 409) and rated_status in (204, 404, 409) and not portal(token)['items']
            and call('a', releases + '/ratings')['count'] == 2 + int(rated_status == 204),
            'Concurrent revocation and rating never produce a post-revocation write or an unreported rating')
    portal(token, '/' + pending['id'] + '/rating', feedback, 404)

    call('a', customer + '/archive', method='PUT', body={'revision': 1, 'archived': True})
    post(customer + '/notes', note, 404)
    post(orders, order | {'number': 'A-8'}, 404)
    post(messages, msg | {'requestId': str(uuid4())}, 404)
    post(grants, new, 404)
    require(call('a', feed)['events'][0]['title'] == 'customer.archived' and call('a', original) == notice,
            'Archiving preserves history but disallows new activity and releases')
    tables = ('projects.customer_order', 'communication.customer_message', 'portal.case_grant', 'portal.case_rating',
              'crm.customer_timeline', 'crm.conversation_note', 'crm.customer_rating', 'crm.customer_rate',
              'crm.price_group', 'crm.group_selection', 'crm.opportunity', 'crm.credit_permission')
    result = sql(' '.join(f'SELECT count(*) FROM {table};' for table in tables), 'craftos_host_runtime')
    require([line for line in result.stdout.splitlines() if line.isdigit()] == ['0'] * len(tables),
            'Missing request scope hides all activity tables and the customer history view')
    require(uid != outsider and token != another, 'Portal recipient and outsider have distinct accounts and sessions')
    recipients = (uid, token), (outsider, another)
    return recipients, (token, another, code, extra_code, passphrase, extra_passphrase)

"""Exact first draft rule projection through real personal HTTP credentials. Synthetic tenant only."""
from concurrent.futures import ThreadPoolExecutor
from datetime import date, timedelta
from secrets import token_urlsafe
from time import monotonic, sleep
from urllib.parse import urlencode
from uuid import uuid4

from tenancy_smoke import client


def verify_draft_rules(base, accounts, require, portal, sql, hold_writes, *, browser=False):
    call = client(base, accounts)

    def post(path, data, expected=200):
        return call('a', path, method='POST', body=data, expected=expected)

    def uid():
        return str(uuid4())

    user = call('a', collection='users', method='POST', expected=201,
                body={'handle': 'rechnung.' + uuid4().hex[:12], 'displayName': 'Entwurf'})
    clerk = user['id']
    code = call('a', '/' + clerk + '/activation', collection='users', method='POST')['code']
    password = token_urlsafe(27)
    session = call(None, '/activate', collection='auth', method='POST',
                   body={'code': code, 'password': password, 'device': 'Büro'})
    root = '/' + post('', {'requestId': uid(), 'name': 'Auftragsgebundene Regeln'}, 201)['id']
    call('a', root + '/members/' + clerk + '?revision=1', method='PUT')
    matrix = root + '/permissions'
    member = call('a', matrix)['members'][0]
    rights = ['crm.customers.read', 'crm.addresses.read', 'sales.quotes.read', 'documents.templates.read',
              'projects.orders.read', 'projects.contracts.read', 'billing.invoices.read', 'billing.invoices.edit']

    def grant(exclude=None):
        call('a', matrix + '/members/' + clerk, method='PUT', body={'membershipId': member['membershipId'],
             'revision': call('a', matrix)['revision'], 'roleIds': [], 'deny': [],
             'allow': [right for right in rights if right != exclude]})

    companies = root + '/organization/companies'
    company = post(companies, {'name': 'Handwerk Nord', 'seat': 'Bremen', 'legalForm': 'GmbH',
                               'revision': 2})['selected']['id']
    org = companies + '/' + company

    def setup(path, data, method='POST'):
        return call('a', org + path, method=method, body={'revision': call('a', root)['revision']} | data)

    setup('/configuration/modules/M36', {'enabled': True}, 'PUT')
    head = setup('/configuration/letterheads', {'lines': 'Handwerk Nord\nAm Hafen 1\n28195 Bremen'})['letterheads'][0]
    template = post(root + '/documents/companies/' + company + '/templates', {'edition': 0, 'name': 'Inland',
                    'letterheadId': head['id'], 'brand': 'Nord', 'color': 'blue', 'body': 'Leistung: {{text}}'})
    clients = root + '/crm/customers'

    def customer(number):
        return post(clients, {'requestId': uid(), 'customer': {'number': number, 'kind': 'business',
                     'name': 'Hausverwaltung ' + number}}, 201)['customer']['id']

    customer_id, recipient = customer('K-1'), customer('K-2')
    for party in (customer_id, recipient):
        contacts = clients + '/' + party + '/addresses'
        book = post(contacts, {'revision': 1, 'address': {'kind': 'billing', 'street': 'Am Markt 1',
                    'postalCode': '28195', 'city': 'Bremen', 'country': 'DE'}})
        selected = call('a', contacts + '/selection', method='PUT', body={'revision': book['revision'],
                        'addresses': [{'kind': 'billing', 'addressId': book['addresses'][0]['id']}],
                        'parties': [{'role': 'recipient', 'partyId': recipient}] if party == customer_id else []})
        if party == customer_id:
            customer_revision = selected['revision']

    today = date.fromisoformat(call('a', root + '/billing')['today'])
    quotes = root + '/sales/quotes'
    terms = {'companyId': company, 'customerId': customer_id, 'customerRevision': customer_revision,
             'issued': (today - timedelta(days=1)).isoformat(), 'validUntil': (today + timedelta(days=14)).isoformat(),
             'currency': 'EUR', 'german': {'formId': template['id'], 'edition': 1, 'title': 'Bad', 'message': 'Montage'},
             'variants': [{'name': 'Grundausstattung', 'items': [{'kind': 'fixed', 'selected': True, 'quantity': '2',
                           'name': 'Ventil', 'unit': 'Stk', 'unitNet': '20.00'}]}]}
    quote, other = [post(quotes, terms | {'requestId': uid()}) for _ in range(2)]
    user_id, token = portal

    def accepted_order(offer):
        released = post(quotes + '/' + offer['id'] + '/release', {'userId': user_id, 'companyId': company,
                        'customerId': customer_id, 'revision': 1, 'reason': 'Angebot geprüft', 'language': 'de'})
        publication = root + '/quotes/' + released['release']['id']
        view = call(None, publication, collection='portal', access=token)
        variant = view['offer']['variants'][0]
        proof = call(None, publication + '/accept', collection='portal', access=token, method='POST', body={
            'quoteId': offer['id'], 'revision': 1, 'variantId': variant['id'], 'currency': 'EUR', 'net': variant['net'],
            'digest': view['digest'], 'signedName': 'Testkunde', 'confirmed': True})
        return post(root + '/projects/orders/from-quote/' + offer['id'], {'revision': 1, 'companyId': company,
                     'acceptanceId': proof['acceptance']['id']})['order']

    order = accepted_order(quote)
    orders = root + '/projects/customers/' + customer_id + '/orders'
    similar = post(orders, {'requestId': uid(), 'title': order['title'], 'companyId': company})
    version = post(orders + '/' + order['id'] + '/contract', {'revision': 0, 'base': {
                   'delivery': today.isoformat(), 'reference': 'Montage', 'confirmed': True}})['versions'][0]
    billing = root + '/billing/companies/' + company
    target = billing + '/customers/' + customer_id
    source_path = target + '/orders/' + order['id']
    source = call('a', source_path)
    party = source['recipient']['party']
    route = {k: party[k] for k in ('recipientId', 'customerRevision', 'recipientRevision', 'addressId')}
    route.update(revision=0, kind='b2b', email='office@example.invalid', buyerReference='N-1',
                 evidence='Anschrift geprüft', confirmed=True)
    post(target + '/recipient', route)
    profile = {'revision': 0, 'effective': str(today), 'version': 'Stand A', 'street': 'Am Hafen 1',
               'postalCode': '28195', 'city': 'Bremen', 'vatId': 'DE123456789', 'contact': 'Prüfung',
               'phone': '+49 421 000000', 'email': 'office@example.invalid', 'iban': 'DE79000000001234567890',
               'taxBasisPoints': 1900, 'paymentDays': 14, 'approvalRequired': True, 'autoDispatch': False,
               'confirmed': True, 'evidence': 'Interne Testvorgabe'}
    post(billing + '/rules', profile)
    window = {'regime': 'regular', 'requireOrderReference': False, 'source': 'Testquelle',
              'through': str(today + timedelta(days=90))}
    latest = post(billing + '/rules', profile | {'revision': 1, 'version': 'Stand B', 'policy': window})
    next_window = window | {'through': str(today + timedelta(days=180))}
    future = post(billing + '/rules', profile | {'revision': 2, 'version': 'Stand C',
                  'effective': str(today + timedelta(days=91)),
                  'policy': next_window})
    key = {'quoteId': quote['id'], 'quoteRevision': 1, 'contractId': version['id'], 'edition': 1,
           'recipientId': recipient, 'routeRevision': 1}
    path = source_path + '/draft-rules-v1?'
    url = path + urlencode(key)

    def read(expected=200, endpoint=url):
        return call(None, endpoint, access=session['access'], expected=expected)

    call('a', url, expected=403)
    call(None, url, expected=401)
    grant()
    read(403)
    setup('/members/' + clerk, {}, 'PUT')
    for missing in rights:
        grant(missing)
        read(403)
    grant()

    def projection(rule, policy):
        result = {k: rule[k] for k in ('revision', 'effective', 'version', 'paymentDays', 'taxBasisPoints',
                                       'approvalRequired', 'autoDispatch')}
        result['policy'] = {k: policy[k] for k in ('regime', 'through', 'requireOrderReference')}
        return result

    expected = [projection(future, next_window), projection(latest, window)]
    require(read() == expected and party['recipientId'] == recipient and recipient != customer_id,
            'Only winning editor fields per date on the precise accepted order after all eight rights and personal access')
    read(400, url + '&edition=1')
    read(400, url + '&after=' + uid())
    read(403, url.replace(company, uid()))
    read(404, url.replace(root, '/' + uid()))
    read(409, url.replace(order['id'], similar['id']))
    read(409, url.replace(customer_id, recipient))
    for change in ({'quoteId': other['id']}, {'contractId': uid()}, {'edition': 2},
                   {'routeRevision': 2}, {'recipientId': customer_id}):
        read(409, path + urlencode(key | change))
    read(404, path + urlencode(key | {'quoteRevision': 2}))
    require(call('a', source_path)['fileId'] is None, 'Stale, unrelated and unaccepted sources never create an invoice')

    def during_projection(endpoint, change, label):
        # Queue one real GET at its rule SELECT, after its first source and route checks.
        # The disposable database has no other rule reader. Never infer overlap from a sleep.
        lock = uuid4().hex + '/' + uuid4().hex

        def wait_for(predicate):
            end = monotonic() + 3
            while monotonic() < end:
                if sql(f'SELECT EXISTS (SELECT FROM pg_locks WHERE NOT granted AND {predicate})').stdout.strip() == 't':
                    return
                sleep(.025)
            raise RuntimeError('Missing draft projection test lock')

        with ThreadPoolExecutor(2) as pool:
            with hold_writes(lock):
                barrier = pool.submit(sql, "BEGIN; SET LOCAL lock_timeout='8s'; "
                                      "LOCK TABLE billing.company_rule IN ACCESS EXCLUSIVE MODE; "
                                      f"SELECT pg_advisory_xact_lock(hashtext('craftos.personnel'),hashtext('{lock}')); "
                                      "ROLLBACK")
                wait_for("locktype='advisory' AND classid=hashtext('craftos.personnel')::oid "
                         f"AND objid=hashtext('{lock}')::oid")
                reader = pool.submit(read, 409, endpoint)
                wait_for("locktype='relation' AND relation='billing.company_rule'::regclass AND mode='AccessShareLock' "
                         "AND pid IN (SELECT pid FROM pg_stat_activity WHERE usename='craftos_host_runtime' "
                         "AND query LIKE '%company_rule%')")
                change()
            barrier.result()
            require(reader.result() is None and call('a', source_path)['fileId'] is None,
                    'No rules or invoice after a concurrent change to ' + label)

    during_projection(url, lambda: post(target + '/recipient', route | {'revision': 1}), 'recipient verification')
    read(409)
    current = path + urlencode(key | {'routeRevision': 2})
    require(read(200, current) == expected and call('a', source_path)['fileId'] is None,
            'Old recipient verification expires and opening the new source still creates no draft')
    grant('billing.invoices.edit')
    read(403, current)
    grant()

    # Change only the recipient's CRM revision, leaving the verified billing address and route row untouched.
    during_projection(current, lambda: post(clients + '/' + recipient + '/addresses', {
        'revision': party['recipientRevision'], 'address': {'kind': 'delivery', 'street': 'Am Markt 2',
        'postalCode': '28195', 'city': 'Bremen', 'country': 'DE'}}), 'the CRM recipient')
    changed = call('a', source_path)['recipient']
    require(not changed['current'] and changed['party']['addressId'] == party['addressId'],
            'The same selected address does not revive an obsolete recipient verification')
    post(target + '/recipient', route | {'revision': 2, 'recipientRevision': changed['party']['recipientRevision']})
    current = path + urlencode(key | {'routeRevision': 3})

    # Existing synthetic portal flow. Only an accepted amendment supersedes the pinned contract.
    file = orders + '/' + order['id'] + '/contract'
    grants = root + '/portal/customers/' + customer_id + '/orders/' + order['id'] + '/grants'
    share = post(grants, {'userId': user_id, 'label': 'Montage'})
    proposal = {'baseId': version['id'], 'title': 'Neuer Termin', 'reason': 'Termin verschoben',
                'delivery': str(today + timedelta(days=7)), 'lines': version['work']['lines']}
    amended = post(file, {'revision': call('a', file)['revision'], 'draft': proposal})
    change = amended['changes'][-1]
    proof = {'changeId': change['sheet']['id'], 'digest': change['digest'], 'confirmed': True}
    post(file, {'revision': amended['revision'], 'send': proof | {'grantId': share['id'], 'userId': user_id}})
    require(read(200, current) == expected, 'Pending amendment leaves the accepted edition current')
    decision = root + '/cases/' + share['id'] + '/changes/decision'
    during_projection(current, lambda: call(None, decision, collection='portal', method='POST', access=token,
                      body=proof | {'accepted': True, 'name': 'Testkunde'}), 'the accepted contract edition')
    next_version = call('a', file)['versions'][-1]
    current = path + urlencode(key | {'routeRevision': 3, 'contractId': next_version['id'], 'edition': 2})
    require(next_version['previousId'] == version['id'] and read(200, current) == expected,
            'Only a fresh read of the accepted replacement succeeds')
    draft = {'customerId': customer_id, 'orderId': order['id'], 'contractId': next_version['id'], 'recipientRevision': 3,
             'serviceDate': str(today), 'ruleRevision': latest['revision'], 'months': 0, 'subject': order['title'],
             'propertyService': False, 'orderReference': 'N-1'}
    saved = call(None, billing + '/files', method='POST', access=session['access'],
                 body={'requestId': uid(), 'draft': draft})
    read(409, current)
    require(saved['status'] == 'draft' and saved['revision'] == 1 and call('a', source_path)['fileId'] == saved['id'],
            'An explicit draft blocks first preparation without replacing the existing file')
    call(None, '/' + session['sessionId'], collection='sessions', method='DELETE', access=session['access'], expected=204)
    read(401, current)
    require(True, 'Revoked draft right and session both deny the rule read')

    if browser:
        # The HTTP case consumed the first order. Keep its draft and the unaccepted control intact.
        offer = post(quotes, terms | {'requestId': uid(), 'german': terms['german'] | {'title': 'Bad West'}})
        fresh = accepted_order(offer)
        contract = post(orders + '/' + fresh['id'] + '/contract', {'revision': 0, 'base': {
                        'delivery': str(today), 'reference': 'Montage', 'confirmed': True}})['versions'][0]
        return {'handle': user['handle'], 'password': password, 'actor': clerk, 'tenant': root[1:],
                'company': company, 'customer': customer_id, 'recipient': recipient, 'quote': offer['id'],
                'order': fresh['id'], 'number': fresh['number'], 'contract': contract['id']}

"""Exact first draft rule projection through real personal HTTP credentials. Synthetic tenant only."""
from datetime import date, timedelta
from secrets import token_urlsafe
from urllib.parse import urlencode
from uuid import uuid4

from tenancy_smoke import client


def verify_draft_rules(base, accounts, require, portal):
    call = client(base, accounts)

    def post(path, data, expected=200):
        return call('a', path, method='POST', body=data, expected=expected)

    def uid():
        return str(uuid4())

    user = call('a', collection='users', method='POST', expected=201,
                body={'handle': 'rechnung.' + uuid4().hex[:12], 'displayName': 'Entwurf'})
    clerk = user['id']
    code = call('a', '/' + clerk + '/activation', collection='users', method='POST')['code']
    session = call(None, '/activate', collection='auth', method='POST',
                   body={'code': code, 'password': token_urlsafe(27), 'device': 'Büro'})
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
    released = post(quotes + '/' + quote['id'] + '/release', {'userId': user_id, 'companyId': company,
                    'customerId': customer_id, 'revision': 1, 'reason': 'Angebot geprüft', 'language': 'de'})
    publication = root + '/quotes/' + released['release']['id']
    view = call(None, publication, collection='portal', access=token)
    variant = view['offer']['variants'][0]
    proof = call(None, publication + '/accept', collection='portal', access=token, method='POST', body={
        'quoteId': quote['id'], 'revision': 1, 'variantId': variant['id'], 'currency': 'EUR', 'net': variant['net'],
        'digest': view['digest'], 'signedName': 'Testkunde', 'confirmed': True})
    order = post(root + '/projects/orders/from-quote/' + quote['id'], {'revision': 1, 'companyId': company,
                 'acceptanceId': proof['acceptance']['id']})['order']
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
    post(target + '/recipient', route | {'revision': 1})
    read(409)
    current = path + urlencode(key | {'routeRevision': 2})
    require(read(200, current) == expected and call('a', source_path)['fileId'] is None,
            'Old recipient verification expires and opening the new source still creates no draft')
    grant('billing.invoices.edit')
    read(403, current)
    grant()
    draft = {'customerId': customer_id, 'orderId': order['id'], 'contractId': version['id'], 'recipientRevision': 2,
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

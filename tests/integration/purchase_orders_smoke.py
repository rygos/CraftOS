from concurrent.futures import ThreadPoolExecutor
from hashlib import sha256
from json import loads
from uuid import uuid4

from tenancy_smoke import client


def verify_purchases(base, accounts, sql, require):
    call = client(base, accounts)

    def uid():
        return str(uuid4())

    def post(path, body, expected=200, account='a'):
        return call(account, path, method='POST', body=body, expected=expected)

    owner, peer = (call(name)['userId'] for name in ('a', 'b'))
    root = '/' + post('', {'name': 'Bestellwerkstatt', 'requestId': uid()}, 201)['id']
    foreign = '/' + post('', {'name': 'Anderer Betrieb', 'requestId': uid()}, 201, 'b')['id']
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    directory = root + '/organization/companies'
    details = {'legalForm': 'GmbH', 'seat': 'Lübeck'}
    company = post(directory, details | {'revision': 2, 'name': 'Einkauf Nord'})['selected']['id']
    south = post(directory, details | {'revision': 3, 'name': 'Einkauf Süd'})['selected']['id']
    call('a', directory + '/' + company + '/members/' + peer, method='PUT', body={'revision': 4})
    subject = root + '/purchasing'
    office = subject + '/companies/' + company
    demands = office + '/demands'
    orders = office + '/orders'
    call('b', subject + '/access', expected=403)
    call('a', subject.replace(root, foreign) + '/access', expected=404)
    permissions = root + '/permissions'
    limited = ['purchasing.suppliers.read', 'purchasing.agreements.read', 'catalog.products.read',
               'purchasing.orders.read', 'purchasing.orders.approve']
    role = post(permissions + '/roles', {'revision': 0, 'name': 'Einkaufsprüfung', 'permissions': limited})
    grants = {'membershipId': role['members'][0]['membershipId'], 'revision': 1,
              'roleIds': [role['roles'][0]['id']], 'allow': [], 'deny': []}
    assignment = permissions + '/members/' + peer
    call('a', assignment, method='PUT', body=grants)
    access = call('b', subject + '/access')
    require(call('b', root + '/workspace')['purchases'] and len(access['companies']) == 1 and
            access['rights']['approve'] and access['rights']['testEnabled'] and not access['rights']['unlimited']
            and not access['rights']['edit'], 'A real purchasing role grants limited approval in one assigned company')
    call('b', office.replace(company, south) + '/board', expected=403)
    call('b', office + '/projects', expected=403)
    limits = office + '/limit'
    limit = {'revision': 0, 'amount': '92.49', 'reason': 'Einstiegsgrenze'}
    post(limits, limit, 403, 'b')
    suppliers = subject + '/suppliers'
    address = {'name': 'Elbmarsch Holzhandel', 'street': 'Steg 7', 'city': 'Kiel', 'postalCode': '24103',
               'country': 'de', 'active': True, 'email': 'lager@example.invalid'}
    sid = post(suppliers, {'number': 'HH', 'details': address})['id']
    second = post(suppliers, {'number': 'KI', 'details': address | {'name': 'Holzland'}})['id']
    master = suppliers + '/' + sid
    agreement = {'reference': 'RV-1', 'revision': 0, 'validFrom': '2027-01-01', 'validThrough': '2027-12-31',
                 'discount': '7.5', 'terms': 'Frachtfrei', 'withdrawn': False, 'reason': 'Verhandlung'}
    terms = office + '/suppliers/' + sid + '/agreements'
    post(terms, agreement)
    catalog = root + '/catalog'
    maker = post(catalog + '/manufacturers', {'number': 'M', 'name': 'Sägerei'})['id']
    group = post(catalog + '/groups', {'number': 'G', 'name': 'Holz'})['id']
    for number, name in (('D-140', 'Diele'), ('U-60', 'Unterkonstruktion')):
        post(catalog + '/products', {'number': 'AR-' + number, 'name': name, 'groupId': group, 'manufacturerId': maker,
             'makerNumber': number, 'features': [], 'suppliers': [{'supplier': 'HH', 'number': number},
             {'supplier': 'KI', 'number': 'K-' + number}]})

    def variant(number):
        return call('a', master + '/article?number=' + number)['variants'][0]['id']

    stock = {'requestId': uid(), 'supplierId': sid, 'supplierItem': 'd-140', 'variantId': variant('D-140'),
             'unitNet': '10', 'neededBy': '2028-01-31', 'warehouse': 'hz-01', 'unit': 'stk', 'quantity': '4'}
    post(demands, stock, 403, 'b')
    for bad in ({'warehouse': None}, {'quantity': '0'}, {'unitNet': '-1'}, {'variantId': uid()},
                {'supplierId': second, 'supplierItem': 'K-D-140', 'unitNet': '1.999'},
                {'quantity': '1.1234567'}, {'tenantId': foreign[1:]}, {'supplierItem': 'U-60'}):
        post(demands, stock | bad, 400)
    post(demands, stock | {'supplierId': second}, 404)
    post(demands, stock | {'supplierId': uid()}, 404)
    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(lambda _: post(demands, stock), range(2)))
    first = results[0]['demand']
    require(results[0] == results[1] and first['warehouse'] == 'HZ-01' and first['quantity'] == '4'
            and first['article']['variant']['id'] == stock['variantId'], 'Concurrent demand retries preserve one origin')
    post(demands, stock | {'quantity': '5'}, 409)
    customer = post(root + '/crm/customers', {'requestId': uid(), 'customer': {
        'number': 'P-47', 'kind': 'business', 'name': 'Hafenterrasse'}}, 201)['customer']['id']
    prefix = root + '/projects/customers/' + customer
    site = post(root + '/crm/customers/' + customer + '/properties', {'number': 'H', 'name': 'Hafen'})['property']['id']
    job = post(prefix + '/orders', {'requestId': uid(), 'companyId': company, 'title': 'Steg'})
    project = post(prefix + '/projects', {'companyId': company, 'number': 'PR-47', 'name': 'Terrassenbau'})
    path = prefix + '/projects/' + project['id'] + '/file'
    state = call('a', path)

    def change(**data):
        nonlocal state
        state = post(path, {'revision': state['revision']} | data)

    change(leaderId=owner)
    change(order={'orderId': job['id'], 'responsibleId': owner})
    change(site={'propertyId': site, 'readers': []})
    change(package={'title': 'Unterbau', 'orderId': job['id'], 'siteId': site, 'trade': 'Holzbau',
                    'responsibleId': owner, 'start': '2027-03-01', 'end': '2027-09-01', 'done': False})
    material = {'packageId': state['packages'][0]['id'], 'stage': 'plan', 'metric': 'material',
                'material': 'Kantholz', 'amount': '12', 'unit': 'M', 'source': 'Plan A-12'}
    change(entry=material)
    change(entry=material | {'stage': 'actual', 'amount': '99', 'source': 'Verbrauch'})
    projects = office + '/projects'
    plan_path = projects + '/' + customer + '/' + project['id']
    plan = call('a', plan_path)
    require(call('a', projects + '?term=terra')['items'] == [plan['project']] and len(plan['items']) == 1
            and plan['items'][0]['quantity'] == '12', 'Only open planned materials enter the project order picker')
    call('a', plan_path.replace(company, south), expected=404)
    call('b', plan_path, expected=403)
    source = {'projectId': project['id'], 'customerId': customer, 'planId': plan['items'][0]['id'],
              'projectRevision': plan['revision']}
    request = stock | {'supplierItem': 'U-60', 'variantId': variant('U-60'), 'unitNet': '5', 'project': source,
                       'releasePlan': True, 'warehouse': None, 'unit': None, 'quantity': None, 'requestId': uid()}
    post(demands, request | {'quantity': '6'}, 400)
    post(demands, request | {'releasePlan': False}, 400)
    post(demands, request | {'project': source | {'projectRevision': source['projectRevision'] - 1}}, 409)
    post(demands, request | {'project': source | {'planId': uid()}}, 404)
    with ThreadPoolExecutor(2) as pool:
        transferred = list(pool.map(lambda _: post(demands, request | {'requestId': uid()}), range(2)))
    line = transferred[0]['demand']
    require(transferred[0] == transferred[1] and line['quantity'] == '12' and line['unit'] == 'M'
            and line['supplierId'] == sid and line['plan'] == plan['items'][0] and line['planRevision'] == plan['revision'],
            'The same released plan cannot be reserved twice even under distinct request IDs')
    require(call('a', plan_path)['items'][0]['allocated'], 'The plan picker marks a released position as already used')
    post(demands, request | {'unitNet': '1'}, 409)
    unrelated = post(demands, stock | {'requestId': uid(), 'supplierId': second, 'supplierItem': 'K-D-140'})['demand']
    start = {'requestId': uid(), 'orderDate': '2027-03-19', 'demandIds': [first['id'], line['id']], 'note': 'Intern'}
    for ids in ([], [first['id']] * 2, [first['id'], unrelated['id']]):
        post(orders, start | {'demandIds': ids}, 400)
    post(orders.replace(company, south), start, 404)
    post(orders, start | {'orderDate': '2029-01-01'}, 400)
    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(lambda _: post(orders, start | {'requestId': uid()}, None), range(2)))
    view = call('a', office + '/board')
    require(sorted(results) == [200, 409] and view['open']['items'] == [unrelated] and len(view['orders']['items']) == 1,
            'Concurrent orders cannot consume the same demand; all other demands stay open')
    order = orders + '/' + view['orders']['items'][0]['id']
    draft = call('a', order)
    version = draft['versions'][0]
    require(version['kind'] == 'combined' and version['net'] == '92.50' and version['agreement']['discount'] == '7.50'
            and [r['demand'] for r in version['lines']] == [first, line] and
            [r['net'] for r in version['lines']] == ['37.00', '55.50'] and draft['events'][0]['status'] == 'draft',
            'Combined order reconciles stock and exact project plan, price, agreement and discounted net')
    require(post(demands, request)['orderId'] == draft['id'], 'A repeated plan transfer points to the existing order')
    post(orders, start, 409)
    call('a', order.replace(company, south), expected=404)
    call('a', order.replace(root, foreign), expected=404)
    call('b', order.replace(company, south), expected=403)
    approvals, revisions = order + '/approvals', order + '/revisions'
    send, verify, replies = order + '/transmissions', order + '/verification', order + '/replies'
    dispatch = {'sequence': 1, 'revision': 1, 'supplierId': sid, 'confirmed': True}
    post(send, dispatch, 409)
    approval = {'sequence': 1, 'revision': 1, 'net': '92.50', 'reason': 'Geprüft'}
    post(approvals, approval, 403, 'b')
    post(limits, limit)
    post(limits, limit, 409)
    post(approvals, approval, 403, 'b')
    post(limits, limit | {'revision': 1, 'amount': '92.50'})
    post(approvals, approval | {'net': '92.49'}, 409, 'b')
    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(lambda _: post(approvals, approval, None, 'b'), range(2)))
    checked = call('b', order)
    require(sorted(results) == [200, 409] and checked['events'][0]['limit'] == '92.50' and
            checked['events'][0]['actor'] == peer, 'A one-cent excess fails and the exact boundary permits one approval')
    post(send, dispatch | {'sequence': 2}, 403, 'b')
    update = {'sequence': 2, 'orderDate': '2028-01-01', 'reason': 'Nach Vertragsende'}
    revised = post(revisions, update)
    require(len(revised['versions']) == 2 and revised['versions'][0]['net'] == '100.00'
            and revised['versions'][1] == version and revised['events'][0]['status'] == 'draft',
            'Changing the date snapshots a new discount result and invalidates the previous approval')
    post(send, dispatch | {'sequence': 3, 'revision': 2}, 409)
    post(approvals, approval, 409)
    approval.update(sequence=3, revision=2, net='100.00')
    post(approvals, approval, 403, 'b')
    post(approvals, approval)
    dispatch.update(sequence=4, revision=2, testLostReceipt=True)
    post(send, dispatch | {'confirmed': False}, 400)
    post(send, dispatch | {'supplierId': second}, 409)
    post(send, dispatch | {'revision': 1}, 409)
    post(send, dispatch | {'recipient': 'other'}, 400)
    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(lambda _: post(send, dispatch, None), range(2)))
    sent = call('a', order)
    receipt = sent['transmission']
    data = loads(receipt['payload'])
    require(sorted(results) == [200, 409] and sent['events'][0]['status'] == 'uncertain' and
            data['revision'] == 2 and data['net'] == '100.00' and data['supplier'] == 'HH' and
            data['recipient'] == 'test/' + company.replace('-', '') + '/' + sid.replace('-', '') and
            [row['quantity'] for row in data['lines']] == ['4', '12'] and
            receipt['digest'] == sha256(receipt['payload'].encode()).hexdigest().upper() and
            all(value not in receipt['payload'] for value in (peer, owner, customer, project['id'], 'HZ-01', 'Hafenterrasse')),
            'One test message is addressed by company and supplier, with no customer data or internal annotations')
    post(send, dispatch | {'sequence': 5}, 409)
    post(revisions, update | {'sequence': 5}, 409)
    ref = {'sequence': 5, 'revision': 2, 'reference': receipt['reference']}
    response = ref | {'supplierId': sid, 'decision': 'confirmed', 'message': 'Termin bestätigt'}
    post(replies, response, 409)
    post(verify, ref | {'reference': 'FALSCH'}, 409)
    reconciled = post(verify, ref)
    require(reconciled['events'][0]['status'] == 'sent' and reconciled['transmission'] == receipt,
            'Reconciliation reads the same message without dispatching another order')
    response.update(sequence=6)
    for wrong in ({'supplierId': second}, {'revision': 1}, {'reference': 'FALSCH'}):
        post(replies, response | wrong, 409)
    post(replies, response, 403, 'b')
    confirmed = post(replies, response)
    post(replies, response, 409)
    require([e['status'] for e in confirmed['events']] ==
            ['confirmed', 'sent', 'uncertain', 'approved', 'draft', 'approved', 'draft'] and
            confirmed['events'][0]['revision'] == 2 and confirmed['events'][0]['reference'] == receipt['reference'] and
            call('b', orders)['items'][0]['status'] == 'confirmed',
            'Supplier response belongs only to the sent revision, recipient, reference and sequence')
    single = start | {'requestId': uid(), 'demandIds': [unrelated['id']]}
    warehouse = post(orders, single)
    require(warehouse['versions'][0]['kind'] == 'stock' and post(orders, single) == warehouse,
            'Replaying a single warehouse order returns the exact same file')
    post(orders, single | {'note': 'Andere Bestellung'}, 409)
    manual = stock | {'requestId': uid(), 'warehouse': None, 'project': {'projectId': project['id'], 'customerId': customer}}
    project_line = post(demands, manual)['demand']
    single_order = post(orders, start | {'demandIds': [project_line['id']]})
    one = orders + '/' + single_order['id']
    require(single_order['versions'][0]['kind'] == 'project', 'A single manual project demand keeps the correct type')
    accepted = {'sequence': 1, 'revision': 1, 'net': '37.00', 'reason': 'Vollständig'}
    post(one + '/approvals', accepted)
    post(terms, agreement | {'revision': 1, 'discount': '10'})
    send_single = {'sequence': 2, 'revision': 1, 'supplierId': sid, 'confirmed': True}
    post(one + '/transmissions', send_single, 409)
    amended = post(one + '/revisions', {'sequence': 2, 'orderDate': start['orderDate'], 'reason': 'Neue Konditionen'})
    require(amended['versions'][0]['net'] == '36.00', 'Changed purchasing terms require a new version before delivery')
    post(one + '/approvals', accepted | {'sequence': 3, 'revision': 2, 'net': '36'})
    delivered = post(one + '/transmissions', send_single | {'sequence': 4, 'revision': 2})
    declined = post(one + '/replies', response | {'sequence': 5, 'decision': 'declined', 'message': 'Nicht verfügbar',
                    'reference': delivered['transmission']['reference']})
    require(declined['events'][0]['status'] == 'declined' and delivered['events'][0]['status'] == 'sent',
            'Direct delivery and a supplier refusal remain visible in order history')
    post(master, {'revision': 1, 'reason': 'Gesperrt', 'details': address | {'active': False}})
    post(demands, stock | {'requestId': uid()}, 409)
    call('a', assignment, method='PUT', body=grants | {'revision': 2, 'deny': ['purchasing.agreements.read']})
    call('b', order, expected=403)
    require(not call('b', root + '/workspace')['purchases'], 'Revoking terms access also removes access to order snapshots')
    session = f"""BEGIN;
        SELECT set_config('craftos.tenant_id','{root[1:]}',true), set_config('craftos.company_id','{company}',true),
               set_config('craftos.actor_id','{owner}',true), set_config('craftos.membership_id','{uid()}',true),
               set_config('craftos.operation','purchasing.orders',true);
        SELECT 'rows=' || count(*) FROM purchasing.purchase_envelope; ROLLBACK;"""
    counts = [sql(q, role='craftos_host_runtime').stdout.splitlines() for q in (
        session, session.replace(company, south), session.replace('purchasing.orders', 'purchasing.profile'))]
    require('rows=2' in counts[0] and all('rows=0' in result for result in counts[1:]),
            'PostgreSQL limits purchase messages to the right company and operation')

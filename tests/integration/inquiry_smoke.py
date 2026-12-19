from concurrent.futures import ThreadPoolExecutor
from datetime import datetime
from uuid import uuid4

from inquiry_fixture import prepare_inquiries
from tenancy_smoke import client


def verify_inquiries(base, accounts, require):
    call = client(base, accounts)
    data = prepare_inquiries(call, 'Preisstandprüfung')
    office = data['office']
    path = office + '/inquiries'
    root = '/' + data['tenantId']
    demand = {'demandId': data['demand']}
    article = {'productId': data['product'], 'variantId': data['variant']}

    def post(url, body, expected=200, actor='a'):
        return call(actor, url, method='POST', body=body, expected=expected)

    options = post(path + '/options', demand)
    ids = [data['other'], data['supplierId'], data['third']]
    question = {'target': demand, 'supplierIds': ids, 'test': True}
    require(options['quantity'] == '12' and options['unit'] == 'MTR' and options['currency'] == 'EUR' and
            [s['id'] for s in options['suppliers']] == ids and
            [s['article'] for s in options['suppliers']] == ['KL-CU15', 'IDS-15', 'WH-15'] and
            all(s['source'] == 'test' for s in options['suppliers']),
            'Only active suppliers with a matching article in this tenant are available')
    before = call('a', office + '/board')
    original = post(path, question)
    answers = original['answers']
    require(len({row['requestId'] for row in answers}) == 3 and
            [row['supplier'] for row in answers] == options['suppliers'] and
            [(row['offer']['unitNet'], row['offer']['totalNet'], row['offer']['complete']) for row in answers] ==
            [('3.1', '37.20', False), ('3.498', '41.98', True), ('3.25', '39.00', True)] and
            answers[2]['offer']['baseQuantity'] == '10' and answers[2]['offer']['pack'] == 'BUND',
            'Three separate net replies for one demand use supplier packs and retain partial stock')
    revised = post(path, question | {'testCase': 'changed'})
    first = revised['answers'][0]['offer']
    require(first['netPrice'] == '29.50' and first['available'] == '36' and first['complete'] and
            first['totalNet'] == '35.40' and datetime.fromisoformat(answers[0]['offer']['asOf']) <
            datetime.fromisoformat(first['asOf']) <= datetime.fromisoformat(revised['checkedAt']) <
            datetime.fromisoformat(first['expiresAt']) and
            not {x['requestId'] for x in answers}.intersection(x['requestId'] for x in revised['answers']),
            'A new inquiry refreshes the supplier timestamp, price, quantity and references')
    for scenario, expected in [('unrelated', 'invalid'), ('expired', 'expired'), ('timeout', 'timeout')]:
        result = post(path, question | {'testCase': scenario})['answers']
        require(result[0]['offer'] is None and result[0]['problem'] == expected and
                [row['offer']['totalNet'] for row in result[1:]] == ['41.98', '39.00'],
                'No older price or stock survives a supplier failure, other answers stay visible: ' + scenario)
    require(before == call('a', office + '/board'), 'Supplier inquiries do not edit the demand or create orders')

    single = {'target': article, 'quantity': '0.5', 'supplierIds': [data['third']], 'test': True}
    with ThreadPoolExecutor(max_workers=2) as pool:
        results = list(pool.map(lambda n: post(path, single | {'quantity': n}), ['0.5', '13']))
    require([r['answers'][0]['offer']['totalNet'] for r in results] == ['1.63', '42.25'] and
            results[0]['answers'][0]['requestId'] != results[1]['answers'][0]['requestId'],
            'Concurrent inquiries for the same variant do not exchange terms')
    for bad in [{'supplierIds': []}, {'supplierIds': ids * 2}, {'supplierIds': [str(uuid4()) for _ in range(9)]},
                {'target': demand | article}, {'quantity': '13'}, {'testCase': 'other'}, {'account': 'OTHER'},
                {'price': '1'}, {'currency': 'EUR'}, {'url': 'https://other.invalid'}]:
        post(path, question | bad, 400)
    for count in ['0', '1e8', '0.0000001', '1000000000', None]:
        post(path, single | {'quantity': count}, 400)
    post(path, question | {'supplierIds': [*ids, str(uuid4())]}, 404)
    post(path, single | {'target': article | {'variantId': str(uuid4())}}, 404)
    post(path, question | {'test': False}, 409)
    post(path, question, 403, 'b')
    post(path + '/options', article, 403, 'b')
    post(path.replace(data['company'], str(uuid4())), question, 403)
    foreign = prepare_inquiries(call, 'Preisstand Zweigbetrieb')
    other = foreign['office'] + '/inquiries'
    post(other + '/options', demand, 404)
    post(other + '/options', article, 404)
    post(other, question | {'target': {'demandId': foreign['demand']}}, 404)
    isolated = post('', {'name': 'Ohne Zugriff', 'requestId': str(uuid4())}, 201)
    post(path.replace(data['tenantId'], isolated['id']), question, 404, 'b')
    require(not call('b', office + '/board')['access']['rights']['inquiries'],
            'Purchase approval alone cannot read customer-specific prices or query another company')

    permissions = root + '/permissions'
    member = call('a', permissions)['members'][0]
    grants = ['purchasing.orders.read', 'purchasing.orders.edit', 'purchasing.agreements.read',
              'purchasing.suppliers.read', 'catalog.products.read']
    assignment = permissions + '/members/' + call('b')['userId']
    grant = {'membershipId': member['membershipId'], 'roleIds': [], 'deny': []}
    call('a', assignment, method='PUT', body=grant | {'revision': 1, 'allow': grants})
    post(path + '/options', demand, 403, 'b')
    call('a', assignment, method='PUT', body=grant | {'revision': 2, 'allow': grants + ['catalog.purchase.read']})
    unavailable = post(path + '/options', demand, actor='b')
    require(all(s['source'] == 'missing' for s in unavailable['suppliers']),
            'An account without the test permission never gets a simulated quote')
    post(path, question, 409, 'b')
    post(path, question | {'test': False}, 409, 'b')

    def add(unit):
        return post(office + '/demands', {'requestId': str(uuid4()), 'supplierId': data['supplierId'],
                    'supplierItem': 'IDS-15', 'variantId': data['variant'], 'quantity': '2', 'unit': unit,
                    'unitNet': '16.25', 'warehouse': 'HZ-01', 'neededBy': '2030-01-15'})['demand']['id']

    packed = post(path, question | {'target': {'demandId': add('BUND')}})
    require(packed['quantity'] == '10' and packed['answers'][2]['offer']['totalNet'] == '32.50',
            'An open pack demand is converted to the catalog base unit before comparing')
    mismatch = {'demandId': add('LITER')}
    require(post(path + '/options', mismatch)['problem'] == 'unit', 'Unknown demand units cannot be compared')
    post(path, question | {'target': mismatch}, 409)
    post(office + '/orders', {'requestId': str(uuid4()), 'orderDate': '2028-01-01', 'demandIds': [data['demand']]})
    post(path, question, 404)
    master = root + '/purchasing/suppliers/' + data['third']
    current = call('a', master)['versions'][0]
    post(master, {'revision': current['revision'], 'reason': 'Betriebsruhe',
                  'details': current['details'] | {'active': False}})
    post(path, single, 404)
    require(len(post(path + '/options', article)['suppliers']) == 2,
            'Ordered demands and deactivated suppliers are no longer eligible')
    return ['Preisstandprüfung', 'KL-CU15', answers[0]['requestId']]

from concurrent.futures import ThreadPoolExecutor
from uuid import uuid4

from tenancy_smoke import client


def verify_inventory(base, accounts, sql, require):
    call = client(base, accounts)

    def uid():
        return str(uuid4())

    def post(path, body, expected=200, account='a'):
        return call(account, path, method='POST', body=body, expected=expected)

    owner, peer = (call(name)['userId'] for name in ('a', 'b'))
    root = '/' + post('', {'name': 'Lagerprüfung', 'requestId': uid()}, 201)['id']
    foreign = '/' + post('', {'name': 'Anderer Betrieb', 'requestId': uid()}, 201, 'b')['id']
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    directory = root + '/organization/companies'
    details = {'legalForm': 'GmbH', 'seat': 'Lübeck'}
    company = post(directory, details | {'revision': 2, 'name': 'Magazin Nord'})['selected']['id']
    south = post(directory, details | {'revision': 3, 'name': 'Magazin Süd'})['selected']['id']
    call('a', directory + '/' + company + '/members/' + peer, method='PUT', body={'revision': 4})
    access = root + '/inventory/access'
    levels = root + '/inventory/companies/' + company + '/levels'
    other = levels.replace(company, south)
    call('b', access, expected=403)
    require(call('a', root + '/workspace')['stock'] and not call('b', root + '/workspace')['stock'],
            'The stock workspace is visible only with inventory and catalog access')
    call('a', access.replace(root, foreign), expected=404)
    permissions = root + '/permissions'
    limited = ['catalog.products.read', 'inventory.stock.read', 'inventory.levels.edit']
    role = post(permissions + '/roles', {'revision': 0, 'name': 'Lagerplanung', 'permissions': limited})
    grants = {'membershipId': role['members'][0]['membershipId'], 'revision': 1,
              'roleIds': [role['roles'][0]['id']], 'allow': [], 'deny': []}
    assignment = permissions + '/members/' + peer
    call('a', assignment, method='PUT', body=grants)
    allowed = call('b', access)
    require(call('b', root + '/workspace')['stock'] and allowed['levels'] and not allowed['post'] and not allowed['prepare'] and
            [c['id'] for c in allowed['companies']] == [company],
            'Level management does not grant posting, ordering or access to a second company')
    call('b', other, expected=403)
    buy = root + '/purchasing/companies/' + company
    call('b', buy + '/board', expected=403)
    require(call('b', levels)['items'] == [], 'The first stock page is empty')
    suppliers = root + '/purchasing/suppliers'
    address = {'name': 'Hafentechnik', 'street': 'Steg 7', 'city': 'Kiel', 'postalCode': '24103',
               'country': 'de', 'active': True}
    supplier = post(suppliers, {'number': 'HT', 'details': address})['id']
    catalog = root + '/catalog'
    maker = post(catalog + '/manufacturers', {'number': 'K', 'name': 'Küstenwerk'})['id']
    group = post(catalog + '/groups', {'number': 'D', 'name': 'Dichtungen'})['id']

    def product(number):
        post(catalog + '/products', {'number': 'I-' + number, 'name': 'Dichtung ' + number,
             'groupId': group, 'manufacturerId': maker, 'makerNumber': number, 'features': [],
             'suppliers': [{'supplier': 'HT', 'number': number}]})
        return call('a', suppliers + '/' + supplier + '/article?number=' + number)

    item = product('R-18')
    alternate = product('R-24')
    policy = {'revision': 0, 'minimum': '4', 'reorder': '10', 'target': '24', 'enabled': True, 'reason': 'Meldebestand'}
    data = {'requestId': uid(), 'warehouse': 'hh-01', 'productId': item['id'], 'variantId': item['variants'][0]['id'],
            'unit': 'stk', 'levels': policy}
    for bad in ({'warehouse': ' '}, {'unit': 'EUR'}, {'levels': None}, {'tenantId': root[1:]},
                {'variantId': alternate['variants'][0]['id']}, {'levels': policy | {'target': '10'}},
                {'levels': policy | {'minimum': '10.001'}}, {'levels': policy | {'reorder': '8.0000001'}}):
        post(levels, data | bad, 400)
    post(levels, data | {'productId': uid()}, 404)
    created = post(levels, data, account='b')
    require(created['onHand'] == '0' and created['warehouse'] == 'HH-01' and created['unit'] == 'STK' and
            created['limits']['actor'] == peer and created == post(levels, data, account='b'),
            'One warehouse and variant have one policy and a journal starting at zero')
    post(levels, data | {'requestId': uid()}, 409)
    post(levels, data | {'unit': 'KG'}, 409)
    same = post(other, data)
    west = post(levels, data | {'requestId': uid(), 'warehouse': 'HH-02'})
    card = levels + '/' + created['id']
    change, moves, proposals = card + '/policies', card + '/movements', card + '/demands'
    call('a', card.replace(company, south), expected=404)
    call('a', card.replace(root, foreign), expected=404)
    call('b', card.replace(company, south), expected=403)
    call('b', card.replace(created['id'], same['id']), expected=404)

    def plan(account='a'):
        return call(account, card + '/proposal')

    def movement(sequence, quantity, kind='in'):
        return {'requestId': uid(), 'sequence': sequence, 'kind': kind, 'quantity': quantity, 'reason': 'Beleg ' + str(sequence)}

    entry = movement(0, '15')
    post(moves, entry, 403, 'b')
    for bad in ({'kind': 'correction'}, {'quantity': '-4'}, {'quantity': '0'}, {'reason': ''}):
        post(moves, entry | bad, 400)
    with ThreadPoolExecutor(2) as pool:
        copies = list(pool.map(lambda _: post(moves, entry), range(2)))
    post(moves, entry | {'quantity': '19'}, 409)
    require(copies[0] == copies[1] and copies[0]['onHand'] == '15' and plan()['status'] == 'enough'
            and plan()['suggested'] == '0', 'A retried receipt books once and stock above the trigger has no suggestion')
    post(moves, movement(1, '16', 'out'), 409)
    with ThreadPoolExecutor(2) as pool:
        debits = list(pool.map(lambda _: post(moves, movement(1, '12', 'out'), None), range(2)))
    advice = plan('b')
    require(sorted(debits) == [200, 409] and advice == plan() and advice['status'] == 'needed' and
            advice['belowMinimum'] and advice['stock']['available'] == '3' and advice['suggested'] == '21'
            and advice['stock']['sequence'] == 2, 'Concurrent issues never overdraw and repeated calculation leaves one proposal')
    require(call('b', levels + '?warehouse=hh-01')['items'] == [advice] and
            call('a', other)['items'][0]['suggested'] == '24' and
            call('a', levels + '/' + west['id'] + '/proposal')['stock']['available'] == '0',
            'Stock calculations stay separate across warehouses and companies with the same variant')
    take = {'requestId': uid(), 'policy': 1, 'sequence': 2, 'quantity': '21', 'supplierId': supplier,
            'supplierItem': 'R-18', 'unitNet': '1.50', 'neededBy': '2038-01-31'}
    post(proposals, take, 403, 'b')
    post(proposals, take | {'supplierItem': 'R-24'}, 400)
    post(proposals, take | {'quantity': '20'}, 409)
    post(proposals, take | {'sequence': 1}, 409)
    pause = policy | {'revision': 1, 'enabled': False, 'reason': 'Lager gesperrt'}
    post(change, pause, account='b')
    post(change, pause, 409)
    post(proposals, take | {'policy': 2}, 409)
    require(plan()['status'] == 'paused' and plan()['suggested'] == '0', 'Paused replenishment creates no demand')
    post(change, policy | {'revision': 2, 'reason': 'Wieder aktiv'})
    post(proposals, take, 409)
    take.update(policy=3)
    with ThreadPoolExecutor(2) as pool:
        replies = list(pool.map(lambda _: post(proposals, take), range(2)))
    line = replies[0]['demand']
    post(proposals, take | {'quantity': '20'}, 409)
    post(proposals, take | {'requestId': uid()}, 409)
    linked = plan()
    require(replies[0] == replies[1] and line['stockSource'] == {'id': created['id'], 'sequence': 2, 'policy': 3}
            and line['warehouse'] == 'HH-01' and line['unit'] == 'STK' and line['quantity'] == '21' and
            linked['pending'] == '21' and linked['incoming'] == '0' and linked['projected'] == '24'
            and linked['status'] == 'covered' and linked['suggested'] == '0',
            'The same recommendation produces a single open demand with auditable quantity and stock origin')
    board = call('a', buy + '/board')
    require(board['open']['items'] == [line] and not board['orders']['items'],
            'An accepted suggestion creates neither an order nor its approval')
    orders = buy + '/orders'
    spec = {'requestId': uid(), 'orderDate': '2038-01-10', 'demandIds': [line['id']]}
    draft = post(orders, spec)
    path = orders + '/' + draft['id']
    approval = {'sequence': 1, 'revision': 1, 'net': '31.50', 'reason': 'Bedarf geprüft'}
    post(path + '/approvals', approval, 403, 'b')
    require(post(proposals, take)['orderId'] == draft['id'] and plan()['pending'] == '21',
            'The previous receipt points to the same draft after conversion')
    post(path + '/approvals', approval)
    dispatch = {'sequence': 2, 'revision': 1, 'supplierId': supplier, 'confirmed': True, 'testLostReceipt': True}
    sent = post(path + '/transmissions', dispatch)
    require(plan()['pending'] == '21' and plan()['suggested'] == '0',
            'An uncertain delivery stays covered without counting as a reliable receipt')
    reference = {'sequence': 3, 'revision': 1, 'reference': sent['transmission']['reference']}
    post(path + '/verification', reference)
    expected = plan('b')
    require(expected['incoming'] == '21' and expected['pending'] == '0' and expected['projected'] == '24'
            and expected['stock']['onHand'] == '3' and 'unitNet' not in str(expected) and 'supplier' not in str(expected),
            'An incoming order covers demand without posting stock or exposing supplier prices')
    post(path + '/replies', reference | {'sequence': 4, 'supplierId': supplier, 'decision': 'declined',
                                       'message': 'Nicht lieferbar'})
    require(plan()['incoming'] == '0' and plan()['suggested'] == '21', 'A supplier refusal reopens the shortfall')
    with ThreadPoolExecutor(2) as pool:
        competing = list(pool.map(lambda _: post(proposals, take | {'requestId': uid()}, None), range(2)))
    require(sorted(competing) == [200, 409] and plan()['pending'] == '21',
            'Distinct competing requests cannot cover the same shortfall twice')
    manual = {'requestId': uid(), 'supplierId': supplier, 'supplierItem': 'R-18', 'variantId': data['variantId'],
              'unitNet': '1.50', 'neededBy': '2038-01-31', 'warehouse': 'HH-02', 'unit': 'KG', 'quantity': '10'}
    post(buy + '/demands', manual)
    mixed = call('a', levels + '/' + west['id'] + '/proposal')
    require(mixed['status'] == 'unit' and mixed['suggested'] == '0', 'Incompatible units require review, never addition')
    history = call('b', card)
    require([m['quantity'] for m in history['movements']] == ['12', '15'] and
            [r['revision'] for r in history['policies']] == [3, 2, 1] and history['balance']['onHand'] == '3',
            'Ledger and policy revisions reproduce the displayed stock')
    for n in range(24):
        post(levels, data | {'requestId': uid(), 'warehouse': 'EXT-' + str(n)})
    first = call('a', levels)
    last = call('a', levels + '?after=' + first['next'])
    require(len(first['items']) == 25 and len(last['items']) == 1 and not last['next'] and
            len({p['stock']['id'] for p in first['items'] + last['items']}) == 26,
            'All stock levels can be paged without omitting or repeating a warehouse')
    call('a', assignment, method='PUT', body=grants | {'revision': 2, 'deny': ['inventory.stock.read']})
    require(not call('b', root + '/workspace')['stock'], 'Revoking stock access hides the workspace')
    call('b', card, expected=403)
    call('b', card + '/proposal', expected=403)
    call('b', levels, expected=403)
    session = f"""BEGIN;
        SELECT set_config('craftos.tenant_id','{root[1:]}',true), set_config('craftos.company_id','{company}',true),
               set_config('craftos.actor_id','{owner}',true), set_config('craftos.membership_id','{uid()}',true),
               set_config('craftos.operation','inventory.read',true);
        SELECT 'rows=' || count(*) FROM inventory.stock_entry; ROLLBACK;"""
    counts = [sql(q, role='craftos_host_runtime').stdout.splitlines() for q in (
        session, session.replace(company, south), session.replace('inventory.read', 'purchasing.orders'))]
    require('rows=2' in counts[0] and all('rows=0' in result for result in counts[1:]),
            'The ledger restricts rows by company and operation even for the application connection')

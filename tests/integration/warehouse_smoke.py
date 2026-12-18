from concurrent.futures import ThreadPoolExecutor
from uuid import uuid4

from tenancy_smoke import client


def verify_warehouses(base, accounts, sql, require):
    call = client(base, accounts)

    def uid():
        return str(uuid4())

    def post(path, body, expected=200, account='a'):
        return call(account, path, method='POST', body=body, expected=expected)

    owner, peer = (call(name)['userId'] for name in ('a', 'b'))
    root = '/' + post('', {'name': 'Lagerrechte', 'requestId': uid()}, 201)['id']
    foreign = '/' + post('', {'name': 'Getrennter Betrieb', 'requestId': uid()}, 201, 'b')['id']
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    directory = root + '/organization/companies'
    details = {'legalForm': 'GmbH', 'seat': 'Lübeck'}
    company = post(directory, details | {'revision': 2, 'name': 'Standortwerk'})['selected']['id']
    south = post(directory, details | {'revision': 3, 'name': 'Warenbetrieb'})['selected']['id']
    call('a', directory + '/' + company + '/members/' + peer, method='PUT', body={'revision': 4})
    access = root + '/inventory/access'
    levels = root + '/inventory/companies/' + company + '/levels'
    other = levels.replace(company, south)
    network = levels.removesuffix('/levels') + '/warehouses'
    require(not call('a', network)['branches'], 'An empty company does not invent a branch for stock')
    for revision, code in enumerate(['KIEL', 'OST'], 5):
        org = post(directory + '/' + company + '/branches', {'revision': revision, 'code': code, 'name': 'Lager ' + code})
    north, east = [b['id'] for b in org['selected']['branches']]
    second = post(directory + '/' + south + '/branches', {'revision': 7, 'code': 'SL', 'name': 'Nebenstelle'})
    elsewhere = second['selected']['branches'][0]['id']
    call('b', network, expected=403)
    permissions = root + '/permissions'
    operator = ['catalog.products.read', 'inventory.stock.read', 'inventory.stock.post', 'inventory.levels.edit']
    role = post(permissions + '/roles', {'revision': 0, 'name': 'Lagerdienst', 'permissions': operator})
    membership = role['members'][0]['membershipId']
    assignment = permissions + '/members/' + peer
    grants = {'membershipId': membership, 'revision': 1, 'roleIds': [role['roles'][0]['id']], 'allow': [], 'deny': []}
    call('a', assignment, method='PUT', body=grants)
    call('b', network.replace(company, south), expected=403)
    call('a', network.replace(root, foreign), expected=404)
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
    def entry(place, seq, kind, quantity, vendor=None):
        return {'requestId': uid(), 'sequence': seq, 'kind': kind, 'quantity': str(quantity),
                'placeId': place, 'supplierId': vendor, 'reason': 'Beleg ' + str(seq + 1)}

    legacy = post(levels, data)
    card = levels + '/' + legacy['id']
    moves = card + '/movements'
    opening = entry(None, 0, 'in', 10)
    post(moves, opening)
    require(call('a', network)['unassigned'] == ['HH-01'], 'Legacy account is listed for assignment without losing stock')
    place = {'location': 'A', 'locationName': 'Halle A', 'code': '01', 'name': 'Fach 1'}
    body = {'code': 'HH-01', 'name': 'Hauptlager', 'kind': 'main', 'branchId': north, 'firstPlace': place}
    for bad in ({'branchId': elsewhere}, {'kind': 'vehicle'}, {'kind': 'site'}, {'kind': 'unknown'},
                {'assignment': 'Unerwartet'}, {'firstPlace': None}, {'firstPlace': place | {'name': ' '}}):
        post(network, body | bad, 400)
    post(network, body, 403, 'b')
    main = post(network, body)
    post(network, body, 409)
    require(main['accounts'] == 1 and not call('a', network)['unassigned'] and
            call('a', card)['warehouseId'] == main['id'] and post(moves, opening)['onHand'] == '10',
            'Assigning the code preserves the original movement and idempotent retry')
    wh = network + '/' + main['id']
    first_view = call('a', wh)
    first = first_view['places'][0]['id']
    require(first_view['items'][0]['quantities'] == [{'placeId': first, 'own': '10', 'consignments': []}] and
            call('a', card)['movements'][0]['address']['placeId'] == first,
            'Initial physical placement follows the registered first bin without duplicating quantity')
    post(moves, entry(None, 1, 'out', 1), 400)
    spaces = wh + '/places'
    post(spaces, place, 409)
    post(spaces, place | {'locationName': 'Anderer Ort', 'code': '02'}, 409)
    other_bin = post(spaces, place | {'code': '02', 'name': 'Fach 2'})['id']
    special = post(spaces, place | {'location': 'B', 'locationName': 'Halle B'})['id']
    post(moves, entry(other_bin, 1, 'out', 1), 409)
    post(moves, entry(uid(), 1, 'in', 5), 400)
    require(call('a', wh)['warehouse']['places'] == 3 and call('a', wh)['warehouse']['locations'] == 2,
            'Two locations with independent bins accept repeated local codes and guard local balances')
    kinds = [('outside', 'AUSSEN', east, None), ('vehicle', 'BUS', north, 'K-AB 24'),
             ('site', 'BAU', east, 'Auftrag 552, Halle am Kai')]
    external = None
    for quantity, (kind, code, branch, reference) in enumerate(kinds, 2):
        obj = post(network, body | {'code': code, 'name': 'Lager ' + code, 'kind': kind,
                                    'branchId': branch, 'assignment': reference})
        article = post(levels, data | {'requestId': uid(), 'warehouse': code})
        local = network + '/' + obj['id']
        local_place = call('a', local)['places'][0]['id']
        line = levels + '/' + article['id']
        post(line + '/movements', entry(first, 0, 'in', 5), 400)
        post(line + '/movements', entry(local_place, 0, 'in', quantity))
        view = call('a', local)
        require(view['warehouse']['branch']['id'] == branch and view['warehouse']['assignment'] == reference
                and view['items'][0]['quantities'][0]['own'] == str(quantity),
                f'{kind} warehouse keeps a separate branch, assignment and bin balance')
        if kind == 'outside':
            external = line
            post(moves, entry(local_place, 1, 'in', 5), 400)
    require(len(call('a', network)['warehouses']) == 4 and call('a', card)['balance']['onHand'] == '10',
            'The same variant at four sites cannot move between locations by substituting a place identifier')
    call('a', wh.replace(company, south), expected=404)
    call('a', wh.replace(root, foreign), expected=404)
    call('b', card, expected=404)
    call('b', wh, expected=404)
    call('b', card + '/proposal', expected=404)
    post(moves, entry(first, 1, 'in', 3), 404, 'b')
    require(not call('b', levels)['items'] and not call('b', network)['warehouses'],
            'Company access alone cannot expose or change a managed warehouse')
    rights = wh + '/access'
    who = call('a', rights)[0]
    require(who['member']['membershipId'] == membership and who['access'] == 'none',
            'The user directory is limited to current members of the selected company')
    grant = {'membershipId': membership, 'revision': 0, 'access': 'read', 'reason': 'Standortdienst'}
    call('b', rights, expected=403)
    post(rights, grant, 403, 'b')
    post(rights, grant | {'membershipId': uid()}, 400)
    post(rights, grant)
    post(rights, grant, 409)
    require(len(call('b', levels)['items']) == 1 and not call('b', card)['writable'] and
            not call('b', wh)['warehouse']['writable'], 'Read grant exposes one warehouse in inventory and replenishment')
    call('b', external, expected=404)
    post(moves, entry(first, 1, 'in', 2), 403, 'b')
    post(card + '/policies', policy | {'revision': 1, 'minimum': '3'}, 403, 'b')
    post(rights, grant | {'access': 'book', 'revision': 1})
    posted = post(moves, entry(other_bin, 1, 'in', 2), account='b')
    require(posted['onHand'] == '12' and call('b', card)['writable'], 'A warehouse grant and posting role permit a receipt')
    post(moves, entry(first, 2, 'consign', 8, supplier), 403, 'b')
    post(moves, entry(first, 2, 'consign', 8), 400)
    post(moves, entry(first, 2, 'consign', 8, uid()), 404)
    post(moves, entry(first, 2, 'in', 8, supplier), 400)
    unrelated = post(suppliers, {'number': 'ORT', 'details': address | {'name': 'Ohne Bezugsrecht'}})['id']
    post(moves, entry(first, 2, 'consign', 8, unrelated), 400)
    require(call('a', card)['balance']['sequence'] == 2,
            'Rejected consignment for a missing or unrelated supplier leaves the journal untouched')
    consignment = entry(first, 2, 'consign', 8, supplier)
    receipt = post(moves, consignment)
    require(receipt == post(moves, consignment) and receipt['onHand'] == '12'
            and call('a', card + '/proposal')['stock']['available'] == '12',
            'Eight vendor-owned units are kept out of own stock and replenishment')
    post(moves, consignment | {'placeId': other_bin}, 409)
    post(moves, entry(other_bin, 3, 'take', 1, supplier), 409)
    post(moves, entry(first, 3, 'take', 9, supplier), 409)
    with ThreadPoolExecutor(2) as pool:
        taken = list(pool.map(lambda _: post(moves, entry(first, 3, 'take', 3, supplier), None), range(2)))
    post(moves, entry(first, 4, 'return', 1, supplier))
    after = call('a', wh)['items'][0]
    position = next(p for p in after['quantities'] if p['placeId'] == first)
    require(sorted(taken) == [200, 409] and after['stock']['onHand'] == '15' and position['own'] == '13' and
            position['consignments'] == [{'supplierId': supplier, 'name': 'Hafentechnik', 'number': 'HT', 'quantity': '4'}],
            'One ownership transfer and a supplier return leave 13 owned and four consigned at bin A/01')
    redacted = call('b', wh)['items'][0]
    require('Hafentechnik' not in str(redacted) and supplier not in str(redacted)
            and 'Hafentechnik' not in str(call('b', card)) and 'HT' == call('a', card)['movements'][1]['address']['supplierNumber'],
            'Ledger and physical quantities limit supplier identity to supplier readers')
    hazard = post(levels, data | {'requestId': uid(), 'productId': alternate['id'],
                                  'variantId': alternate['variants'][0]['id']})
    location = levels + '/' + hazard['id']
    safety = location + '/safety'
    permit = spaces + '/' + special + '/permits'
    material = {'number': 'Test-49', 'name': 'Prüfstoff', 'revision': 0, 'reason': 'Testeintrag'}
    sign = {'revision': 1, 'approve': True, 'reason': 'Testfreigabe'}
    decision = safety + '/decisions'
    allow = {'allowed': True, 'reason': 'Abgegrenzter Testplatz', 'revision': 0}
    post(safety, material, 403, 'b')
    post(permit, allow, 403, 'b')
    post(decision, sign, 403, 'b')
    post(safety, material)
    post(decision, sign, 409)
    hazardous = entry(special, 0, 'in', 6)
    book = location + '/movements'
    post(book, hazardous, 409)
    require(not call('a', safety)[0]['reference'] and not call('a', safety)[0]['approved'],
            'A hazard with missing safety information remains visible and cannot be received')
    post(safety, material | {'revision': 1, 'reference': 'S-01'}, 400)
    info = material | {'revision': 1, 'reference': 'Testblatt S-01', 'information': 'Fiktiver Nachweis\nfür Testdaten'}
    post(safety, info)
    post(decision, sign, 409)
    post(decision, sign | {'revision': 2})
    post(book, hazardous, 409)
    post(permit, allow)
    post(permit, allow, 409)
    post(book, hazardous | {'placeId': first}, 409)
    post(book, hazardous)
    post(permit, allow | {'revision': 1, 'allowed': False, 'reason': 'Prüfsperre'})
    post(book, entry(special, 1, 'in', 2), 409)
    line = next(i for i in call('a', wh)['items'] if i['stock']['id'] == hazard['id'])
    record = call('a', location)['movements'][0]['address']
    require(line['stock']['onHand'] == '6' and line['hazard']['approved'] and line['hazard']['reference'] == 'Testblatt S-01'
            and line['hazard']['information'] == info['information']
            and line['quantities'][0]['placeId'] == special and record['safetyRevision'] == 3 and record['permitRevision'] == 1
            and [p['allowed'] for p in call('a', permit)] == [False, True],
            'The bin shows its six units and the exact safety and permit revisions in force at receipt')
    post(permit, allow | {'revision': 2})
    post(safety, info | {'revision': 3, 'reference': 'Testblatt S-02'})
    post(book, entry(special, 1, 'consign', 2, supplier), 409)
    post(book, entry(special, 1, 'out', 2))
    require([p['approved'] for p in call('a', safety)] == [False, True, False, False] and
            call('a', location)['balance']['onHand'] == '4',
            'Amended safety information requires a fresh release without changing the historical decision')
    post(rights, grant | {'access': 'none', 'revision': 2})
    call('b', location, expected=404)
    call('b', safety, expected=404)
    call('b', wh, expected=404)
    call('b', permit, expected=404)
    session = f"""BEGIN;
        SELECT set_config('craftos.tenant_id','{root[1:]}',true), set_config('craftos.company_id','{company}',true),
               set_config('craftos.actor_id','{peer}',true), set_config('craftos.membership_id','{membership}',true),
               set_config('craftos.operation','inventory.read',true);
        SELECT 'rows=' || count(*) FROM inventory.stock_entry;
        SELECT 'accounts=' || count(*) FROM inventory.stock_account;
        SELECT 'policies=' || count(*) FROM inventory.stock_policy; ROLLBACK;"""
    checks = sql(session, role='craftos_host_runtime').stdout.splitlines()
    require('rows=0' in checks and 'accounts=0' in checks and 'policies=0' in checks and not call('b', levels)['items'],
            'A revoked warehouse grant hides account, policy and movement rows at the database and application')

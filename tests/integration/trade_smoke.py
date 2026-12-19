from base64 import b64decode, b64encode
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from uuid import uuid4

from tenancy_smoke import client
from trade_fixture import prepare_trade


def eldanorm():
    def record(*values):
        chars = [' '] * 128
        for start, text in values:
            chars[start:start + len(text)] = text
        return (''.join(chars) + '\r\n').encode('cp850')

    return b''.join((
        record((0, 'V18122026'), (9, 'Elektro 01'), (99, '11000000'), (124, '0196')),
        record((0, 'K0000000000000'), (14, 'Musterhandel'), (44, '0000000000000')),
        record((0, 'A1'), (16, 'DS-12'), (31, 'EL-12'), (46, 'Druckschalter'), (73, 'für Pumpen')),
        record((0, 'B 3EL-12'), (52, '00001'), (59, '010000003100000845EUR01012027'), (117, '0')),
    )) + b'\x1a'


def catalogs(post, root, data, require):
    terms = {'supplierId': data['supplierId'], 'manufacturerId': data['maker'], 'groupId': data['group'],
             'validFrom': '2026-12-19'}
    xml = (Path(__file__).resolve().parents[2] / 'apps/web/public/vorlagen/bmecat-12.xml').read_bytes()

    def find(number, expected=200):
        return post(root + '/catalog/products/find', {
            'kind': 'supplier', 'partner': 'NW', 'number': number}, expected)

    def upload(contents):
        return terms | {'content': b64encode(contents).decode()}

    for profile, original, number, maker, name, invalid, code in [
        ('eldanorm', eldanorm(), 'EL-12', 'DS-12', 'Druckschalter für Pumpen', eldanorm()[:-131], 'elda-length'),
        ('bmecat', xml, 'BM-210', 'EV-210', 'Eckventil 1/2 Zoll', xml.replace(b'4.80', b'-1.0'), 'bme-price')
    ]:
        path = root + '/transfers/' + profile
        body = upload(original)
        post(path + '/preview', body, 403, 'b')
        post(path + '/preview', body | {'listDiscount': '5'}, 400)
        plan = post(path + '/preview', body)
        require(plan['format'].lower().startswith(profile) and plan['origin'] == 'Musterhandel' and
                plan['ticket'] and not plan['issues'] and plan['review']['items'][0]['article']['unit'] ==
                ('PCE' if profile == 'eldanorm' else 'C62'), profile + ' validates the source and units')
        find(number, 404)
        command = {'file': body, 'ticket': plan['ticket'], 'confirmed': True}
        post(path + '/commit', command | {'confirmed': False}, 400)
        post(root + '/transfers/datanorm/commit', command, 409)
        post(path + '/commit', command | {'file': upload(invalid)}, 409)
        result = post(path + '/commit', command)
        found = find(number)
        require(found['product']['name'] == name and found['makerNumber'] == maker and result['committed'] and
                found['suppliers'] == [{'supplier': 'NW', 'number': number}] and
                (result['effective'] == '2027-01-01' if profile == 'eldanorm' else
                 result['review']['items'][1]['unitNet'] == '0.48'), profile + ' preserves identity and price basis')
        rejected = post(path + '/preview', upload(invalid))
        require(not rejected['ticket'] and rejected['issues'][0]['code'] == code and
                not post(path + '/preview', body)['ticket'] and find(number) == found,
                profile + ' rejects incomplete or invalid data without replacing the item')
    for file, issue in [
        (xml.replace(
            b'<BMECAT ', b'<!DOCTYPE BMECAT [<!ENTITY x SYSTEM "file:///denied">]><BMECAT '), 'bme-xml'),
        (xml.replace(b'<SUPPLIER>', b'<SUPPLIER><SUPPLIER_ID type="buyer_specific">KL</SUPPLIER_ID>'),
         'supplier-conflict'),
        (xml.replace(b'Eckventil', b'Thermostat'), 'article-conflict')
    ]:
        bad = post(root + '/transfers/bmecat/preview', upload(file))
        require(not bad['ticket'] and bad['issues'][0]['code'] == issue, 'BMEcat blocks ' + issue)
    require(find('BM-210')['product']['name'] == 'Eckventil 1/2 Zoll', 'BMEcat conflict preserves the original item')


def verify_trade(base, accounts, require):
    call = client(base, accounts)
    data = prepare_trade(call, 'Testanschlüsse am Artikel')
    root = '/' + data['tenantId']
    office = data['office']
    services = root + '/trade/products/' + data['product']
    endpoint = services + '/requests'
    supplier = data['supplierId']
    query = {'supplierId': supplier, 'companyId': data['company'], 'test': True, 'profile': 'omd'}

    def post(path, body, expected=200, account='a'):
        return call(account, path, method='POST', body=body, expected=expected)

    def demands():
        return call('a', office + '/board')['open']['items']

    call('b', services, expected=403)
    options = call('a', services)['links']
    require(len(options) == 1 and options[0]['article'] == 'IDS-22' and
            {r['id'] for r in options[0]['routes'] if r['local'] and r['release']} ==
            {'omd', 'open', 'shk', 'ugl', 'oci', 'opd'}, 'Only the mapped supplier appears with six test adapters')
    post(endpoint, query, 403, 'b')
    post(endpoint, query, 401, None)
    for change, code in [({'test': False}, 403), ({'url': 'https://example.invalid'}, 400),
                         ({'supplierId': data['other']}, 404), ({'profile': 'opd'}, 400),
                         ({'profile': 'unknown'}, 400), ({'variantId': data['variant']}, 400)]:
        post(endpoint, query | change, code)
    other = '/' + post('', {'name': 'Getrennter Testanschluss', 'requestId': str(uuid4())}, 201)['id']
    post(endpoint.replace(root, other), query, 404)
    result = post(endpoint, query)
    item = result['product']
    require(result['test'] and result['reference'] == 'IDS-22' and result['status'] == 'received' and
            item['manufacturerPid'] == '22' and item['supplierPid'] == result['reference'] and
            'EPDM' in item['dataSheet'] and b'<svg' in b64decode(item['drawing'], validate=True) and
            len(item['parts']) == 3 and item['parts'][1]['number'] == 'DR-12',
            'Open Masterdata maps identifiers, sheet, exploded drawing and replacement parts to V-22')
    partial = post(endpoint, query | {'scenario': 'missing'})['product']
    require(partial['drawing'] is None and partial['dataSheet'] == item['dataSheet'],
            'A missing drawing leaves the other product data intact')
    for profile, number, server in [('shk', '4711', 'SHK-TEST'), ('open', '4812', 'OPEN-TEST')]:
        reply = post(endpoint, query | {'profile': profile})
        require(reply['test'] and reply['status'] == 'received' and reply['reference'] == number and
                reply['company']['server'] == server and reply['company']['id'] == number and
                reply['company']['postalCode'] == '24103', profile + ' returns the associated directory entry')
    for profile in ('omd', 'ugl', 'oci', 'opd'):
        request = query | {'profile': profile, 'scenario': 'unknown'}
        if profile == 'opd':
            request['variantId'] = data['variant']
        blocked = post(endpoint, request)
        require(blocked['status'] == 'blocked' and blocked['product'] is None and blocked['cart'] is None,
                profile + ' rejects a foreign product reference')
    require(not demands(), 'No demand before explicit adoption')
    tickets = []
    for profile, quantity, net in [('ugl', '3', '12.60'), ('oci', '4', '13.00'), ('opd', '2', '16.50')]:
        request = query | {'profile': profile}
        if profile == 'opd':
            request['variantId'] = data['variant']
        response = post(endpoint, request)
        draft = response['cart']
        line, = draft['review']['items']
        require(response['test'] and response['status'] == 'review' and draft['digest'] and
                line['quote']['quantity'] == quantity and line['net'] == net and
                line['article']['variant']['id'] == data['variant' if profile == 'opd' else 'standard'] and
                len(demands()) == len(tickets), profile + ' previews quantity, variant and total without saving')
        save = services + '/demands'
        body = {'ticket': draft['digest'], 'neededBy': '2030-01-02', 'warehouse': 'hz-01', 'confirmed': True}
        post(save, body | {'confirmed': False}, 400)
        post(save, body | {'ticket': draft['digest'] + 'X'}, 409)
        post(save.replace(root, other), body, 409)
        post(save, body, 409, 'b')
        with ThreadPoolExecutor(2) as pool:
            first, replay = pool.map(lambda _: post(save, body), range(2))
        tickets.append(draft['digest'])
        actual, = [d for d in demands() if d['id'] in first]
        require(first == replay and len(demands()) == len(tickets) and actual['quantity'] == quantity and
                actual['shopSource']['protocol'] == response['standard'] and
                actual['shopSource']['reference'] == response['reference'],
                profile + ' records one identifiable demand, including on simultaneous retries')
        post(save, body | {'warehouse': 'HZ-02'}, 409)
    require(len(call('a', office + '/board')['orders']['items']) == 1, 'No additional order placed by an adapter')
    catalogs(post, root, data, require)
    reference = verify_edi(call, post, root, data, require)
    return tickets + [data['tenantId'], reference, 'DR-12', 'BM-210']


def verify_edi(call, post, root, data, require):
    order = data['office'] + '/orders/' + data['order']
    edi = root + '/trade/companies/' + data['company'] + '/orders/' + data['order'] + '/edi'
    dispatch = {'supplierId': data['supplierId'], 'revision': 1, 'sequence': 2, 'confirmed': True}
    call('b', edi, expected=403)
    route = call('a', edi)
    require(route['local'] and route['standard'] == 'EDIFACT D.01B' and route['release'],
            'Only an authorized tester sees the EDI test profile')
    post(edi + '/dispatch', dispatch, 403, 'b')
    post(edi + '/dispatch', dispatch | {'confirmed': False}, 400)
    post(edi + '/dispatch', dispatch | {'supplierId': data['other']}, 409)
    sent = post(edi + '/dispatch', dispatch)
    transmission = sent['transmission']
    ref = transmission['reference']
    require(sent['events'][0]['edi']['state'] == 'sent' and ref.startswith('EDI') and
            'ORDERS:D:01B:UN' in transmission['payload'] and 'BGM+220+' + ref + '+9' in transmission['payload'] and
            "LIN+1++IDS-22:SA'QTY+21:3:PCE'" in transmission['payload'],
            'EDIFACT dispatch records the approved revision and its items in the test mailbox')
    query = dispatch | {'sequence': 3, 'reference': ref}
    post(edi + '/answer', query | {'reference': 'OTHER'}, 409)
    post(order + '/replies', {'supplierId': data['supplierId'], 'sequence': 3, 'revision': 1,
                              'reference': ref, 'decision': 'confirmed', 'message': 'Manuell'}, 409)
    pending = post(edi + '/answer', query | {'scenario': 'unknown'})
    last = pending['events'][0]
    require(last['status'] == 'sent' and last['edi']['state'] == 'clarify' and last['edi']['order'] != ref and
            last['edi']['response'] and pending['transmission'] == transmission,
            'An unmatched ORDRSP is held for clarification and cannot confirm the order')
    query['sequence'] = 4
    post(edi + '/answer', query | {'scenario': 'unknown'}, 409)
    post(edi + '/answer', query, 403, 'b')
    confirmed = post(edi + '/answer', query)
    final = call('a', order)
    require(final == confirmed and final['events'][0]['status'] == 'confirmed' and
            final['events'][0]['edi']['state'] == 'processed' and final['events'][0]['edi']['order'] == ref and
            final['events'][1] == last and len(final['events']) == 5,
            'A matching ORDRSP confirms exactly one revision and preserves the clarification trail')
    post(edi + '/answer', query, 409)
    second = post(data['office'] + '/orders', {
        'requestId': str(uuid4()), 'orderDate': '2027-01-02',
        'demandIds': [d['id'] for d in call('a', data['office'] + '/board')['open']['items']]})
    other_order = data['office'] + '/orders/' + second['id']
    post(other_order + '/approvals', {'sequence': 1, 'revision': 1, 'net': second['versions'][0]['net'],
                                     'reason': 'Lieferantentest'})
    second_edi = edi.replace(data['order'], second['id'])
    sent_again = post(second_edi + '/dispatch', dispatch)
    master = root + '/purchasing/suppliers/' + data['supplierId']
    current = call('a', master)['versions'][0]
    post(master, {'revision': current['revision'], 'reason': 'Betriebsruhe',
                  'details': current['details'] | {'active': False}})
    post(second_edi + '/answer', dispatch | {'sequence': 3, 'reference': sent_again['transmission']['reference']}, 409)
    require(call('a', other_order)['events'] == sent_again['events'],
            'A deactivated supplier cannot supply an EDI answer')
    return ref

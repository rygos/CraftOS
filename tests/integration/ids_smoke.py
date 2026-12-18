from concurrent.futures import ThreadPoolExecutor
from json import loads
from urllib.error import HTTPError
from urllib.request import build_opener, ProxyHandler, Request
from uuid import uuid4

from tenancy_smoke import client


BASKET = """<Warenkorb xmlns="http://www.itek.de/Shop-Anbindung/Warenkorb/">
<WarenkorbInfo><Date>2026-12-18</Date><Time>13:52:03</Time>
<RueckgabeKZ>Warenkorbrückgabe</RueckgabeKZ><Version>2.5</Version></WarenkorbInfo>
<Order><OrderInfo><ModeOfShipment>Lieferung</ModeOfShipment><Cur>EUR</Cur></OrderInfo><SupplierInfo><IDNo>NW</IDNo></SupplierInfo>
<OrderItem><ArtNo>IDS-15</ArtNo><Qty>5.50</Qty><QU>MTR</QU>
<Kurztext>Kupferrohr 15 mm</Kurztext><NetPrice>87.45</NetPrice><PriceBasis>25</PriceBasis>
<Hinweis>Bitte Längen prüfen</Hinweis></OrderItem>
<OrderItem><ArtNo>IDS-22</ArtNo><Qty>2</Qty><QU>PCE</QU>
<Kurztext>Eckventil 22 mm</Kurztext><NetPrice>6.30</NetPrice></OrderItem>
</Order></Warenkorb>"""


def prepare_ids(call, name):
    def post(path, body, expected=200):
        return call('a', path, method='POST', body=body, expected=expected)

    tenant = post('', {'name': name, 'requestId': str(uuid4())}, 201)['id']
    peer = call('b')['userId']
    root = '/' + tenant
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    companies = root + '/organization/companies'
    company = post(companies, {'name': 'Haus & Wärme GmbH', 'seat': 'Kiel', 'legalForm': 'GmbH',
                                'revision': 2})['selected']['id']
    call('a', companies + '/' + company + '/members/' + peer, method='PUT', body={'revision': 3})
    rights = root + '/permissions'
    member = call('a', rights)['members'][0]
    call('a', rights + '/members/' + peer, method='PUT', body={
        'membershipId': member['membershipId'], 'revision': 0, 'roleIds': [], 'deny': [],
        'allow': ['purchasing.suppliers.read', 'purchasing.agreements.read', 'catalog.products.read',
                  'purchasing.orders.read', 'purchasing.orders.approve']})
    path = root + '/purchasing'
    office = path + '/companies/' + company
    address = {'name': 'Nordwerk Haustechnik', 'street': 'Steg 7', 'city': 'Kiel', 'postalCode': '24103',
               'country': 'de', 'email': 'lager@example.invalid', 'active': True}
    supplier = post(path + '/suppliers', {'number': 'NW', 'details': address})['id']
    other = post(path + '/suppliers', {'number': 'KL', 'details': address | {'name': 'Küstenlager'}})['id']
    post(path + '/suppliers', {'number': 'ALT', 'details': address | {'name': 'Alte Werft', 'active': False}})
    post(office + '/limit', {'revision': 0, 'amount': '250', 'reason': 'Einkauf im Lager'})
    post(office + '/suppliers/' + supplier + '/agreements', {
        'reference': 'RV-203', 'revision': 0, 'validFrom': '2026-01-01', 'validThrough': '2030-12-31',
        'discount': '10', 'terms': 'Lieferung frei Haus', 'withdrawn': False, 'reason': 'Jahresvertrag'})
    catalog = root + '/catalog'
    maker = post(catalog + '/manufacturers', {'number': 'FE', 'name': 'Feinwerk'})['id']
    group = post(catalog + '/groups', {'number': 'LEIT', 'name': 'Rohrsysteme'})['id']
    for number, item, article, unit in [('15', 'K-15', 'Kupferrohr 15 mm', 'MTR'),
                                        ('22', 'V-22', 'Eckventil 22 mm', 'PCE')]:
        product = post(catalog + '/products', {'number': item, 'name': article, 'manufacturerId': maker,
                       'groupId': group, 'makerNumber': number, 'features': [],
                       'suppliers': [{'supplier': 'NW', 'number': 'IDS-' + number}]})
        post(catalog + '/variants/' + product['variants'][0]['id'] + '/pricing/basis',
             {'unit': unit, 'currency': 'EUR'})
    return {'tenantId': tenant, 'company': company, 'supplierId': supplier, 'office': office, 'other': other}


def send_back(url, origin, content=BASKET, extra='', truncated=False):
    boundary = 'craftos' + uuid4().hex
    field = f'--{boundary}\r\nContent-Disposition: form-data; name="warenkorb"\r\n\r\n'
    data = field + content + '\r\n'
    if extra:
        data += field + extra + '\r\n'
    if not truncated:
        data += f'--{boundary}--\r\n'
    req = Request(url, method='POST', data=data.encode(),
                  headers={'Origin': origin, 'Content-Type': 'multipart/form-data; boundary=' + boundary,
                           'Sec-Fetch-Site': 'cross-site'})
    try:
        result = build_opener(ProxyHandler({})).open(req, timeout=5)
    except HTTPError as error:
        result = error
    with result:
        if result.headers.get('Cache-Control') != 'no-store' or result.read():
            raise RuntimeError('IDS callback must not expose any data')
        return result.status


def verify_ids(base, accounts, require):
    call = client(base, accounts)
    data = prepare_ids(call, 'Warenkorbprüfung')
    office = data['office']
    path = office + '/ids'
    supplier = {'supplierId': data['supplierId']}

    def start():
        session = call('a', path, method='POST', origin=base, body=supplier)
        if session['shopUrl'] is not None or not session['hookUrl'].startswith(base + '/api/v1/ids/return/'):
            raise RuntimeError('Expected only the local IDS shop')
        return path + '/' + session['id'], session['hookUrl']

    def empty():
        board = call('a', office + '/board')
        return not board['open']['items'] and not board['orders']['items']

    call('b', path, method='POST', origin=base, body=supplier, expected=403)
    call('a', path, method='POST', origin=base, body=supplier | {'shopUrl': base}, expected=400)
    call('a', path, method='POST', body=supplier, expected=403)
    check, address = start()
    private_values = [address[-64:], 'Bitte Längen prüfen', 'Warenkorbprüfung']
    other = call('a', method='POST', body={'name': 'Ferner Einkauf', 'requestId': str(uuid4())}, expected=201)
    call('a', check.replace(data['tenantId'], other['id']), expected=404)
    call('a', check.replace(data['company'], str(uuid4())), expected=404)
    call('b', check, expected=404)
    require(start() == (check, address) and call('a', check)['review'] is None and empty(),
            'Only the same login, tenant, company and supplier can resume the open IDS session')
    require(send_back(address, base, truncated=True) == 400,
            'An incomplete multipart return is rejected without disclosing data or consuming the session')
    require(send_back(address[:-64] + '0' * 64, base) == 404 and
            send_back(address, 'https://other.invalid') == 404 and
            send_back(address, base, extra=BASKET) == 400 and send_back(address + '?x=1', base) == 400,
            'No IDS draft for a missing token, wrong shop origin, ambiguous fields or query')
    for before, after in [('5.50', '0'), ('6.30', '-7'), ('NW', 'KL'), ('EUR', 'GBP'),
                          ('<Order>', '<Order><Tenant>other</Tenant>')]:
        require(send_back(address, base, BASKET.replace(before, after)) == 400,
                'IDS rejects a malformed or unbound return without consuming the session')
    require(call('a', check)['review'] is None and empty(), 'Invalid returns do not create an IDS draft or demand')
    with ThreadPoolExecutor(max_workers=2) as pool:
        results = list(pool.map(lambda _: send_back(address, base), range(2)))
    require(sorted(results) == [204, 404], 'Exactly one simultaneous shop callback succeeds')
    draft = call('a', check)
    lines = draft['review']['items']
    require(draft['issued'] == '2026-12-18' and draft['digest'] and draft['review']['total'] == '31.84' and
            [(r['article']['number'], r['quote']['supplierItem'], r['quote']['quantity'], r['quote']['unit'],
              r['net']) for r in lines] == [('K-15', 'IDS-15', '5.5', 'MTR', '19.24'),
                                         ('V-22', 'IDS-22', '2', 'PCE', '12.60')] and
            lines[0]['quote']['notice'] == 'Bitte Längen prüfen' and empty(),
            'The IDS review matches both supplier references, quantities and units without ordering')
    accept = supplier | {'confirmed': True, 'digest': draft['digest'], 'warehouse': 'hz-01', 'neededBy': '2028-01-02'}
    save = check + '/demands'
    for change in [{'digest': 'stale'}, {'supplierId': data['other']}, {'confirmed': False}]:
        call('a', save, method='POST', body=accept | change, expected=409)
    call('a', save, method='POST', body=accept | {'net': '1'}, expected=400)
    call('a', save, method='POST', body=accept | {'warehouse': ''}, expected=400)
    call('a', save.replace(data['tenantId'], other['id']), method='POST', body=accept, expected=404)
    call('b', save, method='POST', body=accept, expected=404)
    require(empty(), 'Tampering, stale review, wrong account or tenant cannot persist any shopping cart positions')
    ids = call('a', save, method='POST', body=accept)
    require(len(ids) == 2 and len(set(ids)) == 2 and call('a', save, method='POST', body=accept) == ids and
            call('a', check)['demandIds'] == ids, 'A lost response can be recovered without creating any duplicates')
    call('a', save, method='POST', body=accept | {'warehouse': 'HZ-02'}, expected=409)
    board = call('a', office + '/board')
    require(not board['orders']['items'] and {d['id'] for d in board['open']['items']} == set(ids) and
            all(d['warehouse'] == 'HZ-01' and d['shopSource']['cartId'] == check.split('/')[-1]
                for d in board['open']['items']), 'Approval of the cart records only two identifiable demands')
    order = call('a', office + '/orders', method='POST', body={
        'requestId': str(uuid4()), 'orderDate': '2027-01-01', 'demandIds': ids})
    version = order['versions'][0]
    require(order['events'][0]['status'] == 'draft' and not order['transmission'] and
            version['agreement']['discount'] == '10.00' and version['net'] == '31.84',
            'Only a separate action prepares an unapproved order and IDS net prices avoid a second discount')

    single = office + '/orders/' + order['id']
    call('a', single + '/approvals', method='POST', body={
        'sequence': 1, 'revision': 1, 'net': '31.84', 'reason': 'Warenkorb geprüft'})
    sent = call('a', single + '/transmissions', method='POST', body=supplier | {
        'sequence': 2, 'revision': 1, 'confirmed': True})
    payload = loads(sent['transmission']['payload'])
    require(payload['discount'] is None and all(r['discount'] is None for r in payload['lines']) and
            {r['article']: (r['shopNet'], r['priceBasis']) for r in payload['lines']} ==
            {'IDS-15': ('87.45', '25'), 'IDS-22': ('6.30', '1')} and
            'Bitte Längen prüfen' not in sent['transmission']['payload'],
            'A separate approved test delivery preserves price bases and excludes internal shop notes')

    for problem, content in [('price', BASKET.replace('<NetPrice>87.45</NetPrice>', '')),
                             ('article', BASKET.replace('IDS-15', 'UNKNOWN')),
                             ('basis', BASKET.replace('MTR', 'PCE'))]:
        check, address = start()
        require(send_back(address, base, content) == 204, 'Valid IDS return with a review issue')
        draft = call('a', check)
        require(not draft['digest'] and draft['review']['total'] is None and
                draft['review']['items'][0]['problem'] == problem, 'Blocked IDS review for ' + problem)
        call('a', check + '/demands', method='POST', body=accept, expected=409)
        call('a', check, method='DELETE', expected=204)
        call('a', check, expected=404)

    check, address = start()
    call('a', check, method='DELETE', expected=204)
    require(send_back(address, base) == 404, 'Cancelled sessions cannot receive an IDS cart')
    check, address = start()
    require(send_back(address, base) == 204, 'Received a fresh IDS review before a supplier change')
    draft = call('a', check)
    master = '/' + data['tenantId'] + '/purchasing/suppliers/' + data['supplierId']
    current = call('a', master)['versions'][0]
    call('a', master, method='POST', body={'revision': current['revision'], 'reason': 'Betriebsruhe',
         'details': current['details'] | {'active': False}})
    call('a', check + '/demands', method='POST', body=accept | {'digest': draft['digest']}, expected=409)
    require(not call('a', office + '/board')['open']['items'], 'The final IDS check rejects a deactivated supplier')
    return private_values

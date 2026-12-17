"""Exercise packaging, dated prices and immutable supplier updates through the actual API."""
from concurrent.futures import ThreadPoolExecutor
from urllib.parse import urlencode
from uuid import uuid4

from tenancy_smoke import client


def verify_pricing(base, accounts, sql, require):
    call = client(base, accounts)
    peer = call('b')['userId']

    def tenant(account):
        return '/' + call(account, method='POST', expected=201,
                          body={'requestId': str(uuid4()), 'name': 'Preise'})['id']

    root, other = tenant('a'), tenant('b')
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    member = call('a', root + '/permissions')['members'][0]
    catalog = root + '/catalog'

    def post(path, body, expected=200, actor='a'):
        return call(actor, path, method='POST', body=body, expected=expected)

    def allow(rev, *permissions):
        call('a', root + '/permissions/members/' + peer, method='PUT', body={
            'membershipId': member['membershipId'], 'revision': rev, 'roleIds': [],
            'allow': ['catalog.products.read', *permissions], 'deny': []})

    maker = post(catalog + '/manufacturers', {'number': 'M', 'name': 'Hersteller'})['id']
    group = post(catalog + '/groups', {'number': 'G', 'name': 'Gruppe'})['id']

    def variant(code):
        item = post(catalog + '/products', {'number': code, 'name': 'Rohr ' + code,
                    'groupId': group, 'manufacturerId': maker, 'makerNumber': code,
                    'suppliers': [{'supplier': 'S1', 'number': 'S-' + code}, {'supplier': 'S2', 'number': 'S-' + code}]})
        return item['variants'][0]['id']

    vid, second = variant('R-01'), variant('R-02')
    path = catalog + '/variants/' + vid + '/pricing'
    path2 = catalog + '/variants/' + second + '/pricing'
    basis = {'unit': 'm', 'currency': 'EUR'}
    pack = {'code': 'ring', 'factor': '12.5'}
    post(path + '/packs', pack, 409)
    post(path + '/basis', basis | {'currency': 'ZZZ'}, 400)
    post(path + '/basis', basis | {'tenantId': other[1:]}, 400)
    data = post(path + '/basis', basis)
    post(path + '/basis', basis, 409)
    post(path2 + '/basis', basis)
    require(data['unit'] == 'M' and data['packs'] == [{'code': 'M', 'factor': '1'}] and
            data['rights']['importPurchase'], 'One fixed currency and an exact base unit per variant')
    for invalid in ('0', '-1', '0.0000001', '1,5', None):
        post(path + '/packs', pack | {'factor': invalid}, 400)
    post(path + '/packs', pack | {'factor': 0.1}, 400)
    post(path + '/packs', pack)
    post(path + '/packs', pack | {'factor': '24'}, 409)
    options = post(path + '/packs', {'code': 'KARTON', 'factor': '50'})
    require(len(options['packs']) == 3 and options['packs'][-1] == {'code': 'RING', 'factor': '12.5'},
            'A second package cannot redefine the factor of an existing package')
    terms = {'amount': '50.0000', 'currency': 'EUR', 'pack': 'ring', 'quantity': 2, 'discount': '10',
             'validFrom': '2026-01-01'}
    purchase = {'kind': 'purchase', 'supplier': 'S1', 'revision': 0, 'terms': terms, 'reason': 'Ausgabe A'}
    sale = {'kind': 'sale', 'revision': 0, 'terms': terms | {'pack': 'M', 'amount': '3', 'quantity': 1,
            'discount': '0'}, 'reason': 'Basis'}
    publish = path + '/editions'
    buy_history = path + '/history?kind=purchase&supplier=S1'
    sale_history = path + '/history?kind=sale'

    def compare(on, kind='purchase', expected=200, actor='a'):
        return call(actor, path + '/compare?' + urlencode({'on': on, 'kind': kind}), expected=expected)

    for invalid in ({'amount': '1.00001'}, {'amount': 4.25}, {'quantity': 0}, {'quantity': 80001},
                    {'pack': 'PAL'}, {'discount': '100'}, {'validFrom': '0001-01-01'}, {'currency': 'CHF'}):
        post(publish, purchase | {'terms': terms | invalid}, 400)
    post(publish, purchase | {'supplier': 'S3'}, 404)
    post(publish, sale | {'supplier': 'S1'}, 400)
    original = post(publish, purchase)
    post(publish, purchase, 409)
    second_price = post(publish, purchase | {'supplier': 'S2', 'terms': terms | {
        'amount': '87.5', 'pack': 'KARTON', 'quantity': 1, 'discount': '0'}})
    sell = post(publish, sale)
    require(original['unitNet'] == '1.8' and original['netAmount'] == '45' and original['baseQuantity'] == '25' and
            second_price['unitNet'] == '1.75' and compare('2026-01-01')['items'] == [second_price, original] and
            compare('2025-12-31')['items'] == [] and compare('2026-01-01', 'sale')['items'] == [sell],
            'Two rings and one carton compare by discounted price per metre, independent of sales prices')

    allow(0, 'catalog.sale.read')
    require(not call('b', path)['rights']['readPurchase'] and not call('b', path)['suppliers'] and
            call('b', sale_history)['items'] == [sell], 'Sales readers can inspect the sale without purchase terms')
    call('b', buy_history, expected=403)
    compare('2026-01-01', expected=403, actor='b')
    post(publish, purchase, 403, 'b')
    post(publish, sale, 403, 'b')
    post(path + '/packs', pack, 403, 'b')
    call('b', other + path[len(root):], expected=404)
    allow(1, 'catalog.purchase.read', 'catalog.purchase.edit')
    call('b', sale_history, expected=403)
    post(publish, sale, 403, 'b')
    post(publish, purchase | {'revision': 1, 'terms': terms | {'validFrom': '2025-12-21'}}, 409)
    imports = catalog + '/pricing/imports'
    new = terms | {'amount': '40', 'validFrom': '2026-06-01', 'discount': '0'}
    line = {'number': 'S-R-01', 'variantCode': 'STD', 'terms': new}
    extra = {'number': 'S-R-02', 'variantCode': 'STD', 'terms': new | {'pack': 'M', 'quantity': 1}}
    feed = {'requestId': str(uuid4()), 'supplier': 'S1', 'reference': 'Sommer', 'lines': [line, extra]}
    post(imports, feed, 403, 'b')
    allow(2, 'catalog.purchase.read', 'catalog.purchase.edit', 'catalog.purchase.import')
    post(imports, feed | {'lines': []}, 400, 'b')
    post(imports, feed | {'lines': [line, None]}, 400, 'b')
    post(imports, feed | {'lines': [line] * 51}, 400, 'b')
    post(imports, feed | {'lines': [line, line]}, 409, 'b')
    post(imports, feed | {'lines': [line, extra | {'variantCode': 'NEIN'}]}, 404, 'b')
    post(imports, feed | {'lines': [line, extra | {'terms': new}]}, 400, 'b')
    require(call('a', buy_history)['items'] == [original], 'An invalid list never publishes a partial price')
    receipt = post(imports, feed, actor='b')
    require(len(receipt['priceIds']) == 2 and post(imports, feed, actor='b') == receipt,
            'One supplier list maps external numbers and variant codes exactly once')
    post(imports, feed | {'reference': 'Andere Liste'}, 409, 'b')
    post(imports, feed | {'requestId': str(uuid4()), 'lines': [line | {'terms': terms}]}, 409, 'b')
    future, past = call('a', buy_history)['items']
    require(past == original and future['revision'] == 2 and future['importId'] == feed['requestId'] and
            future['id'] in receipt['priceIds'] and compare('2026-05-31')['items'] == [second_price, past] and
            compare('2026-06-01')['items'] == [future, second_price] and future['unitNet'] == '1.6',
            'Validity automatically switches the cheapest supplier without rewriting historical prices')
    require(call('a', path2 + '/history?kind=purchase&supplier=S1')['items'][0]['id'] in receipt['priceIds'],
            'A list addresses the correct second article without sharing packaging factors')
    refresh = sale | {'revision': 1, 'reason': 'Nachtrag'}
    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(lambda value: post(publish, refresh | {'terms': sale['terms'] | {'amount': value}},
                                                   None), ['3.10', '3.20']))
    require(sorted(results) == [200, 409] and call('a', sale_history)['items'][-1] == sell and
            compare('2026-01-01', 'sale')['items'][0]['revision'] == 2,
            'Concurrent price updates cannot silently replace each other, even on the same effective date')
    for revision in range(2, 27):
        post(publish, refresh | {'revision': revision, 'reason': 'Nachtrag ' + str(revision)})
    first = call('a', sale_history)
    last = call('a', sale_history + '&beforeRevision=' + str(first['beforeRevision']))
    require([p['revision'] for p in first['items'] + last['items']] == list(range(27, 0, -1)) and
            last['beforeRevision'] is None, 'Revision cursor returns 27 immutable editions exactly once')
    allow(3, 'catalog.products.edit')
    call('b', sale_history, expected=403)
    post(imports, feed, 403, 'b')
    post(publish, purchase, 403, 'b')
    result = sql(f"""SELECT set_config('craftos.tenant_id','{root[1:]}',false),
                    set_config('craftos.actor_id','{peer}',false),
                    set_config('craftos.membership_id','{member['membershipId']}',false),
                    set_config('craftos.operation','catalog.read',false),
                    set_config('craftos.price_scope','sale',false);
                    SELECT count(*) FROM catalog.price_edition WHERE kind='purchase';
                    SELECT count(*) FROM catalog.price_edition WHERE kind='sale';
                    SELECT count(*) FROM catalog.price_import""", 'craftos_host_runtime')
    require([line for line in result.stdout.splitlines() if line.isdigit()] == ['0', '27', '0'],
            'The sale database scope cannot read purchase records or supplier imports')

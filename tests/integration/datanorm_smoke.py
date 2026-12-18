from base64 import b64encode
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from uuid import uuid4

from tenancy_smoke import client


def verify_datanorm(base, accounts, require):
    call = client(base, accounts)

    def post(path, body, expected=200, account='a'):
        return call(account, path, method='POST', body=body, expected=expected)

    def make(name):
        return '/' + post('', {'name': name, 'requestId': str(uuid4())}, 201)['id']

    root, other = make('Preislisten'), make('Anderer Katalog')
    peer = call('b')['userId']
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    catalog, path = root + '/catalog', root + '/transfers/datanorm'
    supplier_path = root + '/purchasing/suppliers'
    address = {'name': 'Werkhaus', 'street': 'Steg 7', 'city': 'Kiel', 'postalCode': '24103',
               'country': 'de', 'email': 'lager@example.invalid', 'active': True}
    supplier = {'number': 'WH', 'details': address}
    directory = {'name': 'Installation', 'number': 'I-53'}
    terms = {'supplierId': post(supplier_path, supplier)['id'], 'validFrom': '2026-12-18',
             'manufacturerId': post(catalog + '/manufacturers', {'number': 'M', 'name': 'Nordwerk'})['id'],
             'groupId': post(catalog + '/groups', directory)['id']}
    files = Path(__file__).resolve().parents[2] / 'apps/web/public/vorlagen'
    v4, v5 = ((files / f'datanorm-{v}.001').read_bytes() for v in (4, 5))

    def source(data, **options):
        return terms | {'content': b64encode(data).decode()} | options

    def preview(data, expected=200):
        return post(path + '/preview', data, expected)

    def confirm(data, plan, expected=200, target=path):
        return post(target + '/commit', {'file': data, 'ticket': plan['ticket'], 'confirmed': True}, expected)

    def find(number, expected=200):
        return post(catalog + '/products/find', {'kind': 'supplier', 'partner': 'WH', 'number': number}, expected)

    def history(number):
        article = find(number)
        variant = article['variants'][0]['id']
        return call('a', catalog + '/variants/' + variant + '/pricing/history?kind=purchase&supplier=WH')['items']

    request = source(v4, listDiscount='12.5')
    post(path + '/preview', request, 403, 'b')
    post(path + '/preview', request, 401, None)
    preview(request | {'tenantId': other[1:]}, 400)
    preview(source(b'x' * (4 * 1024 * 1024 + 1)), 400)
    preview(source(b''), 400)
    alien = post(other + '/purchasing/suppliers', supplier)
    preview(request | {'supplierId': alien['id']}, 404)
    preview(request | {'groupId': post(other + '/catalog/groups', directory)['id']}, 404)
    preview(request | {'rates': [{'group': 'R2', 'discount': '7'}]}, 400)
    preview(request | {'rates': [{'group': 'R1', 'discount': '7'}] * 2}, 400)

    rates = [{'group': str(i), 'discount': '7.5'} for i in range(3000)]
    rows = [f'A;N;TEST-{i};00;Rohr;;1;0;STK;100;{i};100;;'.encode() for i in range(3000)]
    bulk = source(b'\n'.join([v4.splitlines()[0], *rows]), rates=rates)
    last = preview(bulk)['review']['items'][-1]
    require(last['internalNumber'] == 'TEST-2999' and last['unitNet'] == '0.925',
            'Every article can have its own discount group, including the last article at the configured limit')
    preview(bulk | {'rates': rates + [{'group': '3000', 'discount': '1'}]}, 400)
    find('TEST-2999', 404)

    for data, line, code in ((v4.replace(b'04EUR', b'06EUR'), 1, 'version'),
                             (v5.replace(b'V;050;', b'V;070;'), 1, 'version'),
                             (v4[:121] + v4[122:], 1, 'length'),
                             (v4 + b'A;N;private-marker;\n', 4, 'length'),
                             (v5.replace(b'E;5;', b'E;4;'), 5, 'end'),
                             (v5.replace(b'DN-502', b'DN-501'), 3, 'ambiguous'),
                             (v5.replace(b'MTR;2;', b'MTR;9;'), 2, 'price-type')):
        invalid = preview(source(data))
        require(invalid['ticket'] is None and invalid['issues'] == [{'line': line, 'code': code}]
                and 'private-marker' not in str(invalid), f'No import or field echo on {code} at line {line}')
    missing = preview(source(v4))
    require(missing['issues'] == [{'line': 2, 'code': 'discount-required'}] and
            missing['listGroups'] == [{'code': 'R1', 'count': 1}], 'A list price needs an explicit discount')
    require(preview(source(v4, listDiscount='100'))['issues'][0]['line'] == 2,
            'Invalid discounts report the affected article')
    proposed = preview(request)
    require(proposed['ticket'] and not proposed['committed'] and proposed['version'] == 4 and
            not post(catalog + '/products/search', {})['items'], 'All rejected files and previews leave the catalog empty')
    confirm(request, proposed, 409, other + '/transfers/datanorm')
    confirm(request | {'listDiscount': '5'}, proposed, 409)
    confirm(source(v5), proposed, 409)
    confirm(request, {'ticket': proposed['ticket'] + 'X'}, 409)
    post(path + '/commit', {'file': request, 'confirmed': False, 'ticket': proposed['ticket']}, 400)
    post(supplier_path + '/' + terms['supplierId'], {'revision': 1, 'reason': 'Umzug',
         'details': address | {'city': 'Hamburg'}})
    confirm(request, proposed, 409)
    proposed = preview(request)
    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(lambda _: confirm(request, proposed, None), range(2)))
    one, two = history('DN-401'), history('DN-402')
    require(sorted(results) == [200, 409] and len(one) == len(two) == 1 and
            one[0]['importId'] == two[0]['importId'] and one[0]['importId'] and
            one[0]['amount'] == '125' and one[0]['quantity'] == 10 and one[0]['discount'] == '12.5' and
            one[0]['unit'] == 'STK' and one[0]['unitNet'] == '10.9375' and two[0]['unitNet'] == '0.275' and
            two[0]['discount'] == '0' and two[0]['quantity'] == 100 and find('DN-401')['makerNumber'] == 'DN-401',
            'DATANORM 4 imports two articles once, including list and net per ten and hundred')
    same = preview(request)
    require(same['ticket'] is None and all(x['state'] == 'same' for x in same['review']['items']),
            'An unchanged file creates no further edition')
    incompatible = v4.replace(b'STK;12500', b'MTR;12500').replace(b'DN-402', b'DN-403')
    conflict = preview(source(incompatible, listDiscount='0'))
    require(conflict['issues'] == [{'line': 2, 'code': 'basis'}] and not conflict['ticket'],
            'An incompatible basis blocks even a new article in the same delivery')
    find('DN-403', 404)
    changed = source(v4.replace(b'12500', b'11200').replace(b'Montageschiene', b'Neuer Text'), listDiscount='0')
    prior = preview(changed)
    newer = source(v4, listDiscount='8', validFrom='2026-12-19')
    confirm(newer, preview(newer))
    confirm(changed, prior, 409)
    require(all(i['code'] == 'older' for i in preview(request)['issues']) and
            len(history('DN-401')) == 2 and history('DN-401')[0]['unitNet'] == '11.5',
            'Price revisions invalidate stale confirmations and preserve earlier editions')

    feed = source(v5, listDiscount='10', rates=[{'group': 'B2', 'discount': '20'}])
    done = confirm(feed, preview(feed))
    three, four, five = (history('DN-' + number)[0] for number in ('501', '502', '503'))
    require(done['committed'] and done['ticket'] is None and done['version'] == 5 and
            done['issued'] == '2026-12-18' and len(done['review']['items']) == 3 and
            three['unit'] == 'MTR' and three['quantity'] == 25 and three['amount'] == '87.45' and
            three['unitNet'] == '3.498' and three['discount'] == '0' and four['unitNet'] == '5.04' and
            five['unitNet'] == '0.324' and 'RG B3' in five['reason'] and five['unit'] == 'PCE',
            'DATANORM 5 preserves the direct quantity and applies group rates only to list prices')
    next_feed = source(v5.replace(b'Kupferrohr', b'Neue Bezeichnung').replace(b'8745', b'7500'),
                       listDiscount='10', rates=feed['rates'])
    update = preview(next_feed)
    require([i['state'] for i in update['review']['items']] == ['price', 'same', 'same'],
            'A price update identifies the existing article by supplier and number')
    confirm(next_feed, update)
    require(find('DN-501')['product']['name'] == 'Kupferrohr 15 x 1' and history('DN-501')[0]['unitNet'] == '3'
            and len(history('DN-502')) == 1, 'Existing master data and unchanged prices survive an update')
    post(supplier_path + '/' + terms['supplierId'], {'revision': 2, 'reason': 'Gesperrt',
         'details': address | {'active': False}})
    preview(feed, 409)

"""Exercise article, document and asset boundaries on a real scoped application and PostgreSQL."""
from base64 import b64encode
from concurrent.futures import ThreadPoolExecutor
from hashlib import sha256
from struct import pack
from urllib.request import build_opener, ProxyHandler, Request
from uuid import uuid4
from zlib import compress, crc32

from tenancy_smoke import client


def image():
    def chunk(tag, payload):
        return pack('>I', len(payload)) + tag + payload + pack('>I', crc32(tag + payload))
    return (b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', pack('>2I5B', 1, 1, 8, 2, 0, 0, 0)) +
            chunk(b'IDAT', compress(bytes([0, 40, 100, 255]))) + chunk(b'IEND', b''))


def verify_catalog(base, accounts, sql, require):
    call = client(base, accounts)

    def tenant(account):
        return '/' + call(account, method='POST', expected=201,
                          body={'requestId': str(uuid4()), 'name': 'Artikelverwaltung'})['id']

    root, other = tenant('a'), tenant('b')
    peer = call('b')['userId']
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    member = call('a', root + '/permissions')['members'][0]
    catalog = root + '/catalog'
    products = catalog + '/products'
    matrix = root + '/permissions/members/' + peer

    def post(path, body, expected=200, account='a'):
        return call(account, path, method='POST', body=body, expected=expected)

    def allow(revision, *grants):
        call('a', matrix, method='PUT', body={'membershipId': member['membershipId'], 'revision': revision,
             'roleIds': [], 'allow': ['catalog.products.read', *grants], 'deny': []})

    def directory(kind, number):
        return post(catalog + '/' + kind, {'number': number, 'name': 'Stamm ' + number})['id']

    def feature(group_id, kind):
        return post(catalog + '/groups/' + group_id + '/features',
                    {'code': kind, 'kind': kind, 'name': 'Feld ' + kind})['id']

    post(products + '/search', {}, 403, 'b')
    maker, maker2 = directory('manufacturers', 'm1'), directory('manufacturers', 'm2')
    group, different = directory('groups', 'g1'), directory('groups', 'g2')
    strength, heat, name = (feature(group, kind) for kind in ('decimal', 'boolean', 'text'))
    foreign = feature(different, 'text')
    post(catalog + '/manufacturers', {'number': 'M1', 'name': 'Doppelt'}, 409)
    require(len(call('a', catalog + '/groups/' + group + '/features')) == 3 and
            len(call('a', catalog + '/manufacturers')['items']) == 2, 'Distinct manufacturers and typed group definitions')
    supplier = {'supplier': 's-1', 'number': 'wx-5'}
    item = {'number': 'ar-01', 'name': 'Ventil', 'groupId': group, 'manufacturerId': maker, 'makerNumber': '001-a',
            'features': [{'featureId': strength, 'value': '12.30'}, {'featureId': heat, 'value': 'false'},
                         {'featureId': name, 'value': 'Chrom'}], 'suppliers': [supplier]}

    def simple(number):
        return item | {'number': number, 'makerNumber': number, 'suppliers': [], 'features': []}

    for invalid in ([{'featureId': foreign, 'value': 'Test'}], [{'featureId': strength, 'value': 'abc'}], [None]):
        post(products, item | {'features': invalid}, 400)
    post(products, item | {'groupId': str(uuid4())}, 404)
    post(products, item | {'supplierId': 'unexpected'}, 400)
    a = post(products, item)
    aid = a['product']['id']
    path = products + '/' + aid
    va = a['variants'][0]['id']
    require(a['product']['number'] == 'AR-01' and a['variants'][0]['code'] == 'STD' and
            [e['value'] for e in a['features']] == ['false', '12.3', 'Chrom'] and call('a', path) == a,
            'Atomic product with typed features, supplier and standard variant')
    post(products, simple('AR-01'), 409)
    post(products, item | {'number': 'B', 'suppliers': []}, 409)
    post(products, simple('B') | {'suppliers': [supplier]}, 409)
    b = post(products, item | {'number': 'B', 'manufacturerId': maker2, 'suppliers': [supplier | {'supplier': 's-2'}]})
    for key in ({'kind': 'internal', 'number': ' AR-01 '},
                {'kind': 'manufacturer', 'partner': 'M1', 'number': '001-a'},
                {'kind': 'supplier', 'partner': 's-1', 'number': 'Wx-5'}):
        require(post(products + '/find', key) == a, key['kind'] + ' number resolves the same record')
    post(products + '/find', {'kind': 'manufacturer', 'number': '001-a'}, 400)
    post(products + '/find', {'kind': 'supplier', 'partner': 's-x', 'number': 'wx-5'}, 404)
    post(other + '/catalog/products', item, 404, 'b')
    call('b', other + '/catalog/products/' + aid, expected=404)
    allow(0)
    require(call('b', path) == a and not post(products + '/search', {}, account='b')['rights']['edit'],
            'Read-only catalog exposes no editing rights')
    post(products, simple('C'), 403, 'b')
    change = {'revision': 1, 'name': 'Ventil links', 'features': [{'featureId': strength, 'value': '-2.40'}],
              'addSuppliers': [{'supplier': 'S-3', 'number': 'WX-5'}]}
    a = call('a', path, method='PUT', body=change)
    call('a', path, method='PUT', body=change, expected=409)
    require(a['features'][1]['value'] == '-2.4' and len(a['suppliers']) == 2 and a['product']['revision'] == 2,
            'Product edit keeps untouched values and rejects stale revisions')
    a = post(path + '/variants', {'revision': 2, 'code': 'XL', 'name': 'Lang'})
    va2 = next(v['id'] for v in a['variants'] if v['code'] == 'XL')
    post(path + '/variants', {'revision': 3, 'code': 'xl', 'name': 'Doppelt'}, 409)
    vb = b['variants'][0]['id']
    c = post(products, simple('C'))
    vc = c['variants'][0]['id']

    def variant(product):
        return products + '/' + product['product']['id'] + '/variants/' + product['variants'][0]['id']

    def edge(target, rev=1, kind='replacement'):
        return {'revision': rev, 'targetId': target, 'kind': kind}

    source = path + '/variants/' + va
    allow(1, 'catalog.products.edit')
    post(source + '/links', edge(vb, 3), 403, 'b')
    post(source + '/links', edge(va, 3), 400)
    post(source + '/links', edge(str(uuid4()), 3), 404)
    a = post(source + '/links', edge(vb, 3))
    post(source + '/links', edge(vc, 4), 409)
    b = post(variant(b) + '/links', edge(vc))
    post(variant(c) + '/links', edge(va, kind='alternative'), 409)
    look = catalog + '/variants/'
    require(call('a', look + va + '/replacement')['id'] == vb and a['links'][0]['target']['id'] == vb,
            'Replacement chain rejects circular and ambiguous successors')
    post(variant(b) + '/retire', {'revision': 2})
    require(call('a', look + va + '/replacement')['id'] == vc, 'Replacement resolution skips a withdrawn intermediary')
    post(variant(c) + '/links', edge(vb), 409)
    post(look + vb + '/labels', {'barcode': 'B', 'qr': 'B'}, 409)
    d, e = (post(products, simple(key)) for key in ('D', 'E'))
    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(lambda pair: post(variant(pair[0]) + '/links',
                            edge(pair[1]['variants'][0]['id']), None), ((d, e), (e, d))))
    require(sorted(results) == [200, 409], 'Concurrent opposite replacement links cannot both commit')
    for index in range(22):
        post(products, simple('M-' + str(index)))
    page = post(products + '/search', {'groupId': group})
    tail = post(products + '/search', {'groupId': group, 'after': page['next']})
    require(page['next'] and not tail['next'] and len(page['items']) == 25 and
            len({p['id'] for p in page['items'] + tail['items']}) == 27 and
            post(products + '/search', {'term': 'links'})['items'] == [a['product']],
            'Product list uses a stable tenant and group cursor without duplicates')

    files = look + va2 + '/files'
    photo = {'name': 'Armatur.png', 'format': 'png', 'attribution': 'Eigene Testgrafik',
             'content': b64encode(image()).decode()}
    post(files, photo, 403, 'b')
    post(look + str(uuid4()) + '/files', photo, 404)
    for invalid in ({'name': '../Armatur.png'}, {'attribution': ''}, {'format': 'svg'},
                    {'content': b64encode(b'not an image').decode()}, {'content': b64encode(bytes(524289)).decode()}):
        post(files, photo | invalid, 400)
    picture = post(files, photo)
    post(files, photo, 409)
    spec = post(files, {'format': 'pdf', 'name': 'Blatt.pdf', 'attribution': 'Eigene Testdaten',
                        'content': b64encode(b'%PDF-1.4\n%Pruefmuster\n%%EOF\n').decode()})
    file_path = files + '/' + picture['id']
    call('b', file_path, expected=403)
    call('a', look + va + '/files/' + picture['id'], expected=404)
    call('b', other + file_path[len(root):], expected=404)
    require(picture['digest'] == sha256(image()).hexdigest() and picture['size'] == len(image()) and
            {f['id'] for f in call('a', files)['items']} == {picture['id'], spec['id']} and
            not call('a', look + va + '/files')['items'], 'Variant-specific media requires rights and a matching format')
    request = Request(base + '/api/v1/tenants' + file_path,
                      headers={'Authorization': 'Bearer ' + (accounts / 'a').read_text().strip()})
    with build_opener(ProxyHandler({})).open(request, timeout=5) as response:
        require(response.read() == image() and 'no-store' in response.headers['Cache-Control'] and
                response.headers.get('X-Content-Type-Options') == 'nosniff' and
                response.headers.get_content_disposition() == 'attachment' and response.headers.get_filename() == photo['name'],
                'Authenticated download yields exact private image bytes as attachment')
    call('a', file_path, method='DELETE', expected=204)
    call('a', file_path, expected=404)
    call('a', file_path, method='DELETE', expected=404)
    require(call('a', files)['items'] == [spec], 'Withdrawal immediately excludes an image from listing and download')

    labels = look + vc + '/labels'
    mark = {'barcode': '017007', 'qr': 'C:Part/009', 'batch': '2026-X', 'serial': '0015'}
    tag = post(labels, mark)
    post(labels, mark | {'barcode': '09', 'qr': '09'}, 409)
    post(labels, mark | {'qr': '09', 'serial': '17'}, 409)
    post(labels, mark | {'barcode': '09', 'serial': '17'}, 409)
    post(labels, mark | {'barcode': '09 '}, 400)
    post(look + va2 + '/labels', {'barcode': '998', 'qr': 'XL'})
    serialless = post(look + va + '/labels', {'barcode': '008', 'qr': 'Standard', 'batch': '2026-Y'})
    scan = {'code': mark['qr'], 'kind': 'qr'}
    identified = post(catalog + '/identify', scan)
    require(identified['label'] == tag and identified['variant']['id'] == vc and call('a', labels)['items'] == [tag]
            and post(catalog + '/identify', {'code': mark['barcode'], 'kind': 'barcode'}) == identified,
            'Barcode and QR payload preserve batch, serial, case and leading zeroes')
    post(catalog + '/identify', scan | {'code': 'c:Part/009'}, 404)
    post(catalog + '/identify', scan | {'kind': 'barcode'}, 404)
    post(other + '/catalog/identify', scan, 404, 'b')
    cid = post(root + '/crm/customers', {'requestId': str(uuid4()),
               'customer': {'number': 'A1', 'kind': 'private', 'name': 'Technik'}}, 201)['customer']['id']
    pid = post(root + '/crm/customers/' + cid + '/properties', {'number': 'P1', 'name': 'Zentrale'})['property']['id']
    assets = root + '/assets/equipment'
    equipment = {'number': 'A.01', 'name': 'Heizung', 'customerId': cid, 'propertyId': pid}
    post(assets, equipment | {'customerId': str(uuid4())}, 404)
    entry = post(assets, equipment)
    post(assets, equipment, 409)
    positions = assets + '/' + entry['id'] + '/positions'
    position = {'number': 'P01', 'name': 'Zulauf', 'variantId': va}
    post(positions, position | {'variantId': vb}, 409)
    post(positions, position | {'variantId': str(uuid4())}, 404)
    item1 = post(positions, position)
    item2 = post(positions, position | {'number': 'P02'})
    assign = positions + '/' + item1['id'] + '/assign'
    second = positions + '/' + item2['id'] + '/assign'
    call('b', positions, expected=403)
    allow(2, 'assets.components.read', 'assets.components.edit', 'crm.customers.read',
          'crm.properties.read', 'documents.catalog.read')
    require(not call('b', assets)['items'] and call('b', files)['items'] == [spec] and
            call('a', assets + '?propertyId=' + pid)['items'] == [entry],
            'Equipment ownership is independent of tenant-level asset and media permissions')
    call('b', positions, expected=404)
    call('b', files + '/' + spec['id'], method='DELETE', expected=403)
    post(assign, scan | {'revision': 1}, 404, 'b')
    post(assign, scan | {'revision': 1, 'code': 'unbekannt'}, 404)
    post(assign, scan | {'revision': 1, 'code': 'XL'}, 409)
    post(assign, scan | {'revision': 1, 'variantId': va}, 400)
    require(next(p for p in call('a', positions)['items'] if p['id'] == item1['id']) == item1,
            'Unknown, unapproved and caller-supplied component details leave the position untouched')
    installed = post(assign, scan | {'revision': 1})
    require(installed['revision'] == 2 and installed['installedVariantId'] == vc and
            installed['installedLabelId'] == tag['id'] and installed['batch'] == mark['batch'] and
            installed['serial'] == mark['serial'] and post(assign, scan | {'revision': 2}) == installed,
            'Approved replacement preserves the planned article and identifies the actual component once')
    post(second, scan | {'revision': 1}, 409)
    post(assign, scan | {'revision': 1}, 409)
    changed = post(assign, {'revision': 2, 'kind': 'barcode', 'code': '008'})
    require(changed['installedLabelId'] == serialless['id'] and changed['serial'] is None and changed['revision'] == 3 and
            post(second, scan | {'revision': 1})['installedLabelId'] == tag['id'],
            'A serial can be moved only after replacement on the first equipment position')
    allow(3, 'catalog.products.edit', 'catalog.substitutes.approve')
    post(source + '/links', edge(va2, 4, 'alternative'), account='b')
    retired = post(source + '/retire', {'revision': 5})
    require(any(row['retired'] and row['id'] == va for row in retired['variants']) and
            call('a', look + va + '/replacement')['id'] == vc, 'Discontinued source still resolves its active successor')
    post(assign, {'revision': 3, 'kind': 'barcode', 'code': '008'}, 409)
    alt = post(assign, {'revision': 3, 'kind': 'qr', 'code': 'XL'})
    require(alt['installedVariantId'] == va2 and alt['batch'] is None and alt['serial'] is None,
            'A separately approved alternative may be installed without lot tracking')
    tid = root[1:]
    require(sql(f"SELECT count(*) FROM assets.component_change WHERE tenant_id='{tid}' AND position_id='{item1['id']}'")
            .stdout.strip() == '3' and sql(f"SELECT count(*) FROM catalog.change_log WHERE tenant_id='{tid}' "
            f"AND subject_id='{aid}'").stdout.strip() == '6',
            'Change log records only committed operations including the approving actor')
    for table in ('catalog.product', 'catalog.tracking_label', 'documents.article_file', 'assets.spare_position'):
        result = sql('SELECT count(*) FROM ' + table, 'craftos_host_runtime')
        require([line for line in result.stdout.splitlines() if line.isdigit()] == ['0'],
                'Missing database context hides ' + table)

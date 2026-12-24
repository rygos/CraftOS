"""Versioned Catalog compositions through the same HTTP and database surfaces as the editor."""
from concurrent.futures import ThreadPoolExecutor
from uuid import uuid4

from tenancy_smoke import client


def verify_assemblies(base, accounts, sql, require):
    call = client(base, accounts)
    peer = call('b')['userId']

    def tenant(account):
        return '/' + call(account, method='POST', expected=201,
                          body={'requestId': str(uuid4()), 'name': 'Leistungspakete'})['id']

    root, other = tenant('a'), tenant('b')
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    member = call('a', root + '/permissions')['members'][0]
    catalog = root + '/catalog'
    assemblies = catalog + '/assemblies'

    def post(path, body, expected=200, actor='a'):
        return call(actor, path, method='POST', body=body, expected=expected)

    def allow(rev, *permissions):
        call('a', root + '/permissions/members/' + peer, method='PUT', body={
            'membershipId': member['membershipId'], 'revision': rev, 'roleIds': [],
            'allow': ['catalog.products.read', *permissions], 'deny': []})

    def path(view):
        return assemblies + '/' + view['item']['id']

    def part(view, quantity):
        return {'childEditionId': view['item']['editionId'], 'quantity': quantity}

    def resolve(view, quantity, expected=200, actor='a'):
        return post(path(view) + '/resolve', {'editionId': view['item']['editionId'], 'quantity': quantity}, expected, actor)

    maker = post(catalog + '/manufacturers', {'number': 'M', 'name': 'Hersteller'})['id']
    group = post(catalog + '/groups', {'number': 'G', 'name': 'Gruppe'})['id']
    item = post(catalog + '/products', {'number': 'R', 'name': 'Rohr', 'groupId': group,
                'manufacturerId': maker, 'makerNumber': '01'})
    variant = item['variants'][0]['id']
    price = catalog + '/variants/' + variant + '/pricing'
    post(price + '/basis', {'unit': 'M', 'currency': 'EUR'})
    post(price + '/packs', {'code': 'Ring', 'factor': '12.5'})
    measurements = [{'quantity': '2', 'minutes': '30'}, {'quantity': '8', 'minutes': '90'}]
    service = {'number': 'S-1', 'unit': 'M', 'kind': 'service', 'variantId': variant,
               'contents': {'name': 'Rohr montieren', 'reason': 'Musterwerte', 'samples': measurements}}
    allow(0, 'catalog.products.edit')
    call('b', assemblies, expected=403)
    post(assemblies, service, 403, 'b')
    # The immediate head -> price basis FK must not replace the scoped
    # domain response for an unknown/foreign/unconfigured variant.
    foreign_catalog = other + '/catalog'
    foreign_maker = post(foreign_catalog + '/manufacturers', {'number': 'M', 'name': 'Hersteller'}, actor='b')['id']
    foreign_group = post(foreign_catalog + '/groups', {'number': 'G', 'name': 'Gruppe'}, actor='b')['id']
    foreign_item = post(foreign_catalog + '/products', {'number': 'R', 'name': 'Rohr', 'groupId': foreign_group,
                        'manufacturerId': foreign_maker, 'makerNumber': '01'}, actor='b')
    foreign_variant = foreign_item['variants'][0]['id']
    post(foreign_catalog + '/variants/' + foreign_variant + '/pricing/basis',
         {'unit': 'M', 'currency': 'EUR'}, actor='b')
    unconfigured = post(catalog + '/products', {'number': 'R2', 'name': 'Rohr ohne Basis', 'groupId': group,
                        'manufacturerId': maker, 'makerNumber': '02'})['variants'][0]['id']

    def ledger_counts():
        return sql(f"""SELECT (SELECT count(*) FROM catalog.assembly_head WHERE tenant_id IN ('{root[1:]}','{other[1:]}')),
            (SELECT count(*) FROM catalog.assembly_version WHERE tenant_id IN ('{root[1:]}','{other[1:]}')),
            (SELECT count(*) FROM catalog.assembly_number_claim WHERE tenant_id IN ('{root[1:]}','{other[1:]}')),
            (SELECT count(*) FROM catalog.assembly_number_floor WHERE tenant_id IN ('{root[1:]}','{other[1:]}')),
            (SELECT count(*) FROM catalog.assembly_create_receipt WHERE tenant_id IN ('{root[1:]}','{other[1:]}'))""").stdout.strip()

    require(ledger_counts() == '0|0|0|0|0', 'Fresh synthetic tenants have no assembly allocation')
    post(assemblies, service | {'unit': 'STK'}, 400)
    post(assemblies, service | {'variantId': str(uuid4())}, 404)
    for absent in (str(uuid4()), foreign_variant, unconfigured):
        post(assemblies, service | {'variantId': absent, 'requestId': str(uuid4())}, 404)
    require(ledger_counts() == '0|0|0|0|0',
            'Rejected missing or foreign price basis and wrong unit leave no head, edition, claim, floor or receipt')
    for invalid in ([], [None], [{'quantity': '0', 'minutes': '20'}], [{'quantity': '1', 'minutes': '0.00001'}]):
        post(assemblies, service | {'contents': service['contents'] | {'samples': invalid}}, 400)
    labor = post(assemblies, service)
    post(assemblies, service, 409)
    require(labor['minutesPerUnit'] == '12' and labor['samples'] == measurements and
            labor['appliesTo']['id'] == variant and call('a', path(labor)) == labor,
            'Time per base unit is total worker minutes divided by total measured quantity')
    material = {'quantity': '2', 'variantId': variant, 'pack': 'RING'}
    kit_data = {'name': 'Montagesatz', 'reason': 'Start', 'parts': [material, part(labor, '25')]}
    kit_input = {'number': 'K-1', 'kind': 'kit', 'unit': 'SATZ', 'contents': kit_data}
    post(assemblies, kit_input | {'contents': kit_data | {'parts': []}}, 400)
    for row, status in ((material | {'quantity': '0'}, 400), (material | {'quantity': 1.5}, 400),
                        (material | {'pack': 'UNBEKANNT'}, 404), (material | {'variantId': str(uuid4())}, 404),
                        (material | {'childEditionId': labor['item']['editionId']}, 400),
                        (part(labor, '1') | {'childEditionId': str(uuid4())}, 404), (None, 400)):
        post(assemblies, kit_input | {'contents': kit_data | {'parts': [row]}}, status)
    post(assemblies, kit_input | {'variantId': variant, 'unit': 'M'}, 409)
    allow(1, 'catalog.assemblies.read', 'catalog.assemblies.edit')
    post(assemblies, service | {'number': 'S-2'}, 403, 'b')
    kit = post(assemblies, kit_input, actor='b')
    extra = material | {'pack': 'M', 'quantity': '0.5'}
    contents = {'name': 'Installation', 'reason': 'Paketplanung',
                'parts': [part(kit, '2'), part(labor, '0.5'), extra]}
    bundle = post(assemblies, {'number': 'P-1', 'kind': 'package', 'unit': 'PAKET', 'contents': contents})
    first = resolve(bundle, '1')
    doubled = resolve(bundle, '2', actor='b')
    require(first['materials'][0]['quantity'] == '50.5' and first['totalMinutes'] == '606' and
            len(doubled['materials']) == len(doubled['services']) == 1 and
            doubled['materials'][0]['quantity'] == doubled['services'][0]['quantity'] == '101' and
            doubled['services'][0]['minutesPerUnit'] == '12' and doubled['totalMinutes'] == '1212' and
            doubled['materials'][0]['unit'] == 'M', 'Two nested packages double base quantities and worker minutes')
    require('amount' not in str(doubled) and 'currency' not in str(doubled) and
            call('b', assemblies + '?number=k-1')['items'] == [kit['item']],
            'Assembly access is independent of purchase values and resolves the exact number')
    call('b', other + path(bundle)[len(root):], expected=404)
    post(other + '/catalog/assemblies', kit_input, 404, 'b')
    post(path(bundle) + '/resolve', {'editionId': kit['item']['editionId'], 'quantity': '1'}, 404)
    resolve(bundle, '0', 400)
    resolve(bundle, '0.000001', 400)
    post(path(bundle) + '/resolve', {'editionId': bundle['item']['editionId'], 'quantity': '2', 'minutes': '0'}, 400)
    for recursive in (part(kit, '1'), part(bundle, '1')):
        post(path(kit) + '/versions', {'revision': 1, 'contents': kit_data | {'parts': [recursive]}}, 409)
    require(call('a', path(kit) + '/versions')['items'] == [kit['item']] and resolve(bundle, '2') == doubled,
            'Direct and indirect recursion via earlier versions roll back the entire composition')

    replacement = {'revision': 1, 'contents': {'name': 'Rohr montieren', 'reason': 'Messung B',
                   'samples': [{'quantity': '10', 'minutes': '150'}]}}
    post(path(labor) + '/versions', replacement, 403, 'b')
    allow(2, 'catalog.assemblies.read', 'catalog.installation.edit')
    revised = post(path(labor) + '/versions', replacement, actor='b')
    post(path(labor) + '/versions', replacement, 409, 'b')
    post(path(kit) + '/versions', {'revision': 1, 'contents': kit_data}, 403, 'b')
    require(revised['minutesPerUnit'] == '15' and resolve(bundle, '2') == doubled and
            call('a', path(labor) + '?editionId=' + labor['item']['editionId']) == labor,
            'A new labor measurement does not change any historical package')
    fresh = contents | {'parts': [part(kit, '2'), part(revised, '0.5'), extra]}
    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(lambda reason: post(path(bundle) + '/versions',
                            {'revision': 1, 'contents': fresh | {'reason': reason}}, None), ['Neu A', 'Neu B']))
    current = call('a', path(bundle))
    total = resolve(current, '2')
    require(sorted(results) == [200, 409] and current['item']['revision'] == 2 and
            total['totalMinutes'] == '1215' and len(total['services']) == 2 and
            resolve(bundle, '2') == doubled, 'A revised package can mix pinned editions with one winning writer')
    allow(3, 'catalog.assemblies.read')
    require(resolve(current, '2', actor='b') == total and not call('b', assemblies)['edit'],
            'Read-only composition permission is sufficient to calculate')
    post(path(labor) + '/versions', replacement | {'revision': 2}, 403, 'b')
    post(path(bundle) + '/versions', {'revision': 2, 'contents': contents}, 403, 'b')
    post(catalog + '/products/' + item['product']['id'] + '/variants/' + variant + '/retire', {'revision': 1})
    post(path(bundle) + '/versions', {'revision': 2, 'contents': contents}, 409)
    require(resolve(bundle, '2')['totalMinutes'] == '1212' and len(call('a', path(bundle) + '/versions')['items']) == 2,
            'Retired components block new compositions but retain the historical calculation')
    result = sql('SELECT count(*) FROM catalog.time_sample', 'craftos_host_runtime')
    require([line for line in result.stdout.splitlines() if line.isdigit()] == ['0'],
            'Time samples require a scoped session')

"""Cross-module calculations, policy history and disclosure boundaries for estimates."""
from concurrent.futures import ThreadPoolExecutor
from decimal import Decimal
import subprocess
from urllib.request import build_opener, ProxyHandler, Request
from uuid import uuid4

from tenancy_smoke import client


def verify_calculations(base, accounts, sql, require):
    call = client(base, accounts)
    peer = call('b')['userId']

    def post(path, body, expected=200, actor='a'):
        return call(actor, path, method='POST', body=body, expected=expected)

    def tenant(name):
        return '/' + post('', {'name': name, 'requestId': str(uuid4())}, 201)['id']

    root, other = tenant('Kalkulation'), tenant('Kalkulation B')
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    member = call('a', root + '/permissions')['members'][0]
    sales = root + '/sales'
    policy = sales + '/cost-policy'
    internal = sales + '/calculations'
    estimates = sales + '/estimates'

    def allow(revision, *grants):
        call('a', root + '/permissions/members/' + peer, method='PUT',
             body={'membershipId': member['membershipId'], 'revision': revision, 'roleIds': [], 'allow': list(grants), 'deny': []})

    def configure(data, expected=200, actor='a'):
        return call(actor, policy, method='PUT', body=data, expected=expected)

    settings = {'revision': 0, 'currency': 'EUR', 'wage': '35', 'rate': '54', 'minimumBps': 2500,
                'reason': 'Interne Vorgabe Werkstatt'}
    call('b', policy, expected=403)
    configure(settings, 403, 'b')
    require(call('a', policy)['policy'] is None, 'The first calculation requires explicit wage, hourly rate and minimum')
    for fault in ({'currency': 'ZZZ'}, {'wage': '-1'}, {'rate': '0'}, {'minimumBps': 10000}, {'reason': ''}):
        configure(settings | fault, 400)
    first = configure(settings)
    configure(settings, 409)
    require(first['revision'] == 1 and call('a', policy)['policy']['minimumBps'] == 2500,
            'Policy is versioned and refuses stale replacement')
    terms = {'overheadBps': 1050, 'riskBps': 350, 'profitBps': 1750, 'discountBps': 500}
    entries = [
        {'kind': 'material', 'name': 'Verbinder', 'unit': 'STK', 'quantity': '9', 'priceUnit': '10',
         'amount': '120', 'bands': [{'from': '10', 'amount': '100'}]},
        {'kind': 'labor', 'name': 'Montage', 'unit': 'H', 'quantity': '2', 'priceUnit': '1', 'rate': '63'},
        {'kind': 'travel', 'name': 'Fahrt', 'unit': 'KM', 'quantity': '30', 'priceUnit': '1', 'amount': '0.5'},
        {'kind': 'subcontract', 'name': 'Prüfung', 'unit': 'PAU', 'quantity': '1', 'priceUnit': '1', 'amount': '42'},
        {'kind': 'overhead', 'name': 'Interne Umlage', 'unit': 'PAU', 'quantity': '1', 'priceUnit': '1', 'amount': '8'}]

    def request(**values):
        return {'policyRevision': 1, 'priceDate': '2026-03-04', 'title': 'Leitung im Erdgeschoss',
                'terms': terms, 'items': entries, 'requestId': str(uuid4())} | values

    for faulty in [request(items=[]), request(items=[None]), request(terms=terms | {'discountBps': 10000}),
                   request(terms=terms | {'profitBps': -1}), request(items=[entries[0] | {'priceUnit': '0'}]),
                   request(items=[entries[1] | {'amount': '1'}]), request(minimumBps=0)]:
        post(internal, faulty, 400)
    post(internal, request(policyRevision=2), 409)
    require(not call('a', internal)['items'], 'No rule or record is persisted for an invalid divisor, threshold or policy')
    manual = request()
    result = post(internal, manual)
    path = internal + '/' + result['id']
    public = estimates + '/' + result['id']
    require(result == call('a', path) == post(internal, manual) and result['state'] == 'eligible' and
            result['rule'] == 'net-cost-v1' and result['totals']['net'] == '373.96' and
            result['totals']['contribution'] == '94.95' and result['totals']['marginPercent'] == '25.3904',
            'Reference amount below the price break includes all costs and is replay safe')
    post(internal, manual | {'title': 'Umbenannt'}, 409)
    bulk = post(internal, request(items=[entries[0] | {'quantity': '10'}, *entries[1:]]))
    require(bulk['lines'][0]['threshold'] == '10' and bulk['totals']['net'] == '363.75' and
            sum(Decimal(line['net']) for line in bulk['lines']) == Decimal('363.75') and
            bulk['totals']['overhead'] == '23.84' and bulk['totals']['risk'] == '11.02' and
            bulk['totals']['profit'] == '57.03', 'At ten units, the price break affects the complete quantity and exact allocations')
    blocked = post(internal, request(terms=terms | {'discountBps': 5000}))
    require(blocked['state'] == 'under-margin' and Decimal(blocked['totals']['contribution']) < 0,
            'A large discount cannot release a calculation below the stored minimum')
    call('a', estimates + '/' + blocked['id'], expected=404)
    call('a', estimates + '/' + blocked['id'] + '/pdf', expected=404)
    for field, failure in [('quantity', 'quantity'), ('amount', 'price')]:
        incomplete = post(internal, request(items=[entries[0] | {field: None}]))
        require(incomplete['state'] == 'incomplete' and incomplete['totals'] is None and
                incomplete['issues'][0]['code'] == failure, 'Missing ' + failure + ' leaves no invented amount')
        call('a', estimates + '/' + incomplete['id'], expected=404)
    call('a', other + '/sales/calculations/' + result['id'], expected=404)
    call('a', other + '/sales/estimates/' + result['id'], expected=404)
    call('b', path, expected=403)
    call('b', public, expected=403)
    allow(0, 'sales.estimates.read')
    visible = call('b', public)
    require(call('b', policy)['policy'] is None and len(call('b', estimates)['items']) == 2 and
            len(visible['items']) == 4 and 'Interne Umlage' not in str(visible) and
            set(visible) == {'id', 'title', 'notice', 'priceDate', 'currency', 'net', 'items', 'assumptions'} and
            all(set(line) == {'name', 'unit', 'quantity', 'net'} for line in visible['items']) and
            sum(Decimal(line['net']) for line in visible['items']) == Decimal('373.96'),
            'Estimate-only readers see only public line amounts and nonbinding assumptions')
    call('b', path, expected=403)
    call('b', internal, expected=403)
    post(internal, request(), 403, 'b')
    allow(1, 'sales.costs.read', 'sales.costs.calculate')
    call('b', path, expected=403)
    post(internal, request(), 403, 'b')
    allow(2, 'sales.costs.read', 'catalog.purchase.read')
    require(call('b', path) == result, 'Reading internal costs also requires the purchasing price grant')
    post(internal, request(), 403, 'b')
    configure(settings | {'revision': 1}, 403, 'b')
    call('b', public, expected=403)

    catalog = root + '/catalog'
    maker = post(catalog + '/manufacturers', {'number': 'M-1', 'name': 'Armaturenwerk'})['id']
    group = post(catalog + '/groups', {'number': 'BAU', 'name': 'Bau'})['id']
    item = post(catalog + '/products', {'number': 'R-20', 'name': 'Kupferrohr', 'groupId': group,
        'manufacturerId': maker, 'makerNumber': '020', 'suppliers': [{'supplier': 'INTERN', 'number': 'EP-552'}]})
    variant = item['variants'][0]['id']
    price = catalog + '/variants/' + variant + '/pricing'
    post(price + '/basis', {'unit': 'M', 'currency': 'EUR'})
    post(price + '/packs', {'code': 'Ring', 'factor': '12.5'})
    service = post(catalog + '/assemblies', {'number': 'S-10', 'unit': 'M', 'kind': 'service', 'variantId': variant,
                   'contents': {'name': 'Rohr montieren', 'reason': 'Arbeitsprobe', 'samples': [
                       {'quantity': '2', 'minutes': '30'}, {'quantity': '8', 'minutes': '90'}]}})
    kit = post(catalog + '/assemblies', {'number': 'KIT-2', 'unit': 'SATZ', 'kind': 'kit',
               'contents': {'name': 'Montagesatz', 'reason': 'Erster Stand', 'parts': [
                   {'quantity': '2', 'variantId': variant, 'pack': 'RING'},
                   {'quantity': '25', 'childEditionId': service['item']['editionId']}]}})['item']
    reference = {'assemblyId': kit['id'], 'editionId': kit['editionId'], 'quantity': '2', 'rate': '63'}

    def standard(**overrides):
        return request(items=[], terms={}, standard=reference | overrides)

    missing = post(internal, standard())
    absent = post(internal, standard(quantity=None))
    require(missing['state'] == absent['state'] == 'incomplete' and missing['issues'][0]['code'] == 'price'
            and absent['issues'][0]['code'] == 'quantity', 'Assembly lookup reports the missing input without a complete estimate')
    call('a', estimates + '/' + missing['id'], expected=404)
    post(internal, standard(editionId=str(uuid4())), 404)
    buy = {'amount': '50', 'currency': 'EUR', 'pack': 'RING', 'quantity': 2, 'discount': '10', 'validFrom': '2026-03-01'}
    edition = {'kind': 'purchase', 'supplier': 'INTERN', 'revision': 0, 'terms': buy, 'reason': 'Vertraulicher Einkauf'}
    offer = post(price + '/editions', edition)
    post(price + '/editions', edition | {'revision': 1, 'terms': buy | {'validFrom': '2026-05-01', 'amount': '70'}})
    allow(3, 'catalog.products.read', 'sales.costs.read', 'sales.costs.calculate', 'catalog.purchase.read')
    post(internal, standard(), 403, 'b')
    allow(4, 'catalog.products.read', 'sales.costs.read', 'sales.costs.calculate', 'catalog.purchase.read',
          'catalog.assemblies.read')
    automatic = standard()
    calculated = post(internal, automatic, actor='b')
    source = calculated['lines'][0]
    require(calculated['state'] == 'eligible' and source['source']['id'] == offer['id']
            and source['source']['supplier'] == 'INTERN' and source['source']['revision'] == 1
            and source['quantity'] == '50' and source['cost'] == '90.00' and calculated['lines'][1]['quantity'] == '10'
            and calculated['totals']['costs'] == '440.00' and calculated['totals']['net'] == '720.00',
            'Fixed edition resolves two kits, 50 metres, ten worker hours and the exact dated pack price')
    approx = estimates + '/' + calculated['id']
    call('b', approx, expected=403)
    allow(5, 'sales.estimates.read')
    result_doc = call('b', approx)
    require(result_doc['notice'] == 'Unverbindlicher Kostenvoranschlag' and
            [r['net'] for r in result_doc['items']] == ['90.00', '630.00'] and
            'KIT-2' in str(result_doc['assumptions']) and 'INTERN' not in str(result_doc)
            and 'Vertraulicher Einkauf' not in str(result_doc), 'Nonbinding terms, amounts and public assumptions are explicit')
    bill = Request(base + '/api/v1/tenants' + approx + '/pdf', headers={
        'Authorization': 'Bearer ' + (accounts / 'b').read_text().strip()})
    with build_opener(ProxyHandler({})).open(bill, timeout=10) as response:
        assert response.headers.get_content_disposition() == 'attachment' and 'no-store' in response.headers['Cache-Control']
        content = response.read()
    rendered = subprocess.run(['pdftotext', '-layout', '-', '-'], input=content, capture_output=True,
                              check=True, timeout=10).stdout.decode()
    require(content.startswith(b'%PDF-') and 'Unverbindlicher Kostenvoranschlag' in rendered and '720,00 EUR' in rendered
            and 'Kupferrohr' in rendered and 'Rohr montieren' in rendered and 'KIT-2' in rendered and
            all(value not in rendered for value in ('INTERN', 'Interne Vorgabe', '440,00', '350,00', 'Marge',
                                                    'Vertraulicher Einkauf', 'Mindestmarge', 'Gewinn')),
            'Customer PDF contains no internal rates, contribution, supplier codes or approval rules')
    allow(6)
    call('b', approx + '/pdf', expected=403)
    call('b', internal + '/' + calculated['id'], expected=403)
    call('b', estimates, expected=403)
    changed = settings | {'revision': 1, 'minimumBps': 8000, 'reason': 'Neue Mindestmarge'}
    with ThreadPoolExecutor(max_workers=2) as pool:
        status = list(pool.map(lambda _: configure(changed, None), range(2)))
    post(internal, request(), 409)
    denied = post(internal, request(policyRevision=2))
    require(sorted(status) == [200, 409] and denied['state'] == 'under-margin' and call('a', path) == result and
            call('a', approx) == result_doc, 'Revised policy is atomic and never changes earlier calculations or public estimates')
    tid = root[1:]
    require(sql(f"SELECT count(*) FROM sales.cost_policy WHERE tenant_id='{tid}'").stdout.strip() == '2' and
            sql(f"SELECT count(*) FROM sales.estimate WHERE tenant_id='{tid}'").stdout.strip() == '3' and
            sql(f"SELECT count(*) FROM projects.customer_order WHERE tenant_id='{tid}'").stdout.strip() == '0',
            'Creation logs two policies, three eligible estimates and no sales order')
    for table in ('cost_policy', 'calculation', 'estimate'):
        require(sql(f"SELECT count(*) FROM sales.{table} WHERE tenant_id='{tid}'",
                    'craftos_host_runtime').stdout.splitlines()[-1] == '0', 'No unscoped read of sales.' + table)
    isolated = sql(f"""BEGIN; SET LOCAL craftos.tenant_id='{tid}';
        SET LOCAL craftos.actor_id='{peer}'; SET LOCAL craftos.membership_id='{member['membershipId']}';
        SET LOCAL craftos.operation='sales.estimate.read';
        SELECT (SELECT count(*) FROM sales.cost_policy),(SELECT count(*) FROM sales.calculation),
               (SELECT count(*) FROM sales.estimate); ROLLBACK;""", 'craftos_host_runtime')
    require('0|0|3' in isolated.stdout.splitlines(), 'Estimate database scope cannot read inputs, margins or cost policy')

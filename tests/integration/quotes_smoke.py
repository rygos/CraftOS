"""Two quotation variants and two language editions through the live HTTP service."""
import base64
import subprocess
from urllib.request import build_opener, ProxyHandler, Request
from urllib.error import HTTPError
from uuid import uuid4

from quote_history_smoke import verify_history
from quote_approval_smoke import verify_approvals
from project_work_smoke import verify_project_work
from tenancy_smoke import client


def verify_quotes(base, accounts, sql, require, recipients, *, capture=None):
    call = client(base, accounts)
    peer = call('b')['userId']
    tid = call('a', method='POST', expected=201, body={'requestId': str(uuid4()), 'name': 'Angebotswerkstatt'})['id']
    root = '/' + tid
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    member = call('a', root + '/permissions')['members'][0]
    companies = root + '/organization/companies'

    def post(path, body, expected=200, account='a'):
        return call(account, path, method='POST', body=body, expected=expected)

    def change(path, data, method='POST'):
        revision = call('a', root)['revision']
        return call('a', path, method=method, body={'revision': revision} | data)

    def company(name):
        current = change(companies, {'name': name, 'legalForm': 'GmbH', 'seat': 'Bremen'})['selected']['id']
        config = companies + '/' + current + '/configuration'
        change(config + '/modules/M36', {'enabled': True}, 'PUT')
        header = change(config + '/letterheads', {'lines': name + '\nKajenweg 22\n28195 Bremen'})['letterheads'][0]
        return current, header['id'], root + '/documents/companies/' + current + '/templates'

    def permit(revision, *grants):
        call('a', root + '/permissions/members/' + peer, method='PUT', body={'membershipId': member['membershipId'],
             'revision': revision, 'roleIds': [], 'allow': list(grants), 'deny': []})

    north, header, forms = company('Werkraum Nord GmbH')
    south, other, elsewhere = company('Werkraum Süd GmbH')
    customer = post(root + '/crm/customers', {'requestId': str(uuid4()), 'customer': {
        'number': 'W-539', 'kind': 'business', 'name': 'Bauverein Hafen'}}, 201)['customer']
    clients = root + '/crm/customers/' + customer['id']
    address = post(clients + '/addresses', {'revision': customer['revision'], 'address': {
        'kind': 'billing', 'street': 'Am Speicher 17', 'city': 'Bremen', 'postalCode': '28195', 'country': 'de'}})
    selected = call('a', clients + '/addresses/selection', method='PUT', body={'revision': address['revision'],
        'addresses': [{'kind': 'billing', 'addressId': address['addresses'][0]['id']}], 'parties': []})
    field = {'code': 'SERVICE', 'label': 'Kontakt', 'edition': 0, 'value': 'Service 372', 'access': 'released'}
    post(forms + '/fields', field)

    def pixel(x, y):
        active = 9 <= y < 87 and 10 <= x < 88
        if active and abs(y - 47) + abs(x - 49) < 27:
            return bytes((255, 255, 255))
        if active or (102 < x < 218 and (19 <= y < 33 or 43 <= y < 57 or 67 <= y < 81)):
            return bytes((28, 72, 131))
        return bytes((255, 255, 255))

    logo = base64.b64encode(b''.join(pixel(x, y) for y in range(96) for x in range(240))).decode()
    template = {'edition': 0, 'name': 'Angebot Inland', 'letterheadId': header, 'brand': 'WERKRAUM NORD',
                'color': 'blue', 'logo': logo, 'body': 'Vielen Dank für Ihre Anfrage.\n{{text}}\n{{feld.SERVICE}}'}
    for malformed in ('zu kurz', '?' * len(logo), logo + 'AAAA'):
        post(forms, template | {'logo': malformed}, 400)
    de = post(forms, template)
    en = post(forms, template | {'name': 'Quotation', 'body': 'Thank you for your enquiry.\n{{text}}\n{{feld.SERVICE}}'})
    foreign = post(elsewhere, template | {'letterheadId': other, 'body': '{{text}}'})
    require(de['logo'] == en['logo'] == logo, 'Template editions preserve normalized RGB pixels and reject malformed images')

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

    package = post(catalog + '/assemblies', {'number': 'PA-40', 'unit': 'SET', 'kind': 'package',
                   'contents': {'name': 'Anschluss herstellen', 'reason': 'Montage', 'parts': [
                       {'quantity': '2', 'childEditionId': kit['editionId']}]}})['item']
    sales = root + '/sales'
    call('a', sales + '/cost-policy', method='PUT', body={'revision': 0, 'wage': '35', 'rate': '90',
         'currency': 'EUR', 'minimumBps': 2000, 'reason': 'Interne Ansätze'})
    estimate = post(sales + '/calculations', {'requestId': str(uuid4()), 'policyRevision': 1, 'title': 'Planung',
                    'priceDate': '2026-03-04', 'items': [{'kind': 'labor', 'name': 'Detailplanung', 'unit': 'H',
                    'quantity': '2', 'priceUnit': '1'}], 'terms': {}})
    quotes = sales + '/quotes'
    listing = quotes + '?companyId=' + north
    required = {'kind': 'fixed', 'selected': True, 'estimateId': estimate['id'], 'englishName': 'Planning'}
    basic = {'kind': 'alternative', 'group': 'A', 'selected': True, 'unitNet': '520.50', 'quantity': '2',
             'assembly': {'assemblyId': kit['id'], 'editionId': kit['editionId']},
             'englishName': 'Fitting kit', 'package': 'Montage', 'englishPackage': 'Installation'}
    premium = basic | {'selected': False, 'englishName': 'Connection service', 'unitNet': '1300', 'quantity': '1',
                       'assembly': {'assemblyId': package['id'], 'editionId': package['editionId']}}
    option = {'kind': 'optional', 'selected': True, 'quantity': '1.5', 'name': 'Abdeckhaube', 'englishName': 'Cover',
              'unit': 'M', 'unitNet': '20.50', 'package': 'Montage', 'englishPackage': 'Installation'}
    demand = {'kind': 'demand', 'selected': False, 'quantity': '2', 'name': 'Nacharbeit', 'englishName': 'Rework',
              'unit': 'H', 'unitNet': '80'}
    first = {'name': 'Grundausstattung', 'englishName': 'Standard', 'items': [required, basic, premium, option, demand]}
    second = {'name': 'Komfort', 'englishName': 'Comfort', 'items': [required, basic | {'selected': False},
              premium | {'selected': True}, option | {'selected': False}, demand | {'selected': True}]}
    form = {'formId': de['id'], 'edition': 1, 'title': 'Anschluss im Werkraum', 'message': 'Für die Halle im Erdgeschoss.'}
    language = {'formId': en['id'], 'edition': 1, 'title': 'Workshop connection', 'message': 'For the ground floor hall.'}

    def request(**overrides):
        return {'requestId': str(uuid4()), 'companyId': north, 'customerId': customer['id'],
            'customerRevision': selected['revision'], 'issued': '2026-03-04', 'validUntil': '2026-04-04',
            'currency': 'EUR', 'german': form, 'english': language, 'variants': [first, second]} | overrides

    post(quotes, request(customerRevision=1), 409)
    post(quotes, request(german=form | {'formId': foreign['id']}), 404)
    post(quotes, request(german=form | {'edition': 2}), 409)
    post(quotes, request(german=form | {'message': ''}), 400)
    post(quotes, request(currency='USD'), 409)
    post(quotes, request(variants=[first | {'items': [required | {'unitNet': '1'}]}]), 400)
    post(quotes, request(variants=[first | {'items': [basic, premium | {'selected': True}]}]), 400)
    post(quotes, request(variants=[first | {'items': [basic | {'selected': False}, premium, required]}]), 400)
    post(quotes, request(variants=[first | {'items': [option | {'kind': 'fixed', 'net': '2'}]}]), 400)
    post(quotes, request(variants=[first | {'items': [basic | {'assembly': premium['assembly'] |
         {'editionId': kit['editionId']}}, premium]}]), 404)
    require(not call('a', listing)['items'], 'Invalid editions, selections, price overrides and foreign forms leave no draft')

    payload = request()
    quote = post(quotes, payload)
    path = quotes + '/' + quote['id']
    detail = path + '?companyId=' + north + '&revision=1'
    post(quotes, payload | {'validUntil': '2026-03-16'}, 409)
    require(quote == post(quotes, payload) == call('a', detail) and len(call('a', listing)['items']) == 1
            and quote['customer']['addresses'][0]['street'] == 'Am Speicher 17',
            'A quotation freezes selected billing data, one edition and the exact request identity')
    call('a', path + '?companyId=' + south + '&revision=1', expected=404)
    call('a', detail.replace('revision=1', 'revision=2'), expected=404)
    va, vb = quote['variants']
    require(va['net'] == '1251.75' and va['packages'][0]['net'] == '1071.75'
            and vb['net'] == '1640.00' and vb['packages'][0]['net'] == '1300.00'
            and va['items'][0]['net'] == '180.00' and va['items'][2]['assembly']['kind'] == 'package'
            and va['items'][1]['assembly']['components'][0]['quantity'] == '50',
            'Two equipment variants account independently for fixed, alternative, optional and requested work')
    choose = {'companyId': north, 'revision': 1, 'variantId': va['id'], 'language': 'de'}
    selection = path + '/selection'
    ids = [row['id'] for row in va['items']]
    for subset in ([ids[0]], ids, [ids[1]], [ids[0], ids[1], ids[1]],
                   [ids[0], ids[1], vb['items'][4]['id']]):
        post(selection, choose | {'selected': subset}, 400)
    post(selection, choose | {'variantId': str(uuid4())}, 404)
    post(selection, choose | {'revision': 7}, 404)
    post(selection, choose | {'net': '0.01'}, 400)
    preview = post(selection, choose | {'selected': [ids[0], ids[2], ids[4]]})
    german = post(selection, choose)
    english = post(selection, choose | {'language': 'en'})
    require(preview['net'] == '1640.00' and german['net'] == english['net'] == '1251.75' and
            [r['net'] for r in german['items']] == [r['net'] for r in english['items']] and
            german['items'][1]['name'] == 'Montagesatz' and english['items'][1]['name'] == 'Fitting kit' and
            all(word not in str(german) for word in ('components', 'estimateId', 'Interne Ansätze', 'Kupferrohr')),
            'Repricing validates every selected ID without rewriting the saved choice or returning component data')

    def pdf(record, locale, expected=200, account='a'):
        url = (base + '/api/v1/tenants' + quotes + '/' + record['id'] + '/pdf?companyId=' + north +
               '&revision=' + str(record['revision']) + '&variantId=' + record['variants'][0]['id'] + '&language=' + locale)
        return document(url.removeprefix(base + '/api/v1'), account, expected)

    def document(route, account, expected=200, session=None, *, xml=False):
        access = session if session else (accounts / account).read_text().strip()
        req = Request(base + '/api/v1' + route, headers={'Authorization': 'Bearer ' + access})
        try:
            response = build_opener(ProxyHandler({})).open(req, timeout=15)
        except HTTPError as error:
            response = error
        with response:
            assert response.status == expected, (response.status, expected)
            if expected != 200:
                return None
            assert 'no-store' in response.headers['Cache-Control']
            assert response.headers.get_content_disposition() == 'attachment'
            result = response.read()
        if xml:
            assert response.headers.get_content_type() == 'application/xml'
            if capture:
                capture('angebot-auftrag.xml', result)
            return result
        assert result.startswith(b'%PDF-') and result.rstrip().endswith(b'%%EOF')
        return result

    def inspect(content, *command):
        return subprocess.run(command, input=content, capture_output=True, check=True, timeout=15).stdout.decode()

    def rendered(content):
        return inspect(content, 'pdftotext', '-layout', '-', '-')

    left, right = pdf(quote, 'de'), pdf(quote, 'en')
    one, two = rendered(left), rendered(right)
    require(all(word in one and word not in two for word in ('Angebotsentwurf', 'Montagesatz', 'nicht enthalten',
            'Für die Halle', '1.251,75 EUR', '04.03.2026')) and
            all(word in two and word not in one for word in ('Draft quotation', 'Fitting kit', '2 sets', 'excluded',
            'Thank you for your enquiry', '1,251.75 EUR', '04 Mar 2026')),
            'German and English PDFs localize fixed text, positions, dates and amounts of the same revision')
    require(all(word in one and word in two for word in ('WERKRAUM NORD', 'Kajenweg 22', 'Service 372', 'Am Speicher 17')) and
            all(word not in one + two for word in ('EP-552', 'INTERN', 'Kupferrohr', 'Detailplanung', 'Interne Ansätze')) and
            all(any(row.split()[3:5] == ['240', '96'] for row in inspect(document, 'pdfimages', '-list', '-').splitlines()[2:])
                for document in (left, right)), 'Both customer PDFs embed the actual logo without internal components or supplier data')
    pdf(quote, 'fr', 400)
    partial = post(quotes, request(variants=[first | {'items': [required, option | {'englishName': ''}]}]))
    pdf(partial, 'en', 409)
    untranslated = post(quotes, request(english=None))
    pdf(untranslated, 'en', 409)
    require('Für die Halle' in rendered(pdf(partial, 'de')), 'Missing foreign texts block only the incomplete language edition')

    base_grants = ('crm.customers.read', 'crm.addresses.read', 'sales.quotes.read', 'documents.templates.read')
    permit(0, *base_grants)
    overview = quotes + '/overview?through=2026-03-07&companyId=' + north
    availability = quotes + '/availability?companyId=' + north
    call('b', availability, expected=404)
    require(call('a', availability) == {'enabled': True}, 'The dashboard can check quote availability without data')
    call('b', overview, expected=404)
    call('a', quotes + '/overview?through=0001-01-01&companyId=' + north, expected=400)
    require(not call('a', overview.replace(north, south))['total'], 'The quote chart never mixes companies')
    call('b', detail, expected=404)
    change(companies + '/' + north + '/members/' + peer + '/fields', {'legalForm': 'hidden', 'seat': 'read'}, 'PUT')
    visible = call('b', detail)
    access = call('b', root + '/workspace')
    require(access['quotes'] and access['customers'] and not access['catalog'] and not access['costs']
            and call('b', overview) == call('a', overview), 'Dashboard reads follow delegated module and company rights')
    require(visible['variants'][0]['items'][1]['assembly'] is None and
            visible['variants'][0]['items'][0]['estimateId'] is None,
            'Quotation readers without catalogue or estimate access cannot see their internal references')
    pdf(quote, 'en', 403, 'b')
    post(quotes, request(), 403, 'b')
    permit(1, *base_grants, 'sales.quotes.compose', 'sales.quotes.print', 'documents.templates.print')
    post(quotes, request(), 403, 'b')
    post(quotes, request(variants=[first | {'items': [basic, premium]}]), 403, 'b')
    require('Fitting kit' in rendered(pdf(quote, 'en', 200, 'b')),
            'Printing requires distinct rights and never grants access to the original assembly')
    legal = post(forms, template | {'body': '{{rechtsform}}\n{{text}}'})
    restricted = post(quotes, request(german=form | {'formId': legal['id']}))
    call('b', detail.replace(quote['id'], restricted['id']), expected=404)
    pdf(restricted, 'en', 404, 'b')
    require('GmbH' in rendered(pdf(restricted, 'de')), 'A frozen layout still checks access to hidden company fields')

    long = post(quotes, request(german=form | {'message': '\n'.join('Schritt ' + str(i) for i in range(90))},
        variants=[first | {'items': [option | {'kind': 'fixed', 'name': 'Position ' + str(i)} for i in range(50)]}]))
    long_text = rendered(pdf(long, 'de'))
    require('Schritt 89' in long_text and 'Position 49' in long_text and 'Seite 3' in long_text and
            long_text.count('1.537,50 EUR') == 2, 'Long quotations paginate introductions and keep the last package and total')

    history, replay, extension = verify_history(call, post, permit, base_grants, quote, payload, quotes, south,
                                              pdf, rendered, sql, require)

    withdraw_without_text = verify_approvals(call, post, permit, base_grants, request, quotes, south,
                                             sql, require, document, rendered, recipients)

    project_document = verify_project_work(call, post, permit, require, sql, root, north, south, customer['id'])

    post(catalog + '/assemblies/' + kit['id'] + '/versions', {'revision': 1, 'contents': {
        'name': 'Neuer Bausatz', 'reason': 'Menge geändert', 'parts': [{'quantity': '1', 'variantId': variant, 'pack': 'RING'}]}})
    published = post(forms, template | {'id': de['id'], 'edition': 1, 'brand': 'NEUE MARKE', 'logo': None,
        'body': 'Geänderter Einstieg\n{{text}}\n{{feld.SERVICE}}'})
    post(forms + '/fields', field | {'edition': 1, 'value': 'Service 998'})
    post(quotes, request(), 409)
    require(call('a', detail) == quote and rendered(pdf(quote, 'de')) == one and
            'NEUE MARKE' not in one and 'Service 998' not in one and published['edition'] == 2,
            'Logo, wording, component quantities and layout survive changes to templates, fields and master data')
    post(forms + '/fields', field | {'edition': 2, 'access': 'blocked'})
    post(quotes, request(german=form | {'edition': 2}), 404)
    post(quotes, payload, 404)
    call('a', history + '?companyId=' + north, expected=404)
    post(history, replay, 404)
    post(history, extension, 404)
    call('a', detail, expected=404)
    pdf(quote, 'de', 404)
    withdraw_without_text()
    post(forms + '/fields', field | {'edition': 3, 'value': 'Service 216'})
    require(call('a', detail) == quote and rendered(pdf(quote, 'de')) == one,
            'Withdrawing a field prevents new use, old downloads and idempotent replay until released again')
    other_tenant = call('a', method='POST', expected=201, body={'requestId': str(uuid4()), 'name': 'Weitere Firma'})['id']
    call('a', detail.replace(tid, other_tenant), expected=404)
    post(quotes.replace(tid, other_tenant), request(), 404)
    post(history.replace(tid, other_tenant), extension, 404)
    fifth = post(history, extension)
    require(fifth['revision'] == 5 and fifth['german']['brand'] == 'WERKRAUM NORD'
            and fifth['variants'][0]['items'][1]['assembly'] == quote['variants'][0]['items'][1]['assembly'],
            'Field withdrawal blocks revisions and later extension preserves the historical layout and components')
    require(sql("SELECT count(*) FROM sales.quote_revision", role='craftos_host_runtime').stdout.splitlines()[-1] == '0',
            'Tenant and company scope are mandatory for quotation history')
    change(companies + '/' + north + '/configuration/modules/M36', {'enabled': False}, 'PUT')
    require(call('a', availability) == {'enabled': False}, 'Disabled offers expose only their availability flag')
    call('a', overview, expected=403)
    call('a', detail, expected=403)
    pdf(quote, 'de', 403)
    series = root + '/projects/companies/' + north + '/order-series'
    call('a', series, method='PUT', body={'revision': 2, 'pattern': 'F-{NR}', 'digits': 6, 'first': 110,
         'reason': 'Verlängerung'}, expected=403)
    post(root + '/projects/customers/' + customer['id'] + '/orders',
         {'companyId': north, 'title': 'Ohne Lizenz', 'requestId': str(uuid4())}, 403)
    require(not call('a', series)['licensed'], 'A suspended company cannot change or use its custom number series')
    require(call('a', quotes + '?companyId=' + south)['items'] == [], 'Company-specific module suspension also blocks PDF access')
    return project_document

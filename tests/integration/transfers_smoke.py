"""Exercise consolidation and the complete file exchange against real module storage."""
from base64 import b64encode
from concurrent.futures import ThreadPoolExecutor
from io import BytesIO
import json
from urllib.request import build_opener, ProxyHandler, Request
from uuid import uuid4
from zipfile import ZipFile

from tenancy_smoke import client


def verify_transfers(base, accounts, sql, require):
    call = client(base, accounts)

    def post(path, body, expected=200, account='a'):
        return call(account, path, method='POST', body=body, expected=expected)

    def tenant(name):
        return '/' + post('', {'name': name, 'requestId': str(uuid4())}, 201)['id']

    root, other = tenant('Bestandsabgleich'), tenant('Zweite Kartei')
    peer = call('b')['userId']
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    member = call('a', root + '/permissions')['members'][0]
    call('a', root + '/permissions/members/' + peer, method='PUT', body={
        'membershipId': member['membershipId'], 'revision': 0, 'roleIds': [], 'deny': [],
        'allow': ['crm.customers.read', 'crm.customers.edit', 'crm.contacts.read', 'crm.contacts.edit',
                  'catalog.products.read', 'catalog.products.edit']})
    crm = root + '/crm/customers'
    endpoint = root + '/transfers'

    def add(key, name, contacts=None, where=root):
        return post(where + '/crm/customers', {'requestId': str(uuid4()), 'customer': {
            'number': key, 'name': name, 'kind': 'business', 'contacts': contacts}}, 201)

    master = add('WERK-1', 'Berg und Tal', [{'name': 'Eva Berg'}, {'name': 'Theo Tal'}])
    person = master['contacts'][0]['id']
    source = add('ALT-1', 'BERG UND TAL', [{'id': person}, {'name': 'Karl See'}])
    by_name = add('ALT-2', 'Berg und Tal')
    unrelated = add('FREI', 'See und Hang')
    foreign = add('ALT-1', 'BERG UND TAL', where=other)
    main = crm + '/' + master['customer']['id']
    old = crm + '/' + source['customer']['id']
    proposal = call('a', main + '/candidates')
    require({c['number'] for c in proposal['items']} == {'ALT-1', 'ALT-2'}
            and not call('b', main)['canConsolidate'] and master['canConsolidate'],
            'Only same-kind name or shared-contact candidates appear in the owner workflow')
    call('b', main + '/candidates', expected=403)
    result = post(old + '/properties', {'number': 'P-1', 'name': 'Hinterhaus'})
    links = {'customerId': source['customer']['id'], 'propertyId': result['property']['id']}
    doc = post(root + '/documents', {'title': 'Altvertrag', 'links': links, 'team': True,
        'fileName': 'Anhang.txt', 'format': 'txt', 'content': b64encode(b'Altvertrag').decode()})
    claim = {'sourceId': source['customer']['id'], 'sourceRevision': 1, 'targetRevision': 1,
             'sourceNumber': 'ALT-1', 'confirmed': True}
    post(main + '/merge', claim, 403, 'b')
    for fault, status in [({'sourceId': foreign['customer']['id']}, 404), ({'confirmed': False}, 400),
                          ({'sourceId': master['customer']['id']}, 400), ({'sourceNumber': 'ALT-2'}, 409),
                          ({'sourceRevision': 2}, 409), ({'targetRevision': 2}, 409),
                          ({'sourceId': unrelated['customer']['id'], 'sourceNumber': 'FREI'}, 409)]:
        post(main + '/merge', claim | fault, status)
    require(call('a', old) == source and call('a', main) == master,
            'Rejected cross-tenant, stale and unconfirmed merges preserve both complete records')
    with ThreadPoolExecutor(max_workers=2) as workers:
        outcomes = list(workers.map(lambda _: post(main + '/merge', claim, None), range(2)))
    previous, current = call('a', old), call('a', main)
    require(sorted(outcomes) == [200, 409] and current['customer']['revision'] == 2 and
            {c['name'] for c in current['contacts']} == {'Eva Berg', 'Theo Tal', 'Karl See'} and
            previous['customer']['archived'] and previous['contacts'] == source['contacts'] and
            previous['mergedInto'] == current['customer'] and
            call('a', main + '/sources')['items'] == [previous['customer']],
            'Exactly one concurrent confirmation links both directions without losing or doubling contacts')
    call('a', old + '/archive', method='PUT', body={'archived': False, 'revision': 2}, expected=409)
    second = crm + '/' + by_name['customer']['id']
    require(call('a', second + '/candidates')['items'] == [], 'A primary record cannot become a chained alias')
    for consumer in ('sales/quotation-subject', 'field-service/visit-site'):
        resolved = post(root + '/' + consumer, links)['reference']
        require(resolved['customerId'] == links['customerId'] and resolved['customerNumber'] == 'WERK-1'
                and resolved['propertyId'] == links['propertyId'], 'Historical building reference resolves in ' + consumer)
    view = call('a', root + '/documents/' + doc['id'])
    require(view['links']['customerId'] == links['customerId'] and 'WERK-1' in view['labels']['customer'],
            'A released document retains its old reference and displays the primary number')
    tid = root[1:]
    for table in ('customer_merge', 'import_link'):
        require(sql(f'SELECT count(*) FROM crm.{table}', 'craftos_host_runtime').stdout.splitlines()[-1] == '0',
                f'Runtime without scope cannot read crm.{table}')
    require(sql(f"""SELECT count(*) FROM crm.customer_merge m JOIN crm.change_log a
        ON (a.tenant_id,a.subject_id,a.revision,a.actor_id)=(m.tenant_id,m.source_id,m.source_revision+1,m.actor_id)
        JOIN crm.change_log b ON (b.tenant_id,b.subject_id,b.revision,b.actor_id)=
          (m.tenant_id,m.target_id,m.target_revision+1,m.actor_id)
        WHERE m.tenant_id='{tid}' AND a.action='customer.archived' AND b.action='customer.updated'""").stdout.strip() == '1',
        'One immutable source and target pair agrees with both actor-specific audit revisions')

    def file(data, profile='customers', kind='json'):
        if kind == 'json':
            data = json.dumps(data).encode()
        return {'format': kind, 'profile': profile, 'content': b64encode(data).decode()}

    def preview(data, where=root):
        return post(where + '/transfers/preview', data)

    def commit(data, check, status=200, where=root, **extra):
        return post(where + '/transfers/commit',
                    {'confirmed': True, 'ticket': check['ticket'], 'file': data} | extra, status)

    def export(where, profile, kind, after=None):
        body = {'format': kind, 'profile': profile, 'after': after}
        request = Request(base + '/api/v1/tenants' + where + '/transfers/export', data=json.dumps(body).encode(),
            headers={'Authorization': 'Bearer ' + (accounts / 'a').read_text().strip(), 'Content-Type': 'application/json'})
        with build_opener(ProxyHandler({})).open(request, timeout=10) as response:
            assert response.headers['Content-Disposition'].startswith('attachment;')
            assert 'no-store' in response.headers['Cache-Control']
            assert response.headers['X-Content-Type-Options'] == 'nosniff'
            return response.read(), response.headers.get('X-CraftOS-Next')

    legacy = ('Kundennummer;Firma;Vorname;Nachname;E-Mail;Telefon\r\n'
              'K-012;"Büro; Süd";Eva;Frost;frost@example.test;+49 123\r\n'
              'K-016;;Uwe;Stein;stein@example.test;1234\r\n').encode()
    data = file(legacy, 'tooltime', 'csv')
    for route, payload in [('preview', data), ('commit', {'file': data, 'ticket': 'test', 'confirmed': True}),
                           ('export', {'format': 'csv', 'profile': 'customers'})]:
        post(endpoint + '/' + route, payload, 403, 'b')
    post(endpoint + '/export', {'format': 'json', 'profile': 'tooltime'}, 400)
    post(endpoint + '/preview', data | {'profile': 'unknown'}, 400)
    post(endpoint + '/preview', data | {'content': 'invalid'}, 400)
    post(endpoint + '/preview', data | {'content': b64encode(b'a' * 1048577).decode()}, 400)
    plan = preview(data)
    require(plan['counts']['rows'] == plan['counts']['created'] == plan['counts']['newContacts'] ==
            plan['counts']['newLinks'] == 2 and plan['ticket'] and not plan['committed'] and not plan['issues'],
            'A mapped ToolTime preview reports separate counts for clients, contacts and links')
    commit(data, plan, 400, confirmed=False)
    commit(data, plan, 409, other)
    commit(data | {'format': 'xlsx'}, plan, 409)
    changed = file(legacy.replace(b'Frost', b'Warm'), 'tooltime', 'csv')
    commit(changed, plan, 409)
    require(post(crm + '/search', {'term': 'K-01'})['items'] == [], 'Preview, cancellation and changed files write nothing')
    initial = commit(data, plan)
    commit(data, plan, 409)
    replay = commit(data, preview(data))
    require(initial['committed'] and initial['ticket'] is None and initial['counts'] == plan['counts'] and
            replay['counts']['created'] == replay['counts']['newContacts'] == replay['counts']['newLinks'] == 0 and
            replay['counts']['matched'] == replay['counts']['knownContacts'] == replay['counts']['knownLinks'] == 2 and
            sql(f"SELECT count(*) FROM crm.import_link WHERE tenant_id='{tid}' AND origin='tooltime'").stdout.strip() == '4',
            'Reconciliation and repeated imports preserve four external identities and two unique links')
    require(preview(changed)['issues'] == [{'line': 2, 'code': 'contact-conflict'}] and
            post(crm + '/search', {'term': 'K-012'})['items'][0]['name'] == 'Büro; Süd',
            'Changed data under an existing mapping cannot overwrite a contact')

    row = {'Kundenbezug': 'U-1', 'Nummer': 'TEST-1', 'Art': 'private', 'Name': 'Erika "Winter"',
           'Kontaktbezug': 'P-1', 'Kontakt': 'Lena', 'E-Mail': 'lena@example.test', 'Telefon': '+49 12345'}
    second_row = row | {'Kundenbezug': 'U-2', 'Nummer': 'TEST-2', 'Name': '=Summe; Test'}
    for malformed in (file([row, row]), file([row, second_row | {'Kontakt': 'Anderer Name'}]),
                      file([row, row | {'Kundenbezug': 'U-2'}]), file([row | {'Unbekannt': 'Wert'}]),
                      file([row | {'Telefon': 'unbekannt'}]), file([row, second_row | {'Art': '???'}]),
                      file([row] * 201), file(b'kaputt', 'customers', 'xlsx'),
                      file(b'Kundennummer;Firma;Vorname;Nachname;E-Mail;Telefon\r\nK-7;=1+1;A;B;;', 'tooltime', 'csv')):
        denied = preview(malformed)
        assert denied['issues'] and not denied['ticket'] and not denied['committed']
    require(not post(crm + '/search', {'term': 'TEST-'})['items'],
            'Invalid, oversized, mixed, ambiguous and formula inputs are rejected as whole batches')
    paired = file([row, second_row])
    report = commit(paired, preview(paired))
    require(report['counts']['newContacts'] == 1 and report['counts']['newLinks'] == 2,
            'Two independent customer keys retain one shared source contact')
    product = {'Nummer': 'A-7', 'Name': 'Hahn', 'Hersteller': 'M-A', 'Herstellername': 'Armaturen AG',
               'Herstellerartikel': 'G-007', 'Gruppe': 'SAN', 'Gruppenname': 'Sanitär'}
    product_b = product | {'Nummer': 'B-7', 'Hersteller': 'M-B', 'Herstellername': 'Bau AG'}
    source_list = file([product, product_b], 'catalog')
    articles = commit(source_list, preview(source_list))
    require(articles['counts']['created'] == articles['counts']['manufacturers'] == 2 and
            articles['counts']['groups'] == 1 and preview(source_list)['counts']['matched'] == 2,
            'Identical maker codes from two manufacturers become two distinct catalog items')
    for maker in ('A', 'B'):
        item = post(root + '/catalog/products/find', {'kind': 'manufacturer', 'partner': 'M-' + maker, 'number': 'G-007'})
        assert item['product']['number'] == maker + '-7' and item['variants'][0]['code'] == 'STD'
    new = product | {'Nummer': 'NEU', 'Herstellerartikel': 'NEU-1'}
    for conflict in (product | {'Nummer': 'A-9'}, product | {'Herstellerartikel': 'G-008'},
                     product | {'Name': 'Geändert'}, product | {'Herstellername': 'Andere Firma'},
                     product | {'Gruppenname': 'Sonstige'}, new, product | {'Nummer': 'B-7'}):
        bad = preview(file([new, conflict], 'catalog'))
        assert bad['issues'][0]['line'] == 3 and not bad['ticket']
    post(root + '/catalog/products/find', {'kind': 'internal', 'number': 'NEU'}, 404)
    require(sql(f"SELECT count(*) FROM catalog.product WHERE tenant_id='{tid}'").stdout.strip() == '2',
            'Disagreement between either index or master record aborts other valid product lines')
    require(sql(f"SELECT count(*) FROM crm.import_link WHERE tenant_id='{tid}'",
                'craftos_host_runtime').stdout.splitlines()[-1] == '0',
            'A guessed tenant id does not reveal populated source mappings')
    for kind in ('json', 'csv', 'xlsx'):
        destination = tenant('Rundlauf ' + kind)
        for profile in ('customers', 'catalog'):
            blob, following = export(root, profile, kind)
            assert not following
            if kind == 'xlsx':
                with ZipFile(BytesIO(blob)) as archive:
                    sheet = archive.read('xl/worksheets/sheet1.xml')
                    assert b'inlineStr' in sheet and b'<f>' not in sheet
            if kind == 'csv' and profile == 'customers':
                assert b'"~=Summe; Test"' in blob and b'"~+49 12345"' in blob
            case = {'profile': profile, 'format': kind, 'content': b64encode(blob).decode()}
            count = 7 if profile == 'customers' else 2
            old_plan = preview(case)
            assert old_plan['counts']['matched'] == count and not old_plan['issues']
            fresh = commit(case, preview(case, destination), where=destination)
            again = commit(case, preview(case, destination), where=destination)
            require(fresh['counts']['created'] == count and again['counts']['matched'] == count and
                    again['counts']['created'] == 0 and not again['issues'],
                    f'{kind} round trip restores {profile} to a fresh tenant and is repeatable')
        migrated, _ = export(destination, 'customers', 'json')
        copies = [c for c in json.loads(migrated) if c['Nummer'].startswith('TEST-')]
        require(len(copies) == 2 and copies[0]['Kontaktbezug'] == copies[1]['Kontaktbezug'] and
                {c['Name'] for c in copies} == {row['Name'], second_row['Name']} and
                all(c['Telefon'] == '+49 12345' for c in copies), f'{kind} preserves escaping, text and contact sharing')
    page = file([product | {'Nummer': 'P-' + str(i), 'Herstellerartikel': 'HP-' + str(i)} for i in range(200)], 'catalog')
    commit(page, preview(page))
    first, pivot = export(root, 'catalog', 'json')
    last, end = export(root, 'catalog', 'json', pivot)
    require(len(json.loads(first)) == 200 and len(json.loads(last)) == 2 and pivot and not end and
            len({p['Nummer'] for p in json.loads(first) + json.loads(last)}) == 202,
            'Bounded continuation returns all 202 catalog records once')

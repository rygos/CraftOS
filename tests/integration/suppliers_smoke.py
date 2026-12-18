from concurrent.futures import ThreadPoolExecutor
from datetime import date, timedelta
from uuid import uuid4

from tenancy_smoke import client


def verify_suppliers(base, accounts, sql, require):
    call = client(base, accounts)

    def post(path, body, expected=200, account='a'):
        return call(account, path, method='POST', body=body, expected=expected)

    root = '/' + post('', {'name': 'Einkauf Nord', 'requestId': str(uuid4())}, 201)['id']
    other = '/' + post('', {'name': 'Fremder Einkauf', 'requestId': str(uuid4())}, 201, 'b')['id']
    peer = call('b')['userId']
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    member = call('a', root + '/permissions')['members'][0]
    directory = root + '/organization/companies'
    details = {'legalForm': 'GmbH', 'seat': 'Kiel'}
    company = post(directory, details | {'revision': 2, 'name': 'Nordbau'})['selected']['id']
    second = post(directory, details | {'revision': 3, 'name': 'Südbau'})['selected']['id']
    area = root + '/purchasing'
    suppliers = area + '/suppliers'
    foreign = other + '/purchasing/suppliers'

    def allow(revision, *grants):
        call('a', root + '/permissions/members/' + peer, method='PUT', body={
            'membershipId': member['membershipId'], 'revision': revision, 'roleIds': [],
            'allow': ['purchasing.suppliers.read', *grants], 'deny': []})

    require(call('a', root + '/workspace')['suppliers'] and not call('b', root + '/workspace')['suppliers'],
            'Supplier navigation requires read access')
    call('b', suppliers, expected=403)
    call('a', foreign, expected=404)
    index = call('a', suppliers)
    today = date.fromisoformat(index['today'])
    require(len(index['companies']) == 2 and not index['items'] and all(index['rights'].values()),
            'The owner can buy for both companies')
    address = {'name': ' Küstenholz ', 'street': 'Steg 7', 'city': 'Kiel', 'postalCode': '24103',
               'country': 'de', 'email': 'lager@example.invalid', 'active': True}
    new = {'number': ' kh-01 ', 'details': address}
    post(suppliers, new | {'tenantId': other[1:]}, 400)
    post(suppliers, new | {'details': address | {'email': 'unvollständig'}}, 400)
    supplier = post(suppliers, new)
    post(suppliers, new | {'number': 'KH-01'}, 409)
    alien = post(foreign, new, account='b')
    sid = supplier['id']
    master = suppliers + '/' + sid
    profile = area + '/companies/' + company + '/suppliers/' + sid
    elsewhere = profile.replace(company, second)
    lookup = profile + '?on=' + today.isoformat()
    require(supplier['number'] == 'KH-01' and supplier['name'] == 'Küstenholz' and
            call('a', master)['versions'][0]['details']['country'] == 'DE' and alien['id'] != sid,
            'Supplier numbers match catalog keys and are unique within each tenant')
    call('b', foreign + '/' + sid, expected=404)
    call('a', suppliers + '/' + alien['id'], expected=404)
    allow(0, 'purchasing.agreements.edit')
    require(not call('b', suppliers)['companies'] and call('b', master)['number'] == 'KH-01',
            'Directory access is tenant-wide and does not grant a buyer company')
    call('b', lookup, expected=403)
    post(suppliers, new, 403, 'b')
    call('a', directory + '/' + company + '/members/' + peer, method='PUT', body={'revision': 4})
    call('b', lookup.replace(company, second), expected=403)
    change = {'revision': 1, 'details': address | {'name': 'Nordholz', 'city': 'Plön'}, 'reason': 'Umzug'}
    post(master, change, 403, 'b')
    post(master, change)
    post(master, change, 409)
    require(not call('a', suppliers + '?term=k%C3%BCstenholz')['items'] and
            call('a', suppliers + '?term=nord')['items'][0]['city'] == 'Plön' and
            call('a', master)['versions'][1]['details']['city'] == 'Kiel',
            'Search uses current names while the previous address stays in history')
    catalog = root + '/catalog'
    maker = post(catalog + '/manufacturers', {'number': 'M', 'name': 'Sägerei'})['id']
    group = post(catalog + '/groups', {'number': 'G', 'name': 'Holz'})['id']
    product = post(catalog + '/products', {'number': 'AR-71', 'name': 'Eiche', 'groupId': group,
                   'manufacturerId': maker, 'makerNumber': 'B1', 'features': [],
                   'suppliers': [{'supplier': 'KH-01', 'number': 'B-71'}]})
    article = master + '/article?number=b-71'
    call('b', article, expected=403)
    call('a', master + '/article?number=AR-71', expected=404)
    item = call('a', article)
    require(item['id'] == product['product']['id'] and item['variants'][0]['code'] == 'STD' and
            item['supplierNumber'] == 'B-71', 'A supplier article resolves to the active catalog variant')
    yesterday = (today - timedelta(days=1)).isoformat()
    tomorrow = (today + timedelta(days=1)).isoformat()
    review = {'revision': 0, 'ratedOn': yesterday, 'quality': 5, 'punctuality': 4, 'service': 4, 'note': 'Pünktlich'}
    reviews = profile + '/reviews'
    post(reviews, review, 403, 'b')
    post(reviews, review | {'ratedOn': tomorrow}, 400)
    post(reviews, review | {'quality': 0}, 400)
    post(reviews, review)
    post(reviews, review, 409)
    post(reviews, review | {'revision': 1, 'ratedOn': today.isoformat(), 'quality': 2})
    terms = profile + '/agreements'
    agreement = {'reference': 'rv-1', 'revision': 0, 'validFrom': yesterday, 'validThrough': today.isoformat(),
                 'terms': 'Frachtfrei ab drei Brettern', 'discount': '7.5', 'reason': 'Jahresvertrag', 'withdrawn': False}
    post(terms, agreement, 403, 'b')
    active = post(terms, agreement)
    post(terms, agreement, 409)
    post(terms, agreement | {'reference': 'RV-2', 'validFrom': today.isoformat(), 'validThrough': tomorrow}, 409)
    post(terms, agreement | {'reference': 'RV-2', 'validFrom': tomorrow, 'validThrough': yesterday}, 400)
    plain = call('b', lookup)
    require('agreements' not in plain and plain['rating']['score'] == 3.33 and not call('b', suppliers)['rights']['editAgreements'],
            'Supplier and rating readers cannot see contract data, even with an isolated edit grant')
    allow(1, 'purchasing.agreements.read', 'catalog.products.read')
    require(call('b', lookup)['agreements']['effective'] == active and call('b', article) == item,
            'Read grants reveal the current contract and article only for the allowed company and tenant')
    post(terms, agreement | {'revision': 1}, 403, 'b')
    allow(2)
    require('agreements' not in call('b', lookup), 'Contract access is lost on the first read after revocation')
    call('b', article, expected=403)
    other_profile = call('a', elsewhere + '?on=' + today.isoformat())
    require(not other_profile['reviews'] and not other_profile['agreements']['history'],
            'No reviews or agreements cross company boundaries')
    def at(day):
        return call('a', profile + '?on=' + day)

    require(at(yesterday)['rating']['score'] == 4.33 and at(yesterday)['agreements']['effective']['discount'] == '7.50'
            and at(tomorrow)['agreements']['effective'] is None and
            at((today - timedelta(days=2)).isoformat())['rating'] is None,
            'The order day selects the rating, excludes expired discounts and respects both contract boundaries')
    changed = post(terms, agreement | {'revision': 1, 'discount': '8', 'reason': 'Mengenvereinbarung'})
    require(at(yesterday)['agreements']['effective'] == changed and len(at(yesterday)['agreements']['history']) == 2,
            'A new revision replaces the active terms and retains the old record')
    post(terms, agreement | {'revision': 2, 'discount': '8', 'reason': 'Aufhebung', 'withdrawn': True})
    require(at(yesterday)['agreements']['effective'] is None, 'Withdrawing does not revive an earlier version')
    future = agreement | {'validFrom': tomorrow, 'validThrough': tomorrow}
    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(lambda ref: post(terms, future | {'reference': ref}, None), ('NEU-1', 'NEU-2')))
    require(sorted(results) == [200, 409] and at(tomorrow)['agreements']['effective']['discount'] == '7.50'
            and at(today.isoformat())['agreements']['effective'] is None,
            'Concurrent overlapping contracts produce a single winner and no premature discount')
    disable = change | {'revision': 2, 'details': change['details'] | {'active': False}, 'reason': 'Liefersperre'}
    with ThreadPoolExecutor(2) as pool:
        status = pool.submit(post, master, disable, None)
        addition = pool.submit(post, terms, agreement | {'reference': 'WEITER'}, None)
        require(status.result() == 200 and addition.result() in (200, 409),
                'A concurrent agreement cannot prevent a master suspension')
    require(at(tomorrow)['agreements']['effective'] is None and not at(tomorrow)['versions'][0]['details']['active'],
            'Suspension suppresses active terms while retaining the full trail')
    post(reviews, review | {'revision': 2}, 409)
    post(terms, agreement | {'reference': 'GESPERRT'}, 409)
    for i in range(25):
        post(suppliers, new | {'number': f'REIHE-{i}'})
    first = call('a', suppliers)
    last = call('a', suppliers + '?after=' + first['next'])
    require(len(first['items']) == 25 and last['next'] is None and len(last['items']) == 1 and
            len({item['id'] for item in first['items'] + last['items']}) == 26 and
            not call('a', suppliers + '?term=%25')['items'], 'The directory pages without duplicates and treats % literally')
    scoped = f"""BEGIN;
        SELECT set_config('craftos.tenant_id','{root[1:]}',true), set_config('craftos.company_id','{company}',true),
               set_config('craftos.actor_id','{peer}',true), set_config('craftos.membership_id','{member["membershipId"]}',true),
               set_config('craftos.operation','purchasing.profile',true);
        SELECT 'rows=' || count(*) FROM purchasing.supplier_contract; ROLLBACK;"""
    permitted = scoped.replace('BEGIN;', "BEGIN; SET LOCAL craftos.read_supplier_terms = 'yes';")
    count = len(at(tomorrow)['agreements']['history'])
    require('rows=0' in sql(scoped, role='craftos_host_runtime').stdout.splitlines() and
            f'rows={count}' in sql(permitted, role='craftos_host_runtime').stdout.splitlines(),
            'PostgreSQL also suppresses contracts without the explicit read context')

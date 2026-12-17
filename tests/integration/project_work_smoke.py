"""Plan two locations, approve cost inputs and close once on a live PostgreSQL-backed project."""
from base64 import b64encode
from concurrent.futures import ThreadPoolExecutor
from json import dumps
from uuid import uuid4


def verify_project_work(call, post, permit, require, sql, root, company, south, customer):
    def uid():
        return str(uuid4())

    actor, peer = (call(name)['userId'] for name in ('a', 'b'))
    customer_path = root + '/crm/customers/'
    projects = root + '/projects/customers/' + customer + '/projects'
    orders = root + '/projects/customers/' + customer + '/orders'
    directory = ('crm.customers.read', 'projects.directory.read', 'crm.properties.read')
    cid = post(customer_path.rstrip('/'), {'requestId': uid(), 'customer': {
        'number': 'U-21', 'kind': 'business', 'name': 'Hanse Ausbau GmbH'}}, 201)['customer']['id']
    def property_id(owner, number, name):
        return post(customer_path + owner + '/properties', {'number': number, 'name': name})['property']['id']

    hall = property_id(customer, 'A', 'Werkhalle')
    office = property_id(customer, 'B', 'Kontor')
    abroad = property_id(cid, 'C', 'Mietlager')
    foreign = post(orders.replace(customer, cid), {'requestId': uid(), 'companyId': company, 'title': 'Fremder Auftrag'})
    elsewhere = post(orders, {'requestId': uid(), 'companyId': south, 'title': 'Anderer Betrieb'})
    target = post(projects, {'companyId': company, 'name': 'Sanierung Hafen', 'number': 'PR-401'})
    overview = root + '/projects/overview'
    call('b', overview, expected=403)
    call('a', overview + '?companyId=' + uid(), expected=404)
    result = call('a', overview + '?term=hAFen&companyId=' + company)
    registered = call('a', overview + '?orders=true&term=AU-000002')
    require(result['projects'] and result['orders'] and len(result['items']) == 1 and
            result['items'][0]['id'] == target['id'] and result['items'][0]['customer'] == 'Bauverein Hafen' and
            not result['items'][0]['completed'] and not call('a', overview + '?companyId=' + south)['items'] and
            registered['listingOrders'] and registered['items'][0]['fromQuote'] and registered['items'][0]['canInspect'],
            'The indexed project register filters by company, number and name with separate links to accepted orders')
    path = projects + '/' + target['id'] + '/file'
    call('b', path, expected=403)
    call('a', path.replace(customer, cid), expected=404)
    call('a', path.replace(root, '/' + uid()), expected=404)
    file = call('a', path)
    team = call('a', path + '/people')
    choices = call('a', path + '/orders')['items']
    require(file['revision'] == 0 and {p['userId'] for p in team} == {actor, peer} and
            all(p['name'] and 'handle' not in p for p in team) and len(choices) >= 2 and
            all(o['companyId'] == company and o['customerId'] == customer for o in choices),
            'Project selectors contain only assignable active company colleagues and customer orders')
    north = next(o['id'] for o in choices if o['number'] == 'AU-000002')
    west = next(o['id'] for o in choices if o['number'] == 'AU-000003')

    def apply(account='a', expected=200, **changes):
        nonlocal file
        result = post(path, {'revision': file['revision']} | changes, expected, account)
        if expected == 200:
            file = result
        return result

    def reject(expected=400, **changes):
        apply(expected=expected, **changes)

    reject()
    reject(leaderId=actor, order={'orderId': north, 'responsibleId': actor})
    reject(404, leaderId=uid())
    reject(404, site={'propertyId': abroad, 'readers': []})
    reject(404, site={'propertyId': hall, 'readers': [uid()]})
    reject(404, order={'orderId': north, 'responsibleId': uid()})
    for other in (foreign, elsewhere):
        reject(404, order={'orderId': other['id'], 'responsibleId': peer})
    require(call('a', path) == file, 'Wrong owner, company, colleague, location and ambiguous edits leave no change')
    with ThreadPoolExecutor(max_workers=2) as pool:
        results = list(pool.map(lambda who: post(path, {'revision': 0, 'leaderId': who}, None), (actor, peer)))
    file = call('a', path)
    require(sorted(results) == [200, 409] and file['revision'] == 1, 'Only one concurrent project revision wins')
    apply(leaderId=actor)
    for order, person in ((north, actor), (west, peer)):
        apply(order={'orderId': order, 'responsibleId': person})
    apply(site={'propertyId': hall, 'readers': []})
    apply(site={'propertyId': office, 'readers': [actor]})

    def package(title, order, site, trade, person, start, end):
        return {'title': title, 'orderId': order, 'siteId': site, 'trade': trade, 'responsibleId': person,
                'start': start, 'end': end, 'done': False}

    first = package('Rohbau', north, hall, 'Maurer', actor, '2027-01-03', '2027-03-20')
    second = package('Kabelwege', west, office, 'Elektro', peer, '2027-02-01', '2027-04-04')
    third = package('Leitungen', north, hall, 'Sanitär', actor, '2027-02-15', '2027-05-30')
    reject(package=first | {'end': '2026-12-01'})
    reject(404, package=first | {'orderId': foreign['id']})
    reject(404, package=first | {'siteId': abroad})
    reject(404, package=first | {'responsibleId': uid()})
    for spec in (first, second, third):
        apply(package=spec)
    ids = [row['id'] for row in file['packages']]
    one, two, three = ids
    first |= {'id': one, 'responsibleId': peer}
    apply(package=first)
    reject(409, package=first | {'siteId': office})
    view = call('a', path + '?siteId=' + hall)
    require(file['leader']['userId'] == actor and len(file['orders']) == 2 and len(file['packages']) == 3 and
            [p['responsible']['userId'] for p in file['packages']] == [peer, peer, actor] and
            [p['trade'] for p in view['packages']] == ['Maurer', 'Sanitär'] and len(view['orders']) == 1 and
            call('a', path + '?siteId=' + office)['packages'] == [file['packages'][1]],
            'Two locations and three parallel trades retain exact dates, suborders and a responsibility change')
    permit(8, *directory, 'projects.orders.read', 'projects.directory.edit', 'projects.costs.read',
           'projects.time.read', 'projects.close')
    limited = call('b', path)
    call('b', path + '?siteId=' + office, expected=404)
    call('b', path + '/people', expected=403)
    apply('b', 403, leaderId=peer)
    require(limited['partial'] and not limited['rights']['close'] and not limited['rights']['edit'] and
            len(limited['packages']) == 2 and len(limited['orders']) == 1 and
            all(t not in dumps(limited) for t in (office, 'Kontor', 'Elektro', west, 'Kabelwege')),
            'Restricted location data cannot reappear in the aggregate, another site or an edit operation')
    apply(site={'propertyId': office, 'readers': [actor, peer]})
    require(not call('b', path)['partial'], 'An explicit location grant restores the complete project view')

    def measure(package_id, stage, metric, value, source, **other):
        return {'packageId': package_id, 'stage': stage, 'metric': metric, 'amount': value,
                'unit': {'time': 'H', 'material': 'M', 'cost': 'EUR'}[metric], 'source': source} | other

    closing = {'note': 'Abnahme mit Bauleitung'}
    reject(409, close=closing)
    sheet = post(root + '/sales/calculations', {'requestId': uid(), 'policyRevision': 1, 'title': 'Rohbauansatz',
        'priceDate': '2026-03-04', 'items': [
            {'kind': 'material', 'name': 'Leitung', 'unit': 'M', 'quantity': '12', 'priceUnit': '1', 'amount': '5'},
            {'kind': 'labor', 'name': 'Montage', 'unit': 'H', 'quantity': '2', 'priceUnit': '1'}], 'terms': {}})
    calc = {'packageId': one, 'calculationId': sheet['id']}
    apply(calculation=calc)
    reject(409, calculation=calc | {'packageId': two})
    require(sorted((v['metric'], v['amount']) for v in file['values']) ==
            [('cost', '130.00'), ('material', '12'), ('time', '2')] and
            all(v['calculationId'] == sheet['id'] for v in file['values']),
            'An eligible cost sheet contributes quantities, hours and internal costs once, with exact references')
    sample = measure(one, 'actual', 'time', '2.75', 'Zeit-1')
    reject(404, entry=sample | {'packageId': uid()})
    reject(entry=sample | {'unit': 'EUR'})
    reject(entry=sample | {'source': ''})
    reject(entry=sample | {'approvedBy': peer})
    reject(entry=sample | {'amount': '-1'})
    reject(entry=measure(one, 'actual', 'cost', '9.999', 'Falsche Genauigkeit'))
    apply(entry=sample)
    reject(409, entry=sample | {'packageId': two})
    reject(403, approve=file['values'][-1]['id'])
    for index, key in enumerate(ids, 1):
        if index != 1:
            apply(entry=measure(key, 'plan', 'time', '4', 'Soll-Zeit-' + str(index)))
            apply(entry=measure(key, 'plan', 'material', '8', 'Soll-Material-' + str(index), material='Leitung'))
            apply(entry=measure(key, 'plan', 'cost', '250', 'Soll-Kosten-' + str(index)))
            apply(entry=measure(key, 'actual', 'time', '4.5', 'Zeit-' + str(index)))
        apply(entry=measure(key, 'actual', 'material', '10', 'Lager-' + str(index), material='Leitung'))
    apply(entry=measure(one, 'actual', 'cost', '150', 'Intern-1'))
    services = []
    for key in (two, three):
        proposal = {'packageId': key, 'scope': 'Isolierung', 'supplierId': cid, 'agreedNet': '210.00'}
        reject(404, service=proposal | {'supplierId': uid()})
        reject(404, service=proposal | {'supplierId': customer})
        reject(404, service=proposal | {'packageId': uid()})
        apply(service=proposal)
        service_id = file['services'][-1]['id']
        services.append(service_id)
        reject(409, progress={'serviceId': service_id, 'status': 'completed', 'reference': 'Zu früh', 'invoiceNet': '1'})
        apply(progress={'serviceId': service_id, 'status': 'awarded', 'reference': 'Vergabe-' + str(len(services))})
    require([s['packageId'] for s in file['services']] == [two, three] and
            all(s['status'] == 'awarded' and s['supplierId'] == cid and s['award'] for s in file['services']) and
            not any(v['serviceId'] for v in file['values']),
            'Two subcontract awards retain scope and commitment without becoming actual costs')
    for index, service_id in enumerate(services, 1):
        apply(progress={'serviceId': service_id, 'status': 'completed', 'reference': 'Beleg-' + str(index),
                        'invoiceNet': '235' if index == 1 else '260'})
    require(all(v['actual'] is None and v['difference'] is None for v in file['analysis']['totals']) and
            sum(t['pending'] for t in file['analysis']['totals']) == 9 and
            [v['serviceId'] for v in file['values'] if v['serviceId']] == services,
            'Unapproved readings keep aggregate actuals and differences open, including subcontract invoices')

    permit(9, *directory, 'projects.values.approve')
    basic = call('b', path)
    time = next(v for v in file['values'] if v['source'] == 'Zeit-1')
    apply('b', 404, approve=time['id'])
    apply('b', 403, close=closing)
    require(all(v['metric'] == 'material' for v in basic['values'] + basic['analysis']['totals']) and
            not basic['services'] and not basic['orders'] and
            all(v not in dumps(basic) for v in ('Zeit-1', 'Beleg-1', 'Intern-1', 'Hanse Ausbau GmbH')),
            'General project access does not imply access to time, cost, order, invoice or subcontract data')
    permit(10, *directory, 'projects.time.read', 'projects.values.approve')
    require({v['metric'] for v in call('b', path)['values']} == {'material', 'time'},
            'Time access is independent of monetary fields')
    permit(11, *directory, 'projects.costs.read', 'projects.values.approve')
    require({v['metric'] for v in call('b', path)['values']} == {'material', 'cost'},
            'Cost access is independent of time fields')
    permit(12, *directory, 'projects.costs.read', 'projects.time.read', 'projects.values.approve')
    for row in file['values']:
        if row['stage'] == 'actual':
            apply('b', approve=row['id'])
    for key, spec in zip(ids, (first, second, third)):
        apply(package=spec | {'id': key, 'done': True})
    apply(entry=sample | {'id': time['id'], 'amount': '2.5', 'correction': 'Pause berücksichtigt'})
    reject(409, close=closing)
    require(next(v for v in file['analysis']['totals'] if v['metric'] == 'time')['actual'] is None,
            'Correcting an approved source revokes approval and blocks closure until reviewed again')
    apply('b', approve=time['id'])
    ready = file
    apply(site={'propertyId': office, 'readers': [actor]})
    filtered = call('b', path)
    require('Beleg-1' not in dumps(filtered) and 'Zeit-2' not in dumps(filtered) and
            next(t['actual'] for t in filtered['analysis']['totals'] if t['metric'] == 'cost') == '410.00',
            'A hidden site and its invoices are excluded from project totals even with cost permissions')
    command = {'revision': file['revision'], 'close': closing}
    with ThreadPoolExecutor(max_workers=2) as pool:
        a, b = pool.map(lambda _: post(path, command), range(2))
    file = call('a', path)
    closure = file['closure']
    comparison = closure['report']
    require(file == a == b == post(path, command) and file['closed'] and closure['dataRevision'] == command['revision']
            and closure['revision'] == command['revision'] + 1 and closure['actorId'] == actor and
            comparison == ready['analysis'] and len(comparison['packages']) == 3 and
            {t['metric']: (t['planned'], t['actual'], t['difference']) for t in comparison['totals']} ==
            {'time': ('10', '11.5', '1.5'), 'material': ('28', '30', '2'), 'cost': ('630.00', '645.00', '15.00')} and
            {key for t in comparison['totals'] for key in t['sources']} == {v['id'] for v in file['values']},
            'A concurrent close records one automatic analysis with exact version, three traced deltas and package totals')
    reject(409, entry=sample | {'source': 'Später'})
    apply('b', 403, close=closing)
    permit(13, *directory)
    call('b', overview + '?orders=true', expected=403)
    require(call('b', overview)['items'][0]['completed'], 'Closure updates the register without access to orders')
    public = call('b', path)
    require(public['closed'] and public['closure'] is None and 'Pause berücksichtigt' not in dumps(public) and
            sql(f"SELECT count(*), count(*) FILTER (WHERE kind='close') FROM projects.project_revision "
                f"WHERE project_id='{target['id']}'").stdout.strip() == f"{file['revision']}|1" and
            sql('SELECT projects.project_work_grants_ok(),count(*) FROM projects.project_revision',
                role='craftos_host_runtime').stdout.strip() == 't|0',
            'The closing record stays restricted and unscoped SQL exposes no project journal')

    def verify_project_document():
        documents = root + '/documents'
        links = {'customerId': customer, 'projectId': target['id']}
        upload = {'links': links, 'title': 'Abnahme Werkhalle', 'fileName': 'Halle.txt', 'format': 'txt',
                  'team': True, 'content': b64encode(b'Faustprobe Werkhalle').decode()}
        post(documents, upload | {'links': links | {'customerId': cid}}, 404)
        item = post(documents, upload)
        private = post(documents, upload | {'title': 'Abnahme Kontor', 'links': links | {'propertyId': office}})
        match = documents + '?projectId=' + target['id']
        call('b', match, expected=403)
        permit(14, *directory, 'documents.files.read', 'documents.team.read')
        call('b', documents + '/' + private['id'], expected=404)
        call('b', documents + '/' + private['id'] + '/content', expected=404)
        require(item['file']['state'] == 'ready' and [d['id'] for d in call('b', match)['items']] == [item['id']] and
                {d['id'] for d in call('a', match)['items']} == {item['id'], private['id']},
                'The project folder requires document and project rights and omits the restricted site attachment')

    return verify_project_document

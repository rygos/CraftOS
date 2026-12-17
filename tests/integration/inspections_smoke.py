"""Partial acceptance, warranty amendments, proofs and independent repair review in a real project."""
from base64 import b64encode
from concurrent.futures import ThreadPoolExecutor
from datetime import date, timedelta
from hashlib import sha256
from json import dumps
from uuid import uuid4

from tenancy_smoke import client
from versions_smoke import fixture_scan


def verify_inspections(base, accounts, sql, require):
    call = client(base, accounts)

    def uid():
        return str(uuid4())

    actor, peer = (call(name)['userId'] for name in ('a', 'b'))
    tenant = call('a', method='POST', expected=201, body={'requestId': uid(), 'name': 'Abnahmewerkstatt'})
    root = '/' + tenant['id']
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    member = call('a', root + '/permissions')['members'][0]
    version = 0

    def permit(*permissions):
        nonlocal version
        call('a', root + '/permissions/members/' + peer, method='PUT', body={'membershipId': member['membershipId'],
             'revision': version, 'roleIds': [], 'allow': list(permissions), 'deny': []})
        version += 1

    def post(path, body, expected=200, account='a'):
        return call(account, path, method='POST', body=body, expected=expected)

    org = root + '/organization/companies'
    company = post(org, {'revision': 2, 'name': 'Werkstatt', 'legalForm': 'GmbH', 'seat': 'Kiel'})['selected']['id']
    call('a', org + '/' + company + '/members/' + peer, method='PUT', body={'revision': 3})
    customer = post(root + '/crm/customers', {'requestId': uid(), 'customer': {
        'number': 'P-27', 'kind': 'business', 'name': 'Werkstatt Hafen'}}, 201)['customer']['id']
    prefix = root + '/projects/customers/' + customer
    parties = root + '/crm/customers/' + customer + '/properties'
    sites = [post(parties, {'number': label, 'name': label})['property']['id'] for label in ('Halle', 'Lager')]
    order = post(prefix + '/orders', {'requestId': uid(), 'companyId': company, 'title': 'Innenausbau'})
    projects = prefix + '/projects'
    record = post(projects, {'companyId': company, 'number': 'PR-27', 'name': 'Hafenausbau'})
    file = projects + '/' + record['id'] + '/file'
    state = call('a', file)

    def change(account='a', expected=200, **actions):
        nonlocal state
        result = post(file, {'revision': state['revision']} | actions, expected, account)
        if expected == 200:
            state = result
        return result

    change(leaderId=actor)
    change(order={'orderId': order['id'], 'responsibleId': actor})
    packages = []
    for site, trade in zip(sites, ('Elektro', 'Heizung')):
        change(site={'propertyId': site, 'readers': []})
        package = {'title': trade, 'trade': trade, 'orderId': order['id'], 'siteId': site, 'responsibleId': actor,
                   'start': '2024-02-01', 'end': '2024-06-30', 'done': False}
        change(package=package)
        packages.append(package | {'id': next(p['id'] for p in state['packages'] if p['siteId'] == site)})
    rights = ('crm.customers.read', 'crm.properties.read', 'projects.directory.read')
    permit(*rights)
    endpoint = file + '/inspections'

    def log():
        return state['inspections']

    def enter(account='a', expected=200, **actions):
        nonlocal state
        request = {'requestId': uid(), 'revision': state['revision']} | actions
        response = post(endpoint, request, expected, account)
        if expected == 200:
            state = response
        return request

    first, second = [package['id'] for package in packages]
    signatory = 'Mira Testabnahme'
    ink = [[{'x': 21, 'y': 86}, {'x': 99, 'y': 76}]]
    partial = {'kind': 'partial', 'packageIds': [first], 'date': '2024-06-10', 'scope': 'Stromanschluss Halle',
               'reservations': 'Abdeckung nacharbeiten', 'signedName': signatory, 'ink': ink, 'confirmed': True}
    require('inspections' not in call('b', file), 'Project access alone does not grant acceptance records')
    enter('b', 403, handover=partial)
    enter(expected=409, handover=partial)
    change(package=packages[0] | {'done': True})
    for override, status in (({'packageIds': [first, first]}, 400), ({'packageIds': [uid()]}, 404),
                             ({'date': '9999-12-01'}, 400), ({'kind': 'final'}, 409), ({'confirmed': False}, 400),
                             ({'signedName': '  '}, 400), ({'ink': [None]}, 400), ({'ink': [ink[0]] * 33}, 400)):
        enter(expected=status, handover=partial | override)
    original = enter(handover=partial)
    one, = log()['handovers']
    require(one['reservations'] == partial['reservations'] and [p['packageId'] for p in one['parts']] == [first]
            and not log()['warranties'] and signatory not in dumps(state), 'Only the finished area was accepted')
    require(post(endpoint, original) == state, 'A repeated handover request returns the same project revision')
    post(endpoint, original | {'handover': partial | {'scope': 'Anderer Umfang'}}, 409)
    enter(expected=409, handover=partial)
    change(expected=409, package=packages[0])
    change(expected=409, package=packages[0] | {'done': True, 'title': 'Neuer Name'})
    view = rights + ('projects.inspections.read',)
    permit(*view)

    def proof(protocol):
        return endpoint + '/' + protocol['id'] + '/proof'

    call('b', proof(one), expected=403)
    enter('b', 403, handover=partial)
    record_proof = call('a', proof(one))
    raw = sql(f"SELECT content FROM projects.project_revision WHERE project_id='{record['id']}' AND kind='handover'")
    require(record_proof['signedName'] == signatory and record_proof['ink'] == ink and len(record_proof['digest']) == 64
            and signatory not in raw.stdout and 'ProtectedProof' in raw.stdout and signatory not in dumps(call('b', file)),
            'The separately authorized proof is sealed in storage and excluded from normal projections')
    date_one = {'handoverId': one['id'], 'packageId': first, 'basis': 'acceptance', 'reference': 'Leistungsvertrag 7',
                'reason': 'Frist im Anhang bestätigt', 'start': partial['date'], 'end': '2028-06-10'}
    enter('b', 403, warranty=date_one)
    for override, status in (({'packageId': second}, 404), ({'start': None}, 400), ({'reference': ''}, 400),
                             ({'start': '2024-06-11'}, 400), ({'end': '2024-06-10'}, 400), ({'reason': ''}, 400)):
        enter(expected=status, warranty=date_one | override)
    enter(warranty=date_one)
    enter(expected=409, warranty=date_one)
    change(package=packages[1] | {'done': True})
    enter(handover=partial | {'packageIds': [second], 'date': '2024-06-17', 'scope': 'Heizung Lager',
                              'ink': None, 'reservations': None})
    two = log()['handovers'][-1]
    require(len(log()['warranties']) == 1 and log()['warranties'][0]['packageId'] == first,
            'No warranty start is inferred for another accepted trade')
    date_two = date_one | {'handoverId': two['id'], 'packageId': second, 'reference': 'Anhang West',
                           'start': two['date'], 'end': '2027-06-17'}
    enter(warranty=date_two)
    overall = partial | {'kind': 'final', 'packageIds': [first, second], 'scope': 'Innenausbau gesamt'}
    enter(expected=409, handover=overall)
    enter(handover=overall | {'date': '2024-06-20'})
    three = log()['handovers'][-1]
    require([p['originalDate'] for p in three['parts']] == [one['date'], two['date']] and
            [e['start'] for e in log()['warranties']] == [one['date'], two['date']],
            'Final acceptance preserves both partial acceptances and their different warranty dates')
    enter(expected=409, warranty=date_one | {'handoverId': three['id'], 'start': three['date']})
    change(site={'propertyId': sites[1], 'readers': [actor]})
    permit(*view, 'projects.inspections.proof', 'projects.warranty.manage')
    call('b', proof(three), expected=404)
    call('b', proof(two), expected=404)
    enter('b', 403, warranty=date_one)
    for visible in (call('b', file), call('a', file + '?siteId=' + sites[0])):
        require(visible['inspections']['handovers'] == [one] and not any(
            x in dumps(visible) for x in ('Anhang West', two['id'], three['id'], 'Heizung Lager')),
            'Neither restricted sites nor multi-site handovers appear in a single-site view')
    change(site={'propertyId': sites[1], 'readers': []})
    change(expected=409, close={'note': 'Fehlende Kostendaten'})
    permit(*view, 'projects.time.read', 'projects.costs.read', 'projects.values.approve')
    for key in (first, second):
        for metric, unit in (('time', 'H'), ('material', 'M'), ('cost', 'EUR')):
            for stage in ('plan', 'actual'):
                value = {'packageId': key, 'stage': stage, 'metric': metric, 'unit': unit, 'source': uid(), 'amount': '5'}
                if metric == 'material':
                    value['material'] = 'Leitung'
                change(entry=value)
    for row in state['values']:
        if row['stage'] == 'actual':
            change('b', approve=row['id'])
    state = call('a', file)
    change(close={'note': 'Leistungsbericht abgeschlossen'})
    report = state['closure']
    enter(warranty=date_one | {'basis': 'review', 'start': None, 'end': None, 'reason': 'Prüfung vereinbart'})
    enter(warranty=date_one | {'basis': 'agreement', 'start': '2024-07-01', 'reason': 'Schriftlicher Nachtrag'})
    require([e['basis'] for e in log()['warranties']] == ['acceptance', 'acceptance', 'review', 'agreement']
            and log()['warranties'][2]['end'] is None, 'A documented change after closure keeps the earlier grounds')
    documents = root + '/documents'
    links = {'customerId': customer, 'projectId': record['id'], 'propertyId': sites[0]}
    png = fixture_scan('HALLE NORD 472')
    upload = {'links': links, 'title': 'Abdeckung', 'fileName': 'Halle.png', 'format': 'png',
              'team': True, 'content': b64encode(png).decode()}
    picture = post(documents, upload)
    unrelated = post(documents, upload | {'links': links | {'propertyId': sites[1]}})
    private = post(documents, upload | {'team': False})
    wrong = post(documents, upload | {'fileName': 'Notiz.txt', 'format': 'txt',
                                      'content': b64encode(b'keine Bilddatei').decode()})

    def photo(entry):
        return {'documentId': entry['id'], 'versionId': entry['file']['id']}

    day = log()['today']
    target = (date.fromisoformat(day) + timedelta(days=14)).isoformat()
    issue = {'handoverId': one['id'], 'packageId': first, 'place': 'Halle, Eingang 2', 'found': '2024-06-11',
             'description': 'Abdeckung locker', 'responsibleId': actor, 'due': '2024-06-14', 'photo': photo(picture)}
    enter('b', 403, defect=issue)
    for override, status in (({'photo': None}, 400), ({'photo': photo(unrelated)}, 404), ({'photo': photo(private)}, 404),
                             ({'photo': photo(wrong)}, 404), ({'packageId': second}, 404), ({'responsibleId': uid()}, 404),
                             ({'place': ' '}, 400), ({'due': '2024-06-10'}, 400), ({'found': '2024-06-08'}, 400)):
        enter(expected=status, defect=issue | override)
    opened = enter(defect=issue)
    problem, = log()['defects']
    key = problem['id']
    require(problem['state'] == 'open' and problem['canReport'] and problem['history'][0]['photo']['digest'].lower()
            == sha256(png).hexdigest(), 'Opening evidence is bound to the exact team file, project and site')
    source = documents + '/' + picture['id'] + '/versions'
    updated = post(source, {'revision': picture['revision'], 'parentId': picture['file']['id'], 'format': 'png',
                    'fileName': 'Halle.png', 'reason': 'Neuer Ausschnitt',
                    'content': b64encode(fixture_scan('HALLE WEST 835')).decode()})
    enter(expected=404, defect=issue)
    enter(reassign={'defectId': key, 'responsibleId': peer, 'due': target, 'reason': 'Teamwechsel vor Ort'})
    peer_rights = view + ('projects.defects.report', 'projects.defects.verify')
    permit(*peer_rights)
    limited = call('b', file)['inspections']['defects'][0]
    require(limited['canReport'] and limited['history'][0]['hasPhoto'] and not limited['history'][0]['photo']
            and picture['id'] not in dumps(limited), 'Repair responsibility does not grant document access')
    repair = {'defectId': key, 'date': day, 'work': 'Abdeckung befestigt'}
    review = {'defectId': key, 'date': day, 'note': 'Sitz geprüft', 'accepted': True}
    enter(expected=403, repair=repair)
    enter(expected=409, review=review)
    enter('b', 403, repair=repair | {'photo': photo(updated)})
    enter('b', repair=repair)
    require(not log()['defects'][0]['canVerify'] and log()['defects'][0]['state'] == 'reported',
            'Reporting a repair does not close it or allow self-confirmation')
    enter('b', 403, review=review)
    enter(expected=400, review=review | {'date': '2024-06-10'})
    enter(review=review | {'accepted': False, 'note': 'Fuge offen'})
    require(log()['defects'][0]['state'] == 'open', 'A returned repair is open again with the same due date')
    permit(*peer_rights, 'documents.files.read', 'documents.team.read')
    enter('b', repair=repair | {'photo': photo(updated), 'work': 'Fuge nachgearbeitet'})
    state = call('a', file)
    require(log()['defects'][0]['canVerify'], 'Only a different authorized reviewer may confirm the repair')
    commands = [{'requestId': uid(), 'revision': state['revision'], 'review': review} for _ in range(2)]
    with ThreadPoolExecutor(max_workers=2) as pool:
        statuses = list(pool.map(lambda value: post(endpoint, value, None), commands))
    state = call('a', file)
    problem, = log()['defects']
    history = problem['history']
    require(sorted(statuses) == [200, 409] and problem['state'] == 'closed' and problem['due'] == target
            and [event['action'] for event in history] == ['opened', 'reassigned', 'reported', 'returned',
                                                           'reported', 'confirmed']
            and [event['photo']['version'] for event in history if event['hasPhoto']] == [1, 2]
            and history[0]['photo']['versionId'] == picture['file']['id'] and history[-1]['actorId'] == actor,
            'One review closes the case with both photo versions, its assignment, deadline and complete history')
    enter(expected=409, review=review)
    enter('b', 409, repair=repair)
    require(post(endpoint, opened) == state and state['closure'] == report and state['closed']
            and call('a', proof(one)) == record_proof, 'Late entries preserve the original report and handover proof')
    permit(*rights)
    require('inspections' not in call('b', file), 'Revoking inspection access removes the history and its evidence')
    enter('b', 403, repair=repair)

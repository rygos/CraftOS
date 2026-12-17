"""Visible results, counts, current text and OCR in the shared search."""
from base64 import b64encode
from uuid import uuid4

from document_scanner import MARKER
from tenancy_smoke import client
from versions_smoke import fixture_scan


def verify_search(base, accounts, sql, require):
    call = client(base, accounts)

    def post(path, body, expected=200, account='a'):
        return call(account, path, method='POST', body=body, expected=expected)

    tid = post('', {'name': 'Suche', 'requestId': str(uuid4())}, 201)['id']
    root = '/' + tid
    peer = call('b')['userId']
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    member = call('a', root + '/permissions')['members'][0]
    directory = root + '/crm/customers'
    files = root + '/documents'
    endpoint = root + '/search'
    granted = ['crm.customers.read', 'documents.files.read', 'documents.team.read']
    empty = {'customers': 0, 'documents': 0, 'items': [], 'next': None}

    def allow(revision, rights):
        call('a', root + '/permissions/members/' + peer, method='PUT', body={
            'membershipId': member['membershipId'], 'revision': revision, 'roleIds': [], 'allow': rights, 'deny': []})

    def find(query, account='a', **extra):
        return post(endpoint, {'query': query, **extra}, account=account)

    def add(code, name, contacts=None):
        return post(directory, {'requestId': str(uuid4()), 'customer': {
            'number': code, 'kind': 'business', 'name': name, 'contacts': contacts}}, 201)['customer']['id']

    owner = add('HB-81', 'Hafenbau Nord', [{'name': 'Lea Albatros', 'email': 'personal@example.test'}])

    def upload(title, data, kind='txt', team=True, **links):
        return post(files, {'title': title, 'links': {'customerId': owner, **links}, 'team': team,
                            'fileName': 'Anlage.' + kind, 'format': kind, 'content': b64encode(data).decode()})

    def replace(entry, data):
        file = entry['file']
        return post(files + '/' + entry['id'] + '/versions', {'revision': entry['revision'],
            'parentId': file['id'], 'reason': 'Nachprüfung', 'format': file['format'],
            'fileName': file['fileName'], 'content': b64encode(data).decode()})

    for invalid in ({}, {'query': '   '}, {'query': 'Nr\t7'}, {'query': '---'}, {'query': 'X' * 121},
                    {'query': 'Nord', 'scope': 'alltenants'}, {'query': 'Nord', 'offset': -1},
                    {'query': 'Nord', 'allow': granted}):
        post(endpoint, invalid, 400)
    post('/' + str(uuid4()) + '/search', {'query': 'Nord'}, 404)
    require(find('Nord', 'b') == empty, 'Membership alone exposes neither names nor counts in search')
    allow(0, granted + ['crm.contacts.read'])
    note = upload('Prüfprotokoll', 'Abnahme Nord an der Schleuse. Leuchten geprüft.'.encode())
    upload('Privatakte', 'Nord und Privatnotiz'.encode(), team=False)
    refused = upload('Geheimbogen', MARKER)
    require(refused['file']['state'] == 'rejected' and find('Geheimbogen') == empty and find('Privatnotiz', 'b') == empty,
            'Rejected titles and private content stay out of team results')
    page = find('nOrD', 'b')
    require(page['customers'] == page['documents'] == 1 and page['next'] is None
            and [r['id'] for r in page['items']] == [owner, note['id']]
            and 'Schleuse' in page['items'][1]['excerpt'] and page['items'][1]['source'] == 'text',
            'One inquiry returns two authorized destinations and only their counts')
    require(find('Nord', 'b', scope='documents')['items'] == page['items'][1:]
            and find('Nord', 'b', scope='customers')['items'] == page['items'][:1]
            and find('Abnahme Schleuse')['documents'] == 1 and find('Schleuse Mast') == empty,
            'Module filters and full word conjunction are applied before pagination')
    require(find('Albatros', 'b')['items'][0]['excerpt'] == 'Lea Albatros'
            and find('personal@example.test', 'b') == empty,
            'Authorized contact name participates without exposing a stored email')
    allow(1, granted)
    require(find('Albatros', 'b') == empty and find('Nord', 'b') == page,
            'Contact withdrawal removes the match and its total without changing visible customer names')
    company = post(root + '/organization/companies', {
        'name': 'Fährbetrieb', 'legalForm': 'KG', 'seat': 'Lübeck', 'revision': 2})['selected']['id']
    project = post(root + '/projects/customers/' + owner + '/projects', {
        'companyId': company, 'number': 'TOR-01', 'name': 'Toranlage'})
    linked = upload('Projektbericht', b'Kranaufbau abgeschlossen.', projectId=project['id'])
    allow(2, granted + ['projects.directory.read'])
    require(find('Kranaufbau', 'b') == empty and find('Kranaufbau')['items'][0]['id'] == linked['id'],
            'A hidden company link suppresses matching document and count despite team rights')
    scan = upload('Lageplan', fixture_scan('HALLE NORD 472'), 'png')
    versions = files + '/' + scan['id'] + '/versions/'
    require(find('472') == empty, 'An image does not contribute invented text before recognition')
    post(versions + scan['file']['id'] + '/ocr', {})
    match = find('halle 472', 'b')
    require(match['documents'] == 1 and match['items'][0]['source'] == 'ocr'
            and 'NORD' in match['items'][0]['excerpt'] and match['items'][0]['version'] == 1,
            'A recognized scan contributes a current excerpt immediately')
    allow(3, ['crm.customers.read', 'documents.files.read'])
    require(find('halle 472', 'b') == empty and find('Schleuse', 'b') == empty
            and find('Nord', 'b')['documents'] == 0 and 'Schleuse' not in str(find('Nord', 'b')),
            'The same queries drop OCR, snippets, title and counts after team withdrawal')
    allow(4, granted)
    scan2 = replace(scan, fixture_scan('HALLE WEST 835'))
    post(versions + scan2['file']['id'] + '/ocr', {})
    require(find('472', 'b') == empty and find('835', 'b')['items'][0]['version'] == 2,
            'Historical recognition never survives in the active result list')
    changed = replace(note, b'Fertigmeldung und Lampenwechsel.')
    require(find('Schleuse', 'b') == empty and find('Lampenwechsel', 'b')['items'][0]['version'] == 2,
            'Text index switches atomically to the newest released original')
    refused = replace(changed, MARKER)
    require(refused['file']['state'] == 'rejected' and find('Lampenwechsel', 'b')['documents'] == 1,
            'A rejected successor never displaces a good search result')
    data = ('Abfolge ' * 8500 + 'Messpunkt Leuchtturm').encode()
    large = upload('Leuchtturm', data)
    require(find('Leuchtturm')['documents'] == 1 and find('Abfolge')['documents'] == 1
            and find('Messpunkt')['items'][0]['id'] == large['id'],
            'A term late in the original is searchable and several matches count as one document')
    other = post('', {'name': 'Fremder Bestand', 'requestId': str(uuid4())}, 201)['id']
    require(post('/' + other + '/search', {'query': 'Leuchtturm'}) == empty,
            'Identical query under another tenant has no inherited results')
    identifiers = [add('EL-' + str(i), 'Elbtest ' + str(i)) for i in range(21)]
    upload('Elbtest', b'Elbtest Abnahme.')
    first = find('Elbtest')
    last = find('Elbtest', offset=first['next'])
    require(first['next'] == 20 and first['customers'] == 21 and first['documents'] == 1
            and len(first['items']) == 20 and len(last['items']) == 2 and last['next'] is None
            and [r['id'] for r in first['items'] + last['items'] if r['module'] == 'customers'] == identifiers,
            'A second page crosses the module boundary without duplicates or omitted customers')
    call('a', directory + '/' + identifiers[0] + '/archive', method='PUT', body={'revision': 1, 'archived': True})
    require(find('Elbtest')['customers'] == 20, 'Archiving immediately removes the customer from the active index')
    allow(5, ['documents.files.read', 'documents.team.read'])
    require(find('Elbtest', 'b') == empty and find('835', 'b') == empty,
            'Without CRM source access neither module contributes data')
    require(sql('SELECT count(*) FROM documents.search_segment', 'craftos_host_runtime').stdout.strip().endswith('0'),
            'The runtime has no access to text segments outside a document context')

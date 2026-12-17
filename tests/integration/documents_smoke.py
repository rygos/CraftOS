"""Document folders, isolated scanning and review tasks through real HTTP, S3 and PostgreSQL."""
from base64 import b64encode
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timedelta, timezone
from hashlib import sha256
from pathlib import Path
from urllib.request import build_opener, ProxyHandler, Request
from uuid import uuid4

from document_scanner import MARKER
from tenancy_smoke import client


def verify_documents(base, accounts, sql, require, scanner_path):
    call = client(base, accounts)
    peer = call('b')['userId']
    tid = call('a', method='POST', expected=201, body={'requestId': str(uuid4()), 'name': 'Unterlagen'})['id']
    root = '/' + tid
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    member = call('a', root + '/permissions')['members'][0]
    files = root + '/documents'

    def post(path, body, expected=200, account='a'):
        return call(account, path, method='POST', body=body, expected=expected)

    def allow(revision, *grants):
        call('a', root + '/permissions/members/' + peer, method='PUT', body={'membershipId': member['membershipId'],
             'revision': revision, 'roleIds': [], 'allow': ['crm.customers.read', *grants], 'deny': []})

    def add_customer(code):
        return post(root + '/crm/customers', {'requestId': str(uuid4()), 'customer': {
            'number': code, 'kind': 'private', 'name': 'Werk ' + code}}, 201)['customer']['id']

    def company(revision, name):
        return post(root + '/organization/companies', {
            'name': name, 'legalForm': 'GmbH', 'seat': 'Eutin', 'revision': revision})['selected']['id']

    west, east = company(2, 'West'), company(3, 'Ost')
    fields = root + '/organization/companies/' + west + '/members/' + peer + '/fields'
    call('a', fields, method='PUT', body={'legalForm': 'hidden', 'seat': 'read', 'revision': 4})
    customer, other = add_customer('A'), add_customer('B')
    props = root + '/crm/customers/' + customer + '/properties'
    place = post(props, {'number': 'P1', 'name': 'Zentrale'})['property']['id']
    asset = post(root + '/assets/equipment', {'number': 'A.01', 'name': 'Heizung',
                 'customerId': customer, 'propertyId': place})['id']
    projects = root + '/projects/customers/' + customer + '/projects'
    info = {'companyId': west, 'name': 'Umbau', 'number': 'P01'}
    project = post(projects, info)
    hidden = post(projects, info | {'companyId': east})['id']
    post(projects, info, 409)
    post(projects, info | {'companyId': str(uuid4())}, 403)
    links = {'customerId': customer, 'propertyId': place, 'projectId': project['id'], 'equipmentId': asset}
    text = 'Werkstatt · Prüfprotokoll Ü-23\n'.encode()
    upload = {'links': links, 'title': 'Arbeitsnachweis', 'fileName': 'Bericht.txt', 'format': 'txt',
              'team': True, 'content': b64encode(text).decode()}
    allow(0, 'projects.directory.read')
    require(call('b', projects)['items'] == [project], 'Project register limits the company and customer context')
    post(projects, info | {'number': 'P02'}, 403, 'b')
    call('b', files, expected=403)
    post(files, upload, 403, 'b')
    for invalid in ({'customerId': other}, {'propertyId': str(uuid4())}, {'projectId': str(uuid4())},
                    {'equipmentId': str(uuid4())}):
        post(files, upload | {'links': links | invalid}, 404)
    for invalid in ({'fileName': '../x.txt'}, {'fileName': 'Plan.pdf'}, {'format': 'png', 'fileName': 'Plan.png'},
                    {'links': links | {'propertyId': None}}, {'content': b64encode(bytes(37)).decode()}):
        post(files, upload | invalid, 400)
    entry = post(files, upload)
    path = files + '/' + entry['id']
    require(entry['file']['state'] == 'ready' and entry['file']['digest'] == sha256(text).hexdigest(),
            'Only an isolated clean scan and verified object result in a ready document')
    for key, value in links.items():
        page = call('a', files + '?' + key + '=' + value)
        require(page['items'] == [entry], key + ' folder contains the exact same document and version ID')
    assert call('a', path) == entry
    require(call('a', files + '?subject=arbeitsnachweis')['items'] == [entry] and
            not call('a', files + '?subject=unbekannt')['items'] and call('a', path + '/preview')['text'] == text.decode(),
            'Release indexes the title and enables a bounded text preview')
    def download(document, actor='a'):
        request = Request(base + '/api/v1/tenants' + document + '/content',
                          headers={'Authorization': 'Bearer ' + (accounts / actor).read_text().strip()})
        with build_opener(ProxyHandler({})).open(request, timeout=5) as response:
            assert response.headers.get_content_disposition() == 'attachment'
            assert 'no-store' in response.headers['Cache-Control']
            assert response.headers.get('X-Content-Type-Options') == 'nosniff'
            return response.read()
    require(download(path) == text, 'Membership-bound S3 download returns the original private bytes')
    post(path + '/complete', {'revision': 1}, 409)
    require(not call('a', files + '/reminders')['items'], 'Unclassified upload never completes or schedules itself')
    rights = ('documents.files.read', 'projects.directory.read', 'crm.properties.read',
              'assets.components.read', 'catalog.products.read')
    allow(1, *rights, 'documents.team.read')
    require(not call('b', files + '?customerId=' + customer)['items'],
            'A hidden equipment record hides the document even in its customer folder')
    call('b', path, expected=404)
    call('b', path + '/content', expected=404)
    limited = upload | {'links': {'customerId': customer, 'projectId': project['id']}}
    open_entry = post(files, limited)
    link = files + '/' + open_entry['id']
    confidential = post(files, limited | {'team': False})
    second = post(files, limited | {'links': {'customerId': customer, 'projectId': hidden}})
    call('b', files + '/' + second['id'], expected=404)
    call('b', files + '/' + confidential['id'], expected=404)
    require([d['id'] for d in call('b', files)['items']] == [open_entry['id']] and download(link, 'b') == text,
            'Team visibility still needs project, company and document access on every path')
    post(files, limited, 403, 'b')
    allow(2, *rights)
    call('b', link, expected=404)
    require(not call('b', files + '?projectId=' + project['id'])['items'],
            'Removing the team right removes the entry from its project folder')
    review = files + '/' + confidential['id']
    today = datetime.now(timezone.utc).date()
    assignment = {'revision': 1, 'category': 'report', 'documentDate': str(today - timedelta(days=7)),
                  'responsibleUserId': peer}
    for invalid in ({'category': 'unknown'}, {'documentDate': str(today + timedelta(days=1))}):
        post(review + '/classification', assignment | invalid, 400)
    post(review + '/classification', assignment | {'responsibleUserId': str(uuid4())}, 404)
    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(lambda _: post(review + '/classification', assignment, None), range(2)))
    require(sorted(results) == [200, 409] and call('a', review)['revision'] == 2,
            'Concurrent classification schedules exactly one revision')
    post(review + '/classification', assignment | {'revision': 2})
    notices = files + '/reminders'
    scheduled = call('b', notices)
    due = scheduled['items']
    require(len(due) == 1 and set(due[0]) == {'documentId', 'id', 'dueOn'} and due[0]['dueOn'] == str(today)
            and due[0]['documentId'] == confidential['id'] and scheduled == call('b', notices)
            and not call('a', notices)['items'] and call('b', review)['assignedToMe'],
            'One due notice reaches only the responsible membership without name, title or contents')
    post(review + '/complete', {'revision': 2}, 403)
    post(review + '/classification', assignment | {'revision': 2, 'category': 'invoice'}, 403, 'b')
    allow(3, 'documents.files.read')
    require(not call('b', notices)['items'], 'The reminder also respects lost project access')
    allow(4, *rights)
    post(review + '/complete', {'revision': 1}, 409, 'b')
    post(review + '/complete', {'revision': 2}, account='b')
    require(not call('b', notices)['items'] and call('a', review)['completed'],
            'The responsible member closes one classified task with a current revision')
    future = post(path + '/classification', {'revision': 1, 'category': 'contract', 'documentDate': str(today)})
    require(future['dueOn'] == str(today + timedelta(days=30)) and not call('a', notices)['items'],
            'Contract interval does not expose a premature reminder')
    blocked = post(files, limited | {'content': b64encode(MARKER).decode()})
    refused = files + '/' + blocked['id']
    require(blocked['file']['state'] == 'rejected' and not blocked['canRetry'], 'An inert local scanner fingerprint blocks release')
    call('a', refused + '/content', expected=404)
    post(refused + '/retry', {}, 409)
    scanner = Path(scanner_path)
    parked = scanner.with_suffix('.paused')
    scanner.rename(parked)
    try:
        suspended = post(files, limited)
        pending = files + '/' + suspended['id']
        require(suspended['file']['state'] == 'unavailable' and suspended['canRetry'] and
                suspended['file']['digest'] is None, 'Scanner outage retains an isolated retryable upload')
        call('a', pending + '/content', expected=404)
        for endpoint in ('/preview', '/ocr'):
            require(call('a', pending + endpoint, expected=None) in (404, 405), endpoint + ' not available for a suspended version')
        post(pending + '/classification', assignment, 403)
        require({d['id'] for d in call('a', files + '?intake=true')['items']} == {blocked['id'], suspended['id']}
                and not {blocked['id'], suspended['id']} & {d['id'] for d in call('a', files)['items']},
                'Quarantined and rejected items are absent from regular folders')
        quarantine = sql(f"SELECT count(*) FROM documents.quarantine WHERE tenant_id='{tid}' AND content IS NOT NULL")
        indexed = sql(f"SELECT count(*) FROM documents.file_index WHERE tenant_id='{tid}'")
        require(quarantine.stdout.strip() == '1' and indexed.stdout.strip() == '4',
                'No release index entry for rejected or unavailable files')
    finally:
        parked.rename(scanner)
    published = post(pending + '/retry', {})
    count = sql(f"SELECT count(*) FROM documents.file_index WHERE tenant_id='{tid}'").stdout.strip()
    require(published['file']['state'] == 'ready' and published['file']['id'] == suspended['file']['id'] and
            download(pending) == text and count == '5', 'Successful retry publishes and indexes the same version once')
    post(pending + '/retry', {}, 409)
    other_root = '/' + call('b', method='POST', expected=201, body={'requestId': str(uuid4()), 'name': 'Fremd'})['id']
    call('b', other_root + path[len(root):], expected=404)
    post(other_root + '/documents', upload, 404, 'b')
    require(not call('b', other_root + '/documents')['items'], 'Cross-tenant IDs cannot create, list or retrieve documents')
    rows = sql('SELECT count(*) FROM documents.quarantine', 'craftos_host_runtime')
    require([s for s in rows.stdout.splitlines() if s.isdigit()] == ['0'], 'Runtime without a scan scope cannot access quarantine')

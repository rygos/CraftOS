"""GAEB round trips use the documented example and only disposable tenants."""

from base64 import b64encode
from concurrent.futures import ThreadPoolExecutor
from hashlib import sha256
from pathlib import Path
from urllib.request import build_opener, ProxyHandler, Request
from uuid import uuid4

from tenancy_smoke import client


def verify_gaeb(base, accounts, sql, require, *, capture=None):
    call = client(base, accounts)
    peer = call('b')['userId']
    tenant = call('a', method='POST', expected=201, body={
        'requestId': str(uuid4()), 'name': 'Ausschreibungsbüro'})['id']
    root = '/' + tenant
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    member = call('a', root + '/permissions')['members'][0]
    companies = root + '/organization/companies'

    def change(path, data, method='POST'):
        return call('a', path, method=method, body={'revision': call('a', root)['revision']} | data)

    def enable(company, value):
        change(companies + '/' + company + '/configuration/modules/M36', {'enabled': value}, 'PUT')

    def company(name):
        current = change(companies, {'name': name, 'legalForm': 'GmbH', 'seat': 'Lübeck'})['selected']['id']
        enable(current, True)
        return current

    def permit(revision, *grants):
        call('a', root + '/permissions/members/' + peer, method='PUT', body={
            'membershipId': member['membershipId'], 'revision': revision, 'roleIds': [],
            'allow': ['sales.quotes.read', 'documents.templates.read', *grants], 'deny': []})

    north, south = company('Nordufer'), company('Südufer')
    path = root + '/sales/gaeb'
    query = '?companyId=' + north
    preview = path + '/preview'
    fixture = (Path(__file__).resolve().parents[2] / 'docs/user/beispiele/Lesegarten.x83').read_bytes()

    def post(url, body, expected=200, account='a'):
        return call(account, url, method='POST', body=body, expected=expected)

    def source(data):
        return {'companyId': north, 'file': b64encode(data).decode('ascii')}

    def download(draft, phase, who='a'):
        url = f"{path}/{draft['id']}/file{query}&revision={draft['revision']}&phase={phase}"
        req = Request(base + '/api/v1/tenants' + url, headers={
            'Authorization': 'Bearer ' + (accounts / who).read_text().strip()})
        with build_opener(ProxyHandler({})).open(req, timeout=5) as response:
            require(response.headers.get_content_type() == 'application/xml' and
                    response.headers.get_filename().endswith(f'.x{phase}') and
                    'no-store' in response.headers['Cache-Control'] and response.headers['X-Content-Type-Options'] == 'nosniff',
                    'GAEB downloads have fixed filenames, explicit types and no cache')
            return response.read()

    permit(0, 'sales.gaeb.read')
    call('b', path + query, expected=404)
    change(companies + '/' + north + '/members/' + peer + '/fields', {'legalForm': 'hidden', 'seat': 'read'}, 'PUT')
    permit(1)
    call('b', path + query, expected=403)
    permit(2, 'sales.gaeb.read')
    post(preview, source(fixture), 403, 'b')
    require(call('b', path + query) == {'import': False, 'export': False, 'items': [], 'next': None},
            'A GAEB reader cannot preview, import, revise or download a file')
    for data, issue in (
            (fixture[:-20], 'xml'),
            (fixture.replace(b'<GAEB ', b'<!DOCTYPE GAEB><GAEB '), 'xml'),
            (fixture.replace(b'DA83', b'DA84'), 'namespace'),
            (fixture.replace(b'<DP>83', b'<DP>84'), 'phase'),
            (fixture.replace(b'2026-09', b'2021-05'), 'version'),
            (fixture.replace(b'P40', b'P30'), 'identifier'),
            (fixture.replace(b'RNoPart="0020"', b'RNoPart="10"'), 'number'),
            (fixture.replace(b'30.125', b'30.1254'), 'quantity'),
            (fixture.replace(b'<QU>m</QU>', b'<QU>Meter</QU>'), 'value'),
            (fixture.replace(b'<QU>m</QU>', b'<QU>m</QU><Unmapped/>'), 'structure'),
            (b'x' * 1048577, 'size')):
        result = post(preview, source(data))
        require(result == {'issue': issue, 'digest': None, 'document': None},
                'Invalid GAEB input returns only a bounded diagnostic: ' + issue)
        post(path, source(data) | {'requestId': str(uuid4()), 'digest': sha256(data).hexdigest().upper()}, 400)
    post(preview, source(b'x' * 1_100_000), 413)
    report = post(preview, source(fixture))
    document = report['document']
    lines = document['lines']
    require(report['digest'] == sha256(fixture).hexdigest().upper() and
            [r['number'] for r in lines] == ['01', '01.01', '01.01.0010', '01.01.0020',
                                            '01.02', '01.02.0010.A', '01.02.0020'] and
            lines[5]['quantity'] == '30.125' and lines[5]['unit'] == 'm²' and '\n' in lines[5]['detail'] and
            call('a', path + query)['items'] == [], 'Preview keeps every part, index, line break and dimension without writing')
    payload = source(fixture) | {'digest': report['digest'], 'requestId': str(uuid4())}
    post(path, payload | {'digest': '0' * 64}, 409)
    post(path, payload, 403, 'b')
    with ThreadPoolExecutor(max_workers=2) as pool:
        first, replay = pool.map(lambda _: post(path, payload), range(2))
    link = path + '/' + first['id']
    original = link + query + '&revision=1'
    exported = link + '/file' + query + '&revision=1&phase=83'
    require(first == replay == call('b', original) and first['document'] == document and
            len(call('a', path + query)['items']) == 1, 'Concurrent imports with one request key save exactly one draft')
    call('b', exported, expected=403)
    call('b', original.replace(north, south), expected=404)
    call('a', exported.replace(north, south), expected=404)
    call('a', exported.replace('phase=83', 'phase=84'), expected=400)
    call('a', original.replace(north, south), expected=404)
    permit(3, 'sales.gaeb.read', 'sales.gaeb.export')
    for version, edition in (('3.4', first), ('3.3', None)):
        if not edition:
            older = fixture.replace(b'3.4', b'3.3').replace(b'2026-09', b'2021-05')
            revised = source(older) | {'digest': post(preview, source(older))['digest']}
            post(path, payload | revised, 409)
            edition = post(path, revised | {'requestId': str(uuid4())})
        for phase in (81, 83):
            file = download(edition, phase, 'b')
            if capture:
                capture('lesegarten-' + version.replace('.', '') + '.x' + str(phase), file)
            checked = post(preview, source(file))
            require(checked['document'] == document | {'phase': phase, 'version': version},
                    f'GAEB {version} X{phase}: reimport preserves the entire schedule, hierarchy, quantities and descriptions')
    revise = link + '/revisions'
    edits = {'requestId': str(uuid4()), 'companyId': north, 'revision': 1, 'reason': 'Aufmaß am Lesegarten',
             'changes': [{'id': 'P30', 'quantity': '31.625', 'unit': 'm²'}]}
    post(revise, edits, 403, 'b')
    for change_id in ('T1', 'unbekannt', 'P30'):
        post(revise, edits | {'changes': edits['changes'] + [{'id': change_id, 'quantity': '3', 'unit': 'm'}]}, 400)
    permit(4, 'sales.gaeb.read', 'sales.gaeb.import')
    with ThreadPoolExecutor(max_workers=2) as pool:
        later, again = pool.map(lambda _: post(revise, edits, account='b'), range(2))
    post(revise, edits | {'requestId': str(uuid4())}, 409)
    call('b', exported, expected=403)
    file = download(later, 83)
    if capture:
        capture('aufmass-34.x83', file)
    changed = lines[5] | {'quantity': '31.625'}
    require(later == again and later['revision'] == 2 and later['actorId'] == peer and
            later['sourceDigest'] == first['sourceDigest'] and call('a', original) == first and
            post(preview, source(file))['document'] == document | {'lines': lines[:5] + [changed] + lines[6:]},
            'The revised file reflects only the confirmed measurement and the source revision remains unchanged')
    permit(5)
    call('b', original, expected=403)
    enable(north, False)
    call('a', exported, expected=403)
    enable(north, True)
    require(sql("SELECT sales.gaeb_grants_ok(), count(*) FROM sales.gaeb_draft",
                role='craftos_host_runtime').stdout.strip() == 't|0' and
            sql(f"SELECT count(*) FROM sales.gaeb_draft WHERE tenant_id='{tenant}'").stdout.strip() == '3',
            'Three GAEB records exist and none are readable outside the authorized database context')

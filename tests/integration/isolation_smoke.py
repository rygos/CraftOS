"""Cross-channel isolation for two independent tenants and repeated business keys."""
from concurrent.futures import ThreadPoolExecutor
import json
from urllib.request import build_opener, ProxyHandler, Request
from uuid import uuid4

from tenancy_smoke import client


def verify_isolation(base, accounts, sql, require):
    call = client(base, accounts)
    shared_request = str(uuid4())

    def tenant(actor):
        return call(actor, method='POST', expected=201, body={'requestId': shared_request, 'name': 'Verbandsbetrieb'})

    west, east = tenant('a'), tenant('b')

    def provision(actor, site, city):
        tid = site['id']
        root = '/' + tid
        org = root + '/organization'

        def save(path, values, method='POST'):
            return call(actor, path, method=method, body=values | {'revision': call(actor, root)['revision']})

        profile = {'name': 'Montage', 'legalForm': 'GmbH', 'seat': city}
        company = save(org + '/companies', profile)['selected']['id']
        route = org + '/companies/' + company
        save(route + '/branches', {'code': 'HQ', 'name': city})
        config = route + '/configuration'
        save(config + '/modules/M36', {'enabled': True}, 'PUT')
        header = save(config + '/letterheads', {'lines': 'Werk ' + city})['letterheads'][0]
        series = save(config + '/series', {'letterheadId': header['id'], 'prefix': 'MI', 'next': 17,
                                           'profile': 'DE-REGEL-2026.1'})['series'][0]
        path = config + '/series/' + series['id'] + '/documents'
        receipt = call(actor, path, method='POST', body={'edition': series['edition'], 'requestId': shared_request,
                       'date': '2026-02-04', 'title': 'Montage ' + city, 'netCents': 12345})['document']
        return {'actor': actor, 'tenant': tid, 'company': company, 'row': profile | {'id': company},
                'route': route, 'path': path, 'series': series['id'], 'document': receipt}

    one = provision('a', west, 'Wesel')
    two = provision('a', west, 'Vreden')
    three = provision('b', east, 'Erfurt')
    sites = (one, two, three)
    require(len({site['company'] for site in sites}) == 3 and
            {site['document']['number'] for site in sites} == {'MI-000017'} and
            all(call(site['actor'], site['path']) == [site['document']] for site in sites),
            'Two independent tenants and two sibling companies can reuse business keys without sharing a document')
    for site in sites:
        actor = site['actor']
        other = 'b' if actor == 'a' else 'a'
        target = site['route']
        call(None, target + '/export', expected=401)
        call(other, target + '/export', expected=404)
        call(other, site['path'], expected=404)
        call(other, '/' + site['tenant'] + '/organization/search', method='POST', body={'query': ''}, expected=404)
        for foreign in sites:
            if site is foreign:
                continue
            call(actor, target + '/configuration/series/' + foreign['series'] + '/documents', expected=404)
        require(call(actor, target)['selected']['branches'][0]['name'] == site['row']['seat'],
                'Branch HQ belongs to its selected company in ' + site['row']['seat'])

    def search(actor, tid, value):
        return call(actor, '/' + tid + '/organization/search', method='POST', body={'query': value})['items']

    require(not search('a', west['id'], 'Erfurt') and not search('b', east['id'], 'Wesel')
            and len(search('a', west['id'], 'Montage')) == 2 and search('b', east['id'], 'Montage') == [three['row']],
            'Current tenant and authorized companies bound search results even with identical names')
    opener = build_opener(ProxyHandler({}))

    def download(site):
        token = (accounts / site['actor']).read_text().strip()
        address = base + '/api/v1/tenants' + site['route'] + '/export'
        with opener.open(Request(address, headers={'Authorization': 'Bearer ' + token}), timeout=7) as reply:
            if (reply.headers.get_content_disposition() != 'attachment' or
                    reply.headers.get_filename() != 'gesellschaft-' + site['company'] + '.json' or
                    reply.headers.get('Cache-Control') != 'no-store'):
                raise RuntimeError('Company export needs a scoped attachment and no-store')
            return json.load(reply)

    with ThreadPoolExecutor(max_workers=6) as pool:
        replies = list(pool.map(download, sites * 5))
    require(replies == [s['row'] for s in sites] * 5, 'Concurrent export jobs deliver only their own authorized file')

    # Each SELECT runs in the same PostgreSQL backend. Check both COMMIT and ROLLBACK reset local scope.
    steps = ["SELECT 'pid=' || pg_backend_pid();"]
    for entry, end in zip((one, three, two), ('COMMIT', 'ROLLBACK', 'COMMIT'), strict=True):
        steps += ["SELECT 'blank=' || count(*) FROM tenancy.branch;",
                  f"BEGIN; SET LOCAL craftos.tenant_id='{entry['tenant']}';",
                  "SELECT 'tenant-only=' || count(*) FROM tenancy.branch;",
                  f"SET LOCAL craftos.company_id='{entry['company']}';",
                  "SELECT 'HQ=' || name FROM tenancy.branch WHERE code='HQ';", end + ';']
    steps += ["SELECT 'blank=' || count(*) FROM tenancy.branch;",
              f"BEGIN; SET LOCAL craftos.tenant_id='{one['tenant']}'; SET LOCAL craftos.company_id='{three['company']}';",
              "SELECT 'mixed=' || count(*) FROM tenancy.branch; ROLLBACK;", "SELECT 'pid=' || pg_backend_pid();"]
    lines = [line for line in sql('\n'.join(steps), 'craftos_host_runtime').stdout.splitlines() if '=' in line]
    expected = [item for city in ('Wesel', 'Erfurt', 'Vreden') for item in ('blank=0', 'tenant-only=0', 'HQ=' + city)]
    require(lines[0].startswith('pid=') and lines[-1] == lines[0] and lines[1:-1] == [*expected, 'blank=0', 'mixed=0'],
            'A single SQL connection resets company and tenant at commit and rollback and rejects mixed selections')

    role = 'craftos_host_runtime'
    event_id = str(uuid4())
    activation = json.loads(sql(f"SELECT envelope FROM tenancy.outbox WHERE tenant_id='{three['tenant']}'").stdout)
    activation['eventId'] = event_id
    for selected in (None, one['tenant']):
        select = f"SET LOCAL craftos.tenant_id='{selected}';" if selected else ''
        attempted = sql(f"""BEGIN; {select}
            INSERT INTO tenancy.outbox(tenant_id, event_id, envelope)
            VALUES ('{one['tenant']}', '{event_id}', '{json.dumps(activation)}'); ROLLBACK;""", role, allow_error=True)
        require(attempted.returncode != 0 and 'row-level security' in attempted.stderr,
                'Runtime cannot enqueue a foreign activation with missing or contradictory tenant context')
    require(sql(f"SELECT count(*) FROM tenancy.outbox WHERE event_id='{event_id}'").stdout.strip() == '0'
            and sql('SELECT envelope FROM tenancy.outbox', role, allow_error=True).returncode != 0,
            'No invalid activation survives and the runtime cannot read the global delivery queue')

    user = east['members'][0]
    root = '/' + west['id']

    def revision():
        return call('a', root)['revision']

    def share(level):
        call('a', one['route'] + '/members/' + user + '/fields', method='PUT',
             body={'legalForm': 'hidden', 'seat': level, 'revision': revision()})

    call('a', root + '/members/' + user + '?revision=' + str(revision()), method='PUT')
    share('read')
    projection = {k: v for k, v in one['row'].items() if k != 'legalForm'}
    member = one | {'actor': 'b'}
    require(download(member) == projection and download(one) == one['row'] and not search('b', west['id'], 'Vreden'),
            'Cached full and filtered company exports have independent audiences within one tenant')
    call('b', two['route'] + '/export', expected=404)
    share('hidden')
    require(download(member) == {'id': one['company'], 'name': 'Montage'} and not search('b', west['id'], 'Wesel'),
            'Removing field visibility changes the next export and search despite a warm cache')
    call('a', root + '/members/' + user + '?revision=' + str(revision()), method='DELETE')
    call('b', one['route'] + '/export', expected=404)
    require(download(three) == three['row'] and download(one) == one['row'],
            'Revocation drops access to the former job scope and preserves both authorized owners')
    return sites

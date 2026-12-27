"""Company settings, numbering, applicable rules and operator-side module entitlements."""
from concurrent.futures import ThreadPoolExecutor
import signal
import subprocess
import time
from uuid import uuid4

from tenancy_smoke import client


def verify_settings(base, accounts, sql, require, host, env, checkout, get, browser_process, free_ports):
    call = client(base, accounts)
    tenant = call('a', method='POST', expected=201, body={'requestId': str(uuid4()), 'name': 'Unternehmensgruppe'})
    tid = tenant['id']
    root = '/' + tid
    member = call('b')['userId']
    call('a', root + '/members/' + member + '?revision=1', method='PUT')
    companies = root + '/organization/companies/'

    def company(name, revision):
        body = {'revision': revision, 'name': name, 'legalForm': 'GmbH', 'seat': 'Bremen'}
        return call('a', companies[:-1], method='POST', body=body)['selected']['id']

    north, south = company('Nord GmbH', 2), company('Süd GmbH', 3)
    a, b = [companies + cid + '/configuration' for cid in (north, south)]
    start = call('a', a)
    call('b', a, expected=403)
    call('a', companies + str(uuid4()) + '/configuration', expected=404)
    require(start['revision'] == 4 and not start['series'] and not any(m['enabled'] for m in start['modules']),
            'No implicit company activation, even for an entitled operator')

    def change(path, data, method='POST', expected=200, target=call):
        revision = target('a', root)['revision']
        return target('a', path, method=method, body={'revision': revision} | data, expected=expected)

    def toggle(path, enabled, expected=200, target=call):
        return change(path + '/modules/M36', {'enabled': enabled}, 'PUT', expected, target)

    change(a + '/modules/M28', {'enabled': True}, 'PUT', 403)
    change(a + '/modules/unknown', {'enabled': True}, 'PUT', 400)
    change(a + '/letterheads', {'lines': 'Gesperrt'}, expected=403)
    call('b', a + '/modules/M36', method='PUT', body={'enabled': True, 'revision': 4}, expected=403)
    activation = toggle(a, True)
    profiles = {p['version']: p for p in activation['profiles']}
    de = 'DE-REGEL-2026.1'
    require(profiles[de]['review'] == 'pending' and profiles[de]['country'] == 'DE'
            and all(p['review'] != 'approved' for p in profiles.values()),
            'DE has a distinct evidence state and no jurisdiction is marked released')
    toggle(b, True)
    lines = ['Nord GmbH\nBremen', 'Süd GmbH\nKiel']
    change(a + '/letterheads', {'lines': 'Unzulässig\t'}, expected=400)
    headers = [change(path + '/letterheads', {'lines': label})['letterheads'][0]['id']
               for path, label in zip((a, b), lines, strict=True)]
    series = {'prefix': 'nw', 'letterheadId': headers[0], 'next': 41, 'profile': de}
    change(a + '/series', series | {'letterheadId': headers[1]}, expected=404)
    for invalid in ({'profile': 'XX-2026'}, {'profile': 'DE-REGEL-2099'}, {'prefix': '1??'}, {'next': 0}):
        change(a + '/series', series | invalid, expected=400)
    item_a = change(a + '/series', series)['series'][0]
    change(a + '/series', series | {'prefix': 'NW'}, expected=409)
    item_b = change(b + '/series', series | {'prefix': 'so', 'letterheadId': headers[1]})['series'][0]
    path_a = a + '/series/' + item_a['id']
    path_b = b + '/series/' + item_b['id']
    docs_a, docs_b = path_a + '/documents', path_b + '/documents'
    editions = {docs_a: item_a['edition'], docs_b: item_b['edition']}
    call('a', a + '/series/' + item_b['id'] + '/documents', expected=404)
    call('b', docs_a, expected=403)

    def input_for(date='2026-03-20'):
        return {'requestId': str(uuid4()), 'date': date, 'title': 'Arbeitsprobe', 'netCents': 10000}

    def issue(path, data, status=200):
        return call('a', path, method='POST', body={'edition': editions[path]} | data, expected=status)

    request = input_for()
    issue(docs_a, request | {'sequence': 900}, 400)
    issue(docs_a, input_for('2025-12-31'), 400)
    issue(docs_a, request | {'netCents': 0}, 400)
    first = issue(docs_a, request)
    require(issue(docs_a, request) == first and first['document']['number'] == 'NW-000041'
            and first['document']['letterhead'] == lines[0] and first['document']['taxCents'] == 1900
            and first['document']['grossCents'] == 11900, 'DE reference amount and idempotent company numbering')
    issue(docs_a, request | {'title': 'Anderer Beleg'}, 409)
    change(path_a, series | {'next': 41}, 'PUT', 409)
    change(path_a, series | {'next': 42, 'prefix': 'SO'}, 'PUT', 409)
    change(path_b, series | {'prefix': 'SO', 'letterheadId': headers[0]}, 'PUT', 404)
    sql("""ALTER TABLE tenancy.audit ADD CONSTRAINT test_document_failure
           CHECK (action <> 'document.issued') NOT VALID""")
    try:
        issue(docs_b, input_for(), 503)
        require(not call('a', docs_b) and call('a', b)['series'][0]['next'] == 41,
                'Document, audit and counter roll back together')
    finally:
        sql('ALTER TABLE tenancy.audit DROP CONSTRAINT test_document_failure')

    def create(path):
        return issue(path, input_for())['document']

    with ThreadPoolExecutor(max_workers=6) as pool:
        copies = list(pool.map(create, [docs_a, docs_b] * 5))
    for offset, prefix, minimum in ((0, 'NW', 42), (1, 'SO', 41)):
        selected = copies[offset::2]
        require({doc['number'] for doc in selected} == {f'{prefix}-{i:06}' for i in range(minimum, minimum + 5)}
                and all(doc['letterhead'] == lines[offset] for doc in selected),
                'Parallel issue preserves company, letterhead and unique sequence for ' + prefix)
    require(call('a', docs_a + '?before=42') == [first['document']], 'Older records remain available by sequence')
    before = call('a', docs_a)
    disabled = toggle(a, False)
    call('a', docs_a, expected=403)
    issue(docs_a, input_for(), 403)
    change(a + '/letterheads', {'lines': 'Nicht aktiv'}, expected=403)
    require(not disabled['series'] and not disabled['letterheads'] and len(call('a', docs_b)) == 5,
            'Disabling M36 blocks direct access and leaves the other company active')
    toggle(a, True)
    require(call('a', docs_a) == before, 'Reactivation restores unchanged module data')

    other_header = change(a + '/letterheads', {'lines': 'Nord GmbH\nZweigstelle'})['letterheads'][-1]['id']
    new_rule = series | {'next': 47, 'letterheadId': other_header, 'profile': 'XZ-TEST-2026.1'}
    updated = change(path_a, new_rule, 'PUT')
    issue(docs_a, input_for(), 409)
    require(issue(docs_a, request)['document'] == first['document'],
            'A stale configuration rejects new work but retries retain the original edition')
    editions[docs_a] = updated['series'][0]['edition']
    early = issue(docs_a, input_for('2026-06-30'))['document']
    issue(docs_a, input_for('2026-07-01'), 400)
    updated = change(path_a, new_rule | {'next': 48, 'profile': 'XZ-TEST-2026.2'}, 'PUT')
    editions[docs_a] = updated['series'][0]['edition']
    late = issue(docs_a, input_for('2026-07-01'))['document']
    require(early['taxCents'] == 1250 and late['taxCents'] == 1500 and late['profile']['review'] == 'synthetic'
            and late['letterhead'].endswith('Zweigstelle') and call('a', docs_a)[-1] == first['document'],
            'Profile and letterhead changes are prospective and respect both validity boundaries')
    rows = sql(f"""SELECT profile, review FROM tenancy.number_edition WHERE tenant_id='{tid}' AND company_id='{north}'
                   ORDER BY revision""").stdout.splitlines()
    require(rows == [de + '|pending', 'XZ-TEST-2026.1|synthetic', 'XZ-TEST-2026.2|synthetic']
            and sql(f"SELECT count(*) FROM tenancy.audit WHERE tenant_id='{tid}' AND action='document.issued'").stdout.strip() == '13',
            'Only committed documents count and every rule publication preserves its evidence state')
    role = 'craftos_host_runtime'
    scope = f"BEGIN; SET LOCAL craftos.tenant_id='{tid}'; SET LOCAL craftos.company_id='{north}'; "
    require(sql(scope + 'SELECT count(*) FROM tenancy.company_document; ROLLBACK', role).stdout.splitlines()[-2] == '0',
            'The company alone does not grant settings access')
    admin = scope + "SET LOCAL craftos.company_admin='yes'; "
    require(sql(admin + 'SELECT count(*) FROM tenancy.company_document; ROLLBACK', role).stdout.splitlines()[-2] == '8'
            and sql(admin + 'UPDATE tenancy.company_document SET net_amount=2 WHERE false', role, allow_error=True).returncode,
            'Row security selects only the chosen company and issued records cannot be overwritten')

    # A second host has explicit assignments for the first company only.
    origin = 'http://127.0.0.1:' + str(free_ports(1)[0])
    rights = f'{tid}/{north}/M36;{tid}/{north}/M28'
    with browser_process(['dotnet', str(host), '--urls', origin], cwd=checkout, env=env | {
            'CRAFTOS_COMPANY_ENTITLEMENTS': rights}, interrupt=signal.SIGTERM,
            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL) as process:
        for _ in range(60):
            if process.poll() is not None:
                raise RuntimeError('Test host with explicit module grants stopped')
            try:
                if get(origin + '/health/ready')[0] == 200:
                    break
            except OSError:
                pass
            time.sleep(.2)
        else:
            raise RuntimeError('Test host with explicit module grants unavailable')
        licensed = client(origin, accounts)
        from setup_smoke import verify_setup_license
        verify_setup_license(call, licensed, require)
        licensed('a', docs_b, expected=403)
        toggle(b, True, 403, licensed)
        archive = a + '/archive/' + first['document']['id']
        licensed('a', archive, expected=403)
        change(a + '/modules/M28', {'enabled': True}, 'PUT', target=licensed)
        licensed('b', archive, expected=403)
        call('a', archive, expected=403)
        require(licensed('a', archive) == first['document'], 'Archive copy requires a license, activation and the business right')
        change(a + '/modules/M28', {'enabled': False}, 'PUT', target=licensed)
        licensed('a', archive, expected=403)

    midpoint = input_for() | {'netCents': 50}
    with ThreadPoolExecutor(max_workers=2) as pool:
        repeated = list(pool.map(lambda _: issue(docs_b, midpoint), range(2)))
    doc = repeated[0]['document']
    require(repeated[0] == repeated[1] and doc['taxCents'] == 10 and doc['grossCents'] == 60
            and doc['rounding'] == 'cent-away-from-zero-v1' and doc['number'] == 'SO-000046',
            'Concurrent retries commit one document and round a half cent exactly once')
    maximum = issue(docs_b, input_for() | {'netCents': 99_999_999_999})['document']
    issue(docs_b, input_for() | {'netCents': 100_000_000_000}, 400)
    values = sql(f"""SELECT net_amount, tax_amount, gross_amount, currency FROM tenancy.company_document
                     WHERE tenant_id='{tid}' AND company_id='{south}' AND id='{maximum["id"]}'""").stdout.strip()
    require(maximum['grossCents'] == 118_999_999_999 and values == '999999999.99|190000000.00|1189999999.99|EUR',
            'Upper bound is preserved exactly in numeric columns and integer-cent transport')

    # A deliberate forward-only continuation is already supported for
    # internal M36 documents. This is not an import or a fiscal number series.
    north_history = call('a', docs_a)
    north_series = call('a', a)['series']
    south_history = call('a', docs_b)
    previous_south = next(row for row in call('a', b)['series'] if row['id'] == item_b['id'])
    require(previous_south['next'] == maximum['sequence'] + 1,
            'The existing internal series continues from the committed document')
    jump = previous_south['next'] + 5
    forward = series | {'prefix': 'SO', 'letterheadId': headers[1], 'next': jump}
    advanced = change(path_b, forward, 'PUT')
    advanced_series = next(row for row in advanced['series'] if row['id'] == item_b['id'])
    require(advanced_series['next'] == jump and advanced_series['edition'] != editions[docs_b]
            and call('a', docs_b) == south_history,
            'An explicit higher start changes the edition without issuing or renumbering documents')
    for _ in range(2):
        require(next(row for row in call('a', b)['series'] if row['id'] == item_b['id']) == advanced_series,
                'Reading the configured next value never consumes a number')

    forward_request = input_for()
    issue(docs_b, forward_request, 409)
    require(issue(docs_b, midpoint)['document'] == doc
            and call('a', docs_b) == south_history,
            'Old edition rejects new work but retains the exact previously issued document')
    editions[docs_b] = advanced_series['edition']
    with ThreadPoolExecutor(max_workers=2) as pool:
        forward_replies = list(pool.map(lambda _: issue(docs_b, forward_request), range(2)))
    continued = forward_replies[0]['document']
    require(forward_replies[0] == forward_replies[1]
            and continued['number'] == f'SO-{jump:06}' and continued['sequence'] == jump
            and call('a', docs_b) == [continued] + south_history,
            'The same deliberate request commits exactly one document at the higher value')
    change(path_b, forward | {'next': jump - 1}, 'PUT', 409)
    continued_series = next(row for row in call('a', b)['series'] if row['id'] == item_b['id'])
    skipped = sql(f"""SELECT count(*) FROM tenancy.company_document WHERE tenant_id='{tid}'
                        AND company_id='{south}' AND series_id='{item_b['id']}'
                        AND sequence_number >= {previous_south['next']} AND sequence_number < {jump}""").stdout.strip()
    require(continued_series['next'] == jump + 1 and skipped == '0',
            'Skipped values cannot be reclaimed by rewinding the existing internal series')

    # A separately configured prefix is a separate internal series in the
    # same company; its start does not move the previous prefix's counter.
    alternate = change(b + '/series', forward | {'prefix': 'ALT'})
    alt = next(row for row in alternate['series'] if row['prefix'] == 'ALT')
    alt_docs = b + '/series/' + alt['id'] + '/documents'
    editions[alt_docs] = alt['edition']
    require(alt['next'] == jump and not call('a', alt_docs),
            'A new prefix at an explicit start has no issued document until requested')
    alt_document = issue(alt_docs, input_for())['document']
    require(alt_document['number'] == f'ALT-{jump:06}'
            and alt_document['sequence'] == jump
            and call('a', alt_docs) == [alt_document]
            and next(row for row in call('a', b)['series'] if row['id'] == item_b['id']) == continued_series
            and call('a', docs_b) == [continued] + south_history
            and call('a', docs_a) == north_history and call('a', a)['series'] == north_series,
            'A distinct prefix stays independent of the existing series and other company')

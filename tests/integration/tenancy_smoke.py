"""Synthetic identities issued by the opt-in Development host; never log bearer values."""

from concurrent.futures import ThreadPoolExecutor
import json
import time
from urllib.error import HTTPError
from urllib.request import build_opener, ProxyHandler, Request
from uuid import uuid4


def client(base, directory):
    opener = build_opener(ProxyHandler({}))

    def call(account, path='', *, collection='tenants', access=None, method='GET', body=None, expected=200,
             origin=None, timeout=5, ubl_original=False):
        headers = {'Content-Type': 'application/json'}
        if origin:
            headers['Origin'] = origin
        if access:
            headers['Authorization'] = 'Bearer ' + access
        elif account:
            headers['Authorization'] = 'Bearer ' + (directory / account).read_text().strip()
        req = Request(base + '/api/v1/' + collection + path, headers=headers, method=method,
                      data=json.dumps(body).encode() if body is not None else None)
        try:
            response = opener.open(req, timeout=timeout)
        except HTTPError as error:
            response = error
        with response:
            if expected is None:
                return response.status
            if response.status != expected:
                raise RuntimeError(f'{collection} {method}: expected {expected}, got {response.status}')
            if ubl_original:
                if response.geturl() != req.full_url:
                    raise RuntimeError('Unexpected original download location')
                if expected == 200:
                    if (response.headers.get('Cache-Control') != 'private, no-store'
                            or response.headers.get_content_type() != 'application/xml'):
                        raise RuntimeError('Expected an uncached UBL original')
                    return response.read()
                if expected != 404 or response.headers.get('Cache-Control') != 'no-store' or response.read():
                    raise RuntimeError('Expected an uncached, empty missing-original response')
                return None
            if response.headers.get('Cache-Control') != 'no-store':
                raise RuntimeError('Tenant data must not be cached')
            return json.loads(response.read() or 'null')

    return call


def verify_tenancy(base, directory, sql, require, hold_tenant_writes):
    call = client(base, directory)

    def create(account):
        body = {'requestId': str(uuid4()), 'name': '  Musterbetrieb  '}
        view = call(account, method='POST', body=body, expected=201)
        require(view['name'] == 'Musterbetrieb' and view['revision'] == 1 and view['canManage'],
                'Creation assigns creator membership and normalizes name')
        call(account, method='POST', body=body, expected=409)
        call(account, method='POST', body=body | {'name': 'Anderer Betrieb'}, expected=409)
        return view

    a, b = create('a'), create('b')
    pa, pb = '/' + a['id'], '/' + b['id']
    owner = call('a', '/me', collection='users')['account']
    second = call('b', '/me', collection='users')['account']

    def label(account):
        return {key: account[key] for key in ('id', 'displayName', 'handle')}

    require(a['memberIdentities'] == [label(owner)] and b['memberIdentities'] == [label(second)],
            'Creation returns only the named owner of each distinct tenant, with immutable handle')
    require(pa != pb and call('a', pa) == a and call('b', pb) == b,
            'Two independent tenants may have the same name')
    require(call('a')['tenantIds'] == [a['id']] and call('b')['tenantIds'] == [b['id']],
            'Discovery returns only the account’s memberships')
    require(call('a', '/choices') == {'items': [{'id': a['id'], 'name': a['name']}], 'next': None}
            and not call('a', '/choices?after=' + a['id'])['items'], 'The chooser names only own memberships')
    call('a', pb + '/workspace', expected=404)
    require(all(call('a', pa + '/workspace').values()), 'All implemented workspaces are available to the tenant owner')
    require(call('a', pb, expected=404) == call('a', '/' + str(uuid4()), expected=404),
            'Unknown and foreign tenant produce the same refusal')
    call('a', pb, method='PUT', body={'name': 'Nicht erlaubt', 'revision': 1}, expected=404)
    require(call('b', pb) == b, 'Denied update leaves tenant B unchanged')
    for actor, path in [('a', pa), ('b', pb)]:
        changed = call(actor, path, method='PUT', body={'name': 'Betrieb ' + actor, 'revision': 1})
        require(changed['name'] == 'Betrieb ' + actor and changed['revision'] == 2,
                'Authorized update increments revision')
        call(actor, path, method='PUT', body={'name': 'Veraltet', 'revision': 1}, expected=409)
    call('a', pa, method='PUT', body={'name': '   ', 'revision': 2}, expected=400)
    call('a', pa, method='PUT', body={'name': 'Betrieb\r', 'revision': 2}, expected=400)
    call('a', pa, method='PUT', body={'name': 'Test', 'revision': 2, 'creatorId': b['members'][0]}, expected=400)
    member = b['members'][0]
    path = pa + '/members/' + member
    call('a', pa + '/members/' + str(uuid4()) + '?revision=2', method='PUT', expected=400)
    call('b', path + '?revision=2', method='PUT', expected=404)
    added = call('a', path + '?revision=2', method='PUT')
    require({row['id']: row for row in added['memberIdentities']} == {owner['id']: label(owner), member: label(second)},
            'Owner receives only active exact members with minimal label fields')
    duplicate = call('a', '/' + member, collection='users', method='PUT', body={
        'revision': second['revision'], 'displayName': owner['displayName'], 'enabled': True})
    current = call('a', pa)
    require(current['revision'] == added['revision'] and
            {row['id']: row for row in current['memberIdentities']} == {owner['id']: label(owner), member: label(duplicate)},
            'Same-name members retain distinct stable handles and IDs; current name refreshes without tenant revision')
    disabled = call('a', '/' + member, collection='users', method='PUT', body={
        'revision': duplicate['revision'], 'displayName': duplicate['displayName'], 'enabled': False})
    require(call('a', pa)['memberIdentities'] == [label(owner)] and member in call('a', pa)['members'],
            'Suspension omits identity label without discarding the membership ID')
    call('b', pa, expected=401)
    restored = call('a', '/' + member, collection='users', method='PUT', body={
        'revision': disabled['revision'], 'displayName': second['displayName'], 'enabled': True})
    require({row['id']: row for row in call('a', pa)['memberIdentities']} == {
        owner['id']: label(owner), member: label(restored)}, 'Reactivation uses current name with unchanged identity')
    other = call('b', pa)
    require(not other['canManage'] and other['members'] == [] and other['memberIdentities'] == [] and other['name'] == 'Betrieb a',
            'A second membership allows switching but does not confer management rights')
    require(not any(call('b', pa + '/workspace').values()) and len(call('b', '/choices')['items']) == 2,
            'Membership alone exposes neither business shortcuts nor dashboard resources')
    call('b', pa + '/crm/customers/summary', expected=403)
    call('b', pa + '/crm/leads/upcoming?through=2026-03-01', expected=403)
    call('b', pa, method='PUT', body={'name': 'Nein', 'revision': 3}, expected=403)
    call('b', path + '?revision=3', method='DELETE', expected=403)
    call('a', pa + '/members/' + a['members'][0] + '?revision=3', method='DELETE', expected=409)

    def wait_for_queued(count):
        deadline = time.monotonic() + 2
        while time.monotonic() < deadline:
            waiting = sql("SELECT count(*) FROM pg_stat_activity WHERE usename='craftos_host_runtime' "
                          "AND wait_event_type='Lock' AND query LIKE '%FROM tenancy.tenant%'").stdout.strip()
            if waiting == str(count):
                return
            time.sleep(.05)
        raise RuntimeError('Tenant requests did not queue at the expected lock')

    with ThreadPoolExecutor(max_workers=2) as pool:
        with hold_tenant_writes():
            removal = pool.submit(call, 'a', path + '?revision=3', method='DELETE')
            wait_for_queued(1)
            reader = pool.submit(call, 'b', pa, expected=None)
            wait_for_queued(2)
        require(removal.result()['memberIdentities'] == [label(owner)], 'Removal response excludes the withdrawn member label')
        require(reader.result() == 404, 'Waiting reader rechecks membership after concurrent withdrawal')
    call('b', pa, expected=404)
    require(call('b')['tenantIds'] == [b['id']] and call('b', pb)['name'] == 'Betrieb b',
            'Membership withdrawal takes effect on the next request without signing in again')
    require(call('b', '/choices')['items'] == [{'id': b['id'], 'name': 'Betrieb b'}],
            'The chooser removes a withdrawn tenant on reload')
    call('b', pa + '/workspace', expected=404)
    require(sql('SELECT count(*) FROM tenancy.audit').stdout.strip() == '6',
            'Only committed revisions produce audit records')
    events = [json.loads(row) for row in sql('SELECT envelope FROM tenancy.outbox').stdout.splitlines()]
    require(len(events) == 2 and {e['scope']['tenantId'] for e in events} == {a['id'], b['id']}
            and all(e['eventType'] == 'tenancy.tenant-activated.v1' and e['payload'] == {}
                    and e['scope']['level'] == 'tenant' and e['envelopeVersion'] == 1
                    and e['aggregate'] == {'type': 'tenant', 'id': e['scope']['tenantId'], 'version': 1} for e in events),
            'One scoped activation per tenant, no duplicate on retry')
    role = 'craftos_host_runtime'
    require(sql('SELECT count(*) FROM tenancy.tenant', role).stdout.strip() == '0', 'No implicit tenant in PostgreSQL')
    scope = f"BEGIN; SET LOCAL craftos.tenant_id = '{a['id']}'; "
    require(sql(scope + 'SELECT id FROM tenancy.tenant; ROLLBACK', role).stdout.splitlines() == ['BEGIN', 'SET', a['id'], 'ROLLBACK'],
            'PostgreSQL limits a raw scoped query to A')
    require(sql(scope + f"INSERT INTO tenancy.membership VALUES ('{b['id']}', '{uuid4()}')", role,
                allow_error=True).returncode != 0, 'RLS rejects a foreign membership insert')
    before = call('a', pa)
    sql('ALTER TABLE tenancy.audit ADD CONSTRAINT test_failure CHECK (revision < 5)')
    try:
        call('a', pa, method='PUT', body={'name': 'Rollback', 'revision': 4}, expected=503)
        require(call('a', pa) == before, 'Audit failure rolls back the entire change')
    finally:
        sql('ALTER TABLE tenancy.audit DROP CONSTRAINT test_failure')

    def rename(name):
        return call('a', pa, method='PUT', body={'name': name, 'revision': 4}, expected=None)

    names = ['Nord', 'Süd']
    with ThreadPoolExecutor(max_workers=2) as pool:
        results = list(pool.map(rename, names))
    after = call('a', pa)
    require(sorted(results) == [200, 409] and after['revision'] == 5 and after['name'] == names[results.index(200)]
            and sql('SELECT count(*) FROM tenancy.audit').stdout.strip() == '7', 'Concurrent edits commit only one revision')
    manifest = directory / 'accounts.json'
    original = manifest.read_bytes()
    try:
        entries = json.loads(original)
        entries[0]['expires'] = '2000-01-01T00:00:00Z'
        manifest.write_text(json.dumps(entries))
        call('a', expected=401)
        require(call('b')['userId'] == member, 'Expired test account denied independently')
    finally:
        manifest.write_bytes(original)

    from organization_smoke import verify_organization
    verify_organization(call, sql, require)
    from units_smoke import verify_units
    verify_units(call, sql, require)
    from identity_smoke import verify_users
    verify_users(call, sql, require)
    from access_smoke import verify_access
    checked = verify_access(call, sql, require)
    from fields_smoke import verify_fields
    verify_fields(call, sql, require)
    from permissions_smoke import verify_permissions
    checked += verify_permissions(base, call, sql, require, hold_tenant_writes, wait_for_queued)
    from factors_smoke import verify_factors
    checked += verify_factors(call, sql, require)
    from audit_smoke import verify_audit
    verify_audit(call, sql, require)
    return checked

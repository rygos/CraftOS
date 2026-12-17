"""Audit projections on a disposable migrated host. Verify permissions, state, ordering and grants."""
from datetime import datetime
import json
from uuid import uuid4


def verify_audit(call, sql, require):
    operator = call('a')['userId']
    member = call('b')['userId']
    created = call('a', method='POST', expected=201, body={'requestId': str(uuid4()), 'name': 'Prüfbetrieb'})
    base = '/' + created['id']
    audit = base + '/audit/'
    changes = audit + 'changes'
    permissions = audit + 'permissions'
    call(None, changes, expected=401)
    call('b', changes, expected=404)
    call('b', permissions, expected=404)
    call('a', base + '/members/' + member + '?revision=1', method='PUT')
    call('a', audit + 'access', expected=400)
    call('a', '/permissions', collection='audit', expected=400)
    start = call('a', permissions)
    require(start == {'tenantId': created['id'], 'source': 'permissions', 'items': [], 'next': None},
            'A new tenant has no inherited permission events')
    role = {'revision': 0, 'name': 'Nur intern sichtbar', 'permissions': ['tenant.rename']}
    matrix = call('a', base + '/permissions/roles', method='POST', body=role)
    rid = matrix['roles'][0]['id']
    rights = {'membershipId': matrix['members'][0]['membershipId'], 'roleIds': [rid],
              'allow': [], 'deny': ['groups.edit']}
    assign = base + '/permissions/members/' + member
    call('a', assign, method='PUT', body=rights | {'revision': 1})
    events = call('a', permissions)
    grant, creation = events['items']
    require(events['tenantId'] == created['id'] and events['source'] == 'permissions'
            and grant['action'] == 'permissions.assigned' and grant['outcome'] == 'succeeded' and grant['revision'] == 2
            and grant['actorId'] == operator and grant['targetId'] == member and grant['rights'] == rights
            and datetime.fromisoformat(grant['occurredAt']).utcoffset().total_seconds() == 0
            and creation['action'] == 'role.created' and creation['targetId'] == rid and creation['revision'] == 1
            and creation['rights']['allow'] == ['tenant.rename'] and role['name'] not in json.dumps(events),
            'Rights history identifies tenant, author, member, binding, role, deny list, result and UTC time')
    sql(f"""ALTER TABLE identity.permission_audit ADD CONSTRAINT test_audit_failure
            CHECK (tenant_id <> '{created["id"]}' OR revision <> 3)""")
    try:
        call('a', assign, method='PUT', body=rights | {'revision': 2, 'roleIds': []}, expected=503)
        require(call('a', permissions) == events and call('a', base + '/permissions')['revision'] == 2,
                'A rolled-back update has no successful audit entry or change of permissions')
    finally:
        sql('ALTER TABLE identity.permission_audit DROP CONSTRAINT test_audit_failure')

    call('b', base, method='PUT', body={'name': 'Umbenannt', 'revision': 2})
    call('b', permissions, expected=403)
    call('b', changes, expected=403)
    call('b', '/accounts', collection='audit', expected=403)
    call('b', '/network', collection='audit', expected=403)
    call('b', '/access', collection='audit', expected=403)
    access = call('a', '/access', collection='audit')
    refusal = access['items'][0]
    require(refusal['action'] == 'access.forbidden' and refusal['outcome'] == 'denied' and refusal['actorId'] == member
            and access['tenantId'] is None and access['source'] == 'access',
            'Rejected authenticated requests leave separate security events')
    sql("""ALTER TABLE identity.access_audit ADD CONSTRAINT test_denial_failure
           CHECK (action <> 'access.forbidden') NOT VALID""")
    try:
        call('b', '/access', collection='audit', expected=503)
        require(call('a', '/access', collection='audit')['items'] == access['items'],
                'A failed denial record never returns protected data or reports a success')
    finally:
        sql('ALTER TABLE identity.access_audit DROP CONSTRAINT test_denial_failure')
    fields = {'actorId', 'targetId', 'companyId', 'action', 'occurredAt', 'outcome', 'revision', 'rights'}
    accounts = call('a', '/accounts', collection='audit')['items']
    network = call('a', '/network', collection='audit')['items']
    require(accounts and len(network) == 3 and all(set(e) == fields and e['rights'] is None
            for e in accounts + network + access['items']) and '127.0.0.' not in json.dumps(network)
            and all(e['action'] == 'network.updated' for e in network),
            'Platform projections omit raw rules, logins, credential identifiers and payloads')

    def access_count():
        return int(sql('SELECT count(*) FROM identity.access_audit').stdout.strip())
    count = access_count()
    items = list(access['items'])
    while access['next'] and len(items) <= count:
        access = call('a', '/access?cursor=' + access['next'], collection='audit')
        items.extend(access['items'])
    require(len(items) == count > 25 and any(e['action'] == 'network.denied' for e in items)
            and any(e['action'] == 'token.denied' for e in items) and any(e['action'] == 'session.created' for e in items),
            'Security event pages include successful sessions and network and token refusals')
    for revision in range(3, 29):
        call('a', base, method='PUT', body={'name': f'Prüfbetrieb {revision}', 'revision': revision})
    first = call('a', changes)
    cursor = first['next']
    call('a', base, method='PUT', body={'name': 'Neu', 'revision': 29})
    last = call('a', changes + '?cursor=' + cursor)
    joined = first['items'] + last['items']
    require(len(first['items']) == 25 and last['next'] is None
            and [e['revision'] for e in joined] == list(range(29, 0, -1))
            and joined[-3]['actorId'] == member and joined[-3]['action'] == 'tenant.renamed'
            and joined[-2]['targetId'] == member and joined[-1]['action'] == 'tenant.created',
            'Tenant history keeps its position across new commits and identifies delegated edits')
    peer = call('a', method='POST', expected=201, body={'requestId': str(uuid4()), 'name': 'Weiterer Betrieb'})
    peer_history = '/' + peer['id'] + '/audit/changes'
    call('a', peer_history + '?cursor=' + cursor, expected=400)
    call('b', changes + '?cursor=' + cursor, expected=400)
    call('a', permissions + '?cursor=' + cursor, expected=400)
    call('a', changes + '?cursor=invalid', expected=400)
    require(len(call('a', peer_history)['items']) == 1 and call('a', changes)['items'][0]['revision'] == 30,
            'Audit cursors are bound to actor, source and tenant, and refresh shows new entries')

    runtime = 'craftos_host_runtime'
    for schema in ('identity', 'tenancy'):
        view = schema + '.audit_timeline'
        require(sql('SELECT count(*) FROM ' + view, runtime).stdout.strip() == '0',
                'No implicit audit reader for ' + schema)
        require(sql('DELETE FROM ' + view + ' WHERE FALSE', runtime, allow_error=True).returncode != 0,
                'Runtime cannot modify ' + view)
    for table in ('tenancy.audit', 'identity.account_audit', 'identity.access_audit',
                  'identity.permission_audit', 'identity.network_audit'):
        require(all(sql(statement + table + " WHERE FALSE", runtime, allow_error=True).returncode != 0
                    for statement in ('SELECT * FROM ', 'DELETE FROM ')), 'Raw audit remains write-only for ' + table)

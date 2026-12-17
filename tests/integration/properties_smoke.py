"""The property tree, role history and two consumers use a single CRM identity."""
from concurrent.futures import ThreadPoolExecutor
from uuid import uuid4

from tenancy_smoke import client


def verify_properties(base, accounts, sql, require):
    call = client(base, accounts)

    def tenant(user):
        return '/' + call(user, method='POST', expected=201,
                          body={'requestId': str(uuid4()), 'name': 'Immobilienverwaltung'})['id']

    def customer(user, root, number):
        return call(user, root + '/crm/customers', method='POST', expected=201, body={
            'requestId': str(uuid4()), 'customer': {'number': number, 'kind': 'private', 'name': 'Partei ' + number}
        })['customer']['id']

    root, other = tenant('a'), tenant('b')
    main, owner, first, second, manager = (customer('a', root, key) for key in ('A1', 'A2', 'A3', 'A4', 'A5'))
    stranger = customer('b', other, 'A1')
    by_customer = root + '/crm/customers/' + main + '/properties'
    create = {'number': 'obj-001', 'name': 'Am Hang 12'}
    item = call('a', by_customer, method='POST', body=create)
    property_id = item['property']['id']
    path = root + '/crm/properties/' + property_id
    foreign = call('b', other + '/crm/customers/' + stranger + '/properties', method='POST', body=create)['property']['id']
    call('a', by_customer, method='POST', body=create, expected=409)
    require(call('a', path) == item and item['property']['number'] == 'OBJ-001'
            and call('a', by_customer)['items'] == [item['property']], 'A central property belongs to the selected customer')
    call('a', root + '/crm/properties/' + foreign, expected=404)
    call('a', root + '/crm/customers/' + stranger + '/properties', expected=404)

    def add(parent, kind, name, revision, status=200):
        return call('a', path + '/nodes', method='POST', expected=status, body={
            'parentId': parent, 'kind': kind, 'name': name, 'revision': revision})

    add(None, 'room', 'Bad', 1, 400)
    building = add(None, 'building', 'Haupthaus', 1)['nodes'][0]['id']
    add(None, 'building', ' Haupthaus ', 2, 409)
    add(building, 'room', 'Bad', 2, 400)
    add(str(uuid4()), 'floor', 'EG', 2, 404)
    floors = add(building, 'floor', 'EG', 2)['nodes']
    floor = next(row['id'] for row in floors if row['kind'] == 'floor')
    rooms = add(floor, 'room', 'Bad', 3)['nodes']
    room = next(row['id'] for row in rooms if row['kind'] == 'room')
    nodes = path + '/nodes/'
    call('a', nodes + floor + '?revision=4', method='DELETE', expected=409)
    changed = call('a', nodes + room, method='PUT', body={'name': 'Gästebad', 'revision': 4})
    require({n['name']: n['parentId'] for n in changed['nodes']} == {'Haupthaus': None, 'EG': building, 'Gästebad': floor},
            'A room is linked to exactly one floor and building')
    extra = add(floor, 'room', 'Nebenraum', 5)
    extra_id = next(n['id'] for n in extra['nodes'] if n['name'] == 'Nebenraum')
    call('a', nodes + extra_id + '?revision=6', method='DELETE')

    def change(revision, role, customer_id, since='2025-01-01', expected=200, account='a'):
        return call(account, path + '/relations', method='PUT', expected=expected,
                    body={'revision': revision, 'role': role, 'customerId': customer_id, 'since': since})

    for i, (role, party) in enumerate([('owner', owner), ('tenant', first), ('manager', manager)]):
        change(7 + i, role, party)
    before = call('a', path)
    require({r['role']: r['customerId'] for r in before['relations']} ==
            {'owner': owner, 'tenant': first, 'manager': manager}, 'Property roles are separate from commercial defaults')
    change(10, 'tenant', stranger, '2025-03-01', 404)
    change(10, 'tenant', second, '2024-12-01', 409)
    change(10, 'owner', owner, '2025-03-01', 409)
    change(10, 'bad', manager, '2025-03-01', 400)
    require(call('a', path) == before, 'Foreign parties, unknown roles and overlapping replacements preserve history')
    changed = change(10, 'tenant', second, '2025-03-01')
    history = {r['customerId']: (r['since'], r.get('until')) for r in changed['relations'] if r['role'] == 'tenant'}
    require(history == {first: ('2025-01-01', '2025-03-01'), second: ('2025-03-01', None)},
            'Tenant change ends one period exactly when its successor starts')
    with ThreadPoolExecutor(max_workers=2) as pool:
        require(sorted(pool.map(lambda party: change(11, 'tenant', party, '2025-05-01', None), [first, owner])) == [200, 409],
                'Concurrent role changes commit one successor')
    require(len([r for r in call('a', path)['relations'] if r['role'] == 'tenant' and not r.get('until')]) == 1,
            'Exactly one tenant term is open after competing writes')
    end = change(12, 'tenant', None, '2025-08-01')
    require(all(r.get('until') for r in end['relations'] if r['role'] == 'tenant'),
            'Closing a role retains all prior terms')
    change(13, 'tenant', second, '2025-07-01', 409)
    change(13, 'tenant', second, '2025-10-01')
    uid = call('b')['userId']
    call('a', root + '/members/' + uid + '?revision=1', method='PUT')
    member = call('a', root + '/permissions')['members'][0]
    read, details = 'crm.properties.read', 'crm.relations.read'

    def grant(revision, *grants):
        call('a', root + '/permissions/members/' + uid, method='PUT',
             body={'membershipId': member['membershipId'], 'revision': revision, 'roleIds': [], 'deny': [],
                   'allow': ['crm.customers.read', *grants]})

    grant(0)
    call('b', path, expected=403)
    grant(1, read)
    limited = call('b', path)
    require('relations' not in limited and first not in str(limited) and len(limited['nodes']) == 3,
            'Property visibility never implies relation visibility')
    change(14, 'manager', second, '2025-11-01', 403, 'b')
    grant(2, read, details)
    require(len(call('b', path)['relations']) == 6, 'Relation readers see the dated history after a new check')
    change(14, 'manager', second, '2025-11-01', 403, 'b')
    contexts = ('sales/quotation-subject', 'field-service/visit-site')
    pair = {'customerId': main, 'propertyId': property_id}

    def preview(user, context, body=pair, expected=200):
        return call(user, root + '/' + context, method='POST', body=body, expected=expected)

    for context in contexts:
        for bad in [pair | {'propertyId': foreign}, pair | {'propertyId': str(uuid4())}, pair | {'customerId': owner}]:
            preview('a', context, bad, 404)
        view = preview('b', context)
        require(view['reference']['customerId'] == main and view['reference']['propertyId'] == property_id
                and view['reference']['propertyName'] == create['name'] and 'relations' not in str(view),
                'Central CRM reference without role data in ' + context)
    call('a', path, method='PUT', body={'name': 'Am Hang 14', 'revision': 14})
    grant(3)
    for context in contexts:
        preview('b', context, expected=403)
        require(preview('a', context)['reference']['propertyName'] == 'Am Hang 14',
                'A central correction is reflected immediately in ' + context)
    call('a', path + '/archive', method='PUT', body={'revision': 15, 'archived': True})
    for context in contexts:
        preview('a', context, expected=409)
    add(None, 'building', 'Anbau', 16, 409)
    require(not call('a', by_customer)['items'] and call('a', by_customer + '?archived=true')['items'][0]['id'] == property_id,
            'Archived property remains available only through the archive filter')
    call('a', path + '/archive', method='PUT', body={'revision': 16, 'archived': False})
    require(sql(f"SELECT count(*) FROM crm.change_log WHERE subject_id='{property_id}'").stdout.strip() == '17',
            'Property history includes exactly the committed revisions')
    for table in ('property', 'structure_node', 'property_assignment'):
        require(sql('SELECT count(*) FROM crm.' + table, 'craftos_host_runtime').stdout.strip() == '0',
                'No implicit scope in crm.' + table)

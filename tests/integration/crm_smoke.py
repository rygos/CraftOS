"""Exercise customer and shared contact rights on the running PostgreSQL-backed API."""
from concurrent.futures import ThreadPoolExecutor
from uuid import uuid4

from tenancy_smoke import client


def verify_customers(base, accounts, sql, require):
    call = client(base, accounts)

    def tenant(account):
        created = call(account, method='POST', expected=201, body={'requestId': str(uuid4()), 'name': 'Kundentest'})
        return '/' + created['id']

    root, other = tenant('a'), tenant('b')
    customers, contacts = root + '/crm/customers', root + '/crm/contacts'
    person = {'name': '  Frau Sommer ', 'email': 'sommer@example.test'}
    data = {'number': ' kd-100 ', 'kind': 'business', 'name': '  Weitblick GmbH  ',
            'contacts': [person, {'name': 'Herr Winter', 'phone': '+49 (0) 30 123-45'}]}
    request = {'requestId': str(uuid4()), 'customer': data}
    created = call('a', customers, method='POST', body=request, expected=201)
    item = customers + '/' + created['customer']['id']
    require(call('a', item) == created and created['customer']['number'] == 'KD-100'
            and created['customer']['name'] == 'Weitblick GmbH'
            and [c['name'] for c in created['contacts']] == ['Frau Sommer', 'Herr Winter'],
            'A business account reloads with both normalized contacts')
    require(call('a', customers, method='POST', body=request, expected=201) == created,
            'Retrying the same create request does not duplicate contacts or customers')
    call('a', customers, method='POST', body=request | {'customer': data | {'name': 'Anders'}}, expected=409)
    call('a', customers, method='POST', body=request | {'requestId': str(uuid4())}, expected=409)
    foreign = call('b', other + '/crm/customers', method='POST', body=request, expected=201)
    stranger = foreign['contacts'][0]['id']
    call('a', customers + '/' + foreign['customer']['id'], expected=404)
    call('b', item, expected=404)
    call('a', contacts + '/' + stranger, method='PUT', body=person | {'revision': 1}, expected=404)
    linked = created['contacts'][0]['id']
    retained = [{'id': linked}]
    for changes, status in [({'contacts': [person, {'id': stranger}]}, 404),
                            ({'contacts': retained * 2}, 400), ({'contacts': [None]}, 400),
                            ({'contacts': [person | {'id': linked}]}, 400), ({'contacts': [person] * 33}, 400),
                            ({'contacts': [person | {'email': 'kein Postfach'}]}, 400),
                            ({'contacts': [person | {'phone': 'abc'}]}, 400), ({'kind': 'foreign'}, 400),
                            ({'name': '  '}, 400), ({'number': 'KD?falsch'}, 400)]:
        call('a', item, method='PUT', body={'revision': 1, 'customer': data | changes}, expected=status)
    require(call('a', item) == created and len(call('a', contacts + '/search', method='POST', body={})['items']) == 2,
            'Foreign, ambiguous and malformed links roll back the entire change')
    for kind, number in [('private', 'P-2'), ('prospect', 'I-3')]:
        copy = data | {'number': number, 'kind': kind, 'contacts': retained, 'name': 'Sommer'}
        call('a', customers, method='POST', body={'requestId': str(uuid4()), 'customer': copy}, expected=201)
        results = call('a', customers + '/search', method='POST', body={'kind': kind, 'term': 'sOmMeR'})
        require(len(results['items']) == 1 and results['items'][0]['number'] == number,
                'Customer search distinguishes ' + kind)
    shared = customers + '/' + results['items'][0]['id']
    new_name = {'name': 'Frau Herbst', 'email': 'herbst@example.test', 'revision': 1}
    revised = call('a', contacts + '/' + linked, method='PUT', body=new_name)
    call('a', contacts + '/' + linked, method='PUT', body=new_name, expected=409)
    require(revised['revision'] == 2 and call('a', shared)['contacts'] == [revised]
            and call('a', item)['contacts'][0] == revised,
            'A revised shared contact is current on every linked customer')
    call('a', shared, method='PUT', body={'revision': 1, 'customer': copy | {'contacts': []}})
    require(not call('a', shared)['contacts'] and call('a', item)['contacts'][0] == revised,
            'Detaching a shared contact preserves its other links')
    peer = call('b')['userId']
    call('a', root + '/members/' + peer + '?revision=1', method='PUT')
    matrix = root + '/permissions'
    member = call('a', matrix)['members'][0]
    call('b', item, expected=403)

    def assign(revision, *rights):
        call('a', matrix + '/members/' + peer, method='PUT',
             body={'membershipId': member['membershipId'], 'revision': revision, 'roleIds': [], 'allow': list(rights), 'deny': []})

    read, edit = 'crm.customers.read', 'crm.customers.edit'
    assign(0, read)
    limited = call('b', item)
    require('contacts' not in limited
            and not any(value for key, value in limited['rights'].items() if key not in ('properties', 'activity'))
            and not any(limited['rights']['activity'].values())
            and not any(limited['rights']['properties'].values()),
            'Customer-only readers receive neither contact data nor link counts')
    call('b', contacts + '/search', method='POST', body={}, expected=403)
    call('b', customers, method='POST', body=request, expected=403)
    call('b', item + '/archive', method='PUT', body={'revision': 1, 'archived': True}, expected=403)
    assign(1, read, edit)
    plain = data | {'contacts': None, 'name': 'Weitblick KG'}
    call('b', item, method='PUT', body={'revision': 1, 'customer': plain | {'contacts': []}}, expected=403)
    call('b', item, method='PUT', body={'revision': 1, 'customer': plain})
    assign(2, read, edit, 'crm.contacts.read')
    require(len(call('b', item)['contacts']) == 2, 'Customer-only edits preserve links hidden from the editor')
    call('b', contacts + '/' + linked, method='PUT', body=new_name | {'revision': 2}, expected=403)
    assign(3, read, edit, 'crm.contacts.read', 'crm.contacts.edit')
    require(call('b', contacts + '/search', method='POST', body={'term': 'herbst@'})['items'] == [revised],
            'Authorized contact lookup searches normalized email')
    call('a', root + '/members/' + peer + '?revision=2', method='DELETE')
    call('b', item, expected=404)

    def update(name):
        return call('a', item, method='PUT', body={'revision': 2, 'customer': plain | {'name': name}}, expected=None)

    with ThreadPoolExecutor(max_workers=2) as pool:
        require(sorted(pool.map(update, ['West', 'Nord'])) == [200, 409], 'A customer revision can be committed once')
    call('a', item + '/archive', method='PUT', body={'revision': 3, 'archived': True})
    call('a', item, method='PUT', body={'revision': 4, 'customer': plain}, expected=409)
    require(not call('a', customers + '/search', method='POST', body={'term': 'kd-1'})['items']
            and len(call('a', customers + '/search', method='POST', body={'archived': True})['items']) == 1,
            'Archived customers leave the active directory without losing contact links')
    require(sum(row['count'] for row in call('a', customers + '/summary')) == 2,
            'The customer chart excludes archived records')
    call('a', item + '/archive', method='PUT', body={'revision': 4, 'archived': False})
    for i in range(24):
        call('a', customers, method='POST', body={'requestId': str(uuid4()), 'customer': plain | {'number': 'K-' + str(i)}},
             expected=201)
    first = call('a', customers + '/search', method='POST', body={})
    last = call('a', customers + '/search', method='POST', body={'after': first['next']})
    require(len(first['items']) == 25 and last['next'] is None
            and len({c['id'] for c in first['items'] + last['items']}) == 27, 'Stable customer cursor crosses page boundary')
    summary = call('a', customers + '/summary')
    require(sum(row['count'] for row in summary) == 27 and all(set(row) == {'kind', 'count'} for row in summary),
            'Kind counts cover the full active directory without customer details')
    require(sql(f"SELECT count(*) FROM crm.change_log WHERE subject_id='{created['customer']['id']}'"
                ).stdout.strip() == '5', 'Only committed customer revisions reach the CRM audit trail')
    runtime = 'craftos_host_runtime'
    for table in ('customer', 'contact', 'customer_contact'):
        require(sql('SELECT count(*) FROM crm.' + table, runtime).stdout.strip() == '0',
                'No implicit tenant scope in CRM ' + table)
    scoped = sql(f"""BEGIN; SET LOCAL craftos.tenant_id='{root[1:]}'; SET LOCAL craftos.actor_id='{peer}';
        SET LOCAL craftos.membership_id='{member['membershipId']}'; SET LOCAL craftos.crm_customers='read';
        SELECT count(*) FROM crm.customer; SELECT count(*) FROM crm.contact; SELECT count(*) FROM crm.customer_contact;
        ROLLBACK;""", runtime)
    require([line for line in scoped.stdout.splitlines() if line.isdigit()] == ['27', '0', '0'],
            'A customer-only database context sees one tenant and no contact rows')
    return root[1:]

"""Customer-specific address purposes and independent commercial parties."""
from uuid import uuid4

from tenancy_smoke import client


def verify_addresses(base, accounts, sql, require):
    call = client(base, accounts)

    def tenant(user):
        return '/' + call(user, method='POST', expected=201,
                          body={'requestId': str(uuid4()), 'name': 'Hausverwaltung'})['id']

    def customer(user, root, number):
        return call(user, root + '/crm/customers', method='POST', expected=201, body={
            'requestId': str(uuid4()), 'customer': {'number': number, 'kind': 'business', 'name': 'Partner ' + number}
        })['customer']['id']

    root, other = tenant('a'), tenant('b')
    main, client_id, owner, recipient = (customer('a', root, key) for key in ('A1', 'A2', 'A3', 'A4'))
    outsider = customer('b', other, 'A1')
    customers = root + '/crm/customers/'
    path = customers + main + '/addresses'
    foreign = other + '/crm/customers/' + outsider + '/addresses'
    book = call('a', path)
    require(book['canEdit'] and book['revision'] == 1 and not book['addresses'] and not book['parties'],
            'A new customer has no implicit recipients or addresses')
    body = {'kind': 'billing', 'street': 'Parkweg 1', 'city': ' Bremen ', 'postalCode': '01234', 'country': 'de'}

    def add(user, endpoint, revision, address, expected=200):
        return call(user, endpoint, method='POST', body={'revision': revision, 'address': address}, expected=expected)

    other_id = add('b', foreign, 1, body)['addresses'][0]['id']
    call('b', foreign + '/selection', method='PUT', body={'revision': 2,
         'addresses': [{'kind': 'billing', 'addressId': other_id}], 'parties': [{'role': 'principal', 'partyId': outsider}]})
    peer_id = add('a', customers + owner + '/addresses', 1, body)['addresses'][0]['id']
    for changes in [{'kind': 'home'}, {'street': ' '}, {'postalCode': 'A\n1'}, {'country': 'DEU'}, {'city': None}]:
        add('a', path, 1, body | changes, 400)
    purposes = ['billing', 'delivery', 'property', 'site']
    for i, kind in enumerate(purposes):
        book = add('a', path, i + 1, body | {'kind': kind, 'street': 'Parkweg ' + str(i + 1)})
    add('a', path, 4, body, 409)
    require(all(row['city'] == 'Bremen' and row['country'] == 'DE' and row['postalCode'] == '01234'
                and not row['selected'] for row in book['addresses']) and len(book['addresses']) == 4,
            'Four address types preserve postal code and remain unselected until assigned')
    choices = [{'kind': row['kind'], 'addressId': row['id']} for row in book['addresses']]
    parties = [{'role': role, 'partyId': party} for role, party in
               [('principal', client_id), ('owner', owner), ('recipient', recipient)]]
    proposal = {'revision': 5, 'addresses': choices, 'parties': parties}

    def choose(value, expected=200, account='a'):
        return call(account, path + '/selection', method='PUT', body=value, expected=expected)

    for wrong in [other_id, peer_id, str(uuid4())]:
        choose(proposal | {'addresses': [{'kind': 'billing', 'addressId': wrong}]}, 404)
        call('a', path + '/' + wrong, method='PUT', body={'revision': 5, 'address': body}, expected=404)
    choose(proposal | {'addresses': [choices[0] | {'kind': 'site'}]}, 404)
    for invalid in [{'addresses': [choices[0], choices[0]]}, {'addresses': [None]}, {'parties': None},
                    {'parties': [parties[0]] * 2}, {'parties': [parties[0] | {'role': 'admin'}]}]:
        choose(proposal | invalid, 400)
    choose(proposal | {'parties': [*parties[:2], {'role': 'recipient', 'partyId': outsider}]}, 404)
    require(call('a', path) == book, 'An invalid address or party aborts all selections and their revision')
    book = choose(proposal)
    choose(proposal, 409)
    require(book == call('a', path) and {row['kind']: row['street'] for row in book['addresses'] if row['selected']}
            == {kind: 'Parkweg ' + str(i + 1) for i, kind in enumerate(purposes)},
            'Each selected purpose resolves to its own address on reload')
    require({row['role']: row['partyId'] for row in book['parties']} == {p['role']: p['partyId'] for p in parties},
            'Principal, property owner and invoice recipient persist as three distinct parties')
    invoice = next(row for row in book['addresses'] if row['kind'] == 'billing')
    edit = path + '/' + invoice['id']
    call('a', edit, method='PUT', body={'revision': 6, 'address': body | {'kind': 'site'}}, expected=400)
    updated = call('a', edit, method='PUT', body={'revision': 6, 'address': body | {'city': 'Kiel'}})
    require(any(r['id'] == invoice['id'] and r['selected'] and r['city'] == 'Kiel' and r['revision'] == 2
                for r in updated['addresses']), 'Editing an address preserves the typed selection')
    spare = add('a', path, 7, body | {'street': 'Nebenweg 3'})
    alternate = next(r for r in spare['addresses'] if r['street'] == 'Nebenweg 3')
    replacement = [c if c['kind'] != 'billing' else c | {'addressId': alternate['id']} for c in choices]
    switched = choose(proposal | {'revision': 8, 'addresses': replacement})
    require({r['street'] for r in switched['addresses'] if r['selected'] and r['kind'] == 'billing'} == {'Nebenweg 3'},
            'An alternative billing address replaces just its own purpose')
    inactive = customer('a', root, 'A5')
    call('a', customers + inactive + '/archive', method='PUT', body={'revision': 1, 'archived': True})
    choose(proposal | {'revision': 9, 'parties': [{'role': 'recipient', 'partyId': inactive}]}, 404)
    call('b', path, expected=404)
    uid = call('b')['userId']
    call('a', root + '/members/' + uid + '?revision=1', method='PUT')
    member = call('a', root + '/permissions')['members'][0]
    for version, grants in enumerate([[], ['crm.addresses.read'], ['crm.addresses.read', 'crm.addresses.edit']]):
        call('a', root + '/permissions/members/' + uid, method='PUT',
             body={'membershipId': member['membershipId'], 'revision': version, 'roleIds': [], 'deny': [],
                   'allow': ['crm.customers.read', 'crm.customers.edit', *grants]})
        if not version:
            call('b', path, expected=403)
        if version < 2:
            choose(proposal | {'revision': 9}, 403, 'b')
        if version == 1:
            require(not call('b', path)['canEdit'], 'Address readers cannot change commercial parties')
    cleared = choose({'revision': 9, 'parties': [], 'addresses': []}, account='b')
    require(not cleared['parties'] and len(cleared['addresses']) == 5 and not any(
        row['selected'] for row in cleared['addresses']), 'Clearing destinations retains all addresses')
    call('a', customers + main + '/archive', method='PUT', body={'revision': 10, 'archived': True})
    add('a', path, 11, body, 409)
    require(not call('a', path)['canEdit'], 'Archived profiles retain a read-only address book')
    runtime = 'craftos_host_runtime'
    scoped = sql(f"""BEGIN; SET LOCAL craftos.tenant_id='{root[1:]}'; SET LOCAL craftos.actor_id='{uid}';
        SET LOCAL craftos.membership_id='{member['membershipId']}'; SET LOCAL craftos.crm_customers='read';
        SET LOCAL craftos.crm_addresses='read'; SELECT count(*) FROM crm.address;
        SET LOCAL craftos.crm_customer_id='{main}'; SELECT count(*) FROM crm.address;
        SET LOCAL craftos.crm_customer_id='{owner}'; SELECT count(*) FROM crm.address; ROLLBACK;""", runtime)
    require([line for line in scoped.stdout.splitlines() if line.isdigit()] == ['0', '5', '1'],
            'CRM address isolation requires the exact customer as well as a tenant')
    require(sql(f"SELECT count(*) FROM crm.change_log WHERE subject_id='{main}'").stdout.strip() == '11',
            'Only committed address book changes increment customer history')

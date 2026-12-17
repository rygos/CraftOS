"""Exercise company record and field rights through writes, projections, search and export."""
from uuid import uuid4


def verify_fields(call, sql, require):
    first = call('a', method='POST', expected=201, body={'requestId': str(uuid4()), 'name': 'Westverbund'})
    foreign = call('b', method='POST', expected=201, body={'requestId': str(uuid4()), 'name': 'Ostverbund'})
    user = foreign['members'][0]
    root = '/' + first['id']
    base = root + '/organization'
    other = '/' + foreign['id'] + '/organization'
    call('a', root + '/members/' + user + '?revision=1', method='PUT')
    state = call('a', base + '/companies', method='POST',
                 body={'name': 'Wartung West', 'legalForm': 'Partnerform', 'seat': 'Feldstadt', 'revision': 2})
    company = state['selected']['id']
    address = base + '/companies/' + company
    fields = address + '/members/' + user + '/fields'
    hidden = call('a', base + '/companies', method='POST',
                  body={'name': 'Anderer Betrieb', 'legalForm': 'GmbH', 'seat': 'Münster', 'revision': 3})['selected']
    share = {'legalForm': 'hidden', 'seat': 'edit', 'revision': 4}
    call('b', fields, method='PUT', body=share, expected=403)
    call('a', fields, method='PUT', body=share | {'seat': 'invalid'}, expected=400)
    call('a', fields, method='PUT', body=share | {'legalForm': None}, expected=400)
    call('a', fields, method='PUT', body=share)
    view = call('b', address)
    require(view['revision'] == 5 and 'legalForm' not in view['selected'] and view['selected']['seat'] == 'Feldstadt'
            and view['selected']['editableFields'] == ['seat'] and not view['selected']['access']
            and [c['id'] for c in view['companies']] == [company],
            'Initial restricted grant exposes only the intended company and field')
    unseen = base + '/companies/' + hidden['id']
    call('b', unseen, expected=404)
    call('b', unseen + '/export', expected=404)
    call('b', other + '/companies/' + company + '/export', expected=404)
    update = {'revision': 5, 'value': 'Neustadt'}
    call('b', unseen + '/fields/seat', method='PUT', body=update, expected=404)
    call('b', address + '/fields/legalForm', method='PUT', body=update, expected=403)
    call('b', address + '/fields/seat', method='PUT', body=update | {'legalForm': 'KG'}, expected=400)
    call('b', address, method='PUT', body={'name': 'Neu', 'legalForm': 'KG', 'seat': 'Bonn', 'revision': 5}, expected=403)
    changed = call('b', address + '/fields/seat', method='PUT', body=update)
    call('b', address + '/fields/seat', method='PUT', body=update, expected=409)
    require(changed['revision'] == 6 and changed['selected']['seat'] == 'Neustadt'
            and 'legalForm' not in changed['selected'] and call('a', address)['selected']['legalForm'] == 'Partnerform',
            'Single-field update leaves hidden data unchanged and absent in the reply')

    def search(account, query, **extra):
        return call(account, base + '/search', method='POST', body={'query': query, **extra})['items']

    row = {'id': company, 'name': 'Wartung West', 'seat': 'Neustadt'}
    require(search('b', 'NeUsTaDt') == [row] and search('b', 'Wartung') == [row] and
            not search('b', 'Partnerform') and not search('b', 'Anderer Betrieb') and not search('b', 'Münster')
            and search('a', 'Partnerform') == [row | {'legalForm': 'Partnerform'}],
            'Only visible records and fields can influence matching and search results')
    require(search('b', '', after=company) == [], 'Search cursor advances over the visible directory')
    require(call('b', address + '/export') == row, 'Export contains exactly the current visible fields')
    call('a', fields, method='PUT', body={'revision': 6, 'legalForm': 'edit', 'seat': 'hidden'})
    call('b', address + '/fields/seat', method='PUT', body=update | {'revision': 7}, expected=403)
    call('b', address + '/fields/legalForm', method='PUT', body={'revision': 7, 'value': 'GmbH'})
    current = {'id': company, 'name': 'Wartung West', 'legalForm': 'GmbH'}
    require(call('b', address + '/export') == current and search('b', 'GmbH') == [current] and not search('b', 'Neustadt'),
            'Changes to field rights immediately affect search, single-field writes and export')
    call('a', fields, method='PUT', body={'revision': 8, 'legalForm': 'read', 'seat': 'read'})
    call('b', address + '/fields/legalForm', method='PUT', body={'revision': 9, 'value': 'KG'}, expected=403)
    call('a', address + '/members/' + user, method='DELETE', body={'revision': 9})
    call('b', address + '/export', expected=404)
    require(search('b', '') == [] and call('a', address)['selected']['seat'] == 'Neustadt',
            'Withdrawal drops search and export visibility without changing the saved record')
    require(sql(f"SELECT count(*) FROM tenancy.audit WHERE tenant_id='{first['id']}' AND company_id='{company}' "
                "AND action IN ('company.fields.assigned','company.seat.updated','company.legal_form.updated')").stdout.strip() == '5',
            'Each successful field grant and update is audited in its company')
    scope = f"BEGIN; SET LOCAL craftos.tenant_id = '{first['id']}'; SET LOCAL craftos.company_id = '{company}'; "
    require(sql(scope + "UPDATE tenancy.company_access SET seat_access = 'edit'; ROLLBACK", 'craftos_host_runtime')
            .stdout.splitlines()[-2] == 'UPDATE 0', 'Field grants cannot be updated without the owner context')
    revision = 10
    expected = {company, hidden['id']}
    for index in range(24):
        created = call('a', base + '/companies', method='POST', body={
            'name': f'Standort {index}', 'legalForm': 'KG', 'seat': 'Lübeck', 'revision': revision})
        expected.add(created['selected']['id'])
        revision += 1
    page = call('a', base + '/search', method='POST', body={'query': ''})
    more = call('a', base + '/search', method='POST', body={'query': '', 'after': page['next']})
    require(len(page['items']) == 25 and page['next'] == page['items'][-1]['id'] and
            len(more['items']) == 1 and more['next'] is None and
            {item['id'] for item in page['items'] + more['items']} == expected and
            call('b', base + '/search', method='POST', body={'query': ''}) == {'items': [], 'next': None},
            'A second page is stable and exists only for a caller with enough visible companies')

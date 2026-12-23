"""Online selection across two projects and customers, using the mobile_orders_smoke lab."""
from uuid import uuid4


def verify_mobile_index(shop, user, person, mobile, read, send, command, require):
    owner = shop.call('a')['userId']
    customers = shop.root + '/crm/customers'
    customer = shop.post(customers, {'requestId': str(uuid4()), 'customer': {
        'number': 'K-294B', 'kind': 'business', 'name': 'Werkstatt B'}}, 201)['customer']['id']
    home = shop.root + '/projects/customers/' + customer
    project = shop.post(home + '/projects', {'companyId': shop.company, 'number': 'P-294B', 'name': 'B'})['id']
    file = home + '/projects/' + project + '/file'
    state = shop.call('a', file)

    def change(**values):
        nonlocal state
        state = shop.post(file, {'revision': state['revision']} | values)

    site = shop.post(customers + '/' + customer + '/properties',
                     {'number': '04', 'name': 'Halle B'})['property']['id']
    order = shop.post(home + '/orders', {'companyId': shop.company, 'number': 'B-01', 'title': 'Montage B'})
    change(phase={'title': 'B'})
    change(order={'orderId': order['id'], 'responsibleId': owner})
    change(site={'propertyId': site, 'readers': []})
    change(package={'title': 'B', 'trade': 'Bau', 'orderId': order['id'], 'siteId': site,
                    'responsibleId': owner, 'start': '2031-01-01', 'end': '2031-04-30', 'done': False})
    package = state['packages'][0]['id']
    change(task={'kind': 'task', 'title': 'Montage B', 'phaseId': state['schedule']['phases'][0]['id'],
                 'packageId': package, 'responsibleId': user, 'earliest': '2031-02-01', 'days': 1,
                 'predecessors': [], 'steps': [], 'done': False})
    refs = {'taskId': state['schedule']['items'][0]['task']['id'], 'packageId': package,
            'orderId': order['id'], 'siteId': site}
    original = read(url=mobile)
    require([i['orderNumber'] for i in original['items']] == ['A-02'], 'Only the newly linked first project')
    for i in range(27):
        slot = shop.window('2031-02-04', f'{8+i//4:02d}:{(i%4)*15:02d}', 15)
        row = shop.reserve(shop.work(person), slot)
        grant = command(row, refs)
        grant['link'].update(customerId=customer, projectId=project, projectRevision=state['revision'])
        send(row, grant)

    first = read(url=mobile)
    require(len(first['items']) == 25 and first['next'] == first['items'][-1]['assignmentId'],
            'The first page ends at the last visible assignment')
    last = read(url=mobile + '?after=' + first['next'])
    rows = first['items'] + last['items']
    require(len(last['items']) == 3 and last['next'] is None and original['items'][0] in rows and
            [r['assignmentId'] for r in rows] == sorted({r['assignmentId'] for r in rows}) and
            sum(r['orderNumber'] == 'B-01' for r in rows) == 27,
            'All 28 distinct assignments across customers appear once, with no project navigation')
    selected = next(i for i in rows if i['orderNumber'] == 'B-01')
    key = selected['assignmentId']
    detail = mobile + '/' + key
    require(read(url=detail) == {'projectRevision': state['revision'], 'assignment': refs | selected |
                                 {'allocationRevision': 1}}, 'The selected booking resolves only its own project')
    archive = shop.root + '/crm/properties/' + site + '/archive'
    shop.call('a', archive, method='PUT', body={'revision': 1, 'archived': True})
    read(404, url=detail)
    read(404, url=mobile + '?after=' + key)
    require(read(url=mobile) == original, 'Skipping a full batch of archived sites preserves the other customer')
    shop.call('a', archive, method='PUT', body={'revision': 2, 'archived': False})
    require(read(url=mobile) == first, 'The current active site is checked again')
    change(site={'propertyId': site, 'readers': [owner]})
    read(404, url=detail)
    read(404, url=mobile + '?after=' + key)
    require(read(url=mobile) == original, 'A changed project and restricted site cannot supply a cursor or detail')

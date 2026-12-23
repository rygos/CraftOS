"""Synthetic setup over the real HTTP API. The internal read runs over private pipes only."""
import json
import secrets
import select
from uuid import uuid4

from staffing_fixture import Staffing


RIGHTS = ('scheduling.personal.read', 'crm.customers.read', 'crm.properties.read',
          'projects.directory.read', 'projects.orders.read')


def verify(base, accounts, probe, require):
    shop = Staffing(base, accounts, 'Montage · Einzelaufträge')
    call, post = shop.call, shop.post
    owner = call('a')['userId']
    account = call('a', collection='users', method='POST', expected=201,
                   body={'handle': 'montage.' + uuid4().hex[:12], 'displayName': 'Test Montage'})
    shop.peer = account['id']
    code = call('a', '/' + shop.peer + '/activation', collection='users', method='POST')['code']
    phrase = secrets.token_urlsafe(28)
    access = call(None, '/activate', collection='auth', method='POST',
                  body={'code': code, 'password': phrase, 'device': 'Testgerät'})['access']
    revision = call('a', shop.root)['revision']
    call('a', shop.root + '/members/' + shop.peer + f'?revision={revision}', method='PUT')
    grant = shop.organization + '/members/' + shop.peer
    call('a', grant, method='PUT', body={'revision': call('a', shop.organization)['revision']})
    shop.member = next(m['membershipId'] for m in call('a', shop.permissions)['members'] if m['userId'] == shop.peer)
    shop.allow(*RIGHTS)
    crm = shop.root + '/crm/customers'
    customer = post(crm, {'requestId': str(uuid4()), 'customer': {
        'number': 'K-285', 'kind': 'business', 'name': 'Testwerk'}}, 201)['customer']['id']
    prefix = shop.root + '/projects/customers/' + customer
    project = post(prefix + '/projects', {'companyId': shop.company, 'number': 'P-285', 'name': 'Montage'})['id']
    file = prefix + '/projects/' + project + '/file'
    state = call('a', file)

    def change(**values):
        nonlocal state
        state = post(file, {'revision': state['revision']} | values)

    def read(status=200, **values):
        request = {'access': access, 'tenant': shop.root[1:], 'company': shop.company,
                   'customer': customer, 'project': project} | values
        probe.stdin.write(json.dumps(request) + '\n')
        probe.stdin.flush()
        if not select.select([probe.stderr], [], [], 30)[0]:
            raise RuntimeError('Internal read timed out')
        reply = json.loads(probe.stderr.readline())
        if reply['statusCode'] != status or status != 200 and reply['page'] is not None:
            raise RuntimeError(f"Expected {status}, got {reply['statusCode']}")
        return reply['page']

    change(phase={'title': 'Ausbau'})
    phase = state['schedule']['phases'][0]['id']

    def assign(number, assignee):
        site = post(crm + '/' + customer + '/properties', {'number': number, 'name': 'Werk ' + number})['property']['id']
        order = post(prefix + '/orders', {'companyId': shop.company, 'number': 'A-' + number, 'title': 'Auftrag'})
        change(order={'orderId': order['id'], 'responsibleId': owner})
        change(site={'propertyId': site, 'readers': []})
        change(package={'title': 'Paket ' + number, 'trade': 'Bau', 'orderId': order['id'], 'siteId': site,
                        'responsibleId': owner, 'start': '2031-01-01', 'end': '2031-04-30', 'done': False})
        package = next(p['id'] for p in state['packages'] if p['siteId'] == site)
        task = {'kind': 'task', 'title': 'Tätigkeit', 'phaseId': phase, 'packageId': package,
                'responsibleId': assignee, 'earliest': '2031-02-01', 'days': 1,
                'predecessors': [], 'steps': [], 'done': False}
        change(task=task)
        task['id'] = next(t['task']['id'] for t in state['schedule']['items'] if t['task']['packageId'] == package)
        return task, {'taskId': task['id'], 'packageId': package, 'orderId': order['id'],
                      'orderNumber': order['number'], 'siteId': site}

    task, first = assign('01', shop.peer)
    _, second = assign('02', shop.peer)
    _, foreign = assign('03', owner)
    read(403)
    shop.crew()
    shop.post(shop.staff, {'number': 'NH-046', 'details': {'name': 'Test', 'job': 'Montage', 'active': True,
              'membershipId': shop.member, 'changeAccount': True}}, 409)
    require(read() == {'revision': state['revision'], 'items': sorted([first, second], key=lambda x: x['taskId']),
                       'next': None}, 'Exactly two minimal direct assignments with a live session and current revision')
    require(len(call(None, file, access=access)['orders']) == 3,
            'The ordinary project file sees a third order which is absent from the personal projection')
    for missing in RIGHTS:
        shop.allow(*(r for r in RIGHTS if r != missing))
        read(403)
    shop.allow(*RIGHTS)
    read(401, access='')
    read(403, access=(accounts / 'a').read_text().strip())
    other_project = post(prefix + '/projects', {'companyId': shop.company, 'number': 'P-286', 'name': 'Anderes Projekt'})
    read(404, after={'revision': state['revision'], 'taskId': str(uuid4())})
    require(read(project=other_project['id']) == {'revision': None, 'items': [], 'next': None},
            'No assignments from another project of the same customer')
    read(404, project=str(uuid4()))
    read(404, customer=str(uuid4()))
    read(404, after={'revision': state['revision'], 'taskId': foreign['taskId']})
    read(400, project='00000000-0000-0000-0000-000000000000')
    another = post('', {'name': 'Zweiter Mandant', 'requestId': str(uuid4())}, 201)
    read(404, tenant=another['id'])
    revision = call('a', shop.organization)['revision']
    other = post(shop.root + '/organization/companies', {
        'revision': revision, 'name': 'Zweites Werk', 'legalForm': 'KG', 'seat': 'Kiel'})['selected']['id']
    read(403, company=other)
    withdrawn = call('a', grant, method='DELETE', body={'revision': call('a', shop.organization)['revision']})
    read(403)
    call('a', grant, method='PUT', body={'revision': withdrawn['revision']})
    require(len(read()['items']) == 2, 'Session, each read grant, tenant, company and task cursor are checked again')

    def revise(**changes):
        person = shop.lead
        details = {k: person[k] for k in ('name', 'job', 'branchId', 'teamId', 'active')}
        shop.lead = post(shop.staff + '/' + person['id'], {'revision': person['revision'], 'details': details | changes})

    revise(changeAccount=True, membershipId=None)
    read(403)
    revise(changeAccount=True, membershipId=shop.member)
    revise(active=False)
    read(403)
    revise(active=True, branchId=None, teamId=None)
    read(403)
    revise(branchId=shop.branch)
    require(len(read()['items']) == 2, 'Missing, duplicate, inactive or branchless staff cannot grant additional access')
    prior = {'revision': state['revision'], 'taskId': second['taskId']}
    change(site={'propertyId': first['siteId'], 'readers': [owner]})
    read(409, after=prior)
    read(404, after=prior | {'taskId': first['taskId']})
    require(read()['items'] == [second], 'Restricting the site removes the task and invalidates the old revision')
    change(site={'propertyId': first['siteId'], 'readers': [owner, shop.peer]})
    location = shop.root + '/crm/properties/' + second['siteId'] + '/archive'
    call('a', location, method='PUT', body={'revision': 1, 'archived': True})
    require(read()['items'] == [first], 'Archived CRM site disappears independently of the plan revision')
    change(task=task | {'responsibleId': owner})
    require(read() == {'revision': None, 'items': [], 'next': None},
            'Transfer of the last visible task removes the order and its revision')
    change(task=task)
    page = read()
    require(page['items'] == [first] and page['revision'] == state['revision'], 'Reassignment uses the new plan')
    call('a', crm + '/' + customer + '/archive', method='PUT', body={'revision': 1, 'archived': True})
    read(404)
    call('a', crm + '/' + customer + '/archive', method='PUT', body={'revision': 2, 'archived': False})
    require(read() == page, 'An archived customer is outside the assigned plan')
    call('a', '/' + shop.peer, collection='users', method='PUT',
         body={'displayName': account['displayName'], 'enabled': False, 'revision': account['revision']})
    read(401)
    call(None, file, access=access, expected=401)
    require(call('a', file) == state, 'Suspending the synthetic account revokes its session without changing the plan')
    return phrase, code, access

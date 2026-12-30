"""P06-02. Real sessions, a synthetic dispatch team and migrated PostgreSQL."""
from concurrent.futures import ThreadPoolExecutor
import secrets
import time
from uuid import UUID, uuid4

from absence_smoke import absence
from mobile_order_index_smoke import verify_mobile_index
from resource_fixture import ResourceLab
from time_periods_smoke import queued


PROJECT = ('crm.customers.read', 'crm.properties.read', 'projects.directory.read', 'projects.orders.read')
READ = (*PROJECT, 'scheduling.personal.read', 'scheduling.mobile.read')
ASSIGN = (*PROJECT, 'projects.directory.edit', 'scheduling.dispatch.read', 'scheduling.dispatch.edit',
          'scheduling.resources.read', 'scheduling.resources.book', 'scheduling.mobile.assign')
EMPTY = {'projectRevision': None, 'items': [], 'next': None}


def uid():
    return str(uuid4())


def verify_mobile_orders(base, accounts, sql, require, hold_writes):
    shop = ResourceLab(base, accounts, 'Montage · Gebuchte Aufträge')
    call, post = shop.call, shop.post
    sensitive = []
    owner = call('a')['userId']
    members = {}

    def allow(user, rights):
        call('a', shop.permissions + '/members/' + user, method='PUT', body={
            'membershipId': members[user], 'revision': call('a', shop.permissions)['revision'],
            'roleIds': [], 'allow': list(rights), 'deny': []})

    def enroll(number, rights):
        account = call('a', collection='users', method='POST', expected=201,
                       body={'handle': 'mobile.' + uuid4().hex[:12], 'displayName': 'Test ' + number})
        user = account['id']
        code = call('a', '/' + user + '/activation', collection='users', method='POST')['code']
        phrase = secrets.token_urlsafe(28)
        token = call(None, '/activate', collection='auth', method='POST',
                     body={'code': code, 'password': phrase, 'device': 'Testgerät ' + number})['access']
        sensitive.extend([phrase, code, token])
        revision = call('a', shop.root)['revision']
        call('a', shop.root + '/members/' + user + f'?revision={revision}', method='PUT')
        call('a', shop.organization + '/members/' + user, method='PUT',
             body={'revision': call('a', shop.organization)['revision']})
        members[user] = next(m['membershipId'] for m in call('a', shop.permissions)['members'] if m['userId'] == user)
        allow(user, rights)
        employee = shop.add(number, 'Test ' + number, 'Montage', changeAccount=True, membershipId=members[user])
        return user, token, employee

    user, access, person = enroll('ME-1', READ)
    dispatcher, manager, lead = enroll('ME-2', ASSIGN)
    customers = shop.root + '/crm/customers'
    customer = post(customers, {'requestId': uid(), 'customer': {
        'number': 'K-294', 'kind': 'business', 'name': 'Test Mobilbau'}}, 201)['customer']['id']
    prefix = shop.root + '/projects/customers/' + customer
    project = post(prefix + '/projects', {'companyId': shop.company, 'number': 'P-294', 'name': 'Werk'})['id']
    file = prefix + '/projects/' + project + '/file'
    state = call('a', file)

    def change(**values):
        nonlocal state
        state = post(file, {'revision': state['revision']} | values)

    change(phase={'title': 'Montage'})

    def task(number, responsible):
        site = post(customers + '/' + customer + '/properties', {'number': number, 'name': 'Halle ' + number})['property']['id']
        order = post(prefix + '/orders', {'companyId': shop.company, 'number': 'A-' + number, 'title': 'Montage'})
        change(order={'orderId': order['id'], 'responsibleId': owner})
        change(site={'propertyId': site, 'readers': []})
        change(package={'title': 'Werk ' + number, 'trade': 'Bau', 'orderId': order['id'], 'siteId': site,
                        'responsibleId': owner, 'start': '2031-01-01', 'end': '2031-04-30', 'done': False})
        package = next(p['id'] for p in state['packages'] if p['siteId'] == site)
        spec = {'kind': 'task', 'title': 'Montage', 'phaseId': state['schedule']['phases'][0]['id'],
                'packageId': package, 'responsibleId': responsible, 'earliest': '2031-02-01', 'days': 1,
                'predecessors': [], 'steps': [], 'done': False}
        change(task=spec)
        spec['id'] = next(t['task']['id'] for t in state['schedule']['items'] if t['task']['packageId'] == package)
        return spec, {'taskId': spec['id'], 'packageId': package, 'orderId': order['id'], 'siteId': site}

    original, first = task('01', user)
    _, second = task('02', user)
    _, foreign = task('03', dispatcher)
    day = '2031-02-03'
    one = shop.reserve(shop.work(person), shop.window(day, '08:00'))
    two = shop.reserve(shop.work(person), shop.window(day, '09:00'))
    crew = shop.reserve(shop.work(lead, crew=True), shop.window(day, '10:00'))
    mobile = shop.workshop + '/mobile-orders'
    path = mobile + '/customers/' + customer + '/projects/' + project

    def read(status=200, token=access, url=path):
        return call(None, url, access=token, expected=status)

    def command(row, refs, revision=0, team=None, account=user):
        return {'requestId': uid(), 'revision': revision, 'branchId': shop.branch, 'withdraw': False,
                'link': refs | {'allocationRevision': row['revision'], 'teamId': team, 'userId': account,
                                'customerId': customer, 'projectId': project, 'projectRevision': state['revision']}}

    def send(row, body, status=200, token=manager, employee=person['id'], url=mobile):
        return call(None, url + '/appointments/' + row['id'] + '/employees/' + employee, access=token,
                    method='POST', body=body, expected=status)

    def withdraw(revision):
        return {'requestId': uid(), 'revision': revision, 'branchId': shop.branch, 'withdraw': True}

    def numbers():
        return sorted(i['orderNumber'] for i in read()['items'])

    def url_for(row, refs, **changes):
        params = {'allocationRevision': row['revision'], 'customerId': customer, 'projectId': project,
                  'projectRevision': state['revision'], 'taskId': refs['taskId']} | changes
        return (mobile + '/appointments/' + row['id'] + '/dispatch-preview-v1?' +
                '&'.join(f'{key}={value}' for key, value in params.items()))

    def preview(row=one, refs=first, status=200, token=manager, **changes):
        return read(status, token, url_for(row, refs, **changes))

    def candidate(revision, label):
        return {'employeeId': person['id'], 'userId': user, 'headRevision': revision, 'headState': label}

    def team_head(revision, label):
        rows = preview(crew, foreign)['candidates']
        require(len(rows) == 3 and candidate(revision, label) in rows and
                {'employeeId': shop.lead['id'], 'userId': shop.peer, 'headRevision': 0, 'headState': 'none'} in rows and
                {'employeeId': lead['id'], 'userId': dispatcher, 'headRevision': 0, 'headState': 'none'} in rows,
                'Only three currently bound original crew members, including the selected stream head')

    grant = command(one, first)
    read(401, '')
    api_token = call(None, shop.root + '/tokens', access=access, method='POST', body={
        'name': 'Projektübersicht', 'hours': 1})['secret']
    sensitive.append(api_token)
    read(403, api_token)
    send(one, grant, 403, api_token)
    for token, status in [('', 401), (api_token, 403), ((accounts / 'a').read_text().strip(), 403), (access, 403)]:
        preview(status=status, token=token)
    for key in ('projectRevision', 'allocationRevision'):
        preview(status=409, **{key: 999})
        preview(status=400, **{key: 0})
    for key in ('customerId', 'projectId', 'taskId'):
        preview(status=400, **{key: str(UUID(int=0))})
        preview(status=404, **{key: uid()})
    for suffix in ('&branchId=' + shop.branch, '&taskId=' + first['taskId'], '&', '&after=' + uid()):
        read(400, manager, url_for(one, first) + suffix)
    call(None, url_for(one, first), access=manager, body={}, expected=400)
    require(preview() == {'appointmentId': one['id'], 'branchId': shop.branch, 'teamId': None,
                          'customerId': customer, 'projectId': project, 'projectRevision': state['revision'],
                          'allocationRevision': one['revision'], **first, 'candidates': [candidate(0, 'none')]}
            and preview(one, foreign)['candidates'] == [],
            'Exact preview shape and direct responsibility without a release or historical fields')
    read(403, (accounts / 'a').read_text().strip())
    read(403, manager)
    send(one, grant, 403, access)
    send(one, grant, 403, (accounts / 'a').read_text().strip())
    require(read() == EMPTY and len(call(None, file, access=access)['orders']) == 3,
            'No mobile data from existing project access, direct responsibility, calendar titles or bookings alone')
    send(one, grant | {'branchId': shop.other}, 403)
    send(one, grant | {'branchId': uid()}, 403)
    send(one, grant | {'actorId': owner}, 400)
    send(one, grant | {'withdraw': True}, 400)
    send(one, grant | {'link': grant['link'] | {'membershipId': members[user]}}, 400)
    for field in ('taskId', 'packageId', 'orderId', 'siteId', 'userId', 'teamId', 'projectId', 'customerId'):
        send(one, grant | {'link': grant['link'] | {field: uid()}}, 404)
    for field in ('projectRevision', 'allocationRevision'):
        send(one, grant | {'link': grant['link'] | {field: 888}}, 409)
    send(one, command(one, foreign), 404)
    send(crew, command(crew, foreign), 404)
    ordinary = shop.book(shop.plan('A-01', day, '11:00', employeeId=person['id']))[0]
    send(ordinary, command(ordinary, first), 404)
    preview(ordinary, status=404)

    def peer_permissions():
        peer, = (m for m in call('a', shop.permissions)['members']
                 if m['userId'] == shop.peer and m['membershipId'] == shop.member)
        return peer['roleIds'], peer['allow'], peer['deny'], peer['effective']

    # The browser delegation test reuses this membership. Staffing.allow replaces all grants.
    before = peer_permissions()
    require(before == ([], [], [], []), 'Private booking starts with an unprivileged browser member')
    try:
        shop.allow('scheduling.personal.read', 'scheduling.personal.edit')
        private, = shop.book(shop.plan('Privat', day, '14:00', employeeId=shop.lead['id'], private=True), account='b')
        preview(private, status=404)
    finally:
        shop.allow()
        require(peer_permissions() == before, 'Private booking restores all browser member permissions')

    ended = shop.reserve(shop.work(person), shop.window('2025-02-03', '08:00'))
    preview(ended, status=409)
    unbound = shop.reserve(shop.work(person) | {'branchId': None}, shop.window(day, '12:00'))
    send(unbound, command(unbound, first), 404)
    preview(unbound, status=404)
    require(read() == EMPTY, 'Only a matching task, package, order, site, user and branch-bound allocation can grant access')

    with ThreadPoolExecutor(4) as pool:
        replies = list(pool.map(lambda _: send(one, grant), range(4)))
    require(replies == [{'revision': 1, 'withdrawn': False}] * 4,
            'Concurrent retries return the same revision of one explicit assignment')
    send(one, command(one, first, 0), 409)
    require(preview()['candidates'] == [candidate(1, 'current')] and
            preview(one, second)['candidates'] == [candidate(1, 'replacement-required')],
            'Concurrent release invalidates preview revision zero and never reveals the other task')
    with ThreadPoolExecutor(2) as pool:
        competing = list(pool.map(lambda _: send(two, command(two, second), None), range(2)))
    require(sorted(competing) == [200, 409], 'Different requests for one revision cannot both succeed')
    send(one, grant | {'link': grant['link'] | second}, 409)
    page = read()
    permitted = {'assignmentId', 'assignmentRevision', 'allocationRevision', 'taskId', 'packageId',
                 'orderId', 'orderNumber', 'siteId'}
    require(page['projectRevision'] == state['revision'] and page['next'] is None and
            {i['orderId'] for i in page['items']} == {first['orderId'], second['orderId']} and
            numbers() == ['A-01', 'A-02'] and all(set(i) == permitted for i in page['items']),
            'Two minimal personal orders and no foreign, calendar, customer or staff details')
    read(404, url=path + '?after=' + uid())
    require(read(url=path + '?after=' + page['items'][0]['assignmentId'])['items'] == page['items'][1:],
            'The opaque cursor must still belong to a released assignment')
    empty = {'items': [], 'next': None}
    detail = mobile + '/' + page['items'][0]['assignmentId']
    summaries = [{k: r[k] for k in ('assignmentId', 'assignmentRevision', 'orderNumber')} for r in page['items']]
    require(read(url=mobile) == {'items': summaries, 'next': None} and
            read(url=detail) == {'projectRevision': state['revision'], 'assignment': page['items'][0]},
            'Index and detail expose only the approved fields and the current project revision')
    def labels_path(assignment):
        return mobile + '/' + assignment + '/labels-v1'

    for item in page['items']:
        label = read(url=labels_path(item['assignmentId']))
        require(label == {'schemaVersion': 1, 'projectRevision': state['revision'], 'assignment': item,
                          'customer': {'name': 'Test Mobilbau', 'revision': 1},
                          'site': {'name': 'Halle ' + item['orderNumber'][2:], 'revision': 1}},
                'Exact assigned customer and object labels use only the separately versioned online detail')
    first_item = next(item for item in page['items'] if item['orderNumber'] == 'A-01')
    shop.call('a', shop.root + '/crm/properties/' + first['siteId'], method='PUT',
              body={'revision': 1, 'name': 'Halle 01 neu'})
    shop.call('a', customers + '/' + customer, method='PUT', body={'revision': 1, 'customer': {
        'number': 'K-294', 'kind': 'business', 'name': 'Test Mobilbau neu'}})
    renamed = read(url=labels_path(first_item['assignmentId']))
    require(renamed == {'schemaVersion': 1, 'projectRevision': state['revision'], 'assignment': first_item,
                        'customer': {'name': 'Test Mobilbau neu', 'revision': 2},
                        'site': {'name': 'Halle 01 neu', 'revision': 2}} and
            read(url=mobile + '/' + first_item['assignmentId']) == {'projectRevision': state['revision'], 'assignment': first_item},
            'Customer and property renames return their exact names and revisions without changing the existing v1 detail')
    for url in (mobile, detail, detail + '/labels-v1'):
        read(401, '', url)
        read(403, api_token, url)
        read(403, manager, url)
    require(read(404, url=mobile + '/' + uid() + '/labels-v1') is None,
            'Unknown assignment cannot be used to enumerate labels')
    read(400, url=mobile + '/' + str(UUID(int=0)) + '/labels-v1')
    for prefix in ('/', '?after='):
        read(404, url=mobile + prefix + uid())
        read(400, url=mobile + prefix + str(UUID(int=0)))
    for right in READ:
        allow(user, [r for r in READ if r != right])
        read(403)
        read(403, url=mobile)
        read(403, url=detail)
        require(read(403, url=detail + '/labels-v1') is None,
                'Each independently required mobile or CRM permission denies labels without a response payload')
    allow(user, READ)
    for right in ASSIGN:
        allow(dispatcher, [r for r in ASSIGN if r != right])
        send(one, grant, 403)
        preview(status=403)
    allow(dispatcher, ASSIGN)
    company_grant = shop.organization + '/members/' + user
    removed = call('a', company_grant, method='DELETE', body={'revision': call('a', shop.organization)['revision']})
    read(403)
    read(403, url=mobile)
    read(403, url=detail)
    require(read(403, url=detail + '/labels-v1') is None, 'Removed company grant exposes no labels')
    send(one, grant, 404)
    require(not preview()['candidates'], 'No candidate after revocation of the company binding')
    call('a', company_grant, method='PUT', body={'revision': removed['revision']})
    shop.partner()
    read(403, url=path.replace(shop.company, shop.partner_id))
    send(one, grant, 403, url=mobile.replace(shop.company, shop.partner_id))
    outsider = post('', {'name': 'Fremder Betrieb', 'requestId': uid()}, 201)
    for url in (mobile, detail, detail + '/labels-v1'):
        read(403, url=url.replace(shop.company, shop.partner_id))
        read(404, url=url.replace(shop.root, '/' + outsider['id']))
    read(404, url=path.replace(shop.root, '/' + outsider['id']))
    send(one, grant, 404, url=mobile.replace(shop.root, '/' + outsider['id']))
    require(read() == page, 'Each right, membership and company is independently rechecked on reads and retries')

    read(403, manager, url_for(one, first).replace(shop.company, shop.partner_id))
    read(404, manager, url_for(one, first).replace(shop.root, '/' + outsider['id']))
    group = command(crew, foreign, team=shop.team)
    send(crew, group)
    newcomer, other_access, colleague = enroll('ME-3', READ)
    send(crew, command(crew, foreign, team=shop.team, account=newcomer), 404, employee=colleague['id'])
    require(read(token=other_access) == EMPTY and numbers() == ['A-01', 'A-02', 'A-03'],
            'A named team member can see the booked task but a later joiner cannot acquire it from the roster')
    team_head(1, 'current')
    team = next(i['assignmentId'] for i in read(url=mobile)['items'] if i['orderNumber'] == 'A-03')
    require(read(token=other_access, url=mobile) == empty, 'No roster inheritance in the index')
    read(404, other_access, mobile + '/' + team)
    require(read(404, other_access, labels_path(team)) is None, 'Foreign personal account cannot read labels of a team assignment')
    read(404, other_access, mobile + '?after=' + team)
    periods = shop.staff + '/' + person['id'] + '/absences'
    busy = post(periods, absence(day, 'school', '10:00', '11:00'))
    send(crew, group, 409)
    require({r['userId'] for r in preview(crew, foreign)['candidates']} == {dispatcher, shop.peer},
            'Only an available booked worker qualifies')
    require(numbers() == ['A-01', 'A-02'], 'Current personal unavailability hides only the overlapping booking')
    read(404, url=mobile + '/' + team)
    require(read(url=mobile)['items'] == summaries, 'Absent team member sees only other bookings')
    post(periods + '/' + busy['id'] + '/revoke', {'revision': 1})
    require(numbers() == ['A-01', 'A-02', 'A-03'], 'The effective absence revision, not the historical interval, applies')

    tenant = shop.root[1:]
    table = 'scheduling.mobile_order_assignment'
    runtime = 'craftos_host_runtime'

    def settings(**overrides):
        context = dict(tenant_id=tenant, company_id=shop.company, actor_id=user, membership_id=members[user],
                       operation='scheduling.read', mobile_branch=shop.branch, mobile_employee=person['id'],
                       mobile_staff_version=person['revision'], mobile_action='self') | overrides
        return ';'.join(f"SET LOCAL craftos.{key} = '{value}'" for key, value in context.items())

    def visible(**overrides):
        query = f'BEGIN;{settings(**overrides)};SELECT count(id) FROM {table};ROLLBACK'
        return int(sql(query, runtime).stdout.splitlines()[-2])

    require(sql(f'SELECT scheduling.mobile_orders_grants_ok(), count(id) FROM {table}', runtime).stdout.strip() == 't|0'
            and visible() == 3 and all(visible(**{key: uid()}) == 0 for key in
            ('tenant_id', 'company_id', 'actor_id', 'membership_id', 'mobile_employee', 'mobile_branch'))
            and visible(operation='scheduling.edit') == 0 and visible(mobile_action='') == 0
            and visible(mobile_staff_version=99) == 0, 'Runtime row scope includes branch, person, revision and account')
    for statement in (f'SELECT actor_id FROM {table}', f'SELECT actor_membership_id FROM {table}',
                      f'SELECT occurred_at FROM {table}', f'UPDATE {table} SET revision = revision WHERE false',
                      f'DELETE FROM {table} WHERE false'):
        require(sql(statement, runtime, allow_error=True).returncode != 0,
                'Runtime cannot inspect audit fields, alter or delete mobile assignments')

    # Even though the runtime role can append, neither personal reads nor a mismatched target
    # nor a withdrawal with altered evidence is an authorized append context.
    request = uid()
    for action in ('self', 'assign', 'withdraw'):
        actor = user if action == 'self' else dispatcher
        scope = settings(actor_id=actor, membership_id=members[actor], mobile_action=action,
                         mobile_appointment=one['id'], mobile_request=request, mobile_target=user,
                         mobile_member=uid() if action == 'assign' else members[user])
        target = f"'{uid()}'::uuid" if action == 'withdraw' else 'order_id'
        insert = f"""INSERT INTO {table}
            (tenant_id,company_id,branch_id,appointment_id,employee_id,revision,previous_revision,id,
             request_id,withdrawn,allocation_revision,team_id,employee_revision,user_id,membership_id,
             customer_id,project_id,project_revision,task_id,package_id,order_id,site_id,actor_id,actor_membership_id,occurred_at)
            SELECT tenant_id,company_id,branch_id,appointment_id,employee_id,2,1,'{uid()}',
                   '{request}',{action == 'withdraw'},allocation_revision,team_id,employee_revision,user_id,membership_id,
                   customer_id,project_id,project_revision,task_id,package_id,{target},site_id,'{actor}','{members[actor]}',now()
              FROM {table} WHERE appointment_id='{one['id']}' AND revision=1"""
        failure = sql(f'BEGIN;{scope};{insert};ROLLBACK', runtime, allow_error=True)
        require(failure.returncode != 0 and 'row-level security' in failure.stderr,
                'RLS rejects an invalid ' + action + ' append without changing the ledger')

    revoked = withdraw(1)
    require(send(crew, revoked) == send(crew, revoked) == {'revision': 2, 'withdrawn': True},
            'Withdrawing a booking is itself replay safe')
    send(crew, group, 409)
    send(crew, group | {'revision': 2}, 409)
    team_head(2, 'withdrawn')
    require(numbers() == ['A-01', 'A-02'] and visible() == 4,
            'No replay or obsolete head reopens the withdrawn order, both revisions remain')
    read(404, url=mobile + '/' + team)
    read(404, url=mobile + '?after=' + team)
    require(read(url=mobile)['items'] == summaries, 'A withdrawn team assignment disappears immediately')
    renewed = command(crew, foreign, 2, shop.team)
    send(crew, renewed)
    send(crew, revoked, 409)
    team_head(3, 'current')
    from dispatch_preview_smoke import verify_head, verify_preview_drift
    verify_head(sql, require, tenant, shop, crew, person, members, dispatcher, renewed['link'])
    verify_preview_drift(sql, require, hold_writes, preview)
    read(404, url=mobile + '/' + team)
    read(404, url=mobile + '?after=' + team)

    def revise(row, **changes):
        details = {k: row[k] for k in ('name', 'job', 'branchId', 'teamId', 'active')}
        return post(shop.staff + '/' + row['id'], {'revision': row['revision'], 'details': details | changes})

    allow(newcomer, ASSIGN)
    send(one, grant, 409, other_access)
    lead = revise(lead, branchId=shop.other, teamId=None)
    send(crew, command(crew, foreign, 3, shop.team), 404, other_access)
    send(crew, renewed, 403)
    preview(status=403)
    allow(dispatcher, (*ASSIGN, 'scheduling.dispatch.central'))
    require(preview()['candidates'] == [candidate(1, 'current')] and not preview(crew, foreign)['candidates'],
            'Explicit central access does not override a cross-branch team lead mismatch')
    allow(dispatcher, ASSIGN)
    lead = revise(lead, branchId=shop.branch, teamId=shop.team)
    allow(newcomer, READ)
    require(numbers() == ['A-01', 'A-02', 'A-03'],
            'A second dispatcher cannot reuse another receipt or assign a booking led outside the branch')

    person, waiting = queued(shop, None, sql, hold_writes, lambda: revise(person, teamId=None), read)
    require(waiting == EMPTY and read() == EMPTY, 'A waiting mobile read observes the committed staff transfer')
    require(read(url=mobile) == empty, 'Staff transfer invalidates all prior assignments in the index')
    read(404, url=detail)
    require(read(404, url=detail + '/labels-v1') is None, 'Changed personal revision and branch/team context invalidate label detail')
    send(crew, renewed, 404)
    person = revise(person, teamId=shop.team)
    require(read() == EMPTY, 'Team re-entry cannot resurrect an old assignment')
    send(crew, renewed, 409)
    require(preview()['candidates'] == [candidate(1, 'replacement-required')],
            'A returning worker needs an explicit new release despite identical business references')
    regrant = command(one, first, 1)
    send(one, regrant)
    person, waiting = queued(shop, None, sql, hold_writes,
                             lambda: revise(person, teamId=None, branchId=shop.other), preview)
    require(waiting['candidates'] == [], 'A blocked preview rechecks the committed employee transfer')
    require(read() == EMPTY, 'The same account in another valid branch sees no old orders')
    require(read(url=mobile) == empty, 'No cross-branch assignments')
    send(one, regrant, 404)
    person = revise(person, teamId=shop.team, branchId=shop.branch)
    require(read() == EMPTY, 'A return to the former branch still requires a new assignment')
    send(one, command(one, first, 2))
    old = read(url=mobile)['items'][0]['assignmentId']
    require(preview()['candidates'] == [candidate(3, 'current')], 'Capture a current head before a booking move')
    moved = shop.move(one, day, '13:00')
    require(read() == EMPTY, 'A later booking revision immediately invalidates the previous grant')
    read(404, url=mobile + '/' + old)
    require(read(404, url=labels_path(old)) is None, 'Changed booking revision exposes no old labels')
    read(404, url=mobile + '?after=' + old)
    require(read(url=mobile) == empty, 'A moved booking requires a new allocation link')
    preview(status=409)
    require(preview(moved)['candidates'] == [candidate(3, 'replacement-required')],
            'Moved allocation never restarts a stream')
    send(one, command(one, first, 3), 409)
    send(moved, command(moved, first, 3))
    # The old allocation exactly matches revision 3. It must never displace revision 4.
    stale = settings(actor_id=dispatcher, membership_id=members[dispatcher], mobile_action='dispatch-preview',
                     mobile_appointment=one['id'], mobile_staff_version=person['revision'], mobile_team='direct',
                     mobile_allocation=one['revision'], mobile_target=user, mobile_member=members[user],
                     mobile_customer=customer, mobile_project=project, mobile_project_version=state['revision'],
                     mobile_task=first['taskId'], mobile_package=first['packageId'], mobile_order=first['orderId'],
                     mobile_site=first['siteId'])
    require(sql(f'BEGIN;{stale};SELECT revision, withdrawn, matches_selected FROM scheduling.mobile_dispatch_head;'
                'ROLLBACK', runtime).stdout.splitlines()[-2] == '4|f|f',
            'A selection matching the historical direct booking still returns only the mismatched current head')
    require(numbers() == ['A-01'], 'Only the explicitly relinked booking revision is released')
    shop.revise(moved, status='cancelled')
    require(read() == EMPTY, 'Cancellation removes the order without modifying the assignment history')
    preview(moved, status=404)
    send(moved, withdraw(4))

    second_link = command(two, second, 1)
    send(two, second_link)
    current_second = next(item['assignmentId'] for item in read(url=mobile)['items'] if item['orderNumber'] == 'A-02')
    site = shop.root + '/crm/properties/' + second['siteId'] + '/archive'
    call('a', site, method='PUT', body={'revision': 1, 'archived': True})
    require(read() == EMPTY, 'Archived CRM properties disappear without a project edit')
    require(read(404, url=labels_path(current_second)) is None, 'Archived property reveals no labels')
    preview(two, second, status=404)
    send(two, second_link, 404)
    call('a', site, method='PUT', body={'revision': 2, 'archived': False})
    require(numbers() == ['A-02'], 'Both the plan and the current CRM status must allow the site')
    require(read(url=labels_path(current_second))['site'] == {'name': 'Halle 02', 'revision': 3},
            'Restored active property is observed with its exact current revision')
    change(site={'propertyId': second['siteId'], 'readers': [owner, dispatcher]})
    require(read() == EMPTY, 'A new project revision cannot inherit the prior release')
    require(read(404, url=labels_path(current_second)) is None, 'Stale project revision and newly restricted site expose no labels')
    send(two, second_link, 409)
    send(two, command(two, second, 2), 404)
    require(not preview(two, second)['candidates'], 'Current reader restriction removes the candidate')
    change(site={'propertyId': second['siteId'], 'readers': [owner, dispatcher, user]})
    send(two, command(two, second, 2))
    change(task=original | {'responsibleId': dispatcher})
    send(two, command(two, first, 3), 404)
    require(read() == EMPTY, 'An assigned person loses access when the project changes, including task transfers')
    require(not preview(two, first)['candidates'], 'A changed direct responsibility removes the worker')
    person = revise(person, active=False)
    require(not preview(two, second)['candidates'], 'An inactive account link cannot qualify')
    read(403)
    send(two, withdraw(3))
    person = revise(person, active=True, changeAccount=True, membershipId=None)
    read(403)
    person = revise(person, changeAccount=True, membershipId=members[user])
    require(read() == EMPTY, 'Withdrawal after deactivation persists across a new personnel link')
    send(two, command(two, second, 4))
    verify_mobile_index(shop, user, person, mobile, read, send, command, require, sql, hold_writes,
                        newcomer, other_access, colleague)
    key = UUID(tenant).hex + '/' + UUID(shop.company).hex
    label_target = read(url=mobile)['items'][0]['assignmentId']
    with ThreadPoolExecutor(2) as pool:
        with hold_writes(key):
            waiting = pool.submit(read, 401)
            waiting_labels = pool.submit(read, 401, url=labels_path(label_target))
            deadline = time.monotonic() + 3
            while time.monotonic() < deadline:
                locks = sql("SELECT count(*) FROM pg_locks WHERE locktype='advisory' AND NOT granted "
                            f"AND classid=hashtext('craftos.personnel')::oid AND objid=hashtext('{key}')::oid")
                if locks.stdout.strip() == '2':
                    break
                time.sleep(.05)
            else:
                raise RuntimeError('Expected both mobile readers to wait for the personnel lock')
            call('a', '/' + user, collection='users', method='PUT',
                 body={'displayName': 'Test ME-1', 'enabled': False, 'revision': 1})
        waiting.result()
        require(waiting_labels.result() is None, 'Label request waiting on actual personnel lock rejects suspended account')
    read(401)
    read(401, url=mobile)
    read(401, url=detail)
    require(read(401, url=detail + '/labels-v1') is None, 'Revoked session exposes no labels')
    send(two, command(two, second, 5), 404)
    require(sql(f"SELECT count(*) FROM {table} WHERE tenant_id='{tenant}' AND withdrawn").stdout.strip() == '4',
            'Four explicit withdrawals are durable without overwriting earlier releases')
    with ThreadPoolExecutor(1) as pool:
        with hold_writes(key):
            pending = pool.submit(preview, two, second, 401)
            deadline = time.monotonic() + 3
            while time.monotonic() < deadline:
                locks = sql("SELECT count(*) FROM pg_locks WHERE locktype='advisory' AND NOT granted "
                            f"AND classid=hashtext('craftos.personnel')::oid AND objid=hashtext('{key}')::oid")
                if locks.stdout.strip() == '1':
                    break
                time.sleep(.05)
            else:
                raise RuntimeError('Expected a preview waiting for the personnel lock')
            call('a', '/' + dispatcher, collection='users', method='PUT',
                 body={'displayName': 'Test ME-2', 'enabled': False, 'revision': 1})
        require(pending.result() is None, 'A suspended dispatcher cannot read a waiting preview')
    return tuple(sensitive)

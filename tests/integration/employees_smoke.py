from concurrent.futures import ThreadPoolExecutor
from uuid import uuid4

from staffing_fixture import Staffing


def verify_employees(base, accounts, sql, require):
    shop = Staffing(base, accounts)
    call, staff, post = shop.call, shop.staff, shop.post
    access = shop.root + '/personnel/access'
    call('b', access, expected=403)
    call('b', staff, expected=403)
    call(None, staff, expected=401)
    other = post('', {'name': 'Westufer', 'requestId': str(uuid4())}, 201, 'b')
    call('a', '/' + other['id'] + '/personnel/access', expected=404)
    require(not call('b', shop.root + '/workspace')['staff'] and call('a', access)['canLink'],
            'The directory is a separate grant and hidden outside its tenant')
    shop.crew()
    split = post(shop.root + '/organization/companies', {
        'revision': 8, 'name': 'Südhafen', 'legalForm': 'GmbH', 'seat': 'Ulm'})['selected']['id']
    elsewhere = staff.replace(shop.company, split)
    details = {'name': 'Mira Thiel', 'job': 'Elektromeisterin', 'active': True,
               'branchId': shop.branch, 'teamId': shop.team}
    create = {'details': details, 'number': ' nh-012 '}
    post(staff, create, 409)
    post(elsewhere, create | {'details': details | {'branchId': None, 'teamId': None}}, 409)
    post(elsewhere, create | {'number': 'F-02'}, 400)
    post(staff, create | {'number': 'F-02', 'details': details | {'branchId': shop.other}}, 400)
    post(staff, create | {'number': 'F-02', 'details': details | {'membershipId': shop.member, 'changeAccount': True}}, 409)
    post(staff, create | {'number': 'F-02', 'details': details | {'membershipId': shop.peer, 'changeAccount': True}}, 400)
    update = staff + '/' + shop.lead['id']
    change = {'revision': 1, 'details': details}
    post(elsewhere + '/' + shop.lead['id'], change, 404)
    require(not call('a', elsewhere)['employees'] and call('a', staff)['activeCount'] == 3,
            'Numbers are unique across the tenant, workplace and account references must match the company')
    shop.allow('personnel.staff.read')
    call('b', elsewhere, expected=403)
    post(update, change, 403, 'b')
    found = call('b', staff + '?term=ThIeL&active=true')
    require(call('b', shop.root + '/workspace')['staff'] and len(call('b', access)['companies']) == 1
            and len(found['employees']) == 1 and not found['employees'][0]['membershipId']
            and not found['workplace']['accounts'] and not call('b', access)['canEdit'],
            'Read-only staff can search active people without receiving account identifiers or options')
    shop.allow('personnel.staff.read', 'personnel.staff.edit')
    post(update, change | {'details': details | {'changeAccount': True}}, 403, 'b')
    changed = post(update, change, account='b')
    require(not changed['membershipId'] and call('a', staff + '?term=NH-012')['employees'][0]['membershipId'] == shop.member,
            'Editing a job preserves a hidden account association')
    revision = staff + '/' + shop.second['id']
    retire = {'revision': 1, 'details': details | {'active': False, 'name': 'Joris Brandt', 'job': 'Anlagenmechaniker'}}
    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(lambda _: post(revision, retire, None), range(2)))
    page = call('a', staff + '?active=false')
    require(sorted(results) == [200, 409] and page['inactiveCount'] == 1 and page['activeCount'] == 2
            and page['employees'][0]['id'] == shop.second['id'] and not call('a', staff + '?active=true&term=joris')['employees'],
            'Concurrent edits advance the version once and the status filter uses only current versions')
    post(revision, retire | {'revision': 2, 'details': retire['details'] | {'active': True}})
    context = f"""BEGIN;
        SELECT set_config('craftos.tenant_id','{shop.root[1:]}',true), set_config('craftos.company_id','{shop.company}',true),
               set_config('craftos.actor_id','{shop.peer}',true), set_config('craftos.membership_id','{shop.member}',true),
               set_config('craftos.operation','purchasing.orders',true);
        SELECT count(*) FROM personnel.employee;
        SELECT set_config('craftos.operation','personnel.read',true);
        SELECT count(*) FROM personnel.employee_revision;
        SELECT set_config('craftos.company_id','{split}',true);
        SELECT count(*) FROM personnel.employee_revision;
        ROLLBACK;"""
    attempt = sql(context, role='craftos_host_runtime')
    require(attempt.stdout.splitlines()[-6:-1:2] == ['0', '6', '0'],
            'Runtime row policies isolate personnel records by context and company and retain old versions')
    shop.allow('personnel.staff.read')
    for index in range(41):
        post(elsewhere, {'number': f'S-{index + 1:03d}', 'details': {
            'name': f'Alex Muster {index + 1}', 'job': 'Werkstatt', 'active': True}})
    initial = call('a', elsewhere)
    last = call('a', elsewhere + '?after=' + initial['next'])
    combined = initial['employees'] + last['employees']
    require(len(initial['employees']) == 40 and len(combined) == len({row['id'] for row in combined}) == 41
            and not last['next'], 'Personnel pagination returns each identity exactly once')

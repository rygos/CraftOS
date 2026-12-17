"""Resume a tenant-bound setup, including retries, conflicts and a late transaction failure."""
from concurrent.futures import ThreadPoolExecutor
from uuid import uuid4

from tenancy_smoke import client


def verify_setup_license(call, limited, require):
    root = '/' + call('a', method='POST', expected=201, body={
        'requestId': str(uuid4()), 'name': 'Lizenzprüfung'})['id']
    path = root + '/setup'
    draft = limited('a', path + '/company', method='PUT', body={
        'version': 0, 'name': 'Betrieb', 'legalForm': 'GmbH', 'seat': 'Kiel'})
    branch = {'flowId': draft['flowId'], 'version': draft['version'], 'name': 'Halle', 'code': 'H', 'enableNumbering': True}
    limited('a', path + '/branch', method='PUT', body=branch, expected=403)
    review = call('a', path + '/branch', method='PUT', body=branch)
    limited('a', path + '/complete', method='POST', body={
        'flowId': draft['flowId'], 'version': review['version']}, expected=403)
    require(not draft['canEnableNumbering'] and not limited('a', root + '/organization')['companies']
            and call('a', path) == review, 'Missing license at either step cannot create a partially configured company')
    plain = limited('a', path + '/branch', method='PUT', body=branch | {
        'version': review['version'], 'enableNumbering': False})
    completed = limited('a', path + '/complete', method='POST', body={
        'flowId': draft['flowId'], 'version': plain['version']})
    configuration = call('a', root + '/organization/companies/' + completed['companyId'] + '/configuration')
    require(not any(item['enabled'] for item in configuration['modules']),
            'Setup without a module grant leaves numbering disabled')


def verify_setup(base, accounts, sql, require):
    call = client(base, accounts)

    def tenant():
        return '/' + call('a', method='POST', expected=201,
                          body={'requestId': str(uuid4()), 'name': 'Start im Handwerk'})['id']

    root = tenant()
    tid = root[1:]
    path = root + '/setup'
    start = call('a', path)
    require(start['step'] == 'company' and start['version'] == 0 and not start['flowId'],
            'A new tenant has no implicit draft')
    member = call('b')['userId']
    call('b', path, expected=404)
    call('a', root + '/members/' + member + '?revision=1', method='PUT')
    company = {'flowId': None, 'version': 0, 'name': ' Lichtwerk GmbH ', 'legalForm': 'GmbH', 'seat': 'Kiel'}
    call('a', path + '/company', method='PUT', body=company | {'seat': '  '}, expected=400)
    call('a', path + '/company', method='PUT', body=company | {'actorId': member}, expected=400)
    step = call('a', path + '/company', method='PUT', body=company)
    require(step['step'] == 'branch' and step['version'] == 1 and step['name'] == 'Lichtwerk GmbH'
            and step['canEnableNumbering'] and call('a', path + '/company', method='PUT', body=company) == step
            and client(base, accounts)('a', path) == step, 'First step survives a fresh client and identical retry')
    call('a', path + '/company', method='PUT', body=company | {'name': 'Andere Firma'}, expected=409)

    def reference(state):
        return {'flowId': state['flowId'], 'version': state['version']}

    branch = reference(step) | {'name': 'Werkstatt', 'code': ' hw-01 ', 'enableNumbering': True}
    call('b', path, expected=403)
    call('b', path + '/branch', method='PUT', body=branch, expected=403)
    call('a', path + '/complete', method='POST', body=reference(step), expected=409)
    call('a', path + '/branch', method='PUT', body=branch | {'code': 'Bad code'}, expected=400)
    call('a', path + '/branch', method='PUT', body=branch | {'name': ''}, expected=400)
    call('a', path + '/branch', method='PUT', body=branch | {'flowId': str(uuid4())}, expected=409)
    other = tenant()
    call('a', other + '/setup/branch', method='PUT', body=branch, expected=409)
    require(call('a', path) == step and call('a', other + '/setup') == start,
            'Invalid, incomplete, cross-tenant and foreign changes leave both tenants intact')
    require(sql(f"""BEGIN; SET LOCAL craftos.tenant_id = '{tid}'; SET LOCAL craftos.actor_id = '{member}';
                SELECT count(*) FROM tenancy.setup_draft; ROLLBACK;""", 'craftos_host_runtime').stdout.splitlines().count('0') == 1,
            'Row security hides a draft even from another member of the selected tenant')
    review = call('a', path + '/branch', method='PUT', body=branch)
    require(review['step'] == 'review' and review['branchCode'] == 'HW-01'
            and call('a', path + '/branch', method='PUT', body=branch) == review
            and not call('a', root + '/organization')['companies'],
            'Step two normalizes the branch and creates no business records')
    updated = call('a', path + '/company', method='PUT', body=company | reference(review) | {'seat': 'Flensburg'})
    require(updated['step'] == 'review' and updated['branchName'] == 'Werkstatt' and updated['seat'] == 'Flensburg',
            'Correcting a draft preserves the branch for review')
    call('a', path + '/complete', method='POST', body=reference(review), expected=409)
    call('b', path + '/complete', method='POST', body=reference(updated), expected=403)

    def finish(expected=200):
        return call('a', path + '/complete', method='POST', body=reference(updated), expected=expected)

    before = call('a', root)['revision']
    sql("ALTER TABLE tenancy.audit ADD CONSTRAINT test_setup CHECK (action <> 'setup.completed') NOT VALID")
    try:
        require(finish(None) == 503, 'Late audit failure prevents completion')
    finally:
        sql('ALTER TABLE tenancy.audit DROP CONSTRAINT test_setup')
    require(call('a', path) == updated and not call('a', root + '/organization')['companies']
            and call('a', root)['revision'] == before, 'Late failure rolls back organization, draft and tenant revision')
    with ThreadPoolExecutor(max_workers=2) as pool:
        a, b = [task.result() for task in (pool.submit(finish), pool.submit(finish))]
    cid = a['companyId']
    require(a == b == finish() == call('a', path) and a['step'] == 'completed' and cid == updated['flowId']
            and not a['name'], 'Concurrent submission and repeated completion return one durable receipt')
    call('a', path + '/company', method='PUT', body=company, expected=409)
    call('a', path + '/complete', method='POST', body=reference(updated) | {'flowId': str(uuid4())}, expected=409)
    url = root + '/organization/companies/' + cid
    saved = call('a', url)
    details = saved['selected']
    require(len(saved['companies']) == 1 and details['name'] == 'Lichtwerk GmbH' and details['seat'] == 'Flensburg'
            and details['legalForm'] == 'GmbH' and [(b['code'], b['name']) for b in details['branches']] == [('HW-01', 'Werkstatt')]
            and [m['code'] for m in call('a', url + '/configuration')['modules'] if m['enabled']] == ['M36']
            and not call('b', root + '/organization')['companies'], 'Completion gives only the creator the configured company')
    require(sql(f"""SELECT action FROM tenancy.audit WHERE tenant_id='{tid}' AND revision>{before}
                    ORDER BY revision""").stdout.splitlines() ==
            ['company.created', 'branch.created', 'module.M36.enabled', 'setup.completed'],
            'Exactly one audit trail records the whole finalization')
    require(sql(f"""SELECT count(*) FROM tenancy.setup_draft WHERE tenant_id='{tid}' AND company_name IS NULL
                    AND legal_form IS NULL AND seat IS NULL AND branch_code IS NULL AND branch_name IS NULL""").stdout.strip() == '1',
            'Receipt retains no copied master data')

    other_step = call('a', other + '/setup/company', method='PUT', body=company)
    change = {'revision': call('a', other)['revision'], 'name': 'Handbetrieb', 'seat': 'Trier', 'legalForm': 'e.K.'}
    call('a', other + '/organization/companies', method='POST', body=change)
    call('a', other + '/setup/branch', method='PUT', body=branch | reference(other_step), expected=409)
    require(call('a', other + '/setup')['step'] == 'existing' and len(call('a', other + '/organization')['companies']) == 1,
            'Manual first company wins and blocks a second creation through setup')

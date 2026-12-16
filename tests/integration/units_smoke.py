"""Departments, teams and their optional parents in a real company context."""
from uuid import uuid4


def verify_units(call, sql, require):
    first = call('a', method='POST', expected=201, body={'requestId': str(uuid4()), 'name': 'Innenausbau'})
    tenant = first['id']
    root = f'/{tenant}/organization/companies'
    revision = first['revision']

    def save(path, data, method='POST', expected=200):
        nonlocal revision
        result = call('a', root + path, method=method, expected=expected, body={'revision': revision, **data})
        if expected == 200:
            revision += 1
            if result['revision'] != revision:
                raise RuntimeError('Unexpected unit revision')
            return result['selected']

    details = {'legalForm': 'KG', 'seat': 'Essen'}
    company = save('', details | {'name': 'Holz KG'})['id']
    prefix = '/' + company
    departments = prefix + '/departments'
    teams = prefix + '/teams'
    units = []
    for code, location in (('A', 'West'), ('B', 'Ost')):
        branches = save(prefix + '/branches', {'code': code, 'name': location})['branches']
        branch_id = next(b['id'] for b in branches if b['code'] == code)
        offices = save(departments, {'name': 'Service', 'branchId': branch_id})['departments']
        office_id = next(d['id'] for d in offices if d['branchId'] == branch_id)
        crews = save(teams, {'name': 'Montage ' + location, 'departmentId': office_id})['teams']
        team_id = next(t['id'] for t in crews if t['departmentId'] == office_id)
        units.append((branch_id, office_id, team_id))

    def structure():
        view = call('a', root + prefix)['selected']
        return {(d['branchId'], d['id'], t['id']) for d in view['departments'] for t in view['teams']
                if d['id'] == t['departmentId']}

    require(structure() == set(units), 'Two branches retain distinct departments and their teams')
    west, service, crew = units[0]
    east, support, _ = units[1]
    other = '/' + save('', details | {'name': 'Bau KG'})['id']
    before = call('a', root + other)
    save(other + '/departments', {'branchId': west, 'name': 'Vertrieb'}, expected=404)
    save(other + '/teams', {'departmentId': service, 'name': 'Planung'}, expected=404)
    save(other + '/teams/' + crew, {'name': 'Planung'}, 'PUT', 404)
    save(other + '/departments/' + service, {'name': 'Fremd'}, 'PUT', 404)
    save(other + '/teams', {'name': 'Test', 'companyId': company}, expected=400)
    require(before == call('a', root + other) and structure() == set(units),
            'Foreign branches, departments and update targets leave both companies and revision unchanged')
    save(teams, {'name': ' '}, expected=400)
    save(departments, {'name': 'Planung', 'revision': revision - 1}, expected=409)
    save(teams + '/' + crew, {'name': 'Montage', 'departmentId': str(uuid4())}, 'PUT', 404)
    save(departments + '/' + service, {'name': 'Lager', 'branchId': east}, 'PUT')
    require((east, service, crew) in structure(), 'A team follows its department to the new branch')
    save(teams + '/' + crew, {'name': 'Montage', 'departmentId': support}, 'PUT')
    require((east, support, crew) in structure(), 'A team can change departments within the company')
    save(departments + '/' + service, {'name': 'Lager', 'branchId': None}, 'PUT')
    view = save(teams + '/' + crew, {'name': 'Montage', 'departmentId': None}, 'PUT')
    require({'id': service, 'name': 'Lager', 'branchId': None} in view['departments']
            and {'id': crew, 'name': 'Montage', 'departmentId': None} in view['teams'],
            'Departments and teams may also be company-wide')
    role = 'craftos_host_runtime'
    scope = f"BEGIN; SET LOCAL craftos.tenant_id = '{tenant}'; SET LOCAL craftos.company_id = '{other[1:]}'; "
    require(sql(scope + 'SELECT count(*) FROM tenancy.department; SELECT count(*) FROM tenancy.team; ROLLBACK', role)
            .stdout.splitlines() == ['BEGIN', 'SET', 'SET', '0', '0', 'ROLLBACK'],
            'Row security hides both unit tables from the other company')
    insert = f"INSERT INTO tenancy.team(tenant_id,company_id,id,department_id,name) VALUES ('{tenant}','{other[1:]}','{uuid4()}','{service}','Test')"
    rejected = sql(scope + insert, role, allow_error=True)
    require(rejected.returncode != 0 and 'fk_team_department' in rejected.stderr,
            'Composite key prevents a cross-company department assignment in PostgreSQL')
    require(sql(f"SELECT count(*) FROM tenancy.audit WHERE tenant_id='{tenant}'").stdout.strip() == str(revision)
            and sql(f"SELECT count(*) FROM tenancy.audit WHERE tenant_id='{tenant}' AND company_id='{company}' "
                    "AND (action LIKE 'department.%' OR action LIKE 'team.%')").stdout.strip() == '8',
            'Only committed unit changes advance revision and record a scoped audit entry')

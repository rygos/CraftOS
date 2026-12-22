"""P05-05: synthetic HR windows and ordinary dispatch calls against the migrated host."""

from json import dumps
from uuid import UUID, uuid4

from resource_fixture import ResourceLab


DAY = '2031-01-15'  # Berlin UTC+01


def provision_windows(lab, other, sql, require):
    tenant, company, employee = UUID(lab.root[1:]), UUID(lab.company), UUID(lab.lead['id'])
    types = lab.staff.removesuffix('/employees') + '/qualification-types'
    valid, past, future, short, gap = [UUID(lab.post(types, {'name': 'Prüfart ' + key})['id']) for key in 'ABCDE']
    windows = [(valid, '08:00', '08:30'), (valid, '08:30', '09:00'), (valid, '10:00', '11:00'),
               (past, '07:00', '08:00'), (future, '09:00', '10:00'), (short, '08:00', '08:30'),
               (gap, '08:00', '08:30'), (gap, '08:30:00.000001', '09:00')]
    # The legacy sub-day windows remain read-only for the host, including the one-microsecond gap.
    rows = ','.join(f"('{tenant}','{company}','{employee}','{key}','{DAY}T{start}Z','{DAY}T{end}Z')"
                    for key, start, end in windows)
    sql('INSERT INTO personnel.employee_qualification '
        '(tenant_id, company_id, employee_id, qualification_id, valid_from, valid_until_exclusive) VALUES ' + rows)
    result = sql(f"""BEGIN;
        SET LOCAL craftos.tenant_id = '{tenant}';
        SET LOCAL craftos.company_id = '{company}';
        SET LOCAL craftos.actor_id = '{UUID(lab.peer)}';
        SET LOCAL craftos.membership_id = '{UUID(lab.member)}';
        SET LOCAL craftos.employee_id = '{employee}';
        SET LOCAL craftos.qualification_id = '{valid}';
        SET LOCAL craftos.operation = 'personnel.read';
        SELECT count(*) FROM personnel.employee_qualification;
        SET LOCAL craftos.operation = 'personnel.qualification.check';
        SELECT count(*) FROM personnel.employee_qualification;
        SET LOCAL craftos.employee_id = '{UUID(lab.second['id'])}';
        SELECT count(*) FROM personnel.employee_qualification;
        SET LOCAL craftos.employee_id = '{employee}';
        SET LOCAL craftos.company_id = '{UUID(lab.partner_id)}';
        SELECT count(*) FROM personnel.employee_qualification;
        SET LOCAL craftos.company_id = '{company}';
        SET LOCAL craftos.tenant_id = '{UUID(other.root[1:])}';
        SELECT count(*) FROM personnel.employee_qualification;
        ROLLBACK;""", role='craftos_host_runtime')
    require([row for row in result.stdout.splitlines() if row.isdigit()] == ['0', '3', '0', '0', '0'],
            'HR windows are scoped by operation, qualification, employee, company and tenant')
    return str(valid), {'past': past, 'future': future, 'expires during work': short, 'microsecond gap': gap,
                        'other qualification': uuid4()}


def verify_qualifications(base, accounts, sql, require):
    lab = ResourceLab(base, accounts, 'Disposition · Prüfstand')
    lab.partner()
    other = ResourceLab(base, accounts, 'Disposition · Nebenstelle')
    valid, invalid = provision_windows(lab, other, sql, require)
    first, middle, last = [lab.window(DAY, at) for at in ('09:00', '10:00', '11:00')]
    van = lab.resource('Montagewagen', 'vehicle')

    def demand(work, key=valid):
        work['requirements']['requiredQualificationId'] = str(key)
        return work

    def neutral(*responses):
        payload = dumps(responses)
        return all(field not in payload for field in (valid, 'qualificationId', 'requiredQualificationId',
                                                       'validFrom', 'validUntilExclusive'))

    team = demand(lab.work(crew=True, items=[lab.need(van)]))
    read = ('scheduling.dispatch.read', 'scheduling.resources.read', 'scheduling.qualifications.select')
    lab.allow(*read)
    lab.call('b', lab.root + '/personnel/access', expected=403)
    lab.reserve(team, first, account='b', expected=403)
    elsewhere = demand(lab.work(lab.third) | {'branchId': lab.other})
    lab.preview(elsewhere, first, account='b', expected=400)
    require(lab.preview(elsewhere, first)['excluded'][0]['conflict'] == 'qualification',
            'Only central dispatch can assess a person in another branch')
    lab.call('b', lab.fleet, expected=403)
    proposals = lab.preview(team, first, count=3, account='b')
    require([p['window'] for p in proposals['suggestions']] == [first, last] and
            [(p['window'], p['conflict']) for p in proposals['excluded']] == [(middle, 'qualification')] and
            neutral(proposals), 'Only the lead needs continuous coverage through the exclusive end, without HR details')

    lab.allow(*read, 'scheduling.dispatch.edit', 'scheduling.resources.book')
    empty = demand(lab.work(), UUID(int=0))
    lab.preview(empty, first, expected=400)
    lab.reserve(empty, first, expected=400)
    for reason, key in invalid.items():
        work = demand(lab.work(items=[lab.need(van)]), key)
        result = lab.preview(work, first, account='b')
        rejection = lab.reserve(work, first, expected=409, account='b')
        require(not result['suggestions'] and [p['conflict'] for p in result['excluded']] == ['qualification']
                and neutral(result, rejection) and str(key) not in dumps([result, rejection]),
                f'Preview and booking agree on missing coverage ({reason})')
    missing = demand(lab.work(lab.second, crew=True))
    require(lab.preview(missing, first, account='b')['excluded'][0]['conflict'] == 'qualification',
            'The qualified helper cannot stand in for a lead without an assignment')
    failed_key = str(uuid4())
    for _ in range(2):
        lab.reserve(missing, first, key=failed_key, expected=409, account='b')
    lab.reserve(demand(lab.work(lab.driver, partner=True)), first, path=lab.fleet, expected=409)
    other.reserve(demand(other.work()), first, expected=409)
    require(other.preview(other.work(), first)['suggestions'] and lab.preview(lab.work(), middle)['suggestions'],
            'No inherited requirement for a different tenant or an unconstrained window')

    def free(at):
        page = lab.capacity(DAY, at, account='b')
        return not page['reservations'] and all(p['free'] for p in page['people']) and page['resources'][0]['used'] == 0

    require(free('09:00'), 'Rejected assignments leave people and equipment untouched')
    request = {'key': str(uuid4()), 'account': 'b', 'title': 'Montage mit Pflicht'}
    booked = lab.reserve(team, first, **request)
    capacity = lab.capacity(DAY, '09:00', account='b')
    kinds = capacity.pop('qualificationTypes')
    require(len(kinds) == 5 and all(set(kind) == {'id', 'name'} for kind in kinds)
            and kinds[0] == {'id': valid, 'name': 'Prüfart A'}, 'The selector contains neutral types only')
    require(booked == lab.reserve(team, first, **request) and neutral(booked, capacity),
            'The same request returns the original booking without disclosing qualification data')
    lab.reserve(lab.work(crew=True, items=[lab.need(van)]), first, expected=409, **request)
    lab.reserve(demand(lab.work(crew=True, items=[lab.need(van)]), uuid4()), first, expected=409, **request)
    for _ in range(2):
        lab.move(booked, DAY, '10:00', expected=409, account='b')
    lab.revise(booked, minutes=61, expected=409, account='b')
    lab.revise(booked, employeeId=lab.second['id'], expected=409, account='b')
    current = lab.call('b', lab.calendar + '/' + booked['id'])
    occupied = lab.capacity(DAY, '09:00', account='b')
    require(current == booked and free('10:00') and occupied['resources'][0]['used'] == 1 and
            {p['id'] for p in occupied['people'] if not p['free']} == {lab.lead['id'], lab.second['id']},
            'Rejected rescheduling, extension and reassignment preserve the entire original reservation')
    moved = lab.move(booked, DAY, '11:00', account='b')
    require(moved['revision'] == 2 and moved['plan']['at'] == '11:00' and free('09:00') and
            lab.reserve(team, first, **request) == moved and neutral(moved),
            'The next covered window accepts the whole reservation and replay returns its current revision')

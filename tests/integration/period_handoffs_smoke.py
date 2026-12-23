"""Two deliberately separate period recipients on the migrated host, with local test accounts."""
from concurrent.futures import ThreadPoolExecutor
from uuid import UUID, uuid4
import secrets
import time

from staffing_fixture import Staffing
from time_periods_smoke import DECIDE, READ, REVIEW, queued


PAY = 'payroll.periods.receive'
PROJECT = ('projects.periods.receive', 'crm.customers.read', 'crm.properties.read',
           'projects.directory.read', 'projects.orders.read', 'projects.time.read')


def uid():
    return str(uuid4())


def verify_handoffs(base, accounts, sql, require, hold_writes) -> tuple[str, tuple[str, ...]]:
    shop = Staffing(base, accounts, 'Monatsübergabe · Werkstatt')
    shop.crew()
    call, post = shop.call, shop.post
    owner = call('a')['userId']
    membership = next(a['membershipId'] for a in call('a', shop.staff)['workplace']['accounts']
                      if a['membershipId'] != shop.member)
    person = shop.add('U-01', 'Alex Werk', 'Montage', membershipId=membership, changeAccount=True)
    scope = shop.root + '/time-tracking/companies/' + shop.company
    sheets, periods = scope + '/me/timesheets', scope + '/me/periods/'
    payroll, projects = scope + '/handoffs/payroll', scope + '/handoffs/projects'

    def assignment(number):
        customers = shop.root + '/crm/customers'
        customer = post(customers, {'requestId': uid(), 'customer': {
            'number': 'M-' + number, 'kind': 'business', 'name': 'Prüfwerk ' + number + ' GmbH'}}, 201)['customer']['id']
        prefix = shop.root + '/projects/customers/' + customer
        project = post(prefix + '/projects', {'companyId': shop.company, 'number': 'M-' + number, 'name': 'Umbau'})['id']
        file = prefix + '/projects/' + project + '/file'
        state = call('a', file)

        def change(**action):
            nonlocal state
            state = post(file, {'revision': state['revision']} | action)

        change(leaderId=owner)
        change(phase={'title': 'Ausbau'})
        site = post(customers + '/' + customer + '/properties', {'number': 'B-' + number, 'name': 'Werk'})['property']['id']
        order = post(prefix + '/orders', {'companyId': shop.company, 'number': 'A-' + number, 'title': 'Werk'})['id']
        change(order={'orderId': order, 'responsibleId': owner})
        change(site={'propertyId': site, 'readers': []})
        change(package={'title': 'Montage', 'trade': 'Elektro', 'orderId': order, 'siteId': site, 'responsibleId': owner,
                        'start': '2025-01-01', 'end': '2025-04-30', 'done': False})
        change(task={'kind': 'task', 'title': 'Einbau', 'phaseId': state['schedule']['phases'][0]['id'],
                     'packageId': state['packages'][0]['id'], 'responsibleId': owner, 'earliest': '2025-01-02',
                     'days': 1, 'predecessors': [], 'steps': [], 'done': False})
        task = state['schedule']['items'][0]['task']['id']
        return {'customerId': customer, 'projectId': project, 'projectRevision': state['revision'],
                'taskId': task}, file, site

    left_job, file, site = assignment('01')
    right_job, other_file, _ = assignment('02')

    def visible_to(readers):
        current = call('a', file)
        return post(file, {'revision': current['revision'], 'site': {'propertyId': site, 'readers': readers}})

    start, end = '2025-01-02T08:00:00Z', '2025-01-02T10:00:00Z'

    def record(left, right, kind='Work'):
        return post(sheets, {'requestId': uid(), 'start': left, 'end': right,
                             'intervals': [{'kind': kind, 'start': left, 'end': right}]}, 201)

    sheet = record(start, end)
    middle = '2025-01-02T08:45:00Z'
    for job, left, right, billable in ((left_job, start, middle, True),
                                       (right_job, middle, '2025-01-02T09:15:00Z', False)):
        post(sheets + '/' + sheet['id'] + '/allocations', job | {
            'requestId': uid(), 'start': left, 'end': right, 'billable': billable}, 201)

    def submit(month='2025-01'):
        path = periods + month
        return post(path, {'requestId': uid(), 'preview': call('a', path)['preview']}, 201)

    def decide(period, approved=True):
        shop.allow(READ, REVIEW, DECIDE)
        action = scope + '/periods/' + period['id'] + '/decision'
        payload = {'requestId': uid(), 'approved': approved}
        saved = post(action, payload, 201, 'b')
        require(post(action, payload, 200, 'b') == saved, 'Review replay leaves the outbox unchanged')

    def revise(entry, **changes):
        details = {k: entry[k] for k in ('name', 'job', 'branchId', 'teamId', 'active')}
        return post(shop.staff + '/' + entry['id'], {'revision': entry['revision'], 'details': details | changes})

    def wait_for_lock(namespace, identifier, expected=1):
        until = time.monotonic() + 3
        while time.monotonic() < until:
            result = sql("SELECT count(*) FROM pg_locks WHERE locktype='advisory' AND NOT granted "
                         f"AND classid=hashtext('{namespace}')::oid AND objid=hashtext('{identifier}')::oid")
            if result.stdout.strip() == str(expected):
                return
            time.sleep(.04)
        raise RuntimeError('Expected a queued request on ' + namespace)

    def check_suspension(period, series):
        # The real receiver is blocked at its series lock after authorization.
        # Neither account may be suspended behind its back before the receipt commits.
        key = '/'.join(UUID(value).hex for value in (shop.root[1:], shop.company, series))
        account = call('b', '/me', collection='users')['account']

        def switch(row, enabled):
            return call('a', '/' + row['id'], collection='users', method='PUT',
                        body={'revision': row['revision'], 'displayName': row['displayName'], 'enabled': enabled})

        with ThreadPoolExecutor(2) as pool:
            with hold_writes(key, payroll_series=True):
                handoff = pool.submit(receive, payroll, period)
                wait_for_lock('payroll.period_receive', key)
                locks = sql("SELECT count(*) FROM pg_locks WHERE locktype='advisory' AND granted AND mode='ShareLock' "
                            "AND classid=hashtext('craftos.account_status')::oid "
                            f"AND objid IN (hashtext('{UUID(owner).hex}')::oid, hashtext('{UUID(account['id']).hex}')::oid)")
                require(locks.stdout.strip() == '2', 'Both active account bindings are held through the receipt commit')
                suspension = pool.submit(switch, account, False)
                wait_for_lock('craftos.account_status', UUID(account['id']).hex)
            disabled = suspension.result()
            try:
                result = handoff.result()
                receive(payroll, period, 401)
                return result
            finally:
                switch(disabled, True)

    def receive(target, period, status=200):
        return post(target + '/' + period['id'], {'version': period['version']}, status, 'b')

    rejected = submit()
    decide(rejected, False)
    first = submit()
    for path in (payroll, projects):
        call(None, path, expected=401)
        call('b', path, expected=403)
        require(not call('a', path)['items'], 'No inbox rows before approval')
    decide(first)
    shop.allow(PAY)
    call('b', scope + '/periods', expected=403)
    call('b', sheets, expected=403)
    call('b', projects, expected=403)
    receive(payroll, rejected, 404)
    staff = UUID(shop.root[1:]).hex + '/' + UUID(shop.company).hex
    with ThreadPoolExecutor(4) as pool:
        with hold_writes(staff):
            waits = [pool.submit(call, 'b', payroll) for _ in range(4)]
            wait_for_lock('craftos.personnel', staff, 4)
            call('b', payroll, expected=429)
        listing = waits[0].result()
        require(all(f.result() == listing for f in waits), 'Waiting requests resume without exhausting the shared pool')
    require(listing == {'items': [{'id': first['id'], 'version': 2, 'month': '2025-01', 'previousId': None,
                                   'receiptId': None, 'receivedAt': None, 'retryAfter': None}], 'next': None},
            'A recipient without any raw time right sees only the approved reference')
    call('b', payroll.replace(shop.root, '/' + uid()), expected=404)
    call('b', payroll.replace(shop.company, uid()), expected=403)
    post(payroll + '/' + first['id'], {'version': 2, 'employeeId': person['id']}, 400, 'b')
    post(payroll + '/' + first['id'], {'version': 1}, 409, 'b')

    # A real, separately entitled recipient: the account is never disabled.
    # Only the request's original session is rotated or explicitly revoked.
    handle = 'period.' + uuid4().hex[:12]
    real = call('a', collection='users', method='POST', expected=201,
                body={'handle': handle, 'displayName': 'Empfangstest'})
    user = real['id']
    code = call('a', '/' + user + '/activation', collection='users', method='POST')['code']
    phrase = secrets.token_urlsafe(28)
    signed = call(None, '/activate', collection='auth', method='POST',
                  body={'code': code, 'password': phrase, 'device': 'Testgerät'})
    sensitive = [code, phrase, signed['access']]
    call('a', shop.root + '/members/' + user + '?revision=' + str(call('a', shop.root)['revision']), method='PUT')
    call('a', shop.organization + '/members/' + user, method='PUT',
         body={'revision': call('a', shop.organization)['revision']})
    real_member = next(m['membershipId'] for m in call('a', shop.permissions)['members'] if m['userId'] == user)
    call('a', shop.permissions + '/members/' + user, method='PUT', body={
        'membershipId': real_member, 'revision': call('a', shop.permissions)['revision'],
        'roleIds': [], 'allow': [PAY, *PROJECT], 'deny': []})
    shop.add('U-02', 'Test Empfang', 'Lohn', membershipId=real_member, changeAccount=True)

    def rotate(current):
        renewed = call(None, '/renew', collection='sessions', access=current['access'], method='POST')
        sensitive.append(renewed['access'])
        return renewed

    def real_read(path, token, expected=200):
        return call(None, path, access=token, expected=expected)

    with ThreadPoolExecutor(1) as pool:
        with hold_writes(staff):
            pending = pool.submit(real_read, payroll, signed['access'], None)
            wait_for_lock('craftos.personnel', staff)
            signed = rotate(signed)
        require(pending.result() == 401 and real_read(payroll, signed['access']) == listing,
                'Rotation while the request waits does not disclose the list using the old session')

    plan_key = UUID(shop.root[1:]).hex + '/' + UUID(left_job['projectId']).hex
    with ThreadPoolExecutor(1) as pool:
        with hold_writes(plan_key, project_plan=True):
            pending = pool.submit(real_read, projects, signed['access'], None)
            wait_for_lock('craftos.project_plan', plan_key)
            call(None, '/' + signed['sessionId'], collection='sessions', access=signed['access'],
                 method='DELETE', expected=204)
            # Keep the actual plan lock through the local timeout. The single
            # retry must fail for this revoked session before waiting again.
            require(pending.result() == 401,
                    'A revoked session is not reused by the bounded project retry')
    require(sql(f"SELECT enabled FROM identity.account WHERE id='{UUID(user)}'").stdout.strip() == 't',
            'Session refusal is not an account suspension')
    signed = call(None, '/login', collection='auth', method='POST',
                  body={'handle': handle, 'password': phrase, 'device': 'Testgerät'})
    sensitive.append(signed['access'])
    require(real_read(projects, signed['access']) == listing, 'Fresh login can see the same released project reference')

    first_key = str(UUID(first['id']))
    series = staff + '/' + UUID(first['id']).hex

    def real_receive(token, expected=None):
        return call(None, payroll + '/' + first_key, access=token, method='POST',
                    body={'version': first['version']}, expected=expected)

    with ThreadPoolExecutor(1) as pool:
        with hold_writes(series, payroll_series=True):
            pending = pool.submit(real_receive, signed['access'])
            wait_for_lock('payroll.period_receive', series)
            signed = rotate(signed)
        require(pending.result() == 401, 'Rotation during the real independent receiver wait refuses the write')

    def stored():
        return sql(f"""SELECT
            (SELECT count(*) FROM payroll.inbox_position WHERE message_id='{first_key}'),
            (SELECT count(*) FROM payroll.period_receipt WHERE period_id='{first_key}'),
            (SELECT count(*) FROM time_tracking.period_ack WHERE period_id='{first_key}'),
            (SELECT count(*) FROM time_tracking.period_attempt WHERE period_id='{first_key}')""").stdout.strip()

    require(stored() == '0|0|0|1', 'A refused session leaves only the bounded attempt, no receiver position or receipt')
    receive(payroll, first, 409)
    deadline = time.monotonic() + 35
    while real_read(payroll, signed['access'])['items'][0]['retryAfter']:
        if time.monotonic() > deadline:
            raise RuntimeError('Refused attempt did not expire')
        time.sleep(.5)
    recovered = real_receive(signed['access'], 200)
    require(real_receive(signed['access'], 200) == recovered and stored() == '1|1|1|2',
            'Fresh session recovers once with a single receipt and acknowledgement after the lease')
    call(None, '/' + signed['sessionId'], collection='sessions', access=signed['access'],
         method='DELETE', expected=204)
    with ThreadPoolExecutor(4) as pool:
        statuses = list(pool.map(lambda _: receive(payroll, first, None), range(4)))
    require(200 in statuses and set(statuses) <= {200, 409}, 'Concurrent claims return one stable payroll receipt')
    pay = receive(payroll, first)
    require(set(pay) == {'id', 'version', 'receiptId', 'receivedAt'} and pay == receive(payroll, first) and
            pay['receiptId'] == call('b', payroll)['items'][0]['receiptId'], 'Replay returns just the persisted receipt')
    for missing in PROJECT:
        shop.allow(*(right for right in PROJECT if right != missing))
        call('b', projects, expected=403)
    shop.allow(*PROJECT)
    receive(payroll, first, 403)
    visible_to([owner])
    require(not call('b', projects)['items'], 'One restricted site hides the whole multi-customer delivery')
    receive(projects, first, 404)
    original, other = visible_to([]), call('a', other_file)
    project_receipt = receive(projects, first)
    require(project_receipt == receive(projects, first) and project_receipt['receiptId'] != pay['receiptId'] and
            call('a', file) == original and call('a', other_file) == other,
            'A single receipt for two customers leaves both projects, their values and revisions unchanged')
    visible_to([owner])
    receive(projects, first, 404)
    visible_to([])
    shop.allow(PAY, *PROJECT)
    # Even an authorized recipient cannot turn a tenant summary grant into a personal session.
    issued = post(shop.root + '/tokens', {'name': 'Empfangstest', 'hours': 1}, 200, 'b')
    try:
        for path in (payroll, projects):
            call(None, path, access=issued['secret'], expected=403)
            call(None, path + '/' + first['id'], method='POST', access=issued['secret'],
                 body={'version': first['version']}, expected=403)
    finally:
        call('b', shop.root + '/tokens/' + issued['token']['id'], method='DELETE', expected=204)
    person, status = queued(shop, None, sql, hold_writes,
                            lambda: revise(person, branchId=shop.other, teamId=None),
                            lambda: receive(payroll, first, None))
    require(status == 404 and not call('b', projects)['items'], 'Queued replay rechecks current applicant and branch')
    person = revise(person, branchId=shop.branch, active=False)
    receive(payroll, first, 404)
    person = revise(person, active=True)
    receiver = revise(shop.lead, branchId=shop.other, teamId=None)
    receive(payroll, first, 404)
    receive(projects, first, 404)
    revise(receiver, branchId=shop.branch)
    require(receive(projects, first) == project_receipt, 'Fresh access reopens the existing receipt')
    record('2025-01-03T08:00:00Z', '2025-01-03T08:00:00.0000001Z', 'Travel')
    second = submit()
    decide(second)
    shop.allow(PAY, *PROJECT)
    for path, prior in ((payroll, pay), (projects, project_receipt)):
        successor = check_suspension(second, first['id']) if path == payroll else receive(path, second)
        require(successor['receiptId'] != prior['receiptId'] and receive(path, first) == prior and
                receive(path, second) == successor and call('b', path + '?after=' + first['id'])['items'][0]['previousId']
                == first['id'], 'A successor replaces the preceding approval while both receipts remain stable')

    key = str(UUID(second['id']))
    result = sql(f"""SELECT p.work, p.travel, jsonb_array_length(j.lines),
        (SELECT count(DISTINCT l->>'ProjectId') FROM jsonb_array_elements(j.lines) l),
        (SELECT sum((l->>'Ticks')::bigint) FROM jsonb_array_elements(j.lines) l),
        (SELECT sum((l->>'Ticks')::bigint) FROM jsonb_array_elements(j.lines) l WHERE (l->>'Billable')::boolean),
        (SELECT count(*) FROM time_tracking.period_ack WHERE period_id='{key}')
        FROM payroll.period_receipt p JOIN projects.period_receipt j USING (tenant_id,company_id,period_id)
        WHERE p.period_id='{key}'""")
    require(result.stdout.strip() == '72000000000|1|2|2|45000000000|27000000000|2',
            'Stored successor has 120 work minutes, one travel tick and 75 assigned minutes including 45 billable')
    require(sql(f"""SELECT count(*)
        FROM time_tracking.period_transfer_seal_pin s JOIN time_tracking.period_projection p
            USING (tenant_id,company_id,period_id,recipient,series_id,source_key,contract_version,payload_key)
        JOIN time_tracking.period_transfer_approval_pin d USING (tenant_id,company_id,period_id,recipient,source_key)
        JOIN time_tracking.period_delivery l USING (tenant_id,company_id,period_id,recipient,branch_id,employee_id,
            applicant_id,applicant_membership_id,month,version,source_key)
        JOIN time_tracking.period_transfer_receipt_pin r USING (tenant_id,company_id,period_id,recipient)
        JOIN time_tracking.period_ack k USING (tenant_id,company_id,period_id,recipient,receipt_id)
        JOIN time_tracking.period_decision a ON (a.tenant_id,a.company_id,a.period_id,a.request_id)=
            (d.tenant_id,d.company_id,d.period_id,d.approval_request_id) AND a.approved
        WHERE s.period_id='{key}' AND d.previous_id IS NOT DISTINCT FROM l.previous_id""").stdout.strip()=='2',
        'Actual approved HTTP successor and both ACKs retain the exact metadata-only seal, route and receipt pins')
    require(sql("""SELECT time_tracking.period_transfer_metadata_grants_ok()
        AND NOT has_any_column_privilege(current_user,'time_tracking.period_transfer_seal_pin','SELECT')
        AND NOT has_any_column_privilege(current_user,'time_tracking.period_transfer_approval_pin','SELECT')
        AND NOT has_any_column_privilege(current_user,'time_tracking.period_transfer_receipt_pin','SELECT')""",
        'craftos_host_runtime').stdout.strip()=='t', 'Transfer metadata pins remain runtime write-only; no new history read')

    require(sql("""SELECT time_tracking.period_handoff_grants_ok() AND payroll.period_receipt_grants_ok()
        AND projects.period_receipt_grants_ok(), NOT has_any_column_privilege(current_user,
        'time_tracking.period_source','SELECT'), (SELECT count(*) FROM payroll.period_receipt),
        (SELECT count(*) FROM projects.period_receipt), (SELECT count(*) FROM time_tracking.period_delivery)""",
        'craftos_host_runtime').stdout.strip() == 't|t|0|0|0', 'No raw monthly source or unscoped receipt reader')

    record('2025-02-04T08:00:00Z', '2025-02-04T09:00:00Z')
    decide(submit('2025-02'))
    shop.allow(PAY, *PROJECT)
    rights = call('b', shop.root + '/workspace')
    require(rights['payrollPeriods'] and rights['projectPeriods'] and not rights['ownTimes'],
            'The signed-in browser can receive both destinations without personal time rights')
    return scope, tuple(sensitive)

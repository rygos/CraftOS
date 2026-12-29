"""Online selection across two projects and customers, using the mobile_orders_smoke lab."""
from concurrent.futures import ThreadPoolExecutor
import time
from uuid import UUID, uuid4


def verify_mobile_index(shop, user, person, mobile, read, send, command, require, sql, hold_writes,
                        other_user, other_access, other_person):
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
    require(read(url=detail + '/labels-v1') == {
        'schemaVersion': 1, 'projectRevision': state['revision'], 'assignment': refs | selected | {'allocationRevision': 1},
        'customer': {'name': 'Werkstatt B', 'revision': 1}, 'site': {'name': 'Halle B', 'revision': 1}},
        'A different assigned customer and site return only their own exact labels')
    archive = shop.root + '/crm/properties/' + site + '/archive'
    shop.call('a', archive, method='PUT', body={'revision': 1, 'archived': True})
    read(404, url=detail)
    require(read(404, url=detail + '/labels-v1') is None, 'Inactive or restricted second-customer site exposes no labels')
    read(404, url=mobile + '?after=' + key)
    require(read(url=mobile) == original, 'Skipping a full batch of archived sites preserves the other customer')
    shop.call('a', archive, method='PUT', body={'revision': 2, 'archived': False})
    require(read(url=mobile) == first, 'The current active site is checked again')
    change(site={'propertyId': site, 'readers': [owner]})
    read(404, url=detail)
    read(404, url=mobile + '?after=' + key)
    require(read(url=mobile) == original, 'A changed project and restricted site cannot supply a cursor or detail')


    # Deterministic UUID order: 25 visible keys, a long hidden block, then five visible keys.
    # Copy only synthetic fixture rows in the existing disposable test database. The actual
    # selection and subsequent withdrawal use the regular HTTP session and runtime role.
    tenant = shop.root[1:]
    visible_id = original['items'][0]['assignmentId']
    sql(f"""
        BEGIN;
        CREATE TEMP TABLE mobile_index_gap ON COMMIT DROP AS
        SELECT n, ('00000000-0000-4000-8100-' || lpad(n::text, 12, '0'))::uuid gid,
               gen_random_uuid() aid,
               CASE WHEN n <= 25 OR n > 106 THEN '{visible_id}'::uuid ELSE '{key}'::uuid END src,
               CASE WHEN n=112 THEN date_trunc('minute', clock_timestamp()) - interval '31 minutes'
                    ELSE timestamptz '2031-02-05 07:00:00+00' + (n-1)/16 * interval '1 day' + (n-1)%16 * interval '30 minutes'
               END AS start
        FROM generate_series(1,112) n;
        INSERT INTO scheduling.appointment
        SELECT (jsonb_populate_record(a, jsonb_build_object('id', f.aid, 'series_id', gen_random_uuid(),
                 'original_day', (f.start AT TIME ZONE 'Europe/Berlin')::date,
                 'start_utc', f.start, 'end_utc', f.start + interval '30 minutes',
                 'content', a.content || jsonb_build_object('Day', to_char(f.start AT TIME ZONE 'Europe/Berlin','YYYY-MM-DD'),
                     'At', to_char(f.start AT TIME ZONE 'Europe/Berlin','HH24:MI'), 'Minutes', 30)))).*
        FROM mobile_index_gap f JOIN scheduling.mobile_order_assignment r ON r.id=f.src AND r.tenant_id='{tenant}'
          JOIN scheduling.appointment a ON a.tenant_id=r.tenant_id AND a.company_id=r.company_id
            AND a.id=r.appointment_id AND a.revision=r.allocation_revision;
        INSERT INTO scheduling.allocation
        SELECT (jsonb_populate_record(a,jsonb_build_object('appointment_id',f.aid))).*
        FROM mobile_index_gap f JOIN scheduling.mobile_order_assignment r ON r.id=f.src AND r.tenant_id='{tenant}'
          JOIN scheduling.allocation a ON a.tenant_id=r.tenant_id AND a.company_id=r.company_id
            AND a.appointment_id=r.appointment_id AND a.revision=r.allocation_revision;
        INSERT INTO scheduling.mobile_order_assignment
        SELECT (jsonb_populate_record(r,jsonb_build_object('appointment_id',f.aid,'id',f.gid,
            'request_id',gen_random_uuid(),'revision',1,'previous_revision',NULL))).*
        FROM mobile_index_gap f JOIN scheduling.mobile_order_assignment r ON r.id=f.src AND r.tenant_id='{tenant}';
        COMMIT;
        """)
    def gap_id(n):
        return f'00000000-0000-4000-8100-{n:012d}'

    expected = [gap_id(n) for n in list(range(1, 26)) + list(range(107, 112))] + [visible_id]
    def check_gap(ids):
        start = read(url=mobile)
        require([i['assignmentId'] for i in start['items']] == ids[:25] and start['next'] == ids[24],
                'Gap first page must count only visible assignments')
        end = read(url=mobile + '?after=' + start['next'])
        require([i['assignmentId'] for i in end['items']] == ids[25:] and end['next'] is None,
                'Gap suffix must remain reachable without duplicates')

    check_gap(expected)
    # The extra synthetic copy pins the same valid current project/person but
    # its actual PostgreSQL UTC booking end is already before the server now.
    # It must never enter either the snapshot callback or the public cursor.
    read(404, url=mobile + '/' + gap_id(112))
    read(404, url=mobile + '?after=' + gap_id(112))
    require(sql(f"""SELECT count(*) FROM scheduling.appointment a JOIN scheduling.mobile_order_assignment r
        ON a.tenant_id=r.tenant_id AND a.company_id=r.company_id AND a.id=r.appointment_id
        AND a.revision=r.allocation_revision WHERE r.tenant_id='{tenant}' AND r.id='{gap_id(112)}'
        AND a.end_utc<clock_timestamp()""").stdout.strip() == '1',
        'A real expired synthetic appointment cannot be selected as detail or cursor')
    stale = expected[24]
    appointment = sql(f"SELECT appointment_id FROM scheduling.mobile_order_assignment WHERE tenant_id='{tenant}' AND id='{stale}'").stdout.strip()
    project_id = sql(f"SELECT project_id FROM scheduling.mobile_order_assignment WHERE tenant_id='{tenant}' AND id='{stale}'").stdout.strip()
    plan_lock = UUID(tenant).hex + '/' + UUID(project_id).hex
    with ThreadPoolExecutor(4) as pool:
        with hold_writes(plan_lock, project=True):
            listed = pool.submit(read, url=mobile)
            detailed = pool.submit(read, 404, url=mobile + '/' + stale)
            cursor = pool.submit(read, 404, url=mobile + '?after=' + stale)
            labeled = pool.submit(read, 404, url=mobile + '/' + stale + '/labels-v1')
            deadline = time.monotonic() + 10
            while time.monotonic() < deadline:
                waiting = sql("SELECT count(*) FROM pg_locks WHERE locktype='advisory' AND NOT granted "
                              f"AND classid=hashtext('craftos.project_plan')::oid AND objid=hashtext('{plan_lock}')::oid")
                if waiting.stdout.strip() == '4':
                    break
                time.sleep(.05)
            else:
                raise RuntimeError('Expected all four mobile requests to wait after discovery')
            require(send({'id': appointment}, {'requestId': str(uuid4()), 'revision': 1,
                        'branchId': shop.branch, 'withdraw': True}) == {'revision': 2, 'withdrawn': True},
                    'Withdrawal of a deterministic boundary assignment during lookup')
        page = listed.result()
        detailed.result()
        cursor.result()
        require(labeled.result() is None, 'Held label lookup sees actual withdrawal after discovery and emits no labels')
    remaining = [i for i in expected if i != stale]
    require([i['assignmentId'] for i in page['items']] == remaining[:25] and page['next'] == remaining[24],
            'Final combined check must remove the withdrawn hit and refill the page')
    read(404, url=mobile + '/' + stale)
    read(404, url=mobile + '?after=' + stale)
    read(404, url=mobile + '?after=' + gap_id(26))
    check_gap(remaining)


    # A separate genuinely assigned personal account, distinct customer and
    # site. Existing primary index/cursor counts are unaffected.
    second_customer = shop.post(customers, {'requestId': str(uuid4()), 'customer': {
        'number': 'K-425C', 'kind': 'business', 'name': 'Werkstatt C'}}, 201)['customer']['id']
    second_home = shop.root + '/projects/customers/' + second_customer
    second_project = shop.post(second_home + '/projects', {'companyId': shop.company, 'number': 'P-425C', 'name': 'C'})['id']
    second_file = second_home + '/projects/' + second_project + '/file'
    second_state = shop.call('a', second_file)

    def revise(**values):
        nonlocal second_state
        second_state = shop.post(second_file, {'revision': second_state['revision']} | values)

    second_site = shop.post(customers + '/' + second_customer + '/properties',
                            {'number': 'C-425', 'name': 'Halle C'})['property']['id']
    second_order = shop.post(second_home + '/orders', {'companyId': shop.company, 'number': 'C-425', 'title': 'Montage C'})
    revise(phase={'title': 'C'})
    revise(order={'orderId': second_order['id'], 'responsibleId': owner})
    revise(site={'propertyId': second_site, 'readers': []})
    revise(package={'title': 'Werk C', 'trade': 'Bau', 'orderId': second_order['id'], 'siteId': second_site,
                    'responsibleId': owner, 'start': '2031-02-01', 'end': '2031-04-30', 'done': False})
    second_package = second_state['packages'][0]['id']
    revise(task={'kind': 'task', 'title': 'Montage C', 'phaseId': second_state['schedule']['phases'][0]['id'],
                 'packageId': second_package, 'responsibleId': other_user, 'earliest': '2031-02-01',
                 'days': 1, 'predecessors': [], 'steps': [], 'done': False})
    second_refs = {'taskId': second_state['schedule']['items'][0]['task']['id'], 'packageId': second_package,
                   'orderId': second_order['id'], 'siteId': second_site}
    row = shop.reserve(shop.work(other_person), shop.window('2031-02-20', '08:00'))
    grant = command(row, second_refs, account=other_user)
    grant['link'].update(customerId=second_customer, projectId=second_project, projectRevision=second_state['revision'])
    send(row, grant, employee=other_person['id'])
    personal = read(token=other_access, url=mobile)
    require(len(personal['items']) == 1 and personal['items'][0]['orderNumber'] == 'C-425',
            'Second real personal account sees only its explicit booking')
    own = personal['items'][0]
    own_path = mobile + '/' + own['assignmentId'] + '/labels-v1'
    expected = {'schemaVersion': 1, 'projectRevision': second_state['revision'],
                'assignment': second_refs | own | {'allocationRevision': row['revision']},
                'customer': {'name': 'Werkstatt C', 'revision': 1}, 'site': {'name': 'Halle C', 'revision': 1}}
    require(read(token=other_access, url=own_path) == expected
            and read(404, url=own_path) is None
            and read(404, token=other_access, url=mobile + '/' + original['items'][0]['assignmentId'] + '/labels-v1') is None,
            'Separate real personal sessions obtain only their own assigned customer and site labels')
    customer_archive = customers + '/' + second_customer + '/archive'
    shop.call('a', customer_archive, method='PUT', body={'revision': 1, 'archived': True})
    require(read(404, token=other_access, url=own_path) is None, 'Archived customer exposes no assigned labels')
    shop.call('a', customer_archive, method='PUT', body={'revision': 2, 'archived': False})
    require(read(token=other_access, url=own_path) == expected | {'customer': {'name': 'Werkstatt C', 'revision': 3}},
            'Restored active customer is observed with its exact new revision')

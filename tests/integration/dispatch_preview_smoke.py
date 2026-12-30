"""P06 #486. Only the existing synthetic Host fixture and its disposable PostgreSQL."""
from concurrent.futures import ThreadPoolExecutor
import time
from uuid import uuid4


def verify_head(sql, require, tenant, shop, crew, person, members, dispatcher, link):
    runtime = 'craftos_host_runtime'
    view = 'scheduling.mobile_dispatch_head'
    table = 'scheduling.mobile_order_assignment'
    context = dict(tenant_id=tenant, company_id=shop.company, actor_id=dispatcher,
                   membership_id=members[dispatcher], operation='scheduling.read', mobile_action='dispatch-preview',
                   mobile_branch=shop.branch, mobile_employee=person['id'], mobile_appointment=crew['id'],
                   mobile_staff_version=person['revision'], mobile_target=link['userId'],
                   mobile_member=members[link['userId']], mobile_allocation=crew['revision'], mobile_team=shop.team,
                   mobile_customer=link['customerId'], mobile_project=link['projectId'],
                   mobile_project_version=link['projectRevision'], mobile_task=link['taskId'],
                   mobile_package=link['packageId'], mobile_order=link['orderId'], mobile_site=link['siteId'])

    def probe(query, *, denied=False, **changes):
        scope = ''.join(f"SET LOCAL craftos.{key} = '{value}';" for key, value in (context | changes).items())
        result = sql(f'BEGIN;{scope}{query};ROLLBACK', runtime, allow_error=denied)
        if denied:
            return result.returncode != 0 and ('permission denied' in result.stderr or 'row-level security' in result.stderr)
        return result.stdout.splitlines()[-2]

    latest = f"SELECT revision,withdrawn,matches_selected FROM {view} ORDER BY revision"
    count = f'SELECT count(*) FROM {view}'
    require(sql(count, runtime).stdout.strip() == '0' and probe(latest) == '3|f|t'
            and probe(count) == '1' and probe(count + ' WHERE revision < 3') == '0'
            and probe(f'SELECT count(id) FROM {table}') == '0',
            'A single real stream head, no prior revision by predicate and no runtime journal access in preview')
    require(all(probe(count, **{key: ''}) == '0' for key in context)
            and all(probe(count, **{key: uuid4()}) == '0' for key in
                    ('tenant_id', 'company_id', 'mobile_branch', 'mobile_employee', 'mobile_appointment'))
            and probe(count, mobile_action='assign') == '0' and probe(count, operation='scheduling.edit') == '0',
            'All view inputs are required and the five stream dimensions are exact')
    require(all(probe(latest, **{key: uuid4()}) == '3|f|f' for key in
                ('mobile_team', 'mobile_target', 'mobile_member', 'mobile_customer', 'mobile_project',
                 'mobile_task', 'mobile_package', 'mobile_order', 'mobile_site'))
            and all(probe(latest, **{key: 999}) == '3|f|f' for key in
                    ('mobile_staff_version', 'mobile_allocation', 'mobile_project_version')),
            'A mismatched selection preserves only the current revision and a negative match')
    insert = f"""INSERT INTO {table}
        (tenant_id,company_id,branch_id,appointment_id,employee_id,revision,previous_revision,id,
         request_id,withdrawn,allocation_revision,team_id,employee_revision,user_id,membership_id,
         customer_id,project_id,project_revision,task_id,package_id,order_id,site_id,actor_id,actor_membership_id,occurred_at)
        VALUES ('{tenant}','{shop.company}','{shop.branch}','{crew["id"]}','{person["id"]}',4,3,'{uuid4()}',
                '{uuid4()}',false,{crew["revision"]},'{shop.team}',{person["revision"]},'{link["userId"]}',
                '{members[link["userId"]]}','{link["customerId"]}','{link["projectId"]}',{link["projectRevision"]},
                '{link["taskId"]}','{link["packageId"]}','{link["orderId"]}','{link["siteId"]}',
                '{dispatcher}','{members[dispatcher]}',now())"""
    require(probe(insert, denied=True) and probe(f'SELECT actor_id FROM {table}', denied=True)
            and sql(f"SELECT string_agg(attname,',' ORDER BY attnum) FROM pg_attribute "
                    f"WHERE attrelid='{view}'::regclass AND attnum>0", runtime).stdout.strip()
            == 'revision,withdrawn,matches_selected'
            and all(sql(stmt, runtime, allow_error=True).returncode for stmt in
                    (f'SELECT id FROM {view}', f'UPDATE {view} SET revision=1', f'DELETE FROM {view}',
                     f'INSERT INTO {view} VALUES (4,false,true)')),
            'Preview cannot append, access audit/hidden fields or write through the view')
    # These negative cases run only inside the owned disposable fixture. No transaction
    # exposing a weakened role, ACL or FORCE setting is ever committed.
    for label, mutation in (
            ('FORCE RLS', f'ALTER TABLE {table} NO FORCE ROW LEVEL SECURITY'),
            ('owner LOGIN', 'ALTER ROLE craftos_scheduling_owner LOGIN'),
            ('owner BYPASSRLS', 'ALTER ROLE craftos_scheduling_owner BYPASSRLS'),
            ('relation ACL', f'GRANT SELECT ON {view} TO {runtime}'),
            ('column grant option', f'GRANT SELECT (revision) ON {view} TO {runtime} WITH GRANT OPTION')):
        result = sql(f'BEGIN;{mutation};SET LOCAL ROLE {runtime};'
                     'SELECT scheduling.mobile_orders_grants_ok() IS TRUE;ROLLBACK')
        require(result.stdout.splitlines()[-2] == 'f' and
                sql('SELECT scheduling.mobile_orders_grants_ok()', runtime).stdout.strip() == 't',
                'Runtime rejects drift and recovers after rollback: ' + label)
    for mutation in (f'ALTER VIEW {view} SET (security_invoker=true)',
                     f'ALTER VIEW {view} SET (security_barrier=false)',
                     f'REVOKE SELECT (revision) ON {view} FROM {runtime}',
                     f'ALTER POLICY mobile_preview_owner ON {table} USING (false)',
                     f'DROP POLICY mobile_preview_owner ON {table}',
                     f'CREATE OR REPLACE VIEW {view} WITH (security_barrier=true, security_invoker=false) AS '
                     f'SELECT revision, withdrawn, false AS matches_selected FROM {table} WHERE false',
                     f'DROP VIEW {view}'):
        result = sql(f'BEGIN;{mutation};SELECT scheduling.mobile_orders_grants_ok() IS TRUE;ROLLBACK')
        require(result.stdout.splitlines()[-2] == 'f', 'Readiness detects rolled-back dispatch projection drift')


def verify_preview_drift(sql, require, hold_writes, preview):
    # The synthetic Host is the only reader. Queue its actual GET behind DDL in another
    # connection. A private, unrelated test key lets us prove overlap without a timed sleep.
    view = 'scheduling.mobile_dispatch_head'
    table = 'scheduling.mobile_order_assignment'
    runtime = 'craftos_host_runtime'
    owner = 'craftos_scheduling_owner'
    guard = 'SELECT scheduling.mobile_orders_grants_ok() IS TRUE'
    require(sql(guard, runtime).stdout.strip() == 't', 'Intact projection before controlled DDL')
    original = preview()
    require(original['candidates'][0]['headRevision'] == 1, 'Previously assigned stream before DDL')

    def ddl(statement):
        sql(f"BEGIN;SET LOCAL ROLE {owner};SET LOCAL lock_timeout='8s';{statement};COMMIT")

    def wait_for(predicate):
        end = time.monotonic() + 3
        while time.monotonic() < end:
            if sql(f'SELECT EXISTS (SELECT FROM pg_locks l WHERE NOT granted AND {predicate})').stdout.strip() == 't':
                return
            time.sleep(.025)
        raise RuntimeError('Missing expected blocked session in the dispatch DDL test')

    # Capture only the already verified, static migration definitions in this disposable database.
    definition = sql(f"SELECT pg_get_viewdef('{view}'::regclass, false)").stdout.strip()
    predicate = sql(f"SELECT pg_get_expr(polqual,polrelid,false) FROM pg_policy WHERE polrelid='{table}'::regclass "
                    "AND polname='mobile_preview_owner'").stdout.strip()
    options = 'WITH (security_barrier=true, security_invoker=false)'
    replace = f'CREATE OR REPLACE VIEW {view} {options} AS '
    policy = f'ALTER POLICY mobile_preview_owner ON {table} USING '
    for relation, change, restore in (
            (view, replace + 'SELECT 1::bigint AS revision, false AS withdrawn, false AS matches_selected WHERE false',
             replace + definition),
            (table, policy + '(false)', policy + f'({predicate})')):
        key = uuid4().hex + '/' + uuid4().hex
        try:
            with ThreadPoolExecutor(2) as pool:
                with hold_writes(key):
                    writer = pool.submit(ddl, change + ";SELECT pg_advisory_xact_lock("
                                         f"hashtext('craftos.personnel'),hashtext('{key}'))")
                    wait_for("locktype='advisory' AND classid=hashtext('craftos.personnel')::oid "
                             f"AND objid=hashtext('{key}')::oid")
                    reader = pool.submit(preview, status=503)
                    wait_for(f"locktype='relation' AND relation='{relation}'::regclass AND mode='AccessShareLock' "
                             "AND pid IN (SELECT pid FROM pg_stat_activity WHERE usename='craftos_host_runtime' "
                             "AND query LIKE '%mobile_dispatch_head%' AND query LIKE '%mobile_orders_grants_ok%')")
                writer.result()
                require(reader.result() is None and sql(guard, runtime).stdout.strip() == 'f',
                        'Waiting GET rejects empty results after concurrent DDL on ' + relation)
        finally:
            ddl(restore)
        require(sql(guard, runtime).stdout.strip() == 't' and preview() == original,
                'Restored exact contract and original head after ' + relation)

    ddl(f'ALTER VIEW {view} RENAME TO hidden_dispatch_head')
    try:
        require(preview(status=503) is None, 'Missing projection never becomes a revision-zero response')
    finally:
        ddl('ALTER VIEW scheduling.hidden_dispatch_head RENAME TO mobile_dispatch_head')
    require(preview() == original, 'Original stream still intact after missing-view probe')


def restored_heads(query, database):
    # The recovery fixture already owns both disposable DBs. Return hashes and booleans only.
    return query(database, """
        BEGIN;
        SELECT count(*), encode(sha256(convert_to(string_agg(to_jsonb(a)::text, '' ORDER BY id), 'UTF8')), 'hex')
        FROM scheduling.mobile_order_assignment a;
        DO $proof$
        DECLARE
            h scheduling.mobile_order_assignment%ROWTYPE;
        BEGIN
            SELECT * INTO STRICT h FROM scheduling.mobile_order_assignment a
            WHERE revision >= 3 AND NOT withdrawn AND NOT EXISTS (
                SELECT FROM scheduling.mobile_order_assignment later
                WHERE (later.tenant_id,later.company_id,later.branch_id,later.appointment_id,later.employee_id)
                    = (a.tenant_id,a.company_id,a.branch_id,a.appointment_id,a.employee_id)
                    AND later.revision > a.revision)
            ORDER BY revision DESC, id LIMIT 1;
            PERFORM set_config('craftos.operation','scheduling.read',true),
                set_config('craftos.mobile_action','dispatch-preview',true),
                set_config('craftos.tenant_id',h.tenant_id::text,true),
                set_config('craftos.company_id',h.company_id::text,true),
                set_config('craftos.actor_id',h.actor_id::text,true),
                set_config('craftos.membership_id',h.actor_membership_id::text,true),
                set_config('craftos.mobile_branch',h.branch_id::text,true),
                set_config('craftos.mobile_employee',h.employee_id::text,true),
                set_config('craftos.mobile_appointment',h.appointment_id::text,true),
                set_config('craftos.mobile_staff_version',h.employee_revision::text,true),
                set_config('craftos.mobile_target',h.user_id::text,true),
                set_config('craftos.mobile_member',h.membership_id::text,true),
                set_config('craftos.mobile_allocation',h.allocation_revision::text,true),
                set_config('craftos.mobile_team',coalesce(h.team_id::text,'direct'),true),
                set_config('craftos.mobile_customer',h.customer_id::text,true),
                set_config('craftos.mobile_project',h.project_id::text,true),
                set_config('craftos.mobile_project_version',h.project_revision::text,true),
                set_config('craftos.mobile_task',h.task_id::text,true),
                set_config('craftos.mobile_package',h.package_id::text,true),
                set_config('craftos.mobile_order',h.order_id::text,true),
                set_config('craftos.mobile_site',h.site_id::text,true),
                set_config('proof.revision',h.revision::text,true);
        END $proof$;
        SET LOCAL ROLE craftos_host_runtime;
        SELECT scheduling.mobile_orders_grants_ok() AND count(*) = 1
            AND bool_and(revision = current_setting('proof.revision')::bigint AND matches_selected AND NOT withdrawn)
            AND NOT EXISTS (SELECT id FROM scheduling.mobile_order_assignment)
        FROM scheduling.mobile_dispatch_head;
        ROLLBACK;
    """)

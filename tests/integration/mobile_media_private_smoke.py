"""Module-local disposable PostgreSQL fixture for the *inert* media ledger.
No device, assignment authorization, object service, runtime mobile write or
portable export is proven here. Admin inserts synthetic offline rows solely to
exercise DB constraints, ordinary role isolation and full installation restore.
"""
from hashlib import sha256
import os
from pathlib import Path
import re
import tempfile
from uuid import uuid4

PNG = bytes.fromhex('89504e470d0a1a0a0000000d49484452000000010000000108000000003a7e9b55'
                    '0000000a49444154789c63a8070000810080d394534a0000000049454e44ae426082')
DIGEST = sha256(PNG).hexdigest()
RUNTIME = 'craftos_host_runtime'


def ids():
    return {name: str(uuid4()) for name in (
        'tenant', 'company', 'branch', 'actor', 'member', 'employee', 'appointment', 'team',
        'assignment', 'customer', 'project', 'task', 'package', 'order', 'site', 'device',
        'media', 'document', 'version', 'link')}


def scoped(row, operation, statement, *, team=True, actor=None, member=None, tenant=None):
    return f"""BEGIN;
        SET LOCAL craftos.tenant_id='{tenant or row['tenant']}';
        SET LOCAL craftos.actor_id='{actor or row['actor']}';
        SET LOCAL craftos.membership_id='{member or row['member']}';
        SET LOCAL craftos.operation='{operation}'; SET LOCAL craftos.dms_team='{'yes' if team else 'no'}';
        {statement}; COMMIT;"""


def generic_seed(sql):
    row = ids()
    sql(scoped(row, 'dms.add', f"""
        INSERT INTO documents.document_record(tenant_id,id,customer_id,property_id,project_id,actor_id,owner_membership_id,team,title,created_at,revision,incoming)
        VALUES ('{row['tenant']}','{row['document']}','{row['customer']}','{row['site']}','{row['project']}','{row['actor']}','{row['member']}',true,'Synthetic generic',clock_timestamp(),1,false);
        INSERT INTO documents.file_version(tenant_id,id,document_id,version,file_name,format,size,digest,state,actor_id,created_at)
        VALUES ('{row['tenant']}','{row['version']}','{row['document']}',1,'synthetic.png','png',{len(PNG)},'{DIGEST}','pending','{row['actor']}',clock_timestamp());
        INSERT INTO documents.quarantine(tenant_id,version_id,content) VALUES ('{row['tenant']}','{row['version']}',decode('{PNG.hex()}','hex'))
    """), role=RUNTIME)
    sql(scoped(row, 'dms.scan', f"""
        UPDATE documents.file_version SET state='ready',checked_at=clock_timestamp() WHERE tenant_id='{row['tenant']}' AND id='{row['version']}';
        UPDATE documents.quarantine SET content=NULL WHERE tenant_id='{row['tenant']}' AND version_id='{row['version']}';
        INSERT INTO documents.file_index(tenant_id,version_id,subject,released_at) VALUES ('{row['tenant']}','{row['version']}','Synthetic generic',clock_timestamp())
    """), role=RUNTIME)
    return row


def generic_visible(sql, require, row):
    for actor, member in ((row['actor'], row['member']), (str(uuid4()), str(uuid4()))):
        result = sql(scoped(row, 'dms.read', f"""
            SELECT count(*) FROM documents.document_record WHERE tenant_id='{row['tenant']}' AND id='{row['document']}';
            SELECT count(*) FROM documents.file_version WHERE tenant_id='{row['tenant']}' AND id='{row['version']}';
            SELECT count(*) FROM documents.file_index WHERE tenant_id='{row['tenant']}' AND version_id='{row['version']}'
        """, actor=actor, member=member), role=RUNTIME).stdout.splitlines()
        require(result.count('1') == 3, 'Existing generic owner/team DMS ready document and index remain visible')


def object_path(row):
    return f"library/{row['tenant']}/{row['document']}/{row['version']}"


def receipt_sql(row, *, path=None):
    return f"""INSERT INTO documents.mobile_media_receipt(tenant_id,link_id,document_id,version_id,version,digest,object_path,committed_at)
        VALUES ('{row['tenant']}','{row['link']}','{row['document']}','{row['version']}',1,'{DIGEST}','{path or object_path(row)}',clock_timestamp())"""


def private_seed_sql(row, *, ready=True, wrong_path=False, missing_root=False,
                     state=None, retain_quarantine=True):
    path = f"library/{row['tenant']}/{row['document']}/{uuid4()}" if wrong_path else object_path(row)
    create = f"""BEGIN;
        INSERT INTO documents.mobile_media_reservation(tenant_id,link_id,company_id,branch_id,actor_id,membership_id,employee_id,employee_revision,
            appointment_id,allocation_revision,team_id,assignment_id,assignment_revision,customer_id,project_id,project_revision,task_id,package_id,order_id,site_id,
            device_id,capture_revision,captured_at,media_id,original_revision,format,size,digest,document_id,version_id,version,object_path,reserved_at)
        VALUES ('{row['tenant']}','{row['link']}','{row['company']}','{row['branch']}','{row['actor']}','{row['member']}','{row['employee']}',2,
            '{row['appointment']}',3,'{row['team']}','{row['assignment']}',4,'{row['customer']}','{row['project']}',5,'{row['task']}','{row['package']}','{row['order']}','{row['site']}',
            '{row['device']}',2,CURRENT_TIMESTAMP,'{row['media']}',1,'png',{len(PNG)},'{DIGEST}','{row['document']}','{row['version']}',1,'{path}',CURRENT_TIMESTAMP);"""
    if missing_root:
        return create + ' COMMIT;'
    state = state or ('ready' if ready else 'pending')
    assert state in ('ready', 'pending', 'unavailable', 'rejected')
    check = 'clock_timestamp()' if state in ('ready', 'rejected') else 'NULL'
    content = 'NULL' if state == 'ready' or not retain_quarantine else f"decode('{PNG.hex()}','hex')"
    create += f"""
        INSERT INTO documents.document_record(tenant_id,id,customer_id,property_id,project_id,actor_id,owner_membership_id,team,title,created_at,revision,incoming,mobile_reservation_id)
        VALUES ('{row['tenant']}','{row['document']}','{row['customer']}','{row['site']}','{row['project']}','{row['actor']}','{row['member']}',false,'Synthetic private',clock_timestamp(),1,false,'{row['link']}');
        INSERT INTO documents.file_version(tenant_id,id,document_id,version,file_name,format,size,digest,state,checked_at,actor_id,created_at)
        VALUES ('{row['tenant']}','{row['version']}','{row['document']}',1,'synthetic.png','png',{len(PNG)},'{DIGEST}','{state}',{check},'{row['actor']}',CURRENT_TIMESTAMP);
        INSERT INTO documents.quarantine(tenant_id,version_id,content) VALUES ('{row['tenant']}','{row['version']}',{content});"""
    # Align creation order exactly for the positive synthetic case.
    create = create.replace("false,'Synthetic private',clock_timestamp(),1", "false,'Synthetic private',CURRENT_TIMESTAMP,1")
    if state == 'ready':
        create += f"""INSERT INTO documents.file_index(tenant_id,version_id,subject,released_at)
                VALUES ('{row['tenant']}','{row['version']}','Synthetic private',clock_timestamp());"""
    return create + ' COMMIT;'


def private_hidden(sql, require, row):
    statements = [f"SELECT count(*) FROM documents.document_record WHERE tenant_id='{row['tenant']}' AND id='{row['document']}'",
                  *[f"SELECT count(*) FROM documents.{table} WHERE tenant_id='{row['tenant']}' AND {column}='{row[key]}'"
                    for table, column, key in [('file_version','id','version'), ('quarantine','version_id','version'),
                        ('file_index','version_id','version'), ('review_notice','document_id','document'),
                        ('recognized_text','version_id','version'), ('search_segment','version_id','version')]]]
    for operation in ('dms.read', 'dms.add', 'dms.scan', 'dms.classify', 'dms.complete', 'dms.mobile.link'):
        for actor, member, tenant in ((row['actor'], row['member'], row['tenant']),
            (str(uuid4()), str(uuid4()), row['tenant']), (row['actor'], row['member'], str(uuid4()))):
            result = sql(scoped(row, operation, ';'.join(statements), actor=actor, member=member, tenant=tenant), role=RUNTIME).stdout.splitlines()
            require(result.count('0') == len(statements), 'Private origin and DMS descendants are concealed across ordinary and unactivated scopes')
    for table in ('mobile_media_reservation', 'mobile_media_receipt'):
        require(sql(scoped(row, 'dms.read', f'SELECT count(*) FROM documents.{table}'), role=RUNTIME, allow_error=True).returncode != 0,
                'Runtime has no direct private media ledger privilege')


def verify_media_readiness(sql, require):
    # The caller may use the existing runtime connection on fresh, upgraded,
    # or independently restored disposable databases. No business scope is set.
    # Check the current transaction, not cumulative statistics from other sessions.
    observed = sql("""
        BEGIN READ ONLY;
        SELECT current_user = 'craftos_host_runtime' AND current_user = session_user
            AND current_setting('track_counts')::boolean;
        SELECT documents.mobile_media_private_ok();
        SELECT NOT EXISTS (SELECT FROM pg_stat_xact_user_tables
            WHERE seq_scan > 0 OR idx_scan > 0 OR n_tup_ins > 0 OR n_tup_upd > 0 OR n_tup_del > 0);
        ROLLBACK;
    """, role=RUNTIME).stdout.splitlines()
    require(observed.count('t') == 3, 'Runtime readiness succeeds without scanning user tables')
    require(sql("""
        SELECT has_schema_privilege('craftos_host_runtime','documents','USAGE')
            AND has_function_privilege('craftos_host_runtime','documents.mobile_media_private_ok()','EXECUTE')
            AND NOT has_function_privilege('craftos_host_runtime','documents.mobile_media_private_ok()','EXECUTE WITH GRANT OPTION')
            AND NOT has_function_privilege('craftos_host_runtime','documents.check_mobile_media_receipt()','EXECUTE')
            AND NOT has_function_privilege('craftos_host_migrator','documents.mobile_media_private_ok()','EXECUTE')
            AND NOT has_function_privilege('craftos_host_migrator','documents.check_mobile_media_receipt()','EXECUTE')
    """).stdout.strip() == 't', 'Exact runtime metadata privilege is non-grantable; trigger and unrelated direct role denied')
    require(sql("""
        SELECT count(*) = 2 AND bool_and(
            p.proowner = 'craftos_documents_owner'::regrole AND NOT p.prosecdef
            AND NOT p.proretset AND p.pronargs = 0
            AND CASE WHEN p.proname='mobile_media_private_ok' THEN
                p.prolang = (SELECT oid FROM pg_language WHERE lanname='sql')
                AND p.provolatile='s' AND p.prorettype='boolean'::regtype
                AND p.proconfig IS NOT DISTINCT FROM ARRAY['search_path=pg_catalog']
            ELSE p.prorettype='trigger'::regtype
                AND p.proconfig IS NOT DISTINCT FROM ARRAY['search_path=pg_catalog, documents'] END
            AND NOT EXISTS (
                SELECT FROM aclexplode(coalesce(p.proacl, acldefault('f', p.proowner))) x
                WHERE x.grantor <> p.proowner OR (x.grantee <> p.proowner AND
                    (p.proname <> 'mobile_media_private_ok' OR x.grantee <> 'craftos_host_runtime'::regrole
                     OR x.privilege_type <> 'EXECUTE' OR x.is_grantable))))
        FROM pg_proc p WHERE p.pronamespace='documents'::regnamespace
            AND p.proname IN ('mobile_media_private_ok', 'check_mobile_media_receipt')
    """).stdout.strip() == 't', 'Stable invoker boolean has the sole runtime grant and the receipt trigger stays owner-only')


def verify_private_media(sql, require, generic):
    verify_media_readiness(sql, require)
    require(sql('SET ROLE craftos_documents_owner; SELECT documents.mobile_media_private_ok(); RESET ROLE;').stdout.splitlines().count('t') == 1, 'Inert ledger readiness owns forced RLS and marker policy, no runtime data grants')
    generic_visible(sql, require, generic)
    ready, pending = ids(), ids()
    sql(private_seed_sql(ready)); sql(private_seed_sql(pending, ready=False))
    sql(receipt_sql(ready))
    # Deliberately seed descendants using the bootstrap admin of this synthetic
    # disposable DB, not a permitted application operation. Their physical
    # existence must not make any generic route disclose private media.
    sql(f"""INSERT INTO documents.recognized_text(tenant_id,version_id,digest,content,confidence,pages,engine,created_at,actor_id)
        VALUES ('{ready['tenant']}','{ready['version']}','{DIGEST}','Synthetic private OCR',100,1,'fixture',clock_timestamp(),'{ready['actor']}');
        INSERT INTO documents.search_segment(tenant_id,version_id,position,digest,content)
        VALUES ('{ready['tenant']}','{ready['version']}',0,'{DIGEST}','Synthetic private index');
        INSERT INTO documents.review_notice(tenant_id,id,document_id,revision,responsible_id,due_on)
        VALUES ('{ready['tenant']}','{uuid4()}','{ready['document']}',2,'{ready['member']}',CURRENT_DATE);""")
    require(sql(receipt_sql(ready), allow_error=True).returncode != 0, 'Exactly one immutable private link receipt')
    require(sql(receipt_sql(pending), allow_error=True).returncode != 0, 'Pending quarantine cannot become a link receipt')
    unlinked = ids(); sql(private_seed_sql(unlinked))
    require(sql(receipt_sql(unlinked, path=f"library/{unlinked['tenant']}/{unlinked['document']}/{ready['version']}"), allow_error=True).returncode != 0,
            'Same original IDs and digest with wrong object path cannot be linked')
    require(sql(private_seed_sql(ids(), wrong_path=True), allow_error=True).returncode != 0, 'Reservation rejects a noncanonical object path')
    require(sql(private_seed_sql(ids(), missing_root=True), allow_error=True).returncode != 0, 'Deferred FK rejects incomplete reservation without root and exact version')
    for row in (ready, pending, unlinked):
        private_hidden(sql, require, row)
    require(sql(scoped(generic, 'dms.add', f"""INSERT INTO documents.document_record(tenant_id,id,customer_id,property_id,project_id,actor_id,owner_membership_id,team,title,created_at,revision,incoming,mobile_reservation_id)
        VALUES ('{generic['tenant']}','{uuid4()}','{generic['customer']}','{generic['site']}','{generic['project']}','{generic['actor']}','{generic['member']}',false,'Fake origin',CURRENT_TIMESTAMP,1,false,'{uuid4()}')"""), role=RUNTIME, allow_error=True).returncode != 0,
            'Generic runtime insert cannot supply mobile marker')
    require(sql(scoped(generic, 'dms.classify', f"UPDATE documents.document_record SET mobile_reservation_id='{uuid4()}' WHERE tenant_id='{generic['tenant']}' AND id='{generic['document']}'"), role=RUNTIME, allow_error=True).returncode != 0,
            'Generic runtime update cannot change private origin marker')
    require(sql("SET ROLE craftos_documents_owner; SELECT count(*) FROM documents.mobile_media_reservation; SELECT count(*) FROM documents.mobile_media_receipt; RESET ROLE;").stdout.splitlines().count('0') == 2,
            'Existing NOLOGIN owner remains subject to FORCE RLS without temporary downgrade scope')
    return (ready, pending, unlinked)


def snapshot(sql, *, private=True):
    # Synthetic administrative fixture only: compare counts and exact row hashes,
    # never return private original bytes or proof rows in the test report.
    tables = ('document_record', 'file_version', 'quarantine', 'file_index',
              'review_notice', 'recognized_text', 'search_segment')
    if private:
        tables += ('mobile_media_reservation', 'mobile_media_receipt')
    return tuple(sql(f"""SELECT count(*), coalesce(encode(sha256(convert_to(
        jsonb_agg(to_jsonb(r) ORDER BY to_jsonb(r)::text COLLATE "C")::text,'UTF8')),'hex'),'')
        FROM documents.{table} r""").stdout.strip() for table in tables)


def extra_private_states(sql, require):
    rejected, cleared, unavailable, interrupted = ids(), ids(), ids(), ids()
    sql(private_seed_sql(rejected, state='rejected'))
    sql(private_seed_sql(cleared, state='rejected', retain_quarantine=False))
    sql(private_seed_sql(unavailable, state='unavailable'))
    sql(private_seed_sql(interrupted, ready=False))
    for row in (rejected, cleared, unavailable, interrupted):
        private_hidden(sql, require, row)
        require(sql(receipt_sql(row), allow_error=True).returncode != 0,
                'Rejected, unavailable or pending private media cannot obtain a receipt')
    return rejected, cleared, unavailable, interrupted


def seed_recovery_media(sql, require, store):
    generic = generic_seed(sql)
    ready, pending, unlinked = verify_private_media(sql, require, generic)
    rejected, cleared, unavailable, interrupted = extra_private_states(sql, require)
    # Exact ready originals are mandatory; a valid private object may exist
    # before its database commit. No object is required before that write.
    # A rejected, previously retained object is kept private and is never
    # removed merely because scanning failed or no receipt exists.
    objects = {object_path(row): PNG for row in (generic, ready, unlinked, interrupted, rejected)}
    for key, value in objects.items():
        store.put(key, value)
        require(store.get(key) == value, 'Synthetic original has exact private object bytes')
    require(all(object_path(row) not in store.list() for row in (pending, unavailable, cleared)),
            'Unwritten private objects are legitimately absent')
    return objects, snapshot(sql), (ready, pending, interrupted)


def verify_media_rollback(sql, run, root, state, db_port, bootstrap_password, runtime_password,
                          configuration, env, require):
    # Reuse actual restricted roles of this disposable host-smoke cluster,
    # but never migrate its main database backward. Own two exact test DBs.
    for scenario in ('upgrade', 'fresh'):
        name = 'media_rollback_' + uuid4().hex

        def execute(statement, role='postgres', *, allow_error=False):
            assert role in ('postgres', RUNTIME)
            return run(['psql', '-X', '-q', '-w', '-h', '127.0.0.1', '-p', db_port, '-d', name,
                        '-U', role, '-v', 'ON_ERROR_STOP=1', '-Atc', statement],
                       env={'PGPASSWORD': bootstrap_password if role == 'postgres' else runtime_password,
                            'PGCONNECT_TIMEOUT': '5', 'LC_ALL': 'C'}, capture_output=True, check=not allow_error)

        sql('CREATE DATABASE ' + name)
        try:
            sql(f"COMMENT ON DATABASE {name} IS 'CraftOS disposable private media rollback QA'")
            execute(f'REVOKE ALL ON DATABASE {name} FROM PUBLIC; REVOKE ALL ON SCHEMA public FROM PUBLIC; '
                    f'GRANT CONNECT ON DATABASE {name} TO craftos_host_runtime, craftos_host_migrator; '
                    'CREATE SCHEMA documents AUTHORIZATION craftos_documents_owner; '
                    'REVOKE ALL ON SCHEMA documents FROM PUBLIC; GRANT USAGE ON SCHEMA documents TO craftos_host_runtime; '
                    'ALTER DEFAULT PRIVILEGES FOR ROLE craftos_documents_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;')
            source = (state / 'host-migration.conn').read_text()
            if source.count('Database=craftos;') != 1:
                raise RuntimeError('Expected disposable migration connection')
            with tempfile.TemporaryDirectory(prefix='craftos-media-rollback-') as scratch:
                file = Path(scratch) / 'migration.conn'
                with os.fdopen(os.open(file, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600), 'w') as stream:
                    stream.write(source.replace('Database=craftos;', f'Database={name};'))

                def phase(value):
                    result = run(['dotnet', 'test', '--project',
                        str(root / 'tests/unit/CraftOS.Host.Tests/CraftOS.Host.Tests.csproj'),
                        '--configuration', configuration, '--no-build', '--no-restore', '--',
                        '--filter-class', 'CraftOS.Host.Tests.MobileMediaMigrationRollbackTests',
                        '--explicit', 'only', '--fail-skips', 'on'], cwd=root,
                        env=env | {'CRAFTOS_QA_MEDIA_CONN': str(file), 'CRAFTOS_QA_MEDIA_PHASE': value},
                        capture_output=True, check=False)
                    output = re.sub(r'\x1b\[[0-9;]*m', '', result.stdout + result.stderr)
                    require(result.returncode == 0 and re.search(r'total:\s*1\b', output) and
                        re.search(r'succeeded:\s*1\b', output) and re.search(r'skipped:\s*0\b', output),
                        'Actual explicit Documents EF migration test passed: ' + value)

                if scenario == 'fresh':
                    phase('fresh')
                    verify_media_readiness(execute, require)
                    continue
                phase('legacy')
                generic = generic_seed(execute)
                before = snapshot(execute, private=False)
                phase('empty')
                # New nullable marker is the only expected generic-record
                # change. Compare all original fields/descendants explicitly.
                def legacy_json(table):
                    return "to_jsonb(r)-'mobile_reservation_id'" if table == 'document_record' else 'to_jsonb(r)'

                legacy = tuple(execute(f"""SELECT count(*), coalesce(encode(sha256(convert_to(
                    jsonb_agg({legacy_json(table)}
                        ORDER BY to_jsonb(r)::text COLLATE "C")::text,'UTF8')),'hex'),'')
                    FROM documents.{table} r""").stdout.strip() for table in
                    ('document_record', 'file_version', 'quarantine', 'file_index',
                     'review_notice', 'recognized_text', 'search_segment'))
                require(legacy == before, 'Existing generic rows unchanged after upgrade, empty Down, and re-upgrade')
                verify_private_media(execute, require, generic)
                extra_private_states(execute, require)
                before = snapshot(execute)
                phase('nonempty')
                require(snapshot(execute) == before, 'Refused Documents EF downgrade preserves every private and generic row exactly')
        finally:
            sql('DROP DATABASE ' + name)

"""Module-local disposable PostgreSQL fixture for the *inert* media ledger.
No device, assignment authorization, object service, runtime mobile write or
portable export is proven here. Admin inserts synthetic offline rows solely to
exercise DB constraints, ordinary role isolation and full installation restore.
"""
from hashlib import sha256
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


def private_seed_sql(row, *, ready=True, wrong_path=False, missing_root=False):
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
    state = 'ready' if ready else 'pending'
    check = 'clock_timestamp()' if ready else 'NULL'
    content = 'NULL' if ready else f"decode('{PNG.hex()}','hex')"
    create += f"""
        INSERT INTO documents.document_record(tenant_id,id,customer_id,property_id,project_id,actor_id,owner_membership_id,team,title,created_at,revision,incoming,mobile_reservation_id)
        VALUES ('{row['tenant']}','{row['document']}','{row['customer']}','{row['site']}','{row['project']}','{row['actor']}','{row['member']}',false,'Synthetic private',clock_timestamp(),1,false,'{row['link']}');
        INSERT INTO documents.file_version(tenant_id,id,document_id,version,file_name,format,size,digest,state,checked_at,actor_id,created_at)
        VALUES ('{row['tenant']}','{row['version']}','{row['document']}',1,'synthetic.png','png',{len(PNG)},'{DIGEST}','{state}',{check},'{row['actor']}',CURRENT_TIMESTAMP);
        INSERT INTO documents.quarantine(tenant_id,version_id,content) VALUES ('{row['tenant']}','{row['version']}',{content});"""
    # Align creation order exactly for the positive synthetic case.
    create = create.replace("false,'Synthetic private',clock_timestamp(),1", "false,'Synthetic private',CURRENT_TIMESTAMP,1")
    if ready:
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


def verify_private_media(sql, require, generic):
    require(sql('SELECT documents.mobile_media_private_ok()').stdout.strip() == 't', 'Inert ledger readiness owns forced RLS, marker policy, no runtime grants')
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

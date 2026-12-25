"""Consistent, read-only capture of a rootless CraftOS development installation."""
import contextlib
import json
import os
import re
import stat
import subprocess
import tempfile
import time
from urllib.parse import quote
from xml.etree import ElementTree

from .vault import (LIMIT, PORTAL_PROFILE_CURRENT, PORTAL_MIGRATIONS_CURRENT, PORTAL_PROFILE_MARKER,
                    PORTAL_PROFILE_MARKER_BYTES, check, digest, encode, pack, private_directory, read_file,
                    validate_full_manifest)
from .feedback_current import verify_current_feedback_catalog

PODMAN = ['podman', '--remote=false']
SCHEMAS = ('craftos_host', 'tenancy', 'identity', 'crm', 'sales', 'billing', 'inventory', 'personnel', 'scheduling', 'time_tracking', 'payroll', 'purchasing', 'projects', 'communication', 'portal', 'catalog', 'documents', 'assets')


def command(args, *, data=None, env=None, timeout=90):
    completed = subprocess.run(args, input=data, capture_output=True, timeout=timeout, env=env)
    check(completed.returncode == 0, 'Dienstaufruf fehlgeschlagen: ' + args[0])
    return completed.stdout


def project(root):
    return 'craftos-dev-' + digest(os.fsencode(root.resolve()))[:16]


def container(root, service):
    match = command([*PODMAN, 'ps', '-q', '--filter', 'label=com.docker.compose.project=' + project(root),
                     '--filter', 'label=com.docker.compose.service=' + service]).decode().strip()
    check(re.fullmatch('[a-f0-9]{12,64}', match), 'Lokaler Dienst fehlt oder ist nicht eindeutig.')
    return match


def port(instance, number):
    value = command([*PODMAN, 'port', instance, str(number) + '/tcp']).decode().strip()
    found = re.fullmatch(r'127\.0\.0\.1:(\d{1,5})', value)
    check(found, 'Dienst ist nicht ausschließlich lokal erreichbar.')
    return found[1]


def database(root):
    return [*PODMAN, 'exec', '-i', '--user', 'postgres', container(root, 'postgres')]


def sql(db, text):
    return command([*db, 'psql', '-X', '-qAt', '-w', '-v', 'ON_ERROR_STOP=1', '-U', 'postgres',
                    '-d', 'craftos', '-f', '-'], data=text.encode()).decode().strip()


FEEDBACK_TABLES = frozenset('portal.' + name for name in (
    'feedback_invitation', 'feedback_receipt', 'feedback_revocation'))
FEEDBACK_TABLES_GATE = FEEDBACK_TABLES | {'portal.feedback_release_gate'}
FEEDBACK_TABLES_CURRENT = FEEDBACK_TABLES_GATE | {'portal.feedback_terminal_claim'}
PORTAL_BASE_TABLES = frozenset('portal.' + name for name in (
    '__ef_migrations_history', 'case_grant', 'case_rating', 'order_confirmation'))
PORTAL_LEGACY = 'portal-before-feedback'
PORTAL_INERT = 'portal-inert-feedback'
PORTAL_MIGRATIONS = ('20261217041948_ReleasedCases', '20261217144052_OrderPost')
REQUIRED_TABLES = frozenset({'tenancy.tenant', 'tenancy.company_document', 'identity.account', 'identity.privacy_receipt',
    'identity.offline_revision',
    'crm.customer', 'crm.contact', 'crm.customer_contact', 'crm.customer_merge', 'crm.import_link', 'crm.change_log',
    'crm.address', 'crm.selected_address', 'crm.customer_party',
    'crm.property', 'crm.structure_node', 'crm.property_assignment',
    'crm.number_series_edition', 'crm.number_series_floor', 'crm.customer_number_claim', 'crm.property_number_claim', 'crm.property_create_receipt',
    'crm.conversation_note', 'crm.price_group', 'crm.group_selection', 'crm.customer_rate',
    'crm.opportunity', 'crm.customer_rating', 'crm.credit_permission', 'inventory.stock_account', 'inventory.stock_policy', 'inventory.stock_entry',
    'inventory.warehouse', 'inventory.storage_location', 'inventory.storage_bin', 'inventory.warehouse_grant', 'inventory.bin_permit', 'inventory.material_safety',
    'inventory.tracking_rule', 'inventory.entry_price', 'inventory.material_order', 'inventory.material_return', 'inventory.material_hold', 'inventory.stock_count',
    'personnel.employee', 'personnel.employee_revision',
    'time_tracking.timesheet', 'time_tracking.time_entry', 'time_tracking.stamp_case',
    'time_tracking.stamp_event', 'time_tracking.stamp_resolution',
    'time_tracking.mobile_attendance_conflict_claim', 'time_tracking.mobile_attendance_receipt',
    'time_tracking.period_submission', 'time_tracking.period_source', 'time_tracking.period_decision',
    'time_tracking.period_projection', 'time_tracking.period_delivery', 'time_tracking.period_attempt',
    'time_tracking.period_ack', 'time_tracking.period_transfer_seal_pin',
    'time_tracking.period_transfer_approval_pin', 'time_tracking.period_transfer_receipt_pin', 'payroll.inbox_position', 'payroll.period_receipt',
    'projects.inbox_position', 'projects.period_receipt',
    'scheduling.appointment', 'scheduling.test_envelope',
    'scheduling.resource_pool', 'scheduling.allocation', 'scheduling.resource_use', 'scheduling.weather_report',
    'scheduling.mobile_order_assignment', 'scheduling.calendar_link', 'scheduling.calendar_outbox',
    'purchasing.supplier', 'purchasing.supplier_revision', 'purchasing.supplier_review', 'purchasing.supplier_contract', 'purchasing.authority_level', 'purchasing.purchase_demand', 'purchasing.purchase_order', 'purchasing.purchase_origin', 'purchasing.purchase_step', 'purchasing.purchase_envelope', 'purchasing.delivery_promise', 'purchasing.goods_receipt', 'purchasing.goods_decision', 'purchasing.supplier_claim', 'purchasing.claim_step', 'purchasing.invoice_match', 'billing.company_rule', 'billing.recipient_route', 'billing.invoice_step', 'billing.issued_invoice', 'billing.dispatch_attempt', 'billing.test_envelope', 'billing.payment_entry', 'billing.electronic_copy', 'billing.incoming_invoice', 'billing.purchase_handoff', 'billing.payment_activity', 'sales.cost_policy', 'sales.calculation', 'sales.estimate', 'sales.quote_revision', 'sales.quote_release', 'sales.quote_decision', 'sales.gaeb_draft', 'projects.customer_order', 'projects.order_origin', 'projects.order_series', 'projects.number_assignment', 'projects.order_letter', 'projects.contract_entry', 'projects.order_deed',
    'communication.customer_message', 'communication.internal_task', 'communication.task_completion', 'portal.case_grant', 'portal.case_rating', 'portal.order_confirmation',
    'catalog.manufacturer', 'catalog.article_group', 'catalog.feature', 'catalog.product',
    'catalog.feature_value', 'catalog.supplier_number', 'catalog.variant', 'catalog.substitute',
    'catalog.tracking_label', 'catalog.change_log', 'documents.article_file',
    'catalog.price_basis', 'catalog.pack_unit', 'catalog.price_import', 'catalog.price_edition',
    'catalog.assembly_head', 'catalog.assembly_version', 'catalog.assembly_part', 'catalog.time_sample',
    'projects.project', 'projects.project_revision', 'documents.document_record', 'documents.file_version', 'documents.quarantine', 'documents.file_index', 'documents.review_notice', 'documents.recognized_text',
    'documents.form_edition', 'documents.form_field', 'documents.search_segment',
    'assets.equipment', 'assets.spare_position', 'assets.component_change',
    'craftos_host.capability'})


def valid_table_name(name):
    return (isinstance(name, str) and name.partition('.')[0] in SCHEMAS
            and re.fullmatch(r'[a-z_][a-z0-9_]*', name.partition('.')[2]) is not None)


def application_profile_marker(app):
    # application_id is checked FIRST by the caller. Never execute an app
    # to ask its version, nor infer a profile from a directory name.
    path = app / PORTAL_PROFILE_MARKER
    if not os.path.lexists(path):
        return False
    info = app.lstat()
    check(app.absolute() == app.resolve() and stat.S_ISDIR(info.st_mode)
          and info.st_uid == os.getuid(), 'Anwendungsprofilverzeichnis ist ungültig.')
    check(read_file(path, limit=1024) == PORTAL_PROFILE_MARKER_BYTES,
          'Anwendungsprofilmarkierung ist ungültig.')
    return True


def portal_inventory(profile):
    check(profile in (PORTAL_LEGACY, PORTAL_INERT, PORTAL_PROFILE_CURRENT), 'Unbekanntes Portal-Profil.')
    if profile == PORTAL_PROFILE_CURRENT:
        return PORTAL_BASE_TABLES | FEEDBACK_TABLES_CURRENT
    if profile == PORTAL_INERT:
        return PORTAL_BASE_TABLES | FEEDBACK_TABLES
    return PORTAL_BASE_TABLES


def check_portal_inventory(rows, profile):
    check({name for name in rows if name.startswith('portal.')} == portal_inventory(profile),
          'Portal-Inventar entspricht nicht exakt dem Sicherungsprofil.')


def restore_profile(manifest, app):
    # Call only on an authenticated manifest returned by Vault.load. The
    # existing application hash binds the supplied binaries INCLUDING the
    # marker JSON for a new application; no fallback to a guessed version.
    check(application_id(app) == manifest['application'], 'Hostversion stimmt nicht.')
    marker = application_profile_marker(app)
    validate_full_manifest(manifest)
    rows = manifest.get('rows')
    check(isinstance(rows, dict), 'Sicherungsinventar fehlt.')
    check(REQUIRED_TABLES <= rows.keys() and all(
          valid_table_name(name) and isinstance(value, str)
          and re.fullmatch(r'(?:0|[1-9][0-9]*)\|[a-f0-9]{64}', value)
          for name, value in rows.items()), 'Sicherungsinventar ist ungültig oder unvollständig.')
    if manifest['format'] == 2:
        check(marker and manifest['portal_profile'] == PORTAL_PROFILE_CURRENT
              and manifest['portal_migrations'] == list(PORTAL_MIGRATIONS_CURRENT),
              'Anwendungsmarkierung und Format-2-Profil stimmen nicht.')
        profile = PORTAL_PROFILE_CURRENT
    else:
        check(not marker, 'Eine neue Anwendung erfordert das authentifizierte Format 2.')
        present = FEEDBACK_TABLES_CURRENT.intersection(rows)
        check(not present or present == FEEDBACK_TABLES,
              'Unbekanntes oder unvollständiges historisches Feedback-Inventar.')
        profile = PORTAL_INERT if present else PORTAL_LEGACY
    check_portal_inventory(rows, profile)
    empty = '0|' + digest(b'[]')
    check(all(rows[name] == empty for name in FEEDBACK_TABLES_CURRENT.intersection(rows)),
          'Inaktive Feedback-Historie im Sicherungsinventar ist nicht leer.')
    return profile


def verify_feedback_history(db, profile):
    # Existing operator-side database connection only. Never grant the
    # application runtime access to these tables or to this catalog probe.
    names = sql(db, 'SELECT "MigrationId" FROM portal.__ef_migrations_history ORDER BY "MigrationId";').splitlines()
    expected = list(PORTAL_MIGRATIONS)
    if profile == PORTAL_PROFILE_CURRENT:
        check(names == list(PORTAL_MIGRATIONS_CURRENT), 'Aktueller Feedback-Migrationsstand stimmt nicht.')
        check(sql(db, verify_current_feedback_catalog()) == 't',
              'Aktuelles inaktives Feedback-Schema fehlt oder ist nicht geschützt.')
        return
    # Later profile markers must not survive in an ostensibly historical
    # schema, even if its authenticated inventory omits all newer tables.
    check(sql(db, """
        SELECT NOT EXISTS(SELECT FROM pg_catalog.pg_class c WHERE c.relnamespace='portal'::regnamespace
                     AND c.relname IN ('feedback_release_gate','feedback_terminal_claim'))
          AND NOT EXISTS(SELECT FROM pg_catalog.pg_attribute a WHERE a.attrelid='portal.case_grant'::regclass
                     AND a.attnum>0 AND NOT a.attisdropped AND a.attname='feedback_release_active')
        """) == 't', 'Historisches Portal-Schema enthält neuere Profilmarker.')
    if profile == PORTAL_LEGACY:
        check(names == expected and sql(db, """
            SELECT NOT EXISTS(SELECT FROM pg_catalog.pg_class c
              WHERE c.relnamespace='portal'::regnamespace
                AND c.relname IN ('feedback_invitation','feedback_receipt','feedback_revocation'))
              AND NOT EXISTS(SELECT FROM pg_catalog.pg_attribute a
                WHERE a.attrelid='portal.case_rating'::regclass AND a.attnum>0 AND NOT a.attisdropped
                  AND a.attname NOT IN ('tenant_id','grant_id','score','comment','submitted_at'))
              AND (SELECT count(*) FROM pg_catalog.pg_attribute a
                WHERE a.attrelid='portal.case_rating'::regclass AND a.attnum>0 AND NOT a.attisdropped)=5
              AND portal.runtime_grants_ok() AND portal.confirmation_grants_ok()
        """) == 't', 'Historisches Portal-Schema stimmt nicht mit dem Vorgängerprofil überein.')
        return
    check(profile == PORTAL_INERT and names == [*expected, '20261225120000_FeedbackLinkHistory'],
          'Feedback-Migrationsstand stimmt nicht.')
    check(sql(db, """
        WITH expected_columns(rel, col, typ, required, generated) AS (VALUES
            ('feedback_invitation','tenant_id','uuid',true,''),('feedback_invitation','grant_id','uuid',true,''),
            ('feedback_invitation','invitation_id','uuid',true,''),('feedback_invitation','company_id','uuid',true,''),
            ('feedback_invitation','customer_id','uuid',true,''),('feedback_invitation','order_id','uuid',true,''),
            ('feedback_invitation','issued_by','uuid',true,''),('feedback_invitation','issuer_membership_id','uuid',true,''),
            ('feedback_invitation','issued_at','timestamptz',true,''),('feedback_invitation','expires_at','timestamptz',true,''),
            ('feedback_invitation','digest','bytea',true,''),
            ('feedback_receipt','tenant_id','uuid',true,''),('feedback_receipt','grant_id','uuid',true,''),
            ('feedback_receipt','invitation_id','uuid',true,''),('feedback_receipt','request_id','uuid',true,''),
            ('feedback_receipt','fingerprint','bytea',true,''),('feedback_receipt','issued_at','timestamptz',true,''),
            ('feedback_receipt','expires_at','timestamptz',true,''),('feedback_receipt','recorded_at','timestamptz',true,''),
            ('feedback_receipt','outcome','text',true,''),('feedback_receipt','rating_origin','text',false,'s'),
            ('feedback_revocation','tenant_id','uuid',true,''),('feedback_revocation','grant_id','uuid',true,''),
            ('feedback_revocation','invitation_id','uuid',true,''),('feedback_revocation','issued_at','timestamptz',true,''),
            ('feedback_revocation','expires_at','timestamptz',true,''),('feedback_revocation','revoked_by','uuid',true,''),
            ('feedback_revocation','revoker_membership_id','uuid',true,''),('feedback_revocation','revoked_at','timestamptz',true,'')),
        private_tables AS (SELECT * FROM pg_catalog.pg_class c WHERE c.relnamespace='portal'::regnamespace
            AND c.relname IN ('feedback_invitation','feedback_receipt','feedback_revocation')),
        actual_columns AS (SELECT c.relname::text rel,a.attname::text col,a.atttypid typ,a.attnotnull required,
             a.attgenerated::text generated FROM private_tables c JOIN pg_catalog.pg_attribute a ON a.attrelid=c.oid
             WHERE a.attnum>0 AND NOT a.attisdropped),
        expected_fks(rel, name, target, cols, target_cols, deferred) AS (VALUES
            ('feedback_invitation','fk_feedback_invitation_release','case_grant',
             ARRAY['tenant_id','grant_id','company_id','customer_id','order_id'],
             ARRAY['tenant_id','id','company_id','customer_id','order_id'],false),
            ('feedback_receipt','fk_feedback_receipt_invitation','feedback_invitation',
             ARRAY['tenant_id','grant_id','invitation_id','issued_at','expires_at'],
             ARRAY['tenant_id','grant_id','invitation_id','issued_at','expires_at'],false),
            ('feedback_revocation','fk_feedback_revocation_invitation','feedback_invitation',
             ARRAY['tenant_id','grant_id','invitation_id','issued_at','expires_at'],
             ARRAY['tenant_id','grant_id','invitation_id','issued_at','expires_at'],false),
            ('feedback_receipt','fk_feedback_receipt_rating','case_rating',
             ARRAY['tenant_id','grant_id','rating_origin','recorded_at'],
             ARRAY['tenant_id','grant_id','feedback_origin','submitted_at'],true)),
        keys AS (SELECT k.*,c.relname::text rel,r.relname::text target,
             ARRAY(SELECT a.attname::text FROM unnest(k.conkey) WITH ORDINALITY AS u(n,o)
                   JOIN pg_catalog.pg_attribute a ON a.attrelid=k.conrelid AND a.attnum=u.n ORDER BY u.o) cols,
             ARRAY(SELECT a.attname::text FROM unnest(k.confkey) WITH ORDINALITY AS u(n,o)
                   JOIN pg_catalog.pg_attribute a ON a.attrelid=k.confrelid AND a.attnum=u.n ORDER BY u.o) target_cols
             FROM pg_catalog.pg_constraint k JOIN pg_catalog.pg_class c ON c.oid=k.conrelid
             LEFT JOIN pg_catalog.pg_class r ON r.oid=k.confrelid
             WHERE c.relnamespace='portal'::regnamespace),
        expected_ri(function_name, event, referenced, can_defer) AS (VALUES
            ('RI_FKey_check_ins',5,false,true),('RI_FKey_check_upd',17,false,true),
            ('RI_FKey_restrict_del',9,true,false),('RI_FKey_noaction_upd',17,true,true)),
        private_fks AS (SELECT k.* FROM keys k JOIN expected_fks e
            ON k.rel=e.rel AND k.conname=e.name AND k.contype='f'),
        expected_unique(rel,name,cols,kind) AS (VALUES
            ('case_grant','ak_feedback_release_scope',ARRAY['tenant_id','id','company_id','customer_id','order_id'],'u'),
            ('case_rating','ak_rating_feedback_origin',ARRAY['tenant_id','grant_id','feedback_origin','submitted_at'],'u'),
            ('feedback_invitation','feedback_invitation_pkey',ARRAY['tenant_id','grant_id','invitation_id'],'p'),
            ('feedback_invitation','uq_feedback_invitation_release',ARRAY['tenant_id','grant_id'],'u'),
            ('feedback_invitation','uq_feedback_invitation_digest',ARRAY['digest'],'u'),
            ('feedback_invitation','ak_feedback_invitation_period',ARRAY['tenant_id','grant_id','invitation_id','issued_at','expires_at'],'u'),
            ('feedback_receipt','feedback_receipt_pkey',ARRAY['tenant_id','grant_id','invitation_id'],'p'),
            ('feedback_receipt','ak_feedback_receipt_origin',ARRAY['tenant_id','grant_id','rating_origin','recorded_at'],'u'),
            ('feedback_revocation','feedback_revocation_pkey',ARRAY['tenant_id','grant_id','invitation_id'],'p'))
        SELECT (SELECT count(*) FROM private_tables c WHERE c.relkind='r'
          AND c.relowner='craftos_portal_owner'::regrole AND c.relrowsecurity AND c.relforcerowsecurity
          AND NOT pg_catalog.has_any_column_privilege('craftos_host_runtime',c.oid,'SELECT,INSERT,UPDATE,REFERENCES')
          AND NOT pg_catalog.has_table_privilege('craftos_host_runtime',c.oid,'DELETE,TRUNCATE,TRIGGER,MAINTAIN')
          AND NOT EXISTS (SELECT FROM pg_catalog.pg_policy p WHERE p.polrelid=c.oid)
          AND NOT EXISTS (SELECT FROM pg_catalog.aclexplode(
            CASE WHEN cardinality(c.relacl)>0 THEN c.relacl ELSE NULL::aclitem[] END) a
            WHERE a.grantee<>c.relowner OR a.grantor<>c.relowner)
          AND NOT EXISTS (SELECT FROM pg_catalog.pg_attribute a
            CROSS JOIN LATERAL pg_catalog.aclexplode(
              CASE WHEN cardinality(a.attacl)>0 THEN a.attacl ELSE NULL::aclitem[] END) x
            WHERE a.attrelid=c.oid AND a.attnum>0 AND NOT a.attisdropped
              AND (x.grantee<>c.relowner OR x.grantor<>c.relowner)))=3
          AND (SELECT count(*) FROM actual_columns)=(SELECT count(*) FROM expected_columns)
          AND NOT EXISTS (SELECT FROM expected_columns e WHERE NOT EXISTS(
              SELECT FROM actual_columns a WHERE a.rel=e.rel AND a.col=e.col AND a.typ=e.typ::regtype
                 AND a.required=e.required AND a.generated=e.generated))
          AND (SELECT count(*) FROM keys WHERE rel IN ('feedback_invitation','feedback_receipt','feedback_revocation')
              AND contype='c')=5
          AND NOT EXISTS (SELECT FROM (VALUES
            ('feedback_invitation','ck_feedback_invitation_ids',ARRAY['tenant_id','grant_id','invitation_id','company_id','customer_id','order_id','issued_by','issuer_membership_id']),
            ('feedback_invitation','ck_feedback_invitation_digest',ARRAY['digest']),
            ('feedback_invitation','ck_feedback_invitation_validity',ARRAY['issued_at','expires_at']),
            ('feedback_receipt','ck_feedback_receipt_payload',ARRAY['request_id','fingerprint','recorded_at','issued_at','expires_at','outcome']),
            ('feedback_revocation','ck_feedback_revocation_payload',ARRAY['revoked_by','revoker_membership_id','revoked_at','issued_at'])
          ) e(rel,name,cols) WHERE NOT EXISTS (SELECT FROM keys k WHERE k.rel=e.rel AND k.conname=e.name
            AND k.contype='c' AND k.convalidated AND k.conenforced AND k.cols @> e.cols AND k.cols <@ e.cols))
          AND NOT EXISTS (SELECT FROM private_tables c JOIN pg_catalog.pg_attribute a ON a.attrelid=c.oid
            WHERE a.attnum>0 AND NOT a.attisdropped AND (a.attidentity<>'' OR
              (a.atthasdef <> (c.relname='feedback_receipt' AND a.attname='rating_origin'))))
          AND NOT EXISTS (SELECT FROM keys k WHERE k.rel IN ('feedback_invitation','feedback_receipt','feedback_revocation')
            AND k.contype='c' AND pg_catalog.pg_get_expr(k.conbin,k.conrelid) IS DISTINCT FROM
              CASE k.conname
                WHEN 'ck_feedback_invitation_ids' THEN '((invitation_id <> ''00000000-0000-0000-0000-000000000000''::uuid) AND (issued_by <> ''00000000-0000-0000-0000-000000000000''::uuid) AND (issuer_membership_id <> ''00000000-0000-0000-0000-000000000000''::uuid) AND (tenant_id <> ''00000000-0000-0000-0000-000000000000''::uuid) AND (grant_id <> ''00000000-0000-0000-0000-000000000000''::uuid) AND (company_id <> ''00000000-0000-0000-0000-000000000000''::uuid) AND (customer_id <> ''00000000-0000-0000-0000-000000000000''::uuid) AND (order_id <> ''00000000-0000-0000-0000-000000000000''::uuid))'
                WHEN 'ck_feedback_invitation_digest' THEN '(octet_length(digest) = 32)'
                WHEN 'ck_feedback_invitation_validity' THEN '(isfinite(issued_at) AND isfinite(expires_at) AND (expires_at = (issued_at + ''168:00:00''::interval)))'
                WHEN 'ck_feedback_receipt_payload' THEN '((request_id <> ''00000000-0000-0000-0000-000000000000''::uuid) AND (octet_length(fingerprint) = 32) AND isfinite(recorded_at) AND (recorded_at >= issued_at) AND (recorded_at < expires_at) AND (outcome = ANY (ARRAY[''stars''::text, ''skip''::text])))'
                WHEN 'ck_feedback_revocation_payload' THEN '((revoked_by <> ''00000000-0000-0000-0000-000000000000''::uuid) AND (revoker_membership_id <> ''00000000-0000-0000-0000-000000000000''::uuid) AND isfinite(revoked_at) AND (revoked_at >= issued_at))'
              END)
          AND (SELECT count(*) FROM keys WHERE rel IN ('feedback_invitation','feedback_receipt','feedback_revocation')
              AND contype='f')=4
          AND NOT EXISTS (SELECT FROM expected_fks e WHERE NOT EXISTS(
              SELECT FROM keys k WHERE k.rel=e.rel AND k.conname=e.name AND k.target=e.target
               AND k.contype='f' AND k.convalidated AND k.conenforced AND k.conparentid=0
               AND k.confrelid=to_regclass('portal.'||e.target)
               AND k.cols=e.cols AND k.target_cols=e.target_cols AND k.confdeltype='r'
               AND k.confupdtype='a' AND k.confmatchtype='s'
               AND k.condeferrable=e.deferred AND k.condeferred=e.deferred))
          AND NOT EXISTS (SELECT FROM private_fks k WHERE
            (SELECT count(*) FROM pg_catalog.pg_trigger t WHERE t.tgconstraint=k.oid)<>4
            OR EXISTS (SELECT FROM expected_ri e WHERE NOT EXISTS(
              SELECT FROM pg_catalog.pg_trigger t JOIN pg_catalog.pg_proc f ON f.oid=t.tgfoid
              WHERE t.tgconstraint=k.oid AND t.tgisinternal AND t.tgenabled='O'
                AND t.tgparentid=0 AND t.tgtype=e.event AND t.tgnargs=0
                AND t.tgqual IS NULL AND cardinality(t.tgattr::smallint[])=0
                AND f.pronamespace='pg_catalog'::regnamespace AND f.proname=e.function_name
                AND t.tgrelid=CASE WHEN e.referenced THEN k.confrelid ELSE k.conrelid END
                AND t.tgconstrrelid=CASE WHEN e.referenced THEN k.conrelid ELSE k.confrelid END
                AND t.tgdeferrable=(e.can_defer AND k.condeferrable)
                AND t.tginitdeferred=(e.can_defer AND k.condeferred))))
          AND NOT EXISTS (SELECT FROM private_tables c JOIN pg_catalog.pg_trigger t ON t.tgrelid=c.oid
            WHERE NOT t.tgisinternal OR NOT EXISTS(SELECT FROM private_fks k WHERE k.oid=t.tgconstraint))
          AND NOT EXISTS (SELECT FROM keys k WHERE k.rel IN ('feedback_invitation','feedback_receipt','feedback_revocation')
            AND k.contype NOT IN ('c','f','p','u','n'))
          AND (SELECT count(*) FROM keys k WHERE k.rel IN ('feedback_invitation','feedback_receipt','feedback_revocation')
            AND k.contype='n')=(SELECT count(*) FROM expected_columns WHERE required)
          AND NOT EXISTS (SELECT FROM expected_columns e WHERE e.required AND NOT EXISTS(
            SELECT FROM keys k WHERE k.rel=e.rel AND k.contype='n' AND k.cols=ARRAY[e.col]
              AND k.convalidated AND k.conenforced AND NOT k.condeferrable))
          AND (SELECT count(*) FROM keys WHERE rel IN ('feedback_invitation','feedback_receipt','feedback_revocation')
              AND contype IN ('p','u'))=7
          AND NOT EXISTS (SELECT FROM expected_unique e WHERE NOT EXISTS(
              SELECT FROM keys k JOIN pg_catalog.pg_index i ON i.indexrelid=k.conindid
                WHERE k.rel=e.rel AND k.conname=e.name AND k.cols=e.cols AND k.contype::text=e.kind
                AND k.convalidated AND k.conenforced AND NOT k.condeferrable
                AND i.indisvalid AND i.indisunique AND i.indpred IS NULL AND i.indexprs IS NULL))
          AND NOT EXISTS(SELECT FROM portal.feedback_invitation)
          AND NOT EXISTS(SELECT FROM portal.feedback_receipt)
          AND NOT EXISTS(SELECT FROM portal.feedback_revocation)
          AND NOT EXISTS(SELECT FROM portal.case_rating WHERE feedback_origin <> 'account-session')
          AND EXISTS (SELECT FROM keys k WHERE k.rel='case_rating' AND k.conname='ck_rating_feedback_origin'
            AND k.contype='c' AND k.convalidated AND k.conenforced
            AND pg_catalog.pg_get_expr(k.conbin,k.conrelid)='(feedback_origin = ''account-session''::text)')
          AND EXISTS (SELECT FROM pg_catalog.pg_attribute a JOIN pg_catalog.pg_attrdef d
            ON d.adrelid=a.attrelid AND d.adnum=a.attnum
            WHERE a.attrelid='portal.case_rating'::regclass AND a.attname='feedback_origin'
              AND a.attnotnull AND a.atttypid='text'::regtype
              AND pg_catalog.pg_get_expr(d.adbin,d.adrelid)='''account-session''::text')
          AND (SELECT count(*) FROM pg_catalog.pg_attribute a
            WHERE a.attrelid='portal.case_rating'::regclass AND a.attnum>0 AND NOT a.attisdropped)=6
          AND NOT EXISTS (SELECT FROM pg_catalog.pg_attribute a
            WHERE a.attrelid='portal.case_rating'::regclass AND a.attnum>0 AND NOT a.attisdropped
              AND a.attname NOT IN ('tenant_id','grant_id','score','comment','submitted_at','feedback_origin'))
          AND EXISTS (SELECT FROM pg_catalog.pg_policy p WHERE p.polrelid='portal.case_rating'::regclass
            AND p.polname='feedback_account_origin' AND NOT p.polpermissive AND p.polcmd='a'
            AND p.polroles=ARRAY['craftos_host_runtime'::regrole::oid] AND p.polqual IS NULL
            AND pg_catalog.pg_get_expr(p.polwithcheck,p.polrelid)='(feedback_origin = ''account-session''::text)')
          AND EXISTS (SELECT FROM pg_catalog.pg_attribute a JOIN pg_catalog.pg_attrdef d
            ON d.adrelid=a.attrelid AND d.adnum=a.attnum
            WHERE a.attrelid='portal.feedback_receipt'::regclass AND a.attname='rating_origin'
              AND a.attgenerated='s'
              AND btrim(regexp_replace(pg_catalog.pg_get_expr(d.adbin,d.adrelid), '[[:space:]]+', ' ', 'g'))
                = 'CASE WHEN (outcome = ''stars''::text) THEN ''feedback-link''::text ELSE NULL::text END')
          AND portal.runtime_grants_ok() AND portal.confirmation_grants_ok()
    """) == 't', 'Inaktive Feedback-Historie fehlt oder ist nicht geschützt.')


def tables(db, *, profile=PORTAL_PROFILE_CURRENT):
    schemas = ", ".join(f"'{schema}'" for schema in SCHEMAS)
    result = sql(db, f"""
        SELECT n.nspname || '.' || c.relname FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
        WHERE n.nspname IN ({schemas}) AND c.relkind='r' ORDER BY 1;
    """).splitlines()
    check(REQUIRED_TABLES <= set(result) and all(valid_table_name(name) for name in result),
          'Unerwartetes oder unvollständiges Datenbankschema.')
    check_portal_inventory(result, profile)
    verify_feedback_history(db, profile)
    return result


@contextlib.contextmanager
def barrier(db, names):
    # SHARE remains compatible with pg_dump, but stops changes in all captured business tables.
    with subprocess.Popen([*db, 'psql', '-X', '-qAt', '-w', '-v', 'ON_ERROR_STOP=1', '-U', 'postgres', '-d', 'craftos'],
                          stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, text=True) as session:
        try:
            session.stdin.write("BEGIN; SET LOCAL lock_timeout='5s'; SET LOCAL idle_in_transaction_session_timeout='180s'; "
                                + "LOCK TABLE " + ','.join(names) + " IN SHARE MODE; SELECT 'locked';\n")
            session.stdin.flush()
            check(session.stdout.readline().strip() == 'locked', 'Schreibsperre nicht verfügbar.')
            yield
            session.stdin.write("SELECT 'held'; ROLLBACK;\n")
            session.stdin.flush()
            check(session.stdout.readline().strip() == 'held', 'Schreibsperre nicht durchgehend gehalten.')
        finally:
            session.stdin.close()
            try:
                session.wait(timeout=10)
            except subprocess.TimeoutExpired:
                session.kill()
                session.wait()


def fingerprints(db, names):
    statements = ["SET TIME ZONE 'UTC';"]
    for name in names:
        statements.append(f"""SELECT count(*), encode(sha256(convert_to(coalesce(
            jsonb_agg(to_jsonb(t) ORDER BY to_jsonb(t)::text COLLATE "C")::text, '[]'), 'UTF8')), 'hex')
            FROM {name} t;""")
    return dict(zip(names, sql(db, '\n'.join(statements)).splitlines(), strict=True))


def valid_key(key):
    return (0 < len(key.encode()) <= 1024 and '\\' not in key and not set(key.split('/')) & {'', '.', '..'}
            and all(c.isprintable() for c in key))


class Objects:
    def __init__(self, root):
        state = root / '.craftos-dev'
        private_directory(state)
        info = json.loads(read_file(state / 's3.json'))['identities'][0]['credentials'][0]
        check(info['accessKey'] == 'craftos-dev' and re.fullmatch('[0-9a-f]{64}', info['secretKey']),
              'Ungültige lokale Objektspeicherkonfiguration.')
        self.auth = ('user = "craftos-dev:' + info['secretKey'] + '"\n').encode()
        self.base = 'http://127.0.0.1:' + port(container(root, 's3'), 8333) + '/craftos-dev/'

    def request(self, suffix, options=()):
        return command(['curl', '-q', '--noproxy', '*', '--silent', '--fail', '--globoff', '--max-time', '20',
                        '--max-filesize', str(LIMIT), '--aws-sigv4', 'aws:amz:us-east-1:s3', '--config', '-',
                        *options, self.base + suffix], data=self.auth, timeout=25)

    def list(self):
        entries = {}
        page = ''
        tokens = set()
        while True:
            result = ElementTree.fromstring(self.request('?list-type=2' + page))
            check(result.tag.split('}')[-1] == 'ListBucketResult', 'Objektliste fehlt.')
            for row in result.findall('{*}Contents'):
                key = row.findtext('{*}Key')
                size = int(row.findtext('{*}Size'))
                check(valid_key(key) and key not in entries and size >= 0, 'Ungültiger oder doppelter Objektname.')
                entries[key] = (size, row.findtext('{*}ETag'))
            check(len(entries) <= 10000 and sum(item[0] for item in entries.values()) <= LIMIT, 'Objektlimit überschritten.')
            if result.findtext('{*}IsTruncated') == 'false':
                return entries
            token = result.findtext('{*}NextContinuationToken')
            check(token and token not in tokens and len(tokens) < 10000 and result.findtext('{*}IsTruncated') == 'true', 'Objektliste unvollständig.')
            tokens.add(token)
            page = '&continuation-token=' + quote(token, safe='')

    def get(self, key):
        check(valid_key(key), 'Ungültiger Objektname.')
        return self.request(quote(key, safe='/'))

    def put(self, key, data):
        check(valid_key(key), 'Ungültiger Objektname.')
        with tempfile.NamedTemporaryFile() as temp:
            temp.write(data)
            temp.flush()
            self.request(quote(key, safe='/'), ['-X', 'PUT', '-H', 'Expect:', '--data-binary', '@' + temp.name])


def verify_library(db, files):
    expected = sql(db, """SELECT 'objects/library/' || tenant_id || '/' || document_id || '/' || id, digest
        FROM documents.file_version WHERE state = 'ready' ORDER BY tenant_id, document_id, id;""")
    for row in expected.splitlines():
        key, checksum = row.split('|')
        check(key in files and digest(files[key]) == checksum, 'Freigegebene Dokumentversion fehlt oder weicht ab.')


def configuration(root, app, settings):
    state = root / '.craftos-dev'
    private_directory(state)
    keys = state / 'identity-keys'
    check(keys.is_dir() and not keys.is_symlink(), 'Schlüsselbund fehlt.')
    files = {'config/appsettings.json': read_file(app / 'appsettings.json'), 'config/policy.json': encode(settings)}
    for entry in keys.iterdir():
        check(re.fullmatch(r'[A-Za-z0-9_.-]+\.xml', entry.name), 'Unbekannter Eintrag im Schlüsselbund.')
        files['keys/' + entry.name] = read_file(entry)
    check(any(name.startswith('keys/key-') for name in files) and all(files.values()), 'Schlüsselbund oder Einstellungen fehlen.')
    if settings['configuration']:
        extra = state / 'recovery-config'
        private_directory(extra)
        for name in settings['configuration']:
            files['config/extra/' + name] = read_file(extra / name, private=True)
    check(all(files.values()), 'Leere Konfigurationsdatei.')
    return files


def application_id(app):
    files = sorted(path for path in app.iterdir() if path.suffix in ('.dll', '.json'))
    check((app / 'CraftOS.Host.dll') in files, 'Host fehlt.')
    return digest(encode({path.name: digest(read_file(path)) for path in files}))


def capture(vault, root, app):
    settings = vault.settings
    release = application_id(app)
    check(application_profile_marker(app), 'Aktuelle Anwendungsprofilmarkierung fehlt.')
    db = database(root)
    source = Objects(root)
    names = tables(db, profile=PORTAL_PROFILE_CURRENT)
    name = vault.start()
    with barrier(db, names):
        snapshot = time.time()
        check(application_id(app) == release and application_profile_marker(app),
              'Anwendungswechsel während der Sicherung.')
        check(tables(db, profile=PORTAL_PROFILE_CURRENT) == names, 'Quellprofil hat sich geändert.')
        tenants = sql(db, 'SELECT id FROM tenancy.tenant ORDER BY id;').splitlines()
        check(settings['anchor'] in tenants, 'Ankermandant fehlt in der Quelle.')
        files = configuration(root, app, settings)
        listing = source.list()
        for key, (size, _) in listing.items():
            value = source.get(key)
            check(len(value) == size, 'Objektgröße stimmt nicht.')
            files['objects/' + key] = value
        documents = set(sql(db, "SELECT 'documents/'||tenant_id||'/'||company_id||'/'||id FROM tenancy.company_document;").splitlines())
        for key, checksum in settings['attachments'].items():
            check(key in listing and key.rpartition('/')[0] in documents and digest(files['objects/' + key]) == checksum,
                  'Zuordnung oder Prüfsumme einer benötigten Belegdatei fehlt.')
        verify_library(db, files)
        rows = fingerprints(db, names)
        dump = command([*db, 'pg_dump', '-Fc', '--lock-wait-timeout=5000', '-w', '-U', 'postgres', '-d', 'craftos',
                        *['--schema=' + schema for schema in SCHEMAS]])
        check(dump.startswith(b'PGDMP') and tables(db, profile=PORTAL_PROFILE_CURRENT) == names,
              'Datenbanksicherung unvollständig.')
        files['database.dump'] = dump
        check(source.list() == listing and all(source.get(key) == files['objects/' + key] for key in listing),
              'Objektbestand hat sich geändert.')
        check(configuration(root, app, settings) == {k: v for k, v in files.items() if k.startswith(('keys/', 'config/'))},
              'Konfiguration hat sich geändert.')
    check(application_id(app) == release and application_profile_marker(app),
          'Anwendungswechsel während der Sicherung.')
    manifest = {'format': 2, 'set': name, 'snapshot': snapshot, 'site': settings['installation'],
                'tenants': tenants, 'rows': rows, 'application': release,
                'portal_profile': PORTAL_PROFILE_CURRENT, 'portal_migrations': list(PORTAL_MIGRATIONS_CURRENT)}
    restore_profile(manifest, app)
    vault.seal(name, pack(manifest, files))
    vault.load(name)
    return name

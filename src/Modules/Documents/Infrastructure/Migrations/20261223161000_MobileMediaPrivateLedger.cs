using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftOS.Documents.Migrations;

// SQL-only technical ledger foundation, deliberately inaccessible to the runtime.
// A future separately reviewed adapter must supply live assignment and device authority
// and install narrowly targeted policies only after the portable transfer guards exist.
[DbContext(typeof(DocumentsDbContext))]
[Migration("20261223161000_MobileMediaPrivateLedger")]
public sealed class MobileMediaPrivateLedger : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE documents.document_record ADD COLUMN mobile_reservation_id uuid;
        ALTER TABLE documents.document_record ADD CONSTRAINT ck_document_mobile_origin CHECK (
            mobile_reservation_id IS NULL OR (mobile_reservation_id <> '00000000-0000-0000-0000-000000000000'::uuid
                AND property_id IS NOT NULL AND project_id IS NOT NULL AND equipment_id IS NULL AND NOT team
                AND revision=1 AND NOT incoming AND category IS NULL AND document_date IS NULL
                AND responsible_id IS NULL AND due_on IS NULL AND completed_at IS NULL));
        ALTER TABLE documents.document_record ADD CONSTRAINT ak_document_mobile_origin UNIQUE (tenant_id,id,mobile_reservation_id);
        ALTER TABLE documents.file_version ADD CONSTRAINT ak_file_mobile_original UNIQUE
            (tenant_id,document_id,id,version,actor_id,format,size,digest);

        CREATE TABLE documents.mobile_media_reservation(
            tenant_id uuid CONSTRAINT nn_media_reservation_tenant_id NOT NULL, link_id uuid CONSTRAINT nn_media_reservation_link_id NOT NULL, company_id uuid CONSTRAINT nn_media_reservation_company_id NOT NULL, branch_id uuid CONSTRAINT nn_media_reservation_branch_id NOT NULL,
            actor_id uuid CONSTRAINT nn_media_reservation_actor_id NOT NULL, membership_id uuid CONSTRAINT nn_media_reservation_membership_id NOT NULL, employee_id uuid CONSTRAINT nn_media_reservation_employee_id NOT NULL, employee_revision bigint CONSTRAINT nn_media_reservation_employee_revision NOT NULL,
            appointment_id uuid CONSTRAINT nn_media_reservation_appointment_id NOT NULL, allocation_revision bigint CONSTRAINT nn_media_reservation_allocation_revision NOT NULL, team_id uuid,
            assignment_id uuid CONSTRAINT nn_media_reservation_assignment_id NOT NULL, assignment_revision bigint CONSTRAINT nn_media_reservation_assignment_revision NOT NULL,
            customer_id uuid CONSTRAINT nn_media_reservation_customer_id NOT NULL, project_id uuid CONSTRAINT nn_media_reservation_project_id NOT NULL, project_revision bigint CONSTRAINT nn_media_reservation_project_revision NOT NULL,
            task_id uuid CONSTRAINT nn_media_reservation_task_id NOT NULL, package_id uuid CONSTRAINT nn_media_reservation_package_id NOT NULL, order_id uuid CONSTRAINT nn_media_reservation_order_id NOT NULL, site_id uuid CONSTRAINT nn_media_reservation_site_id NOT NULL,
            device_id uuid CONSTRAINT nn_media_reservation_device_id NOT NULL, capture_revision bigint CONSTRAINT nn_media_reservation_capture_revision NOT NULL, captured_at timestamptz CONSTRAINT nn_media_reservation_captured_at NOT NULL,
            media_id uuid CONSTRAINT nn_media_reservation_media_id NOT NULL, original_revision bigint CONSTRAINT nn_media_reservation_original_revision NOT NULL,
            format varchar(8) CONSTRAINT nn_media_reservation_format NOT NULL, size integer CONSTRAINT nn_media_reservation_size NOT NULL, digest varchar(64) CONSTRAINT nn_media_reservation_digest NOT NULL,
            document_id uuid CONSTRAINT nn_media_reservation_document_id NOT NULL, version_id uuid CONSTRAINT nn_media_reservation_version_id NOT NULL, version bigint CONSTRAINT nn_media_reservation_version NOT NULL,
            object_path varchar(118) CONSTRAINT nn_media_reservation_object_path NOT NULL, reserved_at timestamptz CONSTRAINT nn_media_reservation_reserved_at NOT NULL,
            CONSTRAINT pk_mobile_media_reservation PRIMARY KEY (tenant_id,link_id),
            CONSTRAINT ux_mobile_media_original UNIQUE (tenant_id,company_id,membership_id,device_id,media_id,original_revision),
            CONSTRAINT ux_mobile_media_document UNIQUE (tenant_id,document_id),
            CONSTRAINT ux_mobile_media_version UNIQUE (tenant_id,version_id),
            CONSTRAINT ak_mobile_media_document_scope UNIQUE (tenant_id,link_id,document_id,actor_id,membership_id,customer_id,site_id,project_id),
            CONSTRAINT ak_mobile_media_receipt_source UNIQUE (tenant_id,link_id,document_id,version_id,version,digest,object_path),
            CONSTRAINT ck_mobile_media_identity CHECK (NOT ('00000000-0000-0000-0000-000000000000'::uuid = ANY(ARRAY[
                tenant_id,link_id,company_id,branch_id,actor_id,membership_id,employee_id,appointment_id,assignment_id,
                customer_id,project_id,task_id,package_id,order_id,site_id,device_id,media_id,document_id,version_id]))
                AND (team_id IS NULL OR team_id <> '00000000-0000-0000-0000-000000000000'::uuid)
                AND document_id<>version_id AND link_id<>document_id AND link_id<>version_id),
            CONSTRAINT ck_mobile_media_revisions CHECK (employee_revision>0 AND allocation_revision>0 AND assignment_revision>0
                AND project_revision>0 AND capture_revision>0 AND original_revision>0 AND version=1),
            CONSTRAINT ck_mobile_media_original CHECK (format='png' AND size BETWEEN 45 AND 4194304 AND digest ~ '^[0-9a-f]{64}$'),
            CONSTRAINT ck_mobile_media_object_path CHECK (object_path='library/' || tenant_id::text || '/' || document_id::text || '/' || version_id::text),
            CONSTRAINT ck_mobile_media_time CHECK (isfinite(captured_at) AND isfinite(reserved_at) AND captured_at<=reserved_at),
            CONSTRAINT fk_mobile_media_root FOREIGN KEY (tenant_id,document_id,link_id)
                REFERENCES documents.document_record(tenant_id,id,mobile_reservation_id) DEFERRABLE INITIALLY DEFERRED,
            CONSTRAINT fk_mobile_media_file FOREIGN KEY (tenant_id,document_id,version_id,version,actor_id,format,size,digest)
                REFERENCES documents.file_version(tenant_id,document_id,id,version,actor_id,format,size,digest) DEFERRABLE INITIALLY DEFERRED
        );
        ALTER TABLE documents.document_record ADD CONSTRAINT fk_document_mobile_reservation FOREIGN KEY
            (tenant_id,mobile_reservation_id,id,actor_id,owner_membership_id,customer_id,property_id,project_id)
            REFERENCES documents.mobile_media_reservation(tenant_id,link_id,document_id,actor_id,membership_id,customer_id,site_id,project_id)
            DEFERRABLE INITIALLY DEFERRED;
        CREATE TABLE documents.mobile_media_receipt(
            tenant_id uuid CONSTRAINT nn_media_receipt_tenant_id NOT NULL, link_id uuid CONSTRAINT nn_media_receipt_link_id NOT NULL, document_id uuid CONSTRAINT nn_media_receipt_document_id NOT NULL, version_id uuid CONSTRAINT nn_media_receipt_version_id NOT NULL,
            version bigint CONSTRAINT nn_media_receipt_version NOT NULL, digest varchar(64) CONSTRAINT nn_media_receipt_digest NOT NULL, object_path varchar(118) CONSTRAINT nn_media_receipt_object_path NOT NULL, committed_at timestamptz CONSTRAINT nn_media_receipt_committed_at NOT NULL,
            CONSTRAINT pk_mobile_media_receipt PRIMARY KEY (tenant_id,link_id),
            CONSTRAINT ck_mobile_media_receipt_time CHECK (isfinite(committed_at)),
            CONSTRAINT fk_mobile_media_receipt_source FOREIGN KEY (tenant_id,link_id,document_id,version_id,version,digest,object_path)
                REFERENCES documents.mobile_media_reservation(tenant_id,link_id,document_id,version_id,version,digest,object_path)
        );
        ALTER TABLE documents.mobile_media_reservation ENABLE ROW LEVEL SECURITY;
        ALTER TABLE documents.mobile_media_reservation FORCE ROW LEVEL SECURITY;
        ALTER TABLE documents.mobile_media_receipt ENABLE ROW LEVEL SECURITY;
        ALTER TABLE documents.mobile_media_receipt FORCE ROW LEVEL SECURITY;
        REVOKE ALL ON documents.mobile_media_reservation,documents.mobile_media_receipt FROM PUBLIC,craftos_host_runtime;
        -- No new data grants or policies here. A generic INSERT has table rights and
        -- could otherwise supply the marker; require NULL for every generic operation.
        -- Existing descendant policies follow visible document_record/file_version rows.
        CREATE POLICY mobile_origin_hidden ON documents.document_record AS RESTRICTIVE TO craftos_host_runtime
            USING (mobile_reservation_id IS NULL) WITH CHECK (mobile_reservation_id IS NULL);

        -- A ready state alone is not sufficient. This guard also applies to an actual
        -- linked row inserted by the future adapter. It grants no ability to read rows.
        CREATE FUNCTION documents.check_mobile_media_receipt() RETURNS trigger
        LANGUAGE plpgsql SECURITY INVOKER SET search_path=pg_catalog,documents AS $$
        BEGIN
            IF NOT EXISTS (
                SELECT 1 FROM documents.mobile_media_reservation r
                JOIN documents.document_record d ON (d.tenant_id,d.id,d.mobile_reservation_id)=(r.tenant_id,r.document_id,r.link_id)
                JOIN documents.file_version v ON (v.tenant_id,v.document_id,v.id)=(r.tenant_id,r.document_id,r.version_id)
                JOIN documents.quarantine q ON (q.tenant_id,q.version_id)=(v.tenant_id,v.id)
                JOIN documents.file_index i ON (i.tenant_id,i.version_id)=(v.tenant_id,v.id)
                WHERE (r.tenant_id,r.link_id)=(NEW.tenant_id,NEW.link_id)
                AND v.state='ready' AND v.checked_at>=v.created_at AND v.created_at>=d.created_at
                AND i.released_at>=v.checked_at AND NEW.committed_at>=i.released_at
                AND NEW.committed_at>=r.reserved_at AND NEW.committed_at<=clock_timestamp() AND q.content IS NULL
            ) THEN RAISE EXCEPTION 'mobile media receipt requires exact released original' USING ERRCODE='23514'; END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER mobile_media_receipt_released BEFORE INSERT ON documents.mobile_media_receipt
            FOR EACH ROW EXECUTE FUNCTION documents.check_mobile_media_receipt();
        REVOKE ALL ON FUNCTION documents.check_mobile_media_receipt() FROM PUBLIC;

        -- Existing DMS policy definitions are copied verbatim from DocumentStorage,
        -- DocumentVersions and DocumentSearch ONLY into transactional comparison
        -- policies. No runtime can observe them: the affected relations are locked
        -- by this migration, all comparisons precede the snapshot, and every
        -- comparison policy is removed before commit. This checks against reviewed
        -- definitions rather than accepting an already altered catalog as a baseline.
        LOCK TABLE documents.document_record,documents.file_version,documents.quarantine,
            documents.file_index,documents.review_notice,documents.recognized_text,documents.search_segment
            IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF current_user <> 'craftos_documents_owner'
                OR documents.runtime_grants_ok() IS DISTINCT FROM true
                OR documents.storage_grants_ok() IS DISTINCT FROM true
                OR documents.versions_grants_ok() IS DISTINCT FROM true
                OR documents.search_grants_ok() IS DISTINCT FROM true
                OR (SELECT count(*) FROM pg_policy p JOIN pg_class c ON c.oid=p.polrelid
                    WHERE c.relnamespace='documents'::regnamespace
                        AND c.relname IN ('document_record','file_version','quarantine','file_index',
                            'review_notice','recognized_text','search_segment')) <> 26
            THEN RAISE EXCEPTION 'Existing DMS private-media prerequisite differs'; END IF;
        END $$;
        DO $native_references$
        DECLARE previous_path text := current_setting('search_path');
        BEGIN
            PERFORM set_config('search_path','pg_catalog',true);
        CREATE POLICY mobile_contract_0 ON documents.document_record AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('dms.read','dms.add','dms.scan','dms.classify','dms.complete'));
        CREATE POLICY mobile_contract_1 ON documents.document_record FOR SELECT TO craftos_host_runtime
                    USING ((owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                       OR responsible_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                       OR (team AND current_setting('craftos.dms_team', true) = 'yes')));
        CREATE POLICY mobile_contract_2 ON documents.document_record FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'dms.add' AND (owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid)
                       AND revision = 1 AND category IS NULL AND (NOT team OR current_setting('craftos.dms_team', true) = 'yes'));
        CREATE POLICY mobile_contract_3 ON documents.document_record FOR UPDATE TO craftos_host_runtime
                    USING (((current_setting('craftos.operation', true) = 'dms.classify' AND (owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid)) OR
                        (current_setting('craftos.operation', true) = 'dms.complete' AND responsible_id = nullif(current_setting('craftos.membership_id', true), '')::uuid)) AND completed_at IS NULL)
                    WITH CHECK ((current_setting('craftos.operation', true) = 'dms.classify' AND (owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid) AND completed_at IS NULL)
                        OR (current_setting('craftos.operation', true) = 'dms.complete' AND responsible_id = nullif(current_setting('craftos.membership_id', true), '')::uuid AND completed_at IS NOT NULL));
        CREATE POLICY mobile_contract_4 ON documents.file_version AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('dms.read','dms.add','dms.scan','dms.classify','dms.complete'));
        CREATE POLICY mobile_contract_5 ON documents.file_version FOR SELECT TO craftos_host_runtime
                    USING (EXISTS (SELECT 1 FROM documents.document_record d
                        WHERE (d.tenant_id,d.id) = (file_version.tenant_id,file_version.document_id)) AND (state = 'ready' OR EXISTS (SELECT 1 FROM documents.document_record d
                        WHERE (d.tenant_id,d.id) = (file_version.tenant_id,file_version.document_id) AND d.owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid)));
        CREATE POLICY mobile_contract_6 ON documents.file_version FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'dms.add' AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND state = 'pending' AND EXISTS (SELECT 1 FROM documents.document_record d
                        WHERE (d.tenant_id,d.id) = (file_version.tenant_id,file_version.document_id) AND d.owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid));
        CREATE POLICY mobile_contract_7 ON documents.file_version FOR UPDATE TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'dms.scan' AND state IN ('pending','unavailable') AND EXISTS (SELECT 1 FROM documents.document_record d
                        WHERE (d.tenant_id,d.id) = (file_version.tenant_id,file_version.document_id) AND d.owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid))
                    WITH CHECK (current_setting('craftos.operation', true) = 'dms.scan' AND state IN ('ready','rejected','unavailable') AND EXISTS (SELECT 1 FROM documents.document_record d
                        WHERE (d.tenant_id,d.id) = (file_version.tenant_id,file_version.document_id) AND d.owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid));
        CREATE POLICY mobile_contract_8 ON documents.quarantine AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('dms.read','dms.add','dms.scan','dms.classify','dms.complete'));
        CREATE POLICY mobile_contract_9 ON documents.quarantine FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('dms.add','dms.scan') AND EXISTS (SELECT 1 FROM documents.file_version v
                        WHERE (v.tenant_id,v.id) = (quarantine.tenant_id,quarantine.version_id) AND v.actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid));
        CREATE POLICY mobile_contract_10 ON documents.quarantine FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'dms.add' AND content IS NOT NULL AND EXISTS (SELECT 1 FROM documents.file_version v
                        WHERE (v.tenant_id,v.id) = (quarantine.tenant_id,quarantine.version_id) AND v.actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid));
        CREATE POLICY mobile_contract_11 ON documents.quarantine FOR UPDATE TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'dms.scan' AND content IS NOT NULL AND EXISTS (SELECT 1 FROM documents.file_version v
                        WHERE (v.tenant_id,v.id) = (quarantine.tenant_id,quarantine.version_id) AND v.actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid))
                    WITH CHECK (current_setting('craftos.operation', true) = 'dms.scan' AND content IS NULL AND EXISTS (SELECT 1 FROM documents.file_version v
                        WHERE (v.tenant_id,v.id) = (quarantine.tenant_id,quarantine.version_id) AND v.actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid));
        CREATE POLICY mobile_contract_12 ON documents.file_index AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('dms.read','dms.add','dms.scan','dms.classify','dms.complete'));
        CREATE POLICY mobile_contract_13 ON documents.file_index FOR SELECT TO craftos_host_runtime
                    USING (EXISTS (SELECT 1 FROM documents.file_version v
                        WHERE (v.tenant_id,v.id) = (file_index.tenant_id,file_index.version_id) AND v.state = 'ready'));
        CREATE POLICY mobile_contract_14 ON documents.file_index FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'dms.scan' AND EXISTS (SELECT 1 FROM documents.file_version v
                        WHERE (v.tenant_id,v.id) = (file_index.tenant_id,file_index.version_id) AND v.state = 'ready'));
        CREATE POLICY mobile_contract_15 ON documents.review_notice AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('dms.read','dms.add','dms.scan','dms.classify','dms.complete'));
        CREATE POLICY mobile_contract_16 ON documents.review_notice FOR SELECT TO craftos_host_runtime
                    USING (responsible_id = nullif(current_setting('craftos.membership_id', true), '')::uuid AND EXISTS (SELECT 1 FROM documents.document_record d
                        WHERE (d.tenant_id,d.id) = (review_notice.tenant_id,review_notice.document_id)));
        CREATE POLICY mobile_contract_17 ON documents.review_notice FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'dms.classify' AND EXISTS (SELECT 1 FROM documents.document_record d
                        WHERE (d.tenant_id,d.id,d.revision,d.responsible_id,d.due_on)
                            = (review_notice.tenant_id,review_notice.document_id,review_notice.revision,
                               review_notice.responsible_id,review_notice.due_on)
                        AND d.owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid));
        CREATE POLICY mobile_contract_18 ON documents.document_record FOR UPDATE TO craftos_host_runtime
                    USING (owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                       AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND ((NOT incoming AND current_setting('craftos.operation', true) = 'dms.add')
                         OR (incoming AND current_setting('craftos.operation', true) = 'dms.scan')))
                    WITH CHECK (owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                       AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND ((incoming AND current_setting('craftos.operation', true) = 'dms.add')
                         OR (NOT incoming AND current_setting('craftos.operation', true) = 'dms.scan')));
        CREATE POLICY mobile_contract_19 ON documents.recognized_text AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                        AND current_setting('craftos.operation', true) IN ('dms.read','dms.add')
                        AND EXISTS (SELECT 1 FROM documents.file_version v
                            WHERE (v.tenant_id,v.id,v.digest) = (recognized_text.tenant_id,recognized_text.version_id,recognized_text.digest)
                                AND v.state = 'ready' AND v.format IN ('pdf','png')));
        CREATE POLICY mobile_contract_20 ON documents.recognized_text FOR SELECT TO craftos_host_runtime USING (true);
        CREATE POLICY mobile_contract_21 ON documents.recognized_text FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'dms.add'
                        AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                        AND EXISTS (SELECT 1 FROM documents.file_version v JOIN documents.document_record d
                            ON (d.tenant_id,d.id) = (v.tenant_id,v.document_id)
                            WHERE (v.tenant_id,v.id) = (recognized_text.tenant_id,recognized_text.version_id)
                                AND d.owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid));
        CREATE POLICY mobile_contract_22 ON documents.search_segment AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                        AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                        AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                        AND current_setting('craftos.operation', true) IN ('dms.read','dms.scan')
                        AND EXISTS (SELECT 1 FROM documents.file_version v
                            WHERE (v.tenant_id,v.id,v.digest) = (search_segment.tenant_id,search_segment.version_id,search_segment.digest)
                                AND v.state = 'ready' AND v.format = 'txt'));
        CREATE POLICY mobile_contract_23 ON documents.search_segment FOR SELECT TO craftos_host_runtime USING (true);
        CREATE POLICY mobile_contract_24 ON documents.search_segment FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'dms.scan'
                        OR current_setting('craftos.search_backfill', true) = 'verified');
        CREATE POLICY mobile_contract_25 ON documents.document_record AS RESTRICTIVE TO craftos_host_runtime
            USING (mobile_reservation_id IS NULL) WITH CHECK (mobile_reservation_id IS NULL);

            PERFORM set_config('search_path',previous_path,true);
        END $native_references$;

        -- Capture exact reviewed catalog semantics once, before the guard is
        -- created and without any later re-pinning. All snapshots use a fixed
        -- search path and compare role names instead of transient restore OIDs.
        DO $private_contract$
        DECLARE
            old_path text := current_setting('search_path');
            expected_columns jsonb; expected_constraints jsonb; expected_indexes jsonb;
            installed_slot smallint; installed_bindings jsonb;
            compact_columns jsonb; compact_constraints jsonb;
            expected_policies jsonb; restored_policies jsonb; actual_policies jsonb; expected_trigger text;
            -- Map only the comparison definitions just created under ACCESS EXCLUSIVE.
            -- No definition from the incoming database supplies either reference.
            reference_join constant text := $refs$
                JOIN (VALUES
                    ('document_record','document_scope','mobile_contract_0'),
                    ('document_record','document_read','mobile_contract_1'),
                    ('document_record','document_insert','mobile_contract_2'),
                    ('document_record','document_update','mobile_contract_3'),
                    ('file_version','document_scope','mobile_contract_4'),
                    ('file_version','document_read','mobile_contract_5'),
                    ('file_version','document_insert','mobile_contract_6'),
                    ('file_version','document_update','mobile_contract_7'),
                    ('quarantine','document_scope','mobile_contract_8'),
                    ('quarantine','document_read','mobile_contract_9'),
                    ('quarantine','document_insert','mobile_contract_10'),
                    ('quarantine','document_update','mobile_contract_11'),
                    ('file_index','document_scope','mobile_contract_12'),
                    ('file_index','document_read','mobile_contract_13'),
                    ('file_index','document_insert','mobile_contract_14'),
                    ('review_notice','document_scope','mobile_contract_15'),
                    ('review_notice','document_read','mobile_contract_16'),
                    ('review_notice','document_insert','mobile_contract_17'),
                    ('document_record','version_change','mobile_contract_18'),
                    ('recognized_text','recognition_scope','mobile_contract_19'),
                    ('recognized_text','recognition_read','mobile_contract_20'),
                    ('recognized_text','recognition_add','mobile_contract_21'),
                    ('search_segment','segment_scope','mobile_contract_22'),
                    ('search_segment','segment_read','mobile_contract_23'),
                    ('search_segment','segment_add','mobile_contract_24'),
                    ('document_record','mobile_origin_hidden','mobile_contract_25')
                ) ref(table_name,policy_name,comparison_name)
                ON c.relname=ref.table_name AND p.polname=ref.comparison_name
            $refs$;
            column_query text := $columns$
                SELECT jsonb_agg(jsonb_build_object('table',c.relname,'column',a.attname,'number',a.attnum,
                    'type',format_type(a.atttypid,a.atttypmod),'notnull',a.attnotnull,'generated',a.attgenerated::text,
                    'expression',pg_get_expr(d.adbin,d.adrelid,false)) ORDER BY c.relname COLLATE "C",a.attnum)
                FROM pg_class c JOIN pg_attribute a ON c.oid=a.attrelid
                LEFT JOIN pg_attrdef d ON d.adrelid=a.attrelid AND d.adnum=a.attnum
                WHERE c.relnamespace='documents'::regnamespace AND a.attnum>0 AND NOT a.attisdropped
                    AND (c.relname IN ('mobile_media_reservation','mobile_media_receipt')
                        OR (c.relname='document_record' AND a.attname='mobile_reservation_id'))
            $columns$;
            constraint_query text := $constraints$
                SELECT jsonb_agg(jsonb_build_object('table',r.relname,'name',c.conname,'type',c.contype::text,
                    'schema',r.relnamespace::regnamespace::text,'columns',c.conkey,
                    'definition',pg_get_constraintdef(c.oid,false),'validated',c.convalidated,
                    'enforced',c.conenforced,'deferrable',c.condeferrable,'deferred',c.condeferred)
                    ORDER BY r.relname COLLATE "C",c.conname COLLATE "C")
                FROM pg_constraint c JOIN pg_class r ON r.oid=c.conrelid
                WHERE c.conrelid IN ('documents.mobile_media_reservation'::regclass,'documents.mobile_media_receipt'::regclass)
                    OR c.confrelid IN ('documents.mobile_media_reservation'::regclass,'documents.mobile_media_receipt'::regclass)
                    OR (r.relnamespace='documents'::regnamespace AND
                        ((r.relname='document_record' AND c.conname IN ('ck_document_mobile_origin','ak_document_mobile_origin','fk_document_mobile_reservation'))
                         OR (r.relname='file_version' AND c.conname='ak_file_mobile_original')))
            $constraints$;
            index_query text := $indexes$
                SELECT jsonb_agg(jsonb_build_object('table',r.relname,'name',c.relname,
                    'definition',pg_get_indexdef(i.indexrelid,0,false),'unique',i.indisunique,
                    'primary',i.indisprimary,'valid',i.indisvalid,'ready',i.indisready,'live',i.indislive,
                    'nulls_not_distinct',i.indnullsnotdistinct) ORDER BY r.relname COLLATE "C",c.relname COLLATE "C")
                FROM pg_index i JOIN pg_class c ON c.oid=i.indexrelid JOIN pg_class r ON r.oid=i.indrelid
                WHERE i.indrelid IN ('documents.mobile_media_reservation'::regclass,'documents.mobile_media_receipt'::regclass)
                    OR (r.relnamespace='documents'::regnamespace AND
                        ((r.relname='document_record' AND c.relname='ak_document_mobile_origin')
                         OR (r.relname='file_version' AND c.relname='ak_file_mobile_original')))
            $indexes$;
            -- PostgreSQL leaves a dropped UUID slot after an empty downgrade.
            -- Require the intact 18-column prefix, only such holes before the
            -- final marker, and bind every active key to its own relation in order.
            marker_query constant text := $marker$
                WITH bindings AS (
                    SELECT c.conname AS name,b.side,b.rel,b.keys,
                        jsonb_build_array(c.conindid::regclass::text,c.conpfeqop::regoperator[]::text,
                            c.conppeqop::regoperator[]::text,c.conffeqop::regoperator[]::text) AS operators
                    FROM pg_constraint c CROSS JOIN LATERAL (VALUES
                        ('local',c.conrelid,c.conkey),('foreign',c.confrelid,c.confkey)) b(side,rel,keys)
                    WHERE b.rel<>0 AND ((c.conrelid='documents.document_record'::regclass
                        AND c.conname IN ('ak_document_mobile_origin','ck_document_mobile_origin','fk_document_mobile_reservation'))
                        OR (c.conrelid='documents.mobile_media_reservation'::regclass AND c.conname='fk_mobile_media_root'))
                    UNION ALL
                    SELECT r.relname,'index',i.indrelid,i.indkey::smallint[],
                        jsonb_build_array(i.indnkeyatts,i.indnatts,i.indoption::smallint[],i.indimmediate,
                            ARRAY(SELECT x.id::regcollation::text FROM unnest(i.indcollation) WITH ORDINALITY x(id,pos) ORDER BY x.pos),
                            ARRAY(SELECT jsonb_build_array(o.opcnamespace::regnamespace::text,o.opcname,a.amname,o.opcintype::regtype::text)
                                FROM unnest(i.indclass) WITH ORDINALITY x(id,pos) LEFT JOIN pg_opclass o ON o.oid=x.id
                                LEFT JOIN pg_am a ON a.oid=o.opcmethod ORDER BY x.pos))
                    FROM pg_index i JOIN pg_class r ON r.oid=i.indexrelid
                    WHERE i.indrelid='documents.document_record'::regclass AND r.relname='ak_document_mobile_origin'
                )
                SELECT m.attnum, jsonb_build_array(
                    (SELECT jsonb_agg(jsonb_build_array(a.attname,a.atttypid::regtype::text,a.atttypmod,a.attndims,
                            a.attcollation::regcollation::text,a.attnotnull,a.attidentity::text,a.attgenerated::text,
                            pg_get_expr(d.adbin,d.adrelid,false),a.attacl::text) ORDER BY a.attnum)
                        FROM pg_attribute a LEFT JOIN pg_attrdef d ON d.adrelid=a.attrelid AND d.adnum=a.attnum
                        WHERE a.attrelid=m.attrelid AND a.attnum>0 AND NOT a.attisdropped),
                    (SELECT jsonb_agg(jsonb_build_array(b.name,b.side,b.rel::regclass::text,b.operators,
                            (SELECT jsonb_agg(jsonb_build_array(a.attname,a.atttypid::regtype::text,a.atttypmod,
                                    a.attcollation::regcollation::text,a.attnotnull) ORDER BY k.pos)
                                FROM unnest(b.keys) WITH ORDINALITY k(num,pos)
                                LEFT JOIN pg_attribute a ON a.attrelid=b.rel AND a.attnum=k.num AND NOT a.attisdropped))
                            ORDER BY b.name COLLATE "C",b.side COLLATE "C")
                        FROM bindings b))
                FROM pg_attribute m JOIN pg_class r ON r.oid=m.attrelid
                WHERE m.attrelid='documents.document_record'::regclass AND m.attname='mobile_reservation_id'
                    AND m.attnum>=19 AND m.attnum=r.relnatts AND NOT m.attisdropped AND NOT m.atthasmissing
                    AND (SELECT count(*)=m.attnum AND bool_and(
                        a.attisdropped=(a.attnum>=19 AND a.attnum<m.attnum)
                        AND (NOT a.attisdropped OR (a.attname='........pg.dropped.'||a.attnum||'........'
                            AND a.atttypid=0 AND a.atttypmod=-1 AND a.attlen=16 AND NOT a.attbyval
                            AND a.attalign='c' AND a.attstorage='p' AND a.attcollation=0 AND a.attndims=0
                            AND a.attislocal AND a.attinhcount=0 AND NOT a.attnotnull AND NOT a.atthasdef
                            AND NOT a.atthasmissing AND a.attidentity='' AND a.attgenerated='' AND a.attacl IS NULL)))
                        FROM pg_attribute a WHERE a.attrelid=m.attrelid AND a.attnum>0)
            $marker$;
            policy_template constant text := $policies$
                SELECT jsonb_agg(jsonb_build_object('table',c.relname,'name',%1$s,
                    'permissive',p.polpermissive,'command',p.polcmd::text,
                    'roles',(SELECT jsonb_agg(CASE WHEN r=0 THEN 'PUBLIC' ELSE pg_get_userbyid(r)::text END
                        ORDER BY CASE WHEN r=0 THEN 'PUBLIC' ELSE pg_get_userbyid(r)::text END COLLATE "C")
                        FROM unnest(p.polroles) AS role_ids(r)),
                    'using',pg_get_expr(p.polqual,p.polrelid,false),
                    'with_check',pg_get_expr(p.polwithcheck,p.polrelid,false),
                    'dependencies',(SELECT jsonb_agg(jsonb_build_array(d.deptype::text,i.type,i.identity,
                            format_type(a.atttypid,a.atttypmod),nullif(a.attcollation,0)::regcollation::text)
                            ORDER BY d.deptype,i.type COLLATE "C",i.identity COLLATE "C")
                        FROM pg_depend d
                        CROSS JOIN LATERAL pg_identify_object(d.refclassid,d.refobjid,d.refobjsubid) i
                        LEFT JOIN pg_attribute a ON d.refclassid='pg_class'::regclass
                            AND d.refobjid=a.attrelid AND d.refobjsubid=a.attnum
                        WHERE d.classid='pg_policy'::regclass AND d.objid=p.oid))
                    ORDER BY c.relname COLLATE "C",%1$s COLLATE "C")
                FROM pg_policy p JOIN pg_class c ON c.oid=p.polrelid
                %2$s
                WHERE c.relnamespace='documents'::regnamespace AND c.relname IN
                    ('document_record','file_version','quarantine','file_index','review_notice',
                     'recognized_text','search_segment','mobile_media_reservation','mobile_media_receipt')
            $policies$;
            reference_query text := format(policy_template,'ref.policy_name',reference_join);
            policy_query text := format(policy_template,'p.polname','');
        BEGIN
            PERFORM set_config('search_path','pg_catalog',true);
            EXECUTE reference_query INTO STRICT expected_policies;
            -- PostgreSQL 18.7 replay of the 12 affected source definitions. Row
            -- equality is emitted as separate comparisons. An explicit text[]
            -- cast on a literal varchar array is reparsed at the element level.
            -- Only update the transaction-local comparison policies. Never run
            -- SQL taken from an existing policy or choose variants per clause.
            ALTER POLICY mobile_contract_5 ON documents.file_version
                USING (EXISTS (SELECT 1 FROM documents.document_record d
                    WHERE d.tenant_id=file_version.tenant_id AND d.id=file_version.document_id)
                    AND (state='ready' OR EXISTS (SELECT 1 FROM documents.document_record d
                        WHERE d.tenant_id=file_version.tenant_id AND d.id=file_version.document_id
                            AND d.owner_membership_id=nullif(current_setting('craftos.membership_id',true),'')::uuid)));
            ALTER POLICY mobile_contract_6 ON documents.file_version
                WITH CHECK (current_setting('craftos.operation',true)='dms.add'
                    AND actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid AND state='pending'
                    AND EXISTS (SELECT 1 FROM documents.document_record d
                        WHERE d.tenant_id=file_version.tenant_id AND d.id=file_version.document_id
                            AND d.owner_membership_id=nullif(current_setting('craftos.membership_id',true),'')::uuid));
            ALTER POLICY mobile_contract_7 ON documents.file_version
                USING (current_setting('craftos.operation',true)='dms.scan'
                    AND state::text=ANY(ARRAY['pending'::varchar,'unavailable'::varchar]::text[])
                    AND EXISTS (SELECT 1 FROM documents.document_record d
                        WHERE d.tenant_id=file_version.tenant_id AND d.id=file_version.document_id
                            AND d.owner_membership_id=nullif(current_setting('craftos.membership_id',true),'')::uuid))
                WITH CHECK (current_setting('craftos.operation',true)='dms.scan'
                    AND state::text=ANY(ARRAY['ready'::varchar,'rejected'::varchar,'unavailable'::varchar]::text[])
                    AND EXISTS (SELECT 1 FROM documents.document_record d
                        WHERE d.tenant_id=file_version.tenant_id AND d.id=file_version.document_id
                            AND d.owner_membership_id=nullif(current_setting('craftos.membership_id',true),'')::uuid));
            ALTER POLICY mobile_contract_9 ON documents.quarantine
                USING (current_setting('craftos.operation',true) IN ('dms.add','dms.scan')
                    AND EXISTS (SELECT 1 FROM documents.file_version v
                        WHERE v.tenant_id=quarantine.tenant_id AND v.id=quarantine.version_id
                            AND v.actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid));
            ALTER POLICY mobile_contract_10 ON documents.quarantine
                WITH CHECK (current_setting('craftos.operation',true)='dms.add' AND content IS NOT NULL
                    AND EXISTS (SELECT 1 FROM documents.file_version v
                        WHERE v.tenant_id=quarantine.tenant_id AND v.id=quarantine.version_id
                            AND v.actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid));
            ALTER POLICY mobile_contract_11 ON documents.quarantine
                USING (current_setting('craftos.operation',true)='dms.scan' AND content IS NOT NULL
                    AND EXISTS (SELECT 1 FROM documents.file_version v
                        WHERE v.tenant_id=quarantine.tenant_id AND v.id=quarantine.version_id
                            AND v.actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid))
                WITH CHECK (current_setting('craftos.operation',true)='dms.scan' AND content IS NULL
                    AND EXISTS (SELECT 1 FROM documents.file_version v
                        WHERE v.tenant_id=quarantine.tenant_id AND v.id=quarantine.version_id
                            AND v.actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid));
            ALTER POLICY mobile_contract_13 ON documents.file_index
                USING (EXISTS (SELECT 1 FROM documents.file_version v
                    WHERE v.tenant_id=file_index.tenant_id AND v.id=file_index.version_id AND v.state='ready'));
            ALTER POLICY mobile_contract_14 ON documents.file_index
                WITH CHECK (current_setting('craftos.operation',true)='dms.scan'
                    AND EXISTS (SELECT 1 FROM documents.file_version v
                        WHERE v.tenant_id=file_index.tenant_id AND v.id=file_index.version_id AND v.state='ready'));
            ALTER POLICY mobile_contract_17 ON documents.review_notice
                WITH CHECK (current_setting('craftos.operation',true)='dms.classify'
                    AND EXISTS (SELECT 1 FROM documents.document_record d
                        WHERE d.tenant_id=review_notice.tenant_id AND d.id=review_notice.document_id
                            AND d.revision=review_notice.revision AND d.responsible_id=review_notice.responsible_id
                            AND d.due_on=review_notice.due_on
                            AND d.owner_membership_id=nullif(current_setting('craftos.membership_id',true),'')::uuid));
            ALTER POLICY mobile_contract_19 ON documents.recognized_text
                USING (tenant_id=nullif(current_setting('craftos.tenant_id',true),'')::uuid
                    AND current_setting('craftos.operation',true) IN ('dms.read','dms.add')
                    AND EXISTS (SELECT 1 FROM documents.file_version v
                        WHERE v.tenant_id=recognized_text.tenant_id AND v.id=recognized_text.version_id
                            AND v.digest=recognized_text.digest AND v.state='ready'
                            AND v.format::text=ANY(ARRAY['pdf'::varchar,'png'::varchar]::text[])));
            ALTER POLICY mobile_contract_21 ON documents.recognized_text
                WITH CHECK (current_setting('craftos.operation',true)='dms.add'
                    AND actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid
                    AND EXISTS (SELECT 1 FROM documents.file_version v JOIN documents.document_record d
                        ON d.tenant_id=v.tenant_id AND d.id=v.document_id
                        WHERE v.tenant_id=recognized_text.tenant_id AND v.id=recognized_text.version_id
                            AND d.owner_membership_id=nullif(current_setting('craftos.membership_id',true),'')::uuid));
            ALTER POLICY mobile_contract_22 ON documents.search_segment
                USING (tenant_id=nullif(current_setting('craftos.tenant_id',true),'')::uuid
                    AND nullif(current_setting('craftos.actor_id',true),'')::uuid IS NOT NULL
                    AND nullif(current_setting('craftos.membership_id',true),'')::uuid IS NOT NULL
                    AND current_setting('craftos.operation',true) IN ('dms.read','dms.scan')
                    AND EXISTS (SELECT 1 FROM documents.file_version v
                        WHERE v.tenant_id=search_segment.tenant_id AND v.id=search_segment.version_id
                            AND v.digest=search_segment.digest AND v.state='ready' AND v.format='txt'));
            EXECUTE reference_query INTO STRICT restored_policies;
            -- Both complete profiles, including stable typed dependencies, are
            -- fixed independently of the installation. See the #344 test record.
            IF encode(sha256(convert_to(expected_policies::text,'UTF8')),'hex')
                    IS DISTINCT FROM 'b00a102a9ce7279b002e49f1383f500c32d21c9d565cd1bf57f6e627e6da8888'
                OR encode(sha256(convert_to(restored_policies::text,'UTF8')),'hex')
                    IS DISTINCT FROM '4d107ca7eba5630be1d57c5fdaf6f81d5837622d37afcff39efdaae3494e1515'
            THEN RAISE EXCEPTION 'Unexpected DMS reference policy profile'; END IF;
            DROP POLICY mobile_contract_0 ON documents.document_record;
            DROP POLICY mobile_contract_1 ON documents.document_record;
            DROP POLICY mobile_contract_2 ON documents.document_record;
            DROP POLICY mobile_contract_3 ON documents.document_record;
            DROP POLICY mobile_contract_4 ON documents.file_version;
            DROP POLICY mobile_contract_5 ON documents.file_version;
            DROP POLICY mobile_contract_6 ON documents.file_version;
            DROP POLICY mobile_contract_7 ON documents.file_version;
            DROP POLICY mobile_contract_8 ON documents.quarantine;
            DROP POLICY mobile_contract_9 ON documents.quarantine;
            DROP POLICY mobile_contract_10 ON documents.quarantine;
            DROP POLICY mobile_contract_11 ON documents.quarantine;
            DROP POLICY mobile_contract_12 ON documents.file_index;
            DROP POLICY mobile_contract_13 ON documents.file_index;
            DROP POLICY mobile_contract_14 ON documents.file_index;
            DROP POLICY mobile_contract_15 ON documents.review_notice;
            DROP POLICY mobile_contract_16 ON documents.review_notice;
            DROP POLICY mobile_contract_17 ON documents.review_notice;
            DROP POLICY mobile_contract_18 ON documents.document_record;
            DROP POLICY mobile_contract_19 ON documents.recognized_text;
            DROP POLICY mobile_contract_20 ON documents.recognized_text;
            DROP POLICY mobile_contract_21 ON documents.recognized_text;
            DROP POLICY mobile_contract_22 ON documents.search_segment;
            DROP POLICY mobile_contract_23 ON documents.search_segment;
            DROP POLICY mobile_contract_24 ON documents.search_segment;
            DROP POLICY mobile_contract_25 ON documents.document_record;
            EXECUTE policy_query INTO STRICT actual_policies;
            IF actual_policies IS DISTINCT FROM expected_policies
                AND actual_policies IS DISTINCT FROM restored_policies
            THEN RAISE EXCEPTION 'Existing DMS policy definitions differ'; END IF;
            EXECUTE column_query INTO STRICT expected_columns;
            EXECUTE constraint_query INTO STRICT expected_constraints;
            EXECUTE index_query INTO STRICT expected_indexes;
            SELECT prosrc INTO STRICT expected_trigger FROM pg_proc
                WHERE oid='documents.check_mobile_media_receipt()'::regprocedure;
            -- PostgreSQL 18 catalogs table NOT NULL constraints as contype='n'.
            -- Verify their exact named, validated/enforced single-column inventory before pinning.
            IF current_setting('server_version_num')::integer / 10000 <> 18
                OR EXISTS (
                    WITH required(table_name,constraint_name,column_name) AS (VALUES
                        ('mobile_media_reservation','nn_media_reservation_tenant_id','tenant_id'),
                        ('mobile_media_reservation','nn_media_reservation_link_id','link_id'),
                        ('mobile_media_reservation','nn_media_reservation_company_id','company_id'),
                        ('mobile_media_reservation','nn_media_reservation_branch_id','branch_id'),
                        ('mobile_media_reservation','nn_media_reservation_actor_id','actor_id'),
                        ('mobile_media_reservation','nn_media_reservation_membership_id','membership_id'),
                        ('mobile_media_reservation','nn_media_reservation_employee_id','employee_id'),
                        ('mobile_media_reservation','nn_media_reservation_employee_revision','employee_revision'),
                        ('mobile_media_reservation','nn_media_reservation_appointment_id','appointment_id'),
                        ('mobile_media_reservation','nn_media_reservation_allocation_revision','allocation_revision'),
                        ('mobile_media_reservation','nn_media_reservation_assignment_id','assignment_id'),
                        ('mobile_media_reservation','nn_media_reservation_assignment_revision','assignment_revision'),
                        ('mobile_media_reservation','nn_media_reservation_customer_id','customer_id'),
                        ('mobile_media_reservation','nn_media_reservation_project_id','project_id'),
                        ('mobile_media_reservation','nn_media_reservation_project_revision','project_revision'),
                        ('mobile_media_reservation','nn_media_reservation_task_id','task_id'),
                        ('mobile_media_reservation','nn_media_reservation_package_id','package_id'),
                        ('mobile_media_reservation','nn_media_reservation_order_id','order_id'),
                        ('mobile_media_reservation','nn_media_reservation_site_id','site_id'),
                        ('mobile_media_reservation','nn_media_reservation_device_id','device_id'),
                        ('mobile_media_reservation','nn_media_reservation_capture_revision','capture_revision'),
                        ('mobile_media_reservation','nn_media_reservation_captured_at','captured_at'),
                        ('mobile_media_reservation','nn_media_reservation_media_id','media_id'),
                        ('mobile_media_reservation','nn_media_reservation_original_revision','original_revision'),
                        ('mobile_media_reservation','nn_media_reservation_format','format'),
                        ('mobile_media_reservation','nn_media_reservation_size','size'),
                        ('mobile_media_reservation','nn_media_reservation_digest','digest'),
                        ('mobile_media_reservation','nn_media_reservation_document_id','document_id'),
                        ('mobile_media_reservation','nn_media_reservation_version_id','version_id'),
                        ('mobile_media_reservation','nn_media_reservation_version','version'),
                        ('mobile_media_reservation','nn_media_reservation_object_path','object_path'),
                        ('mobile_media_reservation','nn_media_reservation_reserved_at','reserved_at'),
                        ('mobile_media_receipt','nn_media_receipt_tenant_id','tenant_id'),
                        ('mobile_media_receipt','nn_media_receipt_link_id','link_id'),
                        ('mobile_media_receipt','nn_media_receipt_document_id','document_id'),
                        ('mobile_media_receipt','nn_media_receipt_version_id','version_id'),
                        ('mobile_media_receipt','nn_media_receipt_version','version'),
                        ('mobile_media_receipt','nn_media_receipt_digest','digest'),
                        ('mobile_media_receipt','nn_media_receipt_object_path','object_path'),
                        ('mobile_media_receipt','nn_media_receipt_committed_at','committed_at')
                    ), actual AS (
                        SELECT r.relname::text,c.conname::text,a.attname::text
                        FROM pg_constraint c JOIN pg_class r ON r.oid=c.conrelid
                        JOIN pg_attribute a ON a.attrelid=r.oid AND c.conkey=ARRAY[a.attnum]
                        WHERE r.oid IN ('documents.mobile_media_reservation'::regclass,'documents.mobile_media_receipt'::regclass)
                            AND c.contype='n' AND c.convalidated AND c.conenforced AND NOT c.condeferrable
                            AND NOT c.condeferred AND a.attnotnull AND NOT a.attisdropped
                    )
                    (TABLE required EXCEPT TABLE actual) UNION ALL (TABLE actual EXCEPT TABLE required)
                ) OR EXISTS (
                    WITH required(table_name,constraint_name,constraint_type) AS (VALUES
                        ('document_record','ck_document_mobile_origin','c'),
                        ('document_record','ak_document_mobile_origin','u'),
                        ('file_version','ak_file_mobile_original','u'),
                        ('mobile_media_reservation','pk_mobile_media_reservation','p'),
                        ('mobile_media_reservation','ux_mobile_media_original','u'),
                        ('mobile_media_reservation','ux_mobile_media_document','u'),
                        ('mobile_media_reservation','ux_mobile_media_version','u'),
                        ('mobile_media_reservation','ak_mobile_media_document_scope','u'),
                        ('mobile_media_reservation','ak_mobile_media_receipt_source','u'),
                        ('mobile_media_reservation','ck_mobile_media_identity','c'),
                        ('mobile_media_reservation','ck_mobile_media_revisions','c'),
                        ('mobile_media_reservation','ck_mobile_media_original','c'),
                        ('mobile_media_reservation','ck_mobile_media_object_path','c'),
                        ('mobile_media_reservation','ck_mobile_media_time','c'),
                        ('mobile_media_reservation','fk_mobile_media_root','f'),
                        ('mobile_media_reservation','fk_mobile_media_file','f'),
                        ('document_record','fk_document_mobile_reservation','f'),
                        ('mobile_media_receipt','pk_mobile_media_receipt','p'),
                        ('mobile_media_receipt','ck_mobile_media_receipt_time','c'),
                        ('mobile_media_receipt','fk_mobile_media_receipt_source','f')
                    ), actual AS (
                        SELECT item->>'table',item->>'name',item->>'type'
                        FROM jsonb_array_elements(expected_constraints) AS constraints(item)
                        WHERE item->>'type'<>'n'
                    )
                    (TABLE required EXCEPT TABLE actual) UNION ALL (TABLE actual EXCEPT TABLE required)
                )
            THEN RAISE EXCEPTION 'Unexpected private media constraint inventory'; END IF;
            IF jsonb_array_length(expected_columns) <> 42 OR jsonb_array_length(expected_constraints) <> 60
                OR jsonb_array_length(expected_indexes) <> 9 OR jsonb_array_length(expected_policies) <> 26
            THEN RAISE EXCEPTION 'Unexpected private media catalog size'; END IF;
            EXECUTE marker_query INTO installed_slot,installed_bindings;
            IF installed_slot IS NULL THEN RAISE EXCEPTION 'Unexpected private media marker layout'; END IF;

            -- Retain the complete physical inventory. A logical copy can only
            -- compact the marker to 19 and these three local keys with it.
            -- Build the second reference here, never transform a runtime row.
            SELECT jsonb_agg(CASE WHEN item->>'table'='document_record'
                    AND item->>'column'='mobile_reservation_id' AND item->'number'=to_jsonb(installed_slot)
                THEN item || jsonb_build_object('number',19) ELSE item END ORDER BY pos)
            INTO compact_columns FROM jsonb_array_elements(expected_columns) WITH ORDINALITY e(item,pos);
            SELECT jsonb_agg(CASE WHEN item->>'table'='document_record' AND item->'columns'=to_jsonb(k.physical)
                THEN item || jsonb_build_object('columns',k.compact) ELSE item END ORDER BY pos)
            INTO compact_constraints FROM jsonb_array_elements(expected_constraints) WITH ORDINALITY e(item,pos)
            LEFT JOIN (VALUES
                ('ak_document_mobile_origin',ARRAY[1,2,installed_slot],ARRAY[1,2,19]),
                ('ck_document_mobile_origin',ARRAY[installed_slot,4,5,6,9,12,18,13,14,15,16,17],
                    ARRAY[19,4,5,6,9,12,18,13,14,15,16,17]),
                ('fk_document_mobile_reservation',ARRAY[1,installed_slot,2,7,8,3,4,5],ARRAY[1,19,2,7,8,3,4,5])
            ) k(name,physical,compact) ON k.name=item->>'name';
            -- Fixed PG 18.7 virgin source (c4172554), including both FK directions
            -- and the unique index. No restore or incoming catalog supplies this pin.
            IF encode(sha256(convert_to(jsonb_build_array(compact_columns,compact_constraints,
                    expected_indexes,installed_bindings)::text,'UTF8')),'hex') IS DISTINCT FROM
                    '4ffffcb1731d2f697abc9f88efabe622a54f0b59af90c92773116a49cb4758b3'
            THEN RAISE EXCEPTION 'Unexpected private media marker bindings'; END IF;
            EXECUTE format($readiness$
                CREATE FUNCTION documents.mobile_media_private_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog
                RETURN (
                    SELECT count(*)=9 AND coalesce(bool_and(c.relkind='r'
                        AND c.relowner=to_regrole('craftos_documents_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND (c.relname NOT IN ('mobile_media_reservation','mobile_media_receipt') OR (
                            NOT has_table_privilege('craftos_host_runtime',c.oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                            AND NOT has_any_column_privilege('craftos_host_runtime',c.oid,'SELECT,INSERT,UPDATE,REFERENCES')))
                        AND NOT EXISTS (SELECT 1 FROM aclexplode(coalesce(c.relacl,acldefault('r',c.relowner))) x
                            WHERE x.grantor<>c.relowner OR (x.grantee<>c.relowner AND
                                (x.grantee<>to_regrole('craftos_host_runtime') OR x.is_grantable
                                OR c.relname IN ('mobile_media_reservation','mobile_media_receipt'))))
                        AND NOT EXISTS (SELECT 1 FROM pg_attribute a
                            -- aclexplode is strict. A column without its own ACL yields no
                            -- rows; an empty array literal has no dimension in PostgreSQL 18.
                            CROSS JOIN LATERAL aclexplode(a.attacl) x
                            WHERE a.attrelid=c.oid AND a.attnum>0 AND NOT a.attisdropped
                            AND (x.grantor<>c.relowner OR (x.grantee<>c.relowner AND
                                (x.grantee<>to_regrole('craftos_host_runtime') OR x.is_grantable
                                OR c.relname IN ('mobile_media_reservation','mobile_media_receipt')))))
                    ),false)
                    FROM pg_class c WHERE c.relnamespace='documents'::regnamespace AND c.relname IN
                        ('document_record','file_version','quarantine','file_index','review_notice',
                         'recognized_text','search_segment','mobile_media_reservation','mobile_media_receipt')
                ) AND has_schema_privilege('craftos_host_runtime','documents','USAGE')
                  AND documents.runtime_grants_ok() AND documents.storage_grants_ok()
                  AND documents.versions_grants_ok() AND documents.search_grants_ok()
                  AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
                  AND EXISTS (
                    SELECT 1 FROM (%s) AS m(slot,bindings)
                    CROSS JOIN (%s) AS cols(profile)
                    CROSS JOIN (%s) AS cons(profile)
                    CROSS JOIN (%s) AS policies(profile)
                    -- REVOKE in Up writes both owner ACLs. pg_dump emits no
                    -- grants for these defaults, so a restored copy has two
                    -- implicit ACLs. Never pair a restored pair with a hole.
                    CROSS JOIN (
                        SELECT count(*)=2 AND bool_and(relacl IS NOT DISTINCT FROM acldefault('r',relowner)) AS installed,
                            count(*)=2 AND bool_and(relacl IS NULL) AS restored
                        FROM pg_class WHERE oid IN ('documents.mobile_media_reservation'::regclass,
                            'documents.mobile_media_receipt'::regclass)
                    ) AS ledgers
                    WHERE NOT has_column_privilege('craftos_host_runtime','documents.document_record',m.slot,'UPDATE')
                      AND m.bindings IS NOT DISTINCT FROM %L::jsonb
                      AND ((ledgers.installed AND m.slot=%L::smallint AND cols.profile IS NOT DISTINCT FROM %L::jsonb
                            AND cons.profile IS NOT DISTINCT FROM %L::jsonb
                            AND policies.profile IS NOT DISTINCT FROM %L::jsonb)
                        OR (ledgers.restored AND m.slot=19 AND cols.profile IS NOT DISTINCT FROM %L::jsonb
                            AND cons.profile IS NOT DISTINCT FROM %L::jsonb
                            AND policies.profile IS NOT DISTINCT FROM %L::jsonb)))
                  AND (SELECT count(*)=1 AND coalesce(bool_and(t.tgname='mobile_media_receipt_released'
                        AND t.tgfoid='documents.check_mobile_media_receipt()'::regprocedure
                        AND t.tgenabled='O' AND t.tgtype=7 AND t.tgconstraint=0 AND t.tgnargs=0
                        AND t.tgqual IS NULL AND t.tgattr::text=''),false)
                    FROM pg_trigger t WHERE NOT t.tgisinternal AND t.tgrelid IN
                        ('documents.mobile_media_reservation'::regclass,'documents.mobile_media_receipt'::regclass))
                  AND (SELECT count(*)=2 AND coalesce(bool_and(p.proowner=to_regrole('craftos_documents_owner')
                        AND NOT p.prosecdef AND p.pronargs=0
                        AND ((p.proname='check_mobile_media_receipt' AND p.provolatile='v'
                            AND p.prorettype='trigger'::regtype AND p.prosrc=%L
                            AND p.proconfig IS NOT DISTINCT FROM ARRAY['search_path=pg_catalog, documents']
                            AND NOT has_function_privilege('craftos_host_runtime',p.oid,'EXECUTE'))
                         OR (p.proname='mobile_media_private_ok' AND p.provolatile='s'
                            AND p.prorettype='boolean'::regtype
                            AND p.proconfig IS NOT DISTINCT FROM ARRAY['search_path=pg_catalog']
                            AND has_function_privilege('craftos_host_runtime',p.oid,'EXECUTE')
                            AND NOT has_function_privilege('craftos_host_runtime',p.oid,'EXECUTE WITH GRANT OPTION')
                            AND (SELECT count(*)=1 FROM aclexplode(p.proacl) x
                                WHERE x.grantee=to_regrole('craftos_host_runtime') AND x.grantor=p.proowner
                                AND x.privilege_type='EXECUTE' AND NOT x.is_grantable)))
                        AND NOT EXISTS (SELECT 1 FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) x
                            WHERE x.grantor<>p.proowner OR x.privilege_type<>'EXECUTE'
                                OR (x.grantee<>p.proowner AND (p.proname<>'mobile_media_private_ok'
                                    OR x.grantee<>to_regrole('craftos_host_runtime') OR x.is_grantable)))),false)
                    FROM pg_proc p WHERE p.pronamespace='documents'::regnamespace
                        AND p.proname IN ('check_mobile_media_receipt','mobile_media_private_ok'))
                  AND EXISTS (SELECT 1 FROM pg_roles WHERE rolname='craftos_documents_owner'
                        AND NOT rolcanlogin AND NOT rolsuper AND NOT rolbypassrls AND NOT rolcreaterole
                        AND NOT rolcreatedb AND NOT rolreplication AND NOT rolinherit)
                  AND NOT EXISTS (SELECT 1 FROM pg_auth_members WHERE member=to_regrole('craftos_documents_owner'))
                  AND (SELECT count(*)=1 AND coalesce(bool_and(member=to_regrole('craftos_host_migrator')
                        AND set_option AND NOT inherit_option AND NOT admin_option),false)
                    FROM pg_auth_members WHERE roleid=to_regrole('craftos_documents_owner'));
            $readiness$,index_query,expected_indexes::text,marker_query,column_query,constraint_query,policy_query,
                installed_bindings::text,installed_slot,expected_columns::text,expected_constraints::text,
                CASE WHEN actual_policies IS NOT DISTINCT FROM expected_policies THEN expected_policies::text ELSE restored_policies::text END,
                compact_columns::text,compact_constraints::text,restored_policies::text,expected_trigger);
            PERFORM set_config('search_path',old_path,true);
        END $private_contract$;
        REVOKE ALL ON FUNCTION documents.mobile_media_private_ok() FROM PUBLIC;
        REVOKE ALL ON FUNCTION documents.check_mobile_media_receipt() FROM craftos_host_runtime;
        REVOKE ALL ON FUNCTION documents.mobile_media_private_ok() FROM craftos_host_runtime;
        GRANT EXECUTE ON FUNCTION documents.mobile_media_private_ok() TO craftos_host_runtime;
        DO $$ BEGIN
            IF current_user <> 'craftos_documents_owner'
                OR NOT has_schema_privilege('craftos_host_runtime','documents','USAGE')
                OR documents.mobile_media_private_ok() IS DISTINCT FROM true
            THEN RAISE EXCEPTION 'Private media foundation is not inert'; END IF;
        END $$;
        """);

    // Only the inert, empty foundation is reversible. FORCE RLS prevents the
    // migration owner from establishing emptiness without temporary owner-only
    // SELECT policies. Both the checks and removals are in the same migration
    // transaction, under exclusive locks; a nonempty ledger aborts everything.
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE documents.document_record,documents.file_version,documents.mobile_media_reservation,documents.mobile_media_receipt IN ACCESS EXCLUSIVE MODE;
        DO $down_owner_guard$ BEGIN
            IF current_user <> 'craftos_documents_owner' OR documents.mobile_media_private_ok() IS DISTINCT FROM true
            THEN RAISE EXCEPTION 'Private media foundation differs; refuse downgrade.'; END IF;
        END $down_owner_guard$;
        CREATE POLICY mobile_empty_rollback ON documents.mobile_media_reservation FOR SELECT TO craftos_documents_owner USING (true);
        CREATE POLICY mobile_empty_rollback ON documents.mobile_media_receipt FOR SELECT TO craftos_documents_owner USING (true);
        CREATE POLICY mobile_empty_rollback ON documents.document_record FOR SELECT TO craftos_documents_owner USING (true);
        DO $$ BEGIN
            IF current_user <> 'craftos_documents_owner'
                OR EXISTS (SELECT 1 FROM documents.mobile_media_reservation)
                OR EXISTS (SELECT 1 FROM documents.mobile_media_receipt)
                OR EXISTS (SELECT 1 FROM documents.document_record WHERE mobile_reservation_id IS NOT NULL)
            THEN RAISE EXCEPTION 'Mobile media history cannot be removed by downgrade; restore a verified pre-upgrade backup.'; END IF;
        END $$;
        DROP POLICY mobile_empty_rollback ON documents.document_record;
        DROP POLICY mobile_empty_rollback ON documents.mobile_media_receipt;
        DROP POLICY mobile_empty_rollback ON documents.mobile_media_reservation;
        DROP FUNCTION documents.mobile_media_private_ok();
        DROP TRIGGER mobile_media_receipt_released ON documents.mobile_media_receipt;
        DROP FUNCTION documents.check_mobile_media_receipt();
        ALTER TABLE documents.document_record DROP CONSTRAINT fk_document_mobile_reservation;
        DROP TABLE documents.mobile_media_receipt;
        DROP TABLE documents.mobile_media_reservation;
        DROP POLICY mobile_origin_hidden ON documents.document_record;
        ALTER TABLE documents.file_version DROP CONSTRAINT ak_file_mobile_original;
        ALTER TABLE documents.document_record DROP CONSTRAINT ak_document_mobile_origin;
        ALTER TABLE documents.document_record DROP CONSTRAINT ck_document_mobile_origin;
        ALTER TABLE documents.document_record DROP COLUMN mobile_reservation_id;
        """);
}

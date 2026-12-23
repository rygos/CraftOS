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
            tenant_id uuid NOT NULL, link_id uuid NOT NULL, company_id uuid NOT NULL, branch_id uuid NOT NULL,
            actor_id uuid NOT NULL, membership_id uuid NOT NULL, employee_id uuid NOT NULL, employee_revision bigint NOT NULL,
            appointment_id uuid NOT NULL, allocation_revision bigint NOT NULL, team_id uuid,
            assignment_id uuid NOT NULL, assignment_revision bigint NOT NULL,
            customer_id uuid NOT NULL, project_id uuid NOT NULL, project_revision bigint NOT NULL,
            task_id uuid NOT NULL, package_id uuid NOT NULL, order_id uuid NOT NULL, site_id uuid NOT NULL,
            device_id uuid NOT NULL, capture_revision bigint NOT NULL, captured_at timestamptz NOT NULL,
            media_id uuid NOT NULL, original_revision bigint NOT NULL,
            format varchar(8) NOT NULL, size integer NOT NULL, digest varchar(64) NOT NULL,
            document_id uuid NOT NULL, version_id uuid NOT NULL, version bigint NOT NULL,
            object_path varchar(118) NOT NULL, reserved_at timestamptz NOT NULL,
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
            tenant_id uuid NOT NULL, link_id uuid NOT NULL, document_id uuid NOT NULL, version_id uuid NOT NULL,
            version bigint NOT NULL, digest varchar(64) NOT NULL, object_path varchar(118) NOT NULL, committed_at timestamptz NOT NULL,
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

        CREATE FUNCTION documents.mobile_media_private_ok() RETURNS boolean
        LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog
        RETURN (
            SELECT count(*)=2 AND bool_and(c.relowner=to_regrole('craftos_documents_owner')
                AND c.relrowsecurity AND c.relforcerowsecurity
                AND NOT has_table_privilege('craftos_host_runtime',c.oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                AND NOT has_any_column_privilege('craftos_host_runtime',c.oid,'SELECT,INSERT,UPDATE,REFERENCES'))
            FROM pg_class c WHERE c.relnamespace='documents'::regnamespace
                AND c.relname IN ('mobile_media_reservation','mobile_media_receipt')
        ) AND NOT EXISTS (
            SELECT 1 FROM pg_policy p WHERE p.polrelid IN ('documents.mobile_media_reservation'::regclass,'documents.mobile_media_receipt'::regclass)
        ) AND (
            SELECT count(*)=1 AND bool_and(NOT p.polpermissive AND p.polcmd='*'
                AND p.polroles=ARRAY[to_regrole('craftos_host_runtime')::oid]
                AND pg_get_expr(p.polqual,p.polrelid,false)='(mobile_reservation_id IS NULL)'
                AND pg_get_expr(p.polwithcheck,p.polrelid,false)='(mobile_reservation_id IS NULL)')
            FROM pg_policy p WHERE p.polrelid='documents.document_record'::regclass AND p.polname='mobile_origin_hidden'
        ) AND NOT has_column_privilege('craftos_host_runtime','documents.document_record','mobile_reservation_id','UPDATE')
          AND EXISTS (SELECT 1 FROM pg_trigger t JOIN pg_proc p ON p.oid=t.tgfoid
            WHERE t.tgrelid='documents.mobile_media_receipt'::regclass AND t.tgname='mobile_media_receipt_released'
                AND t.tgenabled='O' AND NOT t.tgisinternal AND NOT p.prosecdef
                AND p.proname='check_mobile_media_receipt' AND p.proowner=to_regrole('craftos_documents_owner'));
        REVOKE ALL ON FUNCTION documents.mobile_media_private_ok() FROM PUBLIC;
        DO $$ BEGIN
            IF current_user <> 'craftos_documents_owner' OR documents.mobile_media_private_ok() IS DISTINCT FROM true
            THEN RAISE EXCEPTION 'Private media foundation is not inert'; END IF;
        END $$;
        """);

    // Only the inert, empty foundation is reversible. FORCE RLS prevents the
    // migration owner from establishing emptiness without temporary owner-only
    // SELECT policies. Both the checks and removals are in the same migration
    // transaction, under exclusive locks; a nonempty ledger aborts everything.
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE documents.document_record,documents.file_version,documents.mobile_media_reservation,documents.mobile_media_receipt IN ACCESS EXCLUSIVE MODE;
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

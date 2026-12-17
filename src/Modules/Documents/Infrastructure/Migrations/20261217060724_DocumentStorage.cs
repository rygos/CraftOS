using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Documents.Migrations
{
    /// <inheritdoc />
    public partial class DocumentStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "document_record",
                schema: "documents",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    property_id = table.Column<Guid>(type: "uuid", nullable: true),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    equipment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    team = table.Column<bool>(type: "boolean", nullable: false),
                    title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    category = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    document_date = table.Column<DateOnly>(type: "date", nullable: true),
                    responsible_id = table.Column<Guid>(type: "uuid", nullable: true),
                    due_on = table.Column<DateOnly>(type: "date", nullable: true),
                    completed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_document_record", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_document_record_equipment", "equipment_id IS NULL OR property_id IS NOT NULL");
                    table.CheckConstraint("ck_document_record_review", "(category IS NULL AND document_date IS NULL AND responsible_id IS NULL AND due_on IS NULL AND completed_at IS NULL)\nOR (category IS NOT NULL AND category IN ('invoice','contract','report') AND document_date IS NOT NULL\n    AND responsible_id IS NOT NULL AND due_on IS NOT NULL AND due_on >= document_date)");
                    table.CheckConstraint("ck_document_record_revision", "revision >= 1");
                    table.CheckConstraint("ck_document_record_title", "length(btrim(title)) > 0");
                });

            migrationBuilder.CreateTable(
                name: "file_version",
                schema: "documents",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    file_name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    format = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    size = table.Column<int>(type: "integer", nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    checked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_file_version", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_file_version_digest", "digest ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_file_version_format", "format IN ('pdf','png','txt')");
                    table.CheckConstraint("ck_file_version_number", "version >= 1");
                    table.CheckConstraint("ck_file_version_size", "size BETWEEN 8 AND 4194304");
                    table.CheckConstraint("ck_file_version_state", "(state IN ('pending','unavailable') AND checked_at IS NULL)\nOR (state IN ('ready','rejected') AND checked_at IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_file_document",
                        columns: x => new { x.tenant_id, x.document_id },
                        principalSchema: "documents",
                        principalTable: "document_record",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "review_notice",
                schema: "documents",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    responsible_id = table.Column<Guid>(type: "uuid", nullable: false),
                    due_on = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_review_notice", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_review_notice_revision", "revision > 1");
                    table.ForeignKey(
                        name: "fk_notice_document",
                        columns: x => new { x.tenant_id, x.document_id },
                        principalSchema: "documents",
                        principalTable: "document_record",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "file_index",
                schema: "documents",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    subject = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    released_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_file_index", x => new { x.tenant_id, x.version_id });
                    table.ForeignKey(
                        name: "fk_index_file",
                        columns: x => new { x.tenant_id, x.version_id },
                        principalSchema: "documents",
                        principalTable: "file_version",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "quarantine",
                schema: "documents",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quarantine", x => new { x.tenant_id, x.version_id });
                    table.CheckConstraint("ck_quarantine_limit", "content IS NULL OR octet_length(content) BETWEEN 8 AND 4194304");
                    table.ForeignKey(
                        name: "fk_quarantine_file",
                        columns: x => new { x.tenant_id, x.version_id },
                        principalSchema: "documents",
                        principalTable: "file_version",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_document_customer",
                schema: "documents",
                table: "document_record",
                columns: new[] { "tenant_id", "customer_id", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_document_equipment",
                schema: "documents",
                table: "document_record",
                columns: new[] { "tenant_id", "equipment_id", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_document_project",
                schema: "documents",
                table: "document_record",
                columns: new[] { "tenant_id", "project_id", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_document_property",
                schema: "documents",
                table: "document_record",
                columns: new[] { "tenant_id", "property_id", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_file_subject",
                schema: "documents",
                table: "file_index",
                columns: new[] { "tenant_id", "subject" });

            migrationBuilder.CreateIndex(
                name: "ux_file_version",
                schema: "documents",
                table: "file_version",
                columns: new[] { "tenant_id", "document_id", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_review_due",
                schema: "documents",
                table: "review_notice",
                columns: new[] { "tenant_id", "responsible_id", "due_on", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_review_once",
                schema: "documents",
                table: "review_notice",
                columns: new[] { "tenant_id", "document_id", "revision" },
                unique: true);

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON documents.document_record TO craftos_host_runtime;
                GRANT UPDATE (revision, category, document_date, responsible_id, due_on, completed_at) ON documents.document_record TO craftos_host_runtime;
                ALTER TABLE documents.document_record ENABLE ROW LEVEL SECURITY;
                ALTER TABLE documents.document_record FORCE ROW LEVEL SECURITY;
                CREATE POLICY document_scope ON documents.document_record AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('dms.read','dms.add','dms.scan','dms.classify','dms.complete'));
                CREATE POLICY document_read ON documents.document_record FOR SELECT TO craftos_host_runtime
                    USING ((owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                       OR responsible_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                       OR (team AND current_setting('craftos.dms_team', true) = 'yes')));
                CREATE POLICY document_insert ON documents.document_record FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'dms.add' AND (owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid)
                       AND revision = 1 AND category IS NULL AND (NOT team OR current_setting('craftos.dms_team', true) = 'yes'));
                CREATE POLICY document_update ON documents.document_record FOR UPDATE TO craftos_host_runtime
                    USING (((current_setting('craftos.operation', true) = 'dms.classify' AND (owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid)) OR
                        (current_setting('craftos.operation', true) = 'dms.complete' AND responsible_id = nullif(current_setting('craftos.membership_id', true), '')::uuid)) AND completed_at IS NULL)
                    WITH CHECK ((current_setting('craftos.operation', true) = 'dms.classify' AND (owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid) AND completed_at IS NULL)
                        OR (current_setting('craftos.operation', true) = 'dms.complete' AND responsible_id = nullif(current_setting('craftos.membership_id', true), '')::uuid AND completed_at IS NOT NULL));

                GRANT SELECT, INSERT ON documents.file_version TO craftos_host_runtime;
                GRANT UPDATE (state, checked_at) ON documents.file_version TO craftos_host_runtime;
                ALTER TABLE documents.file_version ENABLE ROW LEVEL SECURITY;
                ALTER TABLE documents.file_version FORCE ROW LEVEL SECURITY;
                CREATE POLICY document_scope ON documents.file_version AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('dms.read','dms.add','dms.scan','dms.classify','dms.complete'));
                CREATE POLICY document_read ON documents.file_version FOR SELECT TO craftos_host_runtime
                    USING (EXISTS (SELECT 1 FROM documents.document_record d
                        WHERE (d.tenant_id,d.id) = (file_version.tenant_id,file_version.document_id)) AND (state = 'ready' OR EXISTS (SELECT 1 FROM documents.document_record d
                        WHERE (d.tenant_id,d.id) = (file_version.tenant_id,file_version.document_id) AND d.owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid)));
                CREATE POLICY document_insert ON documents.file_version FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'dms.add' AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND state = 'pending' AND EXISTS (SELECT 1 FROM documents.document_record d
                        WHERE (d.tenant_id,d.id) = (file_version.tenant_id,file_version.document_id) AND d.owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid));
                CREATE POLICY document_update ON documents.file_version FOR UPDATE TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'dms.scan' AND state IN ('pending','unavailable') AND EXISTS (SELECT 1 FROM documents.document_record d
                        WHERE (d.tenant_id,d.id) = (file_version.tenant_id,file_version.document_id) AND d.owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid))
                    WITH CHECK (current_setting('craftos.operation', true) = 'dms.scan' AND state IN ('ready','rejected','unavailable') AND EXISTS (SELECT 1 FROM documents.document_record d
                        WHERE (d.tenant_id,d.id) = (file_version.tenant_id,file_version.document_id) AND d.owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid));

                GRANT SELECT, INSERT ON documents.quarantine TO craftos_host_runtime;
                GRANT UPDATE (content) ON documents.quarantine TO craftos_host_runtime;
                ALTER TABLE documents.quarantine ENABLE ROW LEVEL SECURITY;
                ALTER TABLE documents.quarantine FORCE ROW LEVEL SECURITY;
                CREATE POLICY document_scope ON documents.quarantine AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('dms.read','dms.add','dms.scan','dms.classify','dms.complete'));
                CREATE POLICY document_read ON documents.quarantine FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('dms.add','dms.scan') AND EXISTS (SELECT 1 FROM documents.file_version v
                        WHERE (v.tenant_id,v.id) = (quarantine.tenant_id,quarantine.version_id) AND v.actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid));
                CREATE POLICY document_insert ON documents.quarantine FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'dms.add' AND content IS NOT NULL AND EXISTS (SELECT 1 FROM documents.file_version v
                        WHERE (v.tenant_id,v.id) = (quarantine.tenant_id,quarantine.version_id) AND v.actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid));
                CREATE POLICY document_update ON documents.quarantine FOR UPDATE TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'dms.scan' AND content IS NOT NULL AND EXISTS (SELECT 1 FROM documents.file_version v
                        WHERE (v.tenant_id,v.id) = (quarantine.tenant_id,quarantine.version_id) AND v.actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid))
                    WITH CHECK (current_setting('craftos.operation', true) = 'dms.scan' AND content IS NULL AND EXISTS (SELECT 1 FROM documents.file_version v
                        WHERE (v.tenant_id,v.id) = (quarantine.tenant_id,quarantine.version_id) AND v.actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid));

                GRANT SELECT, INSERT ON documents.file_index TO craftos_host_runtime;
                ALTER TABLE documents.file_index ENABLE ROW LEVEL SECURITY;
                ALTER TABLE documents.file_index FORCE ROW LEVEL SECURITY;
                CREATE POLICY document_scope ON documents.file_index AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('dms.read','dms.add','dms.scan','dms.classify','dms.complete'));
                CREATE POLICY document_read ON documents.file_index FOR SELECT TO craftos_host_runtime
                    USING (EXISTS (SELECT 1 FROM documents.file_version v
                        WHERE (v.tenant_id,v.id) = (file_index.tenant_id,file_index.version_id) AND v.state = 'ready'));
                CREATE POLICY document_insert ON documents.file_index FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'dms.scan' AND EXISTS (SELECT 1 FROM documents.file_version v
                        WHERE (v.tenant_id,v.id) = (file_index.tenant_id,file_index.version_id) AND v.state = 'ready'));

                GRANT SELECT, INSERT ON documents.review_notice TO craftos_host_runtime;
                ALTER TABLE documents.review_notice ENABLE ROW LEVEL SECURITY;
                ALTER TABLE documents.review_notice FORCE ROW LEVEL SECURITY;
                CREATE POLICY document_scope ON documents.review_notice AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('dms.read','dms.add','dms.scan','dms.classify','dms.complete'));
                CREATE POLICY document_read ON documents.review_notice FOR SELECT TO craftos_host_runtime
                    USING (responsible_id = nullif(current_setting('craftos.membership_id', true), '')::uuid AND EXISTS (SELECT 1 FROM documents.document_record d
                        WHERE (d.tenant_id,d.id) = (review_notice.tenant_id,review_notice.document_id)));
                CREATE POLICY document_insert ON documents.review_notice FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'dms.classify' AND EXISTS (SELECT 1 FROM documents.document_record d
                        WHERE (d.tenant_id,d.id,d.revision,d.responsible_id,d.due_on)
                            = (review_notice.tenant_id,review_notice.document_id,review_notice.revision,
                               review_notice.responsible_id,review_notice.due_on)
                        AND d.owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid));

                CREATE FUNCTION documents.storage_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid) = 5 AND bool_and(
                        c.relowner = to_regrole('craftos_documents_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum,
                            'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') =
                            ((c.relname = 'document_record' AND a.attname IN ('revision','category','document_date','responsible_id','due_on','completed_at'))
                             OR (c.relname = 'file_version' AND a.attname IN ('state','checked_at'))
                             OR (c.relname = 'quarantine' AND a.attname IN ('content'))))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'documents'::regnamespace
                      AND c.relname IN ('document_record','file_version','quarantine','file_index','review_notice')
                      AND a.attnum > 0 AND NOT a.attisdropped
                );
                REVOKE ALL ON FUNCTION documents.storage_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION documents.storage_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION documents.storage_grants_ok();");
            migrationBuilder.DropTable(
                name: "file_index",
                schema: "documents");

            migrationBuilder.DropTable(
                name: "quarantine",
                schema: "documents");

            migrationBuilder.DropTable(
                name: "review_notice",
                schema: "documents");

            migrationBuilder.DropTable(
                name: "file_version",
                schema: "documents");

            migrationBuilder.DropTable(
                name: "document_record",
                schema: "documents");
        }
    }
}

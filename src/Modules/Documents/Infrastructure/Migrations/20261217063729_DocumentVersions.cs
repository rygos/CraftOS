using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Documents.Migrations
{
    /// <inheritdoc />
    public partial class DocumentVersions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_file_version_format",
                schema: "documents",
                table: "file_version");

            migrationBuilder.AddColumn<Guid>(
                name: "parent_id",
                schema: "documents",
                table: "file_version",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reason",
                schema: "documents",
                table: "file_version",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "incoming",
                schema: "documents",
                table: "document_record",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddUniqueConstraint(
                name: "ak_file_document_version",
                schema: "documents",
                table: "file_version",
                columns: new[] { "tenant_id", "document_id", "id" });

            migrationBuilder.CreateTable(
                name: "recognized_text",
                schema: "documents",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    content = table.Column<string>(type: "text", nullable: false),
                    confidence = table.Column<int>(type: "integer", nullable: false),
                    pages = table.Column<int>(type: "integer", nullable: false),
                    engine = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_recognized_text", x => new { x.tenant_id, x.version_id });
                    table.CheckConstraint("ck_recognition_content", "length(btrim(content)) > 0 AND octet_length(content) <= 131072");
                    table.CheckConstraint("ck_recognition_digest", "digest ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_recognition_engine", "length(btrim(engine)) > 0");
                    table.CheckConstraint("ck_recognition_quality", "confidence BETWEEN 0 AND 100 AND pages BETWEEN 1 AND 10");
                    table.ForeignKey(
                        name: "fk_recognition_version",
                        columns: x => new { x.tenant_id, x.version_id },
                        principalSchema: "documents",
                        principalTable: "file_version",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_file_version_tenant_id_document_id_parent_id",
                schema: "documents",
                table: "file_version",
                columns: new[] { "tenant_id", "document_id", "parent_id" });

            migrationBuilder.CreateIndex(
                name: "ux_one_incoming_version",
                schema: "documents",
                table: "file_version",
                columns: new[] { "tenant_id", "document_id" },
                unique: true,
                filter: "state IN ('pending','unavailable')");

            migrationBuilder.CreateIndex(
                name: "ux_one_ready_successor",
                schema: "documents",
                table: "file_version",
                columns: new[] { "tenant_id", "parent_id" },
                unique: true,
                filter: "state = 'ready' AND parent_id IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_file_version_format",
                schema: "documents",
                table: "file_version",
                sql: "format IN ('pdf','png','txt','odt')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_file_version_parent",
                schema: "documents",
                table: "file_version",
                sql: "(version = 1 AND parent_id IS NULL AND reason IS NULL) OR\n(version > 1 AND parent_id IS NOT NULL AND parent_id <> id AND reason IS NOT NULL AND length(btrim(reason)) > 0)");

            migrationBuilder.AddForeignKey(
                name: "fk_file_parent",
                schema: "documents",
                table: "file_version",
                columns: new[] { "tenant_id", "document_id", "parent_id" },
                principalSchema: "documents",
                principalTable: "file_version",
                principalColumns: new[] { "tenant_id", "document_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                GRANT UPDATE (incoming) ON documents.document_record TO craftos_host_runtime;
                CREATE POLICY version_change ON documents.document_record FOR UPDATE TO craftos_host_runtime
                    USING (owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                       AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND ((NOT incoming AND current_setting('craftos.operation', true) = 'dms.add')
                         OR (incoming AND current_setting('craftos.operation', true) = 'dms.scan')))
                    WITH CHECK (owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                       AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND ((incoming AND current_setting('craftos.operation', true) = 'dms.add')
                         OR (NOT incoming AND current_setting('craftos.operation', true) = 'dms.scan')));

                GRANT SELECT, INSERT ON documents.recognized_text TO craftos_host_runtime;
                ALTER TABLE documents.recognized_text ENABLE ROW LEVEL SECURITY;
                ALTER TABLE documents.recognized_text FORCE ROW LEVEL SECURITY;
                CREATE POLICY recognition_scope ON documents.recognized_text AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                        AND current_setting('craftos.operation', true) IN ('dms.read','dms.add')
                        AND EXISTS (SELECT 1 FROM documents.file_version v
                            WHERE (v.tenant_id,v.id,v.digest) = (recognized_text.tenant_id,recognized_text.version_id,recognized_text.digest)
                                AND v.state = 'ready' AND v.format IN ('pdf','png')));
                CREATE POLICY recognition_read ON documents.recognized_text FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY recognition_add ON documents.recognized_text FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'dms.add'
                        AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                        AND EXISTS (SELECT 1 FROM documents.file_version v JOIN documents.document_record d
                            ON (d.tenant_id,d.id) = (v.tenant_id,v.document_id)
                            WHERE (v.tenant_id,v.id) = (recognized_text.tenant_id,recognized_text.version_id)
                                AND d.owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid));

                CREATE OR REPLACE FUNCTION documents.storage_grants_ok() RETURNS boolean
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
                            ((c.relname = 'document_record' AND a.attname IN ('revision','category','document_date','responsible_id','due_on','completed_at','incoming'))
                             OR (c.relname = 'file_version' AND a.attname IN ('state','checked_at'))
                             OR (c.relname = 'quarantine' AND a.attname IN ('content'))))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'documents'::regnamespace
                      AND c.relname IN ('document_record','file_version','quarantine','file_index','review_notice')
                      AND a.attnum > 0 AND NOT a.attisdropped
                );
                REVOKE ALL ON FUNCTION documents.storage_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION documents.storage_grants_ok() TO craftos_host_runtime;

                CREATE FUNCTION documents.versions_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT c.relowner = to_regrole('craftos_documents_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                    FROM pg_class c WHERE c.oid = 'documents.recognized_text'::regclass
                );
                REVOKE ALL ON FUNCTION documents.versions_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION documents.versions_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION documents.versions_grants_ok();
                DROP POLICY version_change ON documents.document_record;
                REVOKE UPDATE (incoming) ON documents.document_record FROM craftos_host_runtime;
                CREATE OR REPLACE FUNCTION documents.storage_grants_ok() RETURNS boolean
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
            migrationBuilder.DropForeignKey(
                name: "fk_file_parent",
                schema: "documents",
                table: "file_version");

            migrationBuilder.DropTable(
                name: "recognized_text",
                schema: "documents");

            migrationBuilder.DropUniqueConstraint(
                name: "ak_file_document_version",
                schema: "documents",
                table: "file_version");

            migrationBuilder.DropIndex(
                name: "IX_file_version_tenant_id_document_id_parent_id",
                schema: "documents",
                table: "file_version");

            migrationBuilder.DropIndex(
                name: "ux_one_incoming_version",
                schema: "documents",
                table: "file_version");

            migrationBuilder.DropIndex(
                name: "ux_one_ready_successor",
                schema: "documents",
                table: "file_version");

            migrationBuilder.DropCheckConstraint(
                name: "ck_file_version_format",
                schema: "documents",
                table: "file_version");

            migrationBuilder.DropCheckConstraint(
                name: "ck_file_version_parent",
                schema: "documents",
                table: "file_version");

            migrationBuilder.DropColumn(
                name: "parent_id",
                schema: "documents",
                table: "file_version");

            migrationBuilder.DropColumn(
                name: "reason",
                schema: "documents",
                table: "file_version");

            migrationBuilder.DropColumn(
                name: "incoming",
                schema: "documents",
                table: "document_record");

            migrationBuilder.AddCheckConstraint(
                name: "ck_file_version_format",
                schema: "documents",
                table: "file_version",
                sql: "format IN ('pdf','png','txt')");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Documents.Migrations
{
    /// <inheritdoc />
    public partial class VariantMedia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "documents");

            migrationBuilder.CreateTable(
                name: "article_file",
                schema: "documents",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    format = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    attribution = table.Column<string>(type: "character varying(180)", maxLength: 180, nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    withdrawn_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    withdrawn_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_article_file", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_article_file_format", "format IN ('png','pdf')");
                    table.CheckConstraint("ck_article_file_rights", "length(btrim(attribution)) > 0");
                    table.CheckConstraint("ck_article_file_size", "octet_length(content) BETWEEN 8 AND 524288");
                    table.CheckConstraint("ck_article_file_withdrawn", "(withdrawn_at IS NULL) = (withdrawn_by IS NULL)");
                });

            migrationBuilder.CreateIndex(
                name: "ix_article_file_variant",
                schema: "documents",
                table: "article_file",
                columns: new[] { "tenant_id", "variant_id", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_article_file_active",
                schema: "documents",
                table: "article_file",
                columns: new[] { "tenant_id", "variant_id", "digest" },
                unique: true,
                filter: "withdrawn_at IS NULL");

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT, UPDATE (withdrawn_by, withdrawn_at) ON documents.article_file TO craftos_host_runtime;
                ALTER TABLE documents.article_file ENABLE ROW LEVEL SECURITY;
                ALTER TABLE documents.article_file FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON documents.article_file AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('documents.read','documents.edit') AND (withdrawn_at IS NULL OR current_setting('craftos.operation', true) = 'documents.edit'));
                CREATE POLICY authorized_read ON documents.article_file FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON documents.article_file FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'documents.edit');

                CREATE POLICY original_file ON documents.article_file AS RESTRICTIVE FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid AND withdrawn_at IS NULL);
                CREATE POLICY withdrawal ON documents.article_file AS RESTRICTIVE FOR UPDATE TO craftos_host_runtime
                    USING (withdrawn_at IS NULL) WITH CHECK (withdrawn_at IS NOT NULL AND withdrawn_by = nullif(current_setting('craftos.actor_id', true), '')::uuid);

                CREATE FUNCTION documents.runtime_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid) = 1 AND bool_and(
                        c.relowner = to_regrole('craftos_documents_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'DELETE') = false
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE WITH GRANT OPTION')
                        AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') =
                            ((c.relname = 'article_file' AND a.attname IN ('withdrawn_by','withdrawn_at'))))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'documents'::regnamespace
                      AND c.relname IN ('article_file')
                      AND a.attnum > 0 AND NOT a.attisdropped
                );
                REVOKE ALL ON FUNCTION documents.runtime_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION documents.runtime_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION documents.runtime_grants_ok();");
            migrationBuilder.DropTable(
                name: "article_file",
                schema: "documents");
        }
    }
}

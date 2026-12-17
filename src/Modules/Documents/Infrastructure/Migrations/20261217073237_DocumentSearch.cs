using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Documents.Migrations
{
    /// <inheritdoc />
    public partial class DocumentSearch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "search_segment",
                schema: "documents",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    content = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_search_segment", x => new { x.tenant_id, x.version_id, x.position });
                    table.CheckConstraint("ck_search_segment_digest", "length(digest) = 64");
                    table.CheckConstraint("ck_search_segment_position", "position BETWEEN 0 AND 255");
                    table.CheckConstraint("ck_search_segment_size", "octet_length(content) BETWEEN 1 AND 131072");
                    table.ForeignKey(
                        name: "fk_search_segment_version",
                        columns: x => new { x.tenant_id, x.version_id },
                        principalSchema: "documents",
                        principalTable: "file_version",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql("""
                CREATE INDEX ix_search_segment_words ON documents.search_segment
                    USING gin (to_tsvector('simple'::regconfig, content));
                CREATE INDEX ix_recognized_text_words ON documents.recognized_text
                    USING gin (to_tsvector('simple'::regconfig, content));
                GRANT SELECT, INSERT ON documents.search_segment TO craftos_host_runtime;
                ALTER TABLE documents.search_segment ENABLE ROW LEVEL SECURITY;
                ALTER TABLE documents.search_segment FORCE ROW LEVEL SECURITY;
                CREATE POLICY segment_scope ON documents.search_segment AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                        AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                        AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                        AND current_setting('craftos.operation', true) IN ('dms.read','dms.scan')
                        AND EXISTS (SELECT 1 FROM documents.file_version v
                            WHERE (v.tenant_id,v.id,v.digest) = (search_segment.tenant_id,search_segment.version_id,search_segment.digest)
                                AND v.state = 'ready' AND v.format = 'txt'));
                CREATE POLICY segment_read ON documents.search_segment FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY segment_add ON documents.search_segment FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'dms.scan'
                        OR current_setting('craftos.search_backfill', true) = 'verified');
                CREATE FUNCTION documents.search_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT c.relrowsecurity AND c.relforcerowsecurity AND c.relowner = to_regrole('craftos_documents_owner')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 2 AND bool_and(indisvalid AND indisready)
                            FROM pg_index WHERE indexrelid IN (to_regclass('documents.ix_search_segment_words'),
                                                               to_regclass('documents.ix_recognized_text_words')))
                    FROM pg_class c WHERE c.oid = 'documents.search_segment'::regclass
                );
                REVOKE ALL ON FUNCTION documents.search_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION documents.search_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION documents.search_grants_ok(); DROP INDEX documents.ix_recognized_text_words;");
            migrationBuilder.DropTable(
                name: "search_segment",
                schema: "documents");
        }
    }
}

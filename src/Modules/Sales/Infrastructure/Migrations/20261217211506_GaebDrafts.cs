using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Sales.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class GaebDrafts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "gaeb_draft",
                schema: "sales",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    parent_revision = table.Column<long>(type: "bigint", nullable: true),
                    title = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    phase = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    positions = table.Column<int>(type: "integer", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    content = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gaeb_draft", x => new { x.tenant_id, x.company_id, x.id, x.revision });
                    table.CheckConstraint("ck_gaeb_digest", "source_digest ~ '^[0-9A-F]{64}$' AND request_digest ~ '^[0-9A-F]{64}$'");
                    table.CheckConstraint("ck_gaeb_parent", "(revision = 1 AND parent_revision IS NULL AND reason IS NULL)\nOR (revision > 1 AND parent_revision IS NOT NULL AND parent_revision = revision - 1\n    AND reason IS NOT NULL AND length(btrim(reason)) > 0)");
                    table.CheckConstraint("ck_gaeb_profile", "phase IN (81,83) AND version IN ('3.3','3.4') AND positions BETWEEN 1 AND 500\n    AND length(btrim(title)) > 0 AND length(content) BETWEEN 2 AND 6291456");
                    table.ForeignKey(
                        name: "fk_gaeb_previous",
                        columns: x => new { x.tenant_id, x.company_id, x.id, x.parent_revision },
                        principalSchema: "sales",
                        principalTable: "gaeb_draft",
                        principalColumns: new[] { "tenant_id", "company_id", "id", "revision" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_gaeb_parent",
                schema: "sales",
                table: "gaeb_draft",
                columns: new[] { "tenant_id", "company_id", "id", "parent_revision" });

            migrationBuilder.CreateIndex(
                name: "ux_gaeb_request",
                schema: "sales",
                table: "gaeb_draft",
                columns: new[] { "tenant_id", "company_id", "actor_id", "request_id" },
                unique: true);

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON sales.gaeb_draft TO craftos_host_runtime;
                ALTER TABLE sales.gaeb_draft ENABLE ROW LEVEL SECURITY;
                ALTER TABLE sales.gaeb_draft FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON sales.gaeb_draft AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON sales.gaeb_draft FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('sales.gaeb.read','sales.gaeb.import','sales.gaeb.export'));
                CREATE POLICY authorized_append ON sales.gaeb_draft FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) = 'sales.gaeb.import');

                CREATE FUNCTION sales.gaeb_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN sales.quote_approval_grants_ok() AND (
                    SELECT count(*) = 1 AND bool_and(
                        c.relowner = to_regrole('craftos_sales_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'sales'::regnamespace
                        AND c.relname IN ('gaeb_draft'))
                    ;
                REVOKE ALL ON FUNCTION sales.gaeb_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION sales.gaeb_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION sales.gaeb_grants_ok();
                """);
            migrationBuilder.DropTable(
                name: "gaeb_draft",
                schema: "sales");
        }
    }
}

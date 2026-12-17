using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Sales.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class QuoteDrafts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "quote_revision",
                schema: "sales",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    issued = table.Column<DateOnly>(type: "date", nullable: false),
                    valid_until = table.Column<DateOnly>(type: "date", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    content = table.Column<string>(type: "text", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quote_revision", x => new { x.tenant_id, x.company_id, x.id, x.revision });
                    table.CheckConstraint("ck_quote_content", "length(content) BETWEEN 2 AND 2097152");
                    table.CheckConstraint("ck_quote_dates", "valid_until >= issued");
                    table.CheckConstraint("ck_quote_digest", "digest ~ '^[0-9A-F]{64}$'");
                    table.CheckConstraint("ck_quote_revision", "revision >= 1");
                    table.CheckConstraint("ck_quote_title", "length(btrim(title)) > 0 AND currency ~ '^[A-Z]{3}$'");
                });

            migrationBuilder.CreateIndex(
                name: "ux_quote_request",
                schema: "sales",
                table: "quote_revision",
                columns: new[] { "tenant_id", "company_id", "actor_id", "request_id" },
                unique: true);

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON sales.quote_revision TO craftos_host_runtime;
                ALTER TABLE sales.quote_revision ENABLE ROW LEVEL SECURITY;
                ALTER TABLE sales.quote_revision FORCE ROW LEVEL SECURITY;
                CREATE POLICY quote_scope ON sales.quote_revision AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('sales.quote.read', 'sales.quote.edit', 'sales.quote.print'));
                CREATE POLICY quote_read ON sales.quote_revision FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY quote_create ON sales.quote_revision FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) = 'sales.quote.edit');
                CREATE FUNCTION sales.quote_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 1 AND bool_and(c.relrowsecurity AND c.relforcerowsecurity
                        AND c.relowner = to_regrole('craftos_sales_owner')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION'))
                    FROM pg_class c WHERE c.oid = to_regclass('sales.quote_revision')
                );
                REVOKE ALL ON FUNCTION sales.quote_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION sales.quote_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION sales.quote_grants_ok();");
            migrationBuilder.DropTable(
                name: "quote_revision",
                schema: "sales");
        }
    }
}

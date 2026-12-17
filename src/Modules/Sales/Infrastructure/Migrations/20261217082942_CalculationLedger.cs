using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Sales.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CalculationLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "sales");

            migrationBuilder.CreateTable(
                name: "cost_policy",
                schema: "sales",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    wage = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false),
                    rate = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false),
                    minimum_bps = table.Column<int>(type: "integer", nullable: false),
                    reason = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cost_policy", x => new { x.tenant_id, x.revision });
                    table.CheckConstraint("ck_policy_rates", "wage > 0 AND rate > 0 AND minimum_bps BETWEEN 0 AND 9999");
                    table.CheckConstraint("ck_policy_reason", "length(btrim(reason)) > 0 AND currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_policy_version", "revision >= 1");
                });

            migrationBuilder.CreateTable(
                name: "calculation",
                schema: "sales",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    policy_revision = table.Column<long>(type: "bigint", nullable: false),
                    title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    price_date = table.Column<DateOnly>(type: "date", nullable: false),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    rule = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    detail = table.Column<string>(type: "text", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_calculation", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_calculation_detail", "length(detail) BETWEEN 2 AND 1048576");
                    table.CheckConstraint("ck_calculation_digest", "digest ~ '^[0-9A-F]{64}$'");
                    table.CheckConstraint("ck_calculation_state", "state IN ('eligible','under-margin','incomplete')");
                    table.ForeignKey(
                        name: "fk_calculation_policy",
                        columns: x => new { x.tenant_id, x.policy_revision },
                        principalSchema: "sales",
                        principalTable: "cost_policy",
                        principalColumns: new[] { "tenant_id", "revision" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "estimate",
                schema: "sales",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    price_date = table.Column<DateOnly>(type: "date", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    net = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    content = table.Column<string>(type: "text", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_estimate", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_estimate_amount", "net > 0 AND currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_estimate_content", "length(content) BETWEEN 2 AND 524288");
                    table.ForeignKey(
                        name: "fk_estimate_calculation",
                        columns: x => new { x.tenant_id, x.id },
                        principalSchema: "sales",
                        principalTable: "calculation",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_calculation_tenant_id_policy_revision",
                schema: "sales",
                table: "calculation",
                columns: new[] { "tenant_id", "policy_revision" });

            migrationBuilder.CreateIndex(
                name: "ux_calculation_request",
                schema: "sales",
                table: "calculation",
                columns: new[] { "tenant_id", "actor_id", "request_id" },
                unique: true);

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON sales.cost_policy TO craftos_host_runtime;
                ALTER TABLE sales.cost_policy ENABLE ROW LEVEL SECURITY;
                ALTER TABLE sales.cost_policy FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON sales.cost_policy AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('sales.config.read','sales.config.edit','sales.cost.read','sales.cost.edit'));
                CREATE POLICY row_read ON sales.cost_policy FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY row_add ON sales.cost_policy FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) = 'sales.config.edit');
                GRANT SELECT, INSERT ON sales.calculation TO craftos_host_runtime;
                ALTER TABLE sales.calculation ENABLE ROW LEVEL SECURITY;
                ALTER TABLE sales.calculation FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON sales.calculation AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('sales.cost.read','sales.cost.edit'));
                CREATE POLICY row_read ON sales.calculation FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY row_add ON sales.calculation FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) = 'sales.cost.edit');
                GRANT SELECT, INSERT ON sales.estimate TO craftos_host_runtime;
                ALTER TABLE sales.estimate ENABLE ROW LEVEL SECURITY;
                ALTER TABLE sales.estimate FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON sales.estimate AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('sales.estimate.read','sales.cost.edit'));
                CREATE POLICY row_read ON sales.estimate FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY row_add ON sales.estimate FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) = 'sales.cost.edit'
                       AND EXISTS (SELECT 1 FROM sales.calculation c
                           WHERE (c.tenant_id,c.id,c.actor_id) = (estimate.tenant_id,estimate.id,estimate.actor_id)
                             AND c.state = 'eligible'));
                CREATE FUNCTION sales.calculation_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 3 AND bool_and(c.relrowsecurity AND c.relforcerowsecurity
                        AND c.relowner = to_regrole('craftos_sales_owner')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION'))
                    FROM pg_class c WHERE c.oid IN (to_regclass('sales.cost_policy'),to_regclass('sales.calculation'),to_regclass('sales.estimate'))
                );
                REVOKE ALL ON FUNCTION sales.calculation_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION sales.calculation_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION sales.calculation_grants_ok();");
            migrationBuilder.DropTable(
                name: "estimate",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "calculation",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "cost_policy",
                schema: "sales");
        }
    }
}

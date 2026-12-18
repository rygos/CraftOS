using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Inventory.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class StockLevels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "inventory");

            migrationBuilder.CreateTable(
                name: "stock_account",
                schema: "inventory",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    variant = table.Column<string>(type: "text", nullable: false),
                    unit = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_account", x => new { x.tenant_id, x.company_id, x.id });
                    table.CheckConstraint("ck_stock_account", "warehouse ~ '^[A-Z0-9][A-Z0-9._/-]*$' AND length(unit) > 0");
                });

            migrationBuilder.CreateTable(
                name: "stock_entry",
                schema: "inventory",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    delta = table.Column<decimal>(type: "numeric(15,6)", precision: 15, scale: 6, nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_entry", x => new { x.tenant_id, x.company_id, x.account_id, x.sequence });
                    table.CheckConstraint("ck_stock_entry", "sequence > 0 AND delta <> 0 AND abs(delta) <= 999999999.999999");
                    table.ForeignKey(
                        name: "fk_stock_entry_account",
                        columns: x => new { x.tenant_id, x.company_id, x.account_id },
                        principalSchema: "inventory",
                        principalTable: "stock_account",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_policy",
                schema: "inventory",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    minimum = table.Column<decimal>(type: "numeric(15,6)", precision: 15, scale: 6, nullable: false),
                    reorder = table.Column<decimal>(type: "numeric(15,6)", precision: 15, scale: 6, nullable: false),
                    target = table.Column<decimal>(type: "numeric(15,6)", precision: 15, scale: 6, nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_policy", x => new { x.tenant_id, x.company_id, x.account_id, x.revision });
                    table.CheckConstraint("ck_stock_policy", "revision > 0 AND minimum >= 0 AND minimum <= reorder AND reorder < target AND target <= 999999999.999999");
                    table.ForeignKey(
                        name: "fk_stock_policy_account",
                        columns: x => new { x.tenant_id, x.company_id, x.account_id },
                        principalSchema: "inventory",
                        principalTable: "stock_account",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_account_request",
                schema: "inventory",
                table: "stock_account",
                columns: new[] { "tenant_id", "company_id", "request_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_account_variant",
                schema: "inventory",
                table: "stock_account",
                columns: new[] { "tenant_id", "company_id", "warehouse", "variant_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_entry_request",
                schema: "inventory",
                table: "stock_entry",
                columns: new[] { "tenant_id", "company_id", "request_id" },
                unique: true);

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON inventory.stock_account TO craftos_host_runtime;
                ALTER TABLE inventory.stock_account ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.stock_account FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON inventory.stock_account AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON inventory.stock_account FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('inventory.read', 'inventory.open', 'inventory.change', 'inventory.post'));
                CREATE POLICY authorized_append ON inventory.stock_account FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('inventory.open'));

                GRANT SELECT, INSERT ON inventory.stock_policy TO craftos_host_runtime;
                ALTER TABLE inventory.stock_policy ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.stock_policy FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON inventory.stock_policy AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON inventory.stock_policy FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('inventory.read', 'inventory.open', 'inventory.change', 'inventory.post'));
                CREATE POLICY authorized_append ON inventory.stock_policy FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('inventory.open', 'inventory.change'));

                GRANT SELECT, INSERT ON inventory.stock_entry TO craftos_host_runtime;
                ALTER TABLE inventory.stock_entry ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.stock_entry FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON inventory.stock_entry AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON inventory.stock_entry FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('inventory.read', 'inventory.open', 'inventory.change', 'inventory.post'));
                CREATE POLICY authorized_append ON inventory.stock_entry FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('inventory.post'));

                CREATE FUNCTION inventory.stock_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 3 AND bool_and(
                        c.relowner = to_regrole('craftos_inventory_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'inventory'::regnamespace
                        AND c.relname IN ('stock_account', 'stock_policy', 'stock_entry'));
                REVOKE ALL ON FUNCTION inventory.stock_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION inventory.stock_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION inventory.stock_grants_ok();");

            migrationBuilder.DropTable(
                name: "stock_entry",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "stock_policy",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "stock_account",
                schema: "inventory");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Purchasing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class GoodsReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "needed_by",
                schema: "purchasing",
                table: "purchase_demand",
                type: "date",
                nullable: false,
                computedColumnSql: "make_date(substr(content::jsonb ->> 'NeededBy', 1, 4)::integer, substr(content::jsonb ->> 'NeededBy', 6, 2)::integer, substr(content::jsonb ->> 'NeededBy', 9, 2)::integer)",
                stored: true);

            migrationBuilder.CreateTable(
                name: "delivery_promise",
                schema: "purchasing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    demand_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    expected_on = table.Column<DateOnly>(type: "date", nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_delivery_promise", x => new { x.tenant_id, x.company_id, x.demand_id, x.revision });
                    table.CheckConstraint("ck_delivery_promise", "revision > 0 AND length(reason) > 0");
                    table.ForeignKey(
                        name: "fk_delivery_promise_order",
                        columns: x => new { x.tenant_id, x.company_id, x.order_id },
                        principalSchema: "purchasing",
                        principalTable: "purchase_order",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_delivery_promise_origin",
                        columns: x => new { x.tenant_id, x.company_id, x.demand_id },
                        principalSchema: "purchasing",
                        principalTable: "purchase_origin",
                        principalColumns: new[] { "tenant_id", "company_id", "demand_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "goods_receipt",
                schema: "purchasing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    demand_id = table.Column<Guid>(type: "uuid", nullable: false),
                    posting_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    place_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(15,6)", precision: 15, scale: 6, nullable: false),
                    arrived_on = table.Column<DateOnly>(type: "date", nullable: false),
                    slip = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    slip_line = table.Column<int>(type: "integer", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_goods_receipt", x => new { x.tenant_id, x.company_id, x.id });
                    table.CheckConstraint("ck_goods_receipt", "quantity > 0 AND slip_line BETWEEN 1 AND 999999 AND length(slip) > 0");
                    table.ForeignKey(
                        name: "fk_goods_receipt_order",
                        columns: x => new { x.tenant_id, x.company_id, x.order_id },
                        principalSchema: "purchasing",
                        principalTable: "purchase_order",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_goods_receipt_origin",
                        columns: x => new { x.tenant_id, x.company_id, x.demand_id },
                        principalSchema: "purchasing",
                        principalTable: "purchase_origin",
                        principalColumns: new[] { "tenant_id", "company_id", "demand_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_goods_receipt_supplier",
                        columns: x => new { x.tenant_id, x.supplier_id },
                        principalSchema: "purchasing",
                        principalTable: "supplier",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "goods_decision",
                schema: "purchasing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    receipt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_goods_decision", x => new { x.tenant_id, x.company_id, x.receipt_id, x.revision });
                    table.CheckConstraint("ck_goods_decision", "revision > 0 AND status IN ('blocked','accepted','rejected') AND length(reason) > 0");
                    table.ForeignKey(
                        name: "fk_goods_decision_receipt",
                        columns: x => new { x.tenant_id, x.company_id, x.receipt_id },
                        principalSchema: "purchasing",
                        principalTable: "goods_receipt",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_delivery_promise_tenant_id_company_id_order_id",
                schema: "purchasing",
                table: "delivery_promise",
                columns: new[] { "tenant_id", "company_id", "order_id" });

            migrationBuilder.CreateIndex(
                name: "IX_goods_receipt_tenant_id_company_id_demand_id",
                schema: "purchasing",
                table: "goods_receipt",
                columns: new[] { "tenant_id", "company_id", "demand_id" });

            migrationBuilder.CreateIndex(
                name: "IX_goods_receipt_tenant_id_company_id_order_id",
                schema: "purchasing",
                table: "goods_receipt",
                columns: new[] { "tenant_id", "company_id", "order_id" });

            migrationBuilder.CreateIndex(
                name: "IX_goods_receipt_tenant_id_supplier_id",
                schema: "purchasing",
                table: "goods_receipt",
                columns: new[] { "tenant_id", "supplier_id" });

            migrationBuilder.CreateIndex(
                name: "ux_goods_receipt_posting",
                schema: "purchasing",
                table: "goods_receipt",
                columns: new[] { "tenant_id", "company_id", "posting_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_goods_receipt_request",
                schema: "purchasing",
                table: "goods_receipt",
                columns: new[] { "tenant_id", "company_id", "request_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_goods_receipt_slip",
                schema: "purchasing",
                table: "goods_receipt",
                columns: new[] { "tenant_id", "company_id", "supplier_id", "slip", "slip_line" },
                unique: true);

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON purchasing.delivery_promise TO craftos_host_runtime;
                ALTER TABLE purchasing.delivery_promise ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.delivery_promise FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON purchasing.delivery_promise AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON purchasing.delivery_promise FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'purchasing.orders'
                       AND current_setting('craftos.goods_mode', true) IN ('deliveries','promise','receive','inspect','book'));
                CREATE POLICY authorized_append ON purchasing.delivery_promise FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) = 'purchasing.orders'
                       AND current_setting('craftos.goods_mode', true) = 'promise');
                GRANT SELECT, INSERT ON purchasing.goods_receipt TO craftos_host_runtime;
                ALTER TABLE purchasing.goods_receipt ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.goods_receipt FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON purchasing.goods_receipt AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON purchasing.goods_receipt FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('purchasing.reply', 'purchasing.replenish', 'purchasing.demand') OR
                           current_setting('craftos.operation', true) = 'purchasing.orders'
                       AND current_setting('craftos.goods_mode', true) IN ('deliveries','promise','receive','inspect','book'));
                CREATE POLICY authorized_append ON purchasing.goods_receipt FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) = 'purchasing.orders'
                       AND current_setting('craftos.goods_mode', true) = 'receive');
                GRANT SELECT, INSERT ON purchasing.goods_decision TO craftos_host_runtime;
                ALTER TABLE purchasing.goods_decision ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.goods_decision FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON purchasing.goods_decision AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON purchasing.goods_decision FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('purchasing.reply', 'purchasing.replenish', 'purchasing.demand') OR
                           current_setting('craftos.operation', true) = 'purchasing.orders'
                       AND current_setting('craftos.goods_mode', true) IN ('deliveries','promise','receive','inspect','book'));
                CREATE POLICY authorized_append ON purchasing.goods_decision FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) = 'purchasing.orders'
                       AND current_setting('craftos.goods_mode', true) = 'inspect');
                CREATE FUNCTION purchasing.goods_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN purchasing.order_grants_ok() AND (
                    SELECT count(*) = 3 AND bool_and(
                        c.relowner = to_regrole('craftos_purchasing_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'purchasing'::regnamespace
                        AND c.relname IN ('delivery_promise', 'goods_receipt', 'goods_decision'));
                REVOKE ALL ON FUNCTION purchasing.goods_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION purchasing.goods_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION purchasing.goods_grants_ok();");
            migrationBuilder.DropTable(
                name: "delivery_promise",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "goods_decision",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "goods_receipt",
                schema: "purchasing");

            migrationBuilder.DropColumn(
                name: "needed_by",
                schema: "purchasing",
                table: "purchase_demand");
        }
    }
}

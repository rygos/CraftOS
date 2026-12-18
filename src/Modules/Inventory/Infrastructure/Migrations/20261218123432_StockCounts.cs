using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Inventory.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class StockCounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "stock_count",
                schema: "inventory",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    count_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    place_id = table.Column<Guid>(type: "uuid", nullable: false),
                    label_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false),
                    tracking = table.Column<long>(type: "bigint", nullable: false),
                    serial = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    batch = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    expected = table.Column<decimal>(type: "numeric(15,6)", precision: 15, scale: 6, nullable: false),
                    counted = table.Column<decimal>(type: "numeric(15,6)", precision: 15, scale: 6, nullable: false),
                    action = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    posting = table.Column<long>(type: "bigint", nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_count", x => new { x.tenant_id, x.company_id, x.count_id, x.revision });
                    table.CheckConstraint("ck_stock_count_step", "revision >= 1 AND sequence >= 0 AND tracking >= 0 AND expected >= 0 AND counted >= 0\nAND (serial IS NULL OR (expected IN (0,1) AND counted IN (0,1)))\nAND ((revision = 1 AND action = 'count') OR\n     (revision > 1 AND action IN ('recount', 'approve', 'reject')))\nAND ((action = 'approve' AND counted <> expected AND posting IS NOT NULL AND posting = sequence + 1)\n     OR (action <> 'approve' AND posting IS NULL))");
                    table.ForeignKey(
                        name: "FK_stock_count_stock_entry_tenant_id_company_id_account_id_pos~",
                        columns: x => new { x.tenant_id, x.company_id, x.account_id, x.posting },
                        principalSchema: "inventory",
                        principalTable: "stock_entry",
                        principalColumns: new[] { "tenant_id", "company_id", "account_id", "sequence" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_count_storage_bin_tenant_id_company_id_place_id",
                        columns: x => new { x.tenant_id, x.company_id, x.place_id },
                        principalSchema: "inventory",
                        principalTable: "storage_bin",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_count_warehouse_tenant_id_company_id_warehouse_id",
                        columns: x => new { x.tenant_id, x.company_id, x.warehouse_id },
                        principalSchema: "inventory",
                        principalTable: "warehouse",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_count_account",
                        columns: x => new { x.tenant_id, x.company_id, x.account_id },
                        principalSchema: "inventory",
                        principalTable: "stock_account",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_stock_count_tenant_id_company_id_account_id_posting",
                schema: "inventory",
                table: "stock_count",
                columns: new[] { "tenant_id", "company_id", "account_id", "posting" },
                unique: true,
                filter: "posting IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_stock_count_tenant_id_company_id_place_id",
                schema: "inventory",
                table: "stock_count",
                columns: new[] { "tenant_id", "company_id", "place_id" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_count_tenant_id_company_id_request_id",
                schema: "inventory",
                table: "stock_count",
                columns: new[] { "tenant_id", "company_id", "request_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_count_tenant_id_company_id_warehouse_id_count_id",
                schema: "inventory",
                table: "stock_count",
                columns: new[] { "tenant_id", "company_id", "warehouse_id", "count_id" });
            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON inventory.stock_count TO craftos_host_runtime;
                ALTER TABLE inventory.stock_count ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.stock_count FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON inventory.stock_count AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON inventory.stock_count FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('inventory.read','inventory.manage','inventory.post')
                       AND current_setting('craftos.inventory_mode', true) IN ('counts','count','count-review')
                       AND EXISTS (SELECT FROM inventory.stock_account a
                           JOIN inventory.warehouse w ON w.code = a.warehouse
                           WHERE a.id = stock_count.account_id AND w.id = stock_count.warehouse_id));
                CREATE POLICY authorized_append ON inventory.stock_count FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND ((action IN ('count','recount') AND current_setting('craftos.operation', true) = 'inventory.manage'
                             AND current_setting('craftos.inventory_mode', true) = 'count')
                           OR (action IN ('approve','reject') AND current_setting('craftos.operation', true) = 'inventory.post'
                             AND current_setting('craftos.inventory_mode', true) = 'count-review'))
                       AND EXISTS (SELECT FROM inventory.stock_account a
                           JOIN inventory.warehouse w ON w.code = a.warehouse
                           JOIN inventory.storage_bin b ON b.warehouse_id = w.id
                           WHERE a.id = stock_count.account_id AND w.id = stock_count.warehouse_id
                               AND b.id = stock_count.place_id AND inventory.storage_access(a.warehouse, true)));

                CREATE FUNCTION inventory.count_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 1 AND bool_and(
                        c.relowner = to_regrole('craftos_inventory_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'inventory'::regnamespace
                        AND c.relname = 'stock_count');
                REVOKE ALL ON FUNCTION inventory.count_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION inventory.count_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION inventory.count_grants_ok()");
            migrationBuilder.DropTable(
                name: "stock_count",
                schema: "inventory");
        }
    }
}

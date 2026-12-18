using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Inventory.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MaterialJournal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "action",
                schema: "inventory",
                table: "stock_entry",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "batch",
                schema: "inventory",
                table: "stock_entry",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "digest",
                schema: "inventory",
                table: "stock_entry",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "layers",
                schema: "inventory",
                table: "stock_entry",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "origin_variant",
                schema: "inventory",
                table: "stock_entry",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "related_account",
                schema: "inventory",
                table: "stock_entry",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "related_sequence",
                schema: "inventory",
                table: "stock_entry",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "serial",
                schema: "inventory",
                table: "stock_entry",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "entry_price",
                schema: "inventory",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(15,6)", precision: 15, scale: 6, nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_entry_price", x => new { x.tenant_id, x.company_id, x.account_id, x.sequence, x.revision });
                    table.CheckConstraint("ck_entry_price", "revision > 0 AND unit_cost >= 0");
                    table.ForeignKey(
                        name: "FK_entry_price_stock_entry_tenant_id_company_id_account_id_seq~",
                        columns: x => new { x.tenant_id, x.company_id, x.account_id, x.sequence },
                        principalSchema: "inventory",
                        principalTable: "stock_entry",
                        principalColumns: new[] { "tenant_id", "company_id", "account_id", "sequence" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "material_hold",
                schema: "inventory",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reservation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    place_id = table.Column<Guid>(type: "uuid", nullable: false),
                    serial = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    batch = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    delta = table.Column<decimal>(type: "numeric(15,6)", precision: 15, scale: 6, nullable: false),
                    action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_material_hold", x => new { x.tenant_id, x.company_id, x.reservation_id, x.revision });
                    table.CheckConstraint("ck_hold_action", "revision > 0 AND ((action = 'reserve' AND revision = 1 AND delta > 0) OR (action = 'release' AND revision > 1 AND delta < 0))");
                    table.ForeignKey(
                        name: "FK_material_hold_storage_bin_tenant_id_company_id_place_id",
                        columns: x => new { x.tenant_id, x.company_id, x.place_id },
                        principalSchema: "inventory",
                        principalTable: "storage_bin",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_material_hold_account",
                        columns: x => new { x.tenant_id, x.company_id, x.account_id },
                        principalSchema: "inventory",
                        principalTable: "stock_account",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "material_order",
                schema: "inventory",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "text", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_material_order", x => new { x.tenant_id, x.company_id, x.request_id });
                    table.ForeignKey(
                        name: "FK_material_order_stock_account_tenant_id_company_id_account_id",
                        columns: x => new { x.tenant_id, x.company_id, x.account_id },
                        principalSchema: "inventory",
                        principalTable: "stock_account",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "material_return",
                schema: "inventory",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(15,6)", precision: 15, scale: 6, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_material_return", x => new { x.tenant_id, x.company_id, x.request_id });
                    table.CheckConstraint("ck_return_quantity", "quantity > 0");
                    table.ForeignKey(
                        name: "FK_material_return_stock_entry_tenant_id_company_id_account_id~",
                        columns: x => new { x.tenant_id, x.company_id, x.account_id, x.sequence },
                        principalSchema: "inventory",
                        principalTable: "stock_entry",
                        principalColumns: new[] { "tenant_id", "company_id", "account_id", "sequence" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tracking_rule",
                schema: "inventory",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    serial = table.Column<bool>(type: "boolean", nullable: false),
                    batch = table.Column<bool>(type: "boolean", nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tracking_rule", x => new { x.tenant_id, x.company_id, x.variant_id, x.revision });
                    table.CheckConstraint("ck_tracking_revision", "revision > 0");
                });

            migrationBuilder.CreateIndex(
                name: "ix_stock_labels",
                schema: "inventory",
                table: "stock_entry",
                columns: new[] { "tenant_id", "company_id", "serial", "batch" });

            migrationBuilder.CreateIndex(
                name: "ux_serial_receipt",
                schema: "inventory",
                table: "stock_entry",
                columns: new[] { "tenant_id", "company_id", "origin_variant", "serial" },
                unique: true,
                filter: "origin_variant IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_stock_trace",
                schema: "inventory",
                table: "stock_entry",
                sql: "(serial IS NULL OR (length(serial) > 0 AND abs(delta) = 1))\nAND (batch IS NULL OR length(batch) > 0)\nAND (origin_variant IS NULL OR (serial IS NOT NULL AND kind IN ('in', 'consign') AND action IS NULL))\nAND ((action IS NULL AND related_account IS NULL AND related_sequence IS NULL)\n   OR (action IS NOT NULL AND related_account IS NOT NULL AND related_sequence > 0\n       AND related_sequence IS NOT NULL AND\n       ((action IN ('move-in','rest','reverse-out') AND kind = 'in')\n        OR (action IN ('move-out','reverse-in') AND kind = 'out'))))");

            migrationBuilder.CreateIndex(
                name: "IX_material_hold_tenant_id_company_id_account_id",
                schema: "inventory",
                table: "material_hold",
                columns: new[] { "tenant_id", "company_id", "account_id" });

            migrationBuilder.CreateIndex(
                name: "IX_material_hold_tenant_id_company_id_place_id",
                schema: "inventory",
                table: "material_hold",
                columns: new[] { "tenant_id", "company_id", "place_id" });

            migrationBuilder.CreateIndex(
                name: "IX_material_hold_tenant_id_company_id_request_id",
                schema: "inventory",
                table: "material_hold",
                columns: new[] { "tenant_id", "company_id", "request_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_material_order_tenant_id_company_id_account_id",
                schema: "inventory",
                table: "material_order",
                columns: new[] { "tenant_id", "company_id", "account_id" });

            migrationBuilder.CreateIndex(
                name: "IX_material_order_tenant_id_company_id_order_id",
                schema: "inventory",
                table: "material_order",
                columns: new[] { "tenant_id", "company_id", "order_id" });

            migrationBuilder.CreateIndex(
                name: "IX_material_return_tenant_id_company_id_account_id_sequence",
                schema: "inventory",
                table: "material_return",
                columns: new[] { "tenant_id", "company_id", "account_id", "sequence" });

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON inventory.tracking_rule TO craftos_host_runtime;
                ALTER TABLE inventory.tracking_rule ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.tracking_rule FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON inventory.tracking_rule AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON inventory.tracking_rule FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('inventory.read','inventory.open','inventory.change',
                           'inventory.post','inventory.manage','inventory.mark','inventory.permit','inventory.approve'));
                CREATE POLICY authorized_append ON inventory.tracking_rule FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('inventory.manage')
                       AND current_setting('craftos.inventory_mode', true) IN ('manage')
                       AND current_setting('craftos.inventory_manager', true) = 'yes');

                GRANT SELECT, INSERT ON inventory.entry_price TO craftos_host_runtime;
                ALTER TABLE inventory.entry_price ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.entry_price FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON inventory.entry_price AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON inventory.entry_price FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('inventory.read','inventory.open','inventory.change',
                           'inventory.post','inventory.manage','inventory.mark','inventory.permit','inventory.approve')
                       AND current_setting('craftos.inventory_value', true) = 'yes'
                       AND EXISTS (SELECT FROM inventory.stock_account a WHERE a.id = entry_price.account_id));
                CREATE POLICY authorized_append ON inventory.entry_price FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('inventory.manage')
                       AND current_setting('craftos.inventory_mode', true) IN ('price')
                       AND current_setting('craftos.inventory_value', true) = 'yes'
                       AND EXISTS (SELECT FROM inventory.stock_account a WHERE a.id = entry_price.account_id
                           AND inventory.storage_access(a.warehouse, true)));

                GRANT SELECT, INSERT ON inventory.material_order TO craftos_host_runtime;
                ALTER TABLE inventory.material_order ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.material_order FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON inventory.material_order AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON inventory.material_order FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('inventory.read','inventory.open','inventory.change',
                           'inventory.post','inventory.manage','inventory.mark','inventory.permit','inventory.approve')
                       AND current_setting('craftos.inventory_orders', true) = 'yes'
                       AND EXISTS (SELECT FROM inventory.stock_account a WHERE a.id = material_order.account_id));
                CREATE POLICY authorized_append ON inventory.material_order FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('inventory.manage','inventory.post')
                       AND current_setting('craftos.inventory_mode', true) IN ('post','reserve')
                       AND current_setting('craftos.inventory_orders', true) = 'yes'
                       AND EXISTS (SELECT FROM inventory.stock_account a WHERE a.id = material_order.account_id
                           AND inventory.storage_access(a.warehouse, true)));

                GRANT SELECT, INSERT ON inventory.material_return TO craftos_host_runtime;
                ALTER TABLE inventory.material_return ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.material_return FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON inventory.material_return AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON inventory.material_return FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('inventory.read','inventory.open','inventory.change',
                           'inventory.post','inventory.manage','inventory.mark','inventory.permit','inventory.approve')
                       AND EXISTS (SELECT FROM inventory.stock_account a WHERE a.id = material_return.account_id));
                CREATE POLICY authorized_append ON inventory.material_return FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('inventory.post')
                       AND current_setting('craftos.inventory_mode', true) IN ('post')
                       AND EXISTS (SELECT FROM inventory.stock_account a WHERE a.id = material_return.account_id
                           AND inventory.storage_access(a.warehouse, true)));

                GRANT SELECT, INSERT ON inventory.material_hold TO craftos_host_runtime;
                ALTER TABLE inventory.material_hold ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.material_hold FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON inventory.material_hold AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON inventory.material_hold FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('inventory.read','inventory.open','inventory.change',
                           'inventory.post','inventory.manage','inventory.mark','inventory.permit','inventory.approve')
                       AND EXISTS (SELECT FROM inventory.stock_account a WHERE a.id = material_hold.account_id));
                CREATE POLICY authorized_append ON inventory.material_hold FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('inventory.manage')
                       AND current_setting('craftos.inventory_mode', true) IN ('reserve')
                       AND EXISTS (SELECT FROM inventory.stock_account a WHERE a.id = material_hold.account_id
                           AND inventory.storage_access(a.warehouse, true)
                           AND EXISTS (SELECT FROM inventory.storage_bin b
                               JOIN inventory.warehouse w ON w.id = b.warehouse_id
                               WHERE b.id = material_hold.place_id AND w.code = a.warehouse)));

                CREATE FUNCTION inventory.journal_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 5 AND bool_and(
                        c.relowner = to_regrole('craftos_inventory_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'inventory'::regnamespace
                        AND c.relname IN ('tracking_rule', 'entry_price', 'material_order', 'material_return', 'material_hold'));
                REVOKE ALL ON FUNCTION inventory.journal_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION inventory.journal_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION inventory.journal_grants_ok()");
            migrationBuilder.DropTable(
                name: "entry_price",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "material_hold",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "material_order",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "material_return",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "tracking_rule",
                schema: "inventory");

            migrationBuilder.DropIndex(
                name: "ix_stock_labels",
                schema: "inventory",
                table: "stock_entry");

            migrationBuilder.DropIndex(
                name: "ux_serial_receipt",
                schema: "inventory",
                table: "stock_entry");

            migrationBuilder.DropCheckConstraint(
                name: "ck_stock_trace",
                schema: "inventory",
                table: "stock_entry");

            migrationBuilder.DropColumn(
                name: "action",
                schema: "inventory",
                table: "stock_entry");

            migrationBuilder.DropColumn(
                name: "batch",
                schema: "inventory",
                table: "stock_entry");

            migrationBuilder.DropColumn(
                name: "digest",
                schema: "inventory",
                table: "stock_entry");

            migrationBuilder.DropColumn(
                name: "layers",
                schema: "inventory",
                table: "stock_entry");

            migrationBuilder.DropColumn(
                name: "origin_variant",
                schema: "inventory",
                table: "stock_entry");

            migrationBuilder.DropColumn(
                name: "related_account",
                schema: "inventory",
                table: "stock_entry");

            migrationBuilder.DropColumn(
                name: "related_sequence",
                schema: "inventory",
                table: "stock_entry");

            migrationBuilder.DropColumn(
                name: "serial",
                schema: "inventory",
                table: "stock_entry");
        }
    }
}

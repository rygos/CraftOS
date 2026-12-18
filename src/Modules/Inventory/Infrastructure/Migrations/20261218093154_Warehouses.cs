using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Inventory.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Warehouses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "kind",
                schema: "inventory",
                table: "stock_entry",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "permit_revision",
                schema: "inventory",
                table: "stock_entry",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "place_id",
                schema: "inventory",
                table: "stock_entry",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "safety_revision",
                schema: "inventory",
                table: "stock_entry",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "supplier_id",
                schema: "inventory",
                table: "stock_entry",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "supplier_name",
                schema: "inventory",
                table: "stock_entry",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "supplier_number",
                schema: "inventory",
                table: "stock_entry",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "material_safety",
                schema: "inventory",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    number = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    reference = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    information = table.Column<string>(type: "character varying(1200)", maxLength: 1200, nullable: true),
                    approved = table.Column<bool>(type: "boolean", nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_material_safety", x => new { x.tenant_id, x.company_id, x.variant_id, x.revision });
                    table.CheckConstraint("ck_material_safety", "revision > 0 AND ((reference IS NULL AND information IS NULL AND NOT approved) OR (reference IS NOT NULL AND information IS NOT NULL))");
                });

            migrationBuilder.CreateTable(
                name: "warehouse",
                schema: "inventory",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    assignment = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_warehouse", x => new { x.tenant_id, x.company_id, x.id });
                    table.CheckConstraint("ck_warehouse_kind", "(kind IN ('main','outside') AND assignment IS NULL) OR (kind IN ('vehicle','site') AND assignment IS NOT NULL AND length(assignment) > 0)");
                });

            migrationBuilder.CreateTable(
                name: "storage_location",
                schema: "inventory",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_storage_location", x => new { x.tenant_id, x.company_id, x.warehouse_id, x.id });
                    table.ForeignKey(
                        name: "FK_storage_location_warehouse_tenant_id_company_id_warehouse_id",
                        columns: x => new { x.tenant_id, x.company_id, x.warehouse_id },
                        principalSchema: "inventory",
                        principalTable: "warehouse",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "warehouse_grant",
                schema: "inventory",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    access = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_warehouse_grant", x => new { x.tenant_id, x.company_id, x.warehouse_id, x.membership_id, x.revision });
                    table.CheckConstraint("ck_warehouse_grant", "revision > 0 AND access IN ('none','read','book')");
                    table.ForeignKey(
                        name: "FK_warehouse_grant_warehouse_tenant_id_company_id_warehouse_id",
                        columns: x => new { x.tenant_id, x.company_id, x.warehouse_id },
                        principalSchema: "inventory",
                        principalTable: "warehouse",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "storage_bin",
                schema: "inventory",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    initial = table.Column<bool>(type: "boolean", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_storage_bin", x => new { x.tenant_id, x.company_id, x.id });
                    table.ForeignKey(
                        name: "fk_bin_location",
                        columns: x => new { x.tenant_id, x.company_id, x.warehouse_id, x.location_id },
                        principalSchema: "inventory",
                        principalTable: "storage_location",
                        principalColumns: new[] { "tenant_id", "company_id", "warehouse_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bin_permit",
                schema: "inventory",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    place_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    allowed = table.Column<bool>(type: "boolean", nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bin_permit", x => new { x.tenant_id, x.company_id, x.place_id, x.revision });
                    table.CheckConstraint("ck_bin_permit_revision", "revision > 0");
                    table.ForeignKey(
                        name: "fk_permit_bin",
                        columns: x => new { x.tenant_id, x.company_id, x.place_id },
                        principalSchema: "inventory",
                        principalTable: "storage_bin",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_stock_entry_tenant_id_company_id_place_id",
                schema: "inventory",
                table: "stock_entry",
                columns: new[] { "tenant_id", "company_id", "place_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_entry_place",
                schema: "inventory",
                table: "stock_entry",
                sql: "(place_id IS NULL AND kind IS NULL OR place_id IS NOT NULL AND kind IS NOT NULL AND\n((kind IN ('in','consign','take') AND delta > 0) OR (kind IN ('out','return') AND delta < 0)))\nAND ((COALESCE(kind, 'in') IN ('in','out') AND supplier_id IS NULL AND supplier_name IS NULL AND supplier_number IS NULL)\n   OR (kind IS NOT NULL AND kind IN ('consign','take','return') AND supplier_id IS NOT NULL\n       AND supplier_name IS NOT NULL AND supplier_number IS NOT NULL))\nAND ((safety_revision IS NULL AND permit_revision IS NULL)\n   OR (safety_revision IS NOT NULL AND permit_revision IS NOT NULL AND place_id IS NOT NULL))");

            migrationBuilder.CreateIndex(
                name: "ux_bin_code",
                schema: "inventory",
                table: "storage_bin",
                columns: new[] { "tenant_id", "company_id", "warehouse_id", "location_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_initial_bin",
                schema: "inventory",
                table: "storage_bin",
                columns: new[] { "tenant_id", "company_id", "warehouse_id" },
                unique: true,
                filter: "initial");

            migrationBuilder.CreateIndex(
                name: "ux_location_code",
                schema: "inventory",
                table: "storage_location",
                columns: new[] { "tenant_id", "company_id", "warehouse_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_warehouse_code",
                schema: "inventory",
                table: "warehouse",
                columns: new[] { "tenant_id", "company_id", "code" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_entry_bin",
                schema: "inventory",
                table: "stock_entry",
                columns: new[] { "tenant_id", "company_id", "place_id" },
                principalSchema: "inventory",
                principalTable: "storage_bin",
                principalColumns: new[] { "tenant_id", "company_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON inventory.warehouse TO craftos_host_runtime;
                ALTER TABLE inventory.warehouse ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.warehouse FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON inventory.warehouse AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON inventory.warehouse FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('inventory.read', 'inventory.open', 'inventory.change', 'inventory.post', 'inventory.manage', 'inventory.permit', 'inventory.mark', 'inventory.approve'));
                CREATE POLICY authorized_append ON inventory.warehouse FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('inventory.manage')
                       AND current_setting('craftos.inventory_manager', true) = 'yes');

                GRANT SELECT, INSERT ON inventory.storage_location TO craftos_host_runtime;
                ALTER TABLE inventory.storage_location ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.storage_location FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON inventory.storage_location AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON inventory.storage_location FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('inventory.read', 'inventory.open', 'inventory.change', 'inventory.post', 'inventory.manage', 'inventory.permit', 'inventory.mark', 'inventory.approve'));
                CREATE POLICY authorized_append ON inventory.storage_location FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('inventory.manage')
                       AND current_setting('craftos.inventory_manager', true) = 'yes');

                GRANT SELECT, INSERT ON inventory.storage_bin TO craftos_host_runtime;
                ALTER TABLE inventory.storage_bin ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.storage_bin FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON inventory.storage_bin AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON inventory.storage_bin FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('inventory.read', 'inventory.open', 'inventory.change', 'inventory.post', 'inventory.manage', 'inventory.permit', 'inventory.mark', 'inventory.approve'));
                CREATE POLICY authorized_append ON inventory.storage_bin FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('inventory.manage')
                       AND current_setting('craftos.inventory_manager', true) = 'yes');

                GRANT SELECT, INSERT ON inventory.warehouse_grant TO craftos_host_runtime;
                ALTER TABLE inventory.warehouse_grant ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.warehouse_grant FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON inventory.warehouse_grant AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON inventory.warehouse_grant FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('inventory.read', 'inventory.open', 'inventory.change', 'inventory.post', 'inventory.manage', 'inventory.permit', 'inventory.mark', 'inventory.approve')
                       AND (current_setting('craftos.inventory_manager', true) = 'yes' OR
                        (membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                         AND user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid)));
                CREATE POLICY authorized_append ON inventory.warehouse_grant FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('inventory.manage')
                       AND current_setting('craftos.inventory_manager', true) = 'yes');

                GRANT SELECT, INSERT ON inventory.bin_permit TO craftos_host_runtime;
                ALTER TABLE inventory.bin_permit ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.bin_permit FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON inventory.bin_permit AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON inventory.bin_permit FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('inventory.read', 'inventory.open', 'inventory.change', 'inventory.post', 'inventory.manage', 'inventory.permit', 'inventory.mark', 'inventory.approve'));
                CREATE POLICY authorized_append ON inventory.bin_permit FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('inventory.permit'));

                GRANT SELECT, INSERT ON inventory.material_safety TO craftos_host_runtime;
                ALTER TABLE inventory.material_safety ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.material_safety FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON inventory.material_safety AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON inventory.material_safety FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('inventory.read', 'inventory.open', 'inventory.change', 'inventory.post', 'inventory.manage', 'inventory.permit', 'inventory.mark', 'inventory.approve'));
                CREATE POLICY authorized_append ON inventory.material_safety FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('inventory.mark', 'inventory.approve'));

                CREATE FUNCTION inventory.storage_access(site text, writing boolean) RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    (current_setting('craftos.inventory_manager', true) = 'yes'
                       AND (NOT writing OR EXISTS (SELECT FROM inventory.warehouse w WHERE w.code = site)))
                    OR NOT EXISTS (SELECT FROM inventory.warehouse)
                    OR EXISTS (
                        SELECT FROM inventory.warehouse w JOIN inventory.warehouse_grant g ON g.warehouse_id = w.id
                        WHERE w.code = site AND g.membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                            AND g.user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                            AND (g.access = 'book' OR (g.access = 'read' AND NOT writing))
                            AND NOT EXISTS (SELECT FROM inventory.warehouse_grant n
                                WHERE n.warehouse_id = w.id AND n.membership_id = g.membership_id AND n.revision > g.revision)));
                REVOKE ALL ON FUNCTION inventory.storage_access(text, boolean) FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION inventory.storage_access(text, boolean) TO craftos_host_runtime;

                ALTER POLICY authorized_read ON inventory.stock_account
                    USING (current_setting('craftos.operation', true) IN ('inventory.read', 'inventory.open', 'inventory.change', 'inventory.post', 'inventory.manage', 'inventory.permit', 'inventory.mark', 'inventory.approve')
                       AND inventory.storage_access(warehouse, false));
                ALTER POLICY authorized_append ON inventory.stock_account
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) = 'inventory.open' AND inventory.storage_access(warehouse, true));

                ALTER POLICY authorized_read ON inventory.stock_policy
                    USING (current_setting('craftos.operation', true) IN ('inventory.read', 'inventory.open', 'inventory.change', 'inventory.post', 'inventory.manage', 'inventory.permit', 'inventory.mark', 'inventory.approve')
                       AND EXISTS (SELECT FROM inventory.stock_account a WHERE a.id = stock_policy.account_id));
                ALTER POLICY authorized_append ON inventory.stock_policy
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('inventory.open','inventory.change')
                       AND EXISTS (SELECT FROM inventory.stock_account a WHERE a.id = stock_policy.account_id
                           AND inventory.storage_access(a.warehouse, true)));

                ALTER POLICY authorized_read ON inventory.stock_entry
                    USING (current_setting('craftos.operation', true) IN ('inventory.read', 'inventory.open', 'inventory.change', 'inventory.post', 'inventory.manage', 'inventory.permit', 'inventory.mark', 'inventory.approve')
                       AND EXISTS (SELECT FROM inventory.stock_account a WHERE a.id = stock_entry.account_id));
                ALTER POLICY authorized_append ON inventory.stock_entry
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) = 'inventory.post'
                       AND EXISTS (SELECT FROM inventory.stock_account a WHERE a.id = stock_entry.account_id
                           AND inventory.storage_access(a.warehouse, true)
                           AND ((stock_entry.place_id IS NULL AND NOT EXISTS (SELECT FROM inventory.warehouse))
                               OR EXISTS (SELECT FROM inventory.storage_bin b
                                   JOIN inventory.warehouse w ON w.id = b.warehouse_id
                                   WHERE b.id = stock_entry.place_id AND w.code = a.warehouse))));

                CREATE FUNCTION inventory.warehouse_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 6 AND bool_and(
                        c.relowner = to_regrole('craftos_inventory_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'inventory'::regnamespace
                        AND c.relname IN ('warehouse', 'storage_location', 'storage_bin', 'warehouse_grant', 'bin_permit', 'material_safety'));
                REVOKE ALL ON FUNCTION inventory.warehouse_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION inventory.warehouse_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER POLICY authorized_read ON inventory.stock_account USING (current_setting('craftos.operation', true) IN ('inventory.read', 'inventory.open', 'inventory.change', 'inventory.post'));
                ALTER POLICY authorized_append ON inventory.stock_account
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('inventory.open'));
                ALTER POLICY authorized_read ON inventory.stock_policy USING (current_setting('craftos.operation', true) IN ('inventory.read', 'inventory.open', 'inventory.change', 'inventory.post'));
                ALTER POLICY authorized_append ON inventory.stock_policy
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('inventory.open', 'inventory.change'));
                ALTER POLICY authorized_read ON inventory.stock_entry USING (current_setting('craftos.operation', true) IN ('inventory.read', 'inventory.open', 'inventory.change', 'inventory.post'));
                ALTER POLICY authorized_append ON inventory.stock_entry
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('inventory.post'));
                DROP FUNCTION inventory.storage_access(text, boolean);
                DROP FUNCTION inventory.warehouse_grants_ok();
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_entry_bin",
                schema: "inventory",
                table: "stock_entry");

            migrationBuilder.DropTable(
                name: "bin_permit",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "material_safety",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "warehouse_grant",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "storage_bin",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "storage_location",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "warehouse",
                schema: "inventory");

            migrationBuilder.DropIndex(
                name: "IX_stock_entry_tenant_id_company_id_place_id",
                schema: "inventory",
                table: "stock_entry");

            migrationBuilder.DropCheckConstraint(
                name: "ck_entry_place",
                schema: "inventory",
                table: "stock_entry");

            migrationBuilder.DropColumn(
                name: "kind",
                schema: "inventory",
                table: "stock_entry");

            migrationBuilder.DropColumn(
                name: "permit_revision",
                schema: "inventory",
                table: "stock_entry");

            migrationBuilder.DropColumn(
                name: "place_id",
                schema: "inventory",
                table: "stock_entry");

            migrationBuilder.DropColumn(
                name: "safety_revision",
                schema: "inventory",
                table: "stock_entry");

            migrationBuilder.DropColumn(
                name: "supplier_id",
                schema: "inventory",
                table: "stock_entry");

            migrationBuilder.DropColumn(
                name: "supplier_name",
                schema: "inventory",
                table: "stock_entry");

            migrationBuilder.DropColumn(
                name: "supplier_number",
                schema: "inventory",
                table: "stock_entry");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.AssetManagement.Migrations
{
    /// <inheritdoc />
    public partial class EquipmentComponents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "assets");

            migrationBuilder.CreateTable(
                name: "equipment",
                schema: "assets",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    property_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    owner_membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_equipment", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_equipment_number", "number ~ '^[A-Z0-9][A-Z0-9_./-]{0,47}$'");
                });

            migrationBuilder.CreateTable(
                name: "spare_position",
                schema: "assets",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    equipment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    installed_label_id = table.Column<Guid>(type: "uuid", nullable: true),
                    installed_variant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    batch = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    serial = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_spare_position", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_spare_position_binding", "(installed_label_id IS NULL) = (installed_variant_id IS NULL)");
                    table.CheckConstraint("ck_spare_position_number", "number ~ '^[A-Z0-9][A-Z0-9_./-]{0,47}$'");
                    table.CheckConstraint("ck_spare_position_revision", "revision > 0");
                    table.ForeignKey(
                        name: "fk_spare_position_equipment",
                        columns: x => new { x.tenant_id, x.equipment_id },
                        principalSchema: "assets",
                        principalTable: "equipment",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "component_change",
                schema: "assets",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    label_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_component_change", x => new { x.tenant_id, x.position_id, x.revision });
                    table.CheckConstraint("ck_component_change_revision", "revision > 1");
                    table.ForeignKey(
                        name: "fk_component_change_position",
                        columns: x => new { x.tenant_id, x.position_id },
                        principalSchema: "assets",
                        principalTable: "spare_position",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_equipment_owner",
                schema: "assets",
                table: "equipment",
                columns: new[] { "tenant_id", "owner_membership_id", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_equipment_number",
                schema: "assets",
                table: "equipment",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_spare_position_number",
                schema: "assets",
                table: "spare_position",
                columns: new[] { "tenant_id", "equipment_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_spare_position_serial",
                schema: "assets",
                table: "spare_position",
                columns: new[] { "tenant_id", "installed_variant_id", "serial" },
                unique: true,
                filter: "serial IS NOT NULL");

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON assets.equipment TO craftos_host_runtime;
                GRANT SELECT, INSERT, UPDATE (installed_label_id, installed_variant_id, batch, serial, revision) ON assets.spare_position TO craftos_host_runtime;
                GRANT SELECT, INSERT ON assets.component_change TO craftos_host_runtime;
                ALTER TABLE assets.equipment ENABLE ROW LEVEL SECURITY;
                ALTER TABLE assets.equipment FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON assets.equipment AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('assets.read','assets.edit')
                       AND (current_setting('craftos.asset_admin', true) = 'yes' OR owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid));
                CREATE POLICY authorized_read ON assets.equipment FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON assets.equipment FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'assets.edit');
                ALTER TABLE assets.spare_position ENABLE ROW LEVEL SECURITY;
                ALTER TABLE assets.spare_position FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON assets.spare_position AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('assets.read','assets.edit')
                       AND EXISTS (SELECT FROM assets.equipment e WHERE e.tenant_id = spare_position.tenant_id
                                   AND e.id = spare_position.equipment_id));
                CREATE POLICY authorized_read ON assets.spare_position FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON assets.spare_position FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'assets.edit');
                ALTER TABLE assets.component_change ENABLE ROW LEVEL SECURITY;
                ALTER TABLE assets.component_change FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON assets.component_change AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('assets.read','assets.edit')
                       AND EXISTS (SELECT FROM assets.spare_position p WHERE p.tenant_id = component_change.tenant_id
                                   AND p.id = component_change.position_id));
                CREATE POLICY authorized_read ON assets.component_change FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON assets.component_change FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'assets.edit');

                CREATE POLICY original_equipment ON assets.equipment AS RESTRICTIVE FOR INSERT TO craftos_host_runtime
                    WITH CHECK (owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid);
                CREATE POLICY original_position ON assets.spare_position AS RESTRICTIVE FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid);
                CREATE POLICY original_change ON assets.component_change AS RESTRICTIVE FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid);

                CREATE FUNCTION assets.runtime_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid) = 3 AND bool_and(
                        c.relowner = to_regrole('craftos_assets_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'DELETE') = false
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE WITH GRANT OPTION')
                        AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') =
                            ((c.relname = 'spare_position' AND a.attname IN ('installed_label_id','installed_variant_id','batch','serial','revision'))))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'assets'::regnamespace
                      AND c.relname IN ('equipment','spare_position','component_change')
                      AND a.attnum > 0 AND NOT a.attisdropped
                );
                REVOKE ALL ON FUNCTION assets.runtime_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION assets.runtime_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION assets.runtime_grants_ok();");
            migrationBuilder.DropTable(
                name: "component_change",
                schema: "assets");

            migrationBuilder.DropTable(
                name: "spare_position",
                schema: "assets");

            migrationBuilder.DropTable(
                name: "equipment",
                schema: "assets");
        }
    }
}

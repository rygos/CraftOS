using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.CRM.Migrations
{
    /// <inheritdoc />
    public partial class PropertyDirectory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "property",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    archived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_property", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_property_fields", "length(btrim(name)) > 0 AND revision >= 1");
                    table.CheckConstraint("ck_property_number", "number ~ '^[A-Z0-9][A-Z0-9_.-]{0,31}$'");
                    table.ForeignKey(
                        name: "fk_property_customer",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalSchema: "crm",
                        principalTable: "customer",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "property_assignment",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    property_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    since = table.Column<DateOnly>(type: "date", nullable: false),
                    until = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_property_assignment", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_assignment_range", "until IS NULL OR since < until");
                    table.CheckConstraint("ck_assignment_role", "role IN ('owner','tenant','manager')");
                    table.ForeignKey(
                        name: "fk_assignment_customer",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalSchema: "crm",
                        principalTable: "customer",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_assignment_property",
                        columns: x => new { x.tenant_id, x.property_id },
                        principalSchema: "crm",
                        principalTable: "property",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "structure_node",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    property_id = table.Column<Guid>(type: "uuid", nullable: false),
                    parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    name_key = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_structure_node", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("uq_structure_node_scope", x => new { x.tenant_id, x.property_id, x.id });
                    table.CheckConstraint("ck_node_name", "length(btrim(name)) > 0 AND length(btrim(name_key)) > 0");
                    table.CheckConstraint("ck_node_parent", "(kind = 'building' AND parent_id IS NULL) OR (kind IN ('floor','room') AND parent_id IS NOT NULL AND parent_id <> id)");
                    table.ForeignKey(
                        name: "fk_node_parent",
                        columns: x => new { x.tenant_id, x.property_id, x.parent_id },
                        principalSchema: "crm",
                        principalTable: "structure_node",
                        principalColumns: new[] { "tenant_id", "property_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_node_property",
                        columns: x => new { x.tenant_id, x.property_id },
                        principalSchema: "crm",
                        principalTable: "property",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_property_customer",
                schema: "crm",
                table: "property",
                columns: new[] { "tenant_id", "customer_id", "archived", "id" });

            migrationBuilder.CreateIndex(
                name: "uq_property_number",
                schema: "crm",
                table: "property",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_assignment_customer",
                schema: "crm",
                table: "property_assignment",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "uq_assignment_current",
                schema: "crm",
                table: "property_assignment",
                columns: new[] { "tenant_id", "property_id", "role" },
                unique: true,
                filter: "until IS NULL");

            migrationBuilder.CreateIndex(
                name: "uq_assignment_start",
                schema: "crm",
                table: "property_assignment",
                columns: new[] { "tenant_id", "property_id", "role", "since" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "uq_node_root",
                schema: "crm",
                table: "structure_node",
                columns: new[] { "tenant_id", "property_id", "name_key" },
                unique: true,
                filter: "parent_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "uq_node_sibling",
                schema: "crm",
                table: "structure_node",
                columns: new[] { "tenant_id", "property_id", "parent_id", "name_key" },
                unique: true);

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT, UPDATE (name, revision, archived) ON crm.property TO craftos_host_runtime;
                GRANT SELECT, INSERT, DELETE, UPDATE (name, name_key) ON crm.structure_node TO craftos_host_runtime;
                GRANT SELECT, INSERT, UPDATE (until) ON crm.property_assignment TO craftos_host_runtime;
                ALTER TABLE crm.property ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.property FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON crm.property AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.crm_customers', true) IN ('read','edit')
                       AND current_setting('craftos.crm_properties', true) IN ('read','edit'));
                CREATE POLICY authorized_read ON crm.property FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON crm.property FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.crm_properties', true) = 'edit');
                ALTER TABLE crm.structure_node ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.structure_node FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON crm.structure_node AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.crm_customers', true) IN ('read','edit')
                       AND current_setting('craftos.crm_properties', true) IN ('read','edit')
                       AND property_id = nullif(current_setting('craftos.crm_property_id', true), '')::uuid);
                CREATE POLICY authorized_read ON crm.structure_node FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON crm.structure_node FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.crm_properties', true) = 'edit');
                ALTER TABLE crm.property_assignment ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.property_assignment FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON crm.property_assignment AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.crm_customers', true) IN ('read','edit')
                       AND current_setting('craftos.crm_properties', true) IN ('read','edit')
                       AND current_setting('craftos.crm_relations', true) IN ('read','edit')
                       AND property_id = nullif(current_setting('craftos.crm_property_id', true), '')::uuid);
                CREATE POLICY authorized_read ON crm.property_assignment FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON crm.property_assignment FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.crm_properties', true) = 'edit'
                       AND current_setting('craftos.crm_relations', true) = 'edit');

                CREATE POLICY close_relation ON crm.property_assignment AS RESTRICTIVE FOR UPDATE TO craftos_host_runtime
                    USING (until IS NULL) WITH CHECK (until IS NOT NULL);
                CREATE POLICY property_change ON crm.change_log FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.crm_properties', true) = 'edit'
                       AND action LIKE 'property.%');

                CREATE FUNCTION crm.property_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid) = 3 AND bool_and(
                        c.relowner = to_regrole('craftos_crm_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'DELETE') = (c.relname IN ('structure_node'))
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE WITH GRANT OPTION')
                        AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') =
                            ((c.relname = 'property' AND a.attname IN ('name','revision','archived'))
                              OR (c.relname = 'structure_node' AND a.attname IN ('name','name_key'))
                              OR (c.relname = 'property_assignment' AND a.attname IN ('until'))))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'crm'::regnamespace
                      AND c.relname IN ('property','structure_node','property_assignment')
                      AND a.attnum > 0 AND NOT a.attisdropped
                );
                REVOKE ALL ON FUNCTION crm.property_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION crm.property_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION crm.property_grants_ok();
                DROP POLICY property_change ON crm.change_log;
                """);
            migrationBuilder.DropTable(
                name: "property_assignment",
                schema: "crm");

            migrationBuilder.DropTable(
                name: "structure_node",
                schema: "crm");

            migrationBuilder.DropTable(
                name: "property",
                schema: "crm");
        }
    }
}

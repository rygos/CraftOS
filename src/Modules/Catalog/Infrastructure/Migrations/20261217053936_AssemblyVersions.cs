using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Catalog.Migrations
{
    /// <inheritdoc />
    public partial class AssemblyVersions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "assembly_head",
                schema: "catalog",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    unit = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_assembly_head", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_assembly_head_kind", "kind IN ('kit','package','service')");
                    table.CheckConstraint("ck_assembly_head_number", "number ~ '^[A-Z0-9][A-Z0-9_./-]{0,47}$'");
                    table.CheckConstraint("ck_assembly_head_unit", "unit ~ '^[A-Z0-9][A-Z0-9_./-]{0,15}$'");
                    table.ForeignKey(
                        name: "fk_assembly_head_basis",
                        columns: x => new { x.tenant_id, x.variant_id },
                        principalSchema: "catalog",
                        principalTable: "price_basis",
                        principalColumns: new[] { "tenant_id", "variant_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "assembly_version",
                schema: "catalog",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    assembly_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    reason = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    rule = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_assembly_version", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_assembly_version_fields", "length(btrim(name)) > 0 AND length(btrim(reason)) > 0");
                    table.CheckConstraint("ck_assembly_version_revision", "revision >= 1");
                    table.CheckConstraint("ck_assembly_version_rule", "rule = 'assembly-v1'");
                    table.ForeignKey(
                        name: "fk_assembly_version_head",
                        columns: x => new { x.tenant_id, x.assembly_id },
                        principalSchema: "catalog",
                        principalTable: "assembly_head",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "assembly_part",
                schema: "catalog",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    edition_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(12,6)", precision: 12, scale: 6, nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    pack = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    child_edition_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_assembly_part", x => new { x.tenant_id, x.edition_id, x.position });
                    table.CheckConstraint("ck_assembly_part_position", "position BETWEEN 1 AND 100");
                    table.CheckConstraint("ck_assembly_part_quantity", "quantity > 0 AND quantity < 1000000");
                    table.CheckConstraint("ck_assembly_part_source", "(variant_id IS NOT NULL AND pack IS NOT NULL AND child_edition_id IS NULL) OR (variant_id IS NULL AND pack IS NULL AND child_edition_id IS NOT NULL AND child_edition_id <> edition_id)");
                    table.ForeignKey(
                        name: "fk_assembly_part_child",
                        columns: x => new { x.tenant_id, x.child_edition_id },
                        principalSchema: "catalog",
                        principalTable: "assembly_version",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_assembly_part_pack",
                        columns: x => new { x.tenant_id, x.variant_id, x.pack },
                        principalSchema: "catalog",
                        principalTable: "pack_unit",
                        principalColumns: new[] { "tenant_id", "variant_id", "code" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_assembly_part_parent",
                        columns: x => new { x.tenant_id, x.edition_id },
                        principalSchema: "catalog",
                        principalTable: "assembly_version",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "time_sample",
                schema: "catalog",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    edition_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(12,6)", precision: 12, scale: 6, nullable: false),
                    minutes = table.Column<decimal>(type: "numeric(10,4)", precision: 10, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_time_sample", x => new { x.tenant_id, x.edition_id, x.position });
                    table.CheckConstraint("ck_time_sample_minutes", "minutes > 0 AND minutes < 1000000");
                    table.CheckConstraint("ck_time_sample_position", "position BETWEEN 1 AND 50");
                    table.CheckConstraint("ck_time_sample_quantity", "quantity > 0 AND quantity < 1000000");
                    table.ForeignKey(
                        name: "fk_time_sample_version",
                        columns: x => new { x.tenant_id, x.edition_id },
                        principalSchema: "catalog",
                        principalTable: "assembly_version",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_assembly_head_tenant_id_variant_id",
                schema: "catalog",
                table: "assembly_head",
                columns: new[] { "tenant_id", "variant_id" });

            migrationBuilder.CreateIndex(
                name: "ux_assembly_head_number",
                schema: "catalog",
                table: "assembly_head",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_assembly_part_tenant_id_child_edition_id",
                schema: "catalog",
                table: "assembly_part",
                columns: new[] { "tenant_id", "child_edition_id" });

            migrationBuilder.CreateIndex(
                name: "IX_assembly_part_tenant_id_variant_id_pack",
                schema: "catalog",
                table: "assembly_part",
                columns: new[] { "tenant_id", "variant_id", "pack" });

            migrationBuilder.CreateIndex(
                name: "ux_assembly_version_revision",
                schema: "catalog",
                table: "assembly_version",
                columns: new[] { "tenant_id", "assembly_id", "revision" },
                unique: true);

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON catalog.assembly_head TO craftos_host_runtime;
                ALTER TABLE catalog.assembly_head ENABLE ROW LEVEL SECURITY;
                ALTER TABLE catalog.assembly_head FORCE ROW LEVEL SECURITY;
                CREATE POLICY assembly_scope ON catalog.assembly_head AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('catalog.read','catalog.edit')
                       AND current_setting('craftos.assembly_scope', true) IN ('read','compose','measure'));
                CREATE POLICY assembly_read ON catalog.assembly_head FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY assembly_write ON catalog.assembly_head FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'catalog.edit'
                       AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.assembly_scope', true) = CASE WHEN kind = 'service' THEN 'measure' ELSE 'compose' END);

                GRANT SELECT, INSERT ON catalog.assembly_version TO craftos_host_runtime;
                ALTER TABLE catalog.assembly_version ENABLE ROW LEVEL SECURITY;
                ALTER TABLE catalog.assembly_version FORCE ROW LEVEL SECURITY;
                CREATE POLICY assembly_scope ON catalog.assembly_version AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('catalog.read','catalog.edit')
                       AND current_setting('craftos.assembly_scope', true) IN ('read','compose','measure'));
                CREATE POLICY assembly_read ON catalog.assembly_version FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY assembly_write ON catalog.assembly_version FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'catalog.edit'
                       AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.assembly_scope', true) = (SELECT CASE WHEN h.kind = 'service'
                            THEN 'measure' ELSE 'compose' END FROM catalog.assembly_head h
                            WHERE h.tenant_id = assembly_version.tenant_id AND h.id = assembly_version.assembly_id));

                GRANT SELECT, INSERT ON catalog.assembly_part TO craftos_host_runtime;
                ALTER TABLE catalog.assembly_part ENABLE ROW LEVEL SECURITY;
                ALTER TABLE catalog.assembly_part FORCE ROW LEVEL SECURITY;
                CREATE POLICY assembly_scope ON catalog.assembly_part AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('catalog.read','catalog.edit')
                       AND current_setting('craftos.assembly_scope', true) IN ('read','compose','measure'));
                CREATE POLICY assembly_read ON catalog.assembly_part FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY assembly_write ON catalog.assembly_part FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'catalog.edit'
                       AND current_setting('craftos.assembly_scope', true) = 'compose');

                GRANT SELECT, INSERT ON catalog.time_sample TO craftos_host_runtime;
                ALTER TABLE catalog.time_sample ENABLE ROW LEVEL SECURITY;
                ALTER TABLE catalog.time_sample FORCE ROW LEVEL SECURITY;
                CREATE POLICY assembly_scope ON catalog.time_sample AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('catalog.read','catalog.edit')
                       AND current_setting('craftos.assembly_scope', true) IN ('read','compose','measure'));
                CREATE POLICY assembly_read ON catalog.time_sample FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY assembly_write ON catalog.time_sample FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'catalog.edit'
                       AND current_setting('craftos.assembly_scope', true) = 'measure');

                CREATE FUNCTION catalog.assemblies_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid) = 4 AND bool_and(
                        c.relowner = to_regrole('craftos_catalog_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION'))
                    FROM pg_class c WHERE c.relnamespace = 'catalog'::regnamespace
                      AND c.relname IN ('assembly_head','assembly_version','assembly_part','time_sample')
                );
                REVOKE ALL ON FUNCTION catalog.assemblies_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION catalog.assemblies_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION catalog.assemblies_grants_ok();");
            migrationBuilder.DropTable(
                name: "assembly_part",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "time_sample",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "assembly_version",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "assembly_head",
                schema: "catalog");
        }
    }
}

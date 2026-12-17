using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Catalog.Migrations
{
    /// <inheritdoc />
    public partial class PriceEditions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "price_basis",
                schema: "catalog",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    unit = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_price_basis", x => new { x.tenant_id, x.variant_id });
                    table.CheckConstraint("ck_price_basis_currency", "currency IN ('EUR','CHF','USD','GBP')");
                    table.CheckConstraint("ck_price_basis_unit", "unit ~ '^[A-Z0-9][A-Z0-9_./-]{0,15}$'");
                    table.ForeignKey(
                        name: "fk_price_basis_variant",
                        columns: x => new { x.tenant_id, x.variant_id },
                        principalSchema: "catalog",
                        principalTable: "variant",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "price_import",
                schema: "catalog",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_price_import", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_price_import_supplier", "length(btrim(supplier)) > 0");
                });

            migrationBuilder.CreateTable(
                name: "pack_unit",
                schema: "catalog",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    factor = table.Column<decimal>(type: "numeric(12,6)", precision: 12, scale: 6, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pack_unit", x => new { x.tenant_id, x.variant_id, x.code });
                    table.CheckConstraint("ck_pack_unit_code", "code ~ '^[A-Z0-9][A-Z0-9_./-]{0,15}$'");
                    table.CheckConstraint("ck_pack_unit_factor", "factor > 0 AND factor < 1000000");
                    table.ForeignKey(
                        name: "fk_pack_unit_basis",
                        columns: x => new { x.tenant_id, x.variant_id },
                        principalSchema: "catalog",
                        principalTable: "price_basis",
                        principalColumns: new[] { "tenant_id", "variant_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "price_edition",
                schema: "catalog",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    supplier = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    valid_from = table.Column<DateOnly>(type: "date", nullable: false),
                    pack = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: false),
                    discount = table.Column<decimal>(type: "numeric(4,2)", precision: 4, scale: 2, nullable: false),
                    rule = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    reason = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    import_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_price_edition", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_price_edition_amount", "amount > 0 AND amount < 100000000");
                    table.CheckConstraint("ck_price_edition_discount", "discount >= 0 AND discount < 100");
                    table.CheckConstraint("ck_price_edition_quantity", "quantity BETWEEN 1 AND 1000000");
                    table.CheckConstraint("ck_price_edition_reason", "length(btrim(reason)) > 0");
                    table.CheckConstraint("ck_price_edition_revision", "revision >= 1");
                    table.CheckConstraint("ck_price_edition_rule", "rule = 'net-pack-v1'");
                    table.CheckConstraint("ck_price_edition_series", "(kind = 'sale' AND supplier = '' AND import_id IS NULL) OR (kind = 'purchase' AND length(btrim(supplier)) > 0)");
                    table.ForeignKey(
                        name: "fk_price_edition_import",
                        columns: x => new { x.tenant_id, x.import_id },
                        principalSchema: "catalog",
                        principalTable: "price_import",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_price_edition_pack",
                        columns: x => new { x.tenant_id, x.variant_id, x.pack },
                        principalSchema: "catalog",
                        principalTable: "pack_unit",
                        principalColumns: new[] { "tenant_id", "variant_id", "code" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_price_edition_effective",
                schema: "catalog",
                table: "price_edition",
                columns: new[] { "tenant_id", "variant_id", "kind", "supplier", "valid_from", "revision" },
                descending: new[] { false, false, false, false, true, true });

            migrationBuilder.CreateIndex(
                name: "IX_price_edition_tenant_id_variant_id_pack",
                schema: "catalog",
                table: "price_edition",
                columns: new[] { "tenant_id", "variant_id", "pack" });

            migrationBuilder.CreateIndex(
                name: "ux_price_edition_batch",
                schema: "catalog",
                table: "price_edition",
                columns: new[] { "tenant_id", "import_id", "variant_id" },
                unique: true,
                filter: "import_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_price_edition_revision",
                schema: "catalog",
                table: "price_edition",
                columns: new[] { "tenant_id", "variant_id", "kind", "supplier", "revision" },
                unique: true);

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON catalog.price_basis TO craftos_host_runtime;
                ALTER TABLE catalog.price_basis ENABLE ROW LEVEL SECURITY;
                ALTER TABLE catalog.price_basis FORCE ROW LEVEL SECURITY;
                CREATE POLICY pricing_scope ON catalog.price_basis AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('catalog.read','catalog.edit')
                       AND current_setting('craftos.price_scope', true) IN ('units','sale','purchase','feed'));
                CREATE POLICY pricing_read ON catalog.price_basis FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY pricing_write ON catalog.price_basis FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) = 'catalog.edit'
                       AND current_setting('craftos.price_scope', true) = 'units');

                GRANT SELECT, INSERT ON catalog.pack_unit TO craftos_host_runtime;
                ALTER TABLE catalog.pack_unit ENABLE ROW LEVEL SECURITY;
                ALTER TABLE catalog.pack_unit FORCE ROW LEVEL SECURITY;
                CREATE POLICY pricing_scope ON catalog.pack_unit AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('catalog.read','catalog.edit')
                       AND current_setting('craftos.price_scope', true) IN ('units','sale','purchase','feed'));
                CREATE POLICY pricing_read ON catalog.pack_unit FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY pricing_write ON catalog.pack_unit FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) = 'catalog.edit'
                       AND current_setting('craftos.price_scope', true) = 'units');

                GRANT SELECT, INSERT ON catalog.price_import TO craftos_host_runtime;
                ALTER TABLE catalog.price_import ENABLE ROW LEVEL SECURITY;
                ALTER TABLE catalog.price_import FORCE ROW LEVEL SECURITY;
                CREATE POLICY pricing_scope ON catalog.price_import AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('catalog.read','catalog.edit')
                       AND current_setting('craftos.price_scope', true) = 'feed');
                CREATE POLICY pricing_read ON catalog.price_import FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY pricing_write ON catalog.price_import FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) = 'catalog.edit');

                GRANT SELECT, INSERT ON catalog.price_edition TO craftos_host_runtime;
                ALTER TABLE catalog.price_edition ENABLE ROW LEVEL SECURITY;
                ALTER TABLE catalog.price_edition FORCE ROW LEVEL SECURITY;
                CREATE POLICY pricing_scope ON catalog.price_edition AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('catalog.read','catalog.edit')
                       AND (kind = current_setting('craftos.price_scope', true) OR (kind = 'purchase' AND current_setting('craftos.price_scope', true) = 'feed')));
                CREATE POLICY pricing_read ON catalog.price_edition FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY pricing_write ON catalog.price_edition FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) = 'catalog.edit'
                       AND (import_id IS NOT NULL) = (current_setting('craftos.price_scope', true) = 'feed'));

                CREATE FUNCTION catalog.pricing_grants_ok() RETURNS boolean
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
                      AND c.relname IN ('price_basis','pack_unit','price_import','price_edition')
                );
                REVOKE ALL ON FUNCTION catalog.pricing_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION catalog.pricing_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION catalog.pricing_grants_ok();");
            migrationBuilder.DropTable(
                name: "price_edition",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "price_import",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "pack_unit",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "price_basis",
                schema: "catalog");
        }
    }
}

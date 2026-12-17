using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Catalog.Migrations
{
    /// <inheritdoc />
    public partial class ProductDirectory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "catalog");

            migrationBuilder.CreateTable(
                name: "article_group",
                schema: "catalog",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_article_group", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_article_group_number", "number ~ '^[A-Z0-9][A-Z0-9_./-]{0,47}$'");
                });

            migrationBuilder.CreateTable(
                name: "change_log",
                schema: "catalog",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    action = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_change_log", x => new { x.tenant_id, x.subject_id, x.revision });
                    table.CheckConstraint("ck_change_log_revision", "revision >= 1");
                });

            migrationBuilder.CreateTable(
                name: "manufacturer",
                schema: "catalog",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_manufacturer", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_manufacturer_number", "number ~ '^[A-Z0-9][A-Z0-9_./-]{0,47}$'");
                });

            migrationBuilder.CreateTable(
                name: "feature",
                schema: "catalog",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    group_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_feature", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("AK_feature_tenant_id_group_id_id", x => new { x.tenant_id, x.group_id, x.id });
                    table.CheckConstraint("ck_feature_kind", "kind IN ('text','decimal','boolean')");
                    table.ForeignKey(
                        name: "fk_feature_group",
                        columns: x => new { x.tenant_id, x.group_id },
                        principalSchema: "catalog",
                        principalTable: "article_group",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "product",
                schema: "catalog",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    manufacturer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    maker_number = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    group_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_product", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("AK_product_tenant_id_group_id_id", x => new { x.tenant_id, x.group_id, x.id });
                    table.CheckConstraint("ck_product_number", "number ~ '^[A-Z0-9][A-Z0-9_./-]{0,47}$'");
                    table.CheckConstraint("ck_product_revision", "revision > 0");
                    table.ForeignKey(
                        name: "fk_product_group",
                        columns: x => new { x.tenant_id, x.group_id },
                        principalSchema: "catalog",
                        principalTable: "article_group",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_product_manufacturer",
                        columns: x => new { x.tenant_id, x.manufacturer_id },
                        principalSchema: "catalog",
                        principalTable: "manufacturer",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "feature_value",
                schema: "catalog",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    feature_id = table.Column<Guid>(type: "uuid", nullable: false),
                    group_id = table.Column<Guid>(type: "uuid", nullable: false),
                    value = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_feature_value", x => new { x.tenant_id, x.product_id, x.feature_id });
                    table.CheckConstraint("ck_feature_value_filled", "length(btrim(value)) > 0");
                    table.ForeignKey(
                        name: "fk_feature_value_feature",
                        columns: x => new { x.tenant_id, x.group_id, x.feature_id },
                        principalSchema: "catalog",
                        principalTable: "feature",
                        principalColumns: new[] { "tenant_id", "group_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_feature_value_product",
                        columns: x => new { x.tenant_id, x.group_id, x.product_id },
                        principalSchema: "catalog",
                        principalTable: "product",
                        principalColumns: new[] { "tenant_id", "group_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_number",
                schema: "catalog",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    number = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_supplier_number", x => new { x.tenant_id, x.supplier, x.number });
                    table.ForeignKey(
                        name: "fk_supplier_number_product",
                        columns: x => new { x.tenant_id, x.product_id },
                        principalSchema: "catalog",
                        principalTable: "product",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "variant",
                schema: "catalog",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    retired = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_variant", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_variant_product",
                        columns: x => new { x.tenant_id, x.product_id },
                        principalSchema: "catalog",
                        principalTable: "product",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "substitute",
                schema: "catalog",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_substitute", x => new { x.tenant_id, x.variant_id, x.target_id });
                    table.CheckConstraint("ck_substitute_direct", "variant_id <> target_id");
                    table.CheckConstraint("ck_substitute_kind", "kind IN ('alternative','replacement')");
                    table.ForeignKey(
                        name: "fk_substitute_target",
                        columns: x => new { x.tenant_id, x.target_id },
                        principalSchema: "catalog",
                        principalTable: "variant",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_substitute_variant",
                        columns: x => new { x.tenant_id, x.variant_id },
                        principalSchema: "catalog",
                        principalTable: "variant",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tracking_label",
                schema: "catalog",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    barcode = table.Column<string>(type: "character varying(96)", maxLength: 96, nullable: false),
                    qr = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    batch = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    serial = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tracking_label", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_tracking_label_codes", "length(btrim(barcode)) > 0 AND length(btrim(qr)) > 0");
                    table.ForeignKey(
                        name: "fk_tracking_label_variant",
                        columns: x => new { x.tenant_id, x.variant_id },
                        principalSchema: "catalog",
                        principalTable: "variant",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_article_group_number",
                schema: "catalog",
                table: "article_group",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_feature_code",
                schema: "catalog",
                table: "feature",
                columns: new[] { "tenant_id", "group_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_feature_value_tenant_id_group_id_feature_id",
                schema: "catalog",
                table: "feature_value",
                columns: new[] { "tenant_id", "group_id", "feature_id" });

            migrationBuilder.CreateIndex(
                name: "IX_feature_value_tenant_id_group_id_product_id",
                schema: "catalog",
                table: "feature_value",
                columns: new[] { "tenant_id", "group_id", "product_id" });

            migrationBuilder.CreateIndex(
                name: "ux_manufacturer_number",
                schema: "catalog",
                table: "manufacturer",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_product_group",
                schema: "catalog",
                table: "product",
                columns: new[] { "tenant_id", "group_id", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_product_maker",
                schema: "catalog",
                table: "product",
                columns: new[] { "tenant_id", "manufacturer_id", "maker_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_product_number",
                schema: "catalog",
                table: "product",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_substitute_tenant_id_target_id",
                schema: "catalog",
                table: "substitute",
                columns: new[] { "tenant_id", "target_id" });

            migrationBuilder.CreateIndex(
                name: "ux_substitute_replacement",
                schema: "catalog",
                table: "substitute",
                columns: new[] { "tenant_id", "variant_id" },
                unique: true,
                filter: "kind = 'replacement'");

            migrationBuilder.CreateIndex(
                name: "ux_supplier_number_product",
                schema: "catalog",
                table: "supplier_number",
                columns: new[] { "tenant_id", "product_id", "supplier" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_tracking_label_barcode",
                schema: "catalog",
                table: "tracking_label",
                columns: new[] { "tenant_id", "barcode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_tracking_label_qr",
                schema: "catalog",
                table: "tracking_label",
                columns: new[] { "tenant_id", "qr" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_tracking_label_serial",
                schema: "catalog",
                table: "tracking_label",
                columns: new[] { "tenant_id", "variant_id", "serial" },
                unique: true,
                filter: "serial IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_variant_code",
                schema: "catalog",
                table: "variant",
                columns: new[] { "tenant_id", "product_id", "code" },
                unique: true);

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON catalog.manufacturer TO craftos_host_runtime;
                GRANT SELECT, INSERT ON catalog.article_group TO craftos_host_runtime;
                GRANT SELECT, INSERT ON catalog.feature TO craftos_host_runtime;
                GRANT SELECT, INSERT, UPDATE (revision, name) ON catalog.product TO craftos_host_runtime;
                GRANT SELECT, INSERT ON catalog.supplier_number TO craftos_host_runtime;
                GRANT SELECT, INSERT, UPDATE (value) ON catalog.feature_value TO craftos_host_runtime;
                GRANT SELECT, INSERT, UPDATE (retired) ON catalog.variant TO craftos_host_runtime;
                GRANT SELECT, INSERT ON catalog.substitute TO craftos_host_runtime;
                GRANT SELECT, INSERT ON catalog.tracking_label TO craftos_host_runtime;
                GRANT SELECT, INSERT ON catalog.change_log TO craftos_host_runtime;
                ALTER TABLE catalog.manufacturer ENABLE ROW LEVEL SECURITY;
                ALTER TABLE catalog.manufacturer FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON catalog.manufacturer AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('catalog.read','catalog.edit','catalog.approve'));
                CREATE POLICY authorized_read ON catalog.manufacturer FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON catalog.manufacturer FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'catalog.edit');
                ALTER TABLE catalog.article_group ENABLE ROW LEVEL SECURITY;
                ALTER TABLE catalog.article_group FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON catalog.article_group AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('catalog.read','catalog.edit','catalog.approve'));
                CREATE POLICY authorized_read ON catalog.article_group FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON catalog.article_group FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'catalog.edit');
                ALTER TABLE catalog.feature ENABLE ROW LEVEL SECURITY;
                ALTER TABLE catalog.feature FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON catalog.feature AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('catalog.read','catalog.edit','catalog.approve'));
                CREATE POLICY authorized_read ON catalog.feature FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON catalog.feature FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'catalog.edit');
                ALTER TABLE catalog.product ENABLE ROW LEVEL SECURITY;
                ALTER TABLE catalog.product FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON catalog.product AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('catalog.read','catalog.edit','catalog.approve'));
                CREATE POLICY authorized_read ON catalog.product FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON catalog.product FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('catalog.edit','catalog.approve'));
                ALTER TABLE catalog.supplier_number ENABLE ROW LEVEL SECURITY;
                ALTER TABLE catalog.supplier_number FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON catalog.supplier_number AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('catalog.read','catalog.edit','catalog.approve'));
                CREATE POLICY authorized_read ON catalog.supplier_number FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON catalog.supplier_number FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'catalog.edit');
                ALTER TABLE catalog.feature_value ENABLE ROW LEVEL SECURITY;
                ALTER TABLE catalog.feature_value FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON catalog.feature_value AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('catalog.read','catalog.edit','catalog.approve'));
                CREATE POLICY authorized_read ON catalog.feature_value FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON catalog.feature_value FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'catalog.edit');
                ALTER TABLE catalog.variant ENABLE ROW LEVEL SECURITY;
                ALTER TABLE catalog.variant FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON catalog.variant AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('catalog.read','catalog.edit','catalog.approve'));
                CREATE POLICY authorized_read ON catalog.variant FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON catalog.variant FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'catalog.edit');
                ALTER TABLE catalog.substitute ENABLE ROW LEVEL SECURITY;
                ALTER TABLE catalog.substitute FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON catalog.substitute AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('catalog.read','catalog.edit','catalog.approve'));
                CREATE POLICY authorized_read ON catalog.substitute FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON catalog.substitute FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'catalog.approve');
                ALTER TABLE catalog.tracking_label ENABLE ROW LEVEL SECURITY;
                ALTER TABLE catalog.tracking_label FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON catalog.tracking_label AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('catalog.read','catalog.edit','catalog.approve'));
                CREATE POLICY authorized_read ON catalog.tracking_label FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON catalog.tracking_label FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'catalog.edit');
                ALTER TABLE catalog.change_log ENABLE ROW LEVEL SECURITY;
                ALTER TABLE catalog.change_log FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON catalog.change_log AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('catalog.read','catalog.edit','catalog.approve'));
                CREATE POLICY authorized_read ON catalog.change_log FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON catalog.change_log FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('catalog.edit','catalog.approve'));

                REVOKE SELECT ON catalog.change_log FROM craftos_host_runtime;
                CREATE POLICY original_change ON catalog.change_log AS RESTRICTIVE FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid);
                CREATE POLICY original_substitute ON catalog.substitute AS RESTRICTIVE FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid);
                CREATE POLICY original_label ON catalog.tracking_label AS RESTRICTIVE FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid);
                CREATE POLICY retire_once ON catalog.variant AS RESTRICTIVE FOR UPDATE TO craftos_host_runtime
                    USING (NOT retired) WITH CHECK (retired);

                CREATE FUNCTION catalog.runtime_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid) = 10 AND bool_and(
                        c.relowner = to_regrole('craftos_catalog_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT') = (c.relname <> 'change_log')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'SELECT') = (c.relname <> 'change_log')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'DELETE') = false
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE WITH GRANT OPTION')
                        AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') =
                            ((c.relname = 'product' AND a.attname IN ('revision','name'))
                              OR (c.relname = 'feature_value' AND a.attname IN ('value'))
                              OR (c.relname = 'variant' AND a.attname IN ('retired'))))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'catalog'::regnamespace
                      AND c.relname IN ('manufacturer','article_group','feature','product','supplier_number','feature_value','variant','substitute','tracking_label','change_log')
                      AND a.attnum > 0 AND NOT a.attisdropped
                );
                REVOKE ALL ON FUNCTION catalog.runtime_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION catalog.runtime_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION catalog.runtime_grants_ok();");
            migrationBuilder.DropTable(
                name: "change_log",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "feature_value",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "substitute",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "supplier_number",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "tracking_label",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "feature",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "variant",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "product",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "article_group",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "manufacturer",
                schema: "catalog");
        }
    }
}

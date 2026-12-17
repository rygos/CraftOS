using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Tenancy.Migrations
{
    /// <inheritdoc />
    public partial class CompanySettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "company_module",
                schema: "tenancy",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_company_module", x => new { x.tenant_id, x.company_id, x.code });
                    table.ForeignKey(
                        name: "fk_company_module_company",
                        columns: x => new { x.tenant_id, x.company_id },
                        principalSchema: "tenancy",
                        principalTable: "company",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "letterhead",
                schema: "tenancy",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    lines = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_letterhead", x => new { x.tenant_id, x.company_id, x.id });
                    table.CheckConstraint("ck_letterhead_text", "length(btrim(lines)) > 0");
                    table.ForeignKey(
                        name: "fk_letterhead_company",
                        columns: x => new { x.tenant_id, x.company_id },
                        principalSchema: "tenancy",
                        principalTable: "company",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "number_series",
                schema: "tenancy",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    prefix = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    next_number = table.Column<long>(type: "bigint", nullable: false),
                    letterhead_id = table.Column<Guid>(type: "uuid", nullable: false),
                    profile = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_number_series", x => new { x.tenant_id, x.company_id, x.id });
                    table.CheckConstraint("ck_series_counter", "next_number BETWEEN 1 AND 1000000000");
                    table.CheckConstraint("ck_series_prefix", "prefix ~ '^[A-Z][A-Z0-9-]{0,15}$'");
                    table.ForeignKey(
                        name: "fk_series_letterhead",
                        columns: x => new { x.tenant_id, x.company_id, x.letterhead_id },
                        principalSchema: "tenancy",
                        principalTable: "letterhead",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "company_document",
                schema: "tenancy",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    series_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence_number = table.Column<long>(type: "bigint", nullable: false),
                    document_date = table.Column<DateOnly>(type: "date", nullable: false),
                    title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    net_amount = table.Column<decimal>(type: "numeric(11,2)", precision: 11, scale: 2, nullable: false),
                    tax_amount = table.Column<decimal>(type: "numeric(11,2)", precision: 11, scale: 2, nullable: false),
                    gross_amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    snapshot = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_company_document", x => new { x.tenant_id, x.company_id, x.id });
                    table.CheckConstraint("ck_document_currency", "currency = 'EUR'");
                    table.CheckConstraint("ck_document_number", "sequence_number BETWEEN 1 AND 999999999");
                    table.CheckConstraint("ck_document_value", "net_amount BETWEEN 0.01 AND 999999999.99 AND tax_amount >= 0 AND gross_amount = net_amount + tax_amount");
                    table.ForeignKey(
                        name: "fk_document_series",
                        columns: x => new { x.tenant_id, x.company_id, x.series_id },
                        principalSchema: "tenancy",
                        principalTable: "number_series",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "number_edition",
                schema: "tenancy",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    series_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    next_number = table.Column<long>(type: "bigint", nullable: false),
                    letterhead_id = table.Column<Guid>(type: "uuid", nullable: false),
                    profile = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    evidence = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    review = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_number_edition", x => new { x.tenant_id, x.company_id, x.series_id, x.revision });
                    table.ForeignKey(
                        name: "fk_edition_letterhead",
                        columns: x => new { x.tenant_id, x.company_id, x.letterhead_id },
                        principalSchema: "tenancy",
                        principalTable: "letterhead",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_edition_series",
                        columns: x => new { x.tenant_id, x.company_id, x.series_id },
                        principalSchema: "tenancy",
                        principalTable: "number_series",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "uq_document_number",
                schema: "tenancy",
                table: "company_document",
                columns: new[] { "tenant_id", "company_id", "series_id", "sequence_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "uq_document_request",
                schema: "tenancy",
                table: "company_document",
                columns: new[] { "tenant_id", "company_id", "request_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_number_edition_tenant_id_company_id_letterhead_id",
                schema: "tenancy",
                table: "number_edition",
                columns: new[] { "tenant_id", "company_id", "letterhead_id" });

            migrationBuilder.CreateIndex(
                name: "IX_number_series_tenant_id_company_id_letterhead_id",
                schema: "tenancy",
                table: "number_series",
                columns: new[] { "tenant_id", "company_id", "letterhead_id" });

            migrationBuilder.CreateIndex(
                name: "uq_series_prefix",
                schema: "tenancy",
                table: "number_series",
                columns: new[] { "tenant_id", "company_id", "prefix" },
                unique: true);

            migrationBuilder.Sql("""
                ALTER TABLE tenancy.company_module ENABLE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.company_module FORCE ROW LEVEL SECURITY;
                CREATE POLICY company_settings ON tenancy.company_module TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND current_setting('craftos.company_admin', true) = 'yes');
                GRANT SELECT, INSERT, UPDATE (enabled) ON tenancy.company_module TO craftos_host_runtime;

                ALTER TABLE tenancy.letterhead ENABLE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.letterhead FORCE ROW LEVEL SECURITY;
                CREATE POLICY company_settings ON tenancy.letterhead TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND current_setting('craftos.company_admin', true) = 'yes');
                GRANT SELECT, INSERT ON tenancy.letterhead TO craftos_host_runtime;

                ALTER TABLE tenancy.number_series ENABLE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.number_series FORCE ROW LEVEL SECURITY;
                CREATE POLICY company_settings ON tenancy.number_series TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND current_setting('craftos.company_admin', true) = 'yes');
                GRANT SELECT, INSERT, UPDATE (next_number, profile, letterhead_id) ON tenancy.number_series TO craftos_host_runtime;

                ALTER TABLE tenancy.number_edition ENABLE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.number_edition FORCE ROW LEVEL SECURITY;
                CREATE POLICY company_settings ON tenancy.number_edition TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND current_setting('craftos.company_admin', true) = 'yes');
                GRANT SELECT, INSERT ON tenancy.number_edition TO craftos_host_runtime;

                ALTER TABLE tenancy.company_document ENABLE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.company_document FORCE ROW LEVEL SECURITY;
                CREATE POLICY company_settings ON tenancy.company_document TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND current_setting('craftos.company_admin', true) = 'yes');
                GRANT SELECT, INSERT ON tenancy.company_document TO craftos_host_runtime;

                CREATE FUNCTION tenancy.settings_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid) = 5 AND bool_and(
                        c.relowner = to_regrole('craftos_tenancy_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE')
                        AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') =
                            ((c.relname = 'company_module' AND a.attname IN ('enabled'))
                             OR (c.relname = 'number_series' AND a.attname IN ('next_number','profile','letterhead_id'))))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'tenancy'::regnamespace
                      AND c.relname IN ('company_module','letterhead','number_series','number_edition','company_document')
                      AND a.attnum > 0 AND NOT a.attisdropped
                );
                REVOKE ALL ON FUNCTION tenancy.settings_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION tenancy.settings_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION tenancy.settings_grants_ok()");
            migrationBuilder.DropTable(
                name: "company_document",
                schema: "tenancy");

            migrationBuilder.DropTable(
                name: "company_module",
                schema: "tenancy");

            migrationBuilder.DropTable(
                name: "number_edition",
                schema: "tenancy");

            migrationBuilder.DropTable(
                name: "number_series",
                schema: "tenancy");

            migrationBuilder.DropTable(
                name: "letterhead",
                schema: "tenancy");
        }
    }
}

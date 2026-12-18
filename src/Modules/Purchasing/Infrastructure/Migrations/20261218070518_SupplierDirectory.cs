using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Purchasing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SupplierDirectory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "purchasing");

            migrationBuilder.CreateTable(
                name: "supplier",
                schema: "purchasing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_supplier", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_supplier_number", "number ~ '^[A-Z0-9][A-Z0-9._/-]*$'");
                });

            migrationBuilder.CreateTable(
                name: "supplier_contract",
                schema: "purchasing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    content = table.Column<string>(type: "text", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_supplier_contract", x => new { x.tenant_id, x.supplier_id, x.company_id, x.reference, x.revision });
                    table.CheckConstraint("ck_supplier_contract", "revision > 0 AND length(content) > 2");
                    table.ForeignKey(
                        name: "fk_supplier_contract_supplier",
                        columns: x => new { x.tenant_id, x.supplier_id },
                        principalSchema: "purchasing",
                        principalTable: "supplier",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_review",
                schema: "purchasing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    content = table.Column<string>(type: "text", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_supplier_review", x => new { x.tenant_id, x.supplier_id, x.company_id, x.revision });
                    table.CheckConstraint("ck_supplier_review", "revision > 0 AND length(content) > 2");
                    table.ForeignKey(
                        name: "fk_supplier_review_supplier",
                        columns: x => new { x.tenant_id, x.supplier_id },
                        principalSchema: "purchasing",
                        principalTable: "supplier",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_revision",
                schema: "purchasing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    content = table.Column<string>(type: "text", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_supplier_revision", x => new { x.tenant_id, x.supplier_id, x.revision });
                    table.CheckConstraint("ck_supplier_revision", "revision > 0 AND length(content) > 2");
                    table.ForeignKey(
                        name: "fk_supplier_revision_supplier",
                        columns: x => new { x.tenant_id, x.supplier_id },
                        principalSchema: "purchasing",
                        principalTable: "supplier",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_supplier_number",
                schema: "purchasing",
                table: "supplier",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON purchasing.supplier TO craftos_host_runtime;
                ALTER TABLE purchasing.supplier ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.supplier FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON purchasing.supplier AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL);
                CREATE POLICY authorized_read ON purchasing.supplier FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('purchasing.read', 'purchasing.register', 'purchasing.update', 'purchasing.profile', 'purchasing.rate', 'purchasing.agree', 'purchasing.article'));
                CREATE POLICY authorized_append ON purchasing.supplier FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('purchasing.register'));

                GRANT SELECT, INSERT ON purchasing.supplier_revision TO craftos_host_runtime;
                ALTER TABLE purchasing.supplier_revision ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.supplier_revision FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON purchasing.supplier_revision AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL);
                CREATE POLICY authorized_read ON purchasing.supplier_revision FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('purchasing.read', 'purchasing.register', 'purchasing.update', 'purchasing.profile', 'purchasing.rate', 'purchasing.agree', 'purchasing.article'));
                CREATE POLICY authorized_append ON purchasing.supplier_revision FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('purchasing.register', 'purchasing.update'));

                GRANT SELECT, INSERT ON purchasing.supplier_review TO craftos_host_runtime;
                ALTER TABLE purchasing.supplier_review ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.supplier_review FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON purchasing.supplier_review AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON purchasing.supplier_review FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('purchasing.profile', 'purchasing.rate'));
                CREATE POLICY authorized_append ON purchasing.supplier_review FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('purchasing.rate'));

                GRANT SELECT, INSERT ON purchasing.supplier_contract TO craftos_host_runtime;
                ALTER TABLE purchasing.supplier_contract ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.supplier_contract FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON purchasing.supplier_contract AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND current_setting('craftos.read_supplier_terms', true) = 'yes');
                CREATE POLICY authorized_read ON purchasing.supplier_contract FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('purchasing.profile', 'purchasing.agree'));
                CREATE POLICY authorized_append ON purchasing.supplier_contract FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('purchasing.agree'));

                CREATE FUNCTION purchasing.supplier_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 4 AND bool_and(
                        c.relowner = to_regrole('craftos_purchasing_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'purchasing'::regnamespace
                        AND c.relname IN ('supplier', 'supplier_revision', 'supplier_review', 'supplier_contract'));
                REVOKE ALL ON FUNCTION purchasing.supplier_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION purchasing.supplier_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION purchasing.supplier_grants_ok();");

            migrationBuilder.DropTable(
                name: "supplier_contract",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "supplier_review",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "supplier_revision",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "supplier",
                schema: "purchasing");
        }
    }
}

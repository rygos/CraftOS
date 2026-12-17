using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Tenancy.Migrations
{
    /// <inheritdoc />
    public partial class SetupWizard : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "setup_draft",
                schema: "tenancy",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    flow_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    company_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    legal_form = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    seat = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    branch_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    branch_code = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    enable_numbering = table.Column<bool>(type: "boolean", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_setup_draft", x => x.tenant_id);
                    table.CheckConstraint("ck_setup_state", "(company_name IS NULL AND legal_form IS NULL AND seat IS NULL AND branch_code IS NULL\n AND branch_name IS NULL AND NOT enable_numbering AND (company_id IS NULL OR company_id = flow_id))\nOR (company_id IS NULL AND company_name IS NOT NULL AND legal_form IS NOT NULL AND seat IS NOT NULL\n    AND ((branch_code IS NULL AND branch_name IS NULL AND NOT enable_numbering)\n         OR (branch_code IS NOT NULL AND branch_name IS NOT NULL)))");
                    table.CheckConstraint("ck_setup_version", "version > 0");
                    table.ForeignKey(
                        name: "fk_setup_company",
                        columns: x => new { x.tenant_id, x.company_id },
                        principalSchema: "tenancy",
                        principalTable: "company",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_setup_member",
                        columns: x => new { x.tenant_id, x.actor_id },
                        principalSchema: "tenancy",
                        principalTable: "membership",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_setup_draft_tenant_id_actor_id",
                schema: "tenancy",
                table: "setup_draft",
                columns: new[] { "tenant_id", "actor_id" });

            migrationBuilder.CreateIndex(
                name: "IX_setup_draft_tenant_id_company_id",
                schema: "tenancy",
                table: "setup_draft",
                columns: new[] { "tenant_id", "company_id" });

            migrationBuilder.Sql("""
                ALTER TABLE tenancy.setup_draft ENABLE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.setup_draft FORCE ROW LEVEL SECURITY;
                CREATE POLICY private_draft ON tenancy.setup_draft TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid);
                GRANT SELECT, INSERT, UPDATE (version, company_name, legal_form, seat, branch_name, branch_code, enable_numbering, company_id) ON tenancy.setup_draft TO craftos_host_runtime;

                CREATE FUNCTION tenancy.setup_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid) = 1 AND bool_and(
                        c.relowner = to_regrole('craftos_tenancy_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE')
                        AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') =
                            ((c.relname = 'setup_draft' AND a.attname IN ('version','company_name','legal_form','seat','branch_name','branch_code','enable_numbering','company_id'))))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'tenancy'::regnamespace
                      AND c.relname IN ('setup_draft')
                      AND a.attnum > 0 AND NOT a.attisdropped
                );
                REVOKE ALL ON FUNCTION tenancy.setup_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION tenancy.setup_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION tenancy.setup_grants_ok()");
            migrationBuilder.DropTable(
                name: "setup_draft",
                schema: "tenancy");
        }
    }
}

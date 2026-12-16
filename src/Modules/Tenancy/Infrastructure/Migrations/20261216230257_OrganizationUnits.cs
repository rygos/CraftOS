using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Tenancy.Migrations
{
    /// <inheritdoc />
    public partial class OrganizationUnits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "department",
                schema: "tenancy",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_department", x => new { x.tenant_id, x.company_id, x.id });
                    table.CheckConstraint("ck_department_name", "length(btrim(name)) > 0");
                    table.ForeignKey(
                        name: "fk_department_branch",
                        columns: x => new { x.tenant_id, x.company_id, x.branch_id },
                        principalSchema: "tenancy",
                        principalTable: "branch",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_department_company",
                        columns: x => new { x.tenant_id, x.company_id },
                        principalSchema: "tenancy",
                        principalTable: "company",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "team",
                schema: "tenancy",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_team", x => new { x.tenant_id, x.company_id, x.id });
                    table.CheckConstraint("ck_team_name", "length(btrim(name)) > 0");
                    table.ForeignKey(
                        name: "fk_team_company",
                        columns: x => new { x.tenant_id, x.company_id },
                        principalSchema: "tenancy",
                        principalTable: "company",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_team_department",
                        columns: x => new { x.tenant_id, x.company_id, x.department_id },
                        principalSchema: "tenancy",
                        principalTable: "department",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_department_branch",
                schema: "tenancy",
                table: "department",
                columns: new[] { "tenant_id", "company_id", "branch_id" });

            migrationBuilder.CreateIndex(
                name: "ix_team_department",
                schema: "tenancy",
                table: "team",
                columns: new[] { "tenant_id", "company_id", "department_id" });

            migrationBuilder.Sql("""
                ALTER TABLE tenancy.department ENABLE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.department FORCE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.team ENABLE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.team FORCE ROW LEVEL SECURITY;

                CREATE POLICY scoped ON tenancy.department TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY scoped ON tenancy.team TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);

                GRANT SELECT, INSERT, UPDATE (name, branch_id) ON tenancy.department TO craftos_host_runtime;
                GRANT SELECT, INSERT, UPDATE (name, department_id) ON tenancy.team TO craftos_host_runtime;

                CREATE FUNCTION tenancy.unit_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid) = 2 AND bool_and(
                        c.relowner = to_regrole('craftos_tenancy_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE')
                        AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') =
                            (a.attname IN ('name','branch_id','department_id')))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'tenancy'::regnamespace
                      AND c.relname IN ('department','team')
                      AND a.attnum > 0 AND NOT a.attisdropped
                );
                REVOKE ALL ON FUNCTION tenancy.unit_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION tenancy.unit_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION tenancy.unit_grants_ok();");
            migrationBuilder.DropTable(
                name: "team",
                schema: "tenancy");

            migrationBuilder.DropTable(
                name: "department",
                schema: "tenancy");
        }
    }
}

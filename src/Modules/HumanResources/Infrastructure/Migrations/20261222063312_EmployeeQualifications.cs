using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.HumanResources.Migrations
{
    /// <inheritdoc />
    public partial class EmployeeQualifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "employee_qualification",
                schema: "personnel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    qualification_id = table.Column<Guid>(type: "uuid", nullable: false),
                    valid_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    valid_until_exclusive = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_employee_qualification", x => new { x.tenant_id, x.company_id, x.employee_id, x.qualification_id, x.valid_from, x.valid_until_exclusive });
                    table.CheckConstraint("ck_employee_qualification_window", "qualification_id <> '00000000-0000-0000-0000-000000000000' AND valid_from < valid_until_exclusive");
                    table.ForeignKey(
                        name: "fk_employee_qualification_home",
                        columns: x => new { x.tenant_id, x.company_id, x.employee_id },
                        principalSchema: "personnel",
                        principalTable: "employee",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql("""
                REVOKE ALL ON personnel.employee_qualification FROM PUBLIC;
                GRANT SELECT (tenant_id, company_id, employee_id, qualification_id, valid_from, valid_until_exclusive)
                    ON personnel.employee_qualification TO craftos_host_runtime;
                ALTER TABLE personnel.employee_qualification ENABLE ROW LEVEL SECURITY;
                ALTER TABLE personnel.employee_qualification FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON personnel.employee_qualification AS RESTRICTIVE FOR SELECT TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL);
                CREATE POLICY planning_check ON personnel.employee_qualification FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'personnel.qualification.check'
                       AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                       AND qualification_id = nullif(current_setting('craftos.qualification_id', true), '')::uuid);

                CREATE FUNCTION personnel.qualification_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 1 AND bool_and(
                        c.relowner = to_regrole('craftos_personnel_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid,
                            'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'INSERT,UPDATE,REFERENCES,SELECT WITH GRANT OPTION')
                        AND (SELECT count(*) = 6 AND bool_and(has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'SELECT'))
                             FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped)
                        AND (SELECT count(*) = 2 AND bool_and(p.polcmd = 'r') AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                             FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'personnel'::regnamespace AND c.relname = 'employee_qualification');
                REVOKE ALL ON FUNCTION personnel.qualification_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION personnel.qualification_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION personnel.qualification_grants_ok();");
            migrationBuilder.DropTable(
                name: "employee_qualification",
                schema: "personnel");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.HumanResources.Migrations
{
    /// <inheritdoc />
    public partial class EmployeeDirectory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "personnel");

            migrationBuilder.CreateTable(
                name: "employee",
                schema: "personnel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_employee", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("uq_employee_home", x => new { x.tenant_id, x.company_id, x.id });
                    table.CheckConstraint("ck_employee_number", "number ~ '^[A-Z0-9][A-Z0-9._/-]*$'");
                });

            migrationBuilder.CreateTable(
                name: "employee_revision",
                schema: "personnel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    job = table.Column<string>(type: "character varying(90)", maxLength: 90, nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    team_id = table.Column<Guid>(type: "uuid", nullable: true),
                    membership_id = table.Column<Guid>(type: "uuid", nullable: true),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_employee_revision", x => new { x.tenant_id, x.employee_id, x.revision });
                    table.CheckConstraint("ck_employee_revision", "revision > 0 AND length(trim(name)) > 0 AND length(trim(job)) > 0");
                    table.ForeignKey(
                        name: "fk_employee_revision_home",
                        columns: x => new { x.tenant_id, x.company_id, x.employee_id },
                        principalSchema: "personnel",
                        principalTable: "employee",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_employee_number",
                schema: "personnel",
                table: "employee",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_employee_member",
                schema: "personnel",
                table: "employee_revision",
                columns: new[] { "tenant_id", "company_id", "membership_id" });

            migrationBuilder.CreateIndex(
                name: "IX_employee_revision_tenant_id_company_id_employee_id",
                schema: "personnel",
                table: "employee_revision",
                columns: new[] { "tenant_id", "company_id", "employee_id" });

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON personnel.employee TO craftos_host_runtime;
                ALTER TABLE personnel.employee ENABLE ROW LEVEL SECURITY;
                ALTER TABLE personnel.employee FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON personnel.employee AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON personnel.employee FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('personnel.read', 'personnel.edit'));
                CREATE POLICY authorized_append ON personnel.employee FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('personnel.edit'));

                GRANT SELECT, INSERT ON personnel.employee_revision TO craftos_host_runtime;
                ALTER TABLE personnel.employee_revision ENABLE ROW LEVEL SECURITY;
                ALTER TABLE personnel.employee_revision FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON personnel.employee_revision AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON personnel.employee_revision FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('personnel.read', 'personnel.edit'));
                CREATE POLICY authorized_append ON personnel.employee_revision FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('personnel.edit'));

                CREATE FUNCTION personnel.directory_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 2 AND bool_and(
                        c.relowner = to_regrole('craftos_personnel_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'personnel'::regnamespace
                        AND c.relname IN ('employee', 'employee_revision'));
                REVOKE ALL ON FUNCTION personnel.directory_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION personnel.directory_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION personnel.directory_grants_ok();");
            migrationBuilder.DropTable(
                name: "employee_revision",
                schema: "personnel");

            migrationBuilder.DropTable(
                name: "employee",
                schema: "personnel");
        }
    }
}

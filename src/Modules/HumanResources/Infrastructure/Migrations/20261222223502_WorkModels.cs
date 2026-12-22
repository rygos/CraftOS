using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.HumanResources.Migrations
{
    /// <inheritdoc />
    public partial class WorkModels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "work_model",
                schema: "personnel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "character varying(90)", maxLength: 90, nullable: false),
                    monday = table.Column<int>(type: "integer", nullable: false),
                    tuesday = table.Column<int>(type: "integer", nullable: false),
                    wednesday = table.Column<int>(type: "integer", nullable: false),
                    thursday = table.Column<int>(type: "integer", nullable: false),
                    friday = table.Column<int>(type: "integer", nullable: false),
                    saturday = table.Column<int>(type: "integer", nullable: false),
                    sunday = table.Column<int>(type: "integer", nullable: false),
                    credit_work = table.Column<bool>(type: "boolean", nullable: false),
                    credit_travel = table.Column<bool>(type: "boolean", nullable: false),
                    credit_break = table.Column<bool>(type: "boolean", nullable: false),
                    maximum_shift_minutes = table.Column<int>(type: "integer", nullable: false),
                    minimum_rest_minutes = table.Column<int>(type: "integer", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work_model", x => new { x.tenant_id, x.company_id, x.id, x.revision });
                    table.CheckConstraint("ck_work_model", "revision > 0 AND length(trim(name)) > 0\nAND monday BETWEEN 0 AND 1440 AND tuesday BETWEEN 0 AND 1440\nAND wednesday BETWEEN 0 AND 1440 AND thursday BETWEEN 0 AND 1440\nAND friday BETWEEN 0 AND 1440 AND saturday BETWEEN 0 AND 1440 AND sunday BETWEEN 0 AND 1440\nAND (credit_work OR credit_travel OR credit_break)\nAND maximum_shift_minutes > 0 AND minimum_rest_minutes > 0");
                });

            migrationBuilder.CreateTable(
                name: "work_assignment",
                schema: "personnel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    model_id = table.Column<Guid>(type: "uuid", nullable: false),
                    model_revision = table.Column<long>(type: "bigint", nullable: false),
                    from_day = table.Column<DateOnly>(type: "date", nullable: false),
                    until_exclusive = table.Column<DateOnly>(type: "date", nullable: true),
                    revoked = table.Column<bool>(type: "boolean", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work_assignment", x => new { x.tenant_id, x.company_id, x.employee_id, x.id, x.revision });
                    table.CheckConstraint("ck_work_assignment", "revision > 0 AND (revision > 1 OR NOT revoked)\nAND from_day >= DATE '2000-01-01' AND from_day < DATE '2200-01-01'\nAND (until_exclusive IS NULL OR (from_day < until_exclusive AND until_exclusive <= DATE '2200-01-01'))");
                    table.ForeignKey(
                        name: "fk_work_assignment_employee",
                        columns: x => new { x.tenant_id, x.company_id, x.employee_id },
                        principalSchema: "personnel",
                        principalTable: "employee",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_work_assignment_model",
                        columns: x => new { x.tenant_id, x.company_id, x.model_id, x.model_revision },
                        principalSchema: "personnel",
                        principalTable: "work_model",
                        principalColumns: new[] { "tenant_id", "company_id", "id", "revision" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_work_assignment_tenant_id_company_id_model_id_model_revision",
                schema: "personnel",
                table: "work_assignment",
                columns: new[] { "tenant_id", "company_id", "model_id", "model_revision" });

            migrationBuilder.Sql("""
                REVOKE ALL ON personnel.work_model, personnel.work_assignment FROM PUBLIC;
                GRANT SELECT (tenant_id, company_id, id, revision, name, monday, tuesday, wednesday,
                          thursday, friday, saturday, sunday, credit_work, credit_travel, credit_break,
                          maximum_shift_minutes, minimum_rest_minutes, actor_membership_id, occurred_at),
                      INSERT (tenant_id, company_id, id, revision, name, monday, tuesday, wednesday,
                          thursday, friday, saturday, sunday, credit_work, credit_travel, credit_break,
                          maximum_shift_minutes, minimum_rest_minutes, actor_id, actor_membership_id, occurred_at)
                    ON personnel.work_model TO craftos_host_runtime;
                GRANT SELECT (tenant_id, company_id, employee_id, id, revision, model_id, model_revision,
                          from_day, until_exclusive, revoked, actor_membership_id, occurred_at),
                      INSERT (tenant_id, company_id, employee_id, id, revision, model_id, model_revision,
                          from_day, until_exclusive, revoked, actor_id, actor_membership_id, occurred_at)
                    ON personnel.work_assignment TO craftos_host_runtime;

                ALTER TABLE personnel.work_assignment ENABLE ROW LEVEL SECURITY;
                ALTER TABLE personnel.work_assignment FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON personnel.work_assignment AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL);
                CREATE POLICY history ON personnel.work_assignment FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('personnel.workmodel.read', 'personnel.workmodel.edit'));
                CREATE POLICY own_rules ON personnel.work_assignment FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'personnel.workmodel.self');
                CREATE POLICY append_assignment ON personnel.work_assignment FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'personnel.workmodel.edit'
                       AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND actor_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid);

                ALTER TABLE personnel.work_model ENABLE ROW LEVEL SECURITY;
                ALTER TABLE personnel.work_model FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON personnel.work_model AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL);
                CREATE POLICY history ON personnel.work_model FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('personnel.workmodel.read', 'personnel.workmodel.edit'));
                CREATE POLICY own_rules ON personnel.work_model FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'personnel.workmodel.self'
                       AND EXISTS (SELECT FROM personnel.work_assignment a
                           WHERE a.tenant_id = work_model.tenant_id AND a.company_id = work_model.company_id
                             AND a.model_id = work_model.id AND a.model_revision = work_model.revision
                             AND a.employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                             AND NOT a.revoked AND NOT EXISTS (SELECT FROM personnel.work_assignment n
                                 WHERE n.tenant_id = a.tenant_id AND n.company_id = a.company_id
                                   AND n.employee_id = a.employee_id AND n.id = a.id AND n.revision > a.revision)));
                CREATE POLICY append_profile ON personnel.work_model FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'personnel.workmodel.edit'
                       AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND actor_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid);

                CREATE FUNCTION personnel.work_model_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 2 AND bool_and(
                        c.relowner = to_regrole('craftos_personnel_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid,
                            'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT bool_and(has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'INSERT')
                            AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'SELECT') = (a.attname <> 'actor_id'))
                            FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped)
                        AND (SELECT count(*) FILTER (WHERE NOT p.polpermissive AND p.polcmd = '*') = 1
                            AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'a') = 1
                            AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'r') = 2
                            AND count(*) = 4 FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'personnel'::regnamespace
                        AND c.relname IN ('work_model', 'work_assignment'));
                REVOKE ALL ON FUNCTION personnel.work_model_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION personnel.work_model_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION personnel.work_model_grants_ok();
                DROP POLICY own_rules ON personnel.work_model;
                """);
            migrationBuilder.DropTable(
                name: "work_assignment",
                schema: "personnel");

            migrationBuilder.DropTable(
                name: "work_model",
                schema: "personnel");
        }
    }
}

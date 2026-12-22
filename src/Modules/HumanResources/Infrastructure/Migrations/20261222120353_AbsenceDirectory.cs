using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.HumanResources.Migrations
{
    /// <inheritdoc />
    public partial class AbsenceDirectory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "absence_period",
                schema: "personnel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    start_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    end_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_absence_period", x => new { x.tenant_id, x.company_id, x.employee_id, x.id, x.revision });
                    table.CheckConstraint("ck_absence_period", "revision > 0 AND start_utc < end_utc AND (revision > 1 OR NOT revoked)");
                    table.ForeignKey(
                        name: "fk_absence_employee",
                        columns: x => new { x.tenant_id, x.company_id, x.employee_id },
                        principalSchema: "personnel",
                        principalTable: "employee",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "absence_detail",
                schema: "personnel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    all_day = table.Column<bool>(type: "boolean", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_absence_detail", x => new { x.tenant_id, x.company_id, x.employee_id, x.id, x.revision });
                    table.CheckConstraint("ck_absence_kind", "kind IN ('vacation', 'illness', 'school')");
                    table.ForeignKey(
                        name: "fk_absence_period",
                        columns: x => new { x.tenant_id, x.company_id, x.employee_id, x.id, x.revision },
                        principalSchema: "personnel",
                        principalTable: "absence_period",
                        principalColumns: new[] { "tenant_id", "company_id", "employee_id", "id", "revision" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql("""
                REVOKE ALL ON personnel.absence_period, personnel.absence_detail FROM PUBLIC;
                GRANT SELECT (tenant_id, company_id, employee_id, id, revision, start_utc, end_utc, revoked),
                      INSERT (tenant_id, company_id, employee_id, id, revision, start_utc, end_utc, revoked)
                    ON personnel.absence_period TO craftos_host_runtime;
                GRANT SELECT (tenant_id, company_id, employee_id, id, revision, kind, all_day, actor_membership_id, occurred_at),
                      INSERT (tenant_id, company_id, employee_id, id, revision, kind, all_day, actor_id, actor_membership_id, occurred_at)
                    ON personnel.absence_detail TO craftos_host_runtime;

                ALTER TABLE personnel.absence_period ENABLE ROW LEVEL SECURITY;
                ALTER TABLE personnel.absence_period FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON personnel.absence_period AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL);
                CREATE POLICY history ON personnel.absence_period FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('personnel.absence.read', 'personnel.absence.edit')
                       AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid);
                CREATE POLICY planning ON personnel.absence_period FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'personnel.availability'
                       AND employee_id = ANY (string_to_array(current_setting('craftos.available_people', true), ',')::uuid[]));
                CREATE POLICY append_period ON personnel.absence_period FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'personnel.absence.edit'
                       AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid);

                ALTER TABLE personnel.absence_detail ENABLE ROW LEVEL SECURITY;
                ALTER TABLE personnel.absence_detail FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON personnel.absence_detail AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL);
                CREATE POLICY history ON personnel.absence_detail FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('personnel.absence.read', 'personnel.absence.edit'));
                CREATE POLICY append_detail ON personnel.absence_detail FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'personnel.absence.edit'
                       AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND actor_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid);

                CREATE FUNCTION personnel.absence_grants_ok() RETURNS boolean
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
                            AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'r') =
                                CASE c.relname WHEN 'absence_period' THEN 2 ELSE 1 END
                            AND count(*) = CASE c.relname WHEN 'absence_period' THEN 4 ELSE 3 END
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'personnel'::regnamespace
                        AND c.relname IN ('absence_period', 'absence_detail'));
                REVOKE ALL ON FUNCTION personnel.absence_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION personnel.absence_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION personnel.absence_grants_ok();");
            migrationBuilder.DropTable(
                name: "absence_detail",
                schema: "personnel");

            migrationBuilder.DropTable(
                name: "absence_period",
                schema: "personnel");
        }
    }
}

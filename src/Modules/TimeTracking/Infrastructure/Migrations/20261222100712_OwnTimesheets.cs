using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.TimeTracking.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class OwnTimesheets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "request_id",
                schema: "time_tracking",
                table: "timesheet",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_timesheet_start",
                schema: "time_tracking",
                table: "timesheet",
                columns: new[] { "tenant_id", "company_id", "employee_id", "start_utc_ticks", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_timesheet_request",
                schema: "time_tracking",
                table: "timesheet",
                columns: new[] { "tenant_id", "company_id", "employee_id", "request_id" },
                unique: true,
                filter: "request_id IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_timesheet_request",
                schema: "time_tracking",
                table: "timesheet",
                sql: "request_id <> '00000000-0000-0000-0000-000000000000'");

            migrationBuilder.Sql("""
                REVOKE ALL ON time_tracking.timesheet, time_tracking.time_entry FROM PUBLIC;
                GRANT SELECT (tenant_id, company_id, employee_id, id, start_utc_ticks, end_utc_ticks, request_id),
                      INSERT (tenant_id, company_id, employee_id, id, start_utc_ticks, end_utc_ticks, request_id)
                    ON time_tracking.timesheet TO craftos_host_runtime;
                GRANT SELECT (tenant_id, company_id, employee_id, timesheet_id, position, kind, start_utc_ticks, end_utc_ticks),
                      INSERT (tenant_id, company_id, employee_id, timesheet_id, position, kind, start_utc_ticks, end_utc_ticks)
                    ON time_tracking.time_entry TO craftos_host_runtime;

                CREATE POLICY own_scope ON time_tracking.timesheet AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL);
                CREATE POLICY own_scope ON time_tracking.time_entry AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL);
                CREATE POLICY own_read ON time_tracking.timesheet FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('time_tracking.read', 'time_tracking.record'));
                CREATE POLICY own_read ON time_tracking.time_entry FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('time_tracking.read', 'time_tracking.record'));
                CREATE POLICY own_record ON time_tracking.timesheet FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'time_tracking.record' AND request_id IS NOT NULL);
                CREATE POLICY own_record ON time_tracking.time_entry FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'time_tracking.record');

                CREATE FUNCTION time_tracking.own_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 2 AND bool_and(
                        c.relowner = to_regrole('craftos_time_tracking_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid,
                            'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = CASE WHEN c.relname = 'timesheet' THEN 7 ELSE 8 END
                                AND bool_and(has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'SELECT')
                                         AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'INSERT'))
                             FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped)
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive AND p.polcmd = '*') = 1
                              AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'r') = 1
                              AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'a') = 1
                             FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'time_tracking'::regnamespace AND c.relname IN ('timesheet', 'time_entry'));
                REVOKE ALL ON FUNCTION time_tracking.own_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION time_tracking.own_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Die Anfragekennungen bereits gespeicherter Zeiten müssen erhalten bleiben.");
    }
}

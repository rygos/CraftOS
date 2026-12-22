using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.TimeTracking.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class OwnAllocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "allocation",
                schema: "time_tracking",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    timesheet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    start_utc_ticks = table.Column<long>(type: "bigint", nullable: false),
                    end_utc_ticks = table.Column<long>(type: "bigint", nullable: false),
                    billable = table.Column<bool>(type: "boolean", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_revision = table.Column<long>(type: "bigint", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    site_id = table.Column<Guid>(type: "uuid", nullable: false),
                    package_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recorded_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_allocation", x => new { x.tenant_id, x.company_id, x.employee_id, x.id });
                    table.CheckConstraint("ck_allocation_bounds", "0 <= start_utc_ticks AND start_utc_ticks < end_utc_ticks AND end_utc_ticks <= 3155378975999999999");
                    table.CheckConstraint("ck_allocation_ids", "'00000000-0000-0000-0000-000000000000'::uuid NOT IN (id, request_id, customer_id, project_id, order_id, site_id, package_id, task_id, actor_id, membership_id)");
                    table.CheckConstraint("ck_allocation_revision", "project_revision > 0");
                    table.ForeignKey(
                        name: "fk_allocation_timesheet",
                        columns: x => new { x.tenant_id, x.company_id, x.employee_id, x.timesheet_id },
                        principalSchema: "time_tracking",
                        principalTable: "timesheet",
                        principalColumns: new[] { "tenant_id", "company_id", "employee_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_allocation_start",
                schema: "time_tracking",
                table: "allocation",
                columns: new[] { "tenant_id", "company_id", "employee_id", "timesheet_id", "start_utc_ticks" });

            migrationBuilder.CreateIndex(
                name: "ux_allocation_request",
                schema: "time_tracking",
                table: "allocation",
                columns: new[] { "tenant_id", "company_id", "employee_id", "request_id" },
                unique: true);

            migrationBuilder.Sql("""
                REVOKE ALL ON time_tracking.allocation FROM PUBLIC;
                GRANT SELECT (tenant_id, company_id, employee_id, id, timesheet_id, request_id,
                              start_utc_ticks, end_utc_ticks, billable, customer_id, project_id,
                              project_revision, order_id, site_id, package_id, task_id),
                      INSERT (tenant_id, company_id, employee_id, id, timesheet_id, request_id,
                              start_utc_ticks, end_utc_ticks, billable, customer_id, project_id,
                              project_revision, order_id, site_id, package_id, task_id, actor_id, membership_id, recorded_at)
                    ON time_tracking.allocation TO craftos_host_runtime;
                ALTER TABLE time_tracking.allocation ENABLE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.allocation FORCE ROW LEVEL SECURITY;
                CREATE POLICY own_scope ON time_tracking.allocation AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL);
                CREATE POLICY own_allocations ON time_tracking.allocation FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'time_tracking.allocate'
                        OR (current_setting('craftos.operation', true) = 'time_tracking.allocations'
                            AND timesheet_id = nullif(current_setting('craftos.timesheet_id', true), '')::uuid));
                CREATE POLICY own_allocate ON time_tracking.allocation FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'time_tracking.allocate'
                        AND timesheet_id = nullif(current_setting('craftos.timesheet_id', true), '')::uuid
                        AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                        AND membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid);
                CREATE FUNCTION time_tracking.allocation_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT c.relowner = to_regrole('craftos_time_tracking_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid,
                            'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 19 AND bool_and(
                               has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'INSERT')
                               AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'SELECT') =
                                   (a.attname NOT IN ('actor_id','membership_id','recorded_at')))
                             FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped)
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive AND p.polcmd = '*') = 1
                              AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'r') = 1
                              AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'a') = 1
                             FROM pg_policy p WHERE p.polrelid = c.oid)
                    FROM pg_class c WHERE c.oid = 'time_tracking.allocation'::regclass);
                REVOKE ALL ON FUNCTION time_tracking.allocation_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION time_tracking.allocation_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Gespeicherte Auftragszeiten müssen erhalten bleiben.");
    }
}

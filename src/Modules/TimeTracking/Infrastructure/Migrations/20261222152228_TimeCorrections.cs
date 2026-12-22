using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.TimeTracking.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TimeCorrections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "correction",
                schema: "time_tracking",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    timesheet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false),
                    base_version = table.Column<long>(type: "bigint", nullable: false),
                    work_start_utc_ticks = table.Column<long>(type: "bigint", nullable: false),
                    previous_end_utc_ticks = table.Column<long>(type: "bigint", nullable: false),
                    proposed_end_utc_ticks = table.Column<long>(type: "bigint", nullable: false),
                    shift_end_utc_ticks = table.Column<long>(type: "bigint", nullable: false),
                    reason = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_correction", x => new { x.tenant_id, x.company_id, x.id });
                    table.CheckConstraint("ck_correction_bounds", "0 <= work_start_utc_ticks AND work_start_utc_ticks < previous_end_utc_ticks AND previous_end_utc_ticks <= 3155378975999999999 AND previous_end_utc_ticks <> proposed_end_utc_ticks AND work_start_utc_ticks < proposed_end_utc_ticks AND proposed_end_utc_ticks <= shift_end_utc_ticks AND shift_end_utc_ticks <= 3155378975999999999");
                    table.CheckConstraint("ck_correction_ids", "'00000000-0000-0000-0000-000000000000'::uuid NOT IN (id, branch_id, actor_id, membership_id, request_id)");
                    table.CheckConstraint("ck_correction_reason", "length(btrim(reason)) > 0 AND reason !~ '[[:cntrl:]]'");
                    table.CheckConstraint("ck_correction_version", "sequence > base_version AND base_version >= 0");
                    table.ForeignKey(
                        name: "fk_correction_timesheet",
                        columns: x => new { x.tenant_id, x.company_id, x.employee_id, x.timesheet_id },
                        principalSchema: "time_tracking",
                        principalTable: "timesheet",
                        principalColumns: new[] { "tenant_id", "company_id", "employee_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "correction_conflict",
                schema: "time_tracking",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    correction_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_correction_conflict", x => new { x.tenant_id, x.company_id, x.correction_id });
                    table.ForeignKey(
                        name: "fk_conflict_correction",
                        columns: x => new { x.tenant_id, x.company_id, x.correction_id },
                        principalSchema: "time_tracking",
                        principalTable: "correction",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "correction_decision",
                schema: "time_tracking",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    correction_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    timesheet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    base_version = table.Column<long>(type: "bigint", nullable: false),
                    reviewer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decided_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    approved = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_correction_decision", x => new { x.tenant_id, x.company_id, x.correction_id });
                    table.CheckConstraint("ck_decision_ids", "'00000000-0000-0000-0000-000000000000'::uuid NOT IN (reviewer_id, actor_id, membership_id, request_id)");
                    table.CheckConstraint("ck_decision_reviewer", "reviewer_id <> employee_id AND base_version >= 0");
                    table.ForeignKey(
                        name: "fk_decision_correction",
                        columns: x => new { x.tenant_id, x.company_id, x.correction_id },
                        principalSchema: "time_tracking",
                        principalTable: "correction",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_correction_branch",
                schema: "time_tracking",
                table: "correction",
                columns: new[] { "tenant_id", "company_id", "branch_id", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_correction_request",
                schema: "time_tracking",
                table: "correction",
                columns: new[] { "tenant_id", "company_id", "employee_id", "request_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_correction_sequence",
                schema: "time_tracking",
                table: "correction",
                columns: new[] { "tenant_id", "company_id", "employee_id", "timesheet_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_decision_approved_version",
                schema: "time_tracking",
                table: "correction_decision",
                columns: new[] { "tenant_id", "company_id", "employee_id", "timesheet_id", "base_version" },
                unique: true,
                filter: "approved");

            migrationBuilder.CreateIndex(
                name: "ux_decision_request",
                schema: "time_tracking",
                table: "correction_decision",
                columns: new[] { "tenant_id", "company_id", "actor_id", "request_id" },
                unique: true);

            migrationBuilder.Sql("""
                REVOKE ALL ON time_tracking.correction, time_tracking.correction_decision FROM PUBLIC;
                GRANT SELECT (tenant_id, company_id, employee_id, timesheet_id, id, branch_id, actor_id, membership_id,
                              request_id, requested_at, sequence, base_version, work_start_utc_ticks, previous_end_utc_ticks,
                              proposed_end_utc_ticks, shift_end_utc_ticks, reason),
                      INSERT (tenant_id, company_id, employee_id, timesheet_id, id, branch_id, actor_id, membership_id,
                              request_id, requested_at, sequence, base_version, work_start_utc_ticks, previous_end_utc_ticks,
                              proposed_end_utc_ticks, shift_end_utc_ticks, reason)
                    ON time_tracking.correction TO craftos_host_runtime;
                GRANT SELECT (tenant_id, company_id, employee_id, timesheet_id, correction_id, branch_id, base_version,
                              reviewer_id, actor_id, membership_id, request_id, decided_at, approved),
                      INSERT (tenant_id, company_id, employee_id, timesheet_id, correction_id, branch_id, base_version,
                              reviewer_id, actor_id, membership_id, request_id, decided_at, approved)
                    ON time_tracking.correction_decision TO craftos_host_runtime;
                REVOKE ALL ON time_tracking.correction_conflict FROM PUBLIC;
                GRANT SELECT (tenant_id, company_id, correction_id), INSERT (tenant_id, company_id, correction_id)
                    ON time_tracking.correction_conflict TO craftos_host_runtime;
                ALTER TABLE time_tracking.correction_conflict ENABLE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.correction_conflict FORCE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.correction ENABLE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.correction FORCE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.correction_decision ENABLE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.correction_decision FORCE ROW LEVEL SECURITY;

                CREATE POLICY correction_scope ON time_tracking.correction AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL);
                CREATE POLICY correction_scope ON time_tracking.correction_decision AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL);

                CREATE POLICY correction_read ON time_tracking.correction FOR SELECT TO craftos_host_runtime
                    USING ((current_setting('craftos.operation', true) IN ('time_tracking.read', 'time_tracking.record', 'time_tracking.invalidate')
                            AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid)
                        OR (branch_id = nullif(current_setting('craftos.branch_id', true), '')::uuid
                            AND employee_id <> nullif(current_setting('craftos.employee_id', true), '')::uuid
                            AND actor_id <> nullif(current_setting('craftos.actor_id', true), '')::uuid
                            AND membership_id <> nullif(current_setting('craftos.membership_id', true), '')::uuid
                            AND (current_setting('craftos.operation', true) = 'time_tracking.review'
                              OR (current_setting('craftos.operation', true) = 'time_tracking.decide'
                                  AND id = nullif(current_setting('craftos.correction_id', true), '')::uuid
                                  AND timesheet_id = nullif(current_setting('craftos.timesheet_id', true), '')::uuid))));
                CREATE POLICY correction_request ON time_tracking.correction FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'time_tracking.correct'
                        AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                        AND timesheet_id = nullif(current_setting('craftos.timesheet_id', true), '')::uuid
                        AND branch_id = nullif(current_setting('craftos.branch_id', true), '')::uuid
                        AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                        AND membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid);
                CREATE POLICY decision_read ON time_tracking.correction_decision FOR SELECT TO craftos_host_runtime
                    USING ((current_setting('craftos.operation', true) IN ('time_tracking.read', 'time_tracking.record', 'time_tracking.invalidate')
                            AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid)
                        OR (current_setting('craftos.operation', true) = 'time_tracking.review'
                            AND branch_id = nullif(current_setting('craftos.branch_id', true), '')::uuid
                            AND employee_id <> nullif(current_setting('craftos.employee_id', true), '')::uuid)
                        OR (current_setting('craftos.operation', true) = 'time_tracking.decide'
                            AND EXISTS (SELECT 1 FROM time_tracking.correction c
                                        WHERE c.employee_id = correction_decision.employee_id
                                          AND c.timesheet_id = correction_decision.timesheet_id)));
                CREATE POLICY decision_record ON time_tracking.correction_decision FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'time_tracking.decide'
                        AND reviewer_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                        AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                        AND membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                        AND EXISTS (SELECT 1 FROM time_tracking.correction c
                                    WHERE c.id = correction_decision.correction_id
                                      AND c.employee_id = correction_decision.employee_id
                                      AND c.timesheet_id = correction_decision.timesheet_id
                                      AND c.branch_id = correction_decision.branch_id
                                      AND c.base_version = correction_decision.base_version));

                -- Only the owner of the affected time can invalidate a proposal while recording
                -- or allocating. Reviewing exposes no original sheets, project rows or other grants.
                CREATE POLICY conflict_scope ON time_tracking.correction_conflict AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND EXISTS (SELECT 1 FROM time_tracking.correction c WHERE c.id = correction_conflict.correction_id));
                CREATE POLICY conflict_read ON time_tracking.correction_conflict FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('time_tracking.invalidate', 'time_tracking.decide'));
                CREATE POLICY conflict_record ON time_tracking.correction_conflict FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'time_tracking.invalidate');

                CREATE FUNCTION time_tracking.correction_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 3 AND bool_and(
                        c.relowner = to_regrole('craftos_time_tracking_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid,
                            'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = CASE c.relname WHEN 'correction' THEN 17 WHEN 'correction_decision' THEN 13 ELSE 3 END
                                AND bool_and(has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'SELECT')
                                         AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'INSERT'))
                             FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped)
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive AND p.polcmd = '*') = 1
                              AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'r') = 1
                              AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'a') = 1
                             FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'time_tracking'::regnamespace
                        AND c.relname IN ('correction', 'correction_decision', 'correction_conflict'));
                REVOKE ALL ON FUNCTION time_tracking.correction_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION time_tracking.correction_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Anträge und Entscheidungen zu Arbeitszeiten müssen erhalten bleiben.");
    }
}

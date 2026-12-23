using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.TimeTracking.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class WarningAcknowledgements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "warning_acknowledgement",
                schema: "time_tracking",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    basis_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    timesheet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    basis = table.Column<string>(type: "jsonb", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    subject_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    subject_membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reviewer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    report_day = table.Column<DateOnly>(type: "date", nullable: false),
                    acknowledged_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_warning_ack", x => new { x.tenant_id, x.company_id, x.employee_id, x.basis_key });
                    table.CheckConstraint("ck_warning_basis", "basis_key ~ '^[A-F0-9]{64}$' AND jsonb_typeof(basis) = 'object' AND basis ?& ARRAY['Format','Kind','StartTicks','EndTicks','ActualTicks','LimitTicks','Current','Models']");
                    table.CheckConstraint("ck_warning_ids", "'00000000-0000-0000-0000-000000000000'::uuid NOT IN (branch_id, subject_user_id, subject_membership_id, reviewer_id, actor_id, membership_id, request_id)");
                    table.CheckConstraint("ck_warning_peer", "employee_id <> reviewer_id AND subject_user_id <> actor_id AND subject_membership_id <> membership_id");
                    table.ForeignKey(
                        name: "fk_warning_sheet",
                        columns: x => new { x.tenant_id, x.company_id, x.employee_id, x.timesheet_id },
                        principalSchema: "time_tracking",
                        principalTable: "timesheet",
                        principalColumns: new[] { "tenant_id", "company_id", "employee_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_warning_acknowledgement_tenant_id_company_id_employee_id_ti~",
                schema: "time_tracking",
                table: "warning_acknowledgement",
                columns: new[] { "tenant_id", "company_id", "employee_id", "timesheet_id" });

            migrationBuilder.CreateIndex(
                name: "ux_warning_request",
                schema: "time_tracking",
                table: "warning_acknowledgement",
                columns: new[] { "tenant_id", "company_id", "actor_id", "request_id" },
                unique: true);

            migrationBuilder.Sql("""
                -- The actor and membership always remain those of the real caller. Only the
                -- individually verified second employee is selected as the subject of this read.
                CREATE FUNCTION time_tracking.warning_pair(subject uuid) RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN subject = nullif(current_setting('craftos.employee_id', true), '')::uuid
                   AND subject <> nullif(current_setting('craftos.reviewer_id', true), '')::uuid
                   AND nullif(current_setting('craftos.branch_id', true), '')::uuid IS NOT NULL
                   AND nullif(current_setting('craftos.actor_id', true), '')::uuid
                       <> nullif(current_setting('craftos.subject_user_id', true), '')::uuid
                   AND nullif(current_setting('craftos.membership_id', true), '')::uuid
                       <> nullif(current_setting('craftos.subject_membership_id', true), '')::uuid;
                REVOKE ALL ON FUNCTION time_tracking.warning_pair(uuid) FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION time_tracking.warning_pair(uuid) TO craftos_host_runtime;

                -- Preserve existing scopes and operations. The additional read covers only
                -- one subject's effective shift and its approved corrections, including a
                -- possible predecessor. No project allocation or monthly access is required.
                ALTER POLICY own_read ON time_tracking.timesheet
                    USING (current_setting('craftos.operation', true) IN ('time_tracking.read', 'time_tracking.record')
                        OR (current_setting('craftos.operation', true) = 'time_tracking.warning_evaluate'
                            AND time_tracking.warning_pair(employee_id)));
                ALTER POLICY own_read ON time_tracking.time_entry
                    USING (current_setting('craftos.operation', true) IN ('time_tracking.read', 'time_tracking.record')
                        OR (current_setting('craftos.operation', true) = 'time_tracking.warning_evaluate'
                            AND time_tracking.warning_pair(employee_id)));
                ALTER POLICY correction_read ON time_tracking.correction
                    USING ((current_setting('craftos.operation', true) = 'time_tracking.warning_evaluate'
                            AND time_tracking.warning_pair(employee_id))
                        OR (current_setting('craftos.operation', true) IN ('time_tracking.read', 'time_tracking.record', 'time_tracking.invalidate')
                            AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid)
                        OR (branch_id = nullif(current_setting('craftos.branch_id', true), '')::uuid
                            AND employee_id <> nullif(current_setting('craftos.employee_id', true), '')::uuid
                            AND actor_id <> nullif(current_setting('craftos.actor_id', true), '')::uuid
                            AND membership_id <> nullif(current_setting('craftos.membership_id', true), '')::uuid
                            AND (current_setting('craftos.operation', true) = 'time_tracking.review'
                              OR (current_setting('craftos.operation', true) = 'time_tracking.decide'
                                  AND id = nullif(current_setting('craftos.correction_id', true), '')::uuid
                                  AND timesheet_id = nullif(current_setting('craftos.timesheet_id', true), '')::uuid))));
                ALTER POLICY decision_read ON time_tracking.correction_decision
                    USING ((current_setting('craftos.operation', true) = 'time_tracking.warning_evaluate'
                            AND approved AND time_tracking.warning_pair(employee_id))
                        OR (current_setting('craftos.operation', true) IN ('time_tracking.read', 'time_tracking.record', 'time_tracking.invalidate')
                            AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid)
                        OR (current_setting('craftos.operation', true) = 'time_tracking.review'
                            AND branch_id = nullif(current_setting('craftos.branch_id', true), '')::uuid
                            AND employee_id <> nullif(current_setting('craftos.employee_id', true), '')::uuid)
                        OR (current_setting('craftos.operation', true) = 'time_tracking.decide'
                            AND EXISTS (SELECT 1 FROM time_tracking.correction c
                                        WHERE c.employee_id = correction_decision.employee_id
                                          AND c.timesheet_id = correction_decision.timesheet_id)));

                REVOKE ALL ON time_tracking.warning_acknowledgement FROM PUBLIC;
                GRANT SELECT (tenant_id, company_id, employee_id, basis_key),
                      INSERT (tenant_id, company_id, employee_id, basis_key, timesheet_id, basis, branch_id,
                              subject_user_id, subject_membership_id, reviewer_id, actor_id, membership_id,
                              request_id, report_day, acknowledged_at)
                    ON time_tracking.warning_acknowledgement TO craftos_host_runtime;
                ALTER TABLE time_tracking.warning_acknowledgement ENABLE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.warning_acknowledgement FORCE ROW LEVEL SECURITY;

                -- This restrictive predicate applies to both SELECT and INSERT. A replay
                -- must match all original bindings as well as the submitted report and nonce.
                CREATE POLICY warning_scope ON time_tracking.warning_acknowledgement AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND (current_setting('craftos.operation', true) <> 'time_tracking.warning_acknowledge'
                           OR (branch_id = nullif(current_setting('craftos.branch_id', true), '')::uuid
                           AND reviewer_id = nullif(current_setting('craftos.reviewer_id', true), '')::uuid
                           AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                           AND membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                           AND subject_user_id = nullif(current_setting('craftos.subject_user_id', true), '')::uuid
                           AND subject_membership_id = nullif(current_setting('craftos.subject_membership_id', true), '')::uuid
                           AND timesheet_id = nullif(current_setting('craftos.timesheet_id', true), '')::uuid
                           AND basis_key = nullif(current_setting('craftos.warning_basis', true), '')
                           AND report_day = nullif(current_setting('craftos.warning_day', true), '')::date
                           AND request_id = nullif(current_setting('craftos.warning_request', true), '')::uuid)));
                CREATE POLICY warning_read ON time_tracking.warning_acknowledgement FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'time_tracking.read'
                       OR (current_setting('craftos.operation', true) IN
                            ('time_tracking.warning_evaluate', 'time_tracking.warning_acknowledge')
                           AND time_tracking.warning_pair(employee_id)));
                CREATE POLICY warning_append ON time_tracking.warning_acknowledgement FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'time_tracking.warning_acknowledge'
                        AND time_tracking.warning_pair(employee_id));

                CREATE FUNCTION time_tracking.warning_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT c.relowner = to_regrole('craftos_time_tracking_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid,
                            'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 15 AND bool_and(
                            has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'INSERT')
                            AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'SELECT')
                                = (a.attname IN ('tenant_id','company_id','employee_id','basis_key')))
                            FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped)
                        AND (SELECT count(*) = 3
                            AND count(*) FILTER (WHERE NOT p.polpermissive AND p.polcmd = '*') = 1
                            AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'r') = 1
                            AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'a') = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid)
                    FROM pg_class c WHERE c.oid = 'time_tracking.warning_acknowledgement'::regclass);
                REVOKE ALL ON FUNCTION time_tracking.warning_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION time_tracking.warning_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Bestätigungen und ihre Berechnungsgrundlagen müssen erhalten bleiben.");
    }
}

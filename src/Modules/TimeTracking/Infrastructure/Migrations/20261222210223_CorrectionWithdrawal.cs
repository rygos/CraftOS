using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.TimeTracking.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CorrectionWithdrawal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "correction_withdrawal",
                schema: "time_tracking",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    correction_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    withdrawn_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_correction_withdrawal", x => new { x.tenant_id, x.company_id, x.correction_id });
                    table.CheckConstraint("ck_correction_withdrawal_ids", "'00000000-0000-0000-0000-000000000000'::uuid NOT IN (actor_id, request_id)");
                    table.ForeignKey(
                        name: "fk_withdrawal_correction",
                        columns: x => new { x.tenant_id, x.company_id, x.correction_id },
                        principalSchema: "time_tracking",
                        principalTable: "correction",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_correction_withdrawal_request",
                schema: "time_tracking",
                table: "correction_withdrawal",
                columns: new[] { "tenant_id", "company_id", "actor_id", "request_id" },
                unique: true);

            migrationBuilder.Sql("""
                REVOKE ALL ON time_tracking.correction_withdrawal FROM PUBLIC;
                GRANT SELECT (tenant_id, company_id, correction_id, request_id, withdrawn_at),
                      INSERT (tenant_id, company_id, correction_id, actor_id, request_id, withdrawn_at)
                    ON time_tracking.correction_withdrawal TO craftos_host_runtime;
                ALTER TABLE time_tracking.correction_withdrawal ENABLE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.correction_withdrawal FORCE ROW LEVEL SECURITY;

                -- Only an already visible correction can expose its withdrawal.
                CREATE POLICY withdrawal_scope ON time_tracking.correction_withdrawal AS RESTRICTIVE TO craftos_host_runtime
                    USING (EXISTS (SELECT 1 FROM time_tracking.correction c
                        WHERE c.tenant_id = correction_withdrawal.tenant_id AND c.company_id = correction_withdrawal.company_id
                          AND c.id = correction_withdrawal.correction_id));
                CREATE POLICY withdrawal_read ON time_tracking.correction_withdrawal FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('time_tracking.read', 'time_tracking.record',
                           'time_tracking.invalidate', 'time_tracking.review', 'time_tracking.decide'));

                -- The original actor, membership and employee may close their own open
                -- request even when the branch has changed. This creates no decision.
                CREATE POLICY withdrawal_own ON time_tracking.correction_withdrawal FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'time_tracking.record'
                        AND correction_id = nullif(current_setting('craftos.correction_id', true), '')::uuid
                        AND request_id = nullif(current_setting('craftos.correction_withdrawal_id', true), '')::uuid
                        AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                        AND EXISTS (SELECT 1 FROM time_tracking.correction c
                            WHERE c.tenant_id = correction_withdrawal.tenant_id AND c.company_id = correction_withdrawal.company_id
                              AND c.id = correction_withdrawal.correction_id AND c.actor_id = correction_withdrawal.actor_id
                              AND c.employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                              AND c.membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                              AND c.timesheet_id = nullif(current_setting('craftos.timesheet_id', true), '')::uuid)
                        AND NOT EXISTS (SELECT 1 FROM time_tracking.correction_decision d
                            WHERE d.tenant_id = correction_withdrawal.tenant_id AND d.company_id = correction_withdrawal.company_id
                              AND d.correction_id = correction_withdrawal.correction_id));

                -- Preserve the existing reviewer checks and exclude withdrawn requests.
                ALTER POLICY decision_record ON time_tracking.correction_decision
                    WITH CHECK (current_setting('craftos.operation', true) = 'time_tracking.decide'
                        AND reviewer_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                        AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                        AND membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                        AND EXISTS (SELECT 1 FROM time_tracking.correction c
                                    WHERE c.id = correction_decision.correction_id
                                      AND c.employee_id = correction_decision.employee_id
                                      AND c.timesheet_id = correction_decision.timesheet_id
                                      AND c.branch_id = correction_decision.branch_id
                                      AND c.base_version = correction_decision.base_version)
                        AND NOT EXISTS (SELECT 1 FROM time_tracking.correction_withdrawal w
                            WHERE w.tenant_id = correction_decision.tenant_id AND w.company_id = correction_decision.company_id
                              AND w.correction_id = correction_decision.correction_id));

                CREATE FUNCTION time_tracking.correction_withdrawal_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT c.relowner = to_regrole('craftos_time_tracking_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid,
                            'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 6 AND bool_and(
                            has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'INSERT')
                            AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'SELECT') = (a.attname <> 'actor_id'))
                            FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped)
                        AND (SELECT count(*) = 3
                            AND count(*) FILTER (WHERE NOT p.polpermissive AND p.polcmd = '*') = 1
                            AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'r') = 1
                            AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'a') = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid)
                    FROM pg_class c WHERE c.oid = 'time_tracking.correction_withdrawal'::regclass);
                REVOKE ALL ON FUNCTION time_tracking.correction_withdrawal_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION time_tracking.correction_withdrawal_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Zurückgenommene Zeitkorrekturen müssen nachvollziehbar bleiben.");
    }
}

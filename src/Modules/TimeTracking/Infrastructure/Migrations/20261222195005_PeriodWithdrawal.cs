using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.TimeTracking.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PeriodWithdrawal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "period_withdrawal",
                schema: "time_tracking",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    withdrawn_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_period_withdrawal", x => new { x.tenant_id, x.company_id, x.period_id });
                    table.CheckConstraint("ck_period_withdrawal_ids", "'00000000-0000-0000-0000-000000000000'::uuid NOT IN (actor_id, request_id)");
                    table.ForeignKey(
                        name: "fk_period_withdrawal",
                        columns: x => new { x.tenant_id, x.company_id, x.period_id },
                        principalSchema: "time_tracking",
                        principalTable: "period_submission",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_period_withdrawal_request",
                schema: "time_tracking",
                table: "period_withdrawal",
                columns: new[] { "tenant_id", "company_id", "actor_id", "request_id" },
                unique: true);

            migrationBuilder.Sql("""
                REVOKE ALL ON time_tracking.period_withdrawal FROM PUBLIC;
                GRANT SELECT (tenant_id, company_id, period_id, request_id, withdrawn_at),
                      INSERT (tenant_id, company_id, period_id, actor_id, request_id, withdrawn_at)
                    ON time_tracking.period_withdrawal TO craftos_host_runtime;
                ALTER TABLE time_tracking.period_withdrawal ENABLE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.period_withdrawal FORCE ROW LEVEL SECURITY;

                CREATE POLICY period_scope ON time_tracking.period_withdrawal AS RESTRICTIVE TO craftos_host_runtime
                    USING (EXISTS (SELECT 1 FROM time_tracking.period_submission p
                        WHERE p.tenant_id = period_withdrawal.tenant_id AND p.company_id = period_withdrawal.company_id
                          AND p.id = period_withdrawal.period_id));
                CREATE POLICY withdrawal_read ON time_tracking.period_withdrawal FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('time_tracking.period_self',
                           'time_tracking.period_invalidate', 'time_tracking.period_review', 'time_tracking.period_decide'));

                -- Only the original applicant may close an own request. A new active
                -- branch is valid for withdrawal, never for deciding the old request.
                CREATE POLICY withdrawal_own ON time_tracking.period_withdrawal FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'time_tracking.period_self'
                        AND period_id = nullif(current_setting('craftos.period_id', true), '')::uuid
                        AND request_id = nullif(current_setting('craftos.withdrawal_id', true), '')::uuid
                        AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                        AND EXISTS (SELECT 1 FROM time_tracking.period_submission p
                            WHERE p.tenant_id = period_withdrawal.tenant_id AND p.company_id = period_withdrawal.company_id
                              AND p.id = period_withdrawal.period_id AND p.actor_id = period_withdrawal.actor_id
                              AND p.employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                              AND p.membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid)
                        AND NOT EXISTS (SELECT 1 FROM time_tracking.period_decision d
                            WHERE d.tenant_id = period_withdrawal.tenant_id AND d.company_id = period_withdrawal.company_id
                              AND d.period_id = period_withdrawal.period_id));

                -- Keep the existing decision conditions and also exclude a withdrawal.
                ALTER POLICY period_decide ON time_tracking.period_decision
                    WITH CHECK (current_setting('craftos.operation', true) = 'time_tracking.period_decide'
                        AND reviewer_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                        AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                        AND membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                        AND (NOT approved OR NOT EXISTS (SELECT 1 FROM time_tracking.period_conflict f
                                WHERE f.period_id = period_decision.period_id))
                        AND NOT EXISTS (SELECT 1 FROM time_tracking.period_withdrawal w
                            WHERE w.tenant_id = period_decision.tenant_id AND w.company_id = period_decision.company_id
                              AND w.period_id = period_decision.period_id));

                CREATE FUNCTION time_tracking.withdrawal_grants_ok() RETURNS boolean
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
                    FROM pg_class c WHERE c.oid = 'time_tracking.period_withdrawal'::regclass);
                REVOKE ALL ON FUNCTION time_tracking.withdrawal_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION time_tracking.withdrawal_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Zurückgenommene Monatsanträge müssen nachvollziehbar bleiben.");
    }
}

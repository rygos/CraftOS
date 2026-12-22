using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.TimeTracking.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MonthlyPeriods : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "period_submission",
                schema: "time_tracking",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    submitted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    month = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    start_utc_ticks = table.Column<long>(type: "bigint", nullable: false),
                    end_utc_ticks = table.Column<long>(type: "bigint", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    previous_id = table.Column<Guid>(type: "uuid", nullable: true),
                    preview = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    report = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_period_submission", x => new { x.tenant_id, x.company_id, x.id });
                    table.CheckConstraint("ck_period_bounds", "0 <= start_utc_ticks AND start_utc_ticks < end_utc_ticks AND end_utc_ticks <= 3155378975999999999");
                    table.CheckConstraint("ck_period_ids", "'00000000-0000-0000-0000-000000000000'::uuid NOT IN (tenant_id, company_id, employee_id, id, branch_id, actor_id, membership_id, request_id)");
                    table.CheckConstraint("ck_period_month", "month ~ '^[0-9]{4}-(0[1-9]|1[0-2])$'");
                    table.CheckConstraint("ck_period_version", "version > 0 AND (previous_id IS NULL OR previous_id <> id)");
                    table.ForeignKey(
                        name: "fk_period_previous",
                        columns: x => new { x.tenant_id, x.company_id, x.previous_id },
                        principalSchema: "time_tracking",
                        principalTable: "period_submission",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "period_conflict",
                schema: "time_tracking",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_period_conflict", x => new { x.tenant_id, x.company_id, x.period_id });
                    table.ForeignKey(
                        name: "fk_period_conflict",
                        columns: x => new { x.tenant_id, x.company_id, x.period_id },
                        principalSchema: "time_tracking",
                        principalTable: "period_submission",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "period_decision",
                schema: "time_tracking",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reviewer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decided_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    approved = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_period_decision", x => new { x.tenant_id, x.company_id, x.period_id });
                    table.CheckConstraint("ck_period_decision_ids", "'00000000-0000-0000-0000-000000000000'::uuid NOT IN (reviewer_id, actor_id, membership_id, request_id)");
                    table.ForeignKey(
                        name: "fk_period_decision",
                        columns: x => new { x.tenant_id, x.company_id, x.period_id },
                        principalSchema: "time_tracking",
                        principalTable: "period_submission",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "period_source",
                schema: "time_tracking",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sources = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_period_source", x => new { x.tenant_id, x.company_id, x.period_id });
                    table.ForeignKey(
                        name: "fk_period_source",
                        columns: x => new { x.tenant_id, x.company_id, x.period_id },
                        principalSchema: "time_tracking",
                        principalTable: "period_submission",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_period_decision_request",
                schema: "time_tracking",
                table: "period_decision",
                columns: new[] { "tenant_id", "company_id", "actor_id", "request_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_period_branch",
                schema: "time_tracking",
                table: "period_submission",
                columns: new[] { "tenant_id", "company_id", "branch_id", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_period_submission_tenant_id_company_id_previous_id",
                schema: "time_tracking",
                table: "period_submission",
                columns: new[] { "tenant_id", "company_id", "previous_id" });

            migrationBuilder.CreateIndex(
                name: "ux_period_request",
                schema: "time_tracking",
                table: "period_submission",
                columns: new[] { "tenant_id", "company_id", "actor_id", "request_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_period_version",
                schema: "time_tracking",
                table: "period_submission",
                columns: new[] { "tenant_id", "company_id", "employee_id", "month", "version" },
                unique: true);

            migrationBuilder.Sql("""
                REVOKE ALL ON time_tracking.period_submission, time_tracking.period_source,
                    time_tracking.period_decision, time_tracking.period_conflict FROM PUBLIC;
                GRANT SELECT (tenant_id, company_id, employee_id, id, branch_id, actor_id, membership_id, request_id,
                              submitted_at, month, start_utc_ticks, end_utc_ticks, version, previous_id, preview, source_key, report),
                      INSERT (tenant_id, company_id, employee_id, id, branch_id, actor_id, membership_id, request_id,
                              submitted_at, month, start_utc_ticks, end_utc_ticks, version, previous_id, preview, source_key, report)
                    ON time_tracking.period_submission TO craftos_host_runtime;
                GRANT INSERT (tenant_id, company_id, period_id, sources)
                    ON time_tracking.period_source TO craftos_host_runtime;
                GRANT SELECT (tenant_id, company_id, period_id, reviewer_id, actor_id, membership_id, request_id, decided_at, approved),
                      INSERT (tenant_id, company_id, period_id, reviewer_id, actor_id, membership_id, request_id, decided_at, approved)
                    ON time_tracking.period_decision TO craftos_host_runtime;
                GRANT SELECT (tenant_id, company_id, period_id), INSERT (tenant_id, company_id, period_id)
                    ON time_tracking.period_conflict TO craftos_host_runtime;

                ALTER TABLE time_tracking.period_submission ENABLE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.period_submission FORCE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.period_source ENABLE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.period_source FORCE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.period_decision ENABLE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.period_decision FORCE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.period_conflict ENABLE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.period_conflict FORCE ROW LEVEL SECURITY;

                CREATE POLICY period_scope ON time_tracking.period_submission AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL);
                CREATE POLICY period_read ON time_tracking.period_submission FOR SELECT TO craftos_host_runtime
                    USING ((current_setting('craftos.operation', true) IN
                                ('time_tracking.period_self', 'time_tracking.period_invalidate', 'time_tracking.period_submit')
                            AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid)
                        OR (branch_id = nullif(current_setting('craftos.branch_id', true), '')::uuid
                            AND employee_id <> nullif(current_setting('craftos.employee_id', true), '')::uuid
                            AND actor_id <> nullif(current_setting('craftos.actor_id', true), '')::uuid
                            AND membership_id <> nullif(current_setting('craftos.membership_id', true), '')::uuid
                            AND (current_setting('craftos.operation', true) = 'time_tracking.period_review'
                              OR (current_setting('craftos.operation', true) = 'time_tracking.period_decide'
                                  AND id = nullif(current_setting('craftos.period_id', true), '')::uuid))));
                CREATE POLICY period_submit ON time_tracking.period_submission FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'time_tracking.period_submit'
                        AND id = nullif(current_setting('craftos.period_id', true), '')::uuid
                        AND branch_id = nullif(current_setting('craftos.branch_id', true), '')::uuid
                        AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                        AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                        AND membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid);

                -- Child rows inherit the exact scope of their submission, including the
                -- applicant/reviewer separation. Source references are insert-only.
                CREATE POLICY period_scope ON time_tracking.period_source AS RESTRICTIVE TO craftos_host_runtime
                    USING (EXISTS (SELECT 1 FROM time_tracking.period_submission p
                                    WHERE p.tenant_id = period_source.tenant_id AND p.company_id = period_source.company_id
                                      AND p.id = period_source.period_id
                                      AND p.actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                                      AND p.membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid));
                CREATE POLICY period_source_insert ON time_tracking.period_source FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'time_tracking.period_submit'
                        AND period_id = nullif(current_setting('craftos.period_id', true), '')::uuid);

                CREATE POLICY period_scope ON time_tracking.period_conflict AS RESTRICTIVE TO craftos_host_runtime
                    USING (EXISTS (SELECT 1 FROM time_tracking.period_submission p
                                    WHERE p.tenant_id = period_conflict.tenant_id AND p.company_id = period_conflict.company_id
                                      AND p.id = period_conflict.period_id));
                CREATE POLICY period_conflict_read ON time_tracking.period_conflict FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('time_tracking.period_self',
                           'time_tracking.period_invalidate', 'time_tracking.period_review', 'time_tracking.period_decide'));
                CREATE POLICY period_conflict_insert ON time_tracking.period_conflict FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'time_tracking.period_invalidate');

                CREATE POLICY period_scope ON time_tracking.period_decision AS RESTRICTIVE TO craftos_host_runtime
                    USING (EXISTS (SELECT 1 FROM time_tracking.period_submission p
                                    WHERE p.tenant_id = period_decision.tenant_id AND p.company_id = period_decision.company_id
                                      AND p.id = period_decision.period_id));
                CREATE POLICY period_decision_read ON time_tracking.period_decision FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('time_tracking.period_self',
                           'time_tracking.period_invalidate', 'time_tracking.period_review', 'time_tracking.period_decide'));
                CREATE POLICY period_decide ON time_tracking.period_decision FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'time_tracking.period_decide'
                        AND reviewer_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                        AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                        AND membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                        AND (NOT approved OR NOT EXISTS (SELECT 1 FROM time_tracking.period_conflict f
                                WHERE f.period_id = period_decision.period_id)));

                CREATE FUNCTION time_tracking.period_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 4 AND bool_and(
                        c.relowner = to_regrole('craftos_time_tracking_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid,
                            'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = CASE c.relname WHEN 'period_submission' THEN 17
                                    WHEN 'period_source' THEN 4 WHEN 'period_decision' THEN 9 ELSE 3 END
                                AND bool_and(has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'INSERT')
                                         AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'SELECT')
                                             = (c.relname <> 'period_source'))
                             FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped)
                        AND (SELECT count(*) = CASE WHEN c.relname = 'period_source' THEN 2 ELSE 3 END
                              AND count(*) FILTER (WHERE NOT p.polpermissive AND p.polcmd = '*') = 1
                              AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'r') =
                                  CASE WHEN c.relname = 'period_source' THEN 0 ELSE 1 END
                              AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'a') = 1
                             FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'time_tracking'::regnamespace
                        AND c.relname IN ('period_submission', 'period_source', 'period_decision', 'period_conflict'));
                REVOKE ALL ON FUNCTION time_tracking.period_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION time_tracking.period_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Eingereichte Monatsstände und Entscheidungen müssen erhalten bleiben.");
    }
}

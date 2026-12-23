using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.TimeTracking.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PeriodHandoffs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "period_projection",
                schema: "time_tracking",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recipient = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    series_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    contract_version = table.Column<int>(type: "integer", nullable: false),
                    payload_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_period_projection", x => new { x.tenant_id, x.company_id, x.period_id, x.recipient });
                    table.CheckConstraint("ck_projection_content", "(recipient = 'Payroll' AND jsonb_typeof(payload) = 'object') OR (recipient = 'Projects' AND jsonb_typeof(payload) = 'array')");
                    table.CheckConstraint("ck_projection_contract", "contract_version = 1 AND payload_key ~ '^[0-9A-F]{64}$'");
                    table.CheckConstraint("ck_projection_recipient", "recipient IN ('Payroll', 'Projects')");
                    table.CheckConstraint("ck_projection_series", "series_id <> '00000000-0000-0000-0000-000000000000'");
                    table.CheckConstraint("ck_projection_source", "source_key ~ '^[0-9A-F]{64}$'");
                    table.ForeignKey(
                        name: "fk_projection_submission",
                        columns: x => new { x.tenant_id, x.company_id, x.period_id },
                        principalSchema: "time_tracking",
                        principalTable: "period_submission",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "period_delivery",
                schema: "time_tracking",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recipient = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    applicant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    applicant_membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    month = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    previous_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_period_delivery", x => new { x.tenant_id, x.company_id, x.period_id, x.recipient });
                    table.ForeignKey(
                        name: "fk_delivery_decision",
                        columns: x => new { x.tenant_id, x.company_id, x.period_id },
                        principalSchema: "time_tracking",
                        principalTable: "period_decision",
                        principalColumns: new[] { "tenant_id", "company_id", "period_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_delivery_projection",
                        columns: x => new { x.tenant_id, x.company_id, x.period_id, x.recipient },
                        principalSchema: "time_tracking",
                        principalTable: "period_projection",
                        principalColumns: new[] { "tenant_id", "company_id", "period_id", "recipient" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "period_attempt",
                schema: "time_tracking",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recipient = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    claim_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    claimed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_period_attempt", x => new { x.tenant_id, x.company_id, x.period_id, x.recipient, x.claim_id });
                    table.CheckConstraint("ck_attempt_ids", "'00000000-0000-0000-0000-000000000000'::uuid NOT IN (claim_id, actor_id, membership_id)");
                    table.CheckConstraint("ck_attempt_lease", "expires_at = claimed_at + interval '30 seconds'");
                    table.ForeignKey(
                        name: "fk_attempt_delivery",
                        columns: x => new { x.tenant_id, x.company_id, x.period_id, x.recipient },
                        principalSchema: "time_tracking",
                        principalTable: "period_delivery",
                        principalColumns: new[] { "tenant_id", "company_id", "period_id", "recipient" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "period_ack",
                schema: "time_tracking",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recipient = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    claim_id = table.Column<Guid>(type: "uuid", nullable: false),
                    receipt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    received_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    acknowledged_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_period_ack", x => new { x.tenant_id, x.company_id, x.period_id, x.recipient });
                    table.CheckConstraint("ck_ack_id", "receipt_id <> '00000000-0000-0000-0000-000000000000'");
                    table.CheckConstraint("ck_ack_time", "acknowledged_at >= received_at");
                    table.ForeignKey(
                        name: "fk_ack_attempt",
                        columns: x => new { x.tenant_id, x.company_id, x.period_id, x.recipient, x.claim_id },
                        principalSchema: "time_tracking",
                        principalTable: "period_attempt",
                        principalColumns: new[] { "tenant_id", "company_id", "period_id", "recipient", "claim_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_period_ack_tenant_id_company_id_period_id_recipient_claim_id",
                schema: "time_tracking",
                table: "period_ack",
                columns: new[] { "tenant_id", "company_id", "period_id", "recipient", "claim_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_ack_receipt",
                schema: "time_tracking",
                table: "period_ack",
                columns: new[] { "tenant_id", "company_id", "recipient", "receipt_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_attempt_start",
                schema: "time_tracking",
                table: "period_attempt",
                columns: new[] { "tenant_id", "company_id", "period_id", "recipient", "claimed_at" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_delivery_branch",
                schema: "time_tracking",
                table: "period_delivery",
                columns: new[] { "tenant_id", "company_id", "branch_id", "recipient", "period_id" });

            migrationBuilder.CreateIndex(
                name: "ux_delivery_version",
                schema: "time_tracking",
                table: "period_delivery",
                columns: new[] { "tenant_id", "company_id", "employee_id", "month", "version", "recipient" },
                unique: true);

            migrationBuilder.Sql("""
                REVOKE ALL ON time_tracking.period_projection FROM PUBLIC;
                GRANT SELECT (tenant_id, company_id, period_id, recipient, series_id, source_key, contract_version, payload_key, payload),
                    INSERT (tenant_id, company_id, period_id, recipient, series_id, source_key, contract_version, payload_key, payload)
                    ON time_tracking.period_projection TO craftos_host_runtime;
                ALTER TABLE time_tracking.period_projection ENABLE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.period_projection FORCE ROW LEVEL SECURITY;
                CREATE POLICY handoff_scope ON time_tracking.period_projection AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND period_id = nullif(current_setting('craftos.period_id', true), '')::uuid);

                REVOKE ALL ON time_tracking.period_delivery FROM PUBLIC;
                GRANT SELECT (tenant_id, company_id, period_id, recipient, branch_id, employee_id, applicant_id, applicant_membership_id,
                        month, version, previous_id, source_key),
                    INSERT (tenant_id, company_id, period_id, recipient, branch_id, employee_id, applicant_id, applicant_membership_id,
                        month, version, previous_id, source_key)
                    ON time_tracking.period_delivery TO craftos_host_runtime;
                ALTER TABLE time_tracking.period_delivery ENABLE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.period_delivery FORCE ROW LEVEL SECURITY;
                CREATE POLICY handoff_scope ON time_tracking.period_delivery AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND branch_id = nullif(current_setting('craftos.branch_id', true), '')::uuid);

                REVOKE ALL ON time_tracking.period_attempt FROM PUBLIC;
                GRANT SELECT (tenant_id, company_id, period_id, recipient, claim_id, actor_id, membership_id, claimed_at, expires_at),
                    INSERT (tenant_id, company_id, period_id, recipient, claim_id, actor_id, membership_id, claimed_at, expires_at)
                    ON time_tracking.period_attempt TO craftos_host_runtime;
                ALTER TABLE time_tracking.period_attempt ENABLE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.period_attempt FORCE ROW LEVEL SECURITY;
                CREATE POLICY handoff_scope ON time_tracking.period_attempt AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND period_id = nullif(current_setting('craftos.period_id', true), '')::uuid
                       AND EXISTS (SELECT 1 FROM time_tracking.period_delivery d
                            WHERE d.tenant_id = period_attempt.tenant_id AND d.company_id = period_attempt.company_id
                              AND d.period_id = period_attempt.period_id AND d.recipient = period_attempt.recipient));

                REVOKE ALL ON time_tracking.period_ack FROM PUBLIC;
                GRANT SELECT (tenant_id, company_id, period_id, recipient, claim_id, receipt_id, received_at, acknowledged_at),
                    INSERT (tenant_id, company_id, period_id, recipient, claim_id, receipt_id, received_at, acknowledged_at)
                    ON time_tracking.period_ack TO craftos_host_runtime;
                ALTER TABLE time_tracking.period_ack ENABLE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.period_ack FORCE ROW LEVEL SECURITY;
                CREATE POLICY handoff_scope ON time_tracking.period_ack AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND period_id = nullif(current_setting('craftos.period_id', true), '')::uuid
                       AND EXISTS (SELECT 1 FROM time_tracking.period_delivery d
                            WHERE d.tenant_id = period_ack.tenant_id AND d.company_id = period_ack.company_id
                              AND d.period_id = period_ack.period_id AND d.recipient = period_ack.recipient));

                -- The decision, its actor and the complete immutable scope must match. Existing
                -- policies for submission, decision, conflict and withdrawal remain unchanged.
                CREATE POLICY delivery_enqueue ON time_tracking.period_delivery FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'time_tracking.period_decide'
                       AND period_id = nullif(current_setting('craftos.period_id', true), '')::uuid
                       AND EXISTS (SELECT 1 FROM time_tracking.period_submission p
                           JOIN time_tracking.period_decision d
                             ON (d.tenant_id, d.company_id, d.period_id) = (p.tenant_id, p.company_id, p.id)
                          WHERE (p.tenant_id, p.company_id, p.id) =
                                    (period_delivery.tenant_id, period_delivery.company_id, period_delivery.period_id)
                            AND (p.branch_id, p.employee_id, p.actor_id, p.membership_id, p.month, p.version, p.source_key) =
                                (period_delivery.branch_id, period_delivery.employee_id, period_delivery.applicant_id,
                                 period_delivery.applicant_membership_id, period_delivery.month, period_delivery.version,
                                 period_delivery.source_key)
                            AND p.previous_id IS NOT DISTINCT FROM period_delivery.previous_id
                            AND d.approved AND d.decided_at >= p.submitted_at
                            AND d.actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                            AND d.membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                            AND d.reviewer_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                            AND NOT EXISTS (SELECT 1 FROM time_tracking.period_conflict f
                                WHERE (f.tenant_id, f.company_id, f.period_id) = (p.tenant_id, p.company_id, p.id))
                            AND NOT EXISTS (SELECT 1 FROM time_tracking.period_withdrawal w
                                WHERE (w.tenant_id, w.company_id, w.period_id) = (p.tenant_id, p.company_id, p.id))));
                CREATE POLICY delivery_read ON time_tracking.period_delivery FOR SELECT TO craftos_host_runtime
                    USING ((recipient = 'Payroll' AND current_setting('craftos.operation', true) = 'time_tracking.period_payroll')
                        OR (recipient = 'Projects' AND current_setting('craftos.operation', true) = 'time_tracking.period_projects'));

                CREATE POLICY projection_seal ON time_tracking.period_projection FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'time_tracking.period_submit'
                       AND EXISTS (SELECT 1 FROM time_tracking.period_submission p
                          WHERE (p.tenant_id, p.company_id, p.id) =
                                    (period_projection.tenant_id, period_projection.company_id, period_projection.period_id)
                            AND p.actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                            AND p.membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                            AND p.branch_id = nullif(current_setting('craftos.branch_id', true), '')::uuid
                            AND p.employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                            AND p.source_key = period_projection.source_key
                            AND (p.previous_id IS NULL) = (p.id = period_projection.series_id)));
                CREATE POLICY projection_read ON time_tracking.period_projection FOR SELECT TO craftos_host_runtime
                    USING (EXISTS (SELECT 1 FROM time_tracking.period_delivery d
                            WHERE d.tenant_id = period_projection.tenant_id AND d.company_id = period_projection.company_id
                              AND d.period_id = period_projection.period_id AND d.recipient = period_projection.recipient
                              AND d.source_key = period_projection.source_key));

                -- The append-only attempt ledger is bound to the exact delivery, the actor
                -- and a 30-second lease. The caller also serializes claims with a transaction lock.
                CREATE POLICY attempt_read ON time_tracking.period_attempt FOR SELECT TO craftos_host_runtime
                    USING (recipient IN ('Payroll', 'Projects'));
                CREATE POLICY attempt_insert ON time_tracking.period_attempt FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                        AND membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                        AND claimed_at <= clock_timestamp() AND expires_at > clock_timestamp()
                        AND NOT EXISTS (SELECT 1 FROM time_tracking.period_ack r
                           WHERE (r.tenant_id, r.company_id, r.period_id, r.recipient) =
                             (period_attempt.tenant_id, period_attempt.company_id, period_attempt.period_id, period_attempt.recipient)));

                CREATE POLICY ack_read ON time_tracking.period_ack FOR SELECT TO craftos_host_runtime
                    USING (recipient IN ('Payroll', 'Projects'));
                CREATE POLICY ack_insert ON time_tracking.period_ack FOR INSERT TO craftos_host_runtime
                    WITH CHECK (acknowledged_at <= clock_timestamp()
                        AND (claim_id, nullif(current_setting('craftos.actor_id', true), '')::uuid,
                            nullif(current_setting('craftos.membership_id', true), '')::uuid, true) =
                            (SELECT a.claim_id, a.actor_id, a.membership_id,
                                    a.claimed_at <= period_ack.acknowledged_at AND a.expires_at > clock_timestamp()
                               FROM time_tracking.period_attempt a
                              WHERE (a.tenant_id, a.company_id, a.period_id, a.recipient) =
                                    (period_ack.tenant_id, period_ack.company_id, period_ack.period_id, period_ack.recipient)
                              ORDER BY a.claimed_at DESC LIMIT 1));

                -- Only the schema owner can enumerate pre-existing IDs, within this migration.
                -- Raw sources stay inaccessible here. A pending upgrade keeps readiness closed.
                CREATE POLICY upgrade_ids ON time_tracking.period_submission FOR SELECT TO craftos_time_tracking_owner
                    USING (current_user = 'craftos_time_tracking_owner');
                CREATE TABLE time_tracking.period_upgrade AS
                    SELECT row_number() OVER (ORDER BY tenant_id, company_id, employee_id, month, version) AS position,
                           tenant_id, company_id, id AS period_id
                      FROM time_tracking.period_submission;
                ALTER TABLE time_tracking.period_upgrade ADD PRIMARY KEY (position);
                REVOKE ALL ON time_tracking.period_upgrade FROM PUBLIC, craftos_host_runtime;
                DROP POLICY upgrade_ids ON time_tracking.period_submission;
                DO $empty$
                BEGIN
                    IF NOT EXISTS (SELECT 1 FROM time_tracking.period_upgrade) THEN
                        DROP TABLE time_tracking.period_upgrade;
                    END IF;
                END $empty$;

                CREATE FUNCTION time_tracking.period_handoff_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT NOT has_any_column_privilege('craftos_host_runtime', 'time_tracking.period_source', 'SELECT')
                        AND count(*) = 4 AND bool_and(
                            c.relowner = to_regrole('craftos_time_tracking_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                            AND NOT has_table_privilege('craftos_host_runtime', c.oid,
                                'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                            AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                                'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                            AND (SELECT count(*) = CASE c.relname WHEN 'period_projection' THEN 9
                                    WHEN 'period_delivery' THEN 12 WHEN 'period_attempt' THEN 9 ELSE 8 END
                                AND bool_and(has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'INSERT')
                                    AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'SELECT'))
                                 FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped)
                            AND (SELECT count(*) = 3
                                  AND count(*) FILTER (WHERE NOT p.polpermissive AND p.polcmd = '*') = 1
                                  AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'r') = 1
                                  AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'a') = 1
                                  AND bool_and(p.polroles = ARRAY[to_regrole('craftos_host_runtime')::oid])
                                 FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'time_tracking'::regnamespace
                        AND c.relname IN ('period_projection', 'period_delivery', 'period_attempt', 'period_ack'));
                REVOKE ALL ON FUNCTION time_tracking.period_handoff_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION time_tracking.period_handoff_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Bestätigte Monatsübergaben und Quittungen müssen erhalten bleiben.");
    }
}

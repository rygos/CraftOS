using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.TimeTracking.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PeriodTransferMetadataPins : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "ak_period_projection_transfer_seal",
                schema: "time_tracking",
                table: "period_projection",
                columns: new[] { "tenant_id", "company_id", "period_id", "recipient", "series_id", "source_key", "contract_version", "payload_key" });

            migrationBuilder.AddUniqueConstraint(
                name: "ak_period_decision_transfer_approval",
                schema: "time_tracking",
                table: "period_decision",
                columns: new[] { "tenant_id", "company_id", "period_id", "request_id" });

            migrationBuilder.AddUniqueConstraint(
                name: "ak_period_ack_transfer_receipt",
                schema: "time_tracking",
                table: "period_ack",
                columns: new[] { "tenant_id", "company_id", "period_id", "recipient", "receipt_id" });

            migrationBuilder.CreateTable(
                name: "period_transfer_seal_pin",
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
                    payload_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_period_transfer_seal_pin", x => new { x.tenant_id, x.company_id, x.period_id, x.recipient });
                    table.CheckConstraint("ck_transfer_seal_digest", "source_key ~ '^[0-9A-F]{64}$' AND payload_key ~ '^[0-9A-F]{64}$' AND contract_version = 1");
                    table.CheckConstraint("ck_transfer_seal_recipient", "recipient::text = ANY (ARRAY['Payroll'::text, 'Projects'::text])");
                    table.ForeignKey(
                        name: "fk_transfer_seal_projection",
                        columns: x => new { x.tenant_id, x.company_id, x.period_id, x.recipient, x.series_id, x.source_key, x.contract_version, x.payload_key },
                        principalSchema: "time_tracking",
                        principalTable: "period_projection",
                        principalColumns: new[] { "tenant_id", "company_id", "period_id", "recipient", "series_id", "source_key", "contract_version", "payload_key" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "period_transfer_approval_pin",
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
                    source_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    approval_request_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_period_transfer_approval_pin", x => new { x.tenant_id, x.company_id, x.period_id, x.recipient });
                    table.CheckConstraint("ck_transfer_approval_ids", "'00000000-0000-0000-0000-000000000000'::uuid <> branch_id AND '00000000-0000-0000-0000-000000000000'::uuid <> employee_id AND '00000000-0000-0000-0000-000000000000'::uuid <> applicant_id AND '00000000-0000-0000-0000-000000000000'::uuid <> applicant_membership_id AND '00000000-0000-0000-0000-000000000000'::uuid <> approval_request_id");
                    table.CheckConstraint("ck_transfer_approval_period", "month ~ '^[0-9]{4}-(0[1-9]|1[0-2])$' AND version > 0 AND (previous_id IS NULL OR previous_id <> period_id) AND source_key ~ '^[0-9A-F]{64}$'");
                    table.ForeignKey(
                        name: "fk_transfer_approval_decision",
                        columns: x => new { x.tenant_id, x.company_id, x.period_id, x.approval_request_id },
                        principalSchema: "time_tracking",
                        principalTable: "period_decision",
                        principalColumns: new[] { "tenant_id", "company_id", "period_id", "request_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_transfer_approval_delivery",
                        columns: x => new { x.tenant_id, x.company_id, x.period_id, x.recipient },
                        principalSchema: "time_tracking",
                        principalTable: "period_delivery",
                        principalColumns: new[] { "tenant_id", "company_id", "period_id", "recipient" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_transfer_approval_seal",
                        columns: x => new { x.tenant_id, x.company_id, x.period_id, x.recipient },
                        principalSchema: "time_tracking",
                        principalTable: "period_transfer_seal_pin",
                        principalColumns: new[] { "tenant_id", "company_id", "period_id", "recipient" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "period_transfer_receipt_pin",
                schema: "time_tracking",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recipient = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    receipt_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_period_transfer_receipt_pin", x => new { x.tenant_id, x.company_id, x.period_id, x.recipient });
                    table.CheckConstraint("ck_transfer_receipt_id", "receipt_id <> '00000000-0000-0000-0000-000000000000'");
                    table.ForeignKey(
                        name: "fk_transfer_receipt_ack",
                        columns: x => new { x.tenant_id, x.company_id, x.period_id, x.recipient, x.receipt_id },
                        principalSchema: "time_tracking",
                        principalTable: "period_ack",
                        principalColumns: new[] { "tenant_id", "company_id", "period_id", "recipient", "receipt_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_transfer_receipt_approval",
                        columns: x => new { x.tenant_id, x.company_id, x.period_id, x.recipient },
                        principalSchema: "time_tracking",
                        principalTable: "period_transfer_approval_pin",
                        principalColumns: new[] { "tenant_id", "company_id", "period_id", "recipient" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_period_transfer_approval_pin_tenant_id_company_id_period_id~",
                schema: "time_tracking",
                table: "period_transfer_approval_pin",
                columns: new[] { "tenant_id", "company_id", "period_id", "approval_request_id" });

            migrationBuilder.CreateIndex(
                name: "IX_period_transfer_receipt_pin_tenant_id_company_id_period_id_~",
                schema: "time_tracking",
                table: "period_transfer_receipt_pin",
                columns: new[] { "tenant_id", "company_id", "period_id", "recipient", "receipt_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_period_transfer_seal_pin_tenant_id_company_id_period_id_rec~",
                schema: "time_tracking",
                table: "period_transfer_seal_pin",
                columns: new[] { "tenant_id", "company_id", "period_id", "recipient", "series_id", "source_key", "contract_version", "payload_key" },
                unique: true);
            migrationBuilder.Sql("""
                -- Metadata provenance only. No SELECT is granted to the runtime
                -- yet; no new roles, history scope or transfer endpoint.
                REVOKE ALL ON time_tracking.period_transfer_seal_pin,
                    time_tracking.period_transfer_approval_pin, time_tracking.period_transfer_receipt_pin
                    FROM PUBLIC, craftos_host_runtime;
                GRANT INSERT (tenant_id,company_id,period_id,recipient,series_id,source_key,contract_version,payload_key)
                    ON time_tracking.period_transfer_seal_pin TO craftos_host_runtime;
                GRANT INSERT (tenant_id,company_id,period_id,recipient,branch_id,employee_id,applicant_id,
                    applicant_membership_id,month,version,previous_id,source_key,approval_request_id)
                    ON time_tracking.period_transfer_approval_pin TO craftos_host_runtime;
                GRANT INSERT (tenant_id,company_id,period_id,recipient,receipt_id)
                    ON time_tracking.period_transfer_receipt_pin TO craftos_host_runtime;
                ALTER TABLE time_tracking.period_transfer_seal_pin ENABLE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.period_transfer_seal_pin FORCE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.period_transfer_approval_pin ENABLE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.period_transfer_approval_pin FORCE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.period_transfer_receipt_pin ENABLE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.period_transfer_receipt_pin FORCE ROW LEVEL SECURITY;

                CREATE POLICY transfer_seal_append ON time_tracking.period_transfer_seal_pin
                    FOR INSERT TO craftos_host_runtime WITH CHECK (
                        current_setting('craftos.operation',true)='time_tracking.period_submit'
                        AND tenant_id=nullif(current_setting('craftos.tenant_id',true),'')::uuid
                        AND company_id=nullif(current_setting('craftos.company_id',true),'')::uuid
                        AND period_id=nullif(current_setting('craftos.period_id',true),'')::uuid
                        AND EXISTS (SELECT 1 FROM time_tracking.period_submission p
                            WHERE p.tenant_id=period_transfer_seal_pin.tenant_id
                              AND p.company_id=period_transfer_seal_pin.company_id
                              AND p.id=period_transfer_seal_pin.period_id
                              AND p.actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid
                              AND p.membership_id=nullif(current_setting('craftos.membership_id',true),'')::uuid
                              AND p.branch_id=nullif(current_setting('craftos.branch_id',true),'')::uuid
                              AND p.employee_id=nullif(current_setting('craftos.employee_id',true),'')::uuid
                              AND p.source_key=period_transfer_seal_pin.source_key
                              AND (p.previous_id IS NULL)=(p.id=period_transfer_seal_pin.series_id)));
                CREATE POLICY transfer_approval_append ON time_tracking.period_transfer_approval_pin
                    FOR INSERT TO craftos_host_runtime WITH CHECK (
                        current_setting('craftos.operation',true)='time_tracking.period_decide'
                        AND tenant_id=nullif(current_setting('craftos.tenant_id',true),'')::uuid
                        AND company_id=nullif(current_setting('craftos.company_id',true),'')::uuid
                        AND period_id=nullif(current_setting('craftos.period_id',true),'')::uuid
                        AND branch_id=nullif(current_setting('craftos.branch_id',true),'')::uuid
                        AND EXISTS (SELECT 1 FROM time_tracking.period_submission p
                            JOIN time_tracking.period_decision a
                              ON a.tenant_id=p.tenant_id
                              AND a.company_id=p.company_id
                              AND a.period_id=p.id
                            WHERE p.tenant_id=period_transfer_approval_pin.tenant_id
                              AND p.company_id=period_transfer_approval_pin.company_id
                              AND p.id=period_transfer_approval_pin.period_id
                              AND p.branch_id=period_transfer_approval_pin.branch_id
                              AND p.employee_id=period_transfer_approval_pin.employee_id
                              AND p.actor_id=period_transfer_approval_pin.applicant_id
                              AND p.membership_id=period_transfer_approval_pin.applicant_membership_id
                              AND p.month=period_transfer_approval_pin.month
                              AND p.version=period_transfer_approval_pin.version
                              AND p.source_key=period_transfer_approval_pin.source_key
                              AND p.previous_id IS NOT DISTINCT FROM period_transfer_approval_pin.previous_id
                              AND a.approved AND a.decided_at>=p.submitted_at
                              AND a.request_id=period_transfer_approval_pin.approval_request_id
                              AND a.actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid
                              AND a.membership_id=nullif(current_setting('craftos.membership_id',true),'')::uuid
                              AND a.reviewer_id=nullif(current_setting('craftos.employee_id',true),'')::uuid
                              AND NOT EXISTS (SELECT 1 FROM time_tracking.period_conflict f
                                  WHERE f.tenant_id=p.tenant_id
                              AND f.company_id=p.company_id
                              AND f.period_id=p.id)
                              AND NOT EXISTS (SELECT 1 FROM time_tracking.period_withdrawal w
                                  WHERE w.tenant_id=p.tenant_id
                              AND w.company_id=p.company_id
                              AND w.period_id=p.id)));
                CREATE POLICY transfer_receipt_append ON time_tracking.period_transfer_receipt_pin
                    FOR INSERT TO craftos_host_runtime WITH CHECK (
                        ((recipient='Payroll' AND current_setting('craftos.operation',true)='time_tracking.period_payroll')
                         OR (recipient='Projects' AND current_setting('craftos.operation',true)='time_tracking.period_projects'))
                        AND tenant_id=nullif(current_setting('craftos.tenant_id',true),'')::uuid
                        AND company_id=nullif(current_setting('craftos.company_id',true),'')::uuid
                        AND period_id=nullif(current_setting('craftos.period_id',true),'')::uuid
                        AND EXISTS (SELECT 1 FROM time_tracking.period_ack a
                            JOIN time_tracking.period_attempt c
                              ON c.tenant_id=a.tenant_id
                              AND c.company_id=a.company_id
                              AND c.period_id=a.period_id
                              AND c.recipient=a.recipient
                              AND c.claim_id=a.claim_id
                            WHERE a.tenant_id=period_transfer_receipt_pin.tenant_id
                              AND a.company_id=period_transfer_receipt_pin.company_id
                              AND a.period_id=period_transfer_receipt_pin.period_id
                              AND a.recipient=period_transfer_receipt_pin.recipient
                              AND a.receipt_id=period_transfer_receipt_pin.receipt_id
                              AND c.actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid
                              AND c.membership_id=nullif(current_setting('craftos.membership_id',true),'')::uuid));
                """);
            migrationBuilder.Sql("""
                -- Backfill only existing metadata; never select the recipient
                -- payload or period_source. The only enumerated columns are IDs.
                -- All owner policies and the private seed table are transient in
                -- this migration transaction. A mismatch aborts the upgrade.
                CREATE POLICY transfer_seed_ids ON time_tracking.period_submission FOR SELECT TO craftos_time_tracking_owner
                    USING (current_user='craftos_time_tracking_owner');
                CREATE TABLE time_tracking.period_transfer_pin_seed AS
                    SELECT tenant_id,company_id,id AS period_id FROM time_tracking.period_submission;
                REVOKE ALL ON time_tracking.period_transfer_pin_seed FROM PUBLIC, craftos_host_runtime;
                DROP POLICY transfer_seed_ids ON time_tracking.period_submission;

                CREATE POLICY transfer_seed ON time_tracking.period_submission FOR SELECT TO craftos_time_tracking_owner
                    USING (tenant_id=nullif(current_setting('craftos.tenant_id',true),'')::uuid
                       AND company_id=nullif(current_setting('craftos.company_id',true),'')::uuid
                       AND id=nullif(current_setting('craftos.period_id',true),'')::uuid);
                CREATE POLICY transfer_seed ON time_tracking.period_projection FOR SELECT TO craftos_time_tracking_owner
                    USING (tenant_id=nullif(current_setting('craftos.tenant_id',true),'')::uuid
                       AND company_id=nullif(current_setting('craftos.company_id',true),'')::uuid
                       AND period_id=nullif(current_setting('craftos.period_id',true),'')::uuid);
                CREATE POLICY transfer_seed ON time_tracking.period_delivery FOR SELECT TO craftos_time_tracking_owner
                    USING (tenant_id=nullif(current_setting('craftos.tenant_id',true),'')::uuid
                       AND company_id=nullif(current_setting('craftos.company_id',true),'')::uuid
                       AND period_id=nullif(current_setting('craftos.period_id',true),'')::uuid);
                CREATE POLICY transfer_seed ON time_tracking.period_decision FOR SELECT TO craftos_time_tracking_owner
                    USING (tenant_id=nullif(current_setting('craftos.tenant_id',true),'')::uuid
                       AND company_id=nullif(current_setting('craftos.company_id',true),'')::uuid
                       AND period_id=nullif(current_setting('craftos.period_id',true),'')::uuid);
                CREATE POLICY transfer_seed ON time_tracking.period_ack FOR SELECT TO craftos_time_tracking_owner
                    USING (tenant_id=nullif(current_setting('craftos.tenant_id',true),'')::uuid
                       AND company_id=nullif(current_setting('craftos.company_id',true),'')::uuid
                       AND period_id=nullif(current_setting('craftos.period_id',true),'')::uuid);
                CREATE POLICY transfer_seed ON time_tracking.period_conflict FOR SELECT TO craftos_time_tracking_owner
                    USING (tenant_id=nullif(current_setting('craftos.tenant_id',true),'')::uuid
                       AND company_id=nullif(current_setting('craftos.company_id',true),'')::uuid
                       AND period_id=nullif(current_setting('craftos.period_id',true),'')::uuid);
                CREATE POLICY transfer_seed ON time_tracking.period_withdrawal FOR SELECT TO craftos_time_tracking_owner
                    USING (tenant_id=nullif(current_setting('craftos.tenant_id',true),'')::uuid
                       AND company_id=nullif(current_setting('craftos.company_id',true),'')::uuid
                       AND period_id=nullif(current_setting('craftos.period_id',true),'')::uuid);
                CREATE POLICY transfer_seed ON time_tracking.period_transfer_seal_pin FOR INSERT TO craftos_time_tracking_owner
                    WITH CHECK (tenant_id=nullif(current_setting('craftos.tenant_id',true),'')::uuid
                       AND company_id=nullif(current_setting('craftos.company_id',true),'')::uuid
                       AND period_id=nullif(current_setting('craftos.period_id',true),'')::uuid);
                CREATE POLICY transfer_seed ON time_tracking.period_transfer_approval_pin FOR INSERT TO craftos_time_tracking_owner
                    WITH CHECK (tenant_id=nullif(current_setting('craftos.tenant_id',true),'')::uuid
                       AND company_id=nullif(current_setting('craftos.company_id',true),'')::uuid
                       AND period_id=nullif(current_setting('craftos.period_id',true),'')::uuid);
                CREATE POLICY transfer_seed ON time_tracking.period_transfer_receipt_pin FOR INSERT TO craftos_time_tracking_owner
                    WITH CHECK (tenant_id=nullif(current_setting('craftos.tenant_id',true),'')::uuid
                       AND company_id=nullif(current_setting('craftos.company_id',true),'')::uuid
                       AND period_id=nullif(current_setting('craftos.period_id',true),'')::uuid);

                DO $transfer_pin_backfill$
                DECLARE
                    item record;
                    copied bigint;
                BEGIN
                    FOR item IN SELECT tenant_id,company_id,period_id FROM time_tracking.period_transfer_pin_seed
                    LOOP
                        PERFORM set_config('craftos.tenant_id',item.tenant_id::text,true);
                        PERFORM set_config('craftos.company_id',item.company_id::text,true);
                        PERFORM set_config('craftos.period_id',item.period_id::text,true);
                        INSERT INTO time_tracking.period_transfer_seal_pin
                            (tenant_id,company_id,period_id,recipient,series_id,source_key,contract_version,payload_key)
                            SELECT tenant_id,company_id,period_id,recipient,series_id,source_key,contract_version,payload_key
                            FROM time_tracking.period_projection;
                        INSERT INTO time_tracking.period_transfer_approval_pin
                            (tenant_id,company_id,period_id,recipient,branch_id,employee_id,applicant_id,
                             applicant_membership_id,month,version,previous_id,source_key,approval_request_id)
                            SELECT d.tenant_id,d.company_id,d.period_id,d.recipient,d.branch_id,d.employee_id,d.applicant_id,
                                   d.applicant_membership_id,d.month,d.version,d.previous_id,d.source_key,a.request_id
                            FROM time_tracking.period_delivery d JOIN time_tracking.period_submission p
                              ON (p.tenant_id,p.company_id,p.id)=(d.tenant_id,d.company_id,d.period_id)
                            JOIN time_tracking.period_decision a
                              ON (a.tenant_id,a.company_id,a.period_id)=(d.tenant_id,d.company_id,d.period_id)
                            WHERE (p.branch_id,p.employee_id,p.actor_id,p.membership_id,p.month,p.version,p.source_key)=
                                  (d.branch_id,d.employee_id,d.applicant_id,d.applicant_membership_id,d.month,d.version,d.source_key)
                              AND p.previous_id IS NOT DISTINCT FROM d.previous_id
                              AND a.approved AND a.decided_at>=p.submitted_at
                              AND a.actor_id<>p.actor_id AND a.membership_id<>p.membership_id AND a.reviewer_id<>p.employee_id
                              AND NOT EXISTS (SELECT 1 FROM time_tracking.period_conflict f
                                  WHERE (f.tenant_id,f.company_id,f.period_id)=(p.tenant_id,p.company_id,p.id))
                              AND NOT EXISTS (SELECT 1 FROM time_tracking.period_withdrawal w
                                  WHERE (w.tenant_id,w.company_id,w.period_id)=(p.tenant_id,p.company_id,p.id));
                        GET DIAGNOSTICS copied=ROW_COUNT;
                        IF copied<>(SELECT count(*) FROM time_tracking.period_delivery) THEN
                            RAISE EXCEPTION 'Inconsistent approved delivery metadata';
                        END IF;
                        INSERT INTO time_tracking.period_transfer_receipt_pin
                            (tenant_id,company_id,period_id,recipient,receipt_id)
                            SELECT tenant_id,company_id,period_id,recipient,receipt_id FROM time_tracking.period_ack;
                    END LOOP;
                END $transfer_pin_backfill$;
                DROP POLICY transfer_seed ON time_tracking.period_submission;
                DROP POLICY transfer_seed ON time_tracking.period_projection;
                DROP POLICY transfer_seed ON time_tracking.period_delivery;
                DROP POLICY transfer_seed ON time_tracking.period_decision;
                DROP POLICY transfer_seed ON time_tracking.period_ack;
                DROP POLICY transfer_seed ON time_tracking.period_conflict;
                DROP POLICY transfer_seed ON time_tracking.period_withdrawal;
                DROP POLICY transfer_seed ON time_tracking.period_transfer_seal_pin;
                DROP POLICY transfer_seed ON time_tracking.period_transfer_approval_pin;
                DROP POLICY transfer_seed ON time_tracking.period_transfer_receipt_pin;
                DROP TABLE time_tracking.period_transfer_pin_seed;
                """);
            migrationBuilder.Sql("""
                -- Immutable trusted migration-time definitions, not a mutable
                -- baseline table. No runtime read of the metadata or raw source.
                DO $transfer_pin_contract$
                DECLARE
                    old_path text:=current_setting('search_path');
                    expected_policies jsonb;
                    expected_columns jsonb;
                    expected_constraints jsonb;
                    expected_indexes jsonb;
                    policy_query text := $policy_snapshot$
                        SELECT jsonb_agg(jsonb_build_object('table',c.relname,'name',p.polname,
                            'command',p.polcmd::text,'permissive',p.polpermissive,'roles',(
                                SELECT jsonb_agg(CASE WHEN r=0 THEN 'PUBLIC' ELSE pg_get_userbyid(r)::text END
                                    ORDER BY CASE WHEN r=0 THEN 'PUBLIC' ELSE pg_get_userbyid(r)::text END COLLATE "C")
                                FROM unnest(p.polroles) AS role_ids(r)),
                            'using',pg_get_expr(p.polqual,p.polrelid,false),
                            'with_check',pg_get_expr(p.polwithcheck,p.polrelid,false))
                            ORDER BY c.relname COLLATE "C",p.polname COLLATE "C")
                        FROM pg_policy p JOIN pg_class c ON c.oid=p.polrelid
                        WHERE c.relnamespace='time_tracking'::regnamespace
                          AND c.relname IN ('period_transfer_seal_pin','period_transfer_approval_pin','period_transfer_receipt_pin')
                    $policy_snapshot$;
                    column_query text := $column_snapshot$
                        SELECT jsonb_agg(jsonb_build_object('table',c.relname,'column',a.attname,
                            'number',a.attnum,'type',format_type(a.atttypid,a.atttypmod),
                            'notnull',a.attnotnull,'generated',a.attgenerated::text,
                            'expression',pg_get_expr(d.adbin,d.adrelid,false))
                            ORDER BY c.relname COLLATE "C",a.attnum)
                        FROM pg_class c JOIN pg_attribute a ON c.oid=a.attrelid
                        LEFT JOIN pg_attrdef d ON d.adrelid=c.oid AND d.adnum=a.attnum
                        WHERE c.relnamespace='time_tracking'::regnamespace AND a.attnum>0 AND NOT a.attisdropped
                          AND c.relname IN ('period_transfer_seal_pin','period_transfer_approval_pin','period_transfer_receipt_pin')
                    $column_snapshot$;
                    constraint_query text := $constraint_snapshot$
                        SELECT jsonb_agg(jsonb_build_object('table',r.relname,'name',c.conname,'type',c.contype::text,
                            'definition',pg_get_constraintdef(c.oid,false),'validated',c.convalidated,
                            'enforced',c.conenforced,'deferrable',c.condeferrable,'deferred',c.condeferred)
                            ORDER BY r.relname COLLATE "C",c.conname COLLATE "C")
                        FROM pg_constraint c JOIN pg_class r ON r.oid=c.conrelid
                        WHERE r.relnamespace='time_tracking'::regnamespace
                          AND (r.relname IN ('period_transfer_seal_pin','period_transfer_approval_pin','period_transfer_receipt_pin')
                               OR (r.relname='period_projection' AND c.conname='ak_period_projection_transfer_seal')
                               OR (r.relname='period_decision' AND c.conname='ak_period_decision_transfer_approval')
                               OR (r.relname='period_ack' AND c.conname='ak_period_ack_transfer_receipt'))
                    $constraint_snapshot$;
                    index_query text := $index_snapshot$
                        SELECT jsonb_agg(jsonb_build_object('table',r.relname,'name',c.relname,
                            'definition',pg_get_indexdef(i.indexrelid,0,false),'unique',i.indisunique,
                            'primary',i.indisprimary,'valid',i.indisvalid,'ready',i.indisready,'live',i.indislive,
                            'nulls_not_distinct',i.indnullsnotdistinct)
                            ORDER BY r.relname COLLATE "C",c.relname COLLATE "C")
                        FROM pg_index i JOIN pg_class c ON c.oid=i.indexrelid JOIN pg_class r ON r.oid=i.indrelid
                        WHERE r.relnamespace='time_tracking'::regnamespace
                          AND (r.relname IN ('period_transfer_seal_pin','period_transfer_approval_pin','period_transfer_receipt_pin')
                               OR (r.relname='period_projection' AND c.relname='ak_period_projection_transfer_seal')
                               OR (r.relname='period_decision' AND c.relname='ak_period_decision_transfer_approval')
                               OR (r.relname='period_ack' AND c.relname='ak_period_ack_transfer_receipt'))
                    $index_snapshot$;
                BEGIN
                    PERFORM set_config('search_path','pg_catalog',true);
                    IF NOT coalesce((SELECT count(*)=3 AND bool_and(p.polpermissive
                        AND p.polroles=ARRAY[to_regrole('craftos_host_runtime')::oid]
                        AND p.polcmd='a' AND p.polqual IS NULL AND p.polwithcheck IS NOT NULL
                        AND CASE p.polname
                            WHEN 'transfer_seal_append' THEN c.relname='period_transfer_seal_pin'
                            WHEN 'transfer_approval_append' THEN c.relname='period_transfer_approval_pin'
                            WHEN 'transfer_receipt_append' THEN c.relname='period_transfer_receipt_pin'
                            ELSE false END)
                        FROM pg_policy p JOIN pg_class c ON c.oid=p.polrelid
                        WHERE c.relnamespace='time_tracking'::regnamespace
                          AND c.relname IN ('period_transfer_seal_pin','period_transfer_approval_pin','period_transfer_receipt_pin')),false)
                    THEN RAISE EXCEPTION 'Invalid transfer metadata policy contract'; END IF;
                    EXECUTE policy_query INTO STRICT expected_policies;
                    EXECUTE column_query INTO STRICT expected_columns;
                    EXECUTE constraint_query INTO STRICT expected_constraints;
                    EXECUTE index_query INTO STRICT expected_indexes;
                    EXECUTE format($readiness$
                        CREATE FUNCTION time_tracking.period_transfer_metadata_grants_ok() RETURNS boolean
                        LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog
                        RETURN (
                            SELECT count(*)=26 AND coalesce(bool_and(
                                c.relkind='r' AND c.relowner=to_regrole('craftos_time_tracking_owner')
                                AND c.relrowsecurity AND c.relforcerowsecurity
                                AND CASE c.relname WHEN 'period_transfer_seal_pin' THEN a.attname IN
                                        ('tenant_id','company_id','period_id','recipient','series_id','source_key','contract_version','payload_key')
                                    WHEN 'period_transfer_approval_pin' THEN a.attname IN
                                        ('tenant_id','company_id','period_id','recipient','branch_id','employee_id','applicant_id',
                                         'applicant_membership_id','month','version','previous_id','source_key','approval_request_id')
                                    WHEN 'period_transfer_receipt_pin' THEN a.attname IN
                                        ('tenant_id','company_id','period_id','recipient','receipt_id')
                                    ELSE false END
                                AND has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'INSERT')
                                AND NOT has_column_privilege('craftos_host_runtime',c.oid,a.attnum,
                                    'SELECT,UPDATE,REFERENCES,INSERT WITH GRANT OPTION')
                                AND NOT has_table_privilege('craftos_host_runtime',c.oid,
                                    'SELECT,INSERT,UPDATE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE')
                                AND NOT EXISTS (SELECT 1 FROM aclexplode(coalesce(c.relacl,acldefault('r',c.relowner))) acl WHERE acl.grantee=0)
                                AND NOT EXISTS (SELECT 1 FROM aclexplode(coalesce(a.attacl,'{}'::aclitem[])) acl WHERE acl.grantee=0)),false)
                            FROM pg_class c JOIN pg_attribute a ON c.oid=a.attrelid
                            WHERE c.relnamespace='time_tracking'::regnamespace
                              AND c.relname IN ('period_transfer_seal_pin','period_transfer_approval_pin','period_transfer_receipt_pin')
                              AND a.attnum>0 AND NOT a.attisdropped)
                        AND NOT has_any_column_privilege('craftos_host_runtime','time_tracking.period_source','SELECT')
                        AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
                        AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
                        AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
                        AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
                    $readiness$,policy_query,expected_policies::text,column_query,expected_columns::text,
                                constraint_query,expected_constraints::text,index_query,expected_indexes::text);
                    PERFORM set_config('search_path',old_path,true);
                END $transfer_pin_contract$;
                REVOKE ALL ON FUNCTION time_tracking.period_transfer_metadata_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION time_tracking.period_transfer_metadata_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Unveränderliche Zuständigkeitsnachweise müssen erhalten bleiben.");
    }
}

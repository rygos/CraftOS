using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.TimeTracking.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MobileAttendanceReceipts : Migration
    {
        // The extra scoped FK must not make legacy nullable request_id an EF alternate key.
        internal const string BindingConstraintsSql = """
            ALTER TABLE time_tracking.mobile_attendance_receipt
                ADD CONSTRAINT fk_mobile_attendance_timesheet_request
                FOREIGN KEY (tenant_id, company_id, employee_id, timesheet_id, operation_id)
                REFERENCES time_tracking.timesheet (tenant_id, company_id, employee_id, id, request_id)
                ON DELETE RESTRICT;
            ALTER TABLE time_tracking.mobile_attendance_conflict_claim
                ADD CONSTRAINT fk_mobile_attendance_claim_receipt
                FOREIGN KEY (tenant_id, company_id, employee_id, operation_id)
                REFERENCES time_tracking.mobile_attendance_receipt (tenant_id, company_id, employee_id, conflict_operation_id)
                ON DELETE NO ACTION DEFERRABLE INITIALLY DEFERRED;
            """;

        // The claim exposes only four IDs in the exact current operation scope.
        internal const string ScopePolicySql = """
            REVOKE ALL ON time_tracking.mobile_attendance_conflict_claim FROM PUBLIC;
            ALTER TABLE time_tracking.mobile_attendance_conflict_claim ENABLE ROW LEVEL SECURITY;
            ALTER TABLE time_tracking.mobile_attendance_conflict_claim FORCE ROW LEVEL SECURITY;
            CREATE POLICY read_mobile_attendance_claim ON time_tracking.mobile_attendance_conflict_claim FOR SELECT TO craftos_host_runtime
                USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                   AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                   AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                   AND operation_id = nullif(current_setting('craftos.mobile_operation', true), '')::uuid
                   AND current_setting('craftos.operation', true) IN ('time_tracking.record', 'time_tracking.mobile_receipt'));
            CREATE POLICY append_mobile_attendance_claim ON time_tracking.mobile_attendance_conflict_claim FOR INSERT TO craftos_host_runtime
                WITH CHECK (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                   AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                   AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                   AND operation_id = nullif(current_setting('craftos.mobile_operation', true), '')::uuid
                   AND current_setting('craftos.operation', true) = 'time_tracking.mobile_receipt');
            GRANT SELECT (tenant_id, company_id, employee_id, operation_id),
                  INSERT (tenant_id, company_id, employee_id, operation_id)
                  ON time_tracking.mobile_attendance_conflict_claim TO craftos_host_runtime;

            REVOKE ALL ON time_tracking.mobile_attendance_receipt FROM PUBLIC;
            ALTER TABLE time_tracking.mobile_attendance_receipt ENABLE ROW LEVEL SECURITY;
            ALTER TABLE time_tracking.mobile_attendance_receipt FORCE ROW LEVEL SECURITY;
            CREATE POLICY read_mobile_attendance_receipt ON time_tracking.mobile_attendance_receipt FOR SELECT TO craftos_host_runtime
                USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                   AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                   AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                   AND operation_id = nullif(current_setting('craftos.mobile_operation', true), '')::uuid
                   AND user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                   AND membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                   AND device_id = nullif(current_setting('craftos.mobile_device', true), '')::uuid
                   AND current_setting('craftos.operation', true) = 'time_tracking.mobile_receipt');
            CREATE POLICY append_mobile_attendance_receipt ON time_tracking.mobile_attendance_receipt FOR INSERT TO craftos_host_runtime
                WITH CHECK (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                   AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                   AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                   AND operation_id = nullif(current_setting('craftos.mobile_operation', true), '')::uuid
                   AND user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                   AND membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                   AND device_id = nullif(current_setting('craftos.mobile_device', true), '')::uuid
                   AND current_setting('craftos.operation', true) = 'time_tracking.mobile_receipt');
            GRANT SELECT (tenant_id, company_id, employee_id, operation_id, user_id, membership_id,
                          device_id, capture_revision, digest, timesheet_id, conflict_operation_id),
                  INSERT (tenant_id, company_id, employee_id, operation_id, user_id, membership_id,
                          device_id, capture_revision, digest, timesheet_id)
                  ON time_tracking.mobile_attendance_receipt TO craftos_host_runtime;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mobile_attendance_conflict_claim",
                schema: "time_tracking",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mobile_attendance_conflict_claim", x => new { x.tenant_id, x.company_id, x.employee_id, x.operation_id });
                    table.CheckConstraint("ck_mobile_attendance_claim_key", "tenant_id <> '00000000-0000-0000-0000-000000000000' AND company_id <> '00000000-0000-0000-0000-000000000000' AND employee_id <> '00000000-0000-0000-0000-000000000000' AND operation_id <> '00000000-0000-0000-0000-000000000000'");
                });

            migrationBuilder.CreateTable(
                name: "mobile_attendance_receipt",
                schema: "time_tracking",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    device_id = table.Column<Guid>(type: "uuid", nullable: false),
                    capture_revision = table.Column<long>(type: "bigint", nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    timesheet_id = table.Column<Guid>(type: "uuid", nullable: true),
                    conflict_operation_id = table.Column<Guid>(type: "uuid", nullable: true, computedColumnSql: "CASE WHEN timesheet_id IS NULL THEN operation_id ELSE NULL END", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mobile_attendance_receipt", x => new { x.tenant_id, x.company_id, x.employee_id, x.operation_id });
                    table.CheckConstraint("ck_mobile_attendance_capture", "capture_revision > 0");
                    table.CheckConstraint("ck_mobile_attendance_digest", "digest ~ '^[0-9A-F]{64}$'");
                    table.CheckConstraint("ck_mobile_attendance_key", "tenant_id <> '00000000-0000-0000-0000-000000000000' AND company_id <> '00000000-0000-0000-0000-000000000000' AND employee_id <> '00000000-0000-0000-0000-000000000000' AND operation_id <> '00000000-0000-0000-0000-000000000000' AND user_id <> '00000000-0000-0000-0000-000000000000' AND membership_id <> '00000000-0000-0000-0000-000000000000' AND device_id <> '00000000-0000-0000-0000-000000000000'");
                    table.ForeignKey(
                        name: "fk_mobile_attendance_receipt_claim",
                        columns: x => new { x.tenant_id, x.company_id, x.employee_id, x.conflict_operation_id },
                        principalSchema: "time_tracking",
                        principalTable: "mobile_attendance_conflict_claim",
                        principalColumns: new[] { "tenant_id", "company_id", "employee_id", "operation_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mobile_attendance_timesheet",
                        columns: x => new { x.tenant_id, x.company_id, x.employee_id, x.timesheet_id },
                        principalSchema: "time_tracking",
                        principalTable: "timesheet",
                        principalColumns: new[] { "tenant_id", "company_id", "employee_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "uq_mobile_attendance_timesheet_request",
                schema: "time_tracking",
                table: "timesheet",
                columns: new[] { "tenant_id", "company_id", "employee_id", "id", "request_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "uq_mobile_attendance_conflict_operation",
                schema: "time_tracking",
                table: "mobile_attendance_receipt",
                columns: new[] { "tenant_id", "company_id", "employee_id", "conflict_operation_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "uq_mobile_attendance_timesheet",
                schema: "time_tracking",
                table: "mobile_attendance_receipt",
                columns: new[] { "tenant_id", "company_id", "employee_id", "timesheet_id" },
                unique: true,
                filter: "timesheet_id IS NOT NULL");
            migrationBuilder.Sql(BindingConstraintsSql);
            migrationBuilder.Sql(ScopePolicySql);
            migrationBuilder.Sql("""
                -- Pin catalog definitions from these statements in the trusted migration.
                -- The function compares immutable definitions, not a mutable baseline table.
                DO $mobile_attendance_contract$
                DECLARE
                    old_path text := current_setting('search_path');
                    expected_policies jsonb;
                    expected_columns jsonb;
                    expected_constraints jsonb;
                    expected_indexes jsonb;
                    policy_query text := $policy_snapshot$
                        SELECT jsonb_agg(jsonb_build_object(
                            'table',c.relname,'name',p.polname,'command',p.polcmd::text,
                            'permissive',p.polpermissive,'roles',(
                                SELECT jsonb_agg(CASE WHEN r=0 THEN 'PUBLIC' ELSE pg_get_userbyid(r)::text END
                                    ORDER BY CASE WHEN r=0 THEN 'PUBLIC' ELSE pg_get_userbyid(r)::text END COLLATE "C")
                                FROM unnest(p.polroles) AS role_ids(r)),
                            'using',pg_get_expr(p.polqual,p.polrelid,false),
                            'with_check',pg_get_expr(p.polwithcheck,p.polrelid,false))
                            ORDER BY c.relname COLLATE "C",p.polname COLLATE "C")
                        FROM pg_policy p JOIN pg_class c ON c.oid=p.polrelid
                        WHERE c.relnamespace='time_tracking'::regnamespace
                          AND c.relname IN ('mobile_attendance_conflict_claim','mobile_attendance_receipt')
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
                          AND (c.relname IN ('mobile_attendance_conflict_claim','mobile_attendance_receipt')
                               OR (c.relname='timesheet' AND a.attname='request_id'))
                    $column_snapshot$;
                    constraint_query text := $constraint_snapshot$
                        SELECT jsonb_agg(jsonb_build_object('table',r.relname,'name',c.conname,'type',c.contype::text,
                            'definition',pg_get_constraintdef(c.oid,false),'validated',c.convalidated,
                            'enforced',c.conenforced,'deferrable',c.condeferrable,'deferred',c.condeferred)
                            ORDER BY r.relname COLLATE "C",c.conname COLLATE "C")
                        FROM pg_constraint c JOIN pg_class r ON r.oid=c.conrelid
                        WHERE r.relnamespace='time_tracking'::regnamespace
                          AND r.relname IN ('mobile_attendance_conflict_claim','mobile_attendance_receipt')
                    $constraint_snapshot$;
                    index_query text := $index_snapshot$
                        SELECT jsonb_agg(jsonb_build_object('table',r.relname,'name',c.relname,
                            'definition',pg_get_indexdef(i.indexrelid,0,false),'unique',i.indisunique,
                            'primary',i.indisprimary,'valid',i.indisvalid,'ready',i.indisready,'live',i.indislive,
                            'nulls_not_distinct',i.indnullsnotdistinct)
                            ORDER BY r.relname COLLATE "C",c.relname COLLATE "C")
                        FROM pg_index i JOIN pg_class c ON c.oid=i.indexrelid JOIN pg_class r ON r.oid=i.indrelid
                        WHERE r.relnamespace='time_tracking'::regnamespace
                          AND (r.relname IN ('mobile_attendance_conflict_claim','mobile_attendance_receipt')
                               OR (r.relname='timesheet' AND c.relname='uq_mobile_attendance_timesheet_request'))
                    $index_snapshot$;
                BEGIN
                    PERFORM set_config('search_path','pg_catalog',true);
                    IF NOT coalesce((SELECT count(*)=4 AND bool_and(p.polpermissive
                        AND p.polroles=ARRAY[to_regrole('craftos_host_runtime')::oid]
                        AND CASE p.polname
                            WHEN 'read_mobile_attendance_claim' THEN c.relname='mobile_attendance_conflict_claim'
                                AND p.polcmd='r' AND p.polqual IS NOT NULL AND p.polwithcheck IS NULL
                            WHEN 'append_mobile_attendance_claim' THEN c.relname='mobile_attendance_conflict_claim'
                                AND p.polcmd='a' AND p.polqual IS NULL AND p.polwithcheck IS NOT NULL
                            WHEN 'read_mobile_attendance_receipt' THEN c.relname='mobile_attendance_receipt'
                                AND p.polcmd='r' AND p.polqual IS NOT NULL AND p.polwithcheck IS NULL
                            WHEN 'append_mobile_attendance_receipt' THEN c.relname='mobile_attendance_receipt'
                                AND p.polcmd='a' AND p.polqual IS NULL AND p.polwithcheck IS NOT NULL
                            ELSE false END)
                        FROM pg_policy p JOIN pg_class c ON c.oid=p.polrelid
                        WHERE c.relnamespace='time_tracking'::regnamespace
                          AND c.relname IN ('mobile_attendance_conflict_claim','mobile_attendance_receipt')),false)
                    THEN RAISE EXCEPTION 'Invalid mobile attendance policy contract'; END IF;
                    IF NOT coalesce((SELECT NOT attnotnull FROM pg_attribute
                        WHERE attrelid='time_tracking.timesheet'::regclass AND attname='request_id' AND NOT attisdropped),false)
                       OR NOT coalesce((SELECT attgenerated='s' AND NOT attnotnull FROM pg_attribute
                        WHERE attrelid='time_tracking.mobile_attendance_receipt'::regclass
                          AND attname='conflict_operation_id' AND NOT attisdropped),false)
                       OR NOT coalesce((SELECT i.indisunique AND i.indisvalid AND i.indpred IS NULL
                        FROM pg_index i JOIN pg_class c ON c.oid=i.indexrelid
                        WHERE i.indrelid='time_tracking.timesheet'::regclass AND c.relname='uq_mobile_attendance_timesheet_request'),false)
                       OR NOT coalesce((SELECT c.contype='f' AND c.convalidated AND NOT c.condeferrable
                        FROM pg_constraint c WHERE c.conrelid='time_tracking.mobile_attendance_receipt'::regclass
                          AND c.conname='fk_mobile_attendance_timesheet_request'),false)
                       OR NOT coalesce((SELECT c.contype='f' AND c.convalidated AND c.condeferrable AND c.condeferred
                        FROM pg_constraint c WHERE c.conrelid='time_tracking.mobile_attendance_conflict_claim'::regclass
                          AND c.conname='fk_mobile_attendance_claim_receipt'),false)
                    THEN RAISE EXCEPTION 'Invalid mobile attendance binding contract'; END IF;
                    EXECUTE policy_query INTO STRICT expected_policies;
                    EXECUTE column_query INTO STRICT expected_columns;
                    EXECUTE constraint_query INTO STRICT expected_constraints;
                    EXECUTE index_query INTO STRICT expected_indexes;
                    EXECUTE format($readiness$
                        CREATE FUNCTION time_tracking.mobile_attendance_grants_ok() RETURNS boolean
                        LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog
                        RETURN (
                            SELECT count(*)=15 AND coalesce(bool_and(
                                c.relkind='r' AND c.relowner=to_regrole('craftos_time_tracking_owner')
                                AND c.relrowsecurity AND c.relforcerowsecurity
                                AND CASE c.relname WHEN 'mobile_attendance_conflict_claim' THEN a.attname IN
                                        ('tenant_id','company_id','employee_id','operation_id')
                                    WHEN 'mobile_attendance_receipt' THEN a.attname IN
                                        ('tenant_id','company_id','employee_id','operation_id','user_id','membership_id',
                                         'device_id','capture_revision','digest','timesheet_id','conflict_operation_id')
                                    ELSE false END
                                AND has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'SELECT')
                                AND has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'INSERT') =
                                    (a.attname <> 'conflict_operation_id')
                                AND NOT has_table_privilege('craftos_host_runtime',c.oid,
                                    'SELECT,INSERT,UPDATE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE')
                                AND NOT has_column_privilege('craftos_host_runtime',c.oid,a.attnum,
                                    'REFERENCES,UPDATE,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                                AND NOT EXISTS (SELECT 1 FROM aclexplode(coalesce(c.relacl,acldefault('r',c.relowner))) acl WHERE acl.grantee=0)
                                AND NOT EXISTS (SELECT 1 FROM aclexplode(coalesce(a.attacl,'{}'::aclitem[])) acl WHERE acl.grantee=0)),false)
                            FROM pg_class c JOIN pg_attribute a ON c.oid=a.attrelid
                            WHERE c.relnamespace='time_tracking'::regnamespace
                              AND c.relname IN ('mobile_attendance_conflict_claim','mobile_attendance_receipt')
                              AND a.attnum>0 AND NOT a.attisdropped)
                        AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
                        AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
                        AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
                        AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
                    $readiness$,policy_query,expected_policies::text,column_query,expected_columns::text,
                                constraint_query,expected_constraints::text,index_query,expected_indexes::text);
                    PERFORM set_config('search_path',old_path,true);
                END $mobile_attendance_contract$;
                REVOKE ALL ON FUNCTION time_tracking.mobile_attendance_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION time_tracking.mobile_attendance_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Mobile Anwesenheitsquittungen und Konfliktreservierungen müssen erhalten bleiben.");
    }
}

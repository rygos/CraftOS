using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Projects.Migrations
{
    /// <inheritdoc />
    public partial class ProjectsPeriodReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "inbox_position",
                schema: "projects",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    series_id = table.Column<Guid>(type: "uuid", nullable: false),
                    binding = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    previous_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inbox_position", x => new { x.tenant_id, x.company_id, x.message_id });
                    table.UniqueConstraint("ak_inbox_series", x => new { x.tenant_id, x.company_id, x.series_id, x.message_id });
                    table.CheckConstraint("ck_inbox_ids", "'00000000-0000-0000-0000-000000000000'::uuid NOT IN (tenant_id, company_id, series_id, message_id)");
                    table.CheckConstraint("ck_inbox_version", "version > 0 AND (previous_id IS NULL) = (series_id = message_id) AND (previous_id IS NULL OR (version > 1 AND previous_id <> message_id))");
                    table.ForeignKey(
                        name: "fk_inbox_previous",
                        columns: x => new { x.tenant_id, x.company_id, x.series_id, x.previous_id },
                        principalSchema: "projects",
                        principalTable: "inbox_position",
                        principalColumns: new[] { "tenant_id", "company_id", "series_id", "message_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "period_receipt",
                schema: "projects",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    receipt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    received_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    month = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    lines = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_period_receipt", x => new { x.tenant_id, x.company_id, x.period_id });
                    table.CheckConstraint("ck_receipt_ids", "'00000000-0000-0000-0000-000000000000'::uuid NOT IN (branch_id, receipt_id, actor_id, membership_id)");
                    table.CheckConstraint("ck_receipt_lines", "jsonb_typeof(lines) = 'array'");
                    table.CheckConstraint("ck_receipt_month", "month ~ '^[0-9]{4}-(0[1-9]|1[0-2])$'");
                    table.ForeignKey(
                        name: "fk_receipt_position",
                        columns: x => new { x.tenant_id, x.company_id, x.period_id },
                        principalSchema: "projects",
                        principalTable: "inbox_position",
                        principalColumns: new[] { "tenant_id", "company_id", "message_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_inbox_previous",
                schema: "projects",
                table: "inbox_position",
                columns: new[] { "tenant_id", "company_id", "series_id", "previous_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_inbox_version",
                schema: "projects",
                table: "inbox_position",
                columns: new[] { "tenant_id", "company_id", "series_id", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_receipt_id",
                schema: "projects",
                table: "period_receipt",
                columns: new[] { "tenant_id", "company_id", "receipt_id" },
                unique: true);

            migrationBuilder.Sql("""
                REVOKE ALL ON projects.inbox_position, projects.period_receipt FROM PUBLIC;
                GRANT SELECT (tenant_id, company_id, message_id, series_id, version, previous_id, binding),
                      INSERT (tenant_id, company_id, message_id, series_id, version, previous_id, binding)
                    ON projects.inbox_position TO craftos_host_runtime;
                GRANT SELECT (tenant_id, company_id, branch_id, period_id, receipt_id, received_at, month, lines),
                      INSERT (tenant_id, company_id, branch_id, period_id, receipt_id, received_at, month, lines,
                              actor_id, membership_id)
                    ON projects.period_receipt TO craftos_host_runtime;
                ALTER TABLE projects.inbox_position ENABLE ROW LEVEL SECURITY;
                ALTER TABLE projects.inbox_position FORCE ROW LEVEL SECURITY;
                ALTER TABLE projects.period_receipt ENABLE ROW LEVEL SECURITY;
                ALTER TABLE projects.period_receipt FORCE ROW LEVEL SECURITY;

                -- Only the opaque sequence is stable across a change of branch. The
                -- historical payload itself is never readable through that sequence.
                CREATE POLICY inbox_scope ON projects.inbox_position AS RESTRICTIVE TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'projects.period_receive'
                        AND tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                        AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                        AND series_id = nullif(current_setting('craftos.series_id', true), '')::uuid
                        AND nullif(current_setting('craftos.branch_id', true), '')::uuid IS NOT NULL
                        AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                        AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL);
                CREATE POLICY inbox_read ON projects.inbox_position FOR SELECT TO craftos_host_runtime
                    USING (nullif(current_setting('craftos.message_id', true), '')::uuid IS NOT NULL);
                CREATE POLICY inbox_append ON projects.inbox_position FOR INSERT TO craftos_host_runtime
                    WITH CHECK (message_id = nullif(current_setting('craftos.message_id', true), '')::uuid);

                CREATE POLICY receipt_scope ON projects.period_receipt AS RESTRICTIVE TO craftos_host_runtime
                    USING (branch_id = nullif(current_setting('craftos.branch_id', true), '')::uuid
                        AND tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                        AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                        AND period_id = nullif(current_setting('craftos.message_id', true), '')::uuid
                        AND EXISTS (SELECT 1 FROM projects.inbox_position p WHERE p.tenant_id = period_receipt.tenant_id
                                    AND p.company_id = period_receipt.company_id AND p.message_id = period_receipt.period_id));
                CREATE POLICY receipt_read ON projects.period_receipt FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'projects.period_receive');
                CREATE POLICY receipt_append ON projects.period_receipt FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                        AND membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid);

                CREATE FUNCTION projects.period_receipt_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 2 AND bool_and(
                        c.relowner = to_regrole('craftos_projects_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid,
                            'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = CASE c.relname WHEN 'inbox_position' THEN 7 ELSE 10 END
                                AND bool_and(has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'INSERT')
                                    AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'SELECT') =
                                        (a.attname NOT IN ('actor_id', 'membership_id')))
                             FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped)
                        AND (SELECT count(*) = 3
                              AND count(*) FILTER (WHERE NOT p.polpermissive AND p.polcmd = '*') = 1
                              AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'r') = 1
                              AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'a') = 1
                              AND bool_and(p.polroles = ARRAY[to_regrole('craftos_host_runtime')::oid])
                             FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'projects'::regnamespace
                        AND c.relname IN ('inbox_position', 'period_receipt'));
                REVOKE ALL ON FUNCTION projects.period_receipt_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION projects.period_receipt_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Empfangene Monatsstände und Quittungen müssen erhalten bleiben.");
    }
}

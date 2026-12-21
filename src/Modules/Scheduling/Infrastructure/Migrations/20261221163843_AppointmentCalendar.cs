using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Scheduling.Migrations
{
    /// <inheritdoc />
    public partial class AppointmentCalendar : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "scheduling");

            migrationBuilder.CreateTable(
                name: "appointment",
                schema: "scheduling",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    series_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    count = table.Column<int>(type: "integer", nullable: false),
                    every_weeks = table.Column<int>(type: "integer", nullable: false),
                    original_day = table.Column<DateOnly>(type: "date", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: true),
                    private_member_id = table.Column<Guid>(type: "uuid", nullable: true),
                    start_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    end_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    cancelled = table.Column<bool>(type: "boolean", nullable: false),
                    content = table.Column<string>(type: "jsonb", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_appointment", x => new { x.tenant_id, x.company_id, x.id, x.revision });
                    table.CheckConstraint("ck_appointment", "revision > 0 AND start_utc < end_utc AND position BETWEEN 1 AND count AND count BETWEEN 1 AND 52 AND every_weeks BETWEEN 1 AND 4 AND (private_member_id IS NULL OR employee_id IS NOT NULL)");
                });

            migrationBuilder.CreateTable(
                name: "test_envelope",
                schema: "scheduling",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    appointment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    destination = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    message = table.Column<string>(type: "character varying(350)", maxLength: 350, nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_test_envelope", x => new { x.tenant_id, x.company_id, x.appointment_id, x.revision });
                    table.CheckConstraint("ck_test_envelope", "kind IN ('confirmation','change','cancellation') AND status IN ('delivered','disabled','blocked','failed') AND (status = 'delivered') = (message IS NOT NULL AND destination IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_envelope_appointment",
                        columns: x => new { x.tenant_id, x.company_id, x.appointment_id, x.revision },
                        principalSchema: "scheduling",
                        principalTable: "appointment",
                        principalColumns: new[] { "tenant_id", "company_id", "id", "revision" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_appointment_start",
                schema: "scheduling",
                table: "appointment",
                columns: new[] { "tenant_id", "company_id", "start_utc" });

            migrationBuilder.CreateIndex(
                name: "ux_appointment_occurrence",
                schema: "scheduling",
                table: "appointment",
                columns: new[] { "tenant_id", "company_id", "series_id", "position", "revision" },
                unique: true);

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON scheduling.appointment TO craftos_host_runtime;
                ALTER TABLE scheduling.appointment ENABLE ROW LEVEL SECURITY;
                ALTER TABLE scheduling.appointment FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON scheduling.appointment AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON scheduling.appointment FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('scheduling.read', 'scheduling.edit'));
                CREATE POLICY authorized_append ON scheduling.appointment FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('scheduling.edit'));

                GRANT SELECT, INSERT ON scheduling.test_envelope TO craftos_host_runtime;
                ALTER TABLE scheduling.test_envelope ENABLE ROW LEVEL SECURITY;
                ALTER TABLE scheduling.test_envelope FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON scheduling.test_envelope AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON scheduling.test_envelope FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('scheduling.read', 'scheduling.edit'));
                CREATE POLICY authorized_append ON scheduling.test_envelope FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('scheduling.edit'));

                CREATE FUNCTION scheduling.calendar_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 2 AND bool_and(
                        c.relowner = to_regrole('craftos_scheduling_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'scheduling'::regnamespace
                        AND c.relname IN ('appointment', 'test_envelope'));
                REVOKE ALL ON FUNCTION scheduling.calendar_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION scheduling.calendar_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION scheduling.calendar_grants_ok();");
            migrationBuilder.DropTable(
                name: "test_envelope",
                schema: "scheduling");

            migrationBuilder.DropTable(
                name: "appointment",
                schema: "scheduling");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Scheduling.Migrations
{
    /// <inheritdoc />
    public partial class ResourcePlanning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "allocation",
                schema: "scheduling",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    appointment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    members = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    content = table.Column<string>(type: "jsonb", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_allocation", x => new { x.tenant_id, x.company_id, x.appointment_id, x.revision });
                    table.CheckConstraint("ck_allocation", "revision > 0 AND cardinality(members) > 0");
                    table.ForeignKey(
                        name: "fk_allocation_appointment",
                        columns: x => new { x.tenant_id, x.company_id, x.appointment_id, x.revision },
                        principalSchema: "scheduling",
                        principalTable: "appointment",
                        principalColumns: new[] { "tenant_id", "company_id", "id", "revision" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "resource_pool",
                schema: "scheduling",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    capacity = table.Column<int>(type: "integer", nullable: false),
                    shared_with = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_resource_pool", x => new { x.tenant_id, x.company_id, x.id, x.revision });
                    table.CheckConstraint("ck_resource_pool", "revision > 0 AND capacity BETWEEN 1 AND 999 AND kind IN ('vehicle','tool','other') AND (kind <> 'vehicle' OR capacity = 1) AND NOT company_id = ANY(shared_with)");
                });

            migrationBuilder.CreateTable(
                name: "weather_report",
                schema: "scheduling",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    start_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    end_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    issued_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    rain = table.Column<bool>(type: "boolean", nullable: false),
                    wind = table.Column<int>(type: "integer", nullable: false),
                    temperature = table.Column<int>(type: "integer", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_weather_report", x => new { x.tenant_id, x.company_id, x.id });
                    table.CheckConstraint("ck_weather_report", "start_utc < end_utc AND issued_utc <= occurred_at AND wind BETWEEN 0 AND 300 AND temperature BETWEEN -80 AND 70");
                });

            migrationBuilder.CreateTable(
                name: "resource_use",
                schema: "scheduling",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    appointment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    resource_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    start_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    end_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    cancelled = table.Column<bool>(type: "boolean", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_resource_use", x => new { x.tenant_id, x.company_id, x.appointment_id, x.revision, x.resource_id });
                    table.CheckConstraint("ck_resource_use", "revision > 0 AND start_utc < end_utc AND quantity BETWEEN 1 AND 999");
                    table.ForeignKey(
                        name: "fk_use_allocation",
                        columns: x => new { x.tenant_id, x.company_id, x.appointment_id, x.revision },
                        principalSchema: "scheduling",
                        principalTable: "allocation",
                        principalColumns: new[] { "tenant_id", "company_id", "appointment_id", "revision" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_resource_id",
                schema: "scheduling",
                table: "resource_pool",
                columns: new[] { "tenant_id", "id", "revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_use_resource",
                schema: "scheduling",
                table: "resource_use",
                columns: new[] { "tenant_id", "resource_id", "start_utc" });

            migrationBuilder.CreateIndex(
                name: "ix_weather_start",
                schema: "scheduling",
                table: "weather_report",
                columns: new[] { "tenant_id", "company_id", "branch_id", "start_utc" });

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON scheduling.resource_pool TO craftos_host_runtime;
                ALTER TABLE scheduling.resource_pool ENABLE ROW LEVEL SECURITY;
                ALTER TABLE scheduling.resource_pool FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON scheduling.resource_pool AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.company_id', true), '')::uuid IS NOT NULL
                       AND (company_id = nullif(current_setting('craftos.company_id', true), '')::uuid OR company_id = ANY (string_to_array(nullif(current_setting('craftos.resource_firms', true), ''), ',')::uuid[])));
                CREATE POLICY authorized_read ON scheduling.resource_pool FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('scheduling.read', 'scheduling.edit'));
                CREATE POLICY authorized_append ON scheduling.resource_pool FOR INSERT TO craftos_host_runtime
                    WITH CHECK (company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('scheduling.edit'));

                GRANT SELECT, INSERT ON scheduling.allocation TO craftos_host_runtime;
                ALTER TABLE scheduling.allocation ENABLE ROW LEVEL SECURITY;
                ALTER TABLE scheduling.allocation FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON scheduling.allocation AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON scheduling.allocation FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('scheduling.read', 'scheduling.edit'));
                CREATE POLICY authorized_append ON scheduling.allocation FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('scheduling.edit'));

                GRANT SELECT, INSERT ON scheduling.resource_use TO craftos_host_runtime;
                ALTER TABLE scheduling.resource_use ENABLE ROW LEVEL SECURITY;
                ALTER TABLE scheduling.resource_use FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON scheduling.resource_use AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.company_id', true), '')::uuid IS NOT NULL
                       AND (company_id = nullif(current_setting('craftos.company_id', true), '')::uuid OR owner_id = ANY (string_to_array(nullif(current_setting('craftos.resource_firms', true), ''), ',')::uuid[])));
                CREATE POLICY authorized_read ON scheduling.resource_use FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('scheduling.read', 'scheduling.edit'));
                CREATE POLICY authorized_append ON scheduling.resource_use FOR INSERT TO craftos_host_runtime
                    WITH CHECK (company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('scheduling.edit'));

                GRANT SELECT, INSERT ON scheduling.weather_report TO craftos_host_runtime;
                ALTER TABLE scheduling.weather_report ENABLE ROW LEVEL SECURITY;
                ALTER TABLE scheduling.weather_report FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON scheduling.weather_report AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON scheduling.weather_report FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('scheduling.read', 'scheduling.edit'));
                CREATE POLICY authorized_append ON scheduling.weather_report FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('scheduling.edit'));

                CREATE FUNCTION scheduling.resources_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 4 AND bool_and(
                        c.relowner = to_regrole('craftos_scheduling_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'scheduling'::regnamespace
                        AND c.relname IN ('resource_pool', 'allocation', 'resource_use', 'weather_report'));
                REVOKE ALL ON FUNCTION scheduling.resources_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION scheduling.resources_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION scheduling.resources_grants_ok();");
            migrationBuilder.DropTable(
                name: "resource_pool",
                schema: "scheduling");

            migrationBuilder.DropTable(
                name: "resource_use",
                schema: "scheduling");

            migrationBuilder.DropTable(
                name: "weather_report",
                schema: "scheduling");

            migrationBuilder.DropTable(
                name: "allocation",
                schema: "scheduling");
        }
    }
}

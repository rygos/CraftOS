using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftOS.Scheduling.Migrations;

// SQL-only, no change to EF's mapped appointment model. The live secret is replaced, never versioned.
[DbContext(typeof(SchedulingDbContext))]
[Migration("20261223071500_DedicatedCalendars")]
public sealed class DedicatedCalendars : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE scheduling.calendar_link (
                tenant_id uuid NOT NULL, company_id uuid NOT NULL, connection_id uuid NOT NULL,
                membership_id uuid NOT NULL, actor_id uuid NOT NULL,
                provider text NOT NULL CHECK (provider IN ('outlook','google')),
                destination text NOT NULL UNIQUE CHECK (destination ~ '^[0-9a-f]{64}$'),
                binding text NOT NULL CHECK (binding ~ '^[0-9a-f]{64}$'),
                vault bytea CHECK (octet_length(vault) BETWEEN 29 AND 32768),
                state jsonb NOT NULL CHECK (jsonb_typeof(state) = 'object' AND state ? 'Generation'),
                PRIMARY KEY (tenant_id,company_id,connection_id),
                UNIQUE (tenant_id,company_id,provider),
                UNIQUE (tenant_id,company_id,connection_id,membership_id,actor_id)
            );
            CREATE TABLE scheduling.calendar_outbox (
                tenant_id uuid NOT NULL, company_id uuid NOT NULL, connection_id uuid NOT NULL,
                membership_id uuid NOT NULL, actor_id uuid NOT NULL,
                ticket uuid NOT NULL, appointment_id uuid NOT NULL, revision bigint NOT NULL,
                delivery jsonb NOT NULL CHECK (jsonb_typeof(delivery) = 'object' AND delivery ?& ARRAY['Status','Ticket','Appointment','Revision']
                    AND jsonb_typeof(delivery->'Status')='string' AND jsonb_typeof(delivery->'Ticket')='string'
                    AND jsonb_typeof(delivery->'Appointment')='string' AND jsonb_typeof(delivery->'Revision')='number'
                    AND delivery->>'Status' IN ('pending','uncertain','delivered','conflict','reviewed')
                    AND delivery->>'Ticket' = ticket::text AND delivery->>'Appointment' = appointment_id::text
                    AND (delivery->>'Revision')::bigint = revision),
                PRIMARY KEY (tenant_id,company_id,connection_id,ticket),
                UNIQUE (tenant_id,company_id,connection_id,appointment_id),
                FOREIGN KEY (tenant_id,company_id,connection_id,membership_id,actor_id)
                    REFERENCES scheduling.calendar_link (tenant_id,company_id,connection_id,membership_id,actor_id),
                FOREIGN KEY (tenant_id,company_id,appointment_id,revision)
                    REFERENCES scheduling.appointment (tenant_id,company_id,id,revision)
            );
            CREATE UNIQUE INDEX ux_calendar_remote ON scheduling.calendar_outbox
                (tenant_id,company_id,connection_id,(delivery->>'ExternalId'))
                WHERE delivery->>'ExternalId' IS NOT NULL;
            REVOKE ALL ON scheduling.calendar_link, scheduling.calendar_outbox FROM PUBLIC;
            GRANT SELECT, INSERT, UPDATE (vault,state) ON scheduling.calendar_link TO craftos_host_runtime;
            GRANT SELECT, INSERT, UPDATE (delivery) ON scheduling.calendar_outbox TO craftos_host_runtime;
            """);
        foreach (var table in new[] { "calendar_link", "calendar_outbox" })
        {
            migrationBuilder.Sql($"""
                ALTER TABLE scheduling.{table} ENABLE ROW LEVEL SECURITY;
                ALTER TABLE scheduling.{table} FORCE ROW LEVEL SECURITY;
                CREATE POLICY scope ON scheduling.{table} AS RESTRICTIVE TO craftos_host_runtime USING (
                    tenant_id = nullif(current_setting('craftos.tenant_id', true),'')::uuid AND
                    company_id = nullif(current_setting('craftos.company_id', true),'')::uuid AND
                    actor_id = nullif(current_setting('craftos.actor_id', true),'')::uuid AND
                    membership_id = nullif(current_setting('craftos.membership_id', true),'')::uuid AND
                    connection_id = nullif(current_setting('craftos.calendar_connection', true),'')::uuid);
                CREATE POLICY read ON scheduling.{table} FOR SELECT TO craftos_host_runtime USING (
                    current_setting('craftos.operation', true) IN ('scheduling.calendar.read','scheduling.calendar.write'));
                CREATE POLICY append ON scheduling.{table} FOR INSERT TO craftos_host_runtime WITH CHECK (
                    current_setting('craftos.operation', true) = 'scheduling.calendar.write');
                CREATE POLICY change ON scheduling.{table} FOR UPDATE TO craftos_host_runtime USING (
                    current_setting('craftos.operation', true) = 'scheduling.calendar.write');
                """);
        }
        // Keep the existing readiness and bootstrap entry point, including its original checks.
        migrationBuilder.Sql("""
            ALTER FUNCTION scheduling.calendar_grants_ok() RENAME TO appointment_grants_ok;
            CREATE FUNCTION scheduling.calendar_grants_ok() RETURNS boolean
            LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
            RETURN scheduling.appointment_grants_ok() AND (
                SELECT count(*) = 2 AND bool_and(
                    c.relowner = to_regrole('craftos_scheduling_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                    AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                    AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                    AND NOT has_table_privilege('craftos_host_runtime', c.oid,
                        'UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                    AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                        'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                    AND (SELECT bool_and(has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE')
                                       = (a.attname IN ('state','vault','delivery')))
                         FROM pg_attribute a WHERE a.attrelid=c.oid AND a.attnum>0 AND NOT a.attisdropped)
                    AND (SELECT count(*)=4 AND count(*) FILTER (WHERE NOT p.polpermissive)=1
                         FROM pg_policy p WHERE p.polrelid=c.oid))
                FROM pg_class c WHERE c.relnamespace='scheduling'::regnamespace
                    AND c.relname IN ('calendar_link','calendar_outbox'));
            REVOKE ALL ON FUNCTION scheduling.calendar_grants_ok() FROM PUBLIC;
            GRANT EXECUTE ON FUNCTION scheduling.calendar_grants_ok() TO craftos_host_runtime;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP FUNCTION scheduling.calendar_grants_ok();
        ALTER FUNCTION scheduling.appointment_grants_ok() RENAME TO calendar_grants_ok;
        DROP TABLE scheduling.calendar_outbox, scheduling.calendar_link;
        """);
}

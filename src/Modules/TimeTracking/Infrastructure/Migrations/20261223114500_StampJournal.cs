using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftOS.TimeTracking.Infrastructure.Migrations;

// A private SQL journal; no EF entities or changes to the shared model snapshot.
// The subsequent adapter must establish the exact caller/subject binding under
// the personnel lock before invoking the internal journal service.
[DbContext(typeof(TimeTrackingDbContext))]
[Migration("20261223114500_StampJournal")]
public sealed class StampJournal : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE time_tracking.stamp_case (
            tenant_id uuid NOT NULL, company_id uuid NOT NULL, employee_id uuid NOT NULL,
            id uuid NOT NULL, branch_id uuid NOT NULL, actor_id uuid NOT NULL, membership_id uuid NOT NULL,
            PRIMARY KEY (tenant_id,company_id,employee_id,id),
            UNIQUE (tenant_id,company_id,employee_id,id,branch_id),
            CHECK ('00000000-0000-0000-0000-000000000000'::uuid NOT IN
                (tenant_id,company_id,employee_id,id,branch_id,actor_id,membership_id))
        );
        CREATE TABLE time_tracking.stamp_event (
            tenant_id uuid NOT NULL, company_id uuid NOT NULL, employee_id uuid NOT NULL,
            case_id uuid NOT NULL, branch_id uuid NOT NULL, id uuid NOT NULL,
            action integer NOT NULL CHECK (action BETWEEN 1 AND 4),
            utc_ticks bigint NOT NULL CHECK (utc_ticks BETWEEN 1 AND 3155378975999999999),
            channel integer NOT NULL CHECK (channel IN (1,2)),
            source_id uuid NOT NULL, source_revision bigint NOT NULL CHECK (source_revision > 0),
            card_assignment_id uuid, card_revision bigint,
            PRIMARY KEY (tenant_id,company_id,employee_id,id),
            FOREIGN KEY (tenant_id,company_id,employee_id,case_id,branch_id)
                REFERENCES time_tracking.stamp_case (tenant_id,company_id,employee_id,id,branch_id),
            CHECK ('00000000-0000-0000-0000-000000000000'::uuid NOT IN (id,source_id)),
            CHECK ((channel=1 AND card_assignment_id IS NULL AND card_revision IS NULL)
                 OR (channel=2 AND card_assignment_id IS NOT NULL AND
                     card_assignment_id <> '00000000-0000-0000-0000-000000000000'::uuid
                     AND card_revision IS NOT NULL AND card_revision > 0))
        );
        CREATE INDEX ix_stamp_case_events ON time_tracking.stamp_event
            (tenant_id,company_id,employee_id,case_id,utc_ticks,id);
        CREATE TABLE time_tracking.stamp_resolution (
            tenant_id uuid NOT NULL, company_id uuid NOT NULL, employee_id uuid NOT NULL,
            case_id uuid NOT NULL, branch_id uuid NOT NULL, request_id uuid NOT NULL, receipt_id uuid NOT NULL,
            shift_id uuid, manifest uuid[],
            PRIMARY KEY (tenant_id,company_id,employee_id,case_id),
            UNIQUE (tenant_id,company_id,employee_id,request_id),
            UNIQUE (tenant_id,company_id,employee_id,receipt_id),
            UNIQUE (tenant_id,company_id,employee_id,shift_id),
            FOREIGN KEY (tenant_id,company_id,employee_id,case_id,branch_id)
                REFERENCES time_tracking.stamp_case (tenant_id,company_id,employee_id,id,branch_id),
            FOREIGN KEY (tenant_id,company_id,employee_id,shift_id)
                REFERENCES time_tracking.timesheet (tenant_id,company_id,employee_id,id),
            CHECK ('00000000-0000-0000-0000-000000000000'::uuid NOT IN (request_id,receipt_id)),
            CHECK ((shift_id IS NULL AND manifest IS NULL) OR
                (shift_id IS NOT NULL AND manifest IS NOT NULL AND cardinality(manifest) BETWEEN 2 AND 1024
                 AND array_position(manifest,NULL) IS NULL))
        );
        REVOKE ALL ON time_tracking.stamp_case,time_tracking.stamp_event,time_tracking.stamp_resolution FROM PUBLIC;
        GRANT SELECT (tenant_id,company_id,employee_id,id,branch_id,actor_id,membership_id),
            INSERT (tenant_id,company_id,employee_id,id,branch_id,actor_id,membership_id)
            ON time_tracking.stamp_case TO craftos_host_runtime;
        GRANT SELECT (tenant_id,company_id,employee_id,case_id,branch_id,id,action,utc_ticks,channel,source_id,source_revision,card_assignment_id,card_revision),
            INSERT (tenant_id,company_id,employee_id,case_id,branch_id,id,action,utc_ticks,channel,source_id,source_revision,card_assignment_id,card_revision)
            ON time_tracking.stamp_event TO craftos_host_runtime;
        GRANT SELECT (tenant_id,company_id,employee_id,case_id,branch_id,request_id,receipt_id,shift_id,manifest),
            INSERT (tenant_id,company_id,employee_id,case_id,branch_id,request_id,receipt_id,shift_id,manifest)
            ON time_tracking.stamp_resolution TO craftos_host_runtime;
        DO $journal$
        DECLARE name text;
        BEGIN
            FOREACH name IN ARRAY ARRAY['stamp_case','stamp_event','stamp_resolution'] LOOP
                EXECUTE format('ALTER TABLE time_tracking.%I ENABLE ROW LEVEL SECURITY',name);
                EXECUTE format('ALTER TABLE time_tracking.%I FORCE ROW LEVEL SECURITY',name);
                EXECUTE format($policy$
                    CREATE POLICY own_stamp_read ON time_tracking.%I FOR SELECT TO craftos_host_runtime
                    USING (tenant_id=nullif(current_setting('craftos.tenant_id',true),'')::uuid
                        AND company_id=nullif(current_setting('craftos.company_id',true),'')::uuid
                        AND employee_id=nullif(current_setting('craftos.employee_id',true),'')::uuid
                        AND nullif(current_setting('craftos.actor_id',true),'')::uuid IS NOT NULL
                        AND nullif(current_setting('craftos.membership_id',true),'')::uuid IS NOT NULL
                        AND current_setting('craftos.operation',true) IN ('time_tracking.stamp','time_tracking.period_self'))
                    $policy$,name);
                EXECUTE format($policy$
                    CREATE POLICY own_stamp_append ON time_tracking.%I FOR INSERT TO craftos_host_runtime
                    WITH CHECK (tenant_id=nullif(current_setting('craftos.tenant_id',true),'')::uuid
                        AND company_id=nullif(current_setting('craftos.company_id',true),'')::uuid
                        AND employee_id=nullif(current_setting('craftos.employee_id',true),'')::uuid
                        AND branch_id=nullif(current_setting('craftos.branch_id',true),'')::uuid
                        AND nullif(current_setting('craftos.actor_id',true),'')::uuid IS NOT NULL
                        AND nullif(current_setting('craftos.membership_id',true),'')::uuid IS NOT NULL
                        AND current_setting('craftos.operation',true)='time_tracking.stamp')
                    $policy$,name);
            END LOOP;
        END $journal$;
        CREATE POLICY stamp_case_actor ON time_tracking.stamp_case AS RESTRICTIVE
            FOR INSERT TO craftos_host_runtime
            WITH CHECK (actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid
                AND membership_id=nullif(current_setting('craftos.membership_id',true),'')::uuid);
        CREATE POLICY stamp_event_actor ON time_tracking.stamp_event AS RESTRICTIVE
            FOR INSERT TO craftos_host_runtime
            WITH CHECK (EXISTS (SELECT 1 FROM time_tracking.stamp_case c
                WHERE c.tenant_id=stamp_event.tenant_id AND c.company_id=stamp_event.company_id
                  AND c.employee_id=stamp_event.employee_id AND c.id=stamp_event.case_id
                  AND c.branch_id=stamp_event.branch_id
                  AND c.actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid
                  AND c.membership_id=nullif(current_setting('craftos.membership_id',true),'')::uuid)
                AND NOT EXISTS (SELECT 1 FROM time_tracking.stamp_resolution r
                    WHERE r.tenant_id=stamp_event.tenant_id AND r.company_id=stamp_event.company_id
                    AND r.employee_id=stamp_event.employee_id AND r.case_id=stamp_event.case_id));
        -- Own withdrawal may record the historical branch after a transfer.
        -- Its restrictive actor/membership policy remains mandatory; a real
        -- shift is still admitted only for the current branch.
        ALTER POLICY own_stamp_append ON time_tracking.stamp_resolution
            WITH CHECK (tenant_id=nullif(current_setting('craftos.tenant_id',true),'')::uuid
                AND company_id=nullif(current_setting('craftos.company_id',true),'')::uuid
                AND employee_id=nullif(current_setting('craftos.employee_id',true),'')::uuid
                AND (branch_id=nullif(current_setting('craftos.branch_id',true),'')::uuid OR shift_id IS NULL)
                AND current_setting('craftos.operation',true)='time_tracking.stamp');
        CREATE POLICY stamp_resolution_actor ON time_tracking.stamp_resolution AS RESTRICTIVE
            FOR INSERT TO craftos_host_runtime
            WITH CHECK (EXISTS (SELECT 1 FROM time_tracking.stamp_case c
                WHERE c.tenant_id=stamp_resolution.tenant_id AND c.company_id=stamp_resolution.company_id
                  AND c.employee_id=stamp_resolution.employee_id AND c.id=stamp_resolution.case_id
                  AND c.branch_id=stamp_resolution.branch_id
                  AND c.actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid
                  AND c.membership_id=nullif(current_setting('craftos.membership_id',true),'')::uuid));
        -- Normalize with the PostgreSQL deparser in one fixed search path.
        -- Bake the nine exact policy definitions just installed by this trusted
        -- migration into the function body, not into mutable data or a live
        -- baseline. Role names survive dump/restore where OIDs can differ.
        DO $stamp_contract$
        DECLARE
            old_path text := current_setting('search_path');
            expected jsonb;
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
                    AND c.relname IN ('stamp_case','stamp_event','stamp_resolution')
            $policy_snapshot$;
        BEGIN
            PERFORM set_config('search_path','pg_catalog',true);
            -- Validate the known shape before pinning the full expressions.
            -- One permissive read, one permissive insert and one restrictive
            -- insert per table, exclusively for the runtime role.
            IF NOT coalesce((
                SELECT count(*)=9 AND bool_and(p.polroles=ARRAY[to_regrole('craftos_host_runtime')::oid]
                    AND CASE p.polname
                        WHEN 'own_stamp_read' THEN p.polcmd='r' AND p.polpermissive
                            AND p.polqual IS NOT NULL AND p.polwithcheck IS NULL
                        WHEN 'own_stamp_append' THEN p.polcmd='a' AND p.polpermissive
                            AND p.polqual IS NULL AND p.polwithcheck IS NOT NULL
                        ELSE p.polname=c.relname || '_actor' AND p.polcmd='a' AND NOT p.polpermissive
                            AND p.polqual IS NULL AND p.polwithcheck IS NOT NULL END)
                    AND count(DISTINCT (c.relname,p.polname))=9
                FROM pg_policy p JOIN pg_class c ON c.oid=p.polrelid
                WHERE c.relnamespace='time_tracking'::regnamespace
                    AND c.relname IN ('stamp_case','stamp_event','stamp_resolution')),false)
            THEN RAISE EXCEPTION 'Invalid stamp journal policy contract'; END IF;
            EXECUTE policy_query INTO STRICT expected;
            EXECUTE format($readiness$
                CREATE FUNCTION time_tracking.stamp_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog
        RETURN (
            SELECT count(*)=29 AND bool_and(
                c.relowner=to_regrole('craftos_time_tracking_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                AND CASE c.relname WHEN 'stamp_case' THEN a.attname IN
                    ('tenant_id','company_id','employee_id','id','branch_id','actor_id','membership_id')
                    WHEN 'stamp_event' THEN a.attname IN
                    ('tenant_id','company_id','employee_id','case_id','branch_id','id','action','utc_ticks','channel',
                     'source_id','source_revision','card_assignment_id','card_revision')
                    WHEN 'stamp_resolution' THEN a.attname IN
                    ('tenant_id','company_id','employee_id','case_id','branch_id','request_id','receipt_id','shift_id','manifest')
                    ELSE false END
                AND has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'SELECT')
                AND has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'INSERT')
                AND NOT has_table_privilege('craftos_host_runtime',c.oid,
                    'SELECT,INSERT,UPDATE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE')
                AND NOT has_column_privilege('craftos_host_runtime',c.oid,a.attnum,
                    'REFERENCES,UPDATE,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION'))
            FROM pg_class c JOIN pg_attribute a ON c.oid=a.attrelid
            WHERE c.relnamespace='time_tracking'::regnamespace
                AND c.relname IN ('stamp_case','stamp_event','stamp_resolution')
                AND a.attnum>0 AND NOT a.attisdropped)

                AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
            $readiness$,policy_query,expected::text);
            PERFORM set_config('search_path',old_path,true);
        END $stamp_contract$;
        REVOKE ALL ON FUNCTION time_tracking.stamp_grants_ok() FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION time_tracking.stamp_grants_ok() TO craftos_host_runtime;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("The immutable stamp evidence and reconciliation receipts must be preserved.");
}

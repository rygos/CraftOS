using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftOS.Scheduling.Migrations;

[DbContext(typeof(SchedulingDbContext))]
[Migration("20261230010000_DispatchPreview")]
public sealed class DispatchPreviewProjection : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            DO $check$
            BEGIN
                IF scheduling.mobile_orders_grants_ok() IS NOT TRUE THEN
                    RAISE EXCEPTION 'Unexpected mobile journal contract before preview migration';
                END IF;
            END $check$;

            CREATE POLICY mobile_preview_owner ON scheduling.mobile_order_assignment
                FOR SELECT TO craftos_scheduling_owner USING (
                    current_setting('craftos.operation', true) = 'scheduling.read'
                        AND current_setting('craftos.mobile_action', true) = 'dispatch-preview'
                        AND nullif(current_setting('craftos.actor_id', true), '')::uuid <> '00000000-0000-0000-0000-000000000000'::uuid
                        AND nullif(current_setting('craftos.membership_id', true), '')::uuid <> '00000000-0000-0000-0000-000000000000'::uuid
                        AND tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                        AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                        AND branch_id = nullif(current_setting('craftos.mobile_branch', true), '')::uuid
                        AND employee_id = nullif(current_setting('craftos.mobile_employee', true), '')::uuid
                        AND appointment_id = nullif(current_setting('craftos.mobile_appointment', true), '')::uuid);

            -- The LIMIT is inside the comparison boundary. Filtering the output cannot select an older row.
            CREATE VIEW scheduling.mobile_dispatch_head WITH (security_barrier=true, security_invoker=false) AS
            SELECT revision, withdrawn, NOT withdrawn
                AND allocation_revision = nullif(current_setting('craftos.mobile_allocation', true), '')::bigint
                AND employee_revision = nullif(current_setting('craftos.mobile_staff_version', true), '')::bigint
                AND user_id = nullif(current_setting('craftos.mobile_target', true), '')::uuid
                AND membership_id = nullif(current_setting('craftos.mobile_member', true), '')::uuid
                AND customer_id = nullif(current_setting('craftos.mobile_customer', true), '')::uuid
                AND project_id = nullif(current_setting('craftos.mobile_project', true), '')::uuid
                AND project_revision = nullif(current_setting('craftos.mobile_project_version', true), '')::bigint
                AND task_id = nullif(current_setting('craftos.mobile_task', true), '')::uuid
                AND package_id = nullif(current_setting('craftos.mobile_package', true), '')::uuid
                AND order_id = nullif(current_setting('craftos.mobile_order', true), '')::uuid
                AND site_id = nullif(current_setting('craftos.mobile_site', true), '')::uuid
                AND team_id IS NOT DISTINCT FROM nullif(nullif(current_setting('craftos.mobile_team', true), ''), 'direct')::uuid
                AS matches_selected
            FROM (
                SELECT revision, withdrawn, allocation_revision, employee_revision, user_id, membership_id,
                    customer_id, project_id, project_revision, task_id, package_id, order_id, site_id, team_id
                FROM scheduling.mobile_order_assignment
                WHERE current_setting('craftos.operation', true) = 'scheduling.read'
                    AND current_setting('craftos.mobile_action', true) = 'dispatch-preview'
                    AND nullif(current_setting('craftos.actor_id', true), '')::uuid <> '00000000-0000-0000-0000-000000000000'::uuid
                    AND nullif(current_setting('craftos.membership_id', true), '')::uuid <> '00000000-0000-0000-0000-000000000000'::uuid
                    AND tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                    AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                    AND branch_id = nullif(current_setting('craftos.mobile_branch', true), '')::uuid
                    AND employee_id = nullif(current_setting('craftos.mobile_employee', true), '')::uuid
                    AND appointment_id = nullif(current_setting('craftos.mobile_appointment', true), '')::uuid
                ORDER BY revision DESC LIMIT 1
            ) AS head
            WHERE nullif(current_setting('craftos.mobile_allocation', true), '')::bigint > 0
                AND nullif(current_setting('craftos.mobile_staff_version', true), '')::bigint > 0
                AND nullif(current_setting('craftos.mobile_target', true), '')::uuid <> '00000000-0000-0000-0000-000000000000'::uuid
                AND nullif(current_setting('craftos.mobile_member', true), '')::uuid <> '00000000-0000-0000-0000-000000000000'::uuid
                AND nullif(current_setting('craftos.mobile_customer', true), '')::uuid <> '00000000-0000-0000-0000-000000000000'::uuid
                AND nullif(current_setting('craftos.mobile_project', true), '')::uuid <> '00000000-0000-0000-0000-000000000000'::uuid
                AND nullif(current_setting('craftos.mobile_project_version', true), '')::bigint > 0
                AND nullif(current_setting('craftos.mobile_task', true), '')::uuid <> '00000000-0000-0000-0000-000000000000'::uuid
                AND nullif(current_setting('craftos.mobile_package', true), '')::uuid <> '00000000-0000-0000-0000-000000000000'::uuid
                AND nullif(current_setting('craftos.mobile_order', true), '')::uuid <> '00000000-0000-0000-0000-000000000000'::uuid
                AND nullif(current_setting('craftos.mobile_site', true), '')::uuid <> '00000000-0000-0000-0000-000000000000'::uuid
                AND (current_setting('craftos.mobile_team', true) = 'direct' OR
                    nullif(nullif(current_setting('craftos.mobile_team', true), ''), 'direct')::uuid
                        <> '00000000-0000-0000-0000-000000000000'::uuid);

            REVOKE ALL ON scheduling.mobile_dispatch_head FROM PUBLIC, craftos_host_runtime;
            GRANT SELECT (revision, withdrawn, matches_selected) ON scheduling.mobile_dispatch_head TO craftos_host_runtime;

            -- Keep the existing invoker, owner and EXECUTE ACL. Pin PG18 catalog deparsing under pg_catalog,
            -- including the four pre-existing journal expressions. No live schema is adopted as a baseline.
            CREATE OR REPLACE FUNCTION scheduling.mobile_orders_grants_ok() RETURNS boolean
            LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
            RETURN (
                SELECT c.relowner = to_regrole('craftos_scheduling_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                    AND NOT has_table_privilege('craftos_host_runtime', c.oid,
                        'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                    AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                        'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                    AND (SELECT count(*) = 25 AND bool_and(
                        has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'INSERT')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'SELECT') =
                            (a.attname NOT IN ('actor_id', 'actor_membership_id', 'occurred_at', 'previous_revision')))
                        FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped)
                    AND (SELECT count(*) = 4 AND bool_and(p.polroles = ARRAY[to_regrole('craftos_host_runtime')::oid])
                        AND count(*) FILTER (WHERE NOT p.polpermissive AND p.polcmd = '*' AND p.polname = 'mobile_context') = 1
                        AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'r'
                            AND p.polname IN ('mobile_self', 'mobile_dispatch')) = 2
                        AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'a' AND p.polname = 'mobile_append') = 1
                        FROM pg_policy p WHERE p.polrelid = c.oid AND p.polname <> 'mobile_preview_owner')
                    AND c.relkind = 'r'
                    -- ORDER BY revision DESC LIMIT 1 needs a unique revision per exact stream.
                    AND EXISTS (
                        SELECT FROM pg_constraint k JOIN pg_index i ON i.indexrelid = k.conindid
                        WHERE k.conrelid = c.oid AND k.contype = 'p' AND k.convalidated AND k.conenforced
                            AND NOT k.condeferrable AND i.indisprimary AND i.indisunique AND i.indimmediate
                            AND i.indisvalid AND i.indisready AND i.indislive AND i.indrelid = c.oid
                            AND ARRAY(SELECT a.attname::text FROM unnest(k.conkey) WITH ORDINALITY AS key(num,pos)
                                JOIN pg_attribute a ON a.attrelid = c.oid AND a.attnum = key.num
                                ORDER BY key.pos) = ARRAY['tenant_id','company_id','branch_id',
                                    'appointment_id','employee_id','revision'])
                    AND (SELECT count(*) = 5 AND count(*) FILTER (WHERE p.polname = 'mobile_preview_owner'
                            AND p.polroles = ARRAY[c.relowner] AND p.polpermissive AND p.polcmd = 'r'
                            AND p.polwithcheck IS NULL) = 1
                        AND encode(sha256(convert_to(string_agg(p.polname::text || ':' ||
                            coalesce(pg_get_expr(p.polqual,p.polrelid,false),'') || ':' ||
                            coalesce(pg_get_expr(p.polwithcheck,p.polrelid,false),''), '|' ORDER BY p.polname::text COLLATE "C"),
                            'UTF8')), 'hex') IN (
                                -- Original and pg_dump/restore: PG18 flattens only the nested OR parentheses
                                -- of the existing mobile_append row IS NOT DISTINCT FROM comparison.
                                'b48e9845ad22dd8814616929eeb94d9b783169f25a520e9bf88b06b362057668',
                                'b0b4baa32866a648208abeecd53f644631da36634b31d02146619d445f4058f9')
                        FROM pg_policy p WHERE p.polrelid = c.oid)
                    AND EXISTS (
                        SELECT FROM pg_class v JOIN pg_roles o ON o.oid = v.relowner
                        WHERE v.oid = to_regclass('scheduling.mobile_dispatch_head')
                            AND v.relkind = 'v' AND v.relpersistence = 'p' AND v.relowner = c.relowner
                            AND NOT o.rolcanlogin AND NOT o.rolsuper AND NOT o.rolbypassrls
                            AND v.reloptions @> ARRAY['security_barrier=true','security_invoker=false']
                            AND cardinality(v.reloptions) = 2
                            AND encode(sha256(convert_to(pg_get_viewdef(v.oid,false),'UTF8')), 'hex') = '5b6db7ee0a1cfe986a935940d34f4c78be064132f8bbaebeb2c3762e83a35eb5'
                            AND (SELECT count(*) = 1 AND bool_and(r.rulename = '_RETURN')
                                FROM pg_rewrite r WHERE r.ev_class = v.oid)
                            AND NOT EXISTS (SELECT FROM pg_trigger t WHERE t.tgrelid = v.oid)
                            AND (SELECT count(*) > 0 AND bool_and(d.refobjid = c.oid)
                                FROM pg_rewrite r JOIN pg_depend d ON d.objid = r.oid AND d.classid = 'pg_rewrite'::regclass
                                WHERE r.ev_class = v.oid AND d.refclassid = 'pg_class'::regclass AND d.refobjid <> v.oid)
                            AND NOT EXISTS (SELECT FROM aclexplode(v.relacl) x WHERE x.grantee <> v.relowner)
                            AND (SELECT count(*) = 3 AND bool_and(NOT a.attisdropped
                                AND a.attname = (ARRAY['revision','withdrawn','matches_selected'])[a.attnum]
                                AND a.atttypid = CASE WHEN a.attnum = 1 THEN 'bigint'::regtype ELSE 'boolean'::regtype END
                                AND (SELECT count(*) = 1 AND bool_and(x.grantee = to_regrole('craftos_host_runtime')
                                    AND x.grantor = v.relowner AND x.privilege_type = 'SELECT' AND NOT x.is_grantable)
                                    FROM aclexplode(a.attacl) x))
                                FROM pg_attribute a WHERE a.attrelid = v.oid AND a.attnum > 0))
                FROM pg_class c WHERE c.oid = 'scheduling.mobile_order_assignment'::regclass);
            """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Die geprüfte Kopfstandsicht bleibt Teil des Berechtigungsvertrags.");
}

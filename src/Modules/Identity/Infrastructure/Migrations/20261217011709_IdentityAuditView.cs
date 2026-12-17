using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Identity.Migrations
{
    /// <inheritdoc />
    public partial class IdentityAuditView : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE POLICY timeline ON identity.account_audit FOR SELECT TO craftos_identity_owner
                    USING (current_setting('craftos.audit_reader', true) = 'platform'
                        AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                        AND current_setting('craftos.user_admin', true) = 'yes');
                CREATE POLICY timeline ON identity.access_audit FOR SELECT TO craftos_identity_owner
                    USING (current_setting('craftos.audit_reader', true) = 'platform'
                        AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                        AND current_setting('craftos.user_admin', true) = 'yes');
                CREATE POLICY timeline ON identity.network_audit FOR SELECT TO craftos_identity_owner
                    USING (current_setting('craftos.audit_reader', true) = 'platform'
                        AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                        AND current_setting('craftos.user_admin', true) = 'yes');
                CREATE POLICY timeline ON identity.permission_audit FOR SELECT TO craftos_identity_owner
                    USING (current_setting('craftos.audit_reader', true) = 'permissions'
                        AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                        AND tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                        AND current_setting('craftos.role_admin', true) = 'yes');

                CREATE VIEW identity.audit_timeline WITH (security_barrier = true, security_invoker = false) AS
                    SELECT 'access'::text AS source, id::text COLLATE "C" AS event_key, NULL::uuid AS tenant_id,
                           user_id AS target_id, actor_id, action, NULL::bigint AS revision, occurred_at, NULL::text AS rights
                    FROM identity.access_audit
                    UNION ALL
                    SELECT 'accounts', (user_id::text || '/' || revision::text) COLLATE "C", NULL, user_id, actor_id,
                           action, revision, occurred_at, NULL
                    FROM identity.account_audit
                    UNION ALL
                    SELECT 'network', revision::text COLLATE "C", NULL, NULL, actor_id, 'network.updated',
                           revision, occurred_at, NULL
                    FROM identity.network_audit
                    UNION ALL
                    SELECT 'permissions', revision::text COLLATE "C", tenant_id, target_id, actor_id, action, revision, occurred_at,
                           jsonb_build_object('MembershipId', changes->'MembershipId', 'RoleIds', changes->'RoleIds',
                               'Allow', coalesce(changes->'Permissions', changes->'Allow'), 'Deny', changes->'Deny')::text
                    FROM identity.permission_audit;
                REVOKE ALL ON identity.audit_timeline FROM PUBLIC;
                GRANT SELECT ON identity.audit_timeline TO craftos_host_runtime;

                CREATE FUNCTION identity.audit_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN EXISTS (
                    SELECT FROM pg_class c
                    WHERE c.oid = 'identity.audit_timeline'::regclass
                      AND c.relkind = 'v' AND c.relowner = to_regrole('craftos_identity_owner')
                      AND c.reloptions @> ARRAY['security_barrier=true','security_invoker=false']
                      AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                      AND NOT has_table_privilege('craftos_host_runtime', c.oid,
                          'INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,SELECT WITH GRANT OPTION')
                      AND NOT has_any_column_privilege('craftos_host_runtime', c.oid, 'INSERT,UPDATE,REFERENCES,SELECT WITH GRANT OPTION')
                      AND NOT EXISTS (SELECT FROM aclexplode(c.relacl) acl WHERE acl.grantee = 0)
                      AND (SELECT count(*) FROM pg_policy p JOIN pg_class source ON source.oid = p.polrelid
                           WHERE source.relnamespace = 'identity'::regnamespace
                             AND source.relname IN ('account_audit','access_audit','network_audit','permission_audit')
                             AND source.relrowsecurity AND source.relforcerowsecurity AND p.polname = 'timeline'
                             AND p.polcmd = 'r' AND p.polroles = ARRAY[to_regrole('craftos_identity_owner')::oid]) = 4
                );
                REVOKE ALL ON FUNCTION identity.audit_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION identity.audit_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION identity.audit_grants_ok();
                DROP VIEW identity.audit_timeline;
                DROP POLICY timeline ON identity.account_audit;
                DROP POLICY timeline ON identity.access_audit;
                DROP POLICY timeline ON identity.network_audit;
                DROP POLICY timeline ON identity.permission_audit;
                """);
        }
    }
}

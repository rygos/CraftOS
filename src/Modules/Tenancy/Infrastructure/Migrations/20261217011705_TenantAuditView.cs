using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Tenancy.Migrations
{
    /// <inheritdoc />
    public partial class TenantAuditView : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE POLICY timeline ON tenancy.audit FOR SELECT TO craftos_tenancy_owner
                    USING (current_setting('craftos.audit_reader', true) = 'tenancy'
                        AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                        AND tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid);

                CREATE VIEW tenancy.audit_timeline WITH (security_barrier = true, security_invoker = false) AS
                    SELECT tenant_id, revision, actor_id, subject_id, company_id, action, occurred_at
                    FROM tenancy.audit;
                REVOKE ALL ON tenancy.audit_timeline FROM PUBLIC;
                GRANT SELECT ON tenancy.audit_timeline TO craftos_host_runtime;

                CREATE FUNCTION tenancy.audit_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN EXISTS (
                    SELECT FROM pg_class c
                    WHERE c.oid = 'tenancy.audit_timeline'::regclass
                      AND c.relkind = 'v' AND c.relowner = to_regrole('craftos_tenancy_owner')
                      AND c.reloptions @> ARRAY['security_barrier=true','security_invoker=false']
                      AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                      AND NOT has_table_privilege('craftos_host_runtime', c.oid,
                          'INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,SELECT WITH GRANT OPTION')
                      AND NOT has_any_column_privilege('craftos_host_runtime', c.oid, 'INSERT,UPDATE,REFERENCES,SELECT WITH GRANT OPTION')
                      AND NOT EXISTS (SELECT FROM aclexplode(c.relacl) acl WHERE acl.grantee = 0)
                      AND (SELECT count(*) FROM pg_policy p JOIN pg_class source ON source.oid = p.polrelid
                           WHERE source.relnamespace = 'tenancy'::regnamespace
                             AND source.relname IN ('audit')
                             AND source.relrowsecurity AND source.relforcerowsecurity AND p.polname = 'timeline'
                             AND p.polcmd = 'r' AND p.polroles = ARRAY[to_regrole('craftos_tenancy_owner')::oid]) = 1
                );
                REVOKE ALL ON FUNCTION tenancy.audit_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION tenancy.audit_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION tenancy.audit_grants_ok();
                DROP VIEW tenancy.audit_timeline;
                DROP POLICY timeline ON tenancy.audit;
                """);
        }
    }
}

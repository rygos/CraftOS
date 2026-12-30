using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftOS.Identity.Migrations;

// SQL-only hardening of PermissionPolicies. Keep the function OID, owner, callers
// and original six-relation ACL check. Never learn the policy from the target DB.
[DbContext(typeof(IdentityDbContext))]
[Migration("20261230132000_PermissionVersionGuard")]
public sealed class PermissionVersionGuard : Migration
{
    private const string Existing = """
        CREATE OR REPLACE FUNCTION identity.permission_grants_ok() RETURNS boolean
        LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
        RETURN (
            SELECT count(DISTINCT c.oid) = 6 AND bool_and(
                c.relowner = to_regrole('craftos_identity_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE')
                AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'INSERT') = (c.relname <> 'network_policy')
                AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'SELECT') =
                    (c.relname NOT IN ('permission_audit','network_audit'))
                AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') =
                    ((c.relname = 'permission_version' AND a.attname = 'revision')
                     OR (c.relname = 'permission_role' AND a.attname IN ('name','name_key','permissions'))
                     OR (c.relname = 'member_policy' AND a.attname IN ('role_ids','allowed','denied'))
                     OR (c.relname = 'network_policy' AND a.attname IN ('revision','allowed','denied'))))
            FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
            WHERE c.relnamespace = 'identity'::regnamespace
              AND c.relname IN ('permission_version','permission_role','member_policy','permission_audit','network_policy','network_audit')
              AND a.attnum > 0 AND NOT a.attisdropped
        )
        """;

    // Exact PG18 non-pretty deparse of the published role_version USING expression.
    private const string VersionContract = """
        AND EXISTS (
            SELECT FROM pg_class c
            WHERE c.oid='identity.permission_version'::regclass AND c.relkind='r'
              AND c.relowner=to_regrole('craftos_identity_owner') AND c.relrowsecurity AND c.relforcerowsecurity
              AND c.relnatts=2 AND NOT c.relispartition AND NOT c.relhassubclass
              AND (SELECT count(*)=1 AND bool_and(
                      p.polname='role_version' AND p.polpermissive AND p.polcmd='*'
                      AND p.polroles=ARRAY[to_regrole('craftos_host_runtime')::oid]
                      AND p.polwithcheck IS NULL AND p.polqual IS NOT NULL
                      AND pg_get_expr(p.polqual,c.oid,false) COLLATE "C" =
                          $expected$((tenant_id = (NULLIF(current_setting('craftos.tenant_id'::text, true), ''::text))::uuid) AND (current_setting('craftos.role_admin'::text, true) = 'yes'::text))$expected$)
                   FROM pg_policy p WHERE p.polrelid=c.oid)
              AND (SELECT count(*)=2 AND bool_and(a.attnotnull AND NOT a.attisdropped AND
                      CASE a.attnum
                          WHEN 1 THEN a.attname='tenant_id' AND a.atttypid='uuid'::regtype AND a.attacl IS NULL
                          WHEN 2 THEN a.attname='revision' AND a.atttypid='bigint'::regtype
                              AND a.attacl IS NOT NULL AND (SELECT count(*)=1 AND bool_and(
                                  x.grantor=c.relowner AND x.grantee=to_regrole('craftos_host_runtime')
                                  AND x.privilege_type='UPDATE' AND NOT x.is_grantable)
                                  FROM aclexplode(a.attacl) x)
                          ELSE false END)
                   FROM pg_attribute a WHERE a.attrelid=c.oid AND a.attnum>0)
              AND (SELECT count(*)=2 AND bool_and(k.convalidated AND k.conenforced AND
                      CASE k.contype WHEN 'p' THEN k.conname='pk_permission_version'
                          AND pg_get_constraintdef(k.oid,false)='PRIMARY KEY (tenant_id)'
                          AND EXISTS (SELECT FROM pg_index i WHERE i.indexrelid=k.conindid
                              AND i.indisprimary AND i.indisvalid AND i.indisready)
                          WHEN 'c' THEN k.conname='ck_permission_version'
                          AND pg_get_constraintdef(k.oid,false)='CHECK ((revision > 0))'
                          ELSE false END)
                   FROM pg_constraint k WHERE k.conrelid=c.oid AND k.contype IN ('p','c'))
              AND (SELECT count(*)=10 AND bool_and(x.grantor=c.relowner AND NOT x.is_grantable
                      AND (x.grantee=c.relowner OR (x.grantee=to_regrole('craftos_host_runtime')
                           AND x.privilege_type IN ('SELECT','INSERT'))))
                   FROM aclexplode(c.relacl) x)
        )
        AND EXISTS (
            SELECT FROM pg_proc f WHERE f.oid=to_regprocedure('identity.permission_grants_ok()')
              AND f.proowner=to_regrole('craftos_identity_owner') AND NOT f.prosecdef
              AND f.provolatile='s' AND f.proconfig=ARRAY['search_path=pg_catalog']
              AND (SELECT count(*)=2 AND bool_and(x.grantor=f.proowner AND NOT x.is_grantable
                       AND x.grantee IN (f.proowner,to_regrole('craftos_host_runtime')) AND x.privilege_type='EXECUTE')
                   FROM aclexplode(f.proacl) x)
        )
        """;

    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql($"""
        LOCK TABLE identity.permission_version IN ACCESS EXCLUSIVE MODE;
        DO $before$
        BEGIN
            IF current_user <> 'craftos_identity_owner'
                OR to_regprocedure('identity.permission_grants_ok()') IS NULL THEN
                RAISE EXCEPTION 'Existing Identity permission guard required.';
            END IF;
        END $before$;
        {Existing}
        {VersionContract};
        DO $after$
        BEGIN
            IF identity.permission_grants_ok() IS NOT TRUE THEN
                RAISE EXCEPTION 'Unexpected Identity permission version contract.';
            END IF;
        END $after$;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(Existing + ";");
}

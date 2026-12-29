using CraftOS.TimeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftOS.TimeTracking.Infrastructure.Migrations;

// Source-only paired prerequisite. No SELECT, new roles or additional runtime grant.
// The Identity-owned FK migration MUST run afterward in its own transaction.
[DbContext(typeof(TimeTrackingDbContext))]
[Migration("20261223210500_PeriodTransferProofReferences")]
public sealed class PeriodTransferProofReferences : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE time_tracking.period_transfer_id,time_tracking.period_transfer_request,time_tracking.period_transfer_vote,
            time_tracking.period_transfer_recheck_intent IN ACCESS EXCLUSIVE MODE;
        DO $bridge_preflight$
        BEGIN
            IF current_user<>'craftos_time_tracking_owner'
                OR time_tracking.period_transfer_vote_journal_grants_ok() IS NOT TRUE
                OR has_schema_privilege('craftos_identity_owner','time_tracking','USAGE,CREATE')
                OR NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname='craftos_identity_owner'
                    AND NOT rolcanlogin AND NOT rolsuper AND NOT rolbypassrls AND NOT rolcreaterole
                    AND NOT rolcreatedb AND NOT rolreplication AND NOT rolinherit)
                OR EXISTS (SELECT 1 FROM pg_auth_members WHERE member=to_regrole('craftos_identity_owner'))
                OR (SELECT count(*)=1 AND coalesce(bool_and(member=to_regrole('craftos_host_migrator')
                    AND set_option AND NOT inherit_option AND NOT admin_option),false)
                    FROM pg_auth_members WHERE roleid=to_regrole('craftos_identity_owner')) IS NOT TRUE
                OR EXISTS (SELECT 1 FROM pg_constraint c
                    WHERE c.contype='f' AND c.confrelid IN
                    ('time_tracking.period_transfer_vote'::regclass,'time_tracking.period_transfer_recheck_intent'::regclass)
                    AND c.connamespace<>'time_tracking'::regnamespace)
            THEN RAISE EXCEPTION 'Existing transfer journal or Identity owner contract differs.';
            END IF;
        END $bridge_preflight$;
        GRANT USAGE ON SCHEMA time_tracking TO craftos_identity_owner;
        GRANT REFERENCES (tenant_id,company_id,request_id,recipient,side,vote_id,signer_account_id,signer_membership_id,signer_employee_id,signer_branch_id,purpose_key,protected_witness_key)
            ON time_tracking.period_transfer_vote TO craftos_identity_owner;
        GRANT REFERENCES (tenant_id,company_id,request_id,recipient,intent_id,prior_vote_id,prior_side,prior_purpose_key,prior_witness_key,actor_side,actor_account_id,actor_membership_id,actor_employee_id,actor_branch_id,purpose_key,actor_protected_witness_key)
            ON time_tracking.period_transfer_recheck_intent TO craftos_identity_owner;

        -- The original structure function and its pinned semantic snapshots
        -- are unchanged. Only the exact ACL expectation is replaced.
        CREATE OR REPLACE FUNCTION time_tracking.period_transfer_vote_journal_grants_ok() RETURNS boolean
        LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog
        RETURN time_tracking.period_transfer_vote_journal_structure_ok() AND (
                    SELECT count(*)=4 AND coalesce(bool_and(true
                        AND NOT has_table_privilege('craftos_host_runtime',c.oid,
                            'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime',c.oid,'SELECT,INSERT,UPDATE,REFERENCES')
                        AND NOT has_table_privilege('craftos_identity_owner',c.oid,
                            'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_identity_owner',c.oid,'SELECT,INSERT,UPDATE')
                        AND NOT EXISTS (SELECT 1 FROM aclexplode(coalesce(c.relacl,acldefault('r',c.relowner))) acl
                            WHERE acl.grantee<>c.relowner OR acl.grantor<>c.relowner)
                        AND NOT EXISTS (SELECT 1 FROM pg_attribute a CROSS JOIN LATERAL
                            aclexplode(CASE WHEN cardinality(a.attacl)>0 THEN a.attacl ELSE NULL::aclitem[] END) acl WHERE a.attrelid=c.oid
                                AND (acl.grantee<>c.relowner OR acl.grantor<>c.relowner)
                                AND NOT (acl.grantee=to_regrole('craftos_identity_owner') AND acl.grantor=c.relowner
                                    AND acl.privilege_type='REFERENCES' AND NOT acl.is_grantable
                                    AND ((c.relname='period_transfer_vote' AND a.attname IN ('tenant_id','company_id','request_id','recipient','side','vote_id','signer_account_id','signer_membership_id','signer_employee_id','signer_branch_id','purpose_key','protected_witness_key'))
                                        OR (c.relname='period_transfer_recheck_intent' AND a.attname IN ('tenant_id','company_id','request_id','recipient','intent_id','prior_vote_id','prior_side','prior_purpose_key','prior_witness_key','actor_side','actor_account_id','actor_membership_id','actor_employee_id','actor_branch_id','purpose_key','actor_protected_witness_key')))))
                    ),false)
                    FROM pg_class c WHERE c.relnamespace='time_tracking'::regnamespace
                        AND (c.relname='period_transfer_id' OR c.relname='period_transfer_request' OR c.relname='period_transfer_vote' OR c.relname='period_transfer_recheck_intent'))
                AND (
                    SELECT count(*)=28 FROM pg_class c JOIN pg_attribute a ON a.attrelid=c.oid
                    CROSS JOIN LATERAL aclexplode(CASE WHEN cardinality(a.attacl)>0 THEN a.attacl ELSE NULL::aclitem[] END) acl
                    WHERE c.relnamespace='time_tracking'::regnamespace
                        AND (c.relname='period_transfer_vote' OR c.relname='period_transfer_recheck_intent')
                        AND acl.grantee=to_regrole('craftos_identity_owner') AND acl.grantor=c.relowner
                        AND acl.privilege_type='REFERENCES' AND NOT acl.is_grantable)
                AND (
                    SELECT count(*)=1 FROM pg_namespace n
                    CROSS JOIN LATERAL aclexplode(coalesce(n.nspacl,acldefault('n',n.nspowner))) acl
                    WHERE n.oid='time_tracking'::regnamespace AND n.nspowner=to_regrole('craftos_time_tracking_owner')
                        AND acl.grantee=to_regrole('craftos_identity_owner') AND acl.grantor=n.nspowner
                        AND acl.privilege_type='USAGE' AND NOT acl.is_grantable)
                AND NOT has_schema_privilege('craftos_identity_owner','time_tracking','CREATE')
                AND NOT has_schema_privilege('craftos_identity_owner','time_tracking','USAGE WITH GRANT OPTION')
                AND NOT EXISTS (SELECT 1 FROM pg_auth_members WHERE member=to_regrole('craftos_identity_owner'))
                AND (SELECT count(*)=1 AND coalesce(bool_and(member=to_regrole('craftos_host_migrator')
                    AND set_option AND NOT inherit_option AND NOT admin_option),false)
                    FROM pg_auth_members WHERE roleid=to_regrole('craftos_identity_owner'))
                AND NOT EXISTS (SELECT 1 FROM pg_class c WHERE c.relnamespace='time_tracking'::regnamespace
                    AND c.relkind IN ('r','p','v','m','f')
                    AND (has_table_privilege('craftos_identity_owner',c.oid,
                        'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        OR has_any_column_privilege('craftos_identity_owner',c.oid,'SELECT,INSERT,UPDATE')
                        OR (c.relname NOT IN ('period_transfer_vote','period_transfer_recheck_intent')
                            AND has_any_column_privilege('craftos_identity_owner',c.oid,'REFERENCES'))))
                -- SQL predicates can be reordered; the type-specific function
                -- must never evaluate a non-sequence oid (SQLSTATE 42809).
                AND NOT EXISTS (SELECT 1 FROM pg_class c WHERE c.relnamespace='time_tracking'::regnamespace
                    AND CASE WHEN c.relkind='S'
                        THEN has_sequence_privilege('craftos_identity_owner',c.oid,'SELECT,UPDATE,USAGE')
                        ELSE false END)
                AND NOT EXISTS (SELECT 1 FROM pg_proc p WHERE p.pronamespace='time_tracking'::regnamespace
                    AND has_function_privilege('craftos_identity_owner',p.oid,'EXECUTE'))
                AND EXISTS (SELECT 1 FROM pg_roles WHERE rolname='craftos_identity_owner'
                    AND NOT rolcanlogin AND NOT rolsuper AND NOT rolbypassrls AND NOT rolcreaterole
                    AND NOT rolcreatedb AND NOT rolreplication AND NOT rolinherit)
                AND (
                    SELECT count(*)=1 AND coalesce(bool_and(p.proowner=to_regrole('craftos_time_tracking_owner')
                        AND NOT p.prosecdef AND p.provolatile='s' AND p.prorettype='boolean'::regtype
                        AND p.pronargs=0 AND p.proconfig=ARRAY['search_path=pg_catalog']
                        AND has_schema_privilege('craftos_host_runtime','time_tracking','USAGE')
                        AND NOT has_schema_privilege('craftos_host_runtime','time_tracking','CREATE,USAGE WITH GRANT OPTION')
                        AND has_function_privilege('craftos_host_runtime',p.oid,'EXECUTE')
                        AND NOT has_function_privilege('craftos_host_runtime',p.oid,'EXECUTE WITH GRANT OPTION')
                        AND (SELECT count(*)=1 FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) acl
                            WHERE acl.grantee=to_regrole('craftos_host_runtime') AND acl.grantor=p.proowner
                                AND acl.privilege_type='EXECUTE' AND NOT acl.is_grantable)
                        AND NOT EXISTS (SELECT 1 FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) acl
                            WHERE NOT (acl.grantee=p.proowner AND acl.grantor=p.proowner)
                                AND NOT (acl.grantee=to_regrole('craftos_host_runtime') AND acl.grantor=p.proowner
                                    AND acl.privilege_type='EXECUTE' AND NOT acl.is_grantable))),false)
                    FROM pg_proc p WHERE p.oid=to_regprocedure('time_tracking.period_transfer_vote_journal_grants_ok()'));
        DO $bridge_verify$
        BEGIN
            IF time_tracking.period_transfer_vote_journal_grants_ok() IS NOT TRUE THEN
                RAISE EXCEPTION 'Transfer proof reference grant differs.';
            END IF;
        END $bridge_verify$;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE time_tracking.period_transfer_id,time_tracking.period_transfer_request,time_tracking.period_transfer_vote,
            time_tracking.period_transfer_recheck_intent IN ACCESS EXCLUSIVE MODE;
        DO $bridge_down$
        BEGIN
            IF current_user<>'craftos_time_tracking_owner'
                OR time_tracking.period_transfer_vote_journal_grants_ok() IS NOT TRUE
                OR EXISTS (SELECT 1 FROM pg_constraint c
                    WHERE c.contype='f' AND c.confrelid IN
                    ('time_tracking.period_transfer_vote'::regclass,'time_tracking.period_transfer_recheck_intent'::regclass)
                    AND c.connamespace<>'time_tracking'::regnamespace)
            THEN RAISE EXCEPTION USING ERRCODE='0A000', MESSAGE='Transfer proof bindings must be removed first.';
            END IF;
        END $bridge_down$;
        REVOKE REFERENCES (tenant_id,company_id,request_id,recipient,intent_id,prior_vote_id,prior_side,prior_purpose_key,prior_witness_key,actor_side,actor_account_id,actor_membership_id,actor_employee_id,actor_branch_id,purpose_key,actor_protected_witness_key)
            ON time_tracking.period_transfer_recheck_intent FROM craftos_identity_owner RESTRICT;
        REVOKE REFERENCES (tenant_id,company_id,request_id,recipient,side,vote_id,signer_account_id,signer_membership_id,signer_employee_id,signer_branch_id,purpose_key,protected_witness_key)
            ON time_tracking.period_transfer_vote FROM craftos_identity_owner RESTRICT;
        REVOKE USAGE ON SCHEMA time_tracking FROM craftos_identity_owner RESTRICT;
        CREATE OR REPLACE FUNCTION time_tracking.period_transfer_vote_journal_grants_ok() RETURNS boolean
        LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog
        RETURN time_tracking.period_transfer_vote_journal_structure_ok() AND (
                    SELECT count(*)=4 AND coalesce(bool_and(true
                        AND NOT has_table_privilege('craftos_host_runtime',c.oid,
                            'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime',c.oid,'SELECT,INSERT,UPDATE,REFERENCES')
                        AND NOT EXISTS (SELECT 1 FROM aclexplode(coalesce(c.relacl,acldefault('r',c.relowner))) acl
                            WHERE acl.grantee<>c.relowner OR acl.grantor<>c.relowner)
                        AND NOT EXISTS (SELECT 1 FROM pg_attribute a CROSS JOIN LATERAL
                            aclexplode(CASE WHEN cardinality(a.attacl)>0 THEN a.attacl ELSE NULL::aclitem[] END) acl WHERE a.attrelid=c.oid
                                AND (acl.grantee<>c.relowner OR acl.grantor<>c.relowner))
                    ),false)
                    FROM pg_class c WHERE c.relnamespace='time_tracking'::regnamespace
                        AND (c.relname='period_transfer_id' OR c.relname='period_transfer_request' OR c.relname='period_transfer_vote' OR c.relname='period_transfer_recheck_intent'))
                AND (
                    SELECT count(*)=1 AND coalesce(bool_and(p.proowner=to_regrole('craftos_time_tracking_owner')
                        AND NOT p.prosecdef AND p.provolatile='s' AND p.prorettype='boolean'::regtype
                        AND p.pronargs=0 AND p.proconfig=ARRAY['search_path=pg_catalog']
                        AND has_schema_privilege('craftos_host_runtime','time_tracking','USAGE')
                        AND NOT has_schema_privilege('craftos_host_runtime','time_tracking','CREATE,USAGE WITH GRANT OPTION')
                        AND has_function_privilege('craftos_host_runtime',p.oid,'EXECUTE')
                        AND NOT has_function_privilege('craftos_host_runtime',p.oid,'EXECUTE WITH GRANT OPTION')
                        AND (SELECT count(*)=1 FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) acl
                            WHERE acl.grantee=to_regrole('craftos_host_runtime') AND acl.grantor=p.proowner
                                AND acl.privilege_type='EXECUTE' AND NOT acl.is_grantable)
                        AND NOT EXISTS (SELECT 1 FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) acl
                            WHERE NOT (acl.grantee=p.proowner AND acl.grantor=p.proowner)
                                AND NOT (acl.grantee=to_regrole('craftos_host_runtime') AND acl.grantor=p.proowner
                                    AND acl.privilege_type='EXECUTE' AND NOT acl.is_grantable))),false)
                    FROM pg_proc p WHERE p.oid=to_regprocedure('time_tracking.period_transfer_vote_journal_grants_ok()'));
        DO $bridge_verify$
        BEGIN
            IF time_tracking.period_transfer_vote_journal_grants_ok() IS NOT TRUE
                OR has_schema_privilege('craftos_identity_owner','time_tracking','USAGE,CREATE')
            THEN RAISE EXCEPTION 'Previous transfer journal grants not restored.';
            END IF;
        END $bridge_verify$;
        """);
}

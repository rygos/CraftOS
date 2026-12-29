using CraftOS.Identity;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftOS.Identity.Migrations;

// Inert, Identity-owned historical proof binding only. This migration must
// run AFTER TimeTracking's exact approved REFERENCES migration in a DISTINCT
// module-owned transaction. No runtime data policy, credential or authority grant.
[DbContext(typeof(IdentityDbContext))]
[Migration("20261223211000_PeriodTransferVoteProof")]
public sealed class PeriodTransferVoteProof : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $identity_bridge$
        BEGIN
            IF current_user<>'craftos_identity_owner'
                OR identity.personal_session_generation_grants_ok() IS NOT TRUE
                OR NOT has_schema_privilege(current_user,'time_tracking','USAGE')
                OR has_schema_privilege(current_user,'time_tracking','CREATE,USAGE WITH GRANT OPTION')
                OR EXISTS (SELECT 1 FROM pg_auth_members WHERE member=to_regrole(current_user))
                OR (SELECT count(*)=1 AND coalesce(bool_and(member=to_regrole('craftos_host_migrator')
                    AND set_option AND NOT inherit_option AND NOT admin_option),false)
                    FROM pg_auth_members WHERE roleid=to_regrole('craftos_identity_owner')) IS NOT TRUE
                OR EXISTS (SELECT 1 FROM pg_constraint c
                    WHERE c.contype='f' AND c.confrelid IN
                    ('time_tracking.period_transfer_vote'::regclass,'time_tracking.period_transfer_recheck_intent'::regclass)
                    AND c.connamespace<>'time_tracking'::regnamespace)
            THEN RAISE EXCEPTION 'Transfer proof prerequisites differ.';
            END IF;
        END $identity_bridge$;

        -- The original exact vote always exists. A recheck binding is optional
        -- but all of its columns must be present together. A proof row never
        -- means current authorization or changes an existing vote/receipt.
        CREATE TABLE identity.period_transfer_vote_proof (
            tenant_id uuid NOT NULL,
            company_id uuid NOT NULL,
            request_id uuid NOT NULL,
            recipient character varying(8) NOT NULL,
            prior_side text NOT NULL,
            vote_id uuid NOT NULL,
            prior_account_id uuid NOT NULL,
            prior_membership_id uuid NOT NULL,
            prior_employee_id uuid NOT NULL,
            prior_branch_id uuid NOT NULL,
            prior_purpose_key text NOT NULL,
            prior_witness_key text NOT NULL,
            prior_session_id uuid NOT NULL,
            prior_generation_id uuid NOT NULL,
            prior_captured_utc_ticks bigint NOT NULL,
            verified_utc_ticks bigint NOT NULL,
            source_kind text NOT NULL,
            intent_id uuid,
            actor_side text,
            actor_account_id uuid,
            actor_membership_id uuid,
            actor_employee_id uuid,
            actor_branch_id uuid,
            actor_purpose_key text,
            actor_witness_key text,
            actor_session_id uuid,
            actor_generation_id uuid,
            actor_captured_utc_ticks bigint,
            CONSTRAINT pk_transfer_vote_proof PRIMARY KEY(tenant_id,company_id,vote_id),
            CONSTRAINT fk_transfer_proof_vote FOREIGN KEY(tenant_id,company_id,request_id,recipient,prior_side,vote_id,
                prior_account_id,prior_membership_id,prior_employee_id,prior_branch_id,prior_purpose_key,prior_witness_key)
                REFERENCES time_tracking.period_transfer_vote(tenant_id,company_id,request_id,recipient,side,vote_id,
                    signer_account_id,signer_membership_id,signer_employee_id,signer_branch_id,purpose_key,protected_witness_key)
                ON DELETE RESTRICT,
            CONSTRAINT fk_transfer_proof_intent FOREIGN KEY(tenant_id,company_id,request_id,recipient,intent_id,
                vote_id,prior_side,prior_purpose_key,prior_witness_key,actor_side,actor_account_id,
                actor_membership_id,actor_employee_id,actor_branch_id,actor_purpose_key,actor_witness_key)
                REFERENCES time_tracking.period_transfer_recheck_intent(tenant_id,company_id,request_id,recipient,intent_id,
                    prior_vote_id,prior_side,prior_purpose_key,prior_witness_key,actor_side,actor_account_id,
                    actor_membership_id,actor_employee_id,actor_branch_id,purpose_key,actor_protected_witness_key)
                ON DELETE RESTRICT,
            CONSTRAINT fk_transfer_proof_prior_generation FOREIGN KEY(prior_account_id,prior_session_id,prior_generation_id)
                REFERENCES identity.personal_session_generation(account_id,session_id,generation_id) ON DELETE RESTRICT,
            CONSTRAINT fk_transfer_proof_actor_generation FOREIGN KEY(actor_account_id,actor_session_id,actor_generation_id)
                REFERENCES identity.personal_session_generation(account_id,session_id,generation_id) MATCH FULL ON DELETE RESTRICT,
            CONSTRAINT ck_transfer_proof_time CHECK(prior_captured_utc_ticks>=0 AND verified_utc_ticks>=prior_captured_utc_ticks
                AND verified_utc_ticks<=3155378975999999999),
            CONSTRAINT ck_transfer_proof_source CHECK(
                (source_kind='Direct' AND intent_id IS NULL AND actor_side IS NULL AND actor_account_id IS NULL
                    AND actor_membership_id IS NULL AND actor_employee_id IS NULL AND actor_branch_id IS NULL
                    AND actor_purpose_key IS NULL AND actor_witness_key IS NULL AND actor_session_id IS NULL
                    AND actor_generation_id IS NULL AND actor_captured_utc_ticks IS NULL)
                OR (source_kind='Recheck' AND intent_id IS NOT NULL AND actor_side IS NOT NULL AND actor_account_id IS NOT NULL
                    AND actor_membership_id IS NOT NULL AND actor_employee_id IS NOT NULL AND actor_branch_id IS NOT NULL
                    AND actor_purpose_key IS NOT NULL AND actor_witness_key IS NOT NULL AND actor_session_id IS NOT NULL
                    AND actor_generation_id IS NOT NULL AND actor_captured_utc_ticks IS NOT NULL
                    AND actor_side<>prior_side AND actor_account_id<>prior_account_id AND actor_membership_id<>prior_membership_id
                    AND actor_employee_id<>prior_employee_id AND actor_branch_id<>prior_branch_id
                    AND actor_session_id<>prior_session_id AND actor_generation_id<>prior_generation_id
                    AND actor_purpose_key<>prior_purpose_key AND actor_witness_key<>prior_witness_key
                    AND actor_captured_utc_ticks>=prior_captured_utc_ticks AND actor_captured_utc_ticks<=verified_utc_ticks))
        );
        ALTER TABLE identity.period_transfer_vote_proof ENABLE ROW LEVEL SECURITY;
        ALTER TABLE identity.period_transfer_vote_proof FORCE ROW LEVEL SECURITY;
        REVOKE ALL ON identity.period_transfer_vote_proof FROM PUBLIC,craftos_host_runtime;

        -- Pin only this new structural contract in its trusted migration.
        -- Existing source generation and TimeTracking guards are separate.
        DO $contract$
        DECLARE
            old_path text:=current_setting('search_path');
            expected_columns jsonb;
            expected_constraints jsonb;
            expected_indexes jsonb;
            column_query text := $snapshot$
                SELECT jsonb_agg(jsonb_build_object('column',a.attname,'number',a.attnum,
                    'type',format_type(a.atttypid,a.atttypmod),'notnull',a.attnotnull,'generated',a.attgenerated::text,
                    'expression',pg_get_expr(d.adbin,d.adrelid,false)) ORDER BY a.attnum)
                FROM pg_attribute a LEFT JOIN pg_attrdef d ON d.adrelid=a.attrelid AND d.adnum=a.attnum
                WHERE a.attrelid='identity.period_transfer_vote_proof'::regclass AND a.attnum>0 AND NOT a.attisdropped
            $snapshot$;
            constraint_query text := $snapshot$
                SELECT jsonb_agg(jsonb_build_object('name',c.conname,'type',c.contype::text,
                    'definition',pg_get_constraintdef(c.oid,false),'validated',c.convalidated,
                    'enforced',c.conenforced,'deferrable',c.condeferrable,'deferred',c.condeferred)
                    ORDER BY c.conname COLLATE "C")
                FROM pg_constraint c WHERE c.conrelid='identity.period_transfer_vote_proof'::regclass
            $snapshot$;
            index_query text := $snapshot$
                SELECT jsonb_agg(jsonb_build_object('name',c.relname,
                    'definition',pg_get_indexdef(i.indexrelid,0,false),'unique',i.indisunique,
                    'primary',i.indisprimary,'valid',i.indisvalid,'ready',i.indisready,'live',i.indislive,
                    'nulls_not_distinct',i.indnullsnotdistinct) ORDER BY c.relname COLLATE "C")
                FROM pg_index i JOIN pg_class c ON c.oid=i.indexrelid
                WHERE i.indrelid='identity.period_transfer_vote_proof'::regclass
            $snapshot$;
        BEGIN
            PERFORM set_config('search_path','pg_catalog',true);
            EXECUTE column_query INTO STRICT expected_columns;
            EXECUTE constraint_query INTO STRICT expected_constraints;
            EXECUTE index_query INTO STRICT expected_indexes;
            EXECUTE format($readiness$
                CREATE FUNCTION identity.period_transfer_vote_proof_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog
                RETURN identity.personal_session_generation_grants_ok() AND (
                    SELECT count(*)=1 AND coalesce(bool_and(c.relkind='r'
                        AND c.relowner=to_regrole('craftos_identity_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND NOT has_table_privilege('craftos_host_runtime',c.oid,
                            'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime',c.oid,'SELECT,INSERT,UPDATE,REFERENCES')
                        AND NOT EXISTS (SELECT 1 FROM aclexplode(coalesce(c.relacl,acldefault('r',c.relowner))) acl
                            WHERE acl.grantee<>c.relowner OR acl.grantor<>c.relowner)
                        AND NOT EXISTS (SELECT 1 FROM pg_attribute a CROSS JOIN LATERAL
                            aclexplode(CASE WHEN cardinality(a.attacl)>0 THEN a.attacl ELSE NULL::aclitem[] END) acl WHERE a.attrelid=c.oid
                                AND (acl.grantee<>c.relowner OR acl.grantor<>c.relowner))
                        AND NOT EXISTS (SELECT 1 FROM pg_policy p WHERE p.polrelid=c.oid)
                        AND NOT EXISTS (SELECT 1 FROM pg_trigger t WHERE t.tgrelid=c.oid AND NOT t.tgisinternal)),false)
                    FROM pg_class c WHERE c.oid='identity.period_transfer_vote_proof'::regclass)
                AND (SELECT count(*)=2 AND coalesce(bool_and(c.conrelid='identity.period_transfer_vote_proof'::regclass
                    AND c.connamespace='identity'::regnamespace AND c.convalidated AND c.conenforced
                    AND NOT c.condeferrable AND NOT c.condeferred AND (
                        (c.conname='fk_transfer_proof_vote' AND c.confrelid='time_tracking.period_transfer_vote'::regclass)
                        OR (c.conname='fk_transfer_proof_intent' AND c.confrelid='time_tracking.period_transfer_recheck_intent'::regclass))),false)
                    FROM pg_constraint c WHERE c.contype='f'
                        AND c.confrelid IN ('time_tracking.period_transfer_vote'::regclass,
                            'time_tracking.period_transfer_recheck_intent'::regclass)
                        AND c.connamespace<>'time_tracking'::regnamespace)
                AND NOT EXISTS (SELECT 1 FROM pg_auth_members WHERE member=to_regrole('craftos_identity_owner'))
                AND (SELECT count(*)=1 AND coalesce(bool_and(member=to_regrole('craftos_host_migrator')
                    AND set_option AND NOT inherit_option AND NOT admin_option),false)
                    FROM pg_auth_members WHERE roleid=to_regrole('craftos_identity_owner'))
                AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
                AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
                AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
                AND (
                    SELECT count(*)=1 AND coalesce(bool_and(p.proowner=to_regrole('craftos_identity_owner')
                        AND NOT p.prosecdef AND p.provolatile='s' AND p.prorettype='boolean'::regtype
                        AND p.pronargs=0 AND p.proconfig=ARRAY['search_path=pg_catalog']
                        AND has_schema_privilege('craftos_host_runtime','identity','USAGE')
                        AND NOT has_schema_privilege('craftos_host_runtime','identity','CREATE,USAGE WITH GRANT OPTION')
                        AND has_function_privilege('craftos_host_runtime',p.oid,'EXECUTE')
                        AND NOT has_function_privilege('craftos_host_runtime',p.oid,'EXECUTE WITH GRANT OPTION')
                        AND (SELECT count(*)=1 FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) acl
                            WHERE acl.grantee=to_regrole('craftos_host_runtime') AND acl.grantor=p.proowner
                                AND acl.privilege_type='EXECUTE' AND NOT acl.is_grantable)
                        AND NOT EXISTS (SELECT 1 FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) acl
                            WHERE NOT (acl.grantee=p.proowner AND acl.grantor=p.proowner)
                                AND NOT (acl.grantee=to_regrole('craftos_host_runtime') AND acl.grantor=p.proowner
                                    AND acl.privilege_type='EXECUTE' AND NOT acl.is_grantable))),false)
                    FROM pg_proc p WHERE p.oid=to_regprocedure('identity.period_transfer_vote_proof_grants_ok()'))
            $readiness$,column_query,expected_columns::text,constraint_query,expected_constraints::text,
                index_query,expected_indexes::text);
            PERFORM set_config('search_path',old_path,true);
        END $contract$;
        REVOKE ALL ON FUNCTION identity.period_transfer_vote_proof_grants_ok() FROM PUBLIC,craftos_host_runtime;
        GRANT EXECUTE ON FUNCTION identity.period_transfer_vote_proof_grants_ok() TO craftos_host_runtime;
        DO $verified$
        BEGIN
            IF identity.period_transfer_vote_proof_grants_ok() IS NOT TRUE THEN
                RAISE EXCEPTION 'Invalid inert Identity transfer proof contract.';
            END IF;
        END $verified$;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $owner$
        BEGIN
            IF current_user<>'craftos_identity_owner' THEN
                RAISE EXCEPTION USING ERRCODE='42501', MESSAGE='Transfer proof downgrade requires its module owner.';
            END IF;
        END $owner$;
        LOCK TABLE identity.period_transfer_vote_proof IN ACCESS EXCLUSIVE MODE;
        CREATE POLICY transfer_proof_down_empty ON identity.period_transfer_vote_proof
            FOR SELECT TO craftos_identity_owner USING (current_user='craftos_identity_owner');
        DO $history$
        BEGIN
            IF EXISTS (SELECT 1 FROM identity.period_transfer_vote_proof) THEN
                RAISE EXCEPTION USING ERRCODE='0A000', MESSAGE='Existing transfer proof history cannot be removed.';
            END IF;
        END $history$;
        DROP POLICY transfer_proof_down_empty ON identity.period_transfer_vote_proof;
        DROP FUNCTION identity.period_transfer_vote_proof_grants_ok();
        DROP TABLE identity.period_transfer_vote_proof;
        """);
}

using CraftOS.TimeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftOS.TimeTracking.Infrastructure.Migrations;

// Inert module-local journal. No runtime data policy, receipt integration,
// reconciliation intent or cross-module write. No vote can yet be recorded
// by an application or counted as authorization.
[DbContext(typeof(TimeTrackingDbContext))]
[Migration("20261223191000_PeriodTransferVoteJournal")]
public sealed class PeriodTransferVoteJournal : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $preflight$
        BEGIN
            IF time_tracking.period_transfer_metadata_grants_ok() IS NOT TRUE THEN
                RAISE EXCEPTION 'Existing transfer metadata contract differs.';
            END IF;
        END $preflight$;

        -- Shared identifier namespace within the exact tenant/company.
        -- Future kinds require an explicit migration. An isolated registry
        -- row is never a request, vote, session proof or authorization.
        CREATE TABLE time_tracking.period_transfer_id (
            tenant_id uuid NOT NULL,
            company_id uuid NOT NULL,
            id uuid NOT NULL,
            request_id uuid NOT NULL,
            recipient character varying(8) NOT NULL,
            kind text NOT NULL,
            CONSTRAINT pk_transfer_id PRIMARY KEY(tenant_id,company_id,id),
            CONSTRAINT uq_transfer_id_request UNIQUE(tenant_id,company_id,id,recipient,kind),
            CONSTRAINT uq_transfer_id_vote UNIQUE(tenant_id,company_id,id,request_id,recipient,kind),
            CONSTRAINT ck_transfer_id_valid CHECK (
                tenant_id<>'00000000-0000-0000-0000-000000000000'::uuid
                AND company_id<>'00000000-0000-0000-0000-000000000000'::uuid
                AND id<>'00000000-0000-0000-0000-000000000000'::uuid
                AND request_id<>'00000000-0000-0000-0000-000000000000'::uuid),
            CONSTRAINT ck_transfer_id_recipient CHECK(recipient::text='Payroll' OR recipient::text='Projects'),
            CONSTRAINT ck_transfer_id_kind CHECK((kind='Request' AND request_id=id)
                OR (kind='Vote' AND request_id<>id) OR (kind='Recheck' AND request_id<>id))
        );

        -- These are references to both exact existing immutable internal
        -- pins. The future authorized adapter will resolve their *actual*
        -- branch, version, original predecessor and seal under locks, not
        -- copy possibly conflicting values into another journal. The
        -- application must validate Basis.Valid; these FKs alone do not
        -- establish an allowed transfer or permit an old predecessor skip.
        CREATE TABLE time_tracking.period_transfer_request (
            tenant_id uuid NOT NULL,
            company_id uuid NOT NULL,
            request_id uuid NOT NULL,
            recipient character varying(8) NOT NULL,
            id_kind text NOT NULL DEFAULT 'Request',
            original_period_id uuid NOT NULL,
            successor_period_id uuid NOT NULL,
            predecessor_period_id uuid,
            predecessor_receipt_id uuid,
            applicant_account_id uuid NOT NULL,
            applicant_membership_id uuid NOT NULL,
            applicant_employee_id uuid NOT NULL,
            applicant_branch_id uuid NOT NULL,
            applicant_team_id uuid,
            applicant_workplace_revision bigint NOT NULL,
            applicant_workplace_key text NOT NULL,
            requested_at_utc_ticks bigint NOT NULL,
            basis_key text NOT NULL,
            CONSTRAINT pk_transfer_request PRIMARY KEY(tenant_id,company_id,request_id),
            CONSTRAINT uq_transfer_request_basis UNIQUE(tenant_id,company_id,request_id,recipient,basis_key),
            CONSTRAINT fk_transfer_request_id FOREIGN KEY(tenant_id,company_id,request_id,recipient,id_kind)
                REFERENCES time_tracking.period_transfer_id(tenant_id,company_id,id,recipient,kind) ON DELETE RESTRICT,
            CONSTRAINT fk_transfer_request_original_approval FOREIGN KEY(tenant_id,company_id,original_period_id,recipient)
                REFERENCES time_tracking.period_transfer_approval_pin(tenant_id,company_id,period_id,recipient) ON DELETE RESTRICT,
            CONSTRAINT fk_transfer_request_successor_approval FOREIGN KEY(tenant_id,company_id,successor_period_id,recipient)
                REFERENCES time_tracking.period_transfer_approval_pin(tenant_id,company_id,period_id,recipient) ON DELETE RESTRICT,
            CONSTRAINT fk_transfer_request_original_seal FOREIGN KEY(tenant_id,company_id,original_period_id,recipient)
                REFERENCES time_tracking.period_transfer_seal_pin(tenant_id,company_id,period_id,recipient) ON DELETE RESTRICT,
            CONSTRAINT fk_transfer_request_successor_seal FOREIGN KEY(tenant_id,company_id,successor_period_id,recipient)
                REFERENCES time_tracking.period_transfer_seal_pin(tenant_id,company_id,period_id,recipient) ON DELETE RESTRICT,
            -- The existing exact unique receipt-pin index already contains
            -- receipt_id. Both optional IDs must be absent or both present.
            CONSTRAINT fk_transfer_request_predecessor_receipt FOREIGN KEY
                (tenant_id,company_id,predecessor_period_id,recipient,predecessor_receipt_id)
                REFERENCES time_tracking.period_transfer_receipt_pin(tenant_id,company_id,period_id,recipient,receipt_id)
                ON DELETE RESTRICT,
            CONSTRAINT ck_transfer_request_kind CHECK(id_kind='Request'),
            CONSTRAINT ck_transfer_request_ids CHECK(
                original_period_id<>'00000000-0000-0000-0000-000000000000'::uuid
                AND successor_period_id<>'00000000-0000-0000-0000-000000000000'::uuid
                AND request_id<>original_period_id AND request_id<>successor_period_id
                AND original_period_id<>successor_period_id
                AND applicant_account_id<>'00000000-0000-0000-0000-000000000000'::uuid
                AND applicant_membership_id<>'00000000-0000-0000-0000-000000000000'::uuid
                AND applicant_employee_id<>'00000000-0000-0000-0000-000000000000'::uuid
                AND applicant_branch_id<>'00000000-0000-0000-0000-000000000000'::uuid
                AND (applicant_team_id IS NULL OR applicant_team_id<>'00000000-0000-0000-0000-000000000000'::uuid)),
            CONSTRAINT ck_transfer_request_predecessor CHECK(
                (predecessor_period_id IS NULL AND predecessor_receipt_id IS NULL)
                OR (predecessor_period_id IS NOT NULL AND predecessor_receipt_id IS NOT NULL
                    AND predecessor_period_id<>'00000000-0000-0000-0000-000000000000'::uuid
                    AND predecessor_receipt_id<>'00000000-0000-0000-0000-000000000000'::uuid
                    AND predecessor_period_id<>request_id AND predecessor_receipt_id<>request_id
                    AND predecessor_period_id<>original_period_id AND predecessor_period_id<>successor_period_id)),
            CONSTRAINT ck_transfer_request_basis CHECK(applicant_workplace_revision>0
                AND requested_at_utc_ticks>=0 AND requested_at_utc_ticks<=3155378975999999999
                AND length(applicant_workplace_key)=64 AND (applicant_workplace_key COLLATE "C") !~ '[^0-9A-F]'
                AND length(basis_key)=64 AND (basis_key COLLATE "C") !~ '[^0-9A-F]')
        );

        CREATE TABLE time_tracking.period_transfer_vote (
            tenant_id uuid NOT NULL,
            company_id uuid NOT NULL,
            request_id uuid NOT NULL,
            recipient character varying(8) NOT NULL,
            vote_id uuid NOT NULL,
            id_kind text NOT NULL DEFAULT 'Vote',
            side text NOT NULL,
            decision_kind text NOT NULL,
            decided_at_utc_ticks bigint NOT NULL,
            signer_account_id uuid NOT NULL,
            signer_membership_id uuid NOT NULL,
            signer_employee_id uuid NOT NULL,
            signer_branch_id uuid NOT NULL,
            signer_team_id uuid,
            workplace_revision bigint NOT NULL,
            workplace_key text NOT NULL,
            permission_revision bigint NOT NULL,
            basis_key text NOT NULL,
            purpose_key text NOT NULL,
            protected_witness text NOT NULL,
            protected_witness_key text NOT NULL,
            CONSTRAINT pk_transfer_vote PRIMARY KEY(tenant_id,company_id,vote_id),
            CONSTRAINT fk_transfer_vote_id FOREIGN KEY(tenant_id,company_id,vote_id,request_id,recipient,id_kind)
                REFERENCES time_tracking.period_transfer_id(tenant_id,company_id,id,request_id,recipient,kind)
                ON DELETE RESTRICT,
            CONSTRAINT fk_transfer_vote_request FOREIGN KEY(tenant_id,company_id,request_id,recipient,basis_key)
                REFERENCES time_tracking.period_transfer_request(tenant_id,company_id,request_id,recipient,basis_key)
                ON DELETE RESTRICT,
            CONSTRAINT uq_transfer_vote_side UNIQUE(tenant_id,company_id,request_id,recipient,side),
            CONSTRAINT uq_transfer_vote_account UNIQUE(tenant_id,company_id,request_id,recipient,signer_account_id),
            CONSTRAINT uq_transfer_vote_member UNIQUE(tenant_id,company_id,request_id,recipient,signer_membership_id),
            CONSTRAINT uq_transfer_vote_employee UNIQUE(tenant_id,company_id,request_id,recipient,signer_employee_id),
            -- Future exact Identity-owner FK candidate: all fields are
            -- NOT NULL. The canonical purpose binds the nullable team,
            -- revision, decision, time and basis without NULL FK bypass.
            -- No cross-schema permission or FK is introduced here.
            CONSTRAINT uq_transfer_vote_identity_proof UNIQUE(tenant_id,company_id,request_id,recipient,side,vote_id,
                signer_account_id,signer_membership_id,signer_employee_id,signer_branch_id,purpose_key,protected_witness_key),
            CONSTRAINT ck_transfer_vote_kind CHECK(id_kind='Vote'
                AND (side='Original' OR side='New') AND (decision_kind='Approve' OR decision_kind='Reject')),
            CONSTRAINT ck_transfer_vote_signer CHECK(
                signer_account_id<>'00000000-0000-0000-0000-000000000000'::uuid
                AND signer_membership_id<>'00000000-0000-0000-0000-000000000000'::uuid
                AND signer_employee_id<>'00000000-0000-0000-0000-000000000000'::uuid
                AND signer_branch_id<>'00000000-0000-0000-0000-000000000000'::uuid
                AND (signer_team_id IS NULL OR signer_team_id<>'00000000-0000-0000-0000-000000000000'::uuid)
                AND workplace_revision>0 AND permission_revision>0
                AND decided_at_utc_ticks>=0 AND decided_at_utc_ticks<=3155378975999999999),
            CONSTRAINT ck_transfer_vote_digests CHECK(
                length(workplace_key)=64 AND (workplace_key COLLATE "C") !~ '[^0-9A-F]'
                AND length(basis_key)=64 AND (basis_key COLLATE "C") !~ '[^0-9A-F]'
                AND length(purpose_key)=64 AND (purpose_key COLLATE "C") !~ '[^0-9A-F]'),
            -- Digest of exact opaque witness ciphertext, never of credentials.
            -- This byte binding is not validation of Data Protection or a
            -- current generation: the stored row is always non-countable
            -- until the future separately authorized verification succeeds.
            CONSTRAINT ck_transfer_vote_protected_witness CHECK(length(protected_witness)>=1 AND length(protected_witness)<=16384
                AND (protected_witness COLLATE "C") !~ '[^A-Za-z0-9_-]'
                AND length(protected_witness_key)=64 AND (protected_witness_key COLLATE "C") !~ '[^0-9A-F]'
                AND protected_witness_key=upper(encode(sha256(convert_to(protected_witness,'UTF8')),'hex')))
        );

        -- The separately approved targeted recheck can refer only to one
        -- exact prior vote. It is an immutable intent, not another vote,
        -- an authorization, a reconciliation result or a recipient receipt.
        CREATE TABLE time_tracking.period_transfer_recheck_intent (
            tenant_id uuid NOT NULL,
            company_id uuid NOT NULL,
            request_id uuid NOT NULL,
            recipient character varying(8) NOT NULL,
            intent_id uuid NOT NULL,
            id_kind text NOT NULL DEFAULT 'Recheck',
            prior_vote_id uuid NOT NULL,
            prior_side text NOT NULL,
            prior_account_id uuid NOT NULL,
            prior_membership_id uuid NOT NULL,
            prior_employee_id uuid NOT NULL,
            prior_branch_id uuid NOT NULL,
            prior_purpose_key text NOT NULL,
            prior_witness_key text NOT NULL,
            basis_key text NOT NULL,
            actor_side text NOT NULL,
            actor_account_id uuid NOT NULL,
            actor_membership_id uuid NOT NULL,
            actor_employee_id uuid NOT NULL,
            actor_branch_id uuid NOT NULL,
            actor_team_id uuid,
            actor_workplace_revision bigint NOT NULL,
            actor_workplace_key text NOT NULL,
            actor_permission_revision bigint NOT NULL,
            requested_at_utc_ticks bigint NOT NULL,
            purpose_key text NOT NULL,
            actor_protected_witness text NOT NULL,
            actor_protected_witness_key text NOT NULL,
            CONSTRAINT pk_transfer_recheck_intent PRIMARY KEY(tenant_id,company_id,intent_id),
            CONSTRAINT fk_transfer_recheck_intent_id FOREIGN KEY(tenant_id,company_id,intent_id,request_id,recipient,id_kind)
                REFERENCES time_tracking.period_transfer_id(tenant_id,company_id,id,request_id,recipient,kind) ON DELETE RESTRICT,
            CONSTRAINT fk_transfer_recheck_intent_request FOREIGN KEY(tenant_id,company_id,request_id,recipient,basis_key)
                REFERENCES time_tracking.period_transfer_request(tenant_id,company_id,request_id,recipient,basis_key) ON DELETE RESTRICT,
            CONSTRAINT fk_transfer_recheck_prior_vote FOREIGN KEY(tenant_id,company_id,request_id,recipient,prior_side,
                prior_vote_id,prior_account_id,prior_membership_id,prior_employee_id,prior_branch_id,prior_purpose_key,prior_witness_key)
                REFERENCES time_tracking.period_transfer_vote(tenant_id,company_id,request_id,recipient,side,vote_id,
                    signer_account_id,signer_membership_id,signer_employee_id,signer_branch_id,purpose_key,protected_witness_key)
                ON DELETE RESTRICT,
            -- Candidate exact non-null receipt reference only. Additional
            -- Identity owner REFERENCES needs separate explicit approval.
            -- No cross-schema permission or FK is introduced here.
            CONSTRAINT uq_transfer_recheck_intent_exact UNIQUE(tenant_id,company_id,request_id,recipient,intent_id,
                prior_vote_id,prior_side,prior_purpose_key,prior_witness_key,actor_side,actor_account_id,
                actor_membership_id,actor_employee_id,actor_branch_id,purpose_key,actor_protected_witness_key),
            CONSTRAINT ck_transfer_recheck_kind CHECK(id_kind='Recheck' AND intent_id<>prior_vote_id
                AND (prior_side='Original' OR prior_side='New') AND (actor_side='Original' OR actor_side='New')
                AND actor_side<>prior_side),
            CONSTRAINT ck_transfer_recheck_actor CHECK(
                actor_account_id<>'00000000-0000-0000-0000-000000000000'::uuid
                AND actor_membership_id<>'00000000-0000-0000-0000-000000000000'::uuid
                AND actor_employee_id<>'00000000-0000-0000-0000-000000000000'::uuid
                AND actor_branch_id<>'00000000-0000-0000-0000-000000000000'::uuid
                AND (actor_team_id IS NULL OR actor_team_id<>'00000000-0000-0000-0000-000000000000'::uuid)
                AND actor_account_id<>prior_account_id AND actor_membership_id<>prior_membership_id
                AND actor_employee_id<>prior_employee_id AND actor_branch_id<>prior_branch_id
                AND actor_workplace_revision>0 AND actor_permission_revision>0
                AND requested_at_utc_ticks>=0 AND requested_at_utc_ticks<=3155378975999999999),
            CONSTRAINT ck_transfer_recheck_keys CHECK(
                length(actor_workplace_key)=64 AND (actor_workplace_key COLLATE "C") !~ '[^0-9A-F]'
                AND length(purpose_key)=64 AND (purpose_key COLLATE "C") !~ '[^0-9A-F]'
                AND length(actor_protected_witness)>=1
                AND length(actor_protected_witness)<=16384
                AND (actor_protected_witness COLLATE "C") !~ '[^A-Za-z0-9_-]'
                AND length(actor_protected_witness_key)=64 AND (actor_protected_witness_key COLLATE "C") !~ '[^0-9A-F]'
                AND actor_protected_witness_key<>prior_witness_key
                AND actor_protected_witness_key=upper(encode(sha256(convert_to(actor_protected_witness,'UTF8')),'hex')))
        );

        ALTER TABLE time_tracking.period_transfer_id ENABLE ROW LEVEL SECURITY;
        ALTER TABLE time_tracking.period_transfer_id FORCE ROW LEVEL SECURITY;
        ALTER TABLE time_tracking.period_transfer_request ENABLE ROW LEVEL SECURITY;
        ALTER TABLE time_tracking.period_transfer_request FORCE ROW LEVEL SECURITY;
        ALTER TABLE time_tracking.period_transfer_vote ENABLE ROW LEVEL SECURITY;
        ALTER TABLE time_tracking.period_transfer_vote FORCE ROW LEVEL SECURITY;
        ALTER TABLE time_tracking.period_transfer_recheck_intent ENABLE ROW LEVEL SECURITY;
        ALTER TABLE time_tracking.period_transfer_recheck_intent FORCE ROW LEVEL SECURITY;
        REVOKE ALL ON time_tracking.period_transfer_id,time_tracking.period_transfer_request,time_tracking.period_transfer_vote,
            time_tracking.period_transfer_recheck_intent
            FROM PUBLIC,craftos_host_runtime;

        -- Snapshot only these new inert tables at trusted migration time.
        -- The existing metadata-pin catalog contract remains untouched.
        DO $journal_contract$
        DECLARE
            old_path text:=current_setting('search_path');
            expected_columns jsonb;
            expected_constraints jsonb;
            expected_indexes jsonb;
            column_query text := $snapshot$
                SELECT jsonb_agg(jsonb_build_object('table',c.relname,'column',a.attname,'number',a.attnum,
                    'type',format_type(a.atttypid,a.atttypmod),'notnull',a.attnotnull,'generated',a.attgenerated::text,
                    'expression',pg_get_expr(d.adbin,d.adrelid,false)) ORDER BY c.relname COLLATE "C",a.attnum)
                FROM pg_class c JOIN pg_attribute a ON a.attrelid=c.oid
                    LEFT JOIN pg_attrdef d ON d.adrelid=a.attrelid AND d.adnum=a.attnum
                WHERE c.relnamespace='time_tracking'::regnamespace
                    AND (c.relname='period_transfer_id' OR c.relname='period_transfer_request' OR c.relname='period_transfer_vote' OR c.relname='period_transfer_recheck_intent')
                    AND a.attnum>0 AND NOT a.attisdropped
            $snapshot$;
            constraint_query text := $snapshot$
                SELECT jsonb_agg(jsonb_build_object('table',r.relname,'name',c.conname,'type',c.contype::text,
                    'definition',pg_get_constraintdef(c.oid,false),'validated',c.convalidated,
                    'enforced',c.conenforced,'deferrable',c.condeferrable,'deferred',c.condeferred)
                    ORDER BY r.relname COLLATE "C",c.conname COLLATE "C")
                FROM pg_constraint c JOIN pg_class r ON r.oid=c.conrelid
                WHERE r.relnamespace='time_tracking'::regnamespace
                    AND (r.relname='period_transfer_id' OR r.relname='period_transfer_request' OR r.relname='period_transfer_vote' OR r.relname='period_transfer_recheck_intent')
            $snapshot$;
            index_query text := $snapshot$
                SELECT jsonb_agg(jsonb_build_object('table',r.relname,'name',c.relname,
                    'definition',pg_get_indexdef(i.indexrelid,0,false),'unique',i.indisunique,
                    'primary',i.indisprimary,'valid',i.indisvalid,'ready',i.indisready,'live',i.indislive,
                    'nulls_not_distinct',i.indnullsnotdistinct) ORDER BY r.relname COLLATE "C",c.relname COLLATE "C")
                FROM pg_index i JOIN pg_class c ON c.oid=i.indexrelid JOIN pg_class r ON r.oid=i.indrelid
                WHERE r.relnamespace='time_tracking'::regnamespace
                    AND (r.relname='period_transfer_id' OR r.relname='period_transfer_request' OR r.relname='period_transfer_vote' OR r.relname='period_transfer_recheck_intent')
            $snapshot$;
        BEGIN
            PERFORM set_config('search_path','pg_catalog',true);
            EXECUTE column_query INTO STRICT expected_columns;
            EXECUTE constraint_query INTO STRICT expected_constraints;
            EXECUTE index_query INTO STRICT expected_indexes;
            EXECUTE format($readiness$
                CREATE FUNCTION time_tracking.period_transfer_vote_journal_structure_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog
                RETURN time_tracking.period_transfer_metadata_grants_ok() AND (
                    SELECT count(*)=4 AND coalesce(bool_and(c.relkind='r'
                        AND c.relowner=to_regrole('craftos_time_tracking_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND NOT EXISTS (SELECT 1 FROM pg_policy p WHERE p.polrelid=c.oid)
                        AND NOT EXISTS (SELECT 1 FROM pg_trigger t WHERE t.tgrelid=c.oid AND NOT t.tgisinternal)),false)
                    FROM pg_class c WHERE c.relnamespace='time_tracking'::regnamespace
                        AND (c.relname='period_transfer_id' OR c.relname='period_transfer_request' OR c.relname='period_transfer_vote' OR c.relname='period_transfer_recheck_intent'))
                AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
                AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
                AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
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
                    FROM pg_proc p WHERE p.oid=to_regprocedure('time_tracking.period_transfer_vote_journal_structure_ok()'))
            $readiness$,column_query,expected_columns::text,constraint_query,expected_constraints::text,
                index_query,expected_indexes::text);
            PERFORM set_config('search_path',old_path,true);
        END $journal_contract$;
        CREATE FUNCTION time_tracking.period_transfer_vote_journal_grants_ok() RETURNS boolean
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
        -- Only these existing catalog-only boolean checks are callable by runtime.
        REVOKE ALL ON FUNCTION time_tracking.period_transfer_vote_journal_structure_ok()
            FROM PUBLIC,craftos_host_runtime;
        REVOKE ALL ON FUNCTION time_tracking.period_transfer_vote_journal_grants_ok()
            FROM PUBLIC,craftos_host_runtime;
        GRANT EXECUTE ON FUNCTION time_tracking.period_transfer_vote_journal_structure_ok() TO craftos_host_runtime;
        GRANT EXECUTE ON FUNCTION time_tracking.period_transfer_vote_journal_grants_ok() TO craftos_host_runtime;
        DO $journal_verify$
        BEGIN
            IF time_tracking.period_transfer_vote_journal_grants_ok() IS NOT TRUE THEN
                RAISE EXCEPTION 'Invalid inert transfer journal contract.';
            END IF;
        END $journal_verify$;
        """);

    // An inert empty journal is reversible. No request, identifier or vote
    // history may ever be removed to downgrade. No CASCADE; a later exact
    // Identity FK must also prevent removal. Temporary owner policies are
    // transaction-local DDL and roll back on every refusal.
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $journal_owner$
        BEGIN
            IF current_user <> 'craftos_time_tracking_owner' THEN
                RAISE EXCEPTION USING ERRCODE='42501', MESSAGE='Transfer journal downgrade requires its module owner.';
            END IF;
        END $journal_owner$;
        LOCK TABLE time_tracking.period_transfer_id,time_tracking.period_transfer_request,time_tracking.period_transfer_vote,
            time_tracking.period_transfer_recheck_intent
            IN ACCESS EXCLUSIVE MODE;
        CREATE POLICY transfer_id_down_empty ON time_tracking.period_transfer_id
            FOR SELECT TO craftos_time_tracking_owner USING (current_user='craftos_time_tracking_owner');
        CREATE POLICY transfer_request_down_empty ON time_tracking.period_transfer_request
            FOR SELECT TO craftos_time_tracking_owner USING (current_user='craftos_time_tracking_owner');
        CREATE POLICY transfer_vote_down_empty ON time_tracking.period_transfer_vote
            FOR SELECT TO craftos_time_tracking_owner USING (current_user='craftos_time_tracking_owner');
        CREATE POLICY transfer_recheck_down_empty ON time_tracking.period_transfer_recheck_intent
            FOR SELECT TO craftos_time_tracking_owner USING (current_user='craftos_time_tracking_owner');
        DO $history$
        BEGIN
            IF EXISTS (SELECT 1 FROM time_tracking.period_transfer_id)
                OR EXISTS (SELECT 1 FROM time_tracking.period_transfer_request)
                OR EXISTS (SELECT 1 FROM time_tracking.period_transfer_vote)
                OR EXISTS (SELECT 1 FROM time_tracking.period_transfer_recheck_intent)
            THEN RAISE EXCEPTION USING ERRCODE='0A000', MESSAGE='Existing transfer journal history cannot be removed.';
            END IF;
        END $history$;
        DROP POLICY transfer_recheck_down_empty ON time_tracking.period_transfer_recheck_intent;
        DROP POLICY transfer_vote_down_empty ON time_tracking.period_transfer_vote;
        DROP POLICY transfer_request_down_empty ON time_tracking.period_transfer_request;
        DROP POLICY transfer_id_down_empty ON time_tracking.period_transfer_id;
        DROP FUNCTION time_tracking.period_transfer_vote_journal_grants_ok();
        DROP FUNCTION time_tracking.period_transfer_vote_journal_structure_ok();
        DROP TABLE time_tracking.period_transfer_recheck_intent;
        DROP TABLE time_tracking.period_transfer_vote;
        DROP TABLE time_tracking.period_transfer_request;
        DROP TABLE time_tracking.period_transfer_id;
        """);
}

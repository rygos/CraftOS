-- Disposable host_smoke database only, after the normal role bootstrap and migrations.
-- Never infer freshness from missing rows. These synthetic digests exercise binding
-- and uniqueness only. No verified-factor handoff or account writer is installed.
BEGIN;
SET LOCAL ROLE craftos_identity_owner;
SET LOCAL search_path = pg_catalog;

DO $preflight$
BEGIN
    IF current_user <> 'craftos_identity_owner' OR NOT EXISTS (
        SELECT FROM pg_roles WHERE rolname = current_user AND NOT
            (rolcanlogin OR rolsuper OR rolbypassrls OR rolinherit OR rolcreaterole OR rolcreatedb OR rolreplication))
        OR EXISTS (SELECT FROM pg_auth_members WHERE member = current_user::regrole)
        OR (SELECT count(*) = 1 AND bool_and(member = 'craftos_host_migrator'::regrole
            AND set_option AND NOT inherit_option AND NOT admin_option)
            FROM pg_auth_members WHERE roleid = current_user::regrole) IS NOT TRUE
        OR (SELECT nspowner FROM pg_namespace WHERE oid = 'identity'::regnamespace) <> current_user::regrole
        OR identity.runtime_grants_ok() IS NOT TRUE OR identity.access_grants_ok() IS NOT TRUE
        OR identity.factor_grants_ok() IS NOT TRUE OR identity.period_transfer_vote_proof_grants_ok() IS NOT TRUE
    THEN RAISE EXCEPTION 'Unexpected Identity prerequisites'; END IF;
END $preflight$;

CREATE TABLE identity.installation_bootstrap_claim (
    singleton smallint CONSTRAINT pk_bootstrap_singleton PRIMARY KEY DEFAULT 1 CHECK (singleton = 1),
    installation_id uuid NOT NULL CONSTRAINT ck_installation_v4 CHECK (uuid_extract_version(installation_id) IS NOT DISTINCT FROM 4),
    claim_id uuid NOT NULL UNIQUE CHECK (uuid_extract_version(claim_id) IS NOT DISTINCT FROM 4),
    target_id uuid NOT NULL CHECK (uuid_extract_version(target_id) IS NOT DISTINCT FROM 4),
    freshness_digest text COLLATE "C" NOT NULL,
    target_identity_digest text COLLATE "C" NOT NULL,
    activation_digest text COLLATE "C" NOT NULL,
    activated_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL,
    reserved_at timestamptz NOT NULL,
    state text NOT NULL DEFAULT 'pending' CHECK (state = 'pending'),
    CONSTRAINT ck_bootstrap_digests CHECK (freshness_digest ~ '^[0-9A-F]{64}$' AND freshness_digest <> repeat('0',64)
       AND target_identity_digest ~ '^[0-9A-F]{64}$' AND target_identity_digest <> repeat('0',64)
       AND activation_digest ~ '^[0-9A-F]{64}$' AND activation_digest <> repeat('0',64)
       AND freshness_digest <> activation_digest AND freshness_digest <> target_identity_digest
       AND activation_digest <> target_identity_digest),
    CONSTRAINT ck_bootstrap_window CHECK (isfinite(activated_at) AND isfinite(expires_at) AND activated_at <= reserved_at
       AND reserved_at < expires_at AND expires_at - activated_at <= interval '15 minutes')
);
CREATE TABLE identity.installation_bootstrap_audit (
    claim_id uuid NOT NULL REFERENCES identity.installation_bootstrap_claim(claim_id),
    action text NOT NULL CHECK (action IN ('reserve','consume')),
    origin text NOT NULL CHECK (origin = 'local_operator'),
    occurred_at timestamptz NOT NULL,
    PRIMARY KEY (claim_id, action)
);
ALTER TABLE identity.installation_bootstrap_claim ENABLE ROW LEVEL SECURITY;
ALTER TABLE identity.installation_bootstrap_claim FORCE ROW LEVEL SECURITY;
ALTER TABLE identity.installation_bootstrap_audit ENABLE ROW LEVEL SECURITY;
ALTER TABLE identity.installation_bootstrap_audit FORCE ROW LEVEL SECURITY;
REVOKE ALL ON identity.installation_bootstrap_claim, identity.installation_bootstrap_audit
    FROM PUBLIC, craftos_host_runtime;

CREATE POLICY claim_read ON identity.installation_bootstrap_claim
    FOR SELECT TO craftos_identity_owner USING (true);
CREATE POLICY claim_reserve ON identity.installation_bootstrap_claim
    FOR INSERT TO craftos_identity_owner WITH CHECK (state = 'pending' AND reserved_at < expires_at);
CREATE POLICY bootstrap_audit_read ON identity.installation_bootstrap_audit
    FOR SELECT TO craftos_identity_owner USING (true);
CREATE POLICY bootstrap_audit_append ON identity.installation_bootstrap_audit
    FOR INSERT TO craftos_identity_owner WITH CHECK (pg_trigger_depth() = 1 AND action = 'reserve'
        AND EXISTS (SELECT FROM identity.installation_bootstrap_claim c
            WHERE c.claim_id = installation_bootstrap_audit.claim_id
              AND c.reserved_at = installation_bootstrap_audit.occurred_at AND c.state = 'pending'));

-- The clock is sampled by the database. The original end is never moved.
-- AFTER INSERT ensures that an ignored conflict cannot invent an audit event.
CREATE FUNCTION identity.record_bootstrap_reservation() RETURNS trigger
LANGUAGE plpgsql SECURITY INVOKER SET search_path = pg_catalog AS $body$
BEGIN
    IF TG_OP = 'TRUNCATE' THEN
        RAISE EXCEPTION 'Bootstrap history cannot be truncated' USING ERRCODE = '42501';
    END IF;
    IF TG_WHEN = 'BEFORE' THEN
        NEW.reserved_at := clock_timestamp();
        RETURN NEW;
    END IF;
    IF clock_timestamp() >= NEW.expires_at THEN
        RAISE EXCEPTION 'Reservation expired' USING ERRCODE = '23514';
    END IF;
    INSERT INTO identity.installation_bootstrap_audit (claim_id, action, origin, occurred_at)
        VALUES (NEW.claim_id, 'reserve', 'local_operator', NEW.reserved_at);
    RETURN NULL;
END $body$;
REVOKE ALL ON FUNCTION identity.record_bootstrap_reservation() FROM PUBLIC, craftos_host_runtime;
CREATE TRIGGER stamp_reservation BEFORE INSERT ON identity.installation_bootstrap_claim
    FOR EACH ROW EXECUTE FUNCTION identity.record_bootstrap_reservation();
CREATE TRIGGER audit_reservation AFTER INSERT ON identity.installation_bootstrap_claim
    FOR EACH ROW EXECUTE FUNCTION identity.record_bootstrap_reservation();
CREATE TRIGGER keep_claim BEFORE TRUNCATE ON identity.installation_bootstrap_claim
    FOR EACH STATEMENT EXECUTE FUNCTION identity.record_bootstrap_reservation();
CREATE TRIGGER keep_audit BEFORE TRUNCATE ON identity.installation_bootstrap_audit
    FOR EACH STATEMENT EXECUTE FUNCTION identity.record_bootstrap_reservation();

-- Rollback-only synthetic assertions under FORCE RLS. No reset or consume path.
DO $probe$
DECLARE
    c identity.installation_bootstrap_claim%ROWTYPE;
    start_at timestamptz := clock_timestamp() - interval '1 second';
    i integer;
    failed_constraint text;
    expected text[] := ARRAY['ck_installation_v4','ck_bootstrap_digests','ck_bootstrap_digests',
                             'ck_bootstrap_digests','ck_bootstrap_window','ck_bootstrap_window'];
    installation uuid := gen_random_uuid();
    claim uuid := gen_random_uuid();
    target uuid := gen_random_uuid();
    lower_bound timestamptz;
    upper_bound timestamptz;
BEGIN
    IF (SELECT count(*) = 2 AND bool_and(relowner = current_user::regrole AND relrowsecurity
        AND relforcerowsecurity AND row_security_active(oid)
        AND NOT has_table_privilege('craftos_host_runtime', oid,
            'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
        AND NOT has_any_column_privilege('craftos_host_runtime', oid,'SELECT,INSERT,UPDATE,REFERENCES')
        AND NOT EXISTS (SELECT FROM pg_attribute col CROSS JOIN LATERAL
            aclexplode(CASE WHEN cardinality(col.attacl)>0 THEN col.attacl END) acl
            WHERE col.attrelid = pg_class.oid AND (acl.grantee <> relowner OR acl.grantor <> relowner))
        AND NOT EXISTS (SELECT FROM aclexplode(coalesce(relacl,acldefault('r',relowner))) a
            WHERE a.grantee <> relowner OR a.grantor <> relowner))
        FROM pg_class WHERE oid IN ('identity.installation_bootstrap_claim'::regclass,
            'identity.installation_bootstrap_audit'::regclass)) IS NOT TRUE
        OR NOT EXISTS (SELECT FROM pg_proc p WHERE p.oid = 'identity.record_bootstrap_reservation()'::regprocedure
            AND p.proowner = current_user::regrole AND NOT p.prosecdef
            AND NOT EXISTS (SELECT FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) acl
                WHERE acl.grantee <> p.proowner OR acl.grantor <> p.proowner))
        OR has_function_privilege('craftos_host_runtime','identity.record_bootstrap_reservation()', 'EXECUTE')
    THEN RAISE EXCEPTION 'Unexpected bootstrap access'; END IF;

    -- Fail the actual audit INSERT in a subtransaction. No reservation may survive.
    BEGIN
        ALTER TABLE identity.installation_bootstrap_audit ADD CONSTRAINT reject_test_audit CHECK (action <> 'reserve');
        INSERT INTO identity.installation_bootstrap_claim
            (installation_id, claim_id, target_id, freshness_digest, target_identity_digest,
             activation_digest, activated_at, expires_at)
        VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), repeat('A',64), repeat('B',64),
            repeat('C',64), start_at, start_at + interval '15 minutes');
        RAISE EXCEPTION 'Audit failure ignored';
    EXCEPTION WHEN check_violation THEN
        GET STACKED DIAGNOSTICS failed_constraint = CONSTRAINT_NAME;
        IF failed_constraint IS DISTINCT FROM 'reject_test_audit' THEN RAISE; END IF;
    END;
    IF EXISTS (SELECT FROM identity.installation_bootstrap_claim)
        OR EXISTS (SELECT FROM identity.installation_bootstrap_audit)
    THEN RAISE EXCEPTION 'Partial reservation after failed audit'; END IF;

    FOR i IN 1..7 LOOP
        BEGIN
            INSERT INTO identity.installation_bootstrap_claim
                (installation_id, claim_id, target_id, freshness_digest, target_identity_digest,
                 activation_digest, activated_at, expires_at)
            VALUES (CASE WHEN i=1 THEN '00000000-0000-1000-8000-000000000001'::uuid ELSE gen_random_uuid() END,
                gen_random_uuid(), gen_random_uuid(), repeat('A',64), repeat('B',64),
                repeat(CASE i WHEN 2 THEN '0' WHEN 3 THEN 'A' WHEN 4 THEN 'c' ELSE 'C' END,64),
                CASE WHEN i=5 THEN start_at + interval '1 minute' ELSE start_at END,
                CASE i WHEN 6 THEN start_at + interval '15 minutes 1 microsecond'
                       WHEN 7 THEN start_at ELSE start_at + interval '15 minutes' END);
            RAISE EXCEPTION 'Invalid reservation accepted (%)', i;
        EXCEPTION
            WHEN check_violation THEN
                GET STACKED DIAGNOSTICS failed_constraint = CONSTRAINT_NAME;
                IF i = 7 OR failed_constraint IS DISTINCT FROM expected[i] THEN RAISE; END IF;
            WHEN insufficient_privilege THEN
                IF i <> 7 THEN RAISE; END IF;
        END;
    END LOOP;
    lower_bound := clock_timestamp();
    INSERT INTO identity.installation_bootstrap_claim
        (installation_id, claim_id, target_id, freshness_digest, target_identity_digest,
         activation_digest, activated_at, expires_at, reserved_at)
    VALUES (installation, claim, target, repeat('A',64), repeat('B',64),
        repeat('C',64), start_at, start_at + interval '15 minutes', '-infinity')
    RETURNING * INTO STRICT c;
    upper_bound := clock_timestamp();
    IF NOT isfinite(c.reserved_at) OR c.reserved_at NOT BETWEEN lower_bound AND upper_bound
    THEN RAISE EXCEPTION 'Unexpected database reservation timestamp'; END IF;
    BEGIN
        INSERT INTO identity.installation_bootstrap_audit VALUES (c.claim_id,'reserve','local_operator',c.reserved_at);
        RAISE EXCEPTION 'Direct matching audit accepted';
    EXCEPTION WHEN insufficient_privilege THEN NULL;
    END;
    BEGIN
        INSERT INTO identity.installation_bootstrap_claim
            (installation_id, claim_id, target_id, freshness_digest, target_identity_digest,
             activation_digest, activated_at, expires_at)
        VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), repeat('D',64), repeat('E',64),
            repeat('F',64), start_at, start_at + interval '15 minutes');
        RAISE EXCEPTION 'Second reservation accepted';
    EXCEPTION WHEN unique_violation THEN
        GET STACKED DIAGNOSTICS failed_constraint = CONSTRAINT_NAME;
        IF failed_constraint IS DISTINCT FROM 'pk_bootstrap_singleton' THEN RAISE; END IF;
    END;
    INSERT INTO identity.installation_bootstrap_claim
        (installation_id, claim_id, target_id, freshness_digest, target_identity_digest,
         activation_digest, activated_at, expires_at)
    VALUES (installation, gen_random_uuid(), gen_random_uuid(), repeat('D',64), repeat('E',64),
        repeat('F',64), start_at, start_at + interval '15 minutes') ON CONFLICT DO NOTHING;
    IF FOUND THEN RAISE EXCEPTION 'Conflict inserted another claim'; END IF;
    BEGIN
        INSERT INTO identity.installation_bootstrap_audit VALUES (c.claim_id,'consume','local_operator',clock_timestamp());
        RAISE EXCEPTION 'Direct audit accepted';
    EXCEPTION WHEN insufficient_privilege THEN NULL;
    END;
    UPDATE identity.installation_bootstrap_claim SET state = 'consumed';
    IF FOUND THEN RAISE EXCEPTION 'Unverified consumption'; END IF;
    UPDATE identity.installation_bootstrap_claim SET target_id = gen_random_uuid();
    IF FOUND THEN RAISE EXCEPTION 'Claim replaced'; END IF;
    DELETE FROM identity.installation_bootstrap_claim;
    IF FOUND THEN RAISE EXCEPTION 'Claim removed'; END IF;
    UPDATE identity.installation_bootstrap_audit SET action = 'consume';
    IF FOUND THEN RAISE EXCEPTION 'Audit changed'; END IF;
    DELETE FROM identity.installation_bootstrap_audit;
    IF FOUND THEN RAISE EXCEPTION 'Audit removed'; END IF;
    BEGIN
        TRUNCATE identity.installation_bootstrap_audit;
        RAISE EXCEPTION 'Audit truncated';
    EXCEPTION WHEN insufficient_privilege THEN NULL;
    END;
    BEGIN
        TRUNCATE identity.installation_bootstrap_claim, identity.installation_bootstrap_audit;
        RAISE EXCEPTION 'Bootstrap history truncated';
    EXCEPTION WHEN insufficient_privilege THEN NULL;
    END;
    IF (SELECT count(*) FROM identity.installation_bootstrap_claim) <> 1 OR NOT EXISTS (
        SELECT FROM identity.installation_bootstrap_claim WHERE singleton = 1 AND state = 'pending'
        AND installation_id = installation AND claim_id = claim AND target_id = target
        AND freshness_digest = repeat('A',64) AND target_identity_digest = repeat('B',64)
        AND activation_digest = repeat('C',64) AND activated_at = start_at
        AND expires_at = start_at + interval '15 minutes' AND reserved_at = c.reserved_at)
    THEN RAISE EXCEPTION 'Reservation changed'; END IF;
    IF (SELECT count(*) FROM identity.installation_bootstrap_audit) <> 1 OR NOT EXISTS (
        SELECT FROM identity.installation_bootstrap_audit WHERE claim_id = c.claim_id AND action = 'reserve'
        AND origin = 'local_operator' AND occurred_at = c.reserved_at)
    THEN RAISE EXCEPTION 'Missing or incorrect reservation audit'; END IF;
END $probe$;

SET LOCAL ROLE craftos_host_runtime;
DO $runtime$
DECLARE
    statement text;
BEGIN
    FOREACH statement IN ARRAY ARRAY[
        'SELECT * FROM identity.installation_bootstrap_claim',
        'SELECT * FROM identity.installation_bootstrap_audit',
        'INSERT INTO identity.installation_bootstrap_claim DEFAULT VALUES',
        'INSERT INTO identity.installation_bootstrap_audit DEFAULT VALUES',
        'UPDATE identity.installation_bootstrap_claim SET state = ''pending''',
        'UPDATE identity.installation_bootstrap_audit SET action = ''reserve''',
        'DELETE FROM identity.installation_bootstrap_claim',
        'DELETE FROM identity.installation_bootstrap_audit',
        'TRUNCATE identity.installation_bootstrap_audit',
        'TRUNCATE identity.installation_bootstrap_claim, identity.installation_bootstrap_audit',
        'SELECT identity.record_bootstrap_reservation()']
    LOOP
        BEGIN
            EXECUTE statement;
            RAISE EXCEPTION 'Runtime permitted %', statement;
        EXCEPTION WHEN insufficient_privilege THEN NULL;
        END;
    END LOOP;
END $runtime$;
ROLLBACK;

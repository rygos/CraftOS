using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftOS.Identity.Migrations;

// SQL-only provenance. Neither a normal migration nor a restore of an empty
// account table issues a claim. There is deliberately no reset operation.
[DbContext(typeof(IdentityDbContext))]
[Migration("20261226013000_FirstAdministrator")]
public sealed class FirstAdministrator : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        -- An independent, immutable bit on the account and the existing
        -- revision-1 audit distinguish a partially restored claim from no claim.
        ALTER TABLE identity.account ADD COLUMN initial_account boolean NOT NULL DEFAULT false;
        ALTER TABLE identity.account ALTER COLUMN initial_account SET DEFAULT
            (session_user = 'craftos_host_migrator' AND current_setting('craftos.initial_user', true) IS NOT NULL);
        CREATE UNIQUE INDEX uq_first_origin ON identity.account (initial_account) WHERE initial_account;
        CREATE UNIQUE INDEX uq_first_change ON identity.account_audit (action) WHERE action = 'account.initialized';
        CREATE POLICY no_runtime_origin ON identity.account AS RESTRICTIVE FOR INSERT TO craftos_host_runtime
            WITH CHECK (NOT initial_account);
        CREATE POLICY no_runtime_initial_audit ON identity.account_audit AS RESTRICTIVE FOR INSERT TO craftos_host_runtime
            WITH CHECK (action <> 'account.initialized');

        CREATE TABLE identity.first_administrator (
            singleton boolean PRIMARY KEY DEFAULT true CHECK (singleton),
            installation_id uuid NOT NULL,
            decision_id uuid NOT NULL,
            operator_id uuid NOT NULL,
            user_id uuid NOT NULL UNIQUE REFERENCES identity.account(id) ON DELETE RESTRICT,
            issued_at timestamptz NOT NULL,
            expires_at timestamptz NOT NULL CHECK (expires_at = issued_at + interval '15 minutes'),
            activation_binding bytea NOT NULL CHECK (octet_length(activation_binding) = 32),
            server_id bigint NOT NULL,
            database_oid oid NOT NULL,
            marker_oid oid NOT NULL,
            postmaster_started timestamptz NOT NULL,
            CHECK (operator_id <> user_id AND installation_id <> decision_id)
        );
        CREATE TABLE identity.first_confirmation (
            user_id uuid PRIMARY KEY REFERENCES identity.first_administrator(user_id) ON DELETE RESTRICT,
            session_id uuid NOT NULL UNIQUE REFERENCES identity.access_grant(id) ON DELETE RESTRICT,
            confirmed_at timestamptz NOT NULL DEFAULT clock_timestamp()
        );
        ALTER TABLE identity.first_administrator ENABLE ROW LEVEL SECURITY;
        ALTER TABLE identity.first_administrator FORCE ROW LEVEL SECURITY;
        ALTER TABLE identity.first_confirmation ENABLE ROW LEVEL SECURITY;
        ALTER TABLE identity.first_confirmation FORCE ROW LEVEL SECURITY;
        REVOKE ALL ON identity.first_administrator, identity.first_confirmation FROM PUBLIC, craftos_host_runtime;

        -- The separate Migrator controls a quarantined fresh DB. These policies
        -- never grant the web role a provisioning capability, even with custom GUCs.
        CREATE POLICY initial_lookup ON identity.account FOR SELECT TO craftos_identity_owner
            USING (true);
        CREATE POLICY initial_change_read ON identity.account_audit FOR SELECT TO craftos_identity_owner
            -- A security-barrier audit view also reads as the table owner.
            -- It must never acquire this function-only read path.
            USING (current_user = 'craftos_identity_owner' AND action = 'account.initialized');
        CREATE POLICY initial_confirmation_read ON identity.first_confirmation FOR SELECT TO craftos_identity_owner
            USING (true);
        CREATE POLICY initial_account ON identity.account FOR INSERT TO craftos_identity_owner
            WITH CHECK (session_user = 'craftos_host_migrator' AND enabled AND initial_account AND revision = 1
                AND id::text = current_setting('craftos.initial_user', true) AND handle NOT LIKE 'dev-%');
        CREATE POLICY initial_login ON identity.login_key FOR INSERT TO craftos_identity_owner
            WITH CHECK (session_user = 'craftos_host_migrator' AND password_hash IS NULL AND revision = 1
                AND user_id::text = current_setting('craftos.initial_user', true));
        CREATE POLICY initial_change ON identity.account_audit FOR INSERT TO craftos_identity_owner
            WITH CHECK (session_user = 'craftos_host_migrator' AND action = 'account.initialized' AND revision = 1
                AND user_id::text = current_setting('craftos.initial_user', true)
                AND actor_id::text = current_setting('craftos.initial_operator', true));
        CREATE POLICY initial_invite ON identity.access_audit FOR INSERT TO craftos_identity_owner
            WITH CHECK (session_user = 'craftos_host_migrator' AND action = 'login.invited' AND grant_id IS NULL
                AND user_id::text = current_setting('craftos.initial_user', true)
                AND actor_id::text = current_setting('craftos.initial_operator', true));
        CREATE POLICY initial_read ON identity.first_administrator FOR SELECT TO craftos_identity_owner
            USING (true);
        CREATE POLICY initial_claim ON identity.first_administrator FOR INSERT TO craftos_identity_owner
            WITH CHECK (session_user = 'craftos_host_migrator'
                AND user_id::text = current_setting('craftos.initial_user', true)
                AND operator_id::text = current_setting('craftos.initial_operator', true)
                AND NOT has_database_privilege('craftos_host_runtime', current_database(), 'CONNECT'));

        GRANT INSERT (user_id, session_id) ON identity.first_confirmation TO craftos_host_runtime;

        -- The web principal gets no SELECT on either marker or on the audit.
        -- These constant-output checks run with an explicit, forced-RLS reader
        -- independent of the subject GUC. No arbitrary SQL or caller search path.
        CREATE FUNCTION identity.first_provenance_ok() RETURNS boolean
        LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog
        RETURN (
            SELECT count(*) = 4 AND bool_and(c.relrowsecurity AND c.relforcerowsecurity
                AND c.relowner = to_regrole('craftos_identity_owner') AND p.polpermissive
                AND p.polcmd = 'r' AND p.polroles = ARRAY[to_regrole('craftos_identity_owner')::oid]
                AND p.polqual IS NOT NULL AND pg_get_expr(p.polqual,p.polrelid) = expected.predicate)
            FROM (VALUES
                ('identity.first_administrator'::regclass, 'initial_read', 'true'),
                ('identity.first_confirmation'::regclass, 'initial_confirmation_read', 'true'),
                ('identity.account'::regclass, 'initial_lookup', 'true'),
                ('identity.account_audit'::regclass, 'initial_change_read',
                 $predicate$((CURRENT_USER = 'craftos_identity_owner'::name) AND ((action)::text = 'account.initialized'::text))$predicate$)
            ) expected(relation, policy, predicate)
            JOIN pg_class c ON c.oid = expected.relation
            JOIN pg_policy p ON p.polrelid = c.oid AND p.polname = expected.policy
        ) AND NOT EXISTS (
            SELECT FROM (SELECT id FROM identity.account WHERE initial_account) a
            FULL JOIN identity.first_administrator f ON f.user_id = a.id
            FULL JOIN (SELECT user_id, actor_id, revision FROM identity.account_audit
                       WHERE action = 'account.initialized') e ON e.user_id = f.user_id
            WHERE a.id IS NULL OR f.user_id IS NULL OR e.user_id IS NULL
                OR e.revision <> 1 OR e.actor_id <> f.operator_id
        ) AND NOT EXISTS (
            SELECT FROM identity.first_confirmation c LEFT JOIN identity.first_administrator f USING(user_id)
            WHERE f.user_id IS NULL OR c.confirmed_at < f.issued_at OR c.confirmed_at >= f.expires_at
        );
        REVOKE ALL ON FUNCTION identity.first_provenance_ok() FROM PUBLIC, craftos_host_runtime;

        CREATE FUNCTION identity.development_installation() RETURNS boolean
        LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog
        RETURN identity.first_provenance_ok() AND NOT EXISTS (SELECT FROM identity.first_administrator);
        REVOKE ALL ON FUNCTION identity.development_installation() FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION identity.development_installation() TO craftos_host_runtime;

        -- 0 ordinary, 1 enrollment only, 2 explicitly confirmed, 3 isolated.
        -- An interrupted enrollment cannot cross a postmaster restart. A
        -- changed cluster, DB or table identity cannot authorize a restored copy.
        CREATE FUNCTION identity.first_account_state(subject uuid) RETURNS integer
        LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path = pg_catalog
        RETURN CASE WHEN identity.first_provenance_ok() IS NOT TRUE THEN 3 ELSE coalesce((
            SELECT CASE
                WHEN f.server_id <> (pg_control_system()).system_identifier
                  OR f.database_oid <> (SELECT oid FROM pg_database WHERE datname = current_database())
                  OR f.marker_oid <> 'identity.first_administrator'::regclass::oid
                  OR pg_is_in_recovery() OR pg_last_wal_replay_lsn() IS NOT NULL THEN 3
                WHEN EXISTS (SELECT FROM identity.first_confirmation c WHERE c.user_id = subject) THEN 2
                WHEN f.postmaster_started = pg_postmaster_start_time()
                  AND f.issued_at <= clock_timestamp() AND f.expires_at > clock_timestamp() THEN 1
                ELSE 3 END
            FROM identity.first_administrator f WHERE f.user_id = subject
        ), 0) END;
        REVOKE ALL ON FUNCTION identity.first_account_state(uuid) FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION identity.first_account_state(uuid) TO craftos_host_runtime;
        -- Retain only a one-way binding of the initial digest. An inconsistent
        -- login row from a partial copy must never replace that decision.
        CREATE FUNCTION identity.first_activation_matches(subject uuid, fingerprint text, deadline timestamptz, version bigint)
        RETURNS boolean LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog
        RETURN subject::text = current_setting('craftos.actor_id',true) AND identity.first_provenance_ok()
            AND NOT EXISTS (SELECT FROM identity.first_administrator f WHERE f.user_id = subject
                AND (version IS DISTINCT FROM 1 OR f.expires_at IS DISTINCT FROM deadline
                    OR f.activation_binding IS DISTINCT FROM sha256(convert_to(fingerprint, 'UTF8'))));
        REVOKE ALL ON FUNCTION identity.first_activation_matches(uuid,text,timestamptz,bigint) FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION identity.first_activation_matches(uuid,text,timestamptz,bigint) TO craftos_host_runtime;
        CREATE POLICY first_confirm ON identity.first_confirmation FOR INSERT TO craftos_host_runtime
            WITH CHECK (user_id::text = current_setting('craftos.actor_id', true)
                AND identity.first_account_state(user_id) = 1
                AND EXISTS (SELECT FROM identity.second_factor t WHERE t.user_id = first_confirmation.user_id)
                AND EXISTS (SELECT FROM identity.login_key k WHERE k.user_id = first_confirmation.user_id
                    AND k.password_hash IS NOT NULL AND k.revision = 2)
                AND EXISTS (SELECT FROM identity.access_grant g WHERE g.id = first_confirmation.session_id
                    AND g.user_id = first_confirmation.user_id AND g.tenant_id IS NULL AND g.revoked_at IS NULL
                    AND g.expires_at > clock_timestamp() AND g.absolute_end > clock_timestamp()));
        -- The first invitation is never replaced or removed by a later invite
        -- or suspension. Its sole exchange is the normal password activation.
        CREATE POLICY first_no_invite ON identity.login_key AS RESTRICTIVE FOR INSERT TO craftos_host_runtime
            WITH CHECK (identity.first_account_state(user_id) = 0);
        CREATE POLICY first_no_replace ON identity.login_key AS RESTRICTIVE FOR UPDATE TO craftos_host_runtime
            WITH CHECK (password_hash IS NOT NULL OR identity.first_account_state(user_id) = 0);
        CREATE POLICY first_no_cancel ON identity.login_key AS RESTRICTIVE FOR DELETE TO craftos_host_runtime
            USING (identity.first_account_state(user_id) = 0);

        CREATE FUNCTION identity.first_administrator_grants_ok() RETURNS boolean
        LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog
        RETURN identity.first_provenance_ok() AND (
            SELECT count(DISTINCT c.oid) = 2 AND bool_and(
                c.relowner = to_regrole('craftos_identity_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'SELECT')
                AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'INSERT') =
                    (c.relname = 'first_confirmation' AND a.attname IN ('user_id','session_id')))
            FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
            WHERE c.relnamespace = 'identity'::regnamespace
              AND c.relname IN ('first_administrator','first_confirmation')
              AND a.attnum > 0 AND NOT a.attisdropped
        ) AND (
            SELECT count(*) = 5 FROM pg_proc p WHERE p.oid IN ('identity.first_account_state(uuid)'::regprocedure,
                'identity.first_activation_matches(uuid,text,timestamptz,bigint)'::regprocedure,
                'identity.first_provenance_ok()'::regprocedure, 'identity.development_installation()'::regprocedure,
                to_regprocedure('identity.first_administrator_grants_ok()'))
                AND p.proowner = to_regrole('craftos_identity_owner') AND p.prosecdef
                AND p.proconfig = ARRAY['search_path=pg_catalog']
                AND has_function_privilege('craftos_host_runtime', p.oid, 'EXECUTE') =
                    (p.proname <> 'first_provenance_ok')
                AND NOT EXISTS (SELECT FROM aclexplode(p.proacl) acl WHERE acl.grantee = 0)
        ) AND (SELECT count(*) = 4 FROM pg_policy
            WHERE polrelid IN ('identity.first_administrator'::regclass,'identity.first_confirmation'::regclass))
        AND EXISTS (SELECT FROM pg_policy WHERE polrelid = 'identity.first_confirmation'::regclass
            AND polname = 'first_confirm' AND polcmd = 'a' AND polwithcheck IS NOT NULL
            AND polroles = ARRAY[to_regrole('craftos_host_runtime')::oid])
        AND (SELECT count(*) = 5 FROM pg_policy WHERE NOT polpermissive
            AND ((polrelid = 'identity.login_key'::regclass
                    AND polname IN ('first_no_invite','first_no_replace','first_no_cancel'))
                OR (polrelid = 'identity.account'::regclass AND polname = 'no_runtime_origin')
                OR (polrelid = 'identity.account_audit'::regclass AND polname = 'no_runtime_initial_audit'))
            AND polroles = ARRAY[to_regrole('craftos_host_runtime')::oid]);
        REVOKE ALL ON FUNCTION identity.first_administrator_grants_ok() FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION identity.first_administrator_grants_ok() TO craftos_host_runtime;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("A downgrade must not discard the installation claim.");
}

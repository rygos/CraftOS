using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftOS.Identity.Migrations;

// This is deliberately separate from both tenant permissions and the legacy
// development flag. No web role can create, restore or withdraw an assignment.
[DbContext(typeof(IdentityDbContext))]
[Migration("20261226020000_AccountAdministration")]
public sealed class AccountAdministration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(Authority);
        migrationBuilder.Sql(FirstAssignment);
        migrationBuilder.Sql(Proof);
        migrationBuilder.Sql(Operations);
        migrationBuilder.Sql(UpdateGuard());
        migrationBuilder.Sql(Readiness);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("A downgrade must not discard assignments or withdrawals.");

    private const string Authority = """
        CREATE TABLE identity.account_administration (
            user_id uuid PRIMARY KEY REFERENCES identity.account(id) ON DELETE RESTRICT,
            decision_id uuid NOT NULL UNIQUE,
            operator_id uuid NOT NULL,
            granted_at timestamptz NOT NULL,
            server_id bigint NOT NULL,
            database_oid oid NOT NULL,
            marker_oid oid NOT NULL,
            revoked_at timestamptz,
            withdrawal_id uuid UNIQUE,
            withdrawn_by uuid,
            CHECK (user_id <> operator_id AND user_id <> decision_id AND decision_id <> operator_id),
            CHECK ((revoked_at IS NULL AND withdrawal_id IS NULL AND withdrawn_by IS NULL)
                OR (revoked_at IS NOT NULL AND withdrawal_id IS NOT NULL AND withdrawn_by IS NOT NULL
                    AND revoked_at >= granted_at AND withdrawal_id <> decision_id
                    AND withdrawal_id <> user_id AND withdrawn_by <> user_id AND withdrawal_id <> withdrawn_by))
        );
        CREATE TABLE identity.account_admin_proof (
            session_id uuid PRIMARY KEY REFERENCES identity.access_grant(id) ON DELETE RESTRICT,
            decision_id uuid NOT NULL REFERENCES identity.account_administration(decision_id) ON DELETE RESTRICT,
            session_digest text NOT NULL CHECK (length(session_digest) = 64),
            factor_digest bytea NOT NULL CHECK (octet_length(factor_digest) = 32),
            verified_at timestamptz NOT NULL,
            postmaster_started timestamptz NOT NULL
        );
        ALTER TABLE identity.account_administration ENABLE ROW LEVEL SECURITY;
        ALTER TABLE identity.account_administration FORCE ROW LEVEL SECURITY;
        ALTER TABLE identity.account_admin_proof ENABLE ROW LEVEL SECURITY;
        ALTER TABLE identity.account_admin_proof FORCE ROW LEVEL SECURITY;
        REVOKE ALL ON identity.account_administration, identity.account_admin_proof FROM PUBLIC, craftos_host_runtime;

        -- The owner is NOLOGIN. Test CURRENT_USER as well as policy membership
        -- so a security-barrier view cannot borrow an owner function's read path.
        CREATE POLICY management_account ON identity.account FOR SELECT TO craftos_identity_owner
            USING (current_user = 'craftos_identity_owner');
        CREATE POLICY management_factor ON identity.second_factor FOR SELECT TO craftos_identity_owner
            USING (current_user = 'craftos_identity_owner');
        CREATE POLICY management_login ON identity.login_key FOR SELECT TO craftos_identity_owner
            USING (current_user = 'craftos_identity_owner');
        CREATE POLICY management_grant ON identity.access_grant FOR SELECT TO craftos_identity_owner
            USING (current_user = 'craftos_identity_owner');
        CREATE POLICY management_read ON identity.account_administration FOR SELECT TO craftos_identity_owner
            USING (current_user = 'craftos_identity_owner');
        CREATE POLICY management_proof ON identity.account_admin_proof FOR SELECT TO craftos_identity_owner
            USING (current_user = 'craftos_identity_owner');
        CREATE POLICY management_stamp ON identity.account_admin_proof FOR INSERT TO craftos_identity_owner
            WITH CHECK (current_user = 'craftos_identity_owner' AND session_user = 'craftos_host_runtime');
        CREATE POLICY management_withdraw ON identity.account_administration FOR UPDATE TO craftos_identity_owner
            USING (session_user = 'craftos_host_migrator' AND revoked_at IS NULL)
            WITH CHECK (session_user = 'craftos_host_migrator' AND revoked_at IS NOT NULL);
        CREATE POLICY management_event ON identity.access_audit FOR INSERT TO craftos_identity_owner
            WITH CHECK (pg_trigger_depth() >= 1 AND grant_id IS NULL
                AND action IN ('account-admin.assigned','account-admin.withdrawn') AND actor_id <> user_id);

        CREATE FUNCTION identity.assignment_live(a identity.account_administration) RETURNS boolean
        LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
        RETURN a.revoked_at IS NULL AND a.granted_at <= statement_timestamp()
            AND a.server_id = (pg_control_system()).system_identifier
            AND a.database_oid = (SELECT oid FROM pg_database WHERE datname = current_database())
            AND a.marker_oid = 'identity.account_administration'::regclass::oid
            AND NOT pg_is_in_recovery() AND pg_last_wal_replay_lsn() IS NULL;
        REVOKE ALL ON FUNCTION identity.assignment_live(identity.account_administration) FROM PUBLIC, craftos_host_runtime;

        CREATE FUNCTION identity.other_account_administrator(subject uuid) RETURNS boolean
        LANGUAGE sql VOLATILE SECURITY INVOKER SET search_path = pg_catalog
        RETURN EXISTS (
            SELECT FROM identity.account_administration a
            JOIN identity.account u ON u.id = a.user_id AND u.enabled AND u.handle NOT LIKE 'dev-%'
            JOIN identity.login_key k ON k.user_id = u.id AND k.password_hash IS NOT NULL
            JOIN identity.second_factor f ON f.user_id = u.id
            WHERE a.user_id <> subject AND identity.assignment_live(a)
        );
        REVOKE ALL ON FUNCTION identity.other_account_administrator(uuid) FROM PUBLIC, craftos_host_runtime;

        -- Maintenance can withdraw one *existing* decision. There is no inverse
        -- operation. The assignment itself keeps the tombstone on every backup.
        CREATE FUNCTION identity.guard_account_withdrawal() RETURNS trigger
        LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path = pg_catalog
        AS $withdraw$
        BEGIN
            IF TG_OP <> 'UPDATE' OR session_user <> 'craftos_host_migrator'
                OR current_setting('transaction_isolation') <> 'read committed'
                OR OLD.revoked_at IS NOT NULL OR NEW.revoked_at IS NULL
                OR (OLD.user_id, OLD.decision_id, OLD.operator_id, OLD.granted_at,
                    OLD.server_id, OLD.database_oid, OLD.marker_oid) IS DISTINCT FROM
                   (NEW.user_id, NEW.decision_id, NEW.operator_id, NEW.granted_at,
                    NEW.server_id, NEW.database_oid, NEW.marker_oid) THEN
                RAISE EXCEPTION USING ERRCODE = '42501', MESSAGE = 'Invalid account administration withdrawal.';
            END IF;
            PERFORM pg_advisory_xact_lock(147546112, 411);
            IF NOT identity.assignment_live(OLD) OR NOT identity.other_account_administrator(OLD.user_id) THEN
                RAISE EXCEPTION USING ERRCODE = '23514', MESSAGE = 'No eligible replacement administrator.';
            END IF;
            NEW.revoked_at = clock_timestamp();
            RETURN NEW;
        END;
        $withdraw$;
        REVOKE ALL ON FUNCTION identity.guard_account_withdrawal() FROM PUBLIC, craftos_host_runtime;
        CREATE TRIGGER protect_account_administration BEFORE UPDATE OR DELETE ON identity.account_administration
            FOR EACH ROW EXECUTE FUNCTION identity.guard_account_withdrawal();

        CREATE FUNCTION identity.withdraw_account_administration(subject uuid, decision uuid, request uuid, approver uuid)
        RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path = pg_catalog
        AS $revoke$
        BEGIN
            IF session_user <> 'craftos_host_migrator' OR current_user <> 'craftos_identity_owner'
                OR request IS NULL OR approver IS NULL OR request = '00000000-0000-0000-0000-000000000000'::uuid
                OR approver = '00000000-0000-0000-0000-000000000000'::uuid OR approver = subject THEN
                RAISE EXCEPTION USING ERRCODE = '42501', MESSAGE = 'Invalid maintenance authority.';
            END IF;
            PERFORM pg_advisory_xact_lock(147546112, 411);
            UPDATE identity.account_administration SET revoked_at = clock_timestamp(),
                withdrawal_id = request, withdrawn_by = approver
                WHERE user_id = subject AND decision_id = decision AND revoked_at IS NULL;
            RETURN FOUND;
        END;
        $revoke$;
        REVOKE ALL ON FUNCTION identity.withdraw_account_administration(uuid,uuid,uuid,uuid) FROM PUBLIC, craftos_host_runtime;

        CREATE FUNCTION identity.audit_account_assignment() RETURNS trigger
        LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path = pg_catalog
        AS $audit$
        BEGIN
            IF TG_OP = 'INSERT' THEN
                INSERT INTO identity.access_audit(id,user_id,actor_id,grant_id,action,occurred_at)
                    VALUES (NEW.decision_id,NEW.user_id,NEW.operator_id,NULL,'account-admin.assigned',NEW.granted_at);
            ELSE
                INSERT INTO identity.access_audit(id,user_id,actor_id,grant_id,action,occurred_at)
                    VALUES (NEW.withdrawal_id,NEW.user_id,NEW.withdrawn_by,NULL,'account-admin.withdrawn',NEW.revoked_at);
            END IF;
            RETURN NEW;
        END;
        $audit$;
        REVOKE ALL ON FUNCTION identity.audit_account_assignment() FROM PUBLIC, craftos_host_runtime;
        CREATE TRIGGER record_account_administration AFTER INSERT OR UPDATE ON identity.account_administration
            FOR EACH ROW EXECUTE FUNCTION identity.audit_account_assignment();
        """;

    // Install independently with an empty permission table. When the preceding
    // first-admin stage exists, consume exactly its independently approved claim.
    // No "first user" query, grant API, self-assignment or grant by an administrator.
    private const string FirstAssignment = """
        DO $bridge$
        BEGIN
            IF to_regclass('identity.first_administrator') IS NOT NULL THEN
                IF identity.first_administrator_grants_ok() IS NOT TRUE THEN
                    RAISE EXCEPTION USING ERRCODE = '42501', MESSAGE = 'Invalid initial account provenance.';
                END IF;
                CREATE POLICY management_backfill ON identity.account_administration FOR INSERT TO craftos_identity_owner
                    WITH CHECK (session_user = 'craftos_host_migrator');
                INSERT INTO identity.account_administration
                        (user_id,decision_id,operator_id,granted_at,server_id,database_oid,marker_oid)
                    SELECT f.user_id,f.decision_id,f.operator_id,f.issued_at,f.server_id,f.database_oid,
                           'identity.account_administration'::regclass::oid
                    FROM identity.first_administrator f
                    WHERE identity.first_account_state(f.user_id) = 1 OR (
                        identity.first_account_state(f.user_id) = 2 AND EXISTS (
                            SELECT FROM identity.second_factor t JOIN identity.login_key k USING(user_id)
                            WHERE t.user_id = f.user_id AND k.password_hash IS NOT NULL));
                DROP POLICY management_backfill ON identity.account_administration;
                CREATE POLICY management_initial ON identity.account_administration FOR INSERT TO craftos_identity_owner
                    WITH CHECK (session_user = 'craftos_host_migrator' AND pg_trigger_depth() = 1
                        AND EXISTS (SELECT FROM identity.first_administrator f
                                    WHERE (f.user_id,f.decision_id,f.operator_id,f.issued_at,f.server_id,f.database_oid)
                                    = (account_administration.user_id,account_administration.decision_id,
                                       account_administration.operator_id,account_administration.granted_at,
                                       account_administration.server_id,account_administration.database_oid)));
                CREATE FUNCTION identity.capture_first_assignment() RETURNS trigger
                LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path = pg_catalog
                AS $capture$
                BEGIN
                    INSERT INTO identity.account_administration
                            (user_id,decision_id,operator_id,granted_at,server_id,database_oid,marker_oid)
                        VALUES (NEW.user_id,NEW.decision_id,NEW.operator_id,NEW.issued_at,NEW.server_id,NEW.database_oid,
                                'identity.account_administration'::regclass::oid);
                    RETURN NEW;
                END;
                $capture$;
                REVOKE ALL ON FUNCTION identity.capture_first_assignment() FROM PUBLIC, craftos_host_runtime;
                CREATE TRIGGER register_first_assignment AFTER INSERT ON identity.first_administrator
                    FOR EACH ROW EXECUTE FUNCTION identity.capture_first_assignment();
            END IF;
        END;
        $bridge$;
        """;

    private const string Proof = """
        CREATE FUNCTION identity.management_filters_ok() RETURNS boolean
        LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
        RETURN (
            SELECT count(*) = 6 AND bool_and(c.relrowsecurity AND c.relforcerowsecurity
                AND c.relowner = to_regrole('craftos_identity_owner') AND p.polpermissive
                AND p.polcmd = 'r' AND p.polroles = ARRAY[to_regrole('craftos_identity_owner')::oid]
                AND p.polqual IS NOT NULL AND pg_get_expr(p.polqual,p.polrelid) =
                    $predicate$(CURRENT_USER = 'craftos_identity_owner'::name)$predicate$)
            FROM (VALUES
                ('identity.account_administration'::regclass, 'management_read'),
                ('identity.account_admin_proof'::regclass, 'management_proof'),
                ('identity.second_factor'::regclass, 'management_factor'),
                ('identity.login_key'::regclass, 'management_login'),
                ('identity.access_grant'::regclass, 'management_grant'),
                ('identity.account'::regclass, 'management_account')
            ) expected(relation, policy)
            JOIN pg_class c ON c.oid = expected.relation
            JOIN pg_policy p ON p.polrelid = c.oid AND p.polname = expected.policy
        );
        REVOKE ALL ON FUNCTION identity.management_filters_ok() FROM PUBLIC, craftos_host_runtime;

        CREATE FUNCTION identity.account_admin_development() RETURNS boolean
        LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog
        RETURN identity.management_filters_ok() AND NOT EXISTS (SELECT FROM identity.account_administration);
        REVOKE ALL ON FUNCTION identity.account_admin_development() FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION identity.account_admin_development() TO craftos_host_runtime;

        CREATE FUNCTION identity.account_factor_removable(subject uuid) RETURNS boolean
        LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog
        RETURN subject::text = current_setting('craftos.actor_id',true) AND identity.management_filters_ok()
            AND NOT EXISTS (SELECT FROM identity.account_administration a
                WHERE a.user_id = subject AND a.revoked_at IS NULL);
        REVOKE ALL ON FUNCTION identity.account_factor_removable(uuid) FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION identity.account_factor_removable(uuid) TO craftos_host_runtime;
        CREATE POLICY management_factor_retention ON identity.second_factor AS RESTRICTIVE
            FOR DELETE TO craftos_host_runtime USING (identity.account_factor_removable(user_id));

        -- The trusted application verifies password and TOTP. Only a new
        -- personal session and factor replay-counter write in this very
        -- transaction can produce a proof. No activation, renewal or API token.
        CREATE FUNCTION identity.record_account_proof(session_key uuid) RETURNS void
        LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path = pg_catalog
        AS $stamp$
            INSERT INTO identity.account_admin_proof
                (session_id,decision_id,session_digest,factor_digest,verified_at,postmaster_started)
            SELECT g.id,a.decision_id,g.digest,sha256(f.protected_key),g.issued_at,pg_postmaster_start_time()
            FROM identity.account_administration a
            JOIN identity.account u ON u.id = a.user_id AND u.enabled AND u.handle NOT LIKE 'dev-%'
            JOIN identity.login_key k ON k.user_id = u.id AND k.password_hash IS NOT NULL
            JOIN identity.second_factor f ON f.user_id = u.id
            JOIN identity.access_grant g ON g.user_id = u.id AND g.id = session_key
            WHERE session_user = 'craftos_host_runtime' AND current_setting('craftos.user_admin',true) = 'no'
              AND u.id::text = current_setting('craftos.actor_id',true)
              AND g.tenant_id IS NULL AND g.membership_id IS NULL AND g.revoked_at IS NULL
              AND g.xmin = pg_current_xact_id()::xid AND f.xmin = pg_current_xact_id()::xid
              AND g.issued_at >= a.granted_at AND g.issued_at <= clock_timestamp()
              AND g.issued_at >= clock_timestamp() - interval '30 seconds'
              AND g.expires_at = g.issued_at + interval '30 minutes'
              AND g.absolute_end = g.issued_at + interval '12 hours'
              AND f.last_step BETWEEN floor(extract(epoch FROM g.issued_at) / 30)::bigint - 1
                                  AND floor(extract(epoch FROM g.issued_at) / 30)::bigint
              AND identity.assignment_live(a) AND identity.management_filters_ok();
        $stamp$;
        REVOKE ALL ON FUNCTION identity.record_account_proof(uuid) FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION identity.record_account_proof(uuid) TO craftos_host_runtime;

        CREATE FUNCTION identity.account_admin_current() RETURNS boolean
        LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path = pg_catalog
        RETURN session_user = 'craftos_host_runtime' AND current_setting('craftos.user_admin',true) = 'no'
            AND EXISTS (
                SELECT FROM identity.account_administration a
                JOIN identity.account u ON u.id = a.user_id AND u.enabled AND u.handle NOT LIKE 'dev-%'
                JOIN identity.login_key k ON k.user_id = u.id AND k.password_hash IS NOT NULL
                JOIN identity.second_factor f ON f.user_id = u.id
                JOIN identity.account_admin_proof p ON p.decision_id = a.decision_id
                JOIN identity.access_grant g ON g.user_id = u.id AND g.id = p.session_id
                WHERE u.id::text = current_setting('craftos.actor_id',true)
                  AND g.id = nullif(current_setting('craftos.account_session',true),'')::uuid
                  AND g.digest = current_setting('craftos.account_digest',true) AND g.digest = p.session_digest
                  AND g.tenant_id IS NULL AND g.membership_id IS NULL AND g.revoked_at IS NULL
                  AND g.expires_at > clock_timestamp() AND g.absolute_end > clock_timestamp()
                  AND p.verified_at = g.issued_at AND p.verified_at >= a.granted_at
                  AND p.verified_at <= clock_timestamp() AND p.verified_at + interval '5 minutes' > clock_timestamp()
                  AND p.factor_digest = sha256(f.protected_key) AND p.postmaster_started = pg_postmaster_start_time()
                  AND identity.assignment_live(a) AND identity.management_filters_ok()
            );
        REVOKE ALL ON FUNCTION identity.account_admin_current() FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION identity.account_admin_current() TO craftos_host_runtime;
        """;

    private const string Operations = """
        -- Only these operations may cross accounts. The runtime keeps its
        -- original column grants. No new read policy on factors, keys or grants.
        CREATE POLICY managed_accounts ON identity.account FOR SELECT TO craftos_host_runtime
            USING (handle NOT LIKE 'dev-%' AND (SELECT identity.account_admin_current())
                AND (current_setting('craftos.account_operation',true) = 'list'
                    OR (current_setting('craftos.account_operation',true) IN ('change','invite')
                        AND id::text = current_setting('craftos.account_target',true))));
        CREATE POLICY managed_creation ON identity.account FOR INSERT TO craftos_host_runtime
            WITH CHECK (current_setting('craftos.account_operation',true) = 'create' AND identity.account_admin_current()
                AND enabled AND revision = 1 AND handle NOT LIKE 'dev-%' AND theme = 'light' AND density = 'standard');
        CREATE POLICY managed_event ON identity.account_audit FOR INSERT TO craftos_host_runtime
            WITH CHECK (identity.account_admin_current() AND actor_id::text = current_setting('craftos.actor_id',true)
                AND ((current_setting('craftos.account_operation',true) = 'create'
                        AND revision = 1 AND action = 'account.created')
                    OR (current_setting('craftos.account_operation',true) = 'change'
                        AND user_id::text = current_setting('craftos.account_target',true)
                        AND action IN ('account.renamed','account.enabled','account.suspended'))));
        CREATE POLICY managed_access_event ON identity.access_audit FOR INSERT TO craftos_host_runtime
            WITH CHECK (identity.account_admin_current() AND actor_id::text = current_setting('craftos.actor_id',true)
                AND grant_id IS NULL AND user_id::text = current_setting('craftos.account_target',true)
                AND ((current_setting('craftos.account_operation',true) = 'invite' AND action = 'login.invited')
                    OR (current_setting('craftos.account_operation',true) = 'change' AND action = 'access.suspended')));

        CREATE POLICY management_target ON identity.account FOR UPDATE TO craftos_identity_owner
            USING (id::text = current_setting('craftos.account_target',true)
                AND current_setting('craftos.account_operation',true) IN ('invite','change')
                AND handle NOT LIKE 'dev-%' AND identity.account_admin_current())
            WITH CHECK (id::text = current_setting('craftos.account_target',true)
                AND current_setting('craftos.account_operation',true) = 'change' AND identity.account_admin_current());
        CREATE POLICY management_suspend ON identity.access_grant FOR UPDATE TO craftos_identity_owner
            USING (user_id::text = current_setting('craftos.account_target',true)
                AND current_setting('craftos.account_operation',true) = 'change' AND revoked_at IS NULL)
            WITH CHECK (revoked_at IS NOT NULL);
        CREATE POLICY management_cancel ON identity.login_key FOR DELETE TO craftos_identity_owner
            USING (user_id::text = current_setting('craftos.account_target',true)
                AND current_setting('craftos.account_operation',true) = 'change' AND password_hash IS NULL);
        CREATE POLICY management_invite ON identity.login_key FOR INSERT TO craftos_identity_owner
            WITH CHECK (user_id::text = current_setting('craftos.account_target',true)
                AND current_setting('craftos.account_operation',true) = 'invite' AND password_hash IS NULL);
        CREATE POLICY management_replace ON identity.login_key FOR UPDATE TO craftos_identity_owner
            USING (user_id::text = current_setting('craftos.account_target',true)
                AND current_setting('craftos.account_operation',true) = 'invite' AND password_hash IS NULL)
            WITH CHECK (password_hash IS NULL);

        CREATE FUNCTION identity.invite_managed_account(subject uuid, digest text, deadline timestamptz)
        RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path = pg_catalog
        AS $invite$
        BEGIN
            IF (identity.account_admin_current() AND current_setting('craftos.account_operation',true) = 'invite'
                AND current_setting('craftos.account_target',true) = subject::text
                AND digest ~ '^[0-9A-F]{64}$' AND deadline <= clock_timestamp() + interval '15 minutes') IS NOT TRUE THEN
                RETURN false;
            END IF;
            PERFORM 1 FROM identity.account WHERE id = subject AND enabled AND handle NOT LIKE 'dev-%' FOR UPDATE;
            IF NOT FOUND OR NOT identity.account_admin_current() OR deadline <= clock_timestamp()
                OR EXISTS (SELECT FROM identity.account_administration WHERE user_id = subject)
                OR EXISTS (SELECT FROM identity.login_key WHERE user_id = subject AND password_hash IS NOT NULL) THEN
                RETURN false;
            END IF;
            -- Even an incomplete restore missing the assignment must never
            -- substitute a new invitation for the original installation claim.
            IF to_regclass('identity.first_administrator') IS NOT NULL THEN
                IF identity.first_account_state(subject) IS DISTINCT FROM 0 THEN RETURN false; END IF;
            END IF;
            INSERT INTO identity.login_key AS k (user_id, password_hash, code_digest, activate_before, revision)
                VALUES (subject,NULL,digest,deadline,1)
                ON CONFLICT (user_id) DO UPDATE SET code_digest = excluded.code_digest,
                    activate_before = excluded.activate_before, revision = k.revision + 1
                WHERE k.password_hash IS NULL;
            RETURN FOUND;
        END;
        $invite$;
        REVOKE ALL ON FUNCTION identity.invite_managed_account(uuid,text,timestamptz) FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION identity.invite_managed_account(uuid,text,timestamptz) TO craftos_host_runtime;

        CREATE FUNCTION identity.change_managed_account(subject uuid, expected bigint, new_name text, active boolean)
        RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path = pg_catalog
        AS $change$
        BEGIN
            IF (identity.account_admin_current() AND current_setting('craftos.account_operation',true) = 'change'
                AND current_setting('craftos.account_target',true) = subject::text
                AND (active OR subject::text <> current_setting('craftos.actor_id',true))
                AND length(new_name) BETWEEN 1 AND 120 AND new_name = btrim(new_name)
                AND new_name !~ '[[:cntrl:]]') IS NOT TRUE THEN
                RETURN false;
            END IF;
            PERFORM pg_advisory_xact_lock(147546112, 411);
            PERFORM pg_advisory_xact_lock(hashtext('craftos.account_status'), hashtext(replace(subject::text,'-','')));
            PERFORM 1 FROM identity.account WHERE id = subject AND revision = expected AND handle NOT LIKE 'dev-%' FOR UPDATE;
            IF NOT FOUND OR NOT identity.account_admin_current() THEN RETURN false; END IF;
            IF to_regclass('identity.first_administrator') IS NOT NULL THEN
                IF identity.first_account_state(subject) NOT IN (0,2) THEN RETURN false; END IF;
            END IF;
            IF NOT active AND EXISTS (SELECT FROM identity.account_administration
                                       WHERE user_id = subject AND revoked_at IS NULL)
                AND NOT identity.other_account_administrator(subject) THEN RETURN false; END IF;
            UPDATE identity.account SET display_name = new_name, enabled = active, revision = expected + 1
                WHERE id = subject AND revision = expected;
            IF NOT FOUND THEN RETURN false; END IF;
            IF NOT active THEN
                UPDATE identity.access_grant SET revoked_at = clock_timestamp()
                    WHERE user_id = subject AND revoked_at IS NULL;
                DELETE FROM identity.login_key WHERE user_id = subject AND password_hash IS NULL
                    AND NOT EXISTS (SELECT FROM identity.account_administration WHERE user_id = subject);
            END IF;
            RETURN true;
        END;
        $change$;
        REVOKE ALL ON FUNCTION identity.change_managed_account(uuid,bigint,text,boolean) FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION identity.change_managed_account(uuid,bigint,text,boolean) TO craftos_host_runtime;
        """;

    private static string UpdateGuard()
    {
        // Retain every existing privacy, trigger and grant check, including the
        // exact source comparison. Abort if the expected deployed guard drifted.
        const string oldBranch = "IF current_setting('craftos.user_admin', true) = 'yes'";
        const string newBranch = """
            IF (current_setting('craftos.user_admin', true) = 'yes'
                OR (current_user = 'craftos_identity_owner' AND pg_trigger_depth() = 1
                    AND current_setting('craftos.account_operation',true) = 'change'
                    AND current_setting('craftos.account_target',true) = OLD.id::text
                    AND (NEW.id,NEW.handle,NEW.theme,NEW.density) = (OLD.id,OLD.handle,OLD.theme,OLD.density)
                    AND NEW.revision = OLD.revision + 1 AND identity.account_admin_current()))
            """;
        var guard = AdministrativeDisplayNames.NameGuard.Replace(oldBranch, newBranch, StringComparison.Ordinal);
        return $$"""
            DO $upgrade$
            DECLARE
                original text := $original${{AdministrativeDisplayNames.NameGuard}}$original$;
                revised text := $revised${{guard}}$revised$;
                readiness text := pg_get_functiondef('identity.runtime_grants_ok()'::regprocedure);
            BEGIN
                IF identity.runtime_grants_ok() IS NOT TRUE OR original = revised
                    OR (SELECT prosrc FROM pg_proc WHERE oid = 'identity.guard_account_display_name()'::regprocedure)
                        IS DISTINCT FROM original
                    OR position(quote_literal(original) IN readiness) = 0 THEN
                    RAISE EXCEPTION USING ERRCODE = '42501', MESSAGE = 'Unexpected display-name guard.';
                END IF;
                CREATE OR REPLACE FUNCTION identity.guard_account_display_name() RETURNS trigger
                LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path = pg_catalog
                AS $guard${{guard}}$guard$;
                EXECUTE replace(readiness, quote_literal(original), quote_literal(revised));
                IF identity.runtime_grants_ok() IS NOT TRUE THEN
                    RAISE EXCEPTION USING ERRCODE = '42501', MESSAGE = 'Invalid display-name guard.';
                END IF;
            END;
            $upgrade$;
            """;
    }

    private const string Readiness = """
        CREATE FUNCTION identity.account_admin_grants_ok() RETURNS boolean
        LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog
        RETURN identity.management_filters_ok() AND (
            SELECT count(*) = 2 AND bool_and(c.relowner = to_regrole('craftos_identity_owner')
                AND c.relrowsecurity AND c.relforcerowsecurity
                AND NOT has_table_privilege('craftos_host_runtime', c.oid,
                    'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                AND NOT has_any_column_privilege('craftos_host_runtime', c.oid, 'SELECT,INSERT,UPDATE,REFERENCES'))
            FROM pg_class c WHERE c.oid IN ('identity.account_administration'::regclass, 'identity.account_admin_proof'::regclass)
        ) AND (
            SELECT count(*) = 13 AND bool_and(p.proowner = to_regrole('craftos_identity_owner')
                AND p.prosecdef = expected.exposed AND p.proconfig = ARRAY['search_path=pg_catalog']
                AND has_function_privilege('craftos_host_runtime', p.oid, 'EXECUTE') = expected.exposed
                AND NOT has_function_privilege('craftos_host_runtime', p.oid, 'EXECUTE WITH GRANT OPTION')
                AND NOT EXISTS (SELECT FROM aclexplode(p.proacl) acl WHERE acl.grantee = 0))
            FROM (VALUES
                ('identity.assignment_live(identity.account_administration)',false),
                ('identity.other_account_administrator(uuid)',false),
                ('identity.guard_account_withdrawal()',false),
                ('identity.withdraw_account_administration(uuid,uuid,uuid,uuid)',false),
                ('identity.audit_account_assignment()',false),
                ('identity.management_filters_ok()',false),
                ('identity.account_admin_development()',true),
                ('identity.account_factor_removable(uuid)',true),
                ('identity.record_account_proof(uuid)',true),
                ('identity.account_admin_current()',true),
                ('identity.invite_managed_account(uuid,text,timestamptz)',true),
                ('identity.change_managed_account(uuid,bigint,text,boolean)',true),
                ('identity.account_admin_grants_ok()',true)
            ) expected(signature,exposed)
            JOIN pg_proc p ON p.oid = to_regprocedure(expected.signature)
        ) AND (
            SELECT count(*) = 2 AND bool_and(t.tgenabled = 'O' AND t.tgqual IS NULL
                AND ((t.tgname = 'protect_account_administration' AND t.tgtype = 27
                      AND t.tgfoid = to_regprocedure('identity.guard_account_withdrawal()'))
                    OR (t.tgname = 'record_account_administration' AND t.tgtype = 21
                      AND t.tgfoid = to_regprocedure('identity.audit_account_assignment()'))))
            FROM pg_trigger t WHERE t.tgrelid = 'identity.account_administration'::regclass AND NOT t.tgisinternal
        ) AND EXISTS (
            SELECT FROM pg_policy WHERE polrelid = 'identity.second_factor'::regclass
                AND polname = 'management_factor_retention' AND NOT polpermissive AND polcmd = 'd'
                AND polroles = ARRAY[to_regrole('craftos_host_runtime')::oid]
        ) AND (to_regclass('identity.first_administrator') IS NULL OR EXISTS (
            SELECT FROM pg_trigger t JOIN pg_proc p ON p.oid = t.tgfoid
            WHERE t.tgrelid = to_regclass('identity.first_administrator') AND t.tgname = 'register_first_assignment'
              AND t.tgenabled = 'O' AND t.tgtype = 5 AND t.tgqual IS NULL
              AND p.oid = to_regprocedure('identity.capture_first_assignment()')
              AND p.proowner = to_regrole('craftos_identity_owner') AND NOT p.prosecdef
              AND p.proconfig = ARRAY['search_path=pg_catalog']
              AND NOT has_function_privilege('craftos_host_runtime', p.oid, 'EXECUTE')
        ));
        REVOKE ALL ON FUNCTION identity.account_admin_grants_ok() FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION identity.account_admin_grants_ok() TO craftos_host_runtime;
        """;
}

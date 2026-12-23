using CraftOS.Identity;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftOS.Identity.Migrations;

// SQL-only, reversible security control. No business rows are rewritten,
// no role or privilege is added. The four provenance columns belong only
// to this migration; preexisting privacy receipts remain unchanged.
[DbContext(typeof(IdentityDbContext))]
[Migration("20261223145500_AdministrativeDisplayNames")]
public sealed class AdministrativeDisplayNames : Migration
{
    internal const string Stamp = """
        BEGIN
            NEW.receipt_transaction = pg_current_xact_id();
            NEW.receipt_postmaster_started = pg_postmaster_start_time();
            NEW.receipt_database_oid = (SELECT oid FROM pg_database WHERE datname = current_database());
            NEW.receipt_system_identifier = (SELECT system_identifier FROM pg_control_system());
            RETURN NEW;
        END;
        """;

    internal const string NameGuard = """
        BEGIN
            IF OLD.display_name IS NOT DISTINCT FROM NEW.display_name THEN
                RETURN NEW;
            END IF;
            IF current_setting('craftos.user_admin', true) = 'yes'
                AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL THEN
                RETURN NEW;
            END IF;
            IF pg_trigger_depth() = 2
                AND OLD.id::text = current_setting('craftos.actor_id', true)
                AND NEW.id = OLD.id AND NEW.handle = OLD.handle AND NEW.enabled = OLD.enabled
                AND NEW.display_name = 'Persönliches Konto' AND NEW.theme = 'system' AND NEW.density = 'standard'
                AND NEW.revision = OLD.revision + 1
                AND EXISTS (
                    SELECT 1 FROM identity.privacy_receipt r
                    JOIN identity.privacy_receipt d ON d.case_id = r.case_id AND d.action = 'disclose'
                        AND (d.user_id, d.tenant_id, d.membership_id, d.scope) =
                            (r.user_id, r.tenant_id, r.membership_id, r.scope)
                    WHERE r.case_id::text = current_setting('craftos.profile_privacy_case', true)
                      AND r.action = 'erase' AND r.scope = 'tenant-and-profile'
                      AND r.user_id = OLD.id
                      AND r.tenant_id::text = current_setting('craftos.tenant_id', true)
                      AND r.membership_id::text = current_setting('craftos.membership_id', true)
                      AND r.receipt_transaction = pg_current_xact_id()
                      AND (r.receipt_postmaster_started, r.receipt_database_oid, r.receipt_system_identifier) =
                          (pg_postmaster_start_time(), (SELECT oid FROM pg_database WHERE datname = current_database()),
                           (SELECT system_identifier FROM pg_control_system()))
                      AND (d.receipt_postmaster_started, d.receipt_database_oid, d.receipt_system_identifier) =
                          (r.receipt_postmaster_started, r.receipt_database_oid, r.receipt_system_identifier)
                      AND d.receipt_transaction <> r.receipt_transaction
                      AND pg_xact_status(d.receipt_transaction) = 'committed'
                      AND d.occurred_at <= r.occurred_at AND r.occurred_at <= clock_timestamp()
                      AND d.occurred_at > clock_timestamp() - interval '5 minutes'
                ) THEN
                RETURN NEW;
            END IF;
            RAISE EXCEPTION USING ERRCODE = '42501',
                MESSAGE = 'Only platform user administration can change an account display name.';
        END;
        """;

    internal const string PrivacyReset = """
        DECLARE
            next_revision bigint;
        BEGIN
            IF NEW.action <> 'erase' OR NEW.scope <> 'tenant-and-profile' THEN
                RETURN NEW;
            END IF;
            -- The application proves the personal password/TOTP/ticket. The
            -- existing trusted runtime role is not a cryptographic proof
            -- boundary. A matching earlier committed disclosure, exact current
            -- provenance and the fixed reset are independent DB constraints.
            IF pg_trigger_depth() <> 1
                OR (NEW.user_id::text = current_setting('craftos.actor_id', true)
                    AND NEW.tenant_id::text = current_setting('craftos.tenant_id', true)
                    AND NEW.membership_id::text = current_setting('craftos.membership_id', true)
                    AND NEW.receipt_transaction = pg_current_xact_id()
                    AND (NEW.receipt_postmaster_started, NEW.receipt_database_oid, NEW.receipt_system_identifier) =
                        (pg_postmaster_start_time(), (SELECT oid FROM pg_database WHERE datname = current_database()),
                         (SELECT system_identifier FROM pg_control_system()))) IS NOT TRUE
                OR NEW.occurred_at > clock_timestamp()
                OR NOT EXISTS (
                    SELECT 1 FROM identity.privacy_receipt d
                    WHERE d.case_id = NEW.case_id AND d.action = 'disclose'
                      AND (d.user_id, d.tenant_id, d.membership_id, d.scope) =
                          (NEW.user_id, NEW.tenant_id, NEW.membership_id, NEW.scope)
                      AND (d.receipt_postmaster_started, d.receipt_database_oid, d.receipt_system_identifier) =
                          (NEW.receipt_postmaster_started, NEW.receipt_database_oid, NEW.receipt_system_identifier)
                      AND d.receipt_transaction <> NEW.receipt_transaction
                      AND pg_xact_status(d.receipt_transaction) = 'committed'
                      AND d.occurred_at <= NEW.occurred_at
                      AND d.occurred_at > clock_timestamp() - interval '5 minutes'
                ) THEN
                RAISE EXCEPTION USING ERRCODE = '42501', MESSAGE = 'Invalid private profile reset receipt.';
            END IF;
            PERFORM set_config('craftos.profile_privacy_case', NEW.case_id::text, true);
            UPDATE identity.account
                SET display_name = 'Persönliches Konto', theme = 'system', density = 'standard',
                    revision = revision + 1
                WHERE id = NEW.user_id AND enabled
                RETURNING revision INTO next_revision;
            IF NOT FOUND THEN
                RAISE EXCEPTION USING ERRCODE = '42501', MESSAGE = 'Invalid private profile reset account.';
            END IF;
            INSERT INTO identity.account_audit (user_id, revision, actor_id, action, occurred_at)
                VALUES (NEW.user_id, next_revision, NEW.user_id, 'account.privacy', NEW.occurred_at);
            PERFORM set_config('craftos.profile_privacy_case', '', true);
            RETURN NEW;
        END;
        """;

    // Exact previously deployed role predicate, preserved in Up and Down.
    internal const string OriginalReadiness = """
        (
            SELECT count(DISTINCT c.oid) = 2 AND bool_and(
                c.relowner = to_regrole('craftos_identity_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE')
                AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'SELECT') = (c.relname = 'account')
                AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') =
                    (c.relname = 'account' AND a.attname IN ('display_name','theme','density','enabled','revision')))
            FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
            WHERE c.relnamespace = 'identity'::regnamespace
              AND c.relname IN ('account','account_audit')
              AND a.attnum > 0 AND NOT a.attisdropped
        )
        """;

    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql($$"""
        ALTER TABLE identity.privacy_receipt
            ADD COLUMN receipt_transaction xid8,
            ADD COLUMN receipt_postmaster_started timestamp with time zone,
            ADD COLUMN receipt_database_oid oid,
            ADD COLUMN receipt_system_identifier bigint;

        CREATE FUNCTION identity.stamp_privacy_receipt() RETURNS trigger
        LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path = pg_catalog
        AS $stamp${{Stamp}}$stamp$;
        REVOKE ALL ON FUNCTION identity.stamp_privacy_receipt() FROM PUBLIC, craftos_host_runtime;
        CREATE TRIGGER privacy_receipt_stamp BEFORE INSERT ON identity.privacy_receipt
            FOR EACH ROW EXECUTE FUNCTION identity.stamp_privacy_receipt();

        CREATE FUNCTION identity.guard_account_display_name() RETURNS trigger
        LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path = pg_catalog
        AS $name_guard${{NameGuard}}$name_guard$;
        REVOKE ALL ON FUNCTION identity.guard_account_display_name() FROM PUBLIC, craftos_host_runtime;
        CREATE TRIGGER account_display_name_guard BEFORE UPDATE OF display_name ON identity.account
            FOR EACH ROW EXECUTE FUNCTION identity.guard_account_display_name();

        CREATE FUNCTION identity.reset_profile_from_privacy() RETURNS trigger
        LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path = pg_catalog
        AS $privacy_reset${{PrivacyReset}}$privacy_reset$;
        REVOKE ALL ON FUNCTION identity.reset_profile_from_privacy() FROM PUBLIC, craftos_host_runtime;
        CREATE TRIGGER privacy_profile_reset AFTER INSERT ON identity.privacy_receipt
            FOR EACH ROW EXECUTE FUNCTION identity.reset_profile_from_privacy();

        -- Preserve the existing permission checks and make guard drift visible
        -- through the existing bootstrap and Host readiness contract.
        CREATE OR REPLACE FUNCTION identity.runtime_grants_ok() RETURNS boolean
        LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
        RETURN {{OriginalReadiness}} AND EXISTS (
            SELECT 1 FROM pg_class c WHERE c.oid = 'identity.privacy_receipt'::regclass
                AND c.relowner = to_regrole('craftos_identity_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                AND has_function_privilege('craftos_host_runtime', 'pg_control_system()', 'EXECUTE')
        ) AND (
            SELECT count(*) = 4 AND coalesce(bool_and(coalesce(
                NOT a.attnotnull AND NOT a.atthasdef AND NOT a.attisdropped AND a.attnum > 0
                AND has_column_privilege('craftos_host_runtime', a.attrelid, a.attnum, 'SELECT')
                AND has_column_privilege('craftos_host_runtime', a.attrelid, a.attnum, 'INSERT')
                AND NOT has_column_privilege('craftos_host_runtime', a.attrelid, a.attnum, 'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                AND (
                    (a.attname = 'receipt_transaction' AND a.atttypid = 'xid8'::regtype)
                    OR (a.attname = 'receipt_postmaster_started' AND a.atttypid = 'timestamp with time zone'::regtype)
                    OR (a.attname = 'receipt_database_oid' AND a.atttypid = 'oid'::regtype)
                    OR (a.attname = 'receipt_system_identifier' AND a.atttypid = 'bigint'::regtype)
                ), false)), false)
            FROM pg_attribute a WHERE a.attrelid = 'identity.privacy_receipt'::regclass
                AND a.attname IN ('receipt_transaction','receipt_postmaster_started','receipt_database_oid','receipt_system_identifier')
        ) AND (
            SELECT count(*) = 3 AND coalesce(bool_and(coalesce(
                t.tgenabled = 'O' AND NOT t.tgisinternal AND t.tgconstraint = 0 AND t.tgnargs = 0
                AND t.tgqual IS NULL AND (
                    (t.tgrelid = 'identity.account'::regclass AND t.tgname = 'account_display_name_guard'
                     AND t.tgtype = 19 AND t.tgattr::text = (SELECT attnum::text FROM pg_attribute
                         WHERE attrelid = t.tgrelid AND attname = 'display_name' AND NOT attisdropped)
                     AND t.tgfoid = to_regprocedure('identity.guard_account_display_name()'))
                    OR (t.tgrelid = 'identity.privacy_receipt'::regclass AND t.tgname = 'privacy_profile_reset'
                     AND t.tgtype = 5 AND t.tgattr::text = ''
                     AND t.tgfoid = to_regprocedure('identity.reset_profile_from_privacy()'))
                    OR (t.tgrelid = 'identity.privacy_receipt'::regclass AND t.tgname = 'privacy_receipt_stamp'
                     AND t.tgtype = 7 AND t.tgattr::text = ''
                     AND t.tgfoid = to_regprocedure('identity.stamp_privacy_receipt()'))
                ), false)), false)
            FROM pg_trigger t WHERE t.tgrelid IN ('identity.account'::regclass, 'identity.privacy_receipt'::regclass)
                AND NOT t.tgisinternal
        ) AND (
            SELECT count(*) = 3 AND coalesce(bool_and(coalesce(
                p.proowner = to_regrole('craftos_identity_owner') AND NOT p.prosecdef
                AND p.provolatile = 'v' AND p.prorettype = 'trigger'::regtype
                AND p.proconfig = ARRAY['search_path=pg_catalog']
                AND NOT has_function_privilege('craftos_host_runtime', p.oid, 'EXECUTE')
                AND NOT EXISTS (SELECT FROM aclexplode(p.proacl) acl WHERE acl.grantee = 0)
                AND (
                    (p.oid = to_regprocedure('identity.guard_account_display_name()') AND p.prosrc = $name_guard${{NameGuard}}$name_guard$)
                    OR (p.oid = to_regprocedure('identity.reset_profile_from_privacy()') AND p.prosrc = $privacy_reset${{PrivacyReset}}$privacy_reset$)
                    OR (p.oid = to_regprocedure('identity.stamp_privacy_receipt()') AND p.prosrc = $stamp${{Stamp}}$stamp$)
                ), false)), false)
            FROM pg_proc p WHERE p.oid IN (to_regprocedure('identity.guard_account_display_name()'),
                to_regprocedure('identity.reset_profile_from_privacy()'), to_regprocedure('identity.stamp_privacy_receipt()'))
        );
        """);

    // Reversible only with the matching previous application version.
    // No original tables, business records, receipts or audit rows removed.
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql($$"""
        CREATE OR REPLACE FUNCTION identity.runtime_grants_ok() RETURNS boolean
        LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
        RETURN {{OriginalReadiness}};
        DROP TRIGGER privacy_profile_reset ON identity.privacy_receipt;
        DROP TRIGGER account_display_name_guard ON identity.account;
        DROP TRIGGER privacy_receipt_stamp ON identity.privacy_receipt;
        DROP FUNCTION identity.reset_profile_from_privacy();
        DROP FUNCTION identity.guard_account_display_name();
        DROP FUNCTION identity.stamp_privacy_receipt();
        ALTER TABLE identity.privacy_receipt
            DROP COLUMN receipt_transaction,
            DROP COLUMN receipt_postmaster_started,
            DROP COLUMN receipt_database_oid,
            DROP COLUMN receipt_system_identifier;
        """);
}

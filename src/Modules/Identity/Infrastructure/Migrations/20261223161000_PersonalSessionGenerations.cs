using CraftOS.Identity;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftOS.Identity.Migrations;

// Own-only Identity prerequisite. No cross-person SELECT, vote journal,
// runtime permission, API or authentication/session lifetime change.
[DbContext(typeof(IdentityDbContext))]
[Migration("20261223161000_PersonalSessionGenerations")]
public sealed class PersonalSessionGenerations : Migration
{
    // The existing source grant remains authoritative for authentication.
    // Never copy a bearer, its digest, label or any device information. The
    // comparison of OLD/NEW credential happens only in this actual trigger.
    internal const string Sync = """
        DECLARE
            stamp timestamptz;
            prior_account text;
            prior_session text;
            reason text;
        BEGIN
            IF NEW.tenant_id IS NOT NULL OR NEW.membership_id IS NOT NULL THEN
                RETURN NEW;
            END IF;
            IF TG_OP = 'UPDATE' AND NEW.digest IS NOT DISTINCT FROM OLD.digest
                AND NEW.expires_at IS NOT DISTINCT FROM OLD.expires_at
                AND NEW.revoked_at IS NOT DISTINCT FROM OLD.revoked_at THEN
                RETURN NEW;
            END IF;
            -- Separate namespace for a future transfer proof. Writers may
            -- already hold their account row; a reader must not reacquire
            -- that row after holding a shared generation lock.
            PERFORM pg_advisory_xact_lock(hashtext('craftos.transfer_session_generation'),
                hashtext(replace(NEW.user_id::text, '-', '')));
            stamp := clock_timestamp();
            prior_account := current_setting('craftos.generation_write_account', true);
            prior_session := current_setting('craftos.generation_write_session', true);
            PERFORM set_config('craftos.generation_write_account', NEW.user_id::text, true);
            PERFORM set_config('craftos.generation_write_session', NEW.id::text, true);

            IF TG_OP = 'INSERT' THEN
                IF NEW.revoked_at IS NULL THEN
                    INSERT INTO identity.personal_session_generation
                        (account_id, session_id, generation_id, generated_at, expires_at, absolute_end)
                    VALUES (NEW.user_id, NEW.id, gen_random_uuid(), stamp, NEW.expires_at, NEW.absolute_end);
                END IF;
            ELSE
                reason := CASE
                    WHEN OLD.revoked_at IS NOT NULL THEN 'Invalidated'
                    WHEN NEW.revoked_at IS NOT NULL THEN 'Revoked'
                    WHEN NEW.digest IS DISTINCT FROM OLD.digest THEN 'Rotated'
                    ELSE 'Invalidated'
                END;
                -- Any unexpected projection/time corruption is indeterminate,
                -- not genuine stale evidence. No historical generation is
                -- resurrected, including after a source-only legacy update.
                UPDATE identity.personal_session_generation
                    SET ended_at=stamp, end_kind=CASE WHEN expires_at=OLD.expires_at
                        AND absolute_end=OLD.absolute_end AND stamp>=generated_at THEN reason
                        ELSE 'Invalidated' END
                    WHERE account_id=NEW.user_id AND session_id=NEW.id AND ended_at IS NULL;
                IF reason='Rotated' THEN
                    INSERT INTO identity.personal_session_generation
                        (account_id, session_id, generation_id, generated_at, expires_at, absolute_end)
                    VALUES (NEW.user_id, NEW.id, gen_random_uuid(), stamp, NEW.expires_at, NEW.absolute_end);
                END IF;
            END IF;
            PERFORM set_config('craftos.generation_write_account', coalesce(prior_account, ''), true);
            PERFORM set_config('craftos.generation_write_session', coalesce(prior_session, ''), true);
            RETURN NEW;
        END;
        """;

    // An ordinary SQL call cannot exercise trigger depth. The actual source
    // row must also be visible under the existing actor or administrator's
    // suspension scope; this does not add a SELECT or policy to access_grant.
    private const string TriggerScope = """
        pg_trigger_depth() = 1
        AND account_id = nullif(current_setting('craftos.generation_write_account', true), '')::uuid
        AND session_id = nullif(current_setting('craftos.generation_write_session', true), '')::uuid
        AND EXISTS (SELECT 1 FROM identity.access_grant g
            WHERE g.user_id=personal_session_generation.account_id AND g.id=personal_session_generation.session_id
                AND g.tenant_id IS NULL AND g.membership_id IS NULL
                AND (g.user_id=nullif(current_setting('craftos.actor_id', true), '')::uuid
                    OR (current_setting('craftos.user_admin', true)='yes' AND g.revoked_at IS NOT NULL)))
        """;

    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql($$"""
        ALTER TABLE identity.access_grant ADD CONSTRAINT ak_access_grant_generation_identity UNIQUE (id,user_id);
        CREATE TABLE identity.personal_session_generation (
            account_id uuid NOT NULL,
            session_id uuid NOT NULL,
            generation_id uuid NOT NULL,
            generated_at timestamp with time zone NOT NULL,
            expires_at timestamp with time zone NOT NULL,
            absolute_end timestamp with time zone NOT NULL,
            ended_at timestamp with time zone,
            end_kind text,
            CONSTRAINT pk_personal_session_generation PRIMARY KEY (account_id,session_id,generation_id),
            CONSTRAINT uq_personal_generation_id UNIQUE (generation_id),
            CONSTRAINT fk_personal_generation_grant FOREIGN KEY (session_id,account_id)
                REFERENCES identity.access_grant (id,user_id) ON DELETE RESTRICT,
            CONSTRAINT ck_personal_generation_ids CHECK (account_id<>'00000000-0000-0000-0000-000000000000'::uuid
                AND session_id<>'00000000-0000-0000-0000-000000000000'::uuid
                AND generation_id<>'00000000-0000-0000-0000-000000000000'::uuid),
            CONSTRAINT ck_personal_generation_expiry CHECK (expires_at<=absolute_end),
            CONSTRAINT ck_personal_generation_end CHECK ((ended_at IS NULL)=(end_kind IS NULL)
                AND (end_kind IS NULL OR end_kind='Rotated' OR end_kind='Revoked' OR end_kind='Invalidated'))
        );
        CREATE UNIQUE INDEX uq_personal_generation_current
            ON identity.personal_session_generation(account_id,session_id) WHERE ended_at IS NULL;
        ALTER TABLE identity.personal_session_generation ENABLE ROW LEVEL SECURITY;
        ALTER TABLE identity.personal_session_generation FORCE ROW LEVEL SECURITY;
        REVOKE ALL ON identity.personal_session_generation FROM PUBLIC, craftos_host_runtime;
        GRANT SELECT (account_id,session_id,generation_id,generated_at,expires_at,absolute_end,ended_at,end_kind),
            INSERT (account_id,session_id,generation_id,generated_at,expires_at,absolute_end),
            UPDATE (ended_at,end_kind) ON identity.personal_session_generation TO craftos_host_runtime;

        -- No cross-person proof/lookup policy. The actual own caller's digest
        -- has already been checked by Identity.WithSession in the future
        -- internal capture port. Direct ordinary session history is absent.
        CREATE POLICY generation_capture_own ON identity.personal_session_generation
            FOR SELECT TO craftos_host_runtime USING (
                current_setting('craftos.generation_operation', true)='identity.period_transfer_capture'
                AND account_id=nullif(current_setting('craftos.actor_id', true), '')::uuid
                AND session_id=nullif(current_setting('craftos.generation_capture_session', true), '')::uuid
                AND ended_at IS NULL);
        CREATE POLICY generation_trigger_read ON identity.personal_session_generation
            FOR SELECT TO craftos_host_runtime USING ({{TriggerScope}});
        CREATE POLICY generation_trigger_append ON identity.personal_session_generation
            FOR INSERT TO craftos_host_runtime WITH CHECK ({{TriggerScope}}
                AND ended_at IS NULL AND end_kind IS NULL
                AND EXISTS (SELECT 1 FROM identity.access_grant g
                    WHERE g.user_id=personal_session_generation.account_id AND g.id=personal_session_generation.session_id
                        AND g.tenant_id IS NULL AND g.membership_id IS NULL AND g.revoked_at IS NULL
                        AND g.expires_at=personal_session_generation.expires_at
                        AND g.absolute_end=personal_session_generation.absolute_end));
        CREATE POLICY generation_trigger_end ON identity.personal_session_generation
            FOR UPDATE TO craftos_host_runtime USING ({{TriggerScope}} AND ended_at IS NULL)
            WITH CHECK ({{TriggerScope}} AND ended_at IS NOT NULL AND end_kind IS NOT NULL);

        CREATE FUNCTION identity.sync_personal_session_generation() RETURNS trigger
            LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog
            AS $sync${{Sync}}$sync$;
        REVOKE ALL ON FUNCTION identity.sync_personal_session_generation() FROM PUBLIC, craftos_host_runtime;
        CREATE TRIGGER personal_session_generation_sync AFTER INSERT OR UPDATE OF digest, expires_at, revoked_at
            ON identity.access_grant FOR EACH ROW EXECUTE FUNCTION identity.sync_personal_session_generation();

        -- Legacy grants deliberately stay without any historical generation.
        -- The immutable expected catalog contract is captured at trusted
        -- migration time, never regenerated by a restore or runtime check.
        DO $generation_contract$
        DECLARE
            old_path text:=current_setting('search_path');
            expected_policies jsonb;
            expected_columns jsonb;
            expected_constraints jsonb;
            expected_indexes jsonb;
            policy_query text := $policy_snapshot$
                SELECT jsonb_agg(jsonb_build_object('name',p.polname,'command',p.polcmd::text,
                    'permissive',p.polpermissive,'roles',(
                        SELECT jsonb_agg(CASE WHEN r=0 THEN 'PUBLIC' ELSE pg_get_userbyid(r)::text END
                            ORDER BY CASE WHEN r=0 THEN 'PUBLIC' ELSE pg_get_userbyid(r)::text END COLLATE "C")
                        FROM unnest(p.polroles) AS role_ids(r)),
                    'using',pg_get_expr(p.polqual,p.polrelid,false),
                    'with_check',pg_get_expr(p.polwithcheck,p.polrelid,false)) ORDER BY p.polname COLLATE "C")
                FROM pg_policy p WHERE p.polrelid='identity.personal_session_generation'::regclass
            $policy_snapshot$;
            column_query text := $column_snapshot$
                SELECT jsonb_agg(jsonb_build_object('column',a.attname,'number',a.attnum,
                    'type',format_type(a.atttypid,a.atttypmod),'notnull',a.attnotnull,'generated',a.attgenerated::text,
                    'expression',pg_get_expr(d.adbin,d.adrelid,false)) ORDER BY a.attnum)
                FROM pg_attribute a LEFT JOIN pg_attrdef d ON d.adrelid=a.attrelid AND d.adnum=a.attnum
                WHERE a.attrelid='identity.personal_session_generation'::regclass AND a.attnum>0 AND NOT a.attisdropped
            $column_snapshot$;
            constraint_query text := $constraint_snapshot$
                SELECT jsonb_agg(jsonb_build_object('table',r.relname,'name',c.conname,'type',c.contype::text,
                    'definition',pg_get_constraintdef(c.oid,false),'validated',c.convalidated,
                    'enforced',c.conenforced,'deferrable',c.condeferrable,'deferred',c.condeferred)
                    ORDER BY r.relname COLLATE "C",c.conname COLLATE "C")
                FROM pg_constraint c JOIN pg_class r ON r.oid=c.conrelid
                WHERE c.conrelid='identity.personal_session_generation'::regclass OR
                    (c.conrelid='identity.access_grant'::regclass AND c.conname='ak_access_grant_generation_identity')
            $constraint_snapshot$;
            index_query text := $index_snapshot$
                SELECT jsonb_agg(jsonb_build_object('table',r.relname,'name',c.relname,
                    'definition',pg_get_indexdef(i.indexrelid,0,false),'unique',i.indisunique,
                    'primary',i.indisprimary,'valid',i.indisvalid,'ready',i.indisready,'live',i.indislive,
                    'nulls_not_distinct',i.indnullsnotdistinct) ORDER BY r.relname COLLATE "C",c.relname COLLATE "C")
                FROM pg_index i JOIN pg_class c ON c.oid=i.indexrelid JOIN pg_class r ON r.oid=i.indrelid
                WHERE i.indrelid='identity.personal_session_generation'::regclass OR
                    (i.indrelid='identity.access_grant'::regclass AND c.relname='ak_access_grant_generation_identity')
            $index_snapshot$;
        BEGIN
            PERFORM set_config('search_path','pg_catalog',true);
            IF NOT coalesce((SELECT count(*)=4 AND bool_and(p.polpermissive
                AND p.polroles=ARRAY[to_regrole('craftos_host_runtime')::oid]
                AND CASE p.polname
                    WHEN 'generation_capture_own' THEN p.polcmd='r' AND p.polqual IS NOT NULL AND p.polwithcheck IS NULL
                    WHEN 'generation_trigger_read' THEN p.polcmd='r' AND p.polqual IS NOT NULL AND p.polwithcheck IS NULL
                    WHEN 'generation_trigger_append' THEN p.polcmd='a' AND p.polqual IS NULL AND p.polwithcheck IS NOT NULL
                    WHEN 'generation_trigger_end' THEN p.polcmd='w' AND p.polqual IS NOT NULL AND p.polwithcheck IS NOT NULL
                    ELSE false END)
                FROM pg_policy p WHERE p.polrelid='identity.personal_session_generation'::regclass),false)
            THEN RAISE EXCEPTION 'Invalid own-only personal generation policy contract'; END IF;
            EXECUTE policy_query INTO STRICT expected_policies;
            EXECUTE column_query INTO STRICT expected_columns;
            EXECUTE constraint_query INTO STRICT expected_constraints;
            EXECUTE index_query INTO STRICT expected_indexes;
            EXECUTE format($readiness$
                CREATE FUNCTION identity.personal_session_generation_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog
                RETURN identity.access_grants_ok() AND (
                    SELECT count(*)=8 AND coalesce(bool_and(
                        c.relkind='r' AND c.relowner=to_regrole('craftos_identity_owner')
                        AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'SELECT')
                        AND has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'INSERT') =
                            (a.attname NOT IN ('ended_at','end_kind'))
                        AND has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'UPDATE') =
                            (a.attname IN ('ended_at','end_kind'))
                        AND NOT has_column_privilege('craftos_host_runtime',c.oid,a.attnum,
                            'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                        AND NOT has_table_privilege('craftos_host_runtime',c.oid,
                            'SELECT,INSERT,UPDATE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE')
                        AND NOT EXISTS (SELECT 1 FROM aclexplode(coalesce(c.relacl,acldefault('r',c.relowner))) acl
                            WHERE acl.grantee<>c.relowner OR acl.grantor<>c.relowner)
                        AND NOT EXISTS (SELECT 1 FROM aclexplode(CASE WHEN cardinality(a.attacl)>0 THEN a.attacl ELSE NULL::aclitem[] END) acl
                            WHERE (acl.grantee<>c.relowner AND acl.grantee<>to_regrole('craftos_host_runtime'))
                               OR acl.grantor<>c.relowner)),false)
                    FROM pg_class c JOIN pg_attribute a ON c.oid=a.attrelid
                    WHERE c.oid='identity.personal_session_generation'::regclass AND a.attnum>0 AND NOT a.attisdropped)
                AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
                AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
                AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
                AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
                AND (
                    SELECT count(*)=1 AND coalesce(bool_and(
                        t.tgname='personal_session_generation_sync' AND t.tgrelid='identity.access_grant'::regclass
                        AND NOT t.tgisinternal AND t.tgenabled='O' AND t.tgtype=21 AND t.tgconstraint=0
                        AND t.tgnargs=0 AND t.tgqual IS NULL AND t.tgfoid=to_regprocedure('identity.sync_personal_session_generation()')
                        AND t.tgattr::text=(SELECT a.attnum::text FROM pg_attribute a WHERE a.attrelid=t.tgrelid AND a.attname='digest')||' '||
                            (SELECT a.attnum::text FROM pg_attribute a WHERE a.attrelid=t.tgrelid AND a.attname='expires_at')||' '||
                            (SELECT a.attnum::text FROM pg_attribute a WHERE a.attrelid=t.tgrelid AND a.attname='revoked_at')),false)
                    FROM pg_trigger t WHERE t.tgrelid='identity.access_grant'::regclass AND NOT t.tgisinternal)
                AND (
                    SELECT count(*)=1 AND coalesce(bool_and(p.proowner=to_regrole('craftos_identity_owner')
                        AND NOT p.prosecdef AND p.provolatile='v' AND p.prorettype='trigger'::regtype
                        AND p.proconfig=ARRAY['search_path=pg_catalog']
                        AND p.prosrc=$sync${{Sync}}$sync$
                        AND NOT has_function_privilege('craftos_host_runtime',p.oid,'EXECUTE')
                        AND NOT EXISTS (SELECT 1 FROM aclexplode(p.proacl) acl WHERE acl.grantee<>p.proowner OR acl.grantor<>p.proowner)),false)
                    FROM pg_proc p WHERE p.oid=to_regprocedure('identity.sync_personal_session_generation()'))
                AND has_function_privilege('craftos_host_runtime','gen_random_uuid()','EXECUTE')
            $readiness$,policy_query,expected_policies::text,column_query,expected_columns::text,
                        constraint_query,expected_constraints::text,index_query,expected_indexes::text);
            PERFORM set_config('search_path',old_path,true);
        END $generation_contract$;
        REVOKE ALL ON FUNCTION identity.personal_session_generation_grants_ok() FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION identity.personal_session_generation_grants_ok() TO craftos_host_runtime;
        """);

    // Reversal is safe only when no generation history exists. The schema
    // owner normally has no RLS bypass; the transient existence-only policy
    // is part of the migration transaction, rolled back on any refusal.
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE POLICY generation_down_empty ON identity.personal_session_generation FOR SELECT TO craftos_identity_owner
            USING (current_user='craftos_identity_owner');
        DO $history$
        BEGIN
            IF EXISTS (SELECT 1 FROM identity.personal_session_generation) THEN
                RAISE EXCEPTION USING ERRCODE='0A000', MESSAGE='Existing personal session generation history cannot be removed.';
            END IF;
        END $history$;
        DROP POLICY generation_down_empty ON identity.personal_session_generation;
        DROP FUNCTION identity.personal_session_generation_grants_ok();
        DROP TRIGGER personal_session_generation_sync ON identity.access_grant;
        DROP FUNCTION identity.sync_personal_session_generation();
        DROP TABLE identity.personal_session_generation;
        ALTER TABLE identity.access_grant DROP CONSTRAINT ak_access_grant_generation_identity;
        """);
}

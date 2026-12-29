using CraftOS.HumanResources;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftOS.HumanResources.Migrations;

// Inert, current-only neutral metadata. No participant lookup, foreign vote
// read, public API, role grant or actual responsibility transfer.
[DbContext(typeof(HumanResourcesDbContext))]
[Migration("20261223173000_TransferWorkplaceHead")]
public sealed class TransferWorkplaceHead : Migration
{
    internal const string Sync = """
        DECLARE
            prior_employee text;
            prior_revision text;
            staff_key text;
        BEGIN
            IF TG_OP <> 'INSERT' OR pg_trigger_depth() <> 1 THEN
                RAISE EXCEPTION USING ERRCODE='23514', MESSAGE='Invalid workplace head source.';
            END IF;
            -- The normal HR writer already holds exactly this exclusive lock.
            -- A direct source append must not wait after taking row/index locks.
            staff_key := replace(NEW.tenant_id::text, '-', '') || '/' ||
                replace(NEW.company_id::text, '-', '');
            IF NOT pg_try_advisory_xact_lock(hashtext('craftos.personnel'), hashtext(staff_key)) THEN
                RAISE EXCEPTION USING ERRCODE='55P03', MESSAGE='Workplace head source lock unavailable.';
            END IF;
            prior_employee := current_setting('craftos.transfer_write_employee', true);
            prior_revision := current_setting('craftos.transfer_write_revision', true);
            PERFORM set_config('craftos.transfer_write_employee', NEW.employee_id::text, true);
            PERFORM set_config('craftos.transfer_write_revision', NEW.revision::text, true);
            IF NEW.revision = 1 THEN
                INSERT INTO personnel.transfer_workplace_head
                    (tenant_id,company_id,employee_id,revision,membership_id,branch_id,team_id,active)
                VALUES (NEW.tenant_id,NEW.company_id,NEW.employee_id,NEW.revision,
                    NEW.membership_id,NEW.branch_id,NEW.team_id,NEW.active);
            ELSE
                UPDATE personnel.transfer_workplace_head
                    SET revision=NEW.revision,membership_id=NEW.membership_id,
                        branch_id=NEW.branch_id,team_id=NEW.team_id,active=NEW.active
                    WHERE tenant_id=NEW.tenant_id AND company_id=NEW.company_id
                        AND employee_id=NEW.employee_id AND revision=NEW.revision-1;
                IF NOT FOUND THEN
                    RAISE EXCEPTION USING ERRCODE='23514', MESSAGE='Workplace head predecessor unavailable.';
                END IF;
            END IF;
            PERFORM set_config('craftos.transfer_write_employee', coalesce(prior_employee, ''), true);
            PERFORM set_config('craftos.transfer_write_revision', coalesce(prior_revision, ''), true);
            RETURN NEW;
        END;
        """;

    private const string SourceScope = """
        pg_trigger_depth()=1
        AND tenant_id=nullif(current_setting('craftos.tenant_id', true),'')::uuid
        AND company_id=nullif(current_setting('craftos.company_id', true),'')::uuid
        AND employee_id=nullif(current_setting('craftos.transfer_write_employee', true),'')::uuid
        AND nullif(current_setting('craftos.membership_id', true),'')::uuid IS NOT NULL
        AND current_setting('craftos.operation', true)='personnel.edit'
        AND EXISTS (SELECT 1 FROM personnel.employee_revision r
            WHERE r.tenant_id=transfer_workplace_head.tenant_id
                AND r.company_id=transfer_workplace_head.company_id
                AND r.employee_id=transfer_workplace_head.employee_id
                AND r.revision=nullif(current_setting('craftos.transfer_write_revision', true),'')::bigint
                AND r.actor_id=nullif(current_setting('craftos.actor_id', true),'')::uuid
                AND NOT EXISTS (SELECT 1 FROM personnel.employee_revision newer
                    WHERE newer.tenant_id=r.tenant_id AND newer.company_id=r.company_id
                        AND newer.employee_id=r.employee_id AND newer.revision>r.revision))
        """;
    private const string NewScope = """
        revision=nullif(current_setting('craftos.transfer_write_revision', true),'')::bigint
        AND EXISTS (SELECT 1 FROM personnel.employee_revision r
            WHERE r.tenant_id=transfer_workplace_head.tenant_id
                AND r.company_id=transfer_workplace_head.company_id
                AND r.employee_id=transfer_workplace_head.employee_id AND r.revision=transfer_workplace_head.revision
                AND r.membership_id IS NOT DISTINCT FROM transfer_workplace_head.membership_id
                AND r.branch_id IS NOT DISTINCT FROM transfer_workplace_head.branch_id
                AND r.team_id IS NOT DISTINCT FROM transfer_workplace_head.team_id
                AND r.active=transfer_workplace_head.active)
        """;
    private const string SourceAcl = """
        EXISTS (SELECT 1 FROM pg_class c WHERE c.oid='personnel.employee_revision'::regclass
            AND c.relkind='r' AND c.relowner=to_regrole('craftos_personnel_owner')
            AND c.relrowsecurity AND c.relforcerowsecurity
            AND has_table_privilege('craftos_host_runtime',c.oid,'SELECT')
            AND has_table_privilege('craftos_host_runtime',c.oid,'INSERT')
            AND NOT has_table_privilege('craftos_host_runtime',c.oid,
                'UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
            AND NOT has_any_column_privilege('craftos_host_runtime',c.oid,
                'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
            AND NOT EXISTS (SELECT 1 FROM aclexplode(coalesce(c.relacl,acldefault('r',c.relowner))) a
                WHERE (a.grantee<>c.relowner AND a.grantee<>to_regrole('craftos_host_runtime'))
                    OR a.grantor<>c.relowner OR (a.grantee=to_regrole('craftos_host_runtime')
                        AND (a.is_grantable OR (a.privilege_type<>'SELECT' AND a.privilege_type<>'INSERT'))))
            AND NOT EXISTS (SELECT 1 FROM pg_attribute col CROSS JOIN LATERAL
                aclexplode(CASE WHEN cardinality(col.attacl)>0 THEN col.attacl ELSE NULL::aclitem[] END) a WHERE col.attrelid=c.oid
                    AND (a.grantee<>c.relowner OR a.grantor<>c.relowner)))
        """;

    // Known source keys, not a catalog snapshot of an already drifted
    // authoritative history. The mirror has its own exact two FKs as well.
    private const string SourceKeys = """
        EXISTS (SELECT 1 FROM pg_constraint c JOIN pg_index i ON i.indexrelid=c.conindid
            WHERE c.conrelid='personnel.employee_revision'::regclass AND c.conname='pk_employee_revision'
                AND c.contype='p' AND c.convalidated AND c.conenforced AND NOT c.condeferrable AND NOT c.condeferred
                AND i.indisvalid AND i.indisready AND i.indislive AND i.indisunique AND i.indisprimary
                AND ARRAY(SELECT a.attname::text FROM unnest(c.conkey) WITH ORDINALITY k(n,ord)
                    JOIN pg_attribute a ON a.attrelid=c.conrelid AND a.attnum=k.n ORDER BY k.ord)
                    =ARRAY['tenant_id','employee_id','revision'])
        AND EXISTS (SELECT 1 FROM pg_constraint c JOIN pg_index i ON i.indexrelid=c.conindid
            WHERE c.conrelid='personnel.employee'::regclass AND c.conname='uq_employee_home'
                AND c.contype='u' AND c.convalidated AND c.conenforced AND NOT c.condeferrable AND NOT c.condeferred
                AND i.indisvalid AND i.indisready AND i.indislive AND i.indisunique
                AND ARRAY(SELECT a.attname::text FROM unnest(c.conkey) WITH ORDINALITY k(n,ord)
                    JOIN pg_attribute a ON a.attrelid=c.conrelid AND a.attnum=k.n ORDER BY k.ord)
                    =ARRAY['tenant_id','company_id','id'])
        AND EXISTS (SELECT 1 FROM pg_constraint c JOIN pg_constraint home ON home.conrelid=c.confrelid
                AND home.conname='uq_employee_home' AND home.conindid=c.conindid
            WHERE c.conrelid='personnel.employee_revision'::regclass AND c.conname='fk_employee_revision_home'
                AND c.contype='f' AND c.convalidated AND c.conenforced AND NOT c.condeferrable AND NOT c.condeferred
                AND c.confrelid='personnel.employee'::regclass AND c.confdeltype='r' AND c.confupdtype='a' AND c.confmatchtype='s'
                AND ARRAY(SELECT a.attname::text FROM unnest(c.conkey) WITH ORDINALITY k(n,ord)
                    JOIN pg_attribute a ON a.attrelid=c.conrelid AND a.attnum=k.n ORDER BY k.ord)
                    =ARRAY['tenant_id','company_id','employee_id']
                AND ARRAY(SELECT a.attname::text FROM unnest(c.confkey) WITH ORDINALITY k(n,ord)
                    JOIN pg_attribute a ON a.attrelid=c.confrelid AND a.attnum=k.n ORDER BY k.ord)
                    =ARRAY['tenant_id','company_id','id'])
        """;

    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql($$"""
        -- Compare the original known policies before taking a trusted snapshot.
        -- The empty reference table never survives this migration transaction.
        CREATE TABLE personnel.transfer_workplace_source_contract (
            tenant_id uuid, company_id uuid, actor_id uuid);
        ALTER TABLE personnel.transfer_workplace_source_contract ENABLE ROW LEVEL SECURITY;
        ALTER TABLE personnel.transfer_workplace_source_contract FORCE ROW LEVEL SECURITY;
        REVOKE ALL ON personnel.transfer_workplace_source_contract FROM PUBLIC, craftos_host_runtime;
        CREATE POLICY context ON personnel.transfer_workplace_source_contract AS RESTRICTIVE TO craftos_host_runtime
            USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
               AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
               AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
               AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
        CREATE POLICY authorized_read ON personnel.transfer_workplace_source_contract FOR SELECT TO craftos_host_runtime
            USING (current_setting('craftos.operation', true) IN ('personnel.read', 'personnel.edit'));
        CREATE POLICY authorized_append ON personnel.transfer_workplace_source_contract FOR INSERT TO craftos_host_runtime
            WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                AND current_setting('craftos.operation', true) IN ('personnel.edit'));
        DO $source_contract$
        DECLARE
            actual jsonb;
            expected jsonb;
            statement text := $policy$
                SELECT jsonb_agg(jsonb_build_object('name',p.polname,'command',p.polcmd::text,
                    'permissive',p.polpermissive,'roles',p.polroles::text,
                    'using',pg_get_expr(p.polqual,p.polrelid,false),
                    'with_check',pg_get_expr(p.polwithcheck,p.polrelid,false)) ORDER BY p.polname COLLATE "C")
                FROM pg_policy p WHERE p.polrelid=$1
            $policy$;
        BEGIN
            EXECUTE statement INTO STRICT actual USING 'personnel.employee_revision'::regclass;
            EXECUTE statement INTO STRICT expected USING 'personnel.transfer_workplace_source_contract'::regclass;
            IF actual IS NULL OR actual IS DISTINCT FROM expected OR NOT ({{SourceAcl}}) OR NOT ({{SourceKeys}})
                OR EXISTS (SELECT 1 FROM pg_trigger t WHERE t.tgrelid='personnel.employee_revision'::regclass AND NOT t.tgisinternal)
                OR NOT personnel.directory_grants_ok()
            THEN RAISE EXCEPTION 'Invalid workplace neutral source contract'; END IF;
        END $source_contract$;
        DROP TABLE personnel.transfer_workplace_source_contract;

        CREATE TABLE personnel.transfer_workplace_head (
            tenant_id uuid NOT NULL, company_id uuid NOT NULL, employee_id uuid NOT NULL,
            revision bigint NOT NULL, membership_id uuid, branch_id uuid, team_id uuid, active boolean NOT NULL,
            CONSTRAINT pk_transfer_workplace_head PRIMARY KEY(tenant_id,company_id,employee_id),
            CONSTRAINT fk_transfer_workplace_head_revision FOREIGN KEY(tenant_id,employee_id,revision)
                REFERENCES personnel.employee_revision(tenant_id,employee_id,revision) ON DELETE RESTRICT,
            CONSTRAINT fk_transfer_workplace_head_home FOREIGN KEY(tenant_id,company_id,employee_id)
                REFERENCES personnel.employee(tenant_id,company_id,id) ON DELETE RESTRICT,
            CONSTRAINT ck_transfer_workplace_head_revision CHECK(revision>0)
        );
        -- Legacy ambiguity is not repaired or silently excluded. A future
        -- exact proof reader must deny it.
        CREATE INDEX ix_transfer_workplace_head_member
            ON personnel.transfer_workplace_head(tenant_id,company_id,membership_id);
        ALTER TABLE personnel.transfer_workplace_head ENABLE ROW LEVEL SECURITY;
        ALTER TABLE personnel.transfer_workplace_head FORCE ROW LEVEL SECURITY;
        REVOKE ALL ON personnel.transfer_workplace_head FROM PUBLIC, craftos_host_runtime;
        CREATE POLICY transfer_workplace_source_backfill ON personnel.employee_revision
            FOR SELECT TO craftos_personnel_owner USING (current_user='craftos_personnel_owner');
        CREATE POLICY transfer_workplace_head_backfill ON personnel.transfer_workplace_head
            FOR INSERT TO craftos_personnel_owner WITH CHECK (current_user='craftos_personnel_owner');
        INSERT INTO personnel.transfer_workplace_head
            (tenant_id,company_id,employee_id,revision,membership_id,branch_id,team_id,active)
            SELECT DISTINCT ON (tenant_id,company_id,employee_id)
                tenant_id,company_id,employee_id,revision,membership_id,branch_id,team_id,active
            FROM personnel.employee_revision ORDER BY tenant_id,company_id,employee_id,revision DESC;
        DROP POLICY transfer_workplace_head_backfill ON personnel.transfer_workplace_head;
        DROP POLICY transfer_workplace_source_backfill ON personnel.employee_revision;

        -- No SELECT on member/branch/team/active; only keys/revision
        -- required for the trigger UPDATE WHERE and only at trigger depth.
        GRANT SELECT (tenant_id,company_id,employee_id,revision),
            INSERT (tenant_id,company_id,employee_id,revision,membership_id,branch_id,team_id,active),
            UPDATE (revision,membership_id,branch_id,team_id,active)
            ON personnel.transfer_workplace_head TO craftos_host_runtime;
        CREATE POLICY transfer_workplace_head_scope ON personnel.transfer_workplace_head AS RESTRICTIVE TO craftos_host_runtime
            USING ({{SourceScope}}) WITH CHECK ({{SourceScope}});
        CREATE POLICY transfer_workplace_head_trigger_read ON personnel.transfer_workplace_head FOR SELECT TO craftos_host_runtime
            USING (revision=nullif(current_setting('craftos.transfer_write_revision', true),'')::bigint
                OR revision=nullif(current_setting('craftos.transfer_write_revision', true),'')::bigint-1);
        CREATE POLICY transfer_workplace_head_trigger_insert ON personnel.transfer_workplace_head FOR INSERT TO craftos_host_runtime
            WITH CHECK (revision=1 AND {{NewScope}});
        CREATE POLICY transfer_workplace_head_trigger_update ON personnel.transfer_workplace_head FOR UPDATE TO craftos_host_runtime
            USING (revision=nullif(current_setting('craftos.transfer_write_revision', true),'')::bigint-1)
            WITH CHECK (revision>1 AND {{NewScope}});
        CREATE FUNCTION personnel.sync_transfer_workplace_head() RETURNS trigger
            LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog AS $sync${{Sync}}$sync$;
        REVOKE ALL ON FUNCTION personnel.sync_transfer_workplace_head() FROM PUBLIC, craftos_host_runtime;
        CREATE TRIGGER transfer_workplace_head_sync AFTER INSERT ON personnel.employee_revision
            FOR EACH ROW EXECUTE FUNCTION personnel.sync_transfer_workplace_head();

        DO $head_contract$
        DECLARE
            old_path text:=current_setting('search_path');
            expected_policies jsonb;
            expected_columns jsonb;
            expected_constraints jsonb;
            expected_indexes jsonb;
            policy_query text := $policy_snapshot$
                SELECT jsonb_agg(jsonb_build_object('table',c.relname,'name',p.polname,'command',p.polcmd::text,
                    'permissive',p.polpermissive,'roles',(
                        SELECT jsonb_agg(CASE WHEN r=0 THEN 'PUBLIC' ELSE pg_get_userbyid(r)::text END
                            ORDER BY CASE WHEN r=0 THEN 'PUBLIC' ELSE pg_get_userbyid(r)::text END COLLATE "C")
                        FROM unnest(p.polroles) AS role_ids(r)),
                    'using',pg_get_expr(p.polqual,p.polrelid,false),
                    'with_check',pg_get_expr(p.polwithcheck,p.polrelid,false)) ORDER BY c.relname COLLATE "C",p.polname COLLATE "C")
                FROM pg_policy p JOIN pg_class c ON c.oid=p.polrelid
                WHERE p.polrelid='personnel.transfer_workplace_head'::regclass OR p.polrelid='personnel.employee_revision'::regclass
            $policy_snapshot$;
            column_query text := $column_snapshot$
                SELECT jsonb_agg(jsonb_build_object('column',a.attname,'number',a.attnum,
                    'type',format_type(a.atttypid,a.atttypmod),'notnull',a.attnotnull,'generated',a.attgenerated::text,
                    'expression',pg_get_expr(d.adbin,d.adrelid,false)) ORDER BY a.attnum)
                FROM pg_attribute a LEFT JOIN pg_attrdef d ON d.adrelid=a.attrelid AND d.adnum=a.attnum
                WHERE a.attrelid='personnel.transfer_workplace_head'::regclass AND a.attnum>0 AND NOT a.attisdropped
            $column_snapshot$;
            constraint_query text := $constraint_snapshot$
                SELECT jsonb_agg(jsonb_build_object('table',r.relname,'name',c.conname,'type',c.contype::text,
                    'definition',pg_get_constraintdef(c.oid,false),'validated',c.convalidated,
                    'enforced',c.conenforced,'deferrable',c.condeferrable,'deferred',c.condeferred)
                    ORDER BY r.relname COLLATE "C",c.conname COLLATE "C")
                FROM pg_constraint c JOIN pg_class r ON r.oid=c.conrelid
                WHERE c.conrelid='personnel.transfer_workplace_head'::regclass
            $constraint_snapshot$;
            index_query text := $index_snapshot$
                SELECT jsonb_agg(jsonb_build_object('table',r.relname,'name',c.relname,
                    'definition',pg_get_indexdef(i.indexrelid,0,false),'unique',i.indisunique,
                    'primary',i.indisprimary,'valid',i.indisvalid,'ready',i.indisready,'live',i.indislive,
                    'nulls_not_distinct',i.indnullsnotdistinct) ORDER BY r.relname COLLATE "C",c.relname COLLATE "C")
                FROM pg_index i JOIN pg_class c ON c.oid=i.indexrelid JOIN pg_class r ON r.oid=i.indrelid
                WHERE i.indrelid='personnel.transfer_workplace_head'::regclass
            $index_snapshot$;
        BEGIN
            PERFORM set_config('search_path','pg_catalog',true);
            IF NOT coalesce((SELECT count(*)=4 AND bool_and(p.polroles=ARRAY[to_regrole('craftos_host_runtime')::oid]
                AND CASE p.polname
                    WHEN 'transfer_workplace_head_scope' THEN NOT p.polpermissive AND p.polcmd='*'
                        AND p.polqual IS NOT NULL AND p.polwithcheck IS NOT NULL
                    WHEN 'transfer_workplace_head_trigger_read' THEN p.polpermissive AND p.polcmd='r'
                        AND p.polqual IS NOT NULL AND p.polwithcheck IS NULL
                    WHEN 'transfer_workplace_head_trigger_insert' THEN p.polpermissive AND p.polcmd='a'
                        AND p.polqual IS NULL AND p.polwithcheck IS NOT NULL
                    WHEN 'transfer_workplace_head_trigger_update' THEN p.polpermissive AND p.polcmd='w'
                        AND p.polqual IS NOT NULL AND p.polwithcheck IS NOT NULL
                    ELSE false END)
                FROM pg_policy p WHERE p.polrelid='personnel.transfer_workplace_head'::regclass),false)
            THEN RAISE EXCEPTION 'Invalid workplace head policy contract'; END IF;
            EXECUTE policy_query INTO STRICT expected_policies;
            EXECUTE column_query INTO STRICT expected_columns;
            EXECUTE constraint_query INTO STRICT expected_constraints;
            EXECUTE index_query INTO STRICT expected_indexes;
            EXECUTE format($readiness$
                CREATE FUNCTION personnel.transfer_workplace_head_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog
                RETURN personnel.directory_grants_ok() AND ({{SourceAcl}}) AND ({{SourceKeys}}) AND (
                    SELECT count(*)=8 AND coalesce(bool_and(
                        c.relkind='r' AND c.relowner=to_regrole('craftos_personnel_owner')
                        AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'SELECT') =
                            (a.attname='tenant_id' OR a.attname='company_id' OR a.attname='employee_id' OR a.attname='revision')
                        AND has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'INSERT')
                        AND has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'UPDATE') =
                            (a.attname='revision' OR a.attname='membership_id' OR a.attname='branch_id' OR a.attname='team_id' OR a.attname='active')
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
                    WHERE c.oid='personnel.transfer_workplace_head'::regclass AND a.attnum>0 AND NOT a.attisdropped)
                AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
                AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
                AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
                AND ((%s) IS NOT DISTINCT FROM %L::jsonb)
                AND NOT EXISTS (SELECT 1 FROM pg_trigger t WHERE t.tgrelid='personnel.transfer_workplace_head'::regclass AND NOT t.tgisinternal)
                AND (
                    SELECT count(*)=1 AND coalesce(bool_and(
                        t.tgname='transfer_workplace_head_sync' AND t.tgrelid='personnel.employee_revision'::regclass
                        AND NOT t.tgisinternal AND t.tgenabled='O' AND t.tgtype=5 AND t.tgconstraint=0
                        AND t.tgnargs=0 AND t.tgqual IS NULL AND t.tgfoid=to_regprocedure('personnel.sync_transfer_workplace_head()')
                        AND t.tgattr::text=''),false)
                    FROM pg_trigger t WHERE t.tgrelid='personnel.employee_revision'::regclass AND NOT t.tgisinternal)
                AND (
                    SELECT count(*)=1 AND coalesce(bool_and(p.proowner=to_regrole('craftos_personnel_owner')
                        AND NOT p.prosecdef AND p.provolatile='v' AND p.prorettype='trigger'::regtype
                        AND p.proconfig=ARRAY['search_path=pg_catalog']
                        AND p.prosrc=$sync${{Sync}}$sync$
                        AND NOT has_function_privilege('craftos_host_runtime',p.oid,'EXECUTE')
                        AND NOT EXISTS (SELECT 1 FROM aclexplode(p.proacl) acl WHERE acl.grantee<>p.proowner OR acl.grantor<>p.proowner)),false)
                    FROM pg_proc p WHERE p.oid=to_regprocedure('personnel.sync_transfer_workplace_head()'))
            $readiness$,policy_query,expected_policies::text,column_query,expected_columns::text,
                        constraint_query,expected_constraints::text,index_query,expected_indexes::text);
            PERFORM set_config('search_path',old_path,true);
        END $head_contract$;
        REVOKE ALL ON FUNCTION personnel.transfer_workplace_head_grants_ok() FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION personnel.transfer_workplace_head_grants_ok() TO craftos_host_runtime;
        """);

    // The mirror holds only reconstructible current metadata, no vote or
    // history. A later exact reference prevents DROP TABLE without CASCADE.
    // The original personnel history is unchanged.
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP FUNCTION personnel.transfer_workplace_head_grants_ok();
        DROP TRIGGER transfer_workplace_head_sync ON personnel.employee_revision;
        DROP FUNCTION personnel.sync_transfer_workplace_head();
        DROP TABLE personnel.transfer_workplace_head;
        """);
}

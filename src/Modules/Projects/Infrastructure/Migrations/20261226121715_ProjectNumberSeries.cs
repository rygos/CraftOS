using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Projects.Migrations
{
    /// <inheritdoc />
    public partial class ProjectNumberSeries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $preflight$
                BEGIN
                    IF projects.directory_grants_ok() IS NOT TRUE THEN
                        RAISE EXCEPTION 'Invalid project directory before series installation';
                    END IF;
                END $preflight$;
                """);

            migrationBuilder.AddColumn<long>(
                name: "sequence",
                schema: "projects",
                table: "project",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "series_revision",
                schema: "projects",
                table: "project",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_project_sequence",
                schema: "projects",
                table: "project",
                columns: new[] { "tenant_id", "company_id", "sequence" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_project_allocation",
                schema: "projects",
                table: "project",
                sql: "(series_revision IS NULL OR series_revision > 0) AND (sequence IS NULL OR (sequence >= 1 AND sequence <= 999999999999 AND series_revision IS NOT NULL AND request_id IS NOT NULL))");

            migrationBuilder.Sql($$"""
                CREATE TABLE projects.project_series (
                    tenant_id uuid NOT NULL, company_id uuid NOT NULL, revision bigint NOT NULL,
                    mode text COLLATE "C" NOT NULL, pattern varchar(40) COLLATE "C" NOT NULL,
                    digits integer NOT NULL, first bigint NOT NULL, reason varchar(240) NOT NULL,
                    actor_id uuid NOT NULL DEFAULT nullif(current_setting('craftos.actor_id', true), '')::uuid,
                    membership_id uuid NOT NULL DEFAULT nullif(current_setting('craftos.membership_id', true), '')::uuid,
                    occurred_at timestamp with time zone NOT NULL DEFAULT clock_timestamp(),
                    CONSTRAINT pk_project_series PRIMARY KEY (tenant_id, company_id, revision),
                    CONSTRAINT ck_project_series_values CHECK (revision > 0 AND mode IN ('manual','automatic')
                        AND digits BETWEEN 1 AND 12 AND first BETWEEN 1 AND 1000000000000
                        AND (mode='manual' OR first <= 999999999999)
                        AND length(btrim(reason)) > 0 AND reason !~ '[[:cntrl:]]'
                        AND actor_id <> '00000000-0000-0000-0000-000000000000'::uuid
                        AND membership_id <> '00000000-0000-0000-0000-000000000000'::uuid)
                );
                ALTER TABLE projects.project ADD CONSTRAINT fk_project_series
                    FOREIGN KEY (tenant_id,company_id,series_revision)
                    REFERENCES projects.project_series (tenant_id,company_id,revision);
                ALTER TABLE projects.project_series ENABLE ROW LEVEL SECURITY;
                ALTER TABLE projects.project_series FORCE ROW LEVEL SECURITY;
                GRANT SELECT(tenant_id,company_id,revision,mode,pattern,digits,first),
                      INSERT(tenant_id,company_id,revision,mode,pattern,digits,first,reason)
                    ON projects.project_series TO craftos_host_runtime;
                CREATE POLICY project_company ON projects.project_series AS RESTRICTIVE TO craftos_host_runtime USING (
                    tenant_id = nullif(current_setting('craftos.tenant_id',true),'')::uuid
                    AND tenant_id <> '00000000-0000-0000-0000-000000000000'::uuid
                    AND company_id <> '00000000-0000-0000-0000-000000000000'::uuid
                    AND company_id = nullif(current_setting('craftos.project_company',true),'')::uuid
                    AND company_id = ANY(string_to_array(current_setting('craftos.companies',true),',')::uuid[])
                    AND nullif(current_setting('craftos.actor_id',true),'')::uuid <> '00000000-0000-0000-0000-000000000000'::uuid
                    AND nullif(current_setting('craftos.membership_id',true),'')::uuid <> '00000000-0000-0000-0000-000000000000'::uuid
                    AND ((current_setting('craftos.projects',true)='directory'
                            AND current_setting('craftos.project_series',true) IN ('read','configure'))
                        OR (current_setting('craftos.projects',true)='register'
                            AND current_setting('craftos.project_series',true)='issue')));
                CREATE POLICY project_series_read ON projects.project_series FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY project_series_append ON projects.project_series FOR INSERT TO craftos_host_runtime WITH CHECK (
                    current_setting('craftos.projects',true)='directory' AND current_setting('craftos.project_series',true)='configure'
                    AND actor_id = nullif(current_setting('craftos.actor_id',true),'')::uuid
                    AND membership_id = nullif(current_setting('craftos.membership_id',true),'')::uuid);

                CREATE FUNCTION projects.enforce_project_number() RETURNS trigger
                LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog AS $guard${{ProjectGuard}}$guard$;
                REVOKE ALL ON FUNCTION projects.enforce_project_number() FROM PUBLIC;
                CREATE TRIGGER check_project_series BEFORE INSERT ON projects.project_series
                    FOR EACH ROW EXECUTE FUNCTION projects.enforce_project_number();
                CREATE TRIGGER check_project_number AFTER INSERT ON projects.project
                    FOR EACH ROW EXECUTE FUNCTION projects.enforce_project_number();

                -- Extend the existing readiness entry point while retaining its ACL and the original project checks.
                CREATE OR REPLACE FUNCTION projects.directory_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid) = 1 AND bool_and(
                        c.relowner = to_regrole('craftos_projects_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'DELETE') = false
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE WITH GRANT OPTION')
                        AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') =
                            (false))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'projects'::regnamespace
                      AND c.relname IN ('project')
                      AND a.attnum > 0 AND NOT a.attisdropped
                )
                AND EXISTS (
                    SELECT FROM pg_class c WHERE c.oid = to_regclass('projects.project')
                        AND cardinality(c.relacl) = 2 AND c.relacl @> ARRAY[
                            'craftos_projects_owner=arwdDxtm/craftos_projects_owner',
                            'craftos_host_runtime=ar/craftos_projects_owner']::aclitem[]
                        AND NOT EXISTS (SELECT FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attacl IS NOT NULL)
                        -- The three ProjectDirectory policies plus the insert binding above.
                        AND (SELECT count(*) = 4 AND bool_and(p.polroles = ARRAY[to_regrole('craftos_host_runtime')::oid])
                            AND encode(sha256(convert_to(string_agg(jsonb_build_array(c.relname, p.polname, p.polcmd,
                                p.polpermissive, pg_get_expr(p.polqual, p.polrelid), pg_get_expr(p.polwithcheck, p.polrelid))::text,
                                chr(10) ORDER BY c.relname COLLATE "C", p.polname COLLATE "C"), 'UTF8')), 'hex') =
                                '37b1dd62382426cb56bce192aafefe639580c5965458c10259587570dbb03041'
                            FROM pg_policy p WHERE p.polrelid = c.oid)
                        AND (SELECT count(*) = 2 FROM pg_index i WHERE i.indrelid = c.oid
                            AND i.indisvalid AND i.indislive AND i.indisready AND i.indisunique AND i.indimmediate
                            AND i.indpred IS NULL AND i.indexprs IS NULL AND NOT i.indnullsnotdistinct
                            AND pg_get_indexdef(i.indexrelid) IN (
                                'CREATE UNIQUE INDEX ux_company_project ON projects.project USING btree (tenant_id, company_id, number)',
                                'CREATE UNIQUE INDEX ux_project_request ON projects.project USING btree (tenant_id, company_id, actor_id, request_id)'))
                )
                AND EXISTS (
                    SELECT FROM pg_class c WHERE c.oid = 'projects.project_series'::regclass
                      AND c.relkind='r' AND c.relowner=to_regrole('craftos_projects_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                      AND coalesce(c.relacl,acldefault('r',c.relowner))=acldefault('r',c.relowner)
                      AND NOT has_table_privilege('craftos_host_runtime',c.oid,
                            'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                      AND (SELECT count(*)=11 AND bool_and(
                            (SELECT coalesce(bool_and(g.grantor=c.relowner AND g.grantee=to_regrole('craftos_host_runtime')
                                  AND NOT g.is_grantable AND g.privilege_type IN ('SELECT','INSERT')),true)
                                AND count(*) FILTER (WHERE g.privilege_type='SELECT') =
                                    (a.attname IN ('tenant_id','company_id','revision','mode','pattern','digits','first'))::integer
                                AND count(*) FILTER (WHERE g.privilege_type='INSERT') =
                                    (a.attname IN ('tenant_id','company_id','revision','mode','pattern','digits','first','reason'))::integer
                             FROM aclexplode(a.attacl) g)
                            AND has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'SELECT') =
                                (a.attname IN ('tenant_id','company_id','revision','mode','pattern','digits','first'))
                            AND has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'INSERT') =
                                (a.attname IN ('tenant_id','company_id','revision','mode','pattern','digits','first','reason'))
                            AND NOT has_column_privilege('craftos_host_runtime',c.oid,a.attnum,
                                'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION'))
                        FROM pg_attribute a WHERE a.attrelid=c.oid AND a.attnum>0 AND NOT a.attisdropped)
                      AND (SELECT count(*)=3 AND bool_and(p.polroles=ARRAY[to_regrole('craftos_host_runtime')::oid])
                             FROM pg_policy p WHERE p.polrelid=c.oid)
                )
                AND (SELECT count(*)=1 AND bool_and(d.defaclnamespace=0 AND d.defaclobjtype='f'
                        AND d.defaclacl=ARRAY['craftos_projects_owner=X/craftos_projects_owner']::aclitem[])
                     FROM pg_default_acl d WHERE d.defaclrole=to_regrole('craftos_projects_owner')
                       AND d.defaclnamespace IN (0,'projects'::regnamespace) AND d.defaclobjtype IN ('r','f'))
                AND (SELECT count(*)=2 AND bool_and(a.atttypid='bigint'::regtype AND NOT a.attnotnull
                        AND NOT a.atthasdef AND a.attgenerated='' AND a.attidentity='')
                     FROM pg_attribute a WHERE a.attrelid='projects.project'::regclass AND a.attname IN ('series_revision','sequence'))
                -- PostgreSQL 18 definitions of the original ProjectDirectory and CompanyNumbering
                -- constraints, including the immutable request/membership pair.
                AND (SELECT count(*)=6 FROM pg_constraint k WHERE k.conrelid='projects.project'::regclass
                        AND k.connamespace='projects'::regnamespace AND k.convalidated AND k.conenforced
                        AND NOT k.condeferrable AND NOT k.condeferred AND k.conislocal AND k.conparentid=0 AND (
                        (k.conname='pk_project' AND k.contype='p' AND pg_get_constraintdef(k.oid)='PRIMARY KEY (tenant_id, id)'
                            AND EXISTS (SELECT FROM pg_index i WHERE i.indexrelid=k.conindid AND i.indrelid=k.conrelid
                                AND i.indisprimary AND i.indisunique AND i.indisvalid AND i.indislive AND i.indisready
                                AND i.indimmediate AND NOT i.indnullsnotdistinct AND i.indpred IS NULL AND i.indexprs IS NULL
                                AND pg_get_indexdef(i.indexrelid) =
                                    'CREATE UNIQUE INDEX pk_project ON projects.project USING btree (tenant_id, id)'))
                        OR (k.conname='ck_project_name' AND k.contype='c' AND pg_get_constraintdef(k.oid)=
                            'CHECK ((length(btrim((name)::text)) > 0))')
                        OR (k.conname='ck_project_number' AND k.contype='c' AND pg_get_constraintdef(k.oid)=
                            $number$CHECK (((number)::text ~ '^[A-Z0-9][A-Z0-9_.-]{0,31}$'::text))$number$)
                        OR (k.conname='ck_project_request' AND k.contype='c' AND pg_get_constraintdef(k.oid)=
                            $request$CHECK ((((request_id IS NULL) AND (request_membership_id IS NULL)) OR ((request_id IS NOT NULL) AND (request_membership_id IS NOT NULL) AND (request_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND (request_membership_id <> '00000000-0000-0000-0000-000000000000'::uuid))))$request$)
                        OR (k.conname='fk_project_series' AND k.contype='f' AND k.confrelid='projects.project_series'::regclass
                            AND k.conindid=to_regclass('projects.pk_project_series') AND pg_get_constraintdef(k.oid)=
                            'FOREIGN KEY (tenant_id, company_id, series_revision) REFERENCES projects.project_series(tenant_id, company_id, revision)')
                        OR (k.conname='ck_project_allocation' AND k.contype='c' AND pg_get_constraintdef(k.oid)=
                            $check$CHECK ((((series_revision IS NULL) OR (series_revision > 0)) AND ((sequence IS NULL) OR ((sequence >= 1) AND (sequence <= '999999999999'::bigint) AND (series_revision IS NOT NULL) AND (request_id IS NOT NULL)))))$check$)))
                AND (SELECT count(*)=2 FROM pg_index i WHERE i.indisvalid AND i.indisready AND i.indislive AND i.indisunique
                        AND i.indimmediate AND NOT i.indnullsnotdistinct AND i.indpred IS NULL AND i.indexprs IS NULL
                        AND pg_get_indexdef(i.indexrelid) IN (
                            'CREATE UNIQUE INDEX pk_project_series ON projects.project_series USING btree (tenant_id, company_id, revision)',
                            'CREATE UNIQUE INDEX ux_project_sequence ON projects.project USING btree (tenant_id, company_id, sequence)'))
                AND (SELECT count(*)=2 AND bool_and(p.proowner=to_regrole('craftos_projects_owner') AND NOT p.prosecdef
                        AND NOT p.proleakproof AND p.prokind='f' AND p.proconfig=ARRAY['search_path=pg_catalog'] AND (
                        (p.oid='projects.enforce_project_number()'::regprocedure AND p.prosrc=$body${{ProjectGuard}}$body$
                            AND p.prolang=(SELECT oid FROM pg_language WHERE lanname='plpgsql') AND p.provolatile='v'
                            AND p.proacl=ARRAY['craftos_projects_owner=X/craftos_projects_owner']::aclitem[]
                            AND NOT has_function_privilege('craftos_host_runtime',p.oid,'EXECUTE'))
                        OR (p.oid=to_regprocedure('projects.directory_grants_ok()') AND p.provolatile='s'
                            AND cardinality(p.proacl)=2 AND p.proacl @> ARRAY['craftos_projects_owner=X/craftos_projects_owner',
                                'craftos_host_runtime=X/craftos_projects_owner']::aclitem[])))
                    FROM pg_proc p WHERE p.pronamespace='projects'::regnamespace AND p.proname IN
                        ('enforce_project_number','directory_grants_ok'))
                AND (SELECT count(*)=2 AND bool_and(t.tgfoid='projects.enforce_project_number()'::regprocedure AND t.tgenabled='O'
                        AND t.tgnargs=0 AND t.tgparentid=0 AND t.tgqual IS NULL AND NOT t.tgdeferrable AND NOT t.tginitdeferred
                        AND (t.tgrelid,t.tgname,t.tgtype) IN (
                          ('projects.project_series'::regclass,'check_project_series',7),
                          ('projects.project'::regclass,'check_project_number',5)))
                     FROM pg_trigger t WHERE NOT t.tgisinternal AND (t.tgrelid IN
                         ('projects.project_series'::regclass,'projects.project'::regclass)
                         OR t.tgfoid='projects.enforce_project_number()'::regprocedure))
                -- PostgreSQL 18 canonical definitions for the three policies, columns, defaults
                -- and constraints above. Never derive the expected value from the installation.
                AND (
                    SELECT encode(sha256(convert_to(string_agg(entry,chr(10) ORDER BY entry COLLATE "C"),'UTF8')),'hex') FROM (
                        SELECT jsonb_build_array('policy',p.polname,p.polcmd,p.polpermissive,pg_get_expr(p.polqual,p.polrelid),
                            pg_get_expr(p.polwithcheck,p.polrelid))::text AS entry
                            FROM pg_policy p WHERE p.polrelid='projects.project_series'::regclass
                        UNION ALL
                        SELECT jsonb_build_array('column',a.attname,format_type(a.atttypid,a.atttypmod),a.attnotnull,a.attidentity,
                            a.attgenerated,pg_get_expr(d.adbin,d.adrelid),coll.collname)::text
                            FROM pg_attribute a LEFT JOIN pg_attrdef d ON d.adrelid=a.attrelid AND d.adnum=a.attnum
                            LEFT JOIN pg_collation coll ON coll.oid=a.attcollation
                            WHERE a.attrelid='projects.project_series'::regclass AND a.attnum>0 AND NOT a.attisdropped
                        UNION ALL
                        SELECT jsonb_build_array('constraint',k.conname,pg_get_constraintdef(k.oid),
                            k.convalidated,k.conenforced,k.condeferrable,k.condeferred)::text
                            FROM pg_constraint k WHERE k.conrelid='projects.project_series'::regclass
                    ) inventory
                )='ed1873c39befd349253e31dba6ffb08ef19e914306ff3be70b5e1def119e0bf0';
                DO $verify$
                BEGIN
                    IF projects.directory_grants_ok() IS NOT TRUE THEN
                        RAISE EXCEPTION 'Invalid project series protections';
                    END IF;
                END $verify$;
                """);
        }

        private const string ProjectGuard = """
            DECLARE
                active_revision bigint;
                active_mode text;
                active_pattern text;
                active_digits integer;
                active_first bigint;
                last_issued bigint;
                historical bigint;
                mask record;
                widest text;
                serial_part text;
                matcher text;
                expected text;
                issued_at timestamp;
            BEGIN
                IF pg_trigger_depth() <> 1 OR TG_OP <> 'INSERT' OR
                    current_setting('transaction_isolation') <> 'read committed' OR
                    NEW.tenant_id = '00000000-0000-0000-0000-000000000000'::uuid OR
                    NEW.company_id = '00000000-0000-0000-0000-000000000000'::uuid OR
                    NEW.company_id IS DISTINCT FROM nullif(current_setting('craftos.project_company', true),'')::uuid OR
                    NEW.tenant_id IS DISTINCT FROM nullif(current_setting('craftos.tenant_id', true),'')::uuid OR
                    NOT coalesce(NEW.company_id = ANY(string_to_array(current_setting('craftos.companies',true),',')::uuid[]),false) OR
                    NEW.actor_id IS DISTINCT FROM nullif(current_setting('craftos.actor_id',true),'')::uuid OR
                    NEW.actor_id = '00000000-0000-0000-0000-000000000000'::uuid OR
                    coalesce(nullif(current_setting('craftos.membership_id',true),'')::uuid =
                        '00000000-0000-0000-0000-000000000000'::uuid,true) OR
                    NOT coalesce((TG_RELID = 'projects.project_series'::regclass AND TG_WHEN = 'BEFORE'
                        AND current_setting('craftos.projects',true)='directory' AND current_setting('craftos.project_series',true)='configure')
                        OR (TG_RELID = 'projects.project'::regclass AND TG_WHEN = 'AFTER'
                        AND current_setting('craftos.projects',true)='register' AND current_setting('craftos.project_series',true)='issue'),false)
                THEN RAISE insufficient_privilege; END IF;

                PERFORM pg_advisory_xact_lock(hashtext('craftos.projects.projects'),
                    hashtext(NEW.tenant_id::text || '/' || NEW.company_id::text));
                SELECT revision,mode,pattern,digits,first
                  INTO active_revision,active_mode,active_pattern,active_digits,active_first
                  FROM projects.project_series
                  WHERE tenant_id=NEW.tenant_id AND company_id=NEW.company_id
                  ORDER BY revision DESC LIMIT 1;

                IF TG_RELID = 'projects.project_series'::regclass THEN
                    SELECT greatest(coalesce(active_first,1)-1,max(sequence)) INTO last_issued FROM projects.project
                     WHERE tenant_id=NEW.tenant_id AND company_id=NEW.company_id;
                    -- Match only fully padded, original project numbers. Manual entries in either
                    -- mask, including earlier UTC periods, carry forward without inventing allocations.
                    FOR mask IN SELECT DISTINCT pattern,digits FROM (VALUES
                        (active_pattern,active_digits),(NEW.pattern,NEW.digits)) AS masks(pattern,digits)
                        WHERE pattern IS NOT NULL
                    LOOP
                        widest := replace(replace(replace(replace(mask.pattern,'{JJJJ}','2000'),
                            '{JJ}','00'),'{MM}','12'),'{NR}','999999999999');
                        IF mask.digits NOT BETWEEN 1 AND 12 OR cardinality(string_to_array(mask.pattern,'{NR}')) <> 2 OR
                            cardinality(string_to_array(mask.pattern,'{JJJJ}')) + cardinality(string_to_array(mask.pattern,'{JJ}')) > 3 OR
                            cardinality(string_to_array(mask.pattern,'{MM}')) > 2 OR
                            widest COLLATE "C" !~ '^[A-Z0-9][A-Z0-9_.-]{0,31}$'
                        THEN RAISE check_violation USING CONSTRAINT='project_pattern'; END IF;
                        serial_part := CASE WHEN mask.digits=12 THEN '([0-9]{12})'
                            ELSE format('([0-9]{%s}|[1-9][0-9]{%s,11})',mask.digits,mask.digits) END;
                        matcher := '^' || replace(replace(replace(replace(replace(mask.pattern,'.','[.]'),
                            '{JJJJ}','(?:000[1-9]|00[1-9][0-9]|0[1-9][0-9]{2}|[1-9][0-9]{3})'),
                            '{JJ}','[0-9]{2}'),'{MM}','(?:0[1-9]|1[0-2])'),'{NR}',serial_part) || '$';
                        SELECT max(substring(number COLLATE "C" FROM matcher)::bigint) INTO historical
                          FROM projects.project WHERE tenant_id=NEW.tenant_id AND company_id=NEW.company_id;
                        last_issued := greatest(last_issued,historical);
                    END LOOP;
                    IF NEW.revision <> coalesce(active_revision,0) + 1 OR NEW.first <= last_issued OR
                        (NEW.first=1000000000000 AND last_issued <> 999999999999)
                    THEN RAISE check_violation USING CONSTRAINT='project_floor'; END IF;
                ELSE
                    IF NEW.series_revision IS DISTINCT FROM active_revision OR
                        (NEW.sequence IS NOT NULL) <> coalesce(active_mode='automatic',false)
                    THEN RAISE check_violation USING CONSTRAINT='project_edition'; END IF;
                    IF NEW.sequence IS NOT NULL THEN
                        SELECT greatest(active_first-1,max(sequence)) INTO last_issued FROM projects.project
                         WHERE tenant_id=NEW.tenant_id AND company_id=NEW.company_id AND id<>NEW.id;
                        issued_at := NEW.occurred_at AT TIME ZONE 'UTC';
                        expected := replace(replace(replace(replace(active_pattern,'{JJJJ}',to_char(issued_at,'YYYY')),
                            '{JJ}',to_char(issued_at,'YY')),'{MM}',to_char(issued_at,'MM')),'{NR}',
                            lpad(NEW.sequence::text,greatest(active_digits,length(NEW.sequence::text)),'0'));
                        IF NEW.sequence <> last_issued + 1 OR NEW.number IS DISTINCT FROM expected
                        THEN RAISE check_violation USING CONSTRAINT='project_issue'; END IF;
                    END IF;
                END IF;
                RETURN NEW;
            END
            """;

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Preserve project numbers and editions. Restore a verified consistent backup.");
    }
}

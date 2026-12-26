using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftOS.Catalog.Migrations;

// The three existing number columns are immutable to the runtime and already have
// tenant-wide unique indexes. Keep old roots as the authoritative occupied set.
// Only new inserts receive an assignment. No historical actor or request is invented.
[DbContext(typeof(CatalogDbContext))]
[Migration("20261226002500_DirectoryNumberLedger")]
public sealed class DirectoryNumberLedger : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            -- The original immutable roots are the only source of pre-upgrade reservations.
            -- Do not record an already missing, partial or weakened unique index as trusted.
            DO $legacy$
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM (VALUES
                        ('ux_product_number','product','tenant_id, number'),
                        ('ux_manufacturer_number','manufacturer','tenant_id, number'),
                        ('ux_article_group_number','article_group','tenant_id, number'),
                        ('ux_product_maker','product','tenant_id, manufacturer_id, maker_number')
                    ) expected(idx,tbl,keys)
                    LEFT JOIN pg_index i ON i.indexrelid=to_regclass('catalog.' || expected.idx)
                    WHERE i.indrelid IS DISTINCT FROM to_regclass('catalog.' || expected.tbl)
                        OR NOT (i.indisvalid AND i.indisready AND i.indisunique AND i.indimmediate AND i.indislive)
                        OR pg_get_indexdef(i.indexrelid) IS DISTINCT FROM format(
                            'CREATE UNIQUE INDEX %I ON catalog.%I USING btree (%s)',expected.idx,expected.tbl,expected.keys)
                ) THEN RAISE EXCEPTION 'missing or unsafe catalog identity index'; END IF;
            END $legacy$;

            CREATE TABLE catalog.directory_series_edition (
                tenant_id uuid NOT NULL,
                kind text NOT NULL CHECK (kind IN ('manufacturer','group','product')),
                revision bigint NOT NULL CHECK (revision > 0),
                mode text NOT NULL CHECK (mode IN ('manual','automatic')),
                pattern varchar(40) NOT NULL CHECK (
                    length(pattern) - length(replace(pattern,'{NR}','')) = 4 AND
                    replace(pattern,'{NR}','999999999999') COLLATE "C" ~ '^[A-Z0-9][A-Z0-9_./-]{0,47}$'),
                digits integer NOT NULL CHECK (digits BETWEEN 1 AND 12),
                previous_next bigint NOT NULL CHECK (previous_next BETWEEN 1 AND 1000000000000),
                -- Flat comparisons keep CHECK definitions stable across pg_dump and pg_restore.
                start_floor bigint NOT NULL CHECK (start_floor >= previous_next AND start_floor <= 1000000000000
                    AND (mode = 'manual' OR start_floor <= 999999999999)),
                actor_id uuid NOT NULL,
                membership_id uuid NOT NULL,
                reason varchar(240) NOT NULL CHECK (length(btrim(reason)) > 0 AND reason !~ '[[:cntrl:]]'),
                occurred_at timestamptz NOT NULL DEFAULT statement_timestamp(),
                PRIMARY KEY (tenant_id,kind,revision)
            );
            CREATE TABLE catalog.directory_series_floor (
                tenant_id uuid NOT NULL,
                kind text NOT NULL CHECK (kind IN ('manufacturer','group','product')),
                revision bigint,
                next bigint NOT NULL CHECK (next >= 1 AND next <= 1000000000000 AND (revision IS NOT NULL OR next = 1)),
                PRIMARY KEY (tenant_id,kind),
                FOREIGN KEY (tenant_id,kind,revision) REFERENCES catalog.directory_series_edition
            );
            CREATE TABLE catalog.directory_number_assignment (
                tenant_id uuid NOT NULL,
                kind text NOT NULL,
                number varchar(48) NOT NULL CHECK (number COLLATE "C" ~ '^[A-Z0-9][A-Z0-9_./-]{0,47}$'),
                product_id uuid,
                manufacturer_id uuid,
                group_id uuid,
                subject_id uuid GENERATED ALWAYS AS (coalesce(product_id,manufacturer_id,group_id)) STORED,
                origin text NOT NULL CHECK (origin IN ('manual','automatic','import','feed')
                    AND (origin <> 'feed' OR kind = 'product')),
                edition bigint,
                sequence bigint CHECK (sequence BETWEEN 1 AND 999999999999),
                actor_id uuid NOT NULL,
                membership_id uuid NOT NULL,
                occurred_at timestamptz NOT NULL DEFAULT statement_timestamp(),
                PRIMARY KEY (tenant_id,kind,number),
                UNIQUE (tenant_id,kind,subject_id),
                CHECK (num_nonnulls(product_id,manufacturer_id,group_id) = 1 AND
                    ((kind='product' AND product_id IS NOT NULL) OR
                     (kind='manufacturer' AND manufacturer_id IS NOT NULL) OR
                     (kind='group' AND group_id IS NOT NULL))),
                CHECK ((sequence IS NOT NULL) = (origin='automatic') AND (origin <> 'automatic' OR edition IS NOT NULL)),
                FOREIGN KEY (tenant_id,kind,edition) REFERENCES catalog.directory_series_edition,
                FOREIGN KEY (tenant_id,product_id) REFERENCES catalog.product,
                FOREIGN KEY (tenant_id,manufacturer_id) REFERENCES catalog.manufacturer,
                FOREIGN KEY (tenant_id,group_id) REFERENCES catalog.article_group
            );
            CREATE UNIQUE INDEX uq_directory_automatic_sequence
                ON catalog.directory_number_assignment(tenant_id,kind,sequence) WHERE sequence IS NOT NULL;

            CREATE TABLE catalog.directory_create_receipt (
                tenant_id uuid NOT NULL,
                kind text NOT NULL,
                request_id uuid NOT NULL CHECK (request_id <> '00000000-0000-0000-0000-000000000000'),
                subject_id uuid NOT NULL,
                actor_id uuid NOT NULL,
                membership_id uuid NOT NULL,
                digest char(64) NOT NULL CHECK (digest COLLATE "C" ~ '^[A-F0-9]{64}$'),
                PRIMARY KEY (tenant_id,kind,request_id),
                UNIQUE (tenant_id,kind,subject_id),
                FOREIGN KEY (tenant_id,kind,subject_id)
                    REFERENCES catalog.directory_number_assignment(tenant_id,kind,subject_id)
            );

            REVOKE ALL ON catalog.directory_series_edition, catalog.directory_series_floor,
                catalog.directory_number_assignment, catalog.directory_create_receipt FROM PUBLIC, craftos_host_runtime;
            GRANT SELECT (tenant_id,kind,revision,mode,pattern,digits),
                INSERT (tenant_id,kind,revision,mode,pattern,digits,previous_next,start_floor,actor_id,membership_id,reason)
                ON catalog.directory_series_edition TO craftos_host_runtime;
            GRANT SELECT (tenant_id,kind,revision,next), INSERT (tenant_id,kind,next), UPDATE (revision,next)
                ON catalog.directory_series_floor TO craftos_host_runtime;
            GRANT INSERT (tenant_id,kind,number,product_id,manufacturer_id,group_id,origin,edition,sequence,actor_id,membership_id)
                ON catalog.directory_number_assignment TO craftos_host_runtime;
            GRANT SELECT (tenant_id,kind,request_id,subject_id,digest),
                INSERT (tenant_id,kind,request_id,subject_id,actor_id,membership_id,digest)
                ON catalog.directory_create_receipt TO craftos_host_runtime;

            DO $scope$
            DECLARE tbl text;
            BEGIN
                FOREACH tbl IN ARRAY ARRAY['directory_series_edition','directory_series_floor',
                    'directory_number_assignment','directory_create_receipt']
                LOOP
                    EXECUTE format('ALTER TABLE catalog.%I ENABLE ROW LEVEL SECURITY',tbl);
                    EXECUTE format('ALTER TABLE catalog.%I FORCE ROW LEVEL SECURITY',tbl);
                    EXECUTE format($policy$
                        CREATE POLICY tenant_scope ON catalog.%I AS RESTRICTIVE TO craftos_host_runtime USING (
                            tenant_id = nullif(current_setting('craftos.tenant_id',true),'')::uuid
                            AND nullif(current_setting('craftos.actor_id',true),'')::uuid <> '00000000-0000-0000-0000-000000000000'
                            AND nullif(current_setting('craftos.membership_id',true),'')::uuid <> '00000000-0000-0000-0000-000000000000'
                            AND ((current_setting('craftos.operation',true) = 'catalog.read'
                                    AND current_setting('craftos.directory_action',true) = 'read')
                                OR (current_setting('craftos.operation',true) = 'catalog.edit'
                                    AND current_setting('craftos.directory_action',true) IN ('configure','direct','import','feed'))))
                        $policy$,tbl);
                END LOOP;
            END $scope$;

            CREATE POLICY edition_read ON catalog.directory_series_edition FOR SELECT TO craftos_host_runtime USING (true);
            CREATE POLICY edition_append ON catalog.directory_series_edition FOR INSERT TO craftos_host_runtime WITH CHECK (
                current_setting('craftos.directory_action',true) = 'configure'
                AND actor_id = nullif(current_setting('craftos.actor_id',true),'')::uuid
                AND membership_id = nullif(current_setting('craftos.membership_id',true),'')::uuid);
            CREATE POLICY floor_read ON catalog.directory_series_floor FOR SELECT TO craftos_host_runtime USING (true);
            CREATE POLICY floor_initialize ON catalog.directory_series_floor FOR INSERT TO craftos_host_runtime WITH CHECK (
                revision IS NULL AND next=1 AND (pg_trigger_depth()=1
                    OR current_setting('craftos.directory_action',true) IN ('import','feed')));
            -- Imports may lock the predecessor via SELECT FOR UPDATE. Only the two invoker
            -- triggers can advance the state. Neither arbitrary UPDATE nor DELETE is allowed.
            CREATE POLICY floor_advance ON catalog.directory_series_floor FOR UPDATE TO craftos_host_runtime
                USING (pg_trigger_depth()=1 OR current_setting('craftos.directory_action',true) IN ('import','feed'))
                WITH CHECK (pg_trigger_depth()=1);
            CREATE POLICY assignment_append ON catalog.directory_number_assignment FOR INSERT TO craftos_host_runtime
                WITH CHECK (pg_trigger_depth()=1 AND current_setting('craftos.directory_action',true) IN ('direct','import','feed')
                    AND actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid
                    AND membership_id=nullif(current_setting('craftos.membership_id',true),'')::uuid);
            -- AND this restriction with both receipt policies. Bind the request before reading
            -- the stored digest so a changed payload still conflicts instead of missing the row.
            CREATE POLICY receipt_request ON catalog.directory_create_receipt AS RESTRICTIVE
                FOR ALL TO craftos_host_runtime
                USING (kind=current_setting('craftos.directory_kind',true)
                    AND request_id=nullif(current_setting('craftos.directory_request',true),'')::uuid)
                WITH CHECK (kind=current_setting('craftos.directory_kind',true)
                    AND request_id=nullif(current_setting('craftos.directory_request',true),'')::uuid);
            CREATE POLICY receipt_read ON catalog.directory_create_receipt FOR SELECT TO craftos_host_runtime USING (
                current_setting('craftos.directory_action',true)='direct'
                AND actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid
                AND membership_id=nullif(current_setting('craftos.membership_id',true),'')::uuid);
            CREATE POLICY receipt_append ON catalog.directory_create_receipt FOR INSERT TO craftos_host_runtime WITH CHECK (
                pg_trigger_depth()=1 AND current_setting('craftos.directory_action',true)='direct'
                AND actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid
                AND membership_id=nullif(current_setting('craftos.membership_id',true),'')::uuid);
            """);

        migrationBuilder.Sql("""
            -- Only a validated Catalog pattern may reach the regexp engine. A longer sequence
            -- must not start with zero; literal digits before/after {NR} are part of the key.
            CREATE FUNCTION catalog.directory_expression(mask text, width integer) RETURNS text
            LANGUAGE plpgsql IMMUTABLE STRICT SECURITY INVOKER SET search_path=pg_catalog AS $fn$
            DECLARE digits text;
            BEGIN
                IF width NOT BETWEEN 1 AND 12 OR length(mask) > 40
                    OR length(mask) - length(replace(mask,'{NR}','')) <> 4
                    OR replace(mask,'{NR}','999999999999') COLLATE "C" !~ '^[A-Z0-9][A-Z0-9_./-]{0,47}$'
                THEN RAISE EXCEPTION 'invalid directory format' USING ERRCODE='22023'; END IF;
                digits := CASE WHEN width=12 THEN '([0-9]{12})'
                    ELSE format('([0-9]{%s}|[1-9][0-9]{%s,11})',width,width) END;
                RETURN '^' || replace(replace(mask,'.','[.]'),'{NR}',digits) || '$';
            END $fn$;

            CREATE FUNCTION catalog.directory_maximum(tenant uuid, category text, mask text, width integer) RETURNS bigint
            LANGUAGE plpgsql STABLE CALLED ON NULL INPUT SECURITY INVOKER SET search_path=pg_catalog AS $fn$
            DECLARE
                nil CONSTANT uuid := '00000000-0000-0000-0000-000000000000';
                actor text := current_setting('craftos.actor_id',true);
                membership text := current_setting('craftos.membership_id',true);
                scoped_tenant text := current_setting('craftos.tenant_id',true);
                expression text;
                highest bigint;
            BEGIN
                IF current_setting('craftos.directory_action',true) IS DISTINCT FROM 'configure'
                    OR current_setting('craftos.operation',true) IS DISTINCT FROM 'catalog.edit'
                    OR tenant IS NULL OR tenant = nil
                    OR pg_input_is_valid(actor,'uuid') IS NOT TRUE
                    OR pg_input_is_valid(membership,'uuid') IS NOT TRUE
                    OR pg_input_is_valid(scoped_tenant,'uuid') IS NOT TRUE
                THEN RAISE EXCEPTION 'invalid directory scope' USING ERRCODE='42501'; END IF;
                IF actor::uuid = nil OR membership::uuid = nil OR tenant IS DISTINCT FROM scoped_tenant::uuid
                THEN RAISE EXCEPTION 'invalid directory scope' USING ERRCODE='42501'; END IF;
                -- Preserve null propagation for non-scope arguments after validating the tenant.
                IF category IS NULL OR mask IS NULL OR width IS NULL THEN RETURN NULL; END IF;
                expression := catalog.directory_expression(mask,width);
                CASE category
                    WHEN 'product' THEN
                        SELECT max(substring(number COLLATE "C" FROM expression)::bigint) INTO highest
                        FROM catalog.product WHERE tenant_id=tenant;
                    WHEN 'manufacturer' THEN
                        SELECT max(substring(number COLLATE "C" FROM expression)::bigint) INTO highest
                        FROM catalog.manufacturer WHERE tenant_id=tenant;
                    WHEN 'group' THEN
                        SELECT max(substring(number COLLATE "C" FROM expression)::bigint) INTO highest
                        FROM catalog.article_group WHERE tenant_id=tenant;
                    ELSE RAISE EXCEPTION 'unknown directory' USING ERRCODE='22023';
                END CASE;
                RETURN coalesce(highest,0);
            END $fn$;

            CREATE FUNCTION catalog.install_directory_edition() RETURNS trigger
            LANGUAGE plpgsql SECURITY INVOKER SET search_path=pg_catalog AS $fn$
            DECLARE prior bigint; old_revision bigint; minimum bigint;
            BEGIN
                PERFORM pg_advisory_xact_lock(hashtext('craftos.catalog.directory'),
                    hashtext(replace(NEW.tenant_id::text,'-','') || '/' || NEW.kind));
                INSERT INTO catalog.directory_series_floor(tenant_id,kind,next)
                    VALUES (NEW.tenant_id,NEW.kind,1) ON CONFLICT DO NOTHING;
                SELECT next,revision INTO STRICT prior,old_revision FROM catalog.directory_series_floor
                 WHERE tenant_id=NEW.tenant_id AND kind=NEW.kind FOR UPDATE;
                IF NEW.previous_next <> prior OR NEW.revision <> coalesce(old_revision,0)+1 THEN
                    RAISE EXCEPTION 'stale directory edition' USING ERRCODE='40001';
                END IF;
                minimum := prior;
                IF NOT EXISTS (SELECT 1 FROM catalog.directory_series_edition WHERE tenant_id=NEW.tenant_id
                               AND kind=NEW.kind AND revision=old_revision AND pattern=NEW.pattern AND digits=NEW.digits)
                THEN
                    minimum := greatest(minimum, 1 + catalog.directory_maximum(NEW.tenant_id,NEW.kind,NEW.pattern,NEW.digits));
                END IF;
                IF NEW.start_floor < minimum OR (NEW.start_floor=1000000000000 AND minimum<>NEW.start_floor) THEN
                    RAISE EXCEPTION 'unsafe directory start' USING ERRCODE='40001';
                END IF;
                UPDATE catalog.directory_series_floor SET next=NEW.start_floor,revision=NEW.revision
                 WHERE tenant_id=NEW.tenant_id AND kind=NEW.kind;
                IF NOT FOUND THEN RAISE EXCEPTION 'missing directory floor' USING ERRCODE='40001'; END IF;
                RETURN NEW;
            END $fn$;
            CREATE TRIGGER directory_edition_installed AFTER INSERT ON catalog.directory_series_edition
                FOR EACH ROW EXECUTE FUNCTION catalog.install_directory_edition();

            CREATE FUNCTION catalog.record_directory_number() RETURNS trigger
            LANGUAGE plpgsql SECURITY INVOKER SET search_path=pg_catalog AS $fn$
            DECLARE
                category text := TG_ARGV[0];
                action text := current_setting('craftos.directory_action',true);
                actor uuid := nullif(current_setting('craftos.actor_id',true),'')::uuid;
                membership uuid := nullif(current_setting('craftos.membership_id',true),'')::uuid;
                request uuid := nullif(current_setting('craftos.directory_request',true),'')::uuid;
                prior bigint; current_revision bigint; current_mode text; observed bigint; allocated bigint;
                source text;
            BEGIN
                IF current_setting('craftos.operation',true) IS DISTINCT FROM 'catalog.edit'
                    OR NEW.tenant_id IS DISTINCT FROM nullif(current_setting('craftos.tenant_id',true),'')::uuid
                    OR action IS NULL OR action NOT IN ('direct','import','feed')
                    OR (action='feed' AND category<>'product')
                    OR actor IS NULL OR membership IS NULL OR (action<>'direct' AND request IS NOT NULL)
                THEN RAISE EXCEPTION 'invalid directory writer' USING ERRCODE='42501'; END IF;

                PERFORM pg_advisory_xact_lock(hashtext('craftos.catalog.directory'),
                    hashtext(replace(NEW.tenant_id::text,'-','') || '/' || category));
                SELECT next,revision INTO prior,current_revision FROM catalog.directory_series_floor
                 WHERE tenant_id=NEW.tenant_id AND kind=category FOR UPDATE;
                IF NOT FOUND THEN
                    INSERT INTO catalog.directory_series_floor(tenant_id,kind,next) VALUES (NEW.tenant_id,category,1);
                    prior := 1;
                END IF;
                IF current_revision IS NOT NULL THEN
                    SELECT mode,substring(NEW.number COLLATE "C" FROM catalog.directory_expression(pattern,digits))::bigint
                      INTO STRICT current_mode,observed FROM catalog.directory_series_edition
                     WHERE tenant_id=NEW.tenant_id AND kind=category AND revision=current_revision;
                END IF;
                source := CASE WHEN action='direct' THEN coalesce(current_mode,'manual') ELSE action END;
                IF source='automatic' THEN
                    IF request IS NULL OR observed IS DISTINCT FROM prior OR prior > 999999999999 THEN
                        RAISE EXCEPTION 'incorrect automatic assignment' USING ERRCODE='40001';
                    END IF;
                    allocated := prior;
                END IF;
                IF observed >= prior THEN
                    UPDATE catalog.directory_series_floor SET next=observed+1
                     WHERE tenant_id=NEW.tenant_id AND kind=category;
                    IF NOT FOUND THEN RAISE EXCEPTION 'missing directory floor' USING ERRCODE='40001'; END IF;
                END IF;
                INSERT INTO catalog.directory_number_assignment
                    (tenant_id,kind,number,product_id,manufacturer_id,group_id,origin,edition,sequence,actor_id,membership_id)
                VALUES (NEW.tenant_id,category,NEW.number,CASE WHEN category='product' THEN NEW.id END,
                    CASE WHEN category='manufacturer' THEN NEW.id END, CASE WHEN category='group' THEN NEW.id END,
                    source,current_revision,allocated,actor,membership);
                IF request IS NOT NULL THEN
                    INSERT INTO catalog.directory_create_receipt
                        (tenant_id,kind,request_id,subject_id,actor_id,membership_id,digest)
                    VALUES (NEW.tenant_id,category,request,NEW.id,actor,membership,current_setting('craftos.directory_digest',true));
                END IF;
                RETURN NEW;
            END $fn$;

            CREATE TRIGGER directory_product_record AFTER INSERT ON catalog.product
                FOR EACH ROW EXECUTE FUNCTION catalog.record_directory_number('product');
            CREATE TRIGGER directory_maker_record AFTER INSERT ON catalog.manufacturer
                FOR EACH ROW EXECUTE FUNCTION catalog.record_directory_number('manufacturer');
            CREATE TRIGGER directory_group_record AFTER INSERT ON catalog.article_group
                FOR EACH ROW EXECUTE FUNCTION catalog.record_directory_number('group');

            REVOKE ALL ON FUNCTION catalog.directory_expression(text,integer),
                catalog.directory_maximum(uuid,text,text,integer), catalog.install_directory_edition(),
                catalog.record_directory_number() FROM PUBLIC;
            GRANT EXECUTE ON FUNCTION catalog.directory_expression(text,integer),
                catalog.directory_maximum(uuid,text,text,integer) TO craftos_host_runtime;
            """);

        migrationBuilder.Sql("""
            -- Fixed reference for the authored PostgreSQL 18 definitions below. Never adopt
            -- the installation's current definitions as a new baseline during migration.
            CREATE FUNCTION catalog.directory_definition_ok() RETURNS boolean
            LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog
            AS $definition$
            SELECT (
                    SELECT encode(sha256(convert_to(string_agg(entry,E'\n' ORDER BY entry COLLATE "C"),'UTF8')),'hex')
                    FROM (
                        SELECT jsonb_build_array('policy',c.relname,p.polname,p.polcmd,p.polpermissive,
                            pg_get_expr(p.polqual,p.polrelid),pg_get_expr(p.polwithcheck,p.polrelid))::text AS entry
                        FROM pg_policy p JOIN pg_class c ON c.oid=p.polrelid
                        WHERE c.relnamespace='catalog'::regnamespace AND p.polname <> 'receipt_request' AND c.relname IN
                            ('directory_series_floor','directory_series_edition','directory_number_assignment','directory_create_receipt')
                        UNION ALL
                        SELECT jsonb_build_array('column',c.relname,a.attname,format_type(a.atttypid,a.atttypmod),
                            a.attnotnull,a.attidentity,a.attgenerated,pg_get_expr(d.adbin,d.adrelid),coll.collname)::text
                        FROM pg_attribute a JOIN pg_class c ON c.oid=a.attrelid
                        LEFT JOIN pg_attrdef d ON d.adrelid=a.attrelid AND d.adnum=a.attnum
                        LEFT JOIN pg_collation coll ON coll.oid=a.attcollation
                        WHERE c.relnamespace='catalog'::regnamespace AND a.attnum>0 AND NOT a.attisdropped AND c.relname IN
                            ('directory_series_floor','directory_series_edition','directory_number_assignment','directory_create_receipt')
                        UNION ALL
                        SELECT jsonb_build_array('constraint',c.relname,k.conname,pg_get_constraintdef(k.oid),
                            k.convalidated,k.conenforced,k.condeferrable,k.condeferred)::text
                        FROM pg_constraint k JOIN pg_class c ON c.oid=k.conrelid
                        WHERE c.relnamespace='catalog'::regnamespace AND c.relname IN
                            ('directory_series_floor','directory_series_edition','directory_number_assignment','directory_create_receipt')
                        UNION ALL
                        SELECT jsonb_build_array('index',pg_get_indexdef(i.indexrelid),i.indisvalid,i.indisready)::text
                        FROM pg_index i JOIN pg_class c ON i.indexrelid=c.oid WHERE c.relnamespace='catalog'::regnamespace
                            AND c.relname IN ('uq_directory_automatic_sequence','ux_product_number','ux_article_group_number',
                                'ux_manufacturer_number','ux_product_maker')
                        UNION ALL
                        SELECT jsonb_build_array('trigger',pg_get_triggerdef(t.oid),t.tgenabled)::text
                        FROM pg_trigger t JOIN pg_class c ON t.tgrelid=c.oid
                        WHERE NOT t.tgisinternal AND c.relnamespace='catalog'::regnamespace AND
                            (c.relname IN ('product','manufacturer','article_group','directory_series_floor',
                                'directory_series_edition','directory_number_assignment','directory_create_receipt')
                             OR starts_with(t.tgname,'directory_')
                             OR t.tgfoid IN (to_regprocedure('catalog.record_directory_number()'),
                                             to_regprocedure('catalog.install_directory_edition()')))
                        UNION ALL
                        SELECT jsonb_build_array('function',pg_get_functiondef(p.oid),pg_get_userbyid(p.proowner),
                            has_function_privilege('craftos_host_runtime',p.oid,'EXECUTE'),
                            has_function_privilege('craftos_host_runtime',p.oid,'EXECUTE WITH GRANT OPTION'))::text
                        FROM pg_proc p WHERE p.pronamespace='catalog'::regnamespace AND p.proname IN
                            ('directory_expression','directory_maximum','install_directory_edition','record_directory_number')
                    ) members
            ) = '22ba21522202547de48820fe2ca989d7e2e74ae7e7c5d3940e93f5ee7237476a'
            -- Pin the additional policy separately from the unchanged original inventory.
            AND EXISTS (SELECT FROM pg_policy p WHERE p.polrelid='catalog.directory_create_receipt'::regclass
                AND p.polname='receipt_request' AND p.polcmd='*' AND NOT p.polpermissive
                AND p.polroles=ARRAY[to_regrole('craftos_host_runtime')::oid]
                AND pg_get_expr(p.polqual,p.polrelid) =
                    $binding$((kind = current_setting('craftos.directory_kind'::text, true)) AND (request_id = (NULLIF(current_setting('craftos.directory_request'::text, true), ''::text))::uuid))$binding$
                AND pg_get_expr(p.polwithcheck,p.polrelid)=pg_get_expr(p.polqual,p.polrelid));
            $definition$;

            -- Preserve all existing Catalog checks at the original bootstrap/readiness entry point.
            ALTER FUNCTION catalog.runtime_grants_ok() RENAME TO original_runtime_grants_ok;
            CREATE FUNCTION catalog.runtime_grants_ok() RETURNS boolean
            LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog
            RETURN catalog.original_runtime_grants_ok() AND catalog.directory_definition_ok()
            AND encode(sha256(convert_to(pg_get_functiondef(to_regprocedure('catalog.original_runtime_grants_ok()')),
                'UTF8')),'hex')='94ac560385db840495a66a7787645c0ded46427236598669cc0795c8b4761085'
            AND encode(sha256(convert_to(pg_get_functiondef(to_regprocedure('catalog.directory_definition_ok()')),
                'UTF8')),'hex')='c6a39621e5ce138265793b2851b09a5f2c351ca444098a12605b57f4ab0d19b8'
            -- The four definitions pinned in Catalog are the only permitted callers,
            -- including trigger bindings to either routine from a different schema.
            AND (SELECT count(*)=4 FROM pg_trigger WHERE tgfoid IN
                (to_regprocedure('catalog.record_directory_number()'),to_regprocedure('catalog.install_directory_edition()')))
            AND (
                SELECT count(DISTINCT c.oid)=4 AND bool_and(
                    c.relowner=to_regrole('craftos_catalog_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                    AND coalesce(c.relacl,acldefault('r',c.relowner))=acldefault('r',c.relowner)
                    AND NOT has_table_privilege('craftos_host_runtime',c.oid,
                        'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                    -- Require every effective column privilege to be a direct grant from this
                    -- owner. A second grantee or grantor is a mismatch even for the same access.
                    AND (SELECT coalesce(bool_and(g.grantor=c.relowner AND g.grantee=to_regrole('craftos_host_runtime')
                                AND NOT g.is_grantable AND g.privilege_type IN ('SELECT','INSERT','UPDATE')),true)
                            AND count(*) FILTER (WHERE g.privilege_type='SELECT') =
                                has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'SELECT')::integer
                            AND count(*) FILTER (WHERE g.privilege_type='INSERT') =
                                has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'INSERT')::integer
                            AND count(*) FILTER (WHERE g.privilege_type='UPDATE') =
                                has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'UPDATE')::integer
                        FROM aclexplode(a.attacl) g)
                    AND NOT has_column_privilege('craftos_host_runtime',c.oid,a.attnum,
                        'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                    AND has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'SELECT') = (
                        (c.relname='directory_series_floor' AND a.attname IN ('tenant_id','kind','revision','next'))
                        OR (c.relname='directory_series_edition' AND a.attname IN ('tenant_id','kind','revision','mode','pattern','digits'))
                        OR (c.relname='directory_create_receipt' AND a.attname IN ('tenant_id','kind','request_id','subject_id','digest')))
                    AND has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'INSERT') = (
                        a.attname<>'occurred_at' AND NOT (c.relname='directory_number_assignment' AND a.attname='subject_id')
                        AND NOT (c.relname='directory_series_floor' AND a.attname='revision'))
                    AND has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'UPDATE') = (
                        c.relname='directory_series_floor' AND a.attname IN ('revision','next')))
                FROM pg_class c JOIN pg_attribute a ON c.oid=a.attrelid
                WHERE c.relnamespace='catalog'::regnamespace AND a.attnum>0 AND NOT a.attisdropped
                    AND c.relname IN ('directory_series_floor','directory_series_edition','directory_number_assignment','directory_create_receipt')
            ) AND (
                SELECT count(*)=13 AND bool_and(p.polroles=ARRAY[to_regrole('craftos_host_runtime')::oid])
                FROM pg_policy p JOIN pg_class c ON p.polrelid=c.oid
                WHERE c.relnamespace='catalog'::regnamespace AND c.relname IN
                    ('directory_series_floor','directory_series_edition','directory_number_assignment','directory_create_receipt')
            ) AND (
                -- Check the complete signatures and exact owner-issued EXECUTE entries.
                -- Both trigger routines are callable only through their triggers by runtime.
                WITH signatures(routine,allow_runtime) AS (VALUES
                    (to_regprocedure('catalog.directory_expression(text,integer)'),true),
                    (to_regprocedure('catalog.directory_maximum(uuid,text,text,integer)'),true),
                    (to_regprocedure('catalog.install_directory_edition()'),false),
                    (to_regprocedure('catalog.record_directory_number()'),false),
                    (to_regprocedure('catalog.directory_definition_ok()'),true),
                    (to_regprocedure('catalog.original_runtime_grants_ok()'),true),
                    (to_regprocedure('catalog.runtime_grants_ok()'),true)
                )
                SELECT count(*)=7 AND bool_and(s.routine IS NOT NULL AND p.proowner=to_regrole('craftos_catalog_owner')
                    AND p.prokind='f' AND NOT p.prosecdef AND NOT p.proleakproof
                    AND has_function_privilege('craftos_host_runtime',p.oid,'EXECUTE')=s.allow_runtime
                    AND NOT has_function_privilege('craftos_host_runtime',p.oid,'EXECUTE WITH GRANT OPTION')
                    AND (SELECT bool_and(g.grantor=p.proowner AND NOT g.is_grantable AND g.privilege_type='EXECUTE')
                            AND count(*)=1+s.allow_runtime::integer
                            AND count(*) FILTER (WHERE g.grantee=p.proowner)=1
                            AND count(*) FILTER (WHERE g.grantee=to_regrole('craftos_host_runtime'))=s.allow_runtime::integer
                         FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) g))
                FROM pg_proc p LEFT JOIN signatures s ON s.routine=p.oid
                WHERE p.pronamespace='catalog'::regnamespace AND (starts_with(p.proname,'directory_')
                    OR p.proname IN ('install_directory_edition','record_directory_number',
                                     'original_runtime_grants_ok','runtime_grants_ok'))
            ) AND (
                -- The existing bootstrap revokes global PUBLIC execution. There are no
                -- additional table or routine defaults for this owner in the Catalog schema.
                SELECT count(*)=1 AND bool_and(d.defaclnamespace=0 AND d.defaclobjtype='f'
                    AND (SELECT count(*)=1 AND bool_and(g.grantor=d.defaclrole AND g.grantee=d.defaclrole
                            AND g.privilege_type='EXECUTE' AND NOT g.is_grantable)
                         FROM aclexplode(d.defaclacl) g))
                FROM pg_default_acl d WHERE d.defaclrole=to_regrole('craftos_catalog_owner')
                    AND d.defaclnamespace IN (0,'catalog'::regnamespace) AND d.defaclobjtype IN ('r','f')
            );
            REVOKE ALL ON FUNCTION catalog.directory_definition_ok(), catalog.runtime_grants_ok() FROM PUBLIC;
            GRANT EXECUTE ON FUNCTION catalog.directory_definition_ok(), catalog.runtime_grants_ok() TO craftos_host_runtime;
            DO $check$
            BEGIN
                IF catalog.runtime_grants_ok() IS NOT TRUE THEN RAISE EXCEPTION 'directory protection check failed'; END IF;
            END $check$;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Catalog number history must be preserved. Restore a verified pre-upgrade backup.");
}

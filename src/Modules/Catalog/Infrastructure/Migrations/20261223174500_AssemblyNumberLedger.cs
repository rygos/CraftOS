using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftOS.Catalog.Migrations;

// UNACTIVATED source checkpoint. Integrate with the exact assembly Create
// writer, Host readiness and Recovery inventory before applying in any
// product deployment. SQL-only metadata, no EF snapshot alteration.
[DbContext(typeof(CatalogDbContext))]
[Migration("20261223174500_AssemblyNumberLedger")]
public sealed class AssemblyNumberLedger : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE FUNCTION catalog.assembly_number_pattern_ok(p text, digits integer) RETURNS boolean
        LANGUAGE sql IMMUTABLE STRICT SECURITY INVOKER SET search_path = pg_catalog
        RETURN length(p) <= 40 AND digits BETWEEN 1 AND 12
            AND p COLLATE "C" ~ '^[A-Z0-9_./{}-]+$'
            AND strpos(p,'{NR}') > 0 AND strpos(substr(p,strpos(p,'{NR}')+4),'{NR}') = 0
            AND replace(p,'{NR}','999999999999') COLLATE "C" ~ '^[A-Z0-9][A-Z0-9_./-]{0,47}$';
        
        CREATE FUNCTION catalog.assembly_number_format(p text, digits integer, n bigint) RETURNS text
        LANGUAGE sql IMMUTABLE STRICT SECURITY INVOKER SET search_path = pg_catalog
        RETURN CASE WHEN catalog.assembly_number_pattern_ok(p,digits) AND n BETWEEN 1 AND 999999999999
            THEN replace(p,'{NR}',lpad(n::text,greatest(digits,length(n::text)),'0')) END;
        
        CREATE FUNCTION catalog.assembly_number_exact(p text, digits integer, number text) RETURNS bigint
        LANGUAGE plpgsql IMMUTABLE STRICT SECURITY INVOKER SET search_path = pg_catalog
        AS $function$
        DECLARE a text; b text; value text; n bigint;
        BEGIN
            IF catalog.assembly_number_pattern_ok(p,digits) IS DISTINCT FROM true OR length(number)>48 THEN RETURN NULL; END IF;
            a := split_part(p,'{NR}',1); b := split_part(p,'{NR}',2);
            IF length(number)<=length(a)+length(b) OR left(number,length(a)) COLLATE "C" <> a
                OR right(number,length(b)) COLLATE "C" <> b THEN RETURN NULL; END IF;
            value := substr(number,length(a)+1,length(number)-length(a)-length(b));
            IF value COLLATE "C" !~ '^[0-9]{1,12}$' THEN RETURN NULL; END IF;
            n := value::bigint;
            IF n < 1 OR catalog.assembly_number_format(p,digits,n) COLLATE "C" IS DISTINCT FROM number COLLATE "C" THEN RETURN NULL; END IF;
            RETURN n;
        END
        $function$;
        
        ALTER TABLE catalog.assembly_head ADD COLUMN number_claim_id uuid;
        ALTER TABLE catalog.assembly_head ADD CONSTRAINT assembly_number_head_marker
            CHECK (number_claim_id IS NULL OR number_claim_id <> '00000000-0000-0000-0000-000000000000');
        ALTER TABLE catalog.assembly_head ADD CONSTRAINT assembly_number_head_pin
            UNIQUE (tenant_id,id,number,kind,actor_id,number_claim_id);
        ALTER TABLE catalog.assembly_version ADD CONSTRAINT assembly_number_version_pin
            UNIQUE (tenant_id,id,assembly_id,revision,actor_id);
        
        CREATE TABLE catalog.assembly_number_edition (
            tenant_id uuid NOT NULL, revision bigint NOT NULL, previous_revision bigint,
            mode text NOT NULL, pattern text NOT NULL, digits integer NOT NULL,
            requested_first bigint, historical_maximum bigint,
            prior_fence bigint NOT NULL, fence_revision bigint NOT NULL,
            prior_floor bigint NOT NULL, next_floor bigint NOT NULL,
            actor_id uuid NOT NULL, membership_id uuid NOT NULL, reason varchar(240) NOT NULL, occurred_at timestamptz NOT NULL,
            CONSTRAINT assembly_number_edition_pk PRIMARY KEY (tenant_id,revision),
            CONSTRAINT assembly_number_edition_fence UNIQUE (tenant_id,fence_revision),
            CONSTRAINT assembly_number_edition_prior_fk FOREIGN KEY (tenant_id,previous_revision)
                REFERENCES catalog.assembly_number_edition(tenant_id,revision),
            CONSTRAINT assembly_number_edition_chain CHECK (revision>0 AND revision=coalesce(previous_revision,0)+1
                AND (previous_revision IS NULL OR previous_revision>0)
                AND prior_fence>=0 AND fence_revision=prior_fence+1),
            CONSTRAINT assembly_number_edition_mode CHECK (mode='manual' OR mode='automatic'),
            CONSTRAINT assembly_number_edition_reason CHECK (length(reason)>0 AND btrim(reason)=reason
                AND reason COLLATE "C" !~ '[[:cntrl:]]'),
            CONSTRAINT assembly_number_edition_pattern CHECK (catalog.assembly_number_pattern_ok(pattern,digits)),
            -- Explicit first two comparisons match pg_dump's left AND flattening before the digest is pinned.
            CONSTRAINT assembly_number_edition_range CHECK (prior_floor >= 1 AND prior_floor <= 1000000000000
                AND next_floor BETWEEN prior_floor AND 1000000000000
                AND (requested_first IS NULL OR requested_first BETWEEN prior_floor AND 999999999999)
                AND (historical_maximum IS NULL OR historical_maximum BETWEEN 1 AND 999999999999)),
            CONSTRAINT assembly_number_edition_scope CHECK (tenant_id<>'00000000-0000-0000-0000-000000000000'
                AND actor_id<>'00000000-0000-0000-0000-000000000000'
                AND membership_id<>'00000000-0000-0000-0000-000000000000' AND isfinite(occurred_at))
        );
        
        CREATE TABLE catalog.assembly_number_floor (
            tenant_id uuid NOT NULL, settings_revision bigint, fence_revision bigint NOT NULL, next_value bigint NOT NULL,
            CONSTRAINT assembly_number_floor_pk PRIMARY KEY (tenant_id),
            CONSTRAINT assembly_number_floor_edition_fk FOREIGN KEY (tenant_id,settings_revision)
                REFERENCES catalog.assembly_number_edition(tenant_id,revision),
            CONSTRAINT assembly_number_floor_range CHECK (fence_revision>=1 AND next_value BETWEEN 1 AND 1000000000000
                AND (settings_revision IS NOT NULL OR next_value=1))
        );
        
        CREATE TABLE catalog.assembly_number_claim (
            tenant_id uuid NOT NULL, id uuid NOT NULL, head_id uuid NOT NULL, number varchar(48) NOT NULL,
            kind varchar(8) NOT NULL, actor_id uuid NOT NULL, membership_id uuid NOT NULL,
            first_version_id uuid NOT NULL, first_revision bigint NOT NULL DEFAULT 1,
            origin text NOT NULL, settings_revision bigint, sequence_value bigint, request_id uuid,
            prior_fence bigint NOT NULL, fence_revision bigint NOT NULL,
            prior_floor bigint NOT NULL, next_floor bigint NOT NULL, occurred_at timestamptz NOT NULL,
            CONSTRAINT assembly_number_claim_pk PRIMARY KEY (tenant_id,id),
            CONSTRAINT assembly_number_claim_head_unique UNIQUE (tenant_id,head_id),
            CONSTRAINT assembly_number_claim_number_unique UNIQUE (tenant_id,number),
            CONSTRAINT assembly_number_claim_fence UNIQUE (tenant_id,fence_revision),
            CONSTRAINT assembly_number_claim_auto_sequence UNIQUE (tenant_id,sequence_value),
            CONSTRAINT assembly_number_claim_head_pin UNIQUE (tenant_id,id,head_id,number,kind,actor_id),
            CONSTRAINT assembly_number_claim_receipt_pin UNIQUE (tenant_id,id,actor_id,membership_id,request_id,head_id,first_version_id,kind),
            CONSTRAINT assembly_number_claim_head_fk FOREIGN KEY (tenant_id,head_id,number,kind,actor_id,id)
                REFERENCES catalog.assembly_head(tenant_id,id,number,kind,actor_id,number_claim_id),
            CONSTRAINT assembly_number_claim_first_fk FOREIGN KEY (tenant_id,first_version_id,head_id,first_revision,actor_id)
                REFERENCES catalog.assembly_version(tenant_id,id,assembly_id,revision,actor_id),
            CONSTRAINT assembly_number_claim_edition_fk FOREIGN KEY (tenant_id,settings_revision)
                REFERENCES catalog.assembly_number_edition(tenant_id,revision),
            CONSTRAINT assembly_number_claim_kind CHECK (kind='service' OR kind='kit' OR kind='package'),
            CONSTRAINT assembly_number_claim_first CHECK (first_revision=1),
            CONSTRAINT assembly_number_claim_origin CHECK (
                (origin='manual' AND sequence_value IS NULL) OR
                (origin='automatic' AND sequence_value IS NOT NULL AND settings_revision IS NOT NULL AND request_id IS NOT NULL)),
            CONSTRAINT assembly_number_claim_range CHECK (prior_fence>=0 AND fence_revision=prior_fence+1
                AND prior_floor BETWEEN 1 AND 1000000000000 AND next_floor BETWEEN prior_floor AND 1000000000000
                AND (sequence_value IS NULL OR sequence_value BETWEEN 1 AND 999999999999)),
            CONSTRAINT assembly_number_claim_scope CHECK (id<>'00000000-0000-0000-0000-000000000000'
                AND tenant_id<>'00000000-0000-0000-0000-000000000000'
                AND head_id<>'00000000-0000-0000-0000-000000000000'
                AND first_version_id<>'00000000-0000-0000-0000-000000000000'
                AND actor_id<>'00000000-0000-0000-0000-000000000000'
                AND membership_id<>'00000000-0000-0000-0000-000000000000'
                AND (request_id IS NULL OR request_id<>'00000000-0000-0000-0000-000000000000') AND isfinite(occurred_at))
        );
        ALTER TABLE catalog.assembly_head ADD CONSTRAINT assembly_number_head_claim_fk
            FOREIGN KEY (tenant_id,number_claim_id,id,number,kind,actor_id)
            REFERENCES catalog.assembly_number_claim(tenant_id,id,head_id,number,kind,actor_id)
            DEFERRABLE INITIALLY DEFERRED;
        
        CREATE TABLE catalog.assembly_create_receipt (
            tenant_id uuid NOT NULL, actor_id uuid NOT NULL, membership_id uuid NOT NULL, request_id uuid NOT NULL,
            claim_id uuid NOT NULL, head_id uuid NOT NULL, first_version_id uuid NOT NULL, kind varchar(8) NOT NULL,
            digest bytea NOT NULL,
            CONSTRAINT assembly_number_receipt_pk PRIMARY KEY (tenant_id,actor_id,request_id),
            CONSTRAINT assembly_number_receipt_exact UNIQUE (tenant_id,claim_id,actor_id,membership_id,request_id,head_id,first_version_id,kind),
            CONSTRAINT assembly_number_receipt_claim_fk FOREIGN KEY (tenant_id,claim_id,actor_id,membership_id,request_id,head_id,first_version_id,kind)
                REFERENCES catalog.assembly_number_claim(tenant_id,id,actor_id,membership_id,request_id,head_id,first_version_id,kind),
            CONSTRAINT assembly_number_receipt_digest CHECK (octet_length(digest)=32)
        );
        ALTER TABLE catalog.assembly_number_claim ADD CONSTRAINT assembly_number_claim_receipt_fk
            FOREIGN KEY (tenant_id,id,actor_id,membership_id,request_id,head_id,first_version_id,kind)
            REFERENCES catalog.assembly_create_receipt(tenant_id,claim_id,actor_id,membership_id,request_id,head_id,first_version_id,kind)
            DEFERRABLE INITIALLY DEFERRED;
        
        -- Do not infer a new assignment for a historical root. Every post-migration
        -- root, including the legacy-shaped manual request, must have a new claim.
        CREATE FUNCTION catalog.require_assembly_number_claim() RETURNS trigger
        LANGUAGE plpgsql SECURITY INVOKER SET search_path = pg_catalog AS $function$
        BEGIN
            IF NEW.number_claim_id IS NULL THEN RAISE EXCEPTION 'assembly number claim required' USING ERRCODE='23514'; END IF;
            RETURN NEW;
        END
        $function$;
        CREATE TRIGGER assembly_number_head_claim BEFORE INSERT ON catalog.assembly_head
            FOR EACH ROW EXECUTE FUNCTION catalog.require_assembly_number_claim();
        
        -- Only the nested transition from an immutable claim/edition can change
        -- the floor. Even a direct runtime UPDATE with a fabricated scope is denied.
        -- The exact old/new fence, revision and value must match the source row.
        CREATE FUNCTION catalog.guard_assembly_number_floor() RETURNS trigger
        LANGUAGE plpgsql SECURITY INVOKER SET search_path = pg_catalog AS $function$
        DECLARE old_fence bigint := 0; old_floor bigint := 1; old_revision bigint; matches integer;
        BEGIN
            IF pg_trigger_depth()<>2 THEN RAISE EXCEPTION 'assembly floor requires nested ledger transition' USING ERRCODE='23514'; END IF;
            IF TG_OP='UPDATE' THEN
                IF NEW.tenant_id IS DISTINCT FROM OLD.tenant_id THEN RAISE EXCEPTION 'assembly tenant immutable' USING ERRCODE='23514'; END IF;
                old_fence:=OLD.fence_revision; old_floor:=OLD.next_value; old_revision:=OLD.settings_revision;
            END IF;
            IF NEW.fence_revision<>old_fence+1 OR NEW.next_value<old_floor THEN
                RAISE EXCEPTION 'assembly floor transition invalid' USING ERRCODE='23514';
            END IF;
            SELECT count(*)::integer INTO matches FROM (
                SELECT e.tenant_id FROM catalog.assembly_number_edition e
                WHERE e.tenant_id=NEW.tenant_id AND e.fence_revision=NEW.fence_revision
                  AND e.prior_fence=old_fence AND e.prior_floor=old_floor AND e.next_floor=NEW.next_value
                  AND e.previous_revision IS NOT DISTINCT FROM old_revision AND e.revision=NEW.settings_revision
                  AND e.actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid
                  AND e.membership_id=nullif(current_setting('craftos.membership_id',true),'')::uuid
                  AND current_setting('craftos.assembly_numbers',true)='config'
                UNION ALL
                SELECT c.tenant_id FROM catalog.assembly_number_claim c
                WHERE c.tenant_id=NEW.tenant_id AND c.fence_revision=NEW.fence_revision
                  AND c.prior_fence=old_fence AND c.prior_floor=old_floor AND c.next_floor=NEW.next_value
                  AND c.settings_revision IS NOT DISTINCT FROM old_revision
                  AND c.settings_revision IS NOT DISTINCT FROM NEW.settings_revision
                  AND c.actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid
                  AND c.membership_id=nullif(current_setting('craftos.membership_id',true),'')::uuid
                  AND current_setting('craftos.assembly_numbers',true)='allocate'
            ) AS source;
            IF matches<>1 THEN RAISE EXCEPTION 'assembly floor source missing' USING ERRCODE='23514'; END IF;
            RETURN NEW;
        END
        $function$;
        CREATE TRIGGER assembly_number_floor_guard BEFORE INSERT OR UPDATE ON catalog.assembly_number_floor
            FOR EACH ROW EXECUTE FUNCTION catalog.guard_assembly_number_floor();
        
        -- The final transition is a mandatory write fence, including manual numbers
        -- unrelated to the pattern. With RepeatableRead, a stale waiter may conflict
        -- instead of obtaining a new snapshot; it must never commit stale authority.
        CREATE FUNCTION catalog.advance_assembly_number_floor() RETURNS trigger
        LANGUAGE plpgsql SECURITY INVOKER SET search_path = pg_catalog AS $function$
        DECLARE prior_revision bigint; prior_fence bigint; prior_floor bigint;
            found_floor boolean; proposed_revision bigint; proposed_floor bigint;
            series_mode text; series_pattern text; series_digits integer; matched bigint;
        BEGIN
            SELECT f.settings_revision,f.fence_revision,f.next_value
                INTO prior_revision,prior_fence,prior_floor
                FROM catalog.assembly_number_floor f WHERE f.tenant_id=NEW.tenant_id FOR UPDATE;
            found_floor:=FOUND;
            IF NOT found_floor THEN prior_revision:=NULL; prior_fence:=0; prior_floor:=1; END IF;
            IF NEW.prior_fence<>prior_fence OR NEW.prior_floor<>prior_floor THEN
                RAISE EXCEPTION 'assembly number state changed' USING ERRCODE='40001';
            END IF;
            IF NEW.occurred_at > clock_timestamp() THEN RAISE EXCEPTION 'assembly future ledger timestamp' USING ERRCODE='23514'; END IF;
            proposed_revision:=prior_revision;
            proposed_floor:=prior_floor;
            IF TG_TABLE_NAME='assembly_number_edition' THEN
                IF NEW.previous_revision IS DISTINCT FROM prior_revision OR NEW.revision<>coalesce(prior_revision,0)+1 THEN
                    RAISE EXCEPTION 'assembly settings state changed' USING ERRCODE='40001';
                END IF;
                SELECT max(catalog.assembly_number_exact(NEW.pattern,NEW.digits,h.number)) INTO matched
                    FROM catalog.assembly_head h WHERE h.tenant_id=NEW.tenant_id;
                IF NEW.historical_maximum IS DISTINCT FROM matched THEN
                    RAISE EXCEPTION 'assembly number history changed' USING ERRCODE='40001';
                END IF;
                proposed_revision:=NEW.revision;
                proposed_floor:=greatest(prior_floor,coalesce(NEW.requested_first,prior_floor),coalesce(matched+1,1));
            ELSE
                IF NOT EXISTS (SELECT 1 FROM catalog.assembly_head h JOIN catalog.assembly_version v
                    ON v.tenant_id=h.tenant_id AND v.assembly_id=h.id
                    WHERE h.tenant_id=NEW.tenant_id AND h.id=NEW.head_id AND v.id=NEW.first_version_id
                        AND h.number_claim_id=NEW.id AND h.occurred_at<=NEW.occurred_at
                        AND v.occurred_at<=NEW.occurred_at) THEN
                    RAISE EXCEPTION 'assembly original creation evidence invalid' USING ERRCODE='23514';
                END IF;
                IF NEW.settings_revision IS DISTINCT FROM prior_revision THEN
                    RAISE EXCEPTION 'assembly settings state changed' USING ERRCODE='40001';
                END IF;
                IF prior_revision IS NULL THEN
                    IF NEW.origin<>'manual' THEN RAISE EXCEPTION 'assembly manual mode required' USING ERRCODE='23514'; END IF;
                ELSE
                    SELECT e.mode,e.pattern,e.digits INTO STRICT series_mode,series_pattern,series_digits
                        FROM catalog.assembly_number_edition e
                        WHERE e.tenant_id=NEW.tenant_id AND e.revision=prior_revision;
                    IF NEW.origin IS DISTINCT FROM series_mode THEN RAISE EXCEPTION 'assembly creation mode changed' USING ERRCODE='23514'; END IF;
                    IF series_mode='automatic' THEN
                        IF prior_floor>999999999999 OR NEW.sequence_value IS DISTINCT FROM prior_floor OR
                            catalog.assembly_number_format(series_pattern,series_digits,prior_floor) COLLATE "C" IS DISTINCT FROM NEW.number COLLATE "C" THEN
                            RAISE EXCEPTION 'assembly automatic assignment invalid' USING ERRCODE='23514';
                        END IF;
                        proposed_floor:=prior_floor+1;
                    ELSE
                        matched:=catalog.assembly_number_exact(series_pattern,series_digits,NEW.number);
                        proposed_floor:=greatest(prior_floor,coalesce(matched+1,1));
                    END IF;
                END IF;
            END IF;
            IF NEW.next_floor<>proposed_floor THEN RAISE EXCEPTION 'assembly next value invalid' USING ERRCODE='23514'; END IF;
            IF found_floor THEN
                UPDATE catalog.assembly_number_floor SET settings_revision=proposed_revision,
                    fence_revision=NEW.fence_revision,next_value=proposed_floor WHERE tenant_id=NEW.tenant_id;
                IF NOT FOUND THEN RAISE EXCEPTION 'assembly floor changed' USING ERRCODE='40001'; END IF;
            ELSE
                INSERT INTO catalog.assembly_number_floor (tenant_id,settings_revision,fence_revision,next_value)
                    VALUES (NEW.tenant_id,proposed_revision,NEW.fence_revision,proposed_floor);
            END IF;
            RETURN NEW;
        END
        $function$;
        CREATE TRIGGER assembly_number_edition_advance AFTER INSERT ON catalog.assembly_number_edition
            FOR EACH ROW EXECUTE FUNCTION catalog.advance_assembly_number_floor();
        CREATE TRIGGER assembly_number_claim_advance AFTER INSERT ON catalog.assembly_number_claim
            FOR EACH ROW EXECUTE FUNCTION catalog.advance_assembly_number_floor();
        ALTER TABLE catalog.assembly_number_edition ENABLE ROW LEVEL SECURITY;
        ALTER TABLE catalog.assembly_number_edition FORCE ROW LEVEL SECURITY;
        REVOKE ALL ON catalog.assembly_number_edition FROM PUBLIC, craftos_host_runtime;
        GRANT SELECT, INSERT ON catalog.assembly_number_edition TO craftos_host_runtime;
        CREATE POLICY assembly_number_scope ON catalog.assembly_number_edition AS RESTRICTIVE TO craftos_host_runtime
            USING (tenant_id = nullif(current_setting('craftos.tenant_id',true),'')::uuid
            AND nullif(current_setting('craftos.actor_id',true),'') IS NOT NULL
            AND nullif(current_setting('craftos.membership_id',true),'') IS NOT NULL AND (current_setting('craftos.operation',true)='catalog.read' OR current_setting('craftos.operation',true)='catalog.edit')
            AND ((current_setting('craftos.assembly_numbers',true)='read' AND current_setting('craftos.assembly_scope',true)='read')
              OR (current_setting('craftos.assembly_numbers',true)='config' AND current_setting('craftos.assembly_scope',true)='read'
                  AND current_setting('craftos.operation',true)='catalog.edit')
              OR (current_setting('craftos.assembly_numbers',true)='allocate'
                  AND (current_setting('craftos.assembly_scope',true)='compose' OR current_setting('craftos.assembly_scope',true)='measure')
                  AND current_setting('craftos.operation',true)='catalog.edit')));
        CREATE POLICY assembly_number_read ON catalog.assembly_number_edition FOR SELECT TO craftos_host_runtime USING (true);
        CREATE POLICY assembly_number_add ON catalog.assembly_number_edition FOR INSERT TO craftos_host_runtime WITH CHECK (current_setting('craftos.operation',true)='catalog.edit'
            AND current_setting('craftos.assembly_numbers',true)='config'
            AND current_setting('craftos.assembly_scope',true)='read' AND actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid
            AND membership_id=nullif(current_setting('craftos.membership_id',true),'')::uuid);
        
        ALTER TABLE catalog.assembly_number_floor ENABLE ROW LEVEL SECURITY;
        ALTER TABLE catalog.assembly_number_floor FORCE ROW LEVEL SECURITY;
        REVOKE ALL ON catalog.assembly_number_floor FROM PUBLIC, craftos_host_runtime;
        GRANT SELECT, INSERT ON catalog.assembly_number_floor TO craftos_host_runtime;
        CREATE POLICY assembly_number_scope ON catalog.assembly_number_floor AS RESTRICTIVE TO craftos_host_runtime
            USING (tenant_id = nullif(current_setting('craftos.tenant_id',true),'')::uuid
            AND nullif(current_setting('craftos.actor_id',true),'') IS NOT NULL
            AND nullif(current_setting('craftos.membership_id',true),'') IS NOT NULL AND (current_setting('craftos.operation',true)='catalog.read' OR current_setting('craftos.operation',true)='catalog.edit')
            AND ((current_setting('craftos.assembly_numbers',true)='read' AND current_setting('craftos.assembly_scope',true)='read')
              OR (current_setting('craftos.assembly_numbers',true)='config' AND current_setting('craftos.assembly_scope',true)='read'
                  AND current_setting('craftos.operation',true)='catalog.edit')
              OR (current_setting('craftos.assembly_numbers',true)='allocate'
                  AND (current_setting('craftos.assembly_scope',true)='compose' OR current_setting('craftos.assembly_scope',true)='measure')
                  AND current_setting('craftos.operation',true)='catalog.edit')));
        CREATE POLICY assembly_number_read ON catalog.assembly_number_floor FOR SELECT TO craftos_host_runtime USING (true);
        CREATE POLICY assembly_number_add ON catalog.assembly_number_floor FOR INSERT TO craftos_host_runtime WITH CHECK (((current_setting('craftos.operation',true)='catalog.edit'
            AND current_setting('craftos.assembly_numbers',true)='config'
            AND current_setting('craftos.assembly_scope',true)='read') OR (current_setting('craftos.operation',true)='catalog.edit'
            AND current_setting('craftos.assembly_numbers',true)='allocate'
            AND (current_setting('craftos.assembly_scope',true)='compose' OR current_setting('craftos.assembly_scope',true)='measure'))));
        
        ALTER TABLE catalog.assembly_number_claim ENABLE ROW LEVEL SECURITY;
        ALTER TABLE catalog.assembly_number_claim FORCE ROW LEVEL SECURITY;
        REVOKE ALL ON catalog.assembly_number_claim FROM PUBLIC, craftos_host_runtime;
        GRANT SELECT, INSERT ON catalog.assembly_number_claim TO craftos_host_runtime;
        CREATE POLICY assembly_number_scope ON catalog.assembly_number_claim AS RESTRICTIVE TO craftos_host_runtime
            USING (tenant_id = nullif(current_setting('craftos.tenant_id',true),'')::uuid
            AND nullif(current_setting('craftos.actor_id',true),'') IS NOT NULL
            AND nullif(current_setting('craftos.membership_id',true),'') IS NOT NULL AND current_setting('craftos.operation',true)='catalog.edit'
            AND current_setting('craftos.assembly_numbers',true)='allocate'
            AND (current_setting('craftos.assembly_scope',true)='compose' OR current_setting('craftos.assembly_scope',true)='measure') AND actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid
            AND membership_id=nullif(current_setting('craftos.membership_id',true),'')::uuid AND current_setting('craftos.assembly_scope',true)=CASE WHEN kind='service' THEN 'measure' ELSE 'compose' END);
        CREATE POLICY assembly_number_read ON catalog.assembly_number_claim FOR SELECT TO craftos_host_runtime USING (true);
        CREATE POLICY assembly_number_add ON catalog.assembly_number_claim FOR INSERT TO craftos_host_runtime WITH CHECK (true);
        
        ALTER TABLE catalog.assembly_create_receipt ENABLE ROW LEVEL SECURITY;
        ALTER TABLE catalog.assembly_create_receipt FORCE ROW LEVEL SECURITY;
        REVOKE ALL ON catalog.assembly_create_receipt FROM PUBLIC, craftos_host_runtime;
        GRANT SELECT, INSERT ON catalog.assembly_create_receipt TO craftos_host_runtime;
        CREATE POLICY assembly_number_scope ON catalog.assembly_create_receipt AS RESTRICTIVE TO craftos_host_runtime
            USING (tenant_id = nullif(current_setting('craftos.tenant_id',true),'')::uuid
            AND nullif(current_setting('craftos.actor_id',true),'') IS NOT NULL
            AND nullif(current_setting('craftos.membership_id',true),'') IS NOT NULL AND current_setting('craftos.operation',true)='catalog.edit'
            AND current_setting('craftos.assembly_numbers',true)='allocate'
            AND (current_setting('craftos.assembly_scope',true)='compose' OR current_setting('craftos.assembly_scope',true)='measure') AND actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid
            AND membership_id=nullif(current_setting('craftos.membership_id',true),'')::uuid AND current_setting('craftos.assembly_scope',true)=CASE WHEN kind='service' THEN 'measure' ELSE 'compose' END);
        CREATE POLICY assembly_number_read ON catalog.assembly_create_receipt FOR SELECT TO craftos_host_runtime USING (true);
        CREATE POLICY assembly_number_add ON catalog.assembly_create_receipt FOR INSERT TO craftos_host_runtime WITH CHECK (true);
        GRANT UPDATE (settings_revision,fence_revision,next_value) ON catalog.assembly_number_floor TO craftos_host_runtime;
        CREATE POLICY assembly_number_advance ON catalog.assembly_number_floor FOR UPDATE TO craftos_host_runtime
            USING ((current_setting('craftos.operation',true)='catalog.edit'
            AND current_setting('craftos.assembly_numbers',true)='config'
            AND current_setting('craftos.assembly_scope',true)='read') OR (current_setting('craftos.operation',true)='catalog.edit'
            AND current_setting('craftos.assembly_numbers',true)='allocate'
            AND (current_setting('craftos.assembly_scope',true)='compose' OR current_setting('craftos.assembly_scope',true)='measure'))) WITH CHECK ((current_setting('craftos.operation',true)='catalog.edit'
            AND current_setting('craftos.assembly_numbers',true)='config'
            AND current_setting('craftos.assembly_scope',true)='read') OR (current_setting('craftos.operation',true)='catalog.edit'
            AND current_setting('craftos.assembly_numbers',true)='allocate'
            AND (current_setting('craftos.assembly_scope',true)='compose' OR current_setting('craftos.assembly_scope',true)='measure')));
        
        
        REVOKE ALL ON FUNCTION catalog.assembly_number_pattern_ok(text,integer),
            catalog.assembly_number_format(text,integer,bigint),catalog.assembly_number_exact(text,integer,text),
            catalog.require_assembly_number_claim(),catalog.guard_assembly_number_floor(),
            catalog.advance_assembly_number_floor() FROM PUBLIC, craftos_host_runtime;
        GRANT EXECUTE ON FUNCTION catalog.assembly_number_pattern_ok(text,integer),
            catalog.assembly_number_format(text,integer,bigint),catalog.assembly_number_exact(text,integer,text)
            TO craftos_host_runtime;
        
        -- Canonical catalog-only metadata fingerprint. No product rows or private
        -- request digests are exposed by this diagnostic.
        CREATE FUNCTION catalog.assembly_number_ledger_digest() RETURNS text
        LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
        RETURN (
            SELECT encode(sha256(convert_to(coalesce(string_agg(k || '=' || v,E'\n' ORDER BY k COLLATE "C"),''),'UTF8')),'hex')
            FROM (
                SELECT 'policy/'||c.relname||'/'||p.polname AS k,
                    concat_ws('|',p.polcmd,p.polpermissive,
                        (SELECT string_agg(coalesce(r.rolname,'PUBLIC'),',' ORDER BY coalesce(r.rolname,'PUBLIC') COLLATE "C")
                         FROM unnest(p.polroles) AS roles(role_id) LEFT JOIN pg_roles r ON r.oid=roles.role_id),
                        coalesce(pg_get_expr(p.polqual,p.polrelid,false),'-'),
                        coalesce(pg_get_expr(p.polwithcheck,p.polrelid,false),'-')) AS v
                FROM pg_policy p JOIN pg_class c ON c.oid=p.polrelid
                WHERE c.relnamespace='catalog'::regnamespace
                  AND (c.relname='assembly_number_edition' OR c.relname='assembly_number_floor'
                       OR c.relname='assembly_number_claim' OR c.relname='assembly_create_receipt')
                UNION ALL
                SELECT 'constraint/'||c.relname||'/'||q.conname,
                    concat_ws('|',q.convalidated,q.condeferrable,q.condeferred,pg_get_constraintdef(q.oid,false))
                FROM pg_constraint q JOIN pg_class c ON c.oid=q.conrelid
                WHERE c.relnamespace='catalog'::regnamespace
                  AND (c.relname='assembly_number_edition' OR c.relname='assembly_number_floor'
                       OR c.relname='assembly_number_claim' OR c.relname='assembly_create_receipt'
                       OR ((c.relname='assembly_head' OR c.relname='assembly_version') AND q.conname LIKE 'assembly_number_%'))
                UNION ALL
                SELECT 'column/'||c.relname||'/'||a.attname,
                    concat_ws('|',a.attnotnull,format_type(a.atttypid,a.atttypmod),a.attidentity,a.attgenerated,
                        coalesce(pg_get_expr(d.adbin,d.adrelid,false),'-'),coalesce(coll.collname,'-'))
                FROM pg_attribute a JOIN pg_class c ON c.oid=a.attrelid
                LEFT JOIN pg_attrdef d ON d.adrelid=a.attrelid AND d.adnum=a.attnum
                LEFT JOIN pg_collation coll ON coll.oid=a.attcollation
                WHERE c.relnamespace='catalog'::regnamespace AND a.attnum>0 AND NOT a.attisdropped
                  AND (c.relname='assembly_number_edition' OR c.relname='assembly_number_floor'
                       OR c.relname='assembly_number_claim' OR c.relname='assembly_create_receipt'
                       OR (c.relname='assembly_head' AND a.attname='number_claim_id'))
                UNION ALL
                SELECT 'index/'||c.relname||'/'||i.relname,concat_ws('|',x.indisvalid,x.indisready,pg_get_indexdef(i.oid))
                FROM pg_index x JOIN pg_class c ON c.oid=x.indrelid JOIN pg_class i ON i.oid=x.indexrelid
                WHERE c.relnamespace='catalog'::regnamespace
                  AND (c.relname='assembly_number_edition' OR c.relname='assembly_number_floor'
                       OR c.relname='assembly_number_claim' OR c.relname='assembly_create_receipt'
                       OR ((c.relname='assembly_head' OR c.relname='assembly_version') AND i.relname LIKE 'assembly_number_%'))
                UNION ALL
                SELECT 'trigger/'||c.relname||'/'||t.tgname,concat_ws('|',t.tgenabled,pg_get_triggerdef(t.oid,false))
                FROM pg_trigger t JOIN pg_class c ON c.oid=t.tgrelid
                WHERE c.relnamespace='catalog'::regnamespace AND NOT t.tgisinternal
                  AND (c.relname='assembly_number_edition' OR c.relname='assembly_number_floor'
                       OR c.relname='assembly_number_claim' OR c.relname='assembly_create_receipt'
                       OR (c.relname='assembly_head' AND t.tgname LIKE 'assembly_number_%'))
                UNION ALL
                SELECT 'function/'||p.proname||'/'||pg_get_function_identity_arguments(p.oid),
                    concat_ws('|',r.rolname,p.provolatile,p.prosecdef,p.proisstrict,
                        array_to_string(p.proconfig,','),pg_get_functiondef(p.oid))
                FROM pg_proc p JOIN pg_roles r ON r.oid=p.proowner
                WHERE p.pronamespace='catalog'::regnamespace AND
                     (p.proname='assembly_number_pattern_ok' OR p.proname='assembly_number_format'
                      OR p.proname='assembly_number_exact' OR p.proname='require_assembly_number_claim'
                      OR p.proname='guard_assembly_number_floor' OR p.proname='advance_assembly_number_floor'
                      OR p.proname='assembly_number_ledger_digest')
            ) AS definitions
        );
        REVOKE ALL ON FUNCTION catalog.assembly_number_ledger_digest() FROM PUBLIC, craftos_host_runtime;
        GRANT EXECUTE ON FUNCTION catalog.assembly_number_ledger_digest() TO craftos_host_runtime;
        
        DO $guard$
        DECLARE expected text := catalog.assembly_number_ledger_digest();
        BEGIN
            EXECUTE format($definition$
            CREATE FUNCTION catalog.assembly_number_ledger_ok() RETURNS boolean
            LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog
            RETURN catalog.assembly_number_ledger_digest()=%L AND (
                SELECT count(*)=4 AND bool_and(c.relowner=to_regrole('craftos_catalog_owner')
                    AND c.relrowsecurity AND c.relforcerowsecurity
                    AND has_table_privilege('craftos_host_runtime',c.oid,'SELECT')
                    AND has_table_privilege('craftos_host_runtime',c.oid,'INSERT')
                    AND NOT has_table_privilege('craftos_host_runtime',c.oid,'UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                    AND NOT has_any_column_privilege('craftos_host_runtime',c.oid,
                        'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                    AND NOT EXISTS (SELECT 1 FROM aclexplode(coalesce(c.relacl,acldefault('r',c.relowner))) a WHERE a.grantee<>c.relowner AND a.grantee<>to_regrole('craftos_host_runtime'))
                    AND NOT EXISTS (SELECT 1 FROM pg_attribute a WHERE a.attrelid=c.oid AND a.attnum>0 AND NOT a.attisdropped
                        AND (has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'UPDATE')
                             IS DISTINCT FROM (c.relname='assembly_number_floor' AND
                                 (a.attname='settings_revision' OR a.attname='fence_revision' OR a.attname='next_value'))
                             OR EXISTS (SELECT 1 FROM aclexplode(a.attacl) pub WHERE pub.grantee<>c.relowner AND pub.grantee<>to_regrole('craftos_host_runtime')))))
                FROM pg_class c WHERE c.relnamespace='catalog'::regnamespace AND
                    (c.relname='assembly_number_edition' OR c.relname='assembly_number_floor'
                     OR c.relname='assembly_number_claim' OR c.relname='assembly_create_receipt')
            ) AND EXISTS (
                SELECT 1 FROM pg_attribute a WHERE a.attrelid='catalog.assembly_head'::regclass
                    AND a.attname='number_claim_id' AND a.atttypid='uuid'::regtype AND NOT a.attnotnull AND NOT a.attisdropped
            ) AND (
                SELECT count(*)=7 AND bool_and(p.proowner=to_regrole('craftos_catalog_owner') AND NOT p.prosecdef
                    AND NOT EXISTS (SELECT 1 FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a WHERE a.grantee<>p.proowner AND a.grantee<>to_regrole('craftos_host_runtime'))
                    AND (has_function_privilege('craftos_host_runtime',p.oid,'EXECUTE')
                        IS NOT DISTINCT FROM
                        (p.proname='assembly_number_pattern_ok' OR p.proname='assembly_number_format'
                         OR p.proname='assembly_number_exact' OR p.proname='assembly_number_ledger_digest')))
                FROM pg_proc p WHERE p.pronamespace='catalog'::regnamespace AND
                    (p.proname='assembly_number_pattern_ok' OR p.proname='assembly_number_format'
                     OR p.proname='assembly_number_exact' OR p.proname='require_assembly_number_claim'
                     OR p.proname='guard_assembly_number_floor' OR p.proname='advance_assembly_number_floor'
                     OR p.proname='assembly_number_ledger_digest')
            );
            $definition$,expected);
        END
        $guard$;
        REVOKE ALL ON FUNCTION catalog.assembly_number_ledger_ok() FROM PUBLIC, craftos_host_runtime;
        GRANT EXECUTE ON FUNCTION catalog.assembly_number_ledger_ok() TO craftos_host_runtime;
        DO $guard$
        BEGIN
            IF catalog.assembly_number_ledger_ok() IS DISTINCT FROM true THEN
                RAISE EXCEPTION 'assembly number ledger metadata invalid';
            END IF;
        END
        $guard$;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        -- Empty-only rollback. FORCE RLS also applies to the NOLOGIN owner;
        -- temporary owner SELECT is necessary to distinguish empty from invisible.
        LOCK TABLE catalog.assembly_head,catalog.assembly_version,catalog.assembly_number_edition,
            catalog.assembly_number_floor,catalog.assembly_number_claim,catalog.assembly_create_receipt IN ACCESS EXCLUSIVE MODE;
        CREATE POLICY assembly_number_empty_check ON catalog.assembly_head FOR SELECT TO craftos_catalog_owner USING (true);
        CREATE POLICY assembly_number_empty_check ON catalog.assembly_number_edition FOR SELECT TO craftos_catalog_owner USING (true);
        CREATE POLICY assembly_number_empty_check ON catalog.assembly_number_floor FOR SELECT TO craftos_catalog_owner USING (true);
        CREATE POLICY assembly_number_empty_check ON catalog.assembly_number_claim FOR SELECT TO craftos_catalog_owner USING (true);
        CREATE POLICY assembly_number_empty_check ON catalog.assembly_create_receipt FOR SELECT TO craftos_catalog_owner USING (true);
        DO $guard$
        BEGIN
            IF current_user<>'craftos_catalog_owner' OR
                EXISTS(SELECT 1 FROM catalog.assembly_head WHERE number_claim_id IS NOT NULL) OR
                EXISTS(SELECT 1 FROM catalog.assembly_number_edition) OR EXISTS(SELECT 1 FROM catalog.assembly_number_floor) OR
                EXISTS(SELECT 1 FROM catalog.assembly_number_claim) OR EXISTS(SELECT 1 FROM catalog.assembly_create_receipt) THEN
                RAISE EXCEPTION 'assembly number history is not empty; rollback refused';
            END IF;
        END
        $guard$;
        DROP POLICY assembly_number_empty_check ON catalog.assembly_head;
        DROP POLICY assembly_number_empty_check ON catalog.assembly_number_edition;
        DROP POLICY assembly_number_empty_check ON catalog.assembly_number_floor;
        DROP POLICY assembly_number_empty_check ON catalog.assembly_number_claim;
        DROP POLICY assembly_number_empty_check ON catalog.assembly_create_receipt;
        DROP FUNCTION catalog.assembly_number_ledger_ok();
        DROP FUNCTION catalog.assembly_number_ledger_digest();
        ALTER TABLE catalog.assembly_head DROP CONSTRAINT assembly_number_head_claim_fk;
        ALTER TABLE catalog.assembly_number_claim DROP CONSTRAINT assembly_number_claim_receipt_fk;
        DROP TRIGGER assembly_number_head_claim ON catalog.assembly_head;
        DROP TABLE catalog.assembly_create_receipt;
        DROP TABLE catalog.assembly_number_claim;
        DROP TABLE catalog.assembly_number_floor;
        DROP TABLE catalog.assembly_number_edition;
        ALTER TABLE catalog.assembly_version DROP CONSTRAINT assembly_number_version_pin;
        ALTER TABLE catalog.assembly_head DROP CONSTRAINT assembly_number_head_pin,
            DROP CONSTRAINT assembly_number_head_marker, DROP COLUMN number_claim_id;
        DROP FUNCTION catalog.require_assembly_number_claim();
        DROP FUNCTION catalog.guard_assembly_number_floor();
        DROP FUNCTION catalog.advance_assembly_number_floor();
        DROP FUNCTION catalog.assembly_number_exact(text,integer,text);
        DROP FUNCTION catalog.assembly_number_format(text,integer,bigint);
        DROP FUNCTION catalog.assembly_number_pattern_ok(text,integer);
        """);
}

\set ON_ERROR_STOP on
\set VERBOSITY sqlstate
-- Synthetic disposable schema, not a CraftOS product migration. Run only on a fresh isolated database.
BEGIN;
DO $qa$ BEGIN
  IF current_setting('server_version_num') <> '180007'
     OR current_database() <> 'qa_feedback_gate'
     OR EXISTS (SELECT FROM pg_namespace WHERE nspname='qa_feedback_gate')
     OR EXISTS (SELECT FROM pg_roles WHERE rolname IN ('qa_gate_owner','qa_gate_runtime'))
  THEN RAISE EXCEPTION 'fixture preconditions'; END IF;
END $qa$;
CREATE ROLE qa_gate_owner NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
CREATE ROLE qa_gate_runtime NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
CREATE SCHEMA qa_feedback_gate AUTHORIZATION qa_gate_owner;
SET ROLE qa_gate_owner;
CREATE TABLE qa_feedback_gate.canonical_release (
    tenant_id uuid NOT NULL, grant_id uuid NOT NULL, company_id uuid NOT NULL,
    customer_id uuid NOT NULL, order_id uuid NOT NULL, label text NOT NULL,
    revoked_at timestamptz, revoked_by uuid,
    active boolean GENERATED ALWAYS AS (revoked_at IS NULL) STORED NOT NULL,
    PRIMARY KEY (tenant_id, grant_id),
    UNIQUE (tenant_id, grant_id, company_id, customer_id, order_id, active),
    CHECK ((revoked_at IS NULL) = (revoked_by IS NULL))
);
CREATE TABLE qa_feedback_gate.release_gate (
    tenant_id uuid NOT NULL, grant_id uuid NOT NULL, company_id uuid NOT NULL,
    customer_id uuid NOT NULL, order_id uuid NOT NULL, active boolean NOT NULL,
    PRIMARY KEY (tenant_id, grant_id, company_id, customer_id, order_id),
    CONSTRAINT derived_gate FOREIGN KEY (tenant_id, grant_id, company_id, customer_id, order_id, active)
      REFERENCES qa_feedback_gate.canonical_release
        (tenant_id, grant_id, company_id, customer_id, order_id, active)
      ON UPDATE CASCADE ON DELETE RESTRICT
);
CREATE TABLE qa_feedback_gate.invitation_history (
    tenant_id uuid NOT NULL, grant_id uuid NOT NULL, company_id uuid NOT NULL,
    customer_id uuid NOT NULL, order_id uuid NOT NULL, invitation_id uuid NOT NULL,
    PRIMARY KEY (tenant_id, grant_id, invitation_id),
    CONSTRAINT stable_gate FOREIGN KEY (tenant_id, grant_id, company_id, customer_id, order_id)
      REFERENCES qa_feedback_gate.release_gate (tenant_id, grant_id, company_id, customer_id, order_id)
      ON UPDATE NO ACTION ON DELETE RESTRICT
);
INSERT INTO qa_feedback_gate.canonical_release
  (tenant_id,grant_id,company_id,customer_id,order_id,label) VALUES
  ('00000000-0000-0000-0000-000000000001','00000000-0000-0000-0000-000000000010','00000000-0000-0000-0000-000000000101','00000000-0000-0000-0000-000000000201','00000000-0000-0000-0000-000000000301','synthetic first'),
  ('00000000-0000-0000-0000-000000000001','00000000-0000-0000-0000-000000000011','00000000-0000-0000-0000-000000000101','00000000-0000-0000-0000-000000000201','00000000-0000-0000-0000-000000000301','synthetic no marker'),
  ('00000000-0000-0000-0000-000000000002','00000000-0000-0000-0000-000000000010','00000000-0000-0000-0000-000000000102','00000000-0000-0000-0000-000000000202','00000000-0000-0000-0000-000000000302','synthetic other tenant');
INSERT INTO qa_feedback_gate.release_gate SELECT tenant_id,grant_id,company_id,customer_id,order_id,active
  FROM qa_feedback_gate.canonical_release WHERE grant_id='00000000-0000-0000-0000-000000000010';
INSERT INTO qa_feedback_gate.invitation_history
  SELECT tenant_id,grant_id,company_id,customer_id,order_id,'00000000-0000-0000-0000-000000000401'
  FROM qa_feedback_gate.release_gate;
GRANT USAGE ON SCHEMA qa_feedback_gate TO qa_gate_runtime;
-- Existing-style canonical ACL: table SELECT/INSERT and only revoke-column UPDATE.
GRANT SELECT, INSERT, UPDATE (revoked_at, revoked_by)
    ON qa_feedback_gate.canonical_release TO qa_gate_runtime;
-- Capability reads exactly one derived boolean, not parent row or history.
GRANT SELECT (active) ON qa_feedback_gate.release_gate TO qa_gate_runtime;
ALTER TABLE qa_feedback_gate.canonical_release ENABLE ROW LEVEL SECURITY;
ALTER TABLE qa_feedback_gate.canonical_release FORCE ROW LEVEL SECURITY;
ALTER TABLE qa_feedback_gate.release_gate ENABLE ROW LEVEL SECURITY;
ALTER TABLE qa_feedback_gate.release_gate FORCE ROW LEVEL SECURITY;
ALTER TABLE qa_feedback_gate.invitation_history ENABLE ROW LEVEL SECURITY;
ALTER TABLE qa_feedback_gate.invitation_history FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_scope ON qa_feedback_gate.canonical_release AS RESTRICTIVE TO qa_gate_runtime
 USING (tenant_id=nullif(current_setting('qa.tenant',true),'')::uuid
   AND nullif(current_setting('qa.actor',true),'') IS NOT NULL
   AND current_setting('qa.mode',true)='manage'
   AND company_id=nullif(current_setting('qa.company',true),'')::uuid);
CREATE POLICY authorized_read ON qa_feedback_gate.canonical_release FOR SELECT TO qa_gate_runtime USING (true);
CREATE POLICY authorized_edit ON qa_feedback_gate.canonical_release FOR ALL TO qa_gate_runtime
 USING (current_setting('qa.mode',true)='manage');
CREATE POLICY revoke_case ON qa_feedback_gate.canonical_release AS RESTRICTIVE FOR UPDATE TO qa_gate_runtime
 USING (revoked_at IS NULL)
 WITH CHECK (revoked_at IS NOT NULL AND revoked_by=nullif(current_setting('qa.actor',true),'')::uuid);
CREATE POLICY exact_gate ON qa_feedback_gate.release_gate FOR SELECT TO qa_gate_runtime USING (
    current_setting('qa.mode',true)='capability'
    AND coalesce(current_setting('qa.actor',true),'')=''
    AND tenant_id=nullif(current_setting('qa.tenant',true),'')::uuid
    AND grant_id=nullif(current_setting('qa.grant',true),'')::uuid
    AND company_id=nullif(current_setting('qa.company',true),'')::uuid
    AND customer_id=nullif(current_setting('qa.customer',true),'')::uuid
    AND order_id=nullif(current_setting('qa.order',true),'')::uuid
);
RESET ROLE;
COMMIT;
\echo QA_SCHEMA_PASS

BEGIN;
SET LOCAL ROLE qa_gate_runtime;
SELECT set_config('qa.mode','capability',true),set_config('qa.actor','',true),
       set_config('qa.tenant','00000000-0000-0000-0000-000000000001',true),
       set_config('qa.grant','00000000-0000-0000-0000-000000000010',true),
       set_config('qa.company','00000000-0000-0000-0000-000000000101',true),
       set_config('qa.customer','00000000-0000-0000-0000-000000000201',true),
       set_config('qa.order','00000000-0000-0000-0000-000000000301',true);
DO $qa$ BEGIN
 IF (SELECT count(*) FROM qa_feedback_gate.release_gate)<>1
 OR (SELECT active FROM qa_feedback_gate.release_gate) IS DISTINCT FROM true
 OR (SELECT count(*) FROM qa_feedback_gate.canonical_release)<>0
 THEN RAISE EXCEPTION 'single true gate/no canonical data'; END IF;
 BEGIN
   PERFORM tenant_id FROM qa_feedback_gate.release_gate;
   RAISE EXCEPTION 'private scope columns readable';
 EXCEPTION WHEN insufficient_privilege THEN NULL; END;
 BEGIN
   PERFORM * FROM qa_feedback_gate.invitation_history;
   RAISE EXCEPTION 'history readable';
 EXCEPTION WHEN insufficient_privilege THEN NULL; END;
 BEGIN
   UPDATE qa_feedback_gate.release_gate SET active=false;
   RAISE EXCEPTION 'runtime may update gate';
 EXCEPTION WHEN insufficient_privilege THEN NULL; END;
 BEGIN
   INSERT INTO qa_feedback_gate.release_gate VALUES
   ('00000000-0000-0000-0000-000000000001','00000000-0000-0000-0000-000000000011','00000000-0000-0000-0000-000000000101','00000000-0000-0000-0000-000000000201','00000000-0000-0000-0000-000000000301',true);
   RAISE EXCEPTION 'runtime may insert gate';
 EXCEPTION WHEN insufficient_privilege THEN NULL; END;
 BEGIN
   DELETE FROM qa_feedback_gate.release_gate;
   RAISE EXCEPTION 'runtime may delete gate';
 EXCEPTION WHEN insufficient_privilege THEN NULL; END;
 PERFORM set_config('qa.grant','00000000-0000-0000-0000-000000000011',true);
 IF EXISTS(SELECT active FROM qa_feedback_gate.release_gate)
 THEN RAISE EXCEPTION 'missing gate visible'; END IF;
 PERFORM set_config('qa.grant','00000000-0000-0000-0000-000000000010',true);
 PERFORM set_config('qa.company','00000000-0000-0000-0000-000000000102',true);
 IF EXISTS(SELECT active FROM qa_feedback_gate.release_gate)
 THEN RAISE EXCEPTION 'wrong company visible'; END IF;
 PERFORM set_config('qa.company','00000000-0000-0000-0000-000000000101',true);
 PERFORM set_config('qa.tenant','00000000-0000-0000-0000-000000000002',true);
 IF EXISTS(SELECT active FROM qa_feedback_gate.release_gate)
 THEN RAISE EXCEPTION 'wrong tenant visible'; END IF;
 PERFORM set_config('qa.tenant','00000000-0000-0000-0000-000000000001',true);
 PERFORM set_config('qa.order','',true);
 IF EXISTS(SELECT active FROM qa_feedback_gate.release_gate)
 THEN RAISE EXCEPTION 'missing scope visible'; END IF;
END $qa$;
COMMIT;
\echo QA_CAPABILITY_PASS

BEGIN;
SET LOCAL ROLE qa_gate_runtime;
SELECT set_config('qa.mode','manage',true),set_config('qa.actor','00000000-0000-0000-0000-000000000501',true),
       set_config('qa.tenant','00000000-0000-0000-0000-000000000001',true),
       set_config('qa.company','00000000-0000-0000-0000-000000000101',true);
DO $qa$ DECLARE n bigint; BEGIN
 IF EXISTS(SELECT active FROM qa_feedback_gate.release_gate) THEN RAISE EXCEPTION 'manage gate visible'; END IF;
 UPDATE qa_feedback_gate.canonical_release SET revoked_at='2026-01-01T00:00:00Z',revoked_by='00000000-0000-0000-0000-000000000501' WHERE tenant_id='00000000-0000-0000-0000-000000000002' AND grant_id='00000000-0000-0000-0000-000000000010';
 GET DIAGNOSTICS n=ROW_COUNT;
 IF n<>0 THEN RAISE EXCEPTION 'wrong tenant revoke'; END IF;
 UPDATE qa_feedback_gate.canonical_release SET revoked_at='2026-01-01T00:00:00Z',revoked_by='00000000-0000-0000-0000-000000000501' WHERE grant_id='00000000-0000-0000-0000-000000000010';
 GET DIAGNOSTICS n=ROW_COUNT;
 IF n<>1 THEN RAISE EXCEPTION 'exact canonical revoke failed'; END IF;
 UPDATE qa_feedback_gate.canonical_release SET revoked_at='2026-01-01T00:00:00Z',revoked_by='00000000-0000-0000-0000-000000000501' WHERE grant_id='00000000-0000-0000-0000-000000000011';
 GET DIAGNOSTICS n=ROW_COUNT;
 IF n<>1 THEN RAISE EXCEPTION 'unrelated never-issued revoke changed behavior'; END IF;
 UPDATE qa_feedback_gate.canonical_release SET revoked_at=NULL,revoked_by=NULL WHERE grant_id='00000000-0000-0000-0000-000000000010';
 GET DIAGNOSTICS n=ROW_COUNT;
 IF n<>0 THEN RAISE EXCEPTION 'reset revoked row'; END IF;
 BEGIN
   UPDATE qa_feedback_gate.canonical_release SET label='changed';
   RAISE EXCEPTION 'unrelated canonical update';
 EXCEPTION WHEN insufficient_privilege THEN NULL; END;
 -- No direct gate read in manage mode even though this role can update parent.
 IF EXISTS(SELECT active FROM qa_feedback_gate.release_gate) THEN RAISE EXCEPTION 'manage gate visible after revoke'; END IF;
END $qa$;
COMMIT;
\echo QA_REVOKE_PASS

BEGIN;
SET LOCAL ROLE qa_gate_runtime;
SELECT set_config('qa.mode','capability',true),set_config('qa.actor','',true),
       set_config('qa.tenant','00000000-0000-0000-0000-000000000001',true),
       set_config('qa.grant','00000000-0000-0000-0000-000000000010',true),
       set_config('qa.company','00000000-0000-0000-0000-000000000101',true),
       set_config('qa.customer','00000000-0000-0000-0000-000000000201',true),
       set_config('qa.order','00000000-0000-0000-0000-000000000301',true);
DO $qa$ BEGIN
 IF (SELECT count(*) FROM qa_feedback_gate.release_gate)<>1
 OR (SELECT active FROM qa_feedback_gate.release_gate) IS DISTINCT FROM false
 OR (SELECT count(*) FROM qa_feedback_gate.canonical_release)<>0
 THEN RAISE EXCEPTION 'committed false gate/no canonical data'; END IF;
 BEGIN
   UPDATE qa_feedback_gate.release_gate SET active=true;
   RAISE EXCEPTION 'runtime can reactivate';
 EXCEPTION WHEN insufficient_privilege THEN NULL; END;
END $qa$;
COMMIT;
\echo QA_CASCADE_PASS

BEGIN;
SET LOCAL ROLE qa_gate_runtime;
SELECT set_config('qa.mode','manage',true),set_config('qa.actor','00000000-0000-0000-0000-000000000501',true),
       set_config('qa.tenant','00000000-0000-0000-0000-000000000002',true),
       set_config('qa.company','00000000-0000-0000-0000-000000000102',true);
DO $qa$ DECLARE n bigint; BEGIN
 UPDATE qa_feedback_gate.canonical_release SET revoked_at='2026-01-01T00:00:00Z',revoked_by='00000000-0000-0000-0000-000000000501' WHERE grant_id='00000000-0000-0000-0000-000000000010';
 GET DIAGNOSTICS n=ROW_COUNT;
 IF n<>1 THEN RAISE EXCEPTION 'rollback control canonical revoke'; END IF;
END $qa$;
SELECT set_config('qa.mode','capability',true),set_config('qa.actor','',true),
       set_config('qa.grant','00000000-0000-0000-0000-000000000010',true),
       set_config('qa.customer','00000000-0000-0000-0000-000000000202',true),
       set_config('qa.order','00000000-0000-0000-0000-000000000302',true);
DO $qa$ BEGIN
 IF (SELECT count(*) FROM qa_feedback_gate.release_gate)<>1
 OR (SELECT active FROM qa_feedback_gate.release_gate) IS DISTINCT FROM false
 THEN RAISE EXCEPTION 'same-transaction cascade invisible'; END IF;
END $qa$;
ROLLBACK;
-- Separate transaction/superuser observes the original exact pair still active.
DO $qa$ BEGIN
 IF (SELECT active FROM qa_feedback_gate.canonical_release WHERE tenant_id='00000000-0000-0000-0000-000000000002') IS DISTINCT FROM true
 OR (SELECT active FROM qa_feedback_gate.release_gate WHERE tenant_id='00000000-0000-0000-0000-000000000002') IS DISTINCT FROM true
 THEN RAISE EXCEPTION 'rollback did not restore both rows'; END IF;
END $qa$;
\echo QA_ATOMIC_PASS

DO $qa$ BEGIN
 IF (SELECT count(*) FROM qa_feedback_gate.invitation_history)<>2
 OR NOT EXISTS(SELECT FROM qa_feedback_gate.invitation_history WHERE tenant_id='00000000-0000-0000-0000-000000000001' AND grant_id='00000000-0000-0000-0000-000000000010' AND invitation_id='00000000-0000-0000-0000-000000000401')
 OR (SELECT active FROM qa_feedback_gate.release_gate WHERE tenant_id='00000000-0000-0000-0000-000000000002') IS DISTINCT FROM true
 OR (SELECT count(*) FROM qa_feedback_gate.release_gate)<>2
 THEN RAISE EXCEPTION 'history or unrelated grant changed'; END IF;
 BEGIN
   UPDATE qa_feedback_gate.release_gate SET active=true WHERE tenant_id='00000000-0000-0000-0000-000000000001';
   RAISE EXCEPTION 'mismatched gate accepted';
 EXCEPTION WHEN foreign_key_violation THEN NULL; END;
 BEGIN
   INSERT INTO qa_feedback_gate.release_gate VALUES
   ('00000000-0000-0000-0000-000000000001','00000000-0000-0000-0000-000000000011','00000000-0000-0000-0000-000000000102','00000000-0000-0000-0000-000000000201','00000000-0000-0000-0000-000000000301',true);
   RAISE EXCEPTION 'mismatched scope accepted';
 EXCEPTION WHEN foreign_key_violation THEN NULL; END;
 BEGIN
   INSERT INTO qa_feedback_gate.invitation_history VALUES
   ('00000000-0000-0000-0000-000000000001','00000000-0000-0000-0000-000000000011','00000000-0000-0000-0000-000000000101','00000000-0000-0000-0000-000000000201','00000000-0000-0000-0000-000000000301','00000000-0000-0000-0000-000000000402');
   RAISE EXCEPTION 'history without gate accepted';
 EXCEPTION WHEN foreign_key_violation THEN NULL; END;
END $qa$;
\echo QA_HISTORY_PASS

DO $qa$ DECLARE gate_oid oid:='qa_feedback_gate.release_gate'::regclass; hist_oid oid:='qa_feedback_gate.invitation_history'::regclass; rel_oid oid:='qa_feedback_gate.canonical_release'::regclass; fk_oid oid; BEGIN
 IF (SELECT count(*) FROM pg_class WHERE oid IN (gate_oid,hist_oid,rel_oid) AND relowner='qa_gate_owner'::regrole AND relrowsecurity AND relforcerowsecurity)<>3
 OR EXISTS(SELECT FROM pg_roles WHERE rolname IN ('qa_gate_owner','qa_gate_runtime') AND (rolcanlogin OR rolsuper OR rolbypassrls OR rolcreaterole OR rolcreatedb OR rolreplication))
 OR has_table_privilege('qa_gate_runtime',gate_oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
 OR NOT has_column_privilege('qa_gate_runtime',gate_oid,'active','SELECT')
 OR EXISTS(SELECT FROM pg_attribute WHERE attrelid=gate_oid AND attnum>0 AND NOT attisdropped AND attname<>'active'
           AND has_column_privilege('qa_gate_runtime',gate_oid,attnum,'SELECT,INSERT,UPDATE,REFERENCES'))
 OR has_any_column_privilege('qa_gate_runtime',gate_oid,'INSERT,UPDATE,REFERENCES,SELECT WITH GRANT OPTION')
 OR has_any_column_privilege('qa_gate_runtime',hist_oid,'SELECT,INSERT,UPDATE,REFERENCES')
 OR has_table_privilege('qa_gate_runtime',hist_oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
 OR NOT EXISTS(SELECT FROM pg_attribute a JOIN pg_attrdef d ON d.adrelid=a.attrelid AND d.adnum=a.attnum
              WHERE a.attrelid=rel_oid AND a.attname='active' AND a.attgenerated='s'
              AND a.attnotnull AND pg_get_expr(d.adbin,d.adrelid)='(revoked_at IS NULL)')
 THEN RAISE EXCEPTION 'owner, FORCE, ACL or generated expression drift'; END IF;
 SELECT oid INTO STRICT fk_oid FROM pg_constraint k WHERE conrelid=gate_oid AND conname='derived_gate'
   AND contype='f' AND confrelid=rel_oid AND convalidated AND conenforced
   AND confupdtype='c' AND confdeltype='r' AND confmatchtype='s' AND NOT condeferrable
   AND (SELECT array_agg(a.attname::text ORDER BY u.ord) FROM unnest(k.conkey) WITH ORDINALITY AS u(attnum,ord)
        JOIN pg_attribute a ON a.attrelid=k.conrelid AND a.attnum=u.attnum)=ARRAY['tenant_id','grant_id','company_id','customer_id','order_id','active']
   AND (SELECT array_agg(a.attname::text ORDER BY u.ord) FROM unnest(k.confkey) WITH ORDINALITY AS u(attnum,ord)
        JOIN pg_attribute a ON a.attrelid=k.confrelid AND a.attnum=u.attnum)=ARRAY['tenant_id','grant_id','company_id','customer_id','order_id','active'];
 IF (SELECT count(*) FROM pg_trigger WHERE tgconstraint=fk_oid AND tgisinternal AND tgenabled='O')<>4
 OR (SELECT count(*) FROM pg_trigger t JOIN pg_proc p ON p.oid=t.tgfoid
     WHERE t.tgconstraint=fk_oid AND t.tgrelid=rel_oid AND t.tgisinternal AND t.tgenabled='O'
       AND p.proname='RI_FKey_cascade_upd' AND p.pronamespace='pg_catalog'::regnamespace)<>1
 OR NOT EXISTS (SELECT FROM pg_constraint k WHERE conrelid=hist_oid AND conname='stable_gate'
   AND contype='f' AND confrelid=gate_oid AND convalidated AND conenforced
   AND confupdtype='a' AND confdeltype='r' AND confmatchtype='s' AND NOT condeferrable
   AND (SELECT array_agg(a.attname::text ORDER BY u.ord) FROM unnest(k.conkey) WITH ORDINALITY AS u(attnum,ord)
        JOIN pg_attribute a ON a.attrelid=k.conrelid AND a.attnum=u.attnum)=ARRAY['tenant_id','grant_id','company_id','customer_id','order_id']
   AND (SELECT array_agg(a.attname::text ORDER BY u.ord) FROM unnest(k.confkey) WITH ORDINALITY AS u(attnum,ord)
        JOIN pg_attribute a ON a.attrelid=k.confrelid AND a.attnum=u.attnum)=ARRAY['tenant_id','grant_id','company_id','customer_id','order_id'])
 THEN RAISE EXCEPTION 'FK or RI trigger shape drift'; END IF;
END $qa$;
\echo QA_CATALOG_PASS

-- Frozen inputs, reviewed PostgreSQL 18 schema at
-- f730d29e5eb1f4dfdea452fbd9701d5fdf29b8de. Never infer a baseline from the
-- database being upgraded. EF executes this batch and the DDL in ONE owner
-- transaction. LOCK TABLE fails if invoked outside a transaction.
SET LOCAL search_path = pg_catalog, pg_temp;
SET LOCAL DateStyle = 'ISO, MDY';
SET LOCAL IntervalStyle = 'postgres';
SET LOCAL TimeZone = 'UTC';
LOCK TABLE portal.__ef_migrations_history, portal.case_grant, portal.case_rating,
    portal.order_confirmation, portal.feedback_release_gate, portal.feedback_invitation,
    portal.feedback_terminal_claim, portal.feedback_receipt, portal.feedback_revocation
    IN ACCESS EXCLUSIVE MODE;

DO $predecessor$
BEGIN
    IF current_user <> 'craftos_portal_owner'
       OR 3 <> (
           SELECT count(*) FROM pg_catalog.pg_roles
           WHERE rolname IN ('craftos_host_runtime','craftos_portal_owner','craftos_host_migrator')
             AND NOT (rolsuper OR rolbypassrls OR rolcreaterole OR rolcreatedb OR rolreplication OR rolinherit)
             AND rolcanlogin=(rolname<>'craftos_portal_owner'))
       OR 1 <> (SELECT count(*) FROM pg_catalog.pg_auth_members
                WHERE roleid='craftos_portal_owner'::regrole AND member='craftos_host_migrator'::regrole
                  AND NOT inherit_option AND NOT admin_option AND set_option)
       OR EXISTS (
           SELECT FROM pg_catalog.pg_auth_members m
           JOIN pg_catalog.pg_roles r ON r.oid=m.member
           JOIN pg_catalog.pg_roles g ON g.oid=m.roleid
           WHERE r.rolname IN ('craftos_host_runtime','craftos_portal_owner')
              OR g.rolname IN ('craftos_host_runtime','craftos_host_migrator')
              OR (g.rolname='craftos_portal_owner' AND (r.rolname<>'craftos_host_migrator'
                  OR m.inherit_option OR m.admin_option OR NOT m.set_option))) THEN
        RAISE EXCEPTION 'Unexpected feedback access roles';
    END IF;

    -- Additional pin across ALL portal relations, ACLs, both existing SQL
    -- routines and every policy, including account authorization and order
    -- confirmation. Check definitions before calling either routine or
    -- reading table data. Order columns by logical position, map references
    -- to stable names and bind RI triggers without physical OIDs.
    IF (
WITH
    relations AS (
        SELECT * FROM pg_catalog.pg_class WHERE relnamespace='portal'::regnamespace
    ),
    cols AS (
        SELECT c.relname, a.*, row_number() OVER (PARTITION BY c.oid ORDER BY a.attnum) AS ordinal
        FROM relations c JOIN pg_catalog.pg_attribute a ON a.attrelid=c.oid
        WHERE c.relkind='r' AND a.attnum>0 AND NOT a.attisdropped
    ),
    funcs AS (
        SELECT * FROM pg_catalog.pg_proc WHERE pronamespace='portal'::regnamespace
    ),
    privileges(object_type, object_name, col, acl) AS (
        SELECT 'schema', n.nspname, '', coalesce(n.nspacl, acldefault('n', n.nspowner))
        FROM pg_catalog.pg_namespace n WHERE n.nspname='portal'
        UNION ALL
        SELECT 'table', c.relname, '', coalesce(c.relacl, acldefault('r', c.relowner))
        FROM relations c WHERE c.relkind='r'
        UNION ALL
        SELECT 'column', a.relname, a.attname, a.attacl FROM cols a
        UNION ALL
        SELECT 'routine', p.proname, '', coalesce(p.proacl, acldefault('f', p.proowner)) FROM funcs p
        UNION ALL
        SELECT 'default', d.defaclobjtype::text, nullif(d.defaclnamespace,0)::regnamespace::text, d.defaclacl
        FROM pg_catalog.pg_default_acl d WHERE d.defaclrole='craftos_portal_owner'::regrole
    ),
    items(part, definition) AS (
        SELECT 'schema', jsonb_build_array(n.nspname, n.nspowner::regrole::text)
        FROM pg_catalog.pg_namespace n WHERE n.nspname='portal'
        UNION ALL
        SELECT 'relations', jsonb_build_array(c.relname, c.relkind, c.relpersistence, c.relowner::regrole::text,
            c.relispartition, c.relrowsecurity, c.relforcerowsecurity, c.relhasrules, c.reloptions,
            EXISTS (SELECT FROM pg_catalog.pg_inherits h WHERE h.inhrelid=c.oid OR h.inhparent=c.oid))
        FROM relations c
        UNION ALL
        SELECT 'columns', jsonb_build_array(a.relname, a.ordinal, a.attname, format_type(a.atttypid,a.atttypmod),
            nullif(a.attcollation,0)::regcollation::text, a.attnotnull, a.attgenerated, a.attidentity,
            a.attinhcount, a.attislocal, a.atthasdef, pg_get_expr(d.adbin, d.adrelid))
        FROM cols a LEFT JOIN pg_catalog.pg_attrdef d ON d.adrelid=a.attrelid AND d.adnum=a.attnum
        UNION ALL
        SELECT 'indexes', jsonb_build_array(i.indrelid::regclass::text, i.indexrelid::regclass::text,
            i.indisvalid, i.indisready, i.indislive, i.indisunique, i.indisprimary, i.indnullsnotdistinct,
            i.indimmediate, i.indisexclusion, i.indnkeyatts, i.indnatts, pg_get_indexdef(i.indexrelid))
        FROM pg_catalog.pg_index i JOIN relations c ON c.oid=i.indrelid
        UNION ALL
        SELECT 'constraints', jsonb_build_array(k.conrelid::regclass::text, k.conname, k.contype,
            k.convalidated, k.conenforced, k.condeferrable, k.condeferred, k.conparentid=0,
            k.conislocal, k.coninhcount, k.connoinherit, k.confmatchtype, k.confupdtype, k.confdeltype,
            nullif(k.confrelid,0)::regclass::text, nullif(k.conindid,0)::regclass::text,
            ARRAY(SELECT a.attname FROM unnest(k.conkey) WITH ORDINALITY u(n,pos)
                JOIN pg_catalog.pg_attribute a ON a.attrelid=k.conrelid AND a.attnum=u.n ORDER BY u.pos),
            ARRAY(SELECT a.attname FROM unnest(k.confkey) WITH ORDINALITY u(n,pos)
                JOIN pg_catalog.pg_attribute a ON a.attrelid=k.confrelid AND a.attnum=u.n ORDER BY u.pos),
            pg_get_constraintdef(k.oid))
        FROM pg_catalog.pg_constraint k WHERE k.connamespace='portal'::regnamespace
            OR k.confrelid IN (SELECT oid FROM relations)
        UNION ALL
        SELECT 'triggers', jsonb_build_array(t.tgrelid::regclass::text, k.conrelid::regclass::text, k.conname,
            t.tgfoid::regprocedure::text, t.tgenabled, t.tgisinternal, t.tgparentid=0, t.tgtype, t.tgnargs,
            t.tgqual IS NULL, t.tgattr::text, t.tgdeferrable, t.tginitdeferred,
            nullif(t.tgconstrrelid,0)::regclass::text, nullif(t.tgconstrindid,0)::regclass::text)
        FROM pg_catalog.pg_trigger t LEFT JOIN pg_catalog.pg_constraint k ON k.oid=t.tgconstraint
        WHERE t.tgrelid IN (SELECT oid FROM relations) OR t.tgconstrrelid IN (SELECT oid FROM relations)
            OR k.connamespace='portal'::regnamespace
        UNION ALL
        SELECT 'policies', jsonb_build_array(c.relname, p.polname, p.polcmd, p.polpermissive,
            ARRAY(SELECT role_id::regrole::text FROM unnest(p.polroles) role_id ORDER BY role_id::regrole::text COLLATE "C"),
            pg_get_expr(p.polqual,p.polrelid), pg_get_expr(p.polwithcheck,p.polrelid))
        FROM pg_catalog.pg_policy p JOIN relations c ON c.oid=p.polrelid
        UNION ALL
        SELECT 'routines', jsonb_build_array(p.proname, p.proowner::regrole::text, p.prosecdef,
            p.provolatile, p.proconfig, pg_get_functiondef(p.oid))
        FROM funcs p
        UNION ALL
        SELECT 'privileges', jsonb_build_array(a.object_type, a.object_name, a.col,
            x.grantor::regrole::text, x.grantee::regrole::text, x.privilege_type, x.is_grantable)
        FROM privileges a CROSS JOIN LATERAL aclexplode(
            CASE WHEN cardinality(a.acl)>0 THEN a.acl ELSE NULL::aclitem[] END) x
    ),
    actual AS (
        SELECT part, count(*) AS entries,
            encode(sha256(convert_to(jsonb_agg(definition ORDER BY definition::text COLLATE "C")::text,'UTF8')),'hex') AS digest
        FROM items GROUP BY part
    ),
    expected(part,entries,digest) AS (VALUES
        ('columns',85,'44a641b2bbeb214add8addb0bbda2c14a3ae6a501087089d8be45e3e9bd8b749'),
        ('constraints',130,'97d1b7b267fabbd8215e63e0de1eab3ad573aa7cfb38c40050a28c61c40f4f5d'),
        ('indexes',30,'f767acb111ecb56c2a0dc7a95b2711c84687a56a4946b4fb255b1eb468dd54a6'),
        ('policies',13,'3aec627c367458766885fe4b808666e0d95f2b7b477a7fbaff56653fb4fdf1a0'),
        ('privileges',88,'ae7b5183b1ed811d0ba176f5d092e6b8ab2c2137ba7767a3968d60a7b14bd6d1'),
        ('relations',39,'562bd9ea461c39b64fe3c3b53a73400a18551b45b75d6363da7a58e892ee725f'),
        ('routines',2,'6c0fab8e7b96d8aee50aadc667ec0d46cea4c185df4c842cf043eab96bce1027'),
        ('schema',1,'4d41610fa9aa59b35c05b620c80bf9fcbd9594add898db8c110963bc10661dcf'),
        ('triggers',64,'bcd4d9a07d8ec435fefc39f007fbbb8adccc537e84518e564b15abe7411f4b7a')
    )
SELECT NOT EXISTS (
    SELECT FROM expected e FULL JOIN actual a ON a.part=e.part
    WHERE e.entries IS DISTINCT FROM a.entries OR e.digest IS DISTINCT FROM a.digest
)
    ) IS NOT TRUE THEN
        RAISE EXCEPTION 'Unexpected feedback access catalog';
    END IF;

    IF (SELECT array_agg("MigrationId"::text ORDER BY "MigrationId" COLLATE "C")
        FROM portal.__ef_migrations_history) IS DISTINCT FROM ARRAY[
            '20261217041948_ReleasedCases',
            '20261217144052_OrderPost',
            '20261225120000_FeedbackLinkHistory',
            '20261226001000_FeedbackDerivedReleaseGate',
            '20261226002000_FeedbackInvitationRevisions'
        ] THEN
        RAISE EXCEPTION 'Unexpected feedback access migrations';
    END IF;

    -- Exact inactive F2 predicate from tools/recovery/feedback_current.py
    -- (Git blob a3d0373fca8060a5c868de9df67a6a9201dc298f).
    -- FORCE RLS can hide rows from the owner. The subsequent physical
    -- CHECK(false) validations remain mandatory under these same locks.
    IF (
        WITH expected_columns(rel,col,typ,required,generated) AS (VALUES
            ('feedback_invitation','tenant_id','uuid',true,''),
            ('feedback_invitation','grant_id','uuid',true,''),
            ('feedback_invitation','invitation_id','uuid',true,''),
            ('feedback_invitation','company_id','uuid',true,''),
            ('feedback_invitation','customer_id','uuid',true,''),
            ('feedback_invitation','order_id','uuid',true,''),
            ('feedback_invitation','issued_by','uuid',true,''),
            ('feedback_invitation','issuer_membership_id','uuid',true,''),
            ('feedback_invitation','issued_at','timestamptz',true,''),
            ('feedback_invitation','expires_at','timestamptz',true,''),
            ('feedback_invitation','digest','bytea',true,''),
            ('feedback_receipt','tenant_id','uuid',true,''),
            ('feedback_receipt','grant_id','uuid',true,''),
            ('feedback_receipt','invitation_id','uuid',true,''),
            ('feedback_receipt','request_id','uuid',true,''),
            ('feedback_receipt','fingerprint','bytea',true,''),
            ('feedback_receipt','issued_at','timestamptz',true,''),
            ('feedback_receipt','expires_at','timestamptz',true,''),
            ('feedback_receipt','recorded_at','timestamptz',true,''),
            ('feedback_receipt','outcome','text',true,''),
            ('feedback_receipt','rating_origin','text',false,'s'),
            ('feedback_revocation','tenant_id','uuid',true,''),
            ('feedback_revocation','grant_id','uuid',true,''),
            ('feedback_revocation','invitation_id','uuid',true,''),
            ('feedback_revocation','issued_at','timestamptz',true,''),
            ('feedback_revocation','expires_at','timestamptz',true,''),
            ('feedback_revocation','revoked_by','uuid',true,''),
            ('feedback_revocation','revoker_membership_id','uuid',true,''),
            ('feedback_revocation','revoked_at','timestamptz',true,''),
            ('feedback_invitation','revision','int8',true,''),
            ('feedback_invitation','issue_request_id','uuid',true,''),
            ('feedback_invitation','predecessor_invitation_id','uuid',false,''),
            ('feedback_invitation','predecessor_revision','int8',false,'s'),
            ('feedback_invitation','predecessor_kind','text',false,'s'),
            ('feedback_revocation','request_id','uuid',true,''),
            ('feedback_revocation','claim_kind','text',true,''),
            ('feedback_revocation','claim_request_id','uuid',true,''),
            ('feedback_revocation','claim_at','timestamptz',true,''),
            ('feedback_release_gate','tenant_id','uuid',true,''),
            ('feedback_release_gate','grant_id','uuid',true,''),
            ('feedback_release_gate','company_id','uuid',true,''),
            ('feedback_release_gate','customer_id','uuid',true,''),
            ('feedback_release_gate','order_id','uuid',true,''),
            ('feedback_release_gate','active','bool',true,''),
            ('feedback_terminal_claim','tenant_id','uuid',true,''),
            ('feedback_terminal_claim','grant_id','uuid',true,''),
            ('feedback_terminal_claim','invitation_id','uuid',true,''),
            ('feedback_terminal_claim','request_id','uuid',true,''),
            ('feedback_terminal_claim','revision','int8',true,''),
            ('feedback_terminal_claim','issued_at','timestamptz',true,''),
            ('feedback_terminal_claim','expires_at','timestamptz',true,''),
            ('feedback_terminal_claim','terminal_at','timestamptz',true,''),
            ('feedback_terminal_claim','kind','text',true,''),
            ('feedback_terminal_claim','successor_invitation_id','uuid',false,''),
            ('feedback_terminal_claim','successor_revision','int8',false,'s'),
            ('feedback_terminal_claim','receipt_invitation_id','uuid',false,'s'),
            ('feedback_terminal_claim','revocation_invitation_id','uuid',false,'s')),
        private_tables AS (SELECT * FROM pg_catalog.pg_class c WHERE c.relnamespace='portal'::regnamespace
            AND c.relname IN ('feedback_release_gate','feedback_invitation','feedback_receipt',
                              'feedback_revocation','feedback_terminal_claim')),
        actual_columns AS (SELECT c.relname::text rel,a.attname::text col,a.atttypid typ,a.attnotnull required,
             a.attgenerated::text generated FROM private_tables c JOIN pg_catalog.pg_attribute a ON a.attrelid=c.oid
             WHERE a.attnum>0 AND NOT a.attisdropped),
        expected_fks(rel,name,target,cols,target_cols,deferred,updtype) AS (VALUES
            ('feedback_invitation','fk_feedback_invitation_release','case_grant',ARRAY['tenant_id','grant_id','company_id','customer_id','order_id'],ARRAY['tenant_id','id','company_id','customer_id','order_id'],false,'a'),
            ('feedback_receipt','fk_feedback_receipt_invitation','feedback_invitation',ARRAY['tenant_id','grant_id','invitation_id','issued_at','expires_at'],ARRAY['tenant_id','grant_id','invitation_id','issued_at','expires_at'],false,'a'),
            ('feedback_revocation','fk_feedback_revocation_invitation','feedback_invitation',ARRAY['tenant_id','grant_id','invitation_id','issued_at','expires_at'],ARRAY['tenant_id','grant_id','invitation_id','issued_at','expires_at'],false,'a'),
            ('feedback_receipt','fk_feedback_receipt_rating','case_rating',ARRAY['tenant_id','grant_id','rating_origin','recorded_at'],ARRAY['tenant_id','grant_id','feedback_origin','submitted_at'],true,'a'),
            ('feedback_invitation','fk_feedback_invitation_gate','feedback_release_gate',ARRAY['tenant_id','grant_id','company_id','customer_id','order_id'],ARRAY['tenant_id','grant_id','company_id','customer_id','order_id'],false,'a'),
            ('feedback_release_gate','fk_feedback_gate_release','case_grant',ARRAY['tenant_id','grant_id','company_id','customer_id','order_id','active'],ARRAY['tenant_id','id','company_id','customer_id','order_id','feedback_release_active'],false,'c'),
            ('feedback_invitation','fk_feedback_invitation_predecessor','feedback_invitation',ARRAY['tenant_id','grant_id','predecessor_invitation_id','predecessor_revision'],ARRAY['tenant_id','grant_id','invitation_id','revision'],false,'a'),
            ('feedback_terminal_claim','fk_feedback_terminal_invitation','feedback_invitation',ARRAY['tenant_id','grant_id','invitation_id','revision','issued_at','expires_at'],ARRAY['tenant_id','grant_id','invitation_id','revision','issued_at','expires_at'],false,'a'),
            ('feedback_terminal_claim','fk_feedback_terminal_successor','feedback_invitation',ARRAY['tenant_id','grant_id','successor_invitation_id','successor_revision','invitation_id','revision','request_id','terminal_at'],ARRAY['tenant_id','grant_id','invitation_id','revision','predecessor_invitation_id','predecessor_revision','issue_request_id','issued_at'],true,'a'),
            ('feedback_invitation','fk_feedback_invitation_replacement','feedback_terminal_claim',ARRAY['tenant_id','grant_id','predecessor_invitation_id','predecessor_revision','predecessor_kind','invitation_id','revision','issue_request_id','issued_at'],ARRAY['tenant_id','grant_id','invitation_id','revision','kind','successor_invitation_id','successor_revision','request_id','terminal_at'],true,'a'),
            ('feedback_receipt','fk_feedback_receipt_terminal','feedback_terminal_claim',ARRAY['tenant_id','grant_id','invitation_id','outcome','request_id','recorded_at'],ARRAY['tenant_id','grant_id','invitation_id','kind','request_id','terminal_at'],true,'a'),
            ('feedback_terminal_claim','fk_feedback_terminal_receipt','feedback_receipt',ARRAY['tenant_id','grant_id','receipt_invitation_id','kind','request_id','terminal_at'],ARRAY['tenant_id','grant_id','invitation_id','outcome','request_id','recorded_at'],true,'a'),
            ('feedback_revocation','fk_feedback_revocation_terminal','feedback_terminal_claim',ARRAY['tenant_id','grant_id','invitation_id','claim_kind','claim_request_id','claim_at'],ARRAY['tenant_id','grant_id','invitation_id','kind','request_id','terminal_at'],true,'a'),
            ('feedback_terminal_claim','fk_feedback_terminal_revocation','feedback_revocation',ARRAY['tenant_id','grant_id','revocation_invitation_id','kind','request_id','terminal_at'],ARRAY['tenant_id','grant_id','invitation_id','claim_kind','claim_request_id','claim_at'],true,'a')),
        keys AS (SELECT k.*,c.relname::text rel,r.relname::text target,
             ARRAY(SELECT a.attname::text FROM unnest(k.conkey) WITH ORDINALITY AS u(n,o)
                   JOIN pg_catalog.pg_attribute a ON a.attrelid=k.conrelid AND a.attnum=u.n ORDER BY u.o) cols,
             ARRAY(SELECT a.attname::text FROM unnest(k.confkey) WITH ORDINALITY AS u(n,o)
                   JOIN pg_catalog.pg_attribute a ON a.attrelid=k.confrelid AND a.attnum=u.n ORDER BY u.o) target_cols
             FROM pg_catalog.pg_constraint k JOIN pg_catalog.pg_class c ON c.oid=k.conrelid
             LEFT JOIN pg_catalog.pg_class r ON r.oid=k.confrelid
             WHERE c.relnamespace='portal'::regnamespace),
        expected_ri(function_name,event,referenced,can_defer) AS (VALUES
            ('RI_FKey_check_ins',5,false,true),('RI_FKey_check_upd',17,false,true),
            ('RI_FKey_restrict_del',9,true,false),('referenced_update',17,true,true)),
        private_fks AS (SELECT k.* FROM keys k JOIN expected_fks e
            ON k.rel=e.rel AND k.conname=e.name AND k.contype='f'),
        expected_unique(rel,name,cols,kind) AS (VALUES
            ('case_grant','ak_feedback_release_scope',ARRAY['tenant_id','id','company_id','customer_id','order_id'],'u'),
            ('case_rating','ak_rating_feedback_origin',ARRAY['tenant_id','grant_id','feedback_origin','submitted_at'],'u'),
            ('feedback_invitation','feedback_invitation_pkey',ARRAY['tenant_id','grant_id','invitation_id'],'p'),
            ('feedback_invitation','uq_feedback_invitation_digest',ARRAY['digest'],'u'),
            ('feedback_invitation','ak_feedback_invitation_period',ARRAY['tenant_id','grant_id','invitation_id','issued_at','expires_at'],'u'),
            ('feedback_receipt','feedback_receipt_pkey',ARRAY['tenant_id','grant_id','invitation_id'],'p'),
            ('feedback_receipt','ak_feedback_receipt_origin',ARRAY['tenant_id','grant_id','rating_origin','recorded_at'],'u'),
            ('feedback_revocation','feedback_revocation_pkey',ARRAY['tenant_id','grant_id','invitation_id'],'p'),
            ('case_grant','ak_feedback_release_active_scope',ARRAY['tenant_id','id','company_id','customer_id','order_id','feedback_release_active'],'u'),
            ('feedback_release_gate','feedback_release_gate_pkey',ARRAY['tenant_id','grant_id','company_id','customer_id','order_id'],'p'),
            ('feedback_invitation','uq_feedback_invitation_revision',ARRAY['tenant_id','grant_id','revision'],'u'),
            ('feedback_invitation','uq_feedback_invitation_predecessor',ARRAY['tenant_id','grant_id','predecessor_invitation_id'],'u'),
            ('feedback_invitation','uq_feedback_invitation_issue_request',ARRAY['tenant_id','grant_id','issue_request_id'],'u'),
            ('feedback_invitation','ak_feedback_invitation_revision',ARRAY['tenant_id','grant_id','invitation_id','revision'],'u'),
            ('feedback_invitation','ak_feedback_invitation_revision_period',ARRAY['tenant_id','grant_id','invitation_id','revision','issued_at','expires_at'],'u'),
            ('feedback_invitation','ak_feedback_invitation_successor',ARRAY['tenant_id','grant_id','invitation_id','revision','predecessor_invitation_id','predecessor_revision','issue_request_id','issued_at'],'u'),
            ('feedback_receipt','ak_feedback_receipt_decision',ARRAY['tenant_id','grant_id','invitation_id','outcome','request_id','recorded_at'],'u'),
            ('feedback_revocation','uq_feedback_revocation_request',ARRAY['tenant_id','grant_id','request_id'],'u'),
            ('feedback_revocation','ak_feedback_revocation_decision',ARRAY['tenant_id','grant_id','invitation_id','claim_kind','claim_request_id','claim_at'],'u'),
            ('feedback_terminal_claim','feedback_terminal_claim_pkey',ARRAY['tenant_id','grant_id','invitation_id'],'p'),
            ('feedback_terminal_claim','uq_feedback_terminal_request',ARRAY['tenant_id','grant_id','request_id'],'u'),
            ('feedback_terminal_claim','ak_feedback_terminal_decision',ARRAY['tenant_id','grant_id','invitation_id','kind','request_id','terminal_at'],'u'),
            ('feedback_terminal_claim','ak_feedback_terminal_replacement',ARRAY['tenant_id','grant_id','invitation_id','revision','kind','successor_invitation_id','successor_revision','request_id','terminal_at'],'u'),
            ('case_grant','pk_case_grant',ARRAY['tenant_id','id'],'p'),
            ('case_rating','pk_case_rating',ARRAY['tenant_id','grant_id'],'p')),
        expected_checks(rel,name,cols) AS (VALUES
            ('feedback_invitation','ck_feedback_invitation_ids',ARRAY['tenant_id','grant_id','invitation_id','company_id','customer_id','order_id','issued_by','issuer_membership_id']),
            ('feedback_invitation','ck_feedback_invitation_digest',ARRAY['digest']),
            ('feedback_invitation','ck_feedback_invitation_validity',ARRAY['issued_at','expires_at']),
            ('feedback_receipt','ck_feedback_receipt_payload',ARRAY['request_id','fingerprint','recorded_at','issued_at','expires_at','outcome']),
            ('feedback_revocation','ck_feedback_revocation_payload',ARRAY['revoked_by','revoker_membership_id','revoked_at','issued_at']),
            ('feedback_invitation','ck_feedback_invitation_revision',ARRAY['revision','issue_request_id','predecessor_invitation_id','invitation_id']),
            ('feedback_terminal_claim','ck_feedback_terminal_payload',ARRAY['revision','request_id','terminal_at','issued_at','kind','expires_at','successor_invitation_id','invitation_id']),
            ('feedback_revocation','ck_feedback_revocation_terminal',ARRAY['request_id','claim_request_id','claim_at','revoked_at','claim_kind'])),
        expected_generated(rel,col,expression) AS (VALUES
            ('feedback_receipt','rating_origin','CASE WHEN (outcome = ''stars''::text) THEN ''feedback-link''::text ELSE NULL::text END'),
            ('feedback_invitation','predecessor_revision','CASE WHEN (predecessor_invitation_id IS NOT NULL) THEN (revision - 1) ELSE NULL::bigint END'),
            ('feedback_invitation','predecessor_kind','CASE WHEN (predecessor_invitation_id IS NOT NULL) THEN ''superseded''::text ELSE NULL::text END'),
            ('feedback_terminal_claim','successor_revision','CASE WHEN (kind = ''superseded''::text) THEN (revision + 1) ELSE NULL::bigint END'),
            ('feedback_terminal_claim','receipt_invitation_id','CASE WHEN (kind = ANY (ARRAY[''stars''::text, ''skip''::text])) THEN invitation_id ELSE NULL::uuid END'),
            ('feedback_terminal_claim','revocation_invitation_id','CASE WHEN (kind = ''revoked''::text) THEN invitation_id ELSE NULL::uuid END'))
        SELECT (SELECT count(*) FROM private_tables c WHERE c.relkind='r' AND c.relpersistence='p'
          AND NOT c.relispartition AND NOT c.relhasrules
          AND c.relowner='craftos_portal_owner'::regrole AND c.relrowsecurity AND c.relforcerowsecurity
          AND NOT EXISTS (SELECT FROM pg_catalog.pg_inherits h WHERE h.inhrelid=c.oid OR h.inhparent=c.oid)
          AND NOT pg_catalog.has_any_column_privilege('craftos_host_runtime',c.oid,'SELECT,INSERT,UPDATE,REFERENCES')
          AND NOT pg_catalog.has_table_privilege('craftos_host_runtime',c.oid,'DELETE,TRUNCATE,TRIGGER,MAINTAIN')
          AND NOT EXISTS (SELECT FROM pg_catalog.pg_policy p WHERE p.polrelid=c.oid)
          AND NOT EXISTS (SELECT FROM pg_catalog.aclexplode(
            CASE WHEN cardinality(c.relacl)>0 THEN c.relacl ELSE NULL::aclitem[] END) a
            WHERE a.grantee<>c.relowner OR a.grantor<>c.relowner)
          AND NOT EXISTS (SELECT FROM pg_catalog.pg_attribute a
            CROSS JOIN LATERAL pg_catalog.aclexplode(
              CASE WHEN cardinality(a.attacl)>0 THEN a.attacl ELSE NULL::aclitem[] END) x
            WHERE a.attrelid=c.oid AND a.attnum>0 AND NOT a.attisdropped
              AND (x.grantee<>c.relowner OR x.grantor<>c.relowner)))=5
          AND (SELECT count(*) FROM actual_columns)=(SELECT count(*) FROM expected_columns)
          AND NOT EXISTS (SELECT FROM expected_columns e WHERE NOT EXISTS(
              SELECT FROM actual_columns a WHERE a.rel=e.rel AND a.col=e.col AND a.typ=e.typ::regtype
                 AND a.required=e.required AND a.generated=e.generated))
          AND (SELECT count(*) FROM keys k JOIN private_tables p ON p.oid=k.conrelid WHERE k.contype='c')
              =(SELECT count(*) FROM expected_checks)
          AND NOT EXISTS (SELECT FROM expected_checks e WHERE NOT EXISTS(SELECT FROM keys k
              WHERE k.rel=e.rel AND k.conname=e.name AND k.contype='c'
                AND k.convalidated AND k.conenforced AND k.conparentid=0
                AND k.cols @> e.cols AND k.cols <@ e.cols))
          AND NOT EXISTS (SELECT FROM private_tables c JOIN pg_catalog.pg_attribute a ON a.attrelid=c.oid
              WHERE a.attnum>0 AND NOT a.attisdropped AND (a.attidentity<>'' OR
                (a.atthasdef <> (a.attgenerated='s')) OR a.atttypmod<>-1))
          AND NOT EXISTS (SELECT FROM keys k JOIN private_tables p ON p.oid=k.conrelid
              WHERE k.contype='c' AND pg_catalog.pg_get_expr(k.conbin,k.conrelid) IS DISTINCT FROM
              CASE k.conname
                WHEN 'ck_feedback_invitation_ids' THEN '((invitation_id <> ''00000000-0000-0000-0000-000000000000''::uuid) AND (issued_by <> ''00000000-0000-0000-0000-000000000000''::uuid) AND (issuer_membership_id <> ''00000000-0000-0000-0000-000000000000''::uuid) AND (tenant_id <> ''00000000-0000-0000-0000-000000000000''::uuid) AND (grant_id <> ''00000000-0000-0000-0000-000000000000''::uuid) AND (company_id <> ''00000000-0000-0000-0000-000000000000''::uuid) AND (customer_id <> ''00000000-0000-0000-0000-000000000000''::uuid) AND (order_id <> ''00000000-0000-0000-0000-000000000000''::uuid))'
                WHEN 'ck_feedback_invitation_digest' THEN '(octet_length(digest) = 32)'
                WHEN 'ck_feedback_invitation_validity' THEN '(isfinite(issued_at) AND isfinite(expires_at) AND (expires_at = (issued_at + ''168:00:00''::interval)))'
                WHEN 'ck_feedback_receipt_payload' THEN '((request_id <> ''00000000-0000-0000-0000-000000000000''::uuid) AND (octet_length(fingerprint) = 32) AND isfinite(recorded_at) AND (recorded_at >= issued_at) AND (recorded_at < expires_at) AND (outcome = ANY (ARRAY[''stars''::text, ''skip''::text])))'
                WHEN 'ck_feedback_revocation_payload' THEN '((revoked_by <> ''00000000-0000-0000-0000-000000000000''::uuid) AND (revoker_membership_id <> ''00000000-0000-0000-0000-000000000000''::uuid) AND isfinite(revoked_at) AND (revoked_at >= issued_at))'
                WHEN 'ck_feedback_invitation_revision' THEN '((revision > 0) AND (issue_request_id <> ''00000000-0000-0000-0000-000000000000''::uuid) AND (((revision = 1) AND (predecessor_invitation_id IS NULL)) OR ((revision > 1) AND (predecessor_invitation_id IS NOT NULL) AND (predecessor_invitation_id <> invitation_id) AND (predecessor_invitation_id <> ''00000000-0000-0000-0000-000000000000''::uuid))))'
                WHEN 'ck_feedback_terminal_payload' THEN '((revision > 0) AND (request_id <> ''00000000-0000-0000-0000-000000000000''::uuid) AND isfinite(terminal_at) AND (terminal_at >= issued_at) AND (kind = ANY (ARRAY[''superseded''::text, ''stars''::text, ''skip''::text, ''revoked''::text])) AND ((kind <> ALL (ARRAY[''stars''::text, ''skip''::text])) OR (terminal_at < expires_at)) AND (((kind = ''superseded''::text) AND (successor_invitation_id IS NOT NULL) AND (successor_invitation_id <> invitation_id) AND (successor_invitation_id <> ''00000000-0000-0000-0000-000000000000''::uuid)) OR ((kind <> ''superseded''::text) AND (successor_invitation_id IS NULL))))'
                WHEN 'ck_feedback_revocation_terminal' THEN '((request_id <> ''00000000-0000-0000-0000-000000000000''::uuid) AND (claim_request_id <> ''00000000-0000-0000-0000-000000000000''::uuid) AND isfinite(claim_at) AND (revoked_at >= claim_at) AND (((claim_kind = ''revoked''::text) AND (request_id = claim_request_id) AND (revoked_at = claim_at)) OR ((claim_kind = ANY (ARRAY[''stars''::text, ''skip''::text])) AND (request_id <> claim_request_id))))'
              END)
          AND NOT EXISTS (SELECT FROM expected_generated e WHERE NOT EXISTS(
              SELECT FROM private_tables c JOIN pg_catalog.pg_attribute a ON a.attrelid=c.oid
                 JOIN pg_catalog.pg_attrdef d ON d.adrelid=a.attrelid AND d.adnum=a.attnum
              WHERE c.relname=e.rel AND a.attname=e.col AND a.attgenerated='s'
                AND btrim(regexp_replace(pg_catalog.pg_get_expr(d.adbin,d.adrelid),'[[:space:]]+',' ','g'))=e.expression))
          AND (SELECT count(*) FROM keys k JOIN private_tables p ON p.oid=k.conrelid WHERE k.contype='f')
              =(SELECT count(*) FROM expected_fks)
          AND NOT EXISTS (SELECT FROM expected_fks e WHERE NOT EXISTS(
              SELECT FROM keys k WHERE k.rel=e.rel AND k.conname=e.name AND k.target=e.target
               AND k.contype='f' AND k.convalidated AND k.conenforced AND k.conparentid=0
               AND k.confrelid=to_regclass('portal.'||e.target)
               AND k.cols=e.cols AND k.target_cols=e.target_cols AND k.confdeltype='r'
               AND k.confupdtype::text=e.updtype AND k.confmatchtype='s'
               AND k.condeferrable=e.deferred AND k.condeferred=e.deferred))
          AND NOT EXISTS (SELECT FROM private_fks k WHERE
            (SELECT count(*) FROM pg_catalog.pg_trigger t WHERE t.tgconstraint=k.oid)<>4
            OR EXISTS (SELECT FROM expected_ri e WHERE NOT EXISTS(
              SELECT FROM pg_catalog.pg_trigger t JOIN pg_catalog.pg_proc f ON f.oid=t.tgfoid
              WHERE t.tgconstraint=k.oid AND t.tgisinternal AND t.tgenabled='O'
                AND t.tgparentid=0 AND t.tgtype=e.event AND t.tgnargs=0
                AND t.tgqual IS NULL AND cardinality(t.tgattr::smallint[])=0
                AND f.pronamespace='pg_catalog'::regnamespace
                AND f.proname=CASE WHEN e.function_name='referenced_update'
                    THEN CASE WHEN k.confupdtype='c' THEN 'RI_FKey_cascade_upd' ELSE 'RI_FKey_noaction_upd' END
                    ELSE e.function_name END
                AND t.tgrelid=CASE WHEN e.referenced THEN k.confrelid ELSE k.conrelid END
                AND t.tgconstrrelid=CASE WHEN e.referenced THEN k.conrelid ELSE k.confrelid END
                AND t.tgdeferrable=(e.can_defer AND k.condeferrable)
                AND t.tginitdeferred=(e.can_defer AND k.condeferred))))
          AND NOT EXISTS (SELECT FROM private_tables c JOIN pg_catalog.pg_trigger t ON t.tgrelid=c.oid
            WHERE NOT t.tgisinternal OR NOT EXISTS(SELECT FROM private_fks k WHERE k.oid=t.tgconstraint))
          AND NOT EXISTS (SELECT FROM keys k JOIN private_tables p ON p.oid=k.conrelid
            WHERE k.contype NOT IN ('c','f','p','u','n'))
          AND (SELECT count(*) FROM keys k JOIN private_tables p ON p.oid=k.conrelid WHERE k.contype='n')
              =(SELECT count(*) FROM expected_columns WHERE required)
          AND NOT EXISTS (SELECT FROM expected_columns e WHERE e.required AND NOT EXISTS(
            SELECT FROM keys k WHERE k.rel=e.rel AND k.contype='n' AND k.cols=ARRAY[e.col]
              AND k.convalidated AND k.conenforced AND k.conparentid=0 AND NOT k.condeferrable))
          AND (SELECT count(*) FROM keys k JOIN private_tables p ON p.oid=k.conrelid WHERE k.contype IN ('p','u'))
              =(SELECT count(*) FROM expected_unique e JOIN private_tables p ON p.relname=e.rel)
          AND (SELECT count(*) FROM pg_catalog.pg_index i JOIN private_tables p ON p.oid=i.indrelid)
              =(SELECT count(*) FROM expected_unique e JOIN private_tables p ON p.relname=e.rel)
          AND NOT EXISTS (SELECT FROM expected_unique e WHERE NOT EXISTS(
            SELECT FROM keys k JOIN pg_catalog.pg_index i ON i.indexrelid=k.conindid
              WHERE k.rel=e.rel AND k.conname=e.name AND k.cols=e.cols AND k.contype::text=e.kind
                AND k.convalidated AND k.conenforced AND NOT k.condeferrable AND k.conparentid=0
                AND i.indisvalid AND i.indisunique AND i.indisready AND i.indislive AND i.indimmediate
                AND i.indisprimary=(e.kind='p') AND NOT i.indnullsnotdistinct
                AND i.indpred IS NULL AND i.indexprs IS NULL AND i.indnkeyatts=cardinality(k.cols)
                AND i.indnatts=i.indnkeyatts
                AND ARRAY(SELECT unnest(i.indkey::smallint[]))=k.conkey))
          AND NOT EXISTS(SELECT FROM portal.feedback_release_gate)
          AND NOT EXISTS(SELECT FROM portal.feedback_invitation)
          AND NOT EXISTS(SELECT FROM portal.feedback_receipt)
          AND NOT EXISTS(SELECT FROM portal.feedback_revocation)
          AND NOT EXISTS(SELECT FROM portal.feedback_terminal_claim)
          AND EXISTS (SELECT FROM pg_catalog.pg_attribute a JOIN pg_catalog.pg_attrdef d
              ON d.adrelid=a.attrelid AND d.adnum=a.attnum
              WHERE a.attrelid='portal.case_grant'::regclass AND a.attname='feedback_release_active'
              AND a.atttypid='bool'::regtype AND a.attnotnull AND a.attgenerated='s' AND a.attidentity=''
              AND pg_catalog.pg_get_expr(d.adbin,d.adrelid)='(revoked_at IS NULL)'
              AND NOT pg_catalog.has_column_privilege('craftos_host_runtime',a.attrelid,a.attnum,'UPDATE'))
          AND (SELECT count(*) FROM pg_catalog.pg_attribute a
            WHERE a.attrelid='portal.case_grant'::regclass AND a.attnum>0 AND NOT a.attisdropped)=12
          AND NOT EXISTS (SELECT FROM pg_catalog.pg_attribute a
            WHERE a.attrelid='portal.case_grant'::regclass AND a.attnum>0 AND NOT a.attisdropped
              AND a.attname NOT IN ('tenant_id','id','customer_id','company_id','order_id','user_id',
                                    'label','actor_id','occurred_at','revoked_by','revoked_at','feedback_release_active'))
          AND NOT EXISTS(SELECT FROM portal.case_rating WHERE feedback_origin <> 'account-session')
          AND EXISTS (SELECT FROM keys k WHERE k.rel='case_rating' AND k.conname='ck_rating_feedback_origin'
            AND k.contype='c' AND k.convalidated AND k.conenforced
            AND pg_catalog.pg_get_expr(k.conbin,k.conrelid)='(feedback_origin = ''account-session''::text)')
          AND EXISTS (SELECT FROM pg_catalog.pg_attribute a JOIN pg_catalog.pg_attrdef d
            ON d.adrelid=a.attrelid AND d.adnum=a.attnum
            WHERE a.attrelid='portal.case_rating'::regclass AND a.attname='feedback_origin'
              AND a.attnotnull AND a.atttypid='text'::regtype AND a.attgenerated='' AND a.attidentity=''
              AND pg_catalog.pg_get_expr(d.adbin,d.adrelid)='''account-session''::text')
          AND (SELECT count(*) FROM pg_catalog.pg_attribute a
            WHERE a.attrelid='portal.case_rating'::regclass AND a.attnum>0 AND NOT a.attisdropped)=6
          AND NOT EXISTS (SELECT FROM pg_catalog.pg_attribute a
            WHERE a.attrelid='portal.case_rating'::regclass AND a.attnum>0 AND NOT a.attisdropped
              AND a.attname NOT IN ('tenant_id','grant_id','score','comment','submitted_at','feedback_origin'))
          AND EXISTS (SELECT FROM pg_catalog.pg_policy p WHERE p.polrelid='portal.case_rating'::regclass
            AND p.polname='feedback_account_origin' AND NOT p.polpermissive AND p.polcmd='a'
            AND p.polroles=ARRAY['craftos_host_runtime'::regrole::oid] AND p.polqual IS NULL
            AND pg_catalog.pg_get_expr(p.polwithcheck,p.polrelid)='(feedback_origin = ''account-session''::text)')
          AND portal.runtime_grants_ok() AND portal.confirmation_grants_ok()
    ) IS NOT TRUE THEN
        RAISE EXCEPTION 'Unexpected feedback access predecessor';
    END IF;
END; $predecessor$;

-- Operator only. Execute inside one read-only, repeatable-read transaction.
-- No result contains an identifier, invitation digest or customer data.
-- Validate trusted catalog definitions before scanning the business rows.
SET LOCAL search_path = pg_catalog, pg_temp;
SET LOCAL DateStyle = 'ISO, MDY';
SET LOCAL IntervalStyle = 'postgres';
SET LOCAL TimeZone = 'UTC';
-- Fail if a policy would silently filter any data for this operator.
SET LOCAL row_security = off;
LOCK TABLE portal.__ef_migrations_history, portal.case_grant, portal.case_rating,
    portal.order_confirmation, portal.feedback_release_gate, portal.feedback_invitation,
    portal.feedback_terminal_claim, portal.feedback_receipt, portal.feedback_revocation
    IN ACCESS SHARE MODE;

DO $profile$
BEGIN
    IF current_setting('is_superuser') <> 'on'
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
        RAISE EXCEPTION 'Unexpected active portal role boundary';
    END IF;

    -- Fixed against the reviewed 2d0af53845a9d56880c9d23df3115a8239bf6408
    -- PostgreSQL 18.7 DDL. No capture, learning or fallback on mismatch.
    -- The same logical projection pins the inactive migration preflight,
    -- with different, immutable expected values for the active profile.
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
        ('columns',88,'e008de5fa8d04558787673df5691772d6f4885103bbfff2777c3a3f5fdf7afa4'),
        ('constraints',135,'6a65cd1d662cb6f5afa562fefcd23fa23e4422dea8c8f2566cc164675984c41f'),
        ('indexes',32,'ae531ec5478e40cedc048f1d80bcdaff730808a1c8f60d50baeca7c7c8f61e3b'),
        ('policies',25,'8809867660c635b7d672d3f250bf17d14c3011993f7a15168fa580ef9cf79305'),
        ('privileges',154,'cf2ebfc64f00f4ba601772a68d0fc4197d2962956aa74e63f61e8fd0062a8f93'),
        ('relations',41,'0376878c880a6ae9e5ebadc31fc87ee22a4490d3e6a28a70649d1f3ad7f9a8ee'),
        ('routines',2,'6c0fab8e7b96d8aee50aadc667ec0d46cea4c185df4c842cf043eab96bce1027'),
        ('schema',1,'4d41610fa9aa59b35c05b620c80bf9fcbd9594add898db8c110963bc10661dcf'),
        ('triggers',72,'6bcfe75385ecc9b1de24a7c169e70fa668370a3f600674362f323cefc28cb219')
    )
SELECT NOT EXISTS (
    SELECT FROM expected e FULL JOIN actual a ON a.part=e.part
    WHERE e.entries IS DISTINCT FROM a.entries OR e.digest IS DISTINCT FROM a.digest
)
    ) IS NOT TRUE THEN
        RAISE EXCEPTION 'Unexpected active portal catalog';
    END IF;
    IF (SELECT array_agg("MigrationId"::text ORDER BY "MigrationId" COLLATE "C")
        FROM portal.__ef_migrations_history) IS DISTINCT FROM ARRAY[
            '20261217041948_ReleasedCases',
            '20261217144052_OrderPost',
            '20261225120000_FeedbackLinkHistory',
            '20261226001000_FeedbackDerivedReleaseGate',
            '20261226002000_FeedbackInvitationRevisions',
            '20261226013500_FeedbackAccess'
        ] OR portal.runtime_grants_ok() IS NOT TRUE OR portal.confirmation_grants_ok() IS NOT TRUE THEN
        RAISE EXCEPTION 'Unexpected active portal migration or privilege boundary';
    END IF;
END; $profile$;

-- Cross-check the actual history independently of constraint metadata.
-- A later release withdrawal need not have existed at invitation time.
SELECT NOT EXISTS (
    SELECT FROM portal.case_grant g
    WHERE g.feedback_release_active IS DISTINCT FROM (g.revoked_at IS NULL)
)
AND NOT EXISTS (
    SELECT FROM portal.feedback_release_gate b
    WHERE NOT EXISTS (
        SELECT FROM portal.case_grant g
        WHERE (g.tenant_id,g.id,g.company_id,g.customer_id,g.order_id,g.feedback_release_active)
            = (b.tenant_id,b.grant_id,b.company_id,b.customer_id,b.order_id,b.active))
       OR NOT EXISTS (
        SELECT FROM portal.feedback_invitation i
        WHERE (i.tenant_id,i.grant_id,i.revision)=(b.tenant_id,b.grant_id,1))
)
AND NOT EXISTS (
    SELECT FROM portal.feedback_invitation i
    WHERE NOT EXISTS (
        SELECT FROM portal.feedback_release_gate b
        WHERE (b.tenant_id,b.grant_id,b.company_id,b.customer_id,b.order_id)
            = (i.tenant_id,i.grant_id,i.company_id,i.customer_id,i.order_id))
       OR NOT isfinite(i.issued_at) OR NOT isfinite(i.expires_at)
       OR i.expires_at<>i.issued_at+interval '168 hours'
       OR i.revision<1 OR (i.revision=1)<>(i.predecessor_invitation_id IS NULL)
       OR i.predecessor_revision IS DISTINCT FROM CASE WHEN i.revision>1 THEN i.revision-1 END
       OR i.predecessor_kind IS DISTINCT FROM CASE WHEN i.revision>1 THEN 'superseded' END
       OR (i.revision>1 AND NOT EXISTS (
           SELECT FROM portal.feedback_terminal_claim c
           WHERE (c.tenant_id,c.grant_id,c.invitation_id,c.revision,c.kind,c.successor_invitation_id,
                  c.successor_revision,c.request_id,c.terminal_at)
               = (i.tenant_id,i.grant_id,i.predecessor_invitation_id,i.predecessor_revision,'superseded',
                  i.invitation_id,i.revision,i.issue_request_id,i.issued_at)))
)
AND NOT EXISTS (
    SELECT FROM portal.feedback_terminal_claim c
    WHERE NOT EXISTS (
        SELECT FROM portal.feedback_invitation i
        WHERE (i.tenant_id,i.grant_id,i.invitation_id,i.revision,i.issued_at,i.expires_at)
            = (c.tenant_id,c.grant_id,c.invitation_id,c.revision,c.issued_at,c.expires_at))
       OR NOT isfinite(c.terminal_at) OR c.terminal_at<c.issued_at
       OR c.kind NOT IN ('superseded','stars','skip','revoked')
       OR (c.kind='superseded')<>(c.successor_invitation_id IS NOT NULL)
       OR c.successor_revision IS DISTINCT FROM CASE WHEN c.kind='superseded' THEN c.revision+1 END
       OR c.receipt_invitation_id IS DISTINCT FROM CASE WHEN c.kind IN ('stars','skip') THEN c.invitation_id END
       OR c.revocation_invitation_id IS DISTINCT FROM CASE WHEN c.kind='revoked' THEN c.invitation_id END
       OR (c.kind='superseded' AND NOT EXISTS (
           SELECT FROM portal.feedback_invitation i
           WHERE (i.tenant_id,i.grant_id,i.invitation_id,i.revision,i.predecessor_invitation_id,
                  i.predecessor_revision,i.issue_request_id,i.issued_at)
               = (c.tenant_id,c.grant_id,c.successor_invitation_id,c.successor_revision,c.invitation_id,
                  c.revision,c.request_id,c.terminal_at)))
       OR (c.kind IN ('stars','skip') AND NOT EXISTS (
           SELECT FROM portal.feedback_receipt r
           WHERE (r.tenant_id,r.grant_id,r.invitation_id,r.outcome,r.request_id,r.recorded_at)
               = (c.tenant_id,c.grant_id,c.invitation_id,c.kind,c.request_id,c.terminal_at)))
       OR (c.kind='revoked' AND NOT EXISTS (
           SELECT FROM portal.feedback_revocation v
           WHERE (v.tenant_id,v.grant_id,v.invitation_id,v.request_id,v.revoked_at)
               = (c.tenant_id,c.grant_id,c.invitation_id,c.request_id,c.terminal_at)))
)
AND NOT EXISTS (
    SELECT FROM portal.feedback_revocation v
    WHERE NOT EXISTS (
        SELECT FROM portal.feedback_terminal_claim c
        WHERE (c.tenant_id,c.grant_id,c.invitation_id,c.issued_at,c.expires_at,c.kind,c.request_id,c.terminal_at)
            = (v.tenant_id,v.grant_id,v.invitation_id,v.issued_at,v.expires_at,v.claim_kind,v.claim_request_id,v.claim_at))
       OR NOT isfinite(v.revoked_at) OR v.revoked_at<v.claim_at
       OR NOT ((v.claim_kind='revoked' AND v.request_id=v.claim_request_id AND v.revoked_at=v.claim_at)
           OR (v.claim_kind IN ('stars','skip') AND v.request_id<>v.claim_request_id))
)
AND NOT EXISTS (
    SELECT FROM portal.feedback_receipt r
    WHERE NOT EXISTS (
        SELECT FROM portal.feedback_terminal_claim c
        WHERE (c.tenant_id,c.grant_id,c.invitation_id,c.issued_at,c.expires_at,c.kind,c.request_id,c.terminal_at)
            = (r.tenant_id,r.grant_id,r.invitation_id,r.issued_at,r.expires_at,r.outcome,r.request_id,r.recorded_at))
       OR NOT isfinite(r.recorded_at) OR r.recorded_at<r.issued_at OR r.recorded_at>=r.expires_at
       OR r.fingerprint IS DISTINCT FROM sha256(convert_to(
            'craftos.portal.feedback-response.v1:' || replace(r.invitation_id::text,'-','') || ':' ||
            replace(r.request_id::text,'-','') || ':' || r.outcome || ':' || coalesce(r.score::text,''),'UTF8'))
       OR r.outcome NOT IN ('stars','skip')
       OR (r.outcome='skip' AND (r.score IS NOT NULL OR r.rating_origin IS NOT NULL))
       OR (r.outcome='stars' AND (r.score IS NULL OR r.score NOT BETWEEN 1 AND 5
           OR r.rating_origin IS DISTINCT FROM 'feedback-link'
           OR NOT EXISTS (
               SELECT FROM portal.case_rating a
               WHERE (a.tenant_id,a.grant_id,a.feedback_link_origin,a.submitted_at,a.feedback_link_score)
                   = (r.tenant_id,r.grant_id,r.rating_origin,r.recorded_at,r.score))))
)
AND NOT EXISTS (
    SELECT FROM portal.case_rating a
    WHERE NOT EXISTS (
        SELECT FROM portal.case_grant g WHERE (g.tenant_id,g.id)=(a.tenant_id,a.grant_id))
       OR a.score NOT BETWEEN 1 AND 5 OR a.feedback_origin NOT IN ('account-session','feedback-link')
       OR (a.feedback_origin='account-session' AND
           (a.feedback_link_origin IS NOT NULL OR a.feedback_link_score IS NOT NULL))
       OR (a.feedback_origin='feedback-link' AND (a.comment IS NOT NULL OR NOT isfinite(a.submitted_at)
           OR a.feedback_link_origin IS DISTINCT FROM a.feedback_origin
           OR a.feedback_link_score IS DISTINCT FROM a.score
           OR NOT EXISTS (
               SELECT FROM portal.feedback_receipt r
               WHERE (r.tenant_id,r.grant_id,r.outcome,r.rating_origin,r.recorded_at,r.score)
                   = (a.tenant_id,a.grant_id,'stars',a.feedback_origin,a.submitted_at,a.score))))
);

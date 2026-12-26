using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftOS.CustomerPortal.Migrations;

// SQL only. Preserve the five predecessor migrations and existing rating PK.
// The trusted adapter supplies the verified context. GUCs and pg_locks cannot
// authenticate a compromised runtime or distinguish a session lock from xact.
[DbContext(typeof(CustomerPortalDbContext))]
[Migration("20261226013500_FeedbackAccess")]
public sealed class FeedbackAccess : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            -- Format 2 permits populated grants and account ratings, but NO
            -- private history. Validate physical emptiness under FORCE RLS.
            -- Check dependents first. Keep the table locks through commit.
            LOCK TABLE portal.case_grant, portal.case_rating IN ACCESS EXCLUSIVE MODE;
            ALTER TABLE portal.feedback_receipt ADD CONSTRAINT ck_feedback_access_receipt_empty CHECK (false);
            ALTER TABLE portal.feedback_revocation ADD CONSTRAINT ck_feedback_access_revocation_empty CHECK (false);
            ALTER TABLE portal.feedback_terminal_claim ADD CONSTRAINT ck_feedback_access_terminal_empty CHECK (false);
            ALTER TABLE portal.feedback_invitation ADD CONSTRAINT ck_feedback_access_invitation_empty CHECK (false);
            ALTER TABLE portal.feedback_release_gate ADD CONSTRAINT ck_feedback_access_gate_empty CHECK (false);
            ALTER TABLE portal.feedback_receipt DROP CONSTRAINT ck_feedback_access_receipt_empty;
            ALTER TABLE portal.feedback_revocation DROP CONSTRAINT ck_feedback_access_revocation_empty;
            ALTER TABLE portal.feedback_terminal_claim DROP CONSTRAINT ck_feedback_access_terminal_empty;
            ALTER TABLE portal.feedback_invitation DROP CONSTRAINT ck_feedback_access_invitation_empty;
            ALTER TABLE portal.feedback_release_gate DROP CONSTRAINT ck_feedback_access_gate_empty;

            -- No repair or silent removal of a foreign grant, policy or owner.
            DO $access$
            BEGIN
                IF current_user <> 'craftos_portal_owner' OR portal.runtime_grants_ok() IS NOT TRUE
                   OR EXISTS (SELECT FROM pg_catalog.pg_roles WHERE rolname='craftos_host_runtime'
                              AND (rolsuper OR rolbypassrls OR rolcreaterole OR rolcreatedb OR rolreplication))
                   OR pg_catalog.pg_has_role('craftos_host_runtime','craftos_portal_owner','MEMBER')
                   OR EXISTS (SELECT FROM pg_catalog.pg_auth_members
                              WHERE member='craftos_host_runtime'::regrole)
                   OR 5 <> (
                    SELECT count(*) FROM pg_catalog.pg_class c
                    WHERE c.relnamespace = 'portal'::regnamespace
                      AND c.relname IN ('feedback_release_gate','feedback_invitation','feedback_terminal_claim',
                                        'feedback_receipt','feedback_revocation')
                      AND c.relkind='r' AND c.relowner='craftos_portal_owner'::regrole
                      AND c.relrowsecurity AND c.relforcerowsecurity
                      AND NOT EXISTS (SELECT FROM pg_catalog.pg_policy p WHERE p.polrelid=c.oid)
                      AND NOT EXISTS (SELECT FROM pg_catalog.aclexplode(c.relacl) x
                                      WHERE x.grantee<>c.relowner OR x.grantor<>c.relowner)
                      AND NOT EXISTS (SELECT FROM pg_catalog.pg_attribute a,
                                          LATERAL pg_catalog.aclexplode(a.attacl) x
                                      WHERE a.attrelid=c.oid AND a.attnum>0 AND NOT a.attisdropped
                                        AND (x.grantee<>c.relowner OR x.grantor<>c.relowner))
                   ) THEN
                    RAISE EXCEPTION 'Unexpected feedback access predecessor';
                END IF;

                -- Do not activate on a missing or weakened account boundary.
                -- Compare the original restrictive USING expressions as
                -- deparsed by PG18. No policy is repaired on the way in.
                IF 10 <> (SELECT count(*) FROM pg_catalog.pg_policy
                          WHERE polrelid IN ('portal.case_grant'::regclass,'portal.case_rating'::regclass))
                   OR EXISTS (
                    SELECT FROM (VALUES
                        ('portal.case_grant'::regclass, $g$
                          ((tenant_id = (NULLIF(current_setting('craftos.tenant_id'::text, true), ''::text))::uuid)
                          AND (NULLIF(current_setting('craftos.actor_id'::text, true), ''::text) IS NOT NULL)
                          AND (((current_setting('craftos.portal'::text, true) = 'own'::text)
                          AND (user_id = (NULLIF(current_setting('craftos.actor_id'::text, true), ''::text))::uuid)
                          AND (revoked_at IS NULL)) OR ((current_setting('craftos.portal'::text, true)
                          = ANY (ARRAY['manage'::text, 'results'::text])) AND (company_id = ANY
                          ((string_to_array(current_setting('craftos.companies'::text, true), ','::text))::uuid[])))))$g$),
                        ('portal.case_rating'::regclass, $r$
                          ((tenant_id = (NULLIF(current_setting('craftos.tenant_id'::text, true), ''::text))::uuid)
                          AND (NULLIF(current_setting('craftos.actor_id'::text, true), ''::text) IS NOT NULL)
                          AND (current_setting('craftos.portal'::text, true) = ANY (ARRAY['own'::text, 'results'::text]))
                          AND (EXISTS ( SELECT FROM portal.case_grant g WHERE
                          ((g.tenant_id = case_rating.tenant_id) AND (g.id = case_rating.grant_id)))))$r$)
                    ) expected(rel, original) WHERE NOT EXISTS (
                        SELECT FROM pg_catalog.pg_policy p WHERE p.polrelid=expected.rel AND p.polname='tenant_scope'
                          AND NOT p.polpermissive AND p.polcmd='*' AND p.polwithcheck IS NULL
                          AND p.polroles=ARRAY['craftos_host_runtime'::regrole::oid]
                          AND regexp_replace(pg_catalog.pg_get_expr(p.polqual,p.polrelid),'[[:space:]]+',' ','g')
                              =btrim(regexp_replace(expected.original,'[[:space:]]+',' ','g'))))
                   OR NOT EXISTS (
                       SELECT FROM pg_catalog.pg_policy WHERE polrelid='portal.case_rating'::regclass
                         AND polname='feedback_account_origin' AND NOT polpermissive AND polcmd='a'
                         AND polroles=ARRAY['craftos_host_runtime'::regrole::oid]
                         AND pg_catalog.pg_get_expr(polwithcheck,polrelid)='(feedback_origin = ''account-session''::text)')
                   OR NOT EXISTS (
                       SELECT FROM pg_catalog.pg_attribute a JOIN pg_catalog.pg_attrdef d
                         ON a.attrelid=d.adrelid AND d.adnum=a.attnum
                       WHERE a.attrelid='portal.case_grant'::regclass AND a.attname='feedback_release_active'
                         AND a.attgenerated='s' AND a.attnotnull
                         AND pg_catalog.pg_get_expr(d.adbin,d.adrelid)='(revoked_at IS NULL)')
                   OR 14 <> (
                       SELECT count(*) FROM pg_catalog.pg_constraint k
                       WHERE k.conrelid IN ('portal.feedback_release_gate'::regclass,'portal.feedback_invitation'::regclass,
                           'portal.feedback_receipt'::regclass,'portal.feedback_revocation'::regclass,
                           'portal.feedback_terminal_claim'::regclass)
                         AND k.contype='f' AND k.convalidated AND k.conenforced AND k.confdeltype='r'
                         AND k.confupdtype=CASE WHEN k.conname='fk_feedback_gate_release' THEN 'c' ELSE 'a' END
                         AND 4=(SELECT count(*) FROM pg_catalog.pg_trigger t
                             WHERE t.tgconstraint=k.oid AND t.tgisinternal AND t.tgenabled='O')
                   ) THEN
                    RAISE EXCEPTION 'Unexpected feedback access boundary';
                END IF;
            END; $access$;

            -- Keep the old receipt -> rating FK. The new pair additionally
            -- binds score in BOTH directions, without a public invitation ID.
            -- Only account and skip may bypass via MATCH SIMPLE nulls.
            ALTER TABLE portal.case_rating
                DROP CONSTRAINT ck_rating_feedback_origin,
                ADD CONSTRAINT ck_rating_feedback_origin CHECK (
                    feedback_origin='account-session'
                    OR (feedback_origin='feedback-link' AND comment IS NULL AND isfinite(submitted_at))),
                ADD COLUMN feedback_link_origin text GENERATED ALWAYS AS
                    (CASE WHEN feedback_origin='feedback-link' THEN feedback_origin END) STORED,
                ADD COLUMN feedback_link_score integer GENERATED ALWAYS AS
                    (CASE WHEN feedback_origin='feedback-link' THEN score END) STORED,
                ADD CONSTRAINT ak_rating_feedback_score UNIQUE
                    (tenant_id, grant_id, feedback_link_origin, submitted_at, feedback_link_score);

            ALTER TABLE portal.feedback_receipt
                ADD COLUMN score integer,
                ADD CONSTRAINT ck_feedback_receipt_score CHECK (
                    (outcome='stars' AND score IS NOT NULL AND score BETWEEN 1 AND 5
                        AND rating_origin IS NOT DISTINCT FROM 'feedback-link')
                    OR (outcome='skip' AND score IS NULL AND rating_origin IS NULL)),
                ADD CONSTRAINT ak_feedback_receipt_score UNIQUE
                    (tenant_id, grant_id, rating_origin, recorded_at, score),
                ADD CONSTRAINT fk_feedback_receipt_score FOREIGN KEY
                    (tenant_id, grant_id, rating_origin, recorded_at, score)
                    REFERENCES portal.case_rating
                        (tenant_id, grant_id, feedback_link_origin, submitted_at, feedback_link_score)
                    ON UPDATE NO ACTION ON DELETE RESTRICT DEFERRABLE INITIALLY DEFERRED;
            ALTER TABLE portal.case_rating
                ADD CONSTRAINT fk_rating_feedback_receipt FOREIGN KEY
                    (tenant_id, grant_id, feedback_link_origin, submitted_at, feedback_link_score)
                    REFERENCES portal.feedback_receipt
                        (tenant_id, grant_id, rating_origin, recorded_at, score)
                    ON UPDATE NO ACTION ON DELETE RESTRICT DEFERRABLE INITIALLY DEFERRED;

            GRANT SELECT (active), INSERT (tenant_id, grant_id, company_id, customer_id, order_id, active)
                ON portal.feedback_release_gate TO craftos_host_runtime;
            GRANT SELECT (invitation_id, revision, issued_at, expires_at),
                INSERT (tenant_id, grant_id, invitation_id, company_id, customer_id, order_id, issued_by,
                        issuer_membership_id, issued_at, expires_at, digest, revision, issue_request_id,
                        predecessor_invitation_id)
                ON portal.feedback_invitation TO craftos_host_runtime;
            GRANT SELECT (kind, request_id, terminal_at),
                INSERT (tenant_id, grant_id, invitation_id, revision, issued_at, expires_at, kind, request_id,
                        terminal_at, successor_invitation_id)
                ON portal.feedback_terminal_claim TO craftos_host_runtime;
            GRANT SELECT (request_id, fingerprint, recorded_at, outcome, score),
                INSERT (tenant_id, grant_id, invitation_id, request_id, fingerprint, issued_at, expires_at,
                        recorded_at, outcome, score)
                ON portal.feedback_receipt TO craftos_host_runtime;
            GRANT SELECT (revoked_at),
                INSERT (tenant_id, grant_id, invitation_id, issued_at, expires_at, revoked_by,
                        revoker_membership_id, revoked_at, request_id, claim_kind, claim_request_id, claim_at)
                ON portal.feedback_revocation TO craftos_host_runtime;
            """);

        migrationBuilder.Sql($"""
            -- The sole root of the private read policy graph checks all
            -- five keys, mode, principal shape, isolation and exact lock.
            -- No caller needs SELECT on gate keys, even inside another policy.
            CREATE POLICY feedback_gate_read ON portal.feedback_release_gate
                FOR SELECT TO craftos_host_runtime USING (
                    {ReleaseScope} AND ({Staff} OR {Redeem}) AND {Held("feedback_release_gate", "grant_id")});
            CREATE POLICY feedback_gate_add ON portal.feedback_release_gate
                FOR INSERT TO craftos_host_runtime WITH CHECK (
                    active AND {ReleaseScope} AND {Staff} AND {Held("feedback_release_gate", "grant_id")});

            CREATE POLICY feedback_invitation_read ON portal.feedback_invitation
                FOR SELECT TO craftos_host_runtime USING (
                    {ReleaseScope} AND {ActiveGate}
                    AND (({Staff} AND {Invitation} IS NULL)
                         OR (invitation_id={Invitation} AND ({Staff}
                             OR ({Redeem} AND issued_at <= statement_timestamp() AND statement_timestamp() < expires_at)))));
            CREATE POLICY feedback_invitation_add ON portal.feedback_invitation
                FOR INSERT TO craftos_host_runtime WITH CHECK (
                    {ReleaseScope} AND {Staff} AND {ActiveGate} AND invitation_id={Invitation}
                    AND issued_by={Actor} AND issuer_membership_id={Membership});

            CREATE POLICY feedback_terminal_read ON portal.feedback_terminal_claim
                FOR SELECT TO craftos_host_runtime USING ({BoundInvitation});
            CREATE POLICY feedback_terminal_add ON portal.feedback_terminal_claim
                FOR INSERT TO craftos_host_runtime WITH CHECK (
                    {BoundInvitation}
                    AND (({Staff} AND kind IN ('superseded','revoked'))
                      OR ({Redeem} AND kind IN ('stars','skip'))));

            CREATE POLICY feedback_revoke_read ON portal.feedback_revocation
                FOR SELECT TO craftos_host_runtime USING ({BoundInvitation});
            CREATE POLICY feedback_revoke_add ON portal.feedback_revocation
                FOR INSERT TO craftos_host_runtime WITH CHECK (
                    {Staff} AND {BoundInvitation} AND revoked_by={Actor} AND revoker_membership_id={Membership});

            CREATE POLICY feedback_receipt_read ON portal.feedback_receipt
                FOR SELECT TO craftos_host_runtime USING (
                    {Redeem} AND {BoundInvitation} AND {NotRevoked});
            CREATE POLICY feedback_receipt_add ON portal.feedback_receipt
                FOR INSERT TO craftos_host_runtime WITH CHECK (
                    {Redeem} AND {BoundInvitation} AND {NotRevoked}
                    AND EXISTS (SELECT kind FROM portal.feedback_terminal_claim t
                        WHERE t.kind=feedback_receipt.outcome AND t.request_id=feedback_receipt.request_id
                          AND t.terminal_at=feedback_receipt.recorded_at));

            -- Preserve tenant_scope USING, authorized_read, authorized_edit,
            -- assigned_lock and existing revoke checks. Only WITH CHECK gains
            -- an insert alternative. Redeem cannot SELECT/RETURNING ratings
            -- or read case_grant. Its matching receipt must already be present.
            CREATE POLICY feedback_release_withdrawal ON portal.case_grant AS RESTRICTIVE
                FOR UPDATE TO craftos_host_runtime USING (true) WITH CHECK ({Held("case_grant", "id")});
            ALTER POLICY tenant_scope ON portal.case_rating WITH CHECK (
                tenant_id={Tenant} AND (
                    (current_setting('craftos.portal',true)='own'
                     AND nullif(current_setting('craftos.actor_id',true),'') IS NOT NULL
                     AND EXISTS (SELECT FROM portal.case_grant g
                                 WHERE g.tenant_id=case_rating.tenant_id AND g.id=case_rating.grant_id)
                     AND {Held("case_rating", "grant_id")})
                    OR ({Redeem} AND grant_id={Grant}
                        AND EXISTS (SELECT score FROM portal.feedback_receipt r
                                    WHERE r.outcome='stars' AND r.score=case_rating.score
                                      AND r.recorded_at=case_rating.submitted_at))));
            ALTER POLICY feedback_account_origin ON portal.case_rating WITH CHECK (
                (current_setting('craftos.portal',true)='own' AND feedback_origin='account-session')
                OR ({Redeem} AND feedback_origin='feedback-link' AND comment IS NULL));
            CREATE POLICY feedback_rating_add ON portal.case_rating
                FOR INSERT TO craftos_host_runtime WITH CHECK ({Redeem});
            """);
    }

    private const string Tenant = "nullif(current_setting('craftos.tenant_id',true),'')::uuid";
    private const string Grant = "nullif(current_setting('craftos.feedback_grant_id',true),'')::uuid";
    private const string Company = "nullif(current_setting('craftos.feedback_company_id',true),'')::uuid";
    private const string Invitation = "nullif(current_setting('craftos.feedback_invitation_id',true),'')::uuid";
    private const string Actor = "nullif(current_setting('craftos.actor_id',true),'')::uuid";
    private const string Membership = "nullif(current_setting('craftos.feedback_membership_id',true),'')::uuid";
    private const string Employee = "nullif(current_setting('craftos.feedback_employee_id',true),'')::uuid";
    private const string Empty = "'00000000-0000-0000-0000-000000000000'::uuid";
    private static readonly string Staff = $"""
        (current_setting('craftos.portal',true)='feedback-staff-v1'
         AND {Actor}<>{Empty} AND {Membership}<>{Empty} AND {Employee}<>{Empty}
         AND current_setting('craftos.companies',true)={Company}::text)
        """;
    private static readonly string Redeem = $"""
        (current_setting('craftos.portal',true)='feedback-redeem-v1'
         AND {Actor} IS NULL AND {Membership} IS NULL AND {Employee} IS NULL
         AND nullif(current_setting('craftos.companies',true),'') IS NULL AND {Invitation}<>{Empty})
        """;
    private static readonly string ReleaseScope = $"""
        current_setting('transaction_isolation')='read committed'
        AND tenant_id<>{Empty} AND grant_id<>{Empty} AND company_id<>{Empty}
        AND customer_id<>{Empty} AND order_id<>{Empty}
        AND tenant_id={Tenant} AND grant_id={Grant} AND company_id={Company}
        AND customer_id=nullif(current_setting('craftos.feedback_customer_id',true),'')::uuid
        AND order_id=nullif(current_setting('craftos.feedback_order_id',true),'')::uuid
        """;
    private const string ActiveGate = "EXISTS (SELECT active FROM portal.feedback_release_gate WHERE active)";
    private const string NotRevoked = "NOT EXISTS (SELECT revoked_at FROM portal.feedback_revocation)";
    private static readonly string BoundInvitation = $"""
        tenant_id={Tenant} AND grant_id={Grant} AND invitation_id={Invitation}
        AND EXISTS (SELECT invitation_id FROM portal.feedback_invitation WHERE invitation_id={Invitation})
        """;

    // Only fixed migration identifiers. pg_locks exposes unsigned OIDs for
    // the two signed Int32 arguments, and objsubid=2 for the two-key family.
    private static string Held(string relation, string grant) => $"""
        EXISTS (SELECT FROM pg_catalog.pg_locks l
            CROSS JOIN LATERAL (SELECT pg_catalog.encode(pg_catalog.sha256(pg_catalog.convert_to(
                'craftos.portal.feedback-lock.v1:' || pg_catalog.replace({relation}.tenant_id::text,'-','') ||
                ':' || pg_catalog.replace({relation}.{grant}::text,'-',''), 'UTF8')), 'hex') AS bytes) h
            WHERE l.locktype='advisory' AND l.pid=pg_catalog.pg_backend_pid() AND l.granted
              AND l.database=(SELECT oid FROM pg_catalog.pg_database WHERE datname=current_database())
              AND l.objsubid=2 AND l.mode='ExclusiveLock'
              AND l.classid::bigint=('x'||pg_catalog.substr(h.bytes,1,8))::bit(32)::bigint
              AND l.objid::bigint=('x'||pg_catalog.substr(h.bytes,9,8))::bit(32)::bigint)
        """;

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Feedback access requires a reviewed preservation migration.");
}

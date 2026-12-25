using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftOS.CustomerPortal.Migrations;

// Inert, SQL-only protected-history foundation. No EF model, service, permission
// registration, token issuance or redemption path is enabled by this migration.
// A released case generation permits at most one invitation in this first stage.
[DbContext(typeof(CustomerPortalDbContext))]
[Migration("20261225120000_FeedbackLinkHistory")]
public sealed class FeedbackLinkHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE portal.case_grant ADD CONSTRAINT ak_feedback_release_scope
                UNIQUE (tenant_id, id, company_id, customer_id, order_id);
            CREATE TABLE portal.feedback_invitation (
                tenant_id uuid NOT NULL, grant_id uuid NOT NULL, invitation_id uuid NOT NULL,
                company_id uuid NOT NULL, customer_id uuid NOT NULL, order_id uuid NOT NULL,
                issued_by uuid NOT NULL, issuer_membership_id uuid NOT NULL,
                issued_at timestamptz NOT NULL, expires_at timestamptz NOT NULL,
                digest bytea NOT NULL,
                PRIMARY KEY (tenant_id, grant_id, invitation_id),
                CONSTRAINT uq_feedback_invitation_release UNIQUE (tenant_id, grant_id),
                CONSTRAINT uq_feedback_invitation_digest UNIQUE (digest),
                CONSTRAINT ak_feedback_invitation_period UNIQUE (tenant_id, grant_id, invitation_id, issued_at, expires_at),
                CONSTRAINT fk_feedback_invitation_release FOREIGN KEY
                    (tenant_id, grant_id, company_id, customer_id, order_id)
                    REFERENCES portal.case_grant (tenant_id, id, company_id, customer_id, order_id) ON DELETE RESTRICT,
                CONSTRAINT ck_feedback_invitation_ids CHECK (
                    invitation_id <> '00000000-0000-0000-0000-000000000000'::uuid
                    AND issued_by <> '00000000-0000-0000-0000-000000000000'::uuid
                    AND issuer_membership_id <> '00000000-0000-0000-0000-000000000000'::uuid
                    AND tenant_id <> '00000000-0000-0000-0000-000000000000'::uuid
                    AND grant_id <> '00000000-0000-0000-0000-000000000000'::uuid
                    AND company_id <> '00000000-0000-0000-0000-000000000000'::uuid
                    AND customer_id <> '00000000-0000-0000-0000-000000000000'::uuid
                    AND order_id <> '00000000-0000-0000-0000-000000000000'::uuid),
                CONSTRAINT ck_feedback_invitation_digest CHECK (octet_length(digest) = 32),
                CONSTRAINT ck_feedback_invitation_validity CHECK (
                    isfinite(issued_at) AND isfinite(expires_at)
                    AND expires_at = issued_at + interval '168 hours')
            );
            CREATE TABLE portal.feedback_receipt (
                tenant_id uuid NOT NULL, grant_id uuid NOT NULL, invitation_id uuid NOT NULL,
                request_id uuid NOT NULL, fingerprint bytea NOT NULL,
                issued_at timestamptz NOT NULL, expires_at timestamptz NOT NULL,
                recorded_at timestamptz NOT NULL, outcome text NOT NULL,
                rating_origin text GENERATED ALWAYS AS
                    (CASE WHEN outcome = 'stars' THEN 'feedback-link'::text END) STORED,
                PRIMARY KEY (tenant_id, grant_id, invitation_id),
                CONSTRAINT ak_feedback_receipt_origin UNIQUE (tenant_id, grant_id, rating_origin, recorded_at),
                CONSTRAINT fk_feedback_receipt_invitation FOREIGN KEY (tenant_id, grant_id, invitation_id, issued_at, expires_at)
                    REFERENCES portal.feedback_invitation (tenant_id, grant_id, invitation_id, issued_at, expires_at) ON DELETE RESTRICT,
                CONSTRAINT ck_feedback_receipt_payload CHECK (
                    request_id <> '00000000-0000-0000-0000-000000000000'::uuid
                    AND octet_length(fingerprint) = 32 AND isfinite(recorded_at)
                    AND recorded_at >= issued_at AND recorded_at < expires_at
                    AND outcome IN ('stars','skip'))
            );
            CREATE TABLE portal.feedback_revocation (
                tenant_id uuid NOT NULL, grant_id uuid NOT NULL, invitation_id uuid NOT NULL,
                issued_at timestamptz NOT NULL, expires_at timestamptz NOT NULL,
                revoked_by uuid NOT NULL, revoker_membership_id uuid NOT NULL, revoked_at timestamptz NOT NULL,
                PRIMARY KEY (tenant_id, grant_id, invitation_id),
                CONSTRAINT fk_feedback_revocation_invitation FOREIGN KEY (tenant_id, grant_id, invitation_id, issued_at, expires_at)
                    REFERENCES portal.feedback_invitation (tenant_id, grant_id, invitation_id, issued_at, expires_at) ON DELETE RESTRICT,
                CONSTRAINT ck_feedback_revocation_payload CHECK (
                    revoked_by <> '00000000-0000-0000-0000-000000000000'::uuid
                    AND revoker_membership_id <> '00000000-0000-0000-0000-000000000000'::uuid
                    AND isfinite(revoked_at) AND revoked_at >= issued_at)
            );

            -- Existing authenticated ratings keep their immutable score, text and
            -- timestamp. The default records their established session channel,
            -- not proof of the human author's identity.
            ALTER TABLE portal.case_rating
                ADD COLUMN feedback_origin text NOT NULL DEFAULT 'account-session',
                ADD CONSTRAINT ck_rating_feedback_origin CHECK (feedback_origin = 'account-session'),
                ADD CONSTRAINT ak_rating_feedback_origin UNIQUE (tenant_id, grant_id, feedback_origin, submitted_at);
            -- A stars receipt cannot exist without a matching canonical link
            -- rating. Such a rating is deliberately impossible in this stage,
            -- even for a privileged fixture. Skip has no rating FK target.
            -- No private invitation key ever enters the existing readable table.
            ALTER TABLE portal.feedback_receipt ADD CONSTRAINT fk_feedback_receipt_rating
                FOREIGN KEY (tenant_id, grant_id, rating_origin, recorded_at)
                REFERENCES portal.case_rating (tenant_id, grant_id, feedback_origin, submitted_at)
                ON DELETE RESTRICT DEFERRABLE INITIALLY DEFERRED;

            -- No anonymous mode or broad new privileges. Even the existing
            -- account INSERT path cannot set a link origin.
            CREATE POLICY feedback_account_origin ON portal.case_rating AS RESTRICTIVE
                FOR INSERT TO craftos_host_runtime
                WITH CHECK (feedback_origin = 'account-session');
            -- Fail closed on non-stock private defaults, rather than altering
            -- unknown principals' grants. NULL/empty ACLs have no extra grantees.
            DO $acl$
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM pg_catalog.pg_class c
                    CROSS JOIN LATERAL pg_catalog.aclexplode(
                        CASE WHEN cardinality(c.relacl) > 0 THEN c.relacl ELSE NULL::aclitem[] END) a
                    WHERE c.relnamespace = 'portal'::regnamespace
                      AND c.relname IN ('feedback_invitation','feedback_receipt','feedback_revocation')
                      AND (a.grantee <> c.relowner OR a.grantor <> c.relowner)
                ) THEN
                    RAISE EXCEPTION 'Unexpected private feedback table default privileges';
                END IF;
            END; $acl$;
            REVOKE ALL ON portal.feedback_invitation, portal.feedback_receipt, portal.feedback_revocation
                FROM PUBLIC, craftos_host_runtime;
            ALTER TABLE portal.feedback_invitation ENABLE ROW LEVEL SECURITY;
            ALTER TABLE portal.feedback_invitation FORCE ROW LEVEL SECURITY;
            ALTER TABLE portal.feedback_receipt ENABLE ROW LEVEL SECURITY;
            ALTER TABLE portal.feedback_receipt FORCE ROW LEVEL SECURITY;
            ALTER TABLE portal.feedback_revocation ENABLE ROW LEVEL SECURITY;
            ALTER TABLE portal.feedback_revocation FORCE ROW LEVEL SECURITY;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Never silently discard protected invitation/receipt provenance.
        throw new NotSupportedException("Feedback history requires a reviewed preservation migration.");
    }
}

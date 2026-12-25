using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftOS.CustomerPortal.Migrations;

// Inactive protected-history stage. No runtime permission, token issuance,
// link origin, public response, or EF entity is enabled by this migration.
[DbContext(typeof(CustomerPortalDbContext))]
[Migration("20261226002000_FeedbackInvitationRevisions")]
public sealed class FeedbackInvitationRevisions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            -- Physical emptiness under the actual schema-owner migration role,
            -- not a FORCE-RLS-filtered SELECT. Each CHECK is separately
            -- validated. Never replace unexpected history or infer a revision.
            ALTER TABLE portal.feedback_receipt ADD CONSTRAINT ck_feedback_revision_prior_receipt_empty CHECK (false);
            ALTER TABLE portal.feedback_revocation ADD CONSTRAINT ck_feedback_revision_prior_revocation_empty CHECK (false);
            ALTER TABLE portal.feedback_invitation ADD CONSTRAINT ck_feedback_revision_prior_invitation_empty CHECK (false);
            ALTER TABLE portal.feedback_release_gate ADD CONSTRAINT ck_feedback_revision_prior_gate_empty CHECK (false);
            ALTER TABLE portal.feedback_receipt DROP CONSTRAINT ck_feedback_revision_prior_receipt_empty;
            ALTER TABLE portal.feedback_revocation DROP CONSTRAINT ck_feedback_revision_prior_revocation_empty;
            ALTER TABLE portal.feedback_invitation DROP CONSTRAINT ck_feedback_revision_prior_invitation_empty;
            ALTER TABLE portal.feedback_release_gate DROP CONSTRAINT ck_feedback_revision_prior_gate_empty;

            ALTER TABLE portal.feedback_invitation
                ADD COLUMN revision bigint NOT NULL,
                ADD COLUMN issue_request_id uuid NOT NULL,
                ADD COLUMN predecessor_invitation_id uuid,
                ADD COLUMN predecessor_revision bigint GENERATED ALWAYS AS
                    (CASE WHEN predecessor_invitation_id IS NOT NULL THEN revision - 1 END) STORED,
                ADD COLUMN predecessor_kind text GENERATED ALWAYS AS
                    (CASE WHEN predecessor_invitation_id IS NOT NULL THEN 'superseded'::text END) STORED,
                ADD CONSTRAINT ck_feedback_invitation_revision CHECK (
                    revision > 0 AND issue_request_id <> '00000000-0000-0000-0000-000000000000'::uuid
                    AND ((revision = 1 AND predecessor_invitation_id IS NULL)
                         OR (revision > 1 AND predecessor_invitation_id IS NOT NULL
                             AND predecessor_invitation_id <> invitation_id
                             AND predecessor_invitation_id <> '00000000-0000-0000-0000-000000000000'::uuid))),
                ADD CONSTRAINT uq_feedback_invitation_revision UNIQUE (tenant_id, grant_id, revision),
                ADD CONSTRAINT uq_feedback_invitation_predecessor UNIQUE (tenant_id, grant_id, predecessor_invitation_id),
                ADD CONSTRAINT uq_feedback_invitation_issue_request UNIQUE (tenant_id, grant_id, issue_request_id),
                ADD CONSTRAINT ak_feedback_invitation_revision UNIQUE (tenant_id, grant_id, invitation_id, revision),
                ADD CONSTRAINT ak_feedback_invitation_revision_period
                    UNIQUE (tenant_id, grant_id, invitation_id, revision, issued_at, expires_at),
                ADD CONSTRAINT ak_feedback_invitation_successor
                    UNIQUE (tenant_id, grant_id, invitation_id, revision,
                        predecessor_invitation_id, predecessor_revision, issue_request_id, issued_at),
                ADD CONSTRAINT fk_feedback_invitation_predecessor
                    FOREIGN KEY (tenant_id, grant_id, predecessor_invitation_id, predecessor_revision)
                    REFERENCES portal.feedback_invitation (tenant_id, grant_id, invitation_id, revision)
                    ON UPDATE NO ACTION ON DELETE RESTRICT,
                DROP CONSTRAINT uq_feedback_invitation_release;

            -- One authoritative first terminal decision per immutable invitation.
            -- A replacement records only the deliberate successor operation,
            -- not a fabricated timestamp/cause of an earlier process failure.
            CREATE TABLE portal.feedback_terminal_claim (
                tenant_id uuid NOT NULL, grant_id uuid NOT NULL, invitation_id uuid NOT NULL,
                revision bigint NOT NULL, issued_at timestamptz NOT NULL, expires_at timestamptz NOT NULL,
                kind text NOT NULL, request_id uuid NOT NULL, terminal_at timestamptz NOT NULL,
                successor_invitation_id uuid,
                successor_revision bigint GENERATED ALWAYS AS
                    (CASE WHEN kind = 'superseded' THEN revision + 1 END) STORED,
                receipt_invitation_id uuid GENERATED ALWAYS AS
                    (CASE WHEN kind IN ('stars','skip') THEN invitation_id END) STORED,
                revocation_invitation_id uuid GENERATED ALWAYS AS
                    (CASE WHEN kind = 'revoked' THEN invitation_id END) STORED,
                PRIMARY KEY (tenant_id, grant_id, invitation_id),
                CONSTRAINT ck_feedback_terminal_payload CHECK (
                    revision > 0 AND request_id <> '00000000-0000-0000-0000-000000000000'::uuid
                    AND isfinite(terminal_at) AND terminal_at >= issued_at
                    AND kind IN ('superseded','stars','skip','revoked')
                    AND (kind NOT IN ('stars','skip') OR terminal_at < expires_at)
                    AND ((kind = 'superseded' AND successor_invitation_id IS NOT NULL
                              AND successor_invitation_id <> invitation_id
                              AND successor_invitation_id <> '00000000-0000-0000-0000-000000000000'::uuid)
                         OR (kind <> 'superseded' AND successor_invitation_id IS NULL))),
                CONSTRAINT uq_feedback_terminal_request UNIQUE (tenant_id, grant_id, request_id),
                CONSTRAINT ak_feedback_terminal_decision
                    UNIQUE (tenant_id, grant_id, invitation_id, kind, request_id, terminal_at),
                CONSTRAINT ak_feedback_terminal_replacement
                    UNIQUE (tenant_id, grant_id, invitation_id, revision, kind,
                        successor_invitation_id, successor_revision, request_id, terminal_at),
                CONSTRAINT fk_feedback_terminal_invitation
                    FOREIGN KEY (tenant_id, grant_id, invitation_id, revision, issued_at, expires_at)
                    REFERENCES portal.feedback_invitation
                        (tenant_id, grant_id, invitation_id, revision, issued_at, expires_at)
                    ON UPDATE NO ACTION ON DELETE RESTRICT,
                CONSTRAINT fk_feedback_terminal_successor
                    FOREIGN KEY (tenant_id, grant_id, successor_invitation_id, successor_revision,
                        invitation_id, revision, request_id, terminal_at)
                    REFERENCES portal.feedback_invitation
                        (tenant_id, grant_id, invitation_id, revision, predecessor_invitation_id,
                            predecessor_revision, issue_request_id, issued_at)
                    ON UPDATE NO ACTION ON DELETE RESTRICT DEFERRABLE INITIALLY DEFERRED
            );

            -- A later revision and the predecessor's superseded claim must
            -- reciprocate with exact successor ID, revision, request and
            -- issuance time. Only the first revision has nullable linkage.
            ALTER TABLE portal.feedback_invitation
                ADD CONSTRAINT fk_feedback_invitation_replacement
                    FOREIGN KEY (tenant_id, grant_id, predecessor_invitation_id, predecessor_revision,
                        predecessor_kind, invitation_id, revision, issue_request_id, issued_at)
                    REFERENCES portal.feedback_terminal_claim
                        (tenant_id, grant_id, invitation_id, revision, kind, successor_invitation_id,
                            successor_revision, request_id, terminal_at)
                    ON UPDATE NO ACTION ON DELETE RESTRICT DEFERRABLE INITIALLY DEFERRED;

            ALTER TABLE portal.feedback_receipt
                ADD CONSTRAINT ak_feedback_receipt_decision
                    UNIQUE (tenant_id, grant_id, invitation_id, outcome, request_id, recorded_at),
                ADD CONSTRAINT fk_feedback_receipt_terminal
                    FOREIGN KEY (tenant_id, grant_id, invitation_id, outcome, request_id, recorded_at)
                    REFERENCES portal.feedback_terminal_claim
                        (tenant_id, grant_id, invitation_id, kind, request_id, terminal_at)
                    ON UPDATE NO ACTION ON DELETE RESTRICT DEFERRABLE INITIALLY DEFERRED;
            ALTER TABLE portal.feedback_terminal_claim
                ADD CONSTRAINT fk_feedback_terminal_receipt
                    FOREIGN KEY (tenant_id, grant_id, receipt_invitation_id, kind, request_id, terminal_at)
                    REFERENCES portal.feedback_receipt
                        (tenant_id, grant_id, invitation_id, outcome, request_id, recorded_at)
                    ON UPDATE NO ACTION ON DELETE RESTRICT DEFERRABLE INITIALLY DEFERRED;

            -- A later revoke of an already consumed link is an append-only
            -- annotation: it references the original stars/skip claim, never
            -- creates a competing decision or changes the earlier receipt.
            ALTER TABLE portal.feedback_revocation
                ADD COLUMN request_id uuid NOT NULL,
                ADD COLUMN claim_kind text NOT NULL,
                ADD COLUMN claim_request_id uuid NOT NULL,
                ADD COLUMN claim_at timestamptz NOT NULL,
                ADD CONSTRAINT ck_feedback_revocation_terminal CHECK (
                    request_id <> '00000000-0000-0000-0000-000000000000'::uuid
                    AND claim_request_id <> '00000000-0000-0000-0000-000000000000'::uuid
                    AND isfinite(claim_at) AND revoked_at >= claim_at
                    AND ((claim_kind = 'revoked' AND request_id = claim_request_id AND revoked_at = claim_at)
                         OR (claim_kind IN ('stars','skip') AND request_id <> claim_request_id))),
                ADD CONSTRAINT uq_feedback_revocation_request UNIQUE (tenant_id, grant_id, request_id),
                ADD CONSTRAINT ak_feedback_revocation_decision
                    UNIQUE (tenant_id, grant_id, invitation_id, claim_kind, claim_request_id, claim_at),
                ADD CONSTRAINT fk_feedback_revocation_terminal
                    FOREIGN KEY (tenant_id, grant_id, invitation_id, claim_kind, claim_request_id, claim_at)
                    REFERENCES portal.feedback_terminal_claim
                        (tenant_id, grant_id, invitation_id, kind, request_id, terminal_at)
                    ON UPDATE NO ACTION ON DELETE RESTRICT DEFERRABLE INITIALLY DEFERRED;
            ALTER TABLE portal.feedback_terminal_claim
                ADD CONSTRAINT fk_feedback_terminal_revocation
                    FOREIGN KEY (tenant_id, grant_id, revocation_invitation_id, kind, request_id, terminal_at)
                    REFERENCES portal.feedback_revocation
                        (tenant_id, grant_id, invitation_id, claim_kind, claim_request_id, claim_at)
                    ON UPDATE NO ACTION ON DELETE RESTRICT DEFERRABLE INITIALLY DEFERRED;

            -- No new access to ANY private feedback history. Reject unexpected
            -- table/column grants; never silently revoke other principals.
            DO $acl$
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM pg_catalog.pg_class c
                    CROSS JOIN LATERAL pg_catalog.aclexplode(
                        CASE WHEN cardinality(c.relacl) > 0 THEN c.relacl ELSE NULL::aclitem[] END) a
                    WHERE c.relnamespace = 'portal'::regnamespace
                      AND c.relname IN ('feedback_release_gate','feedback_invitation','feedback_receipt',
                                         'feedback_revocation','feedback_terminal_claim')
                      AND (a.grantee <> c.relowner OR a.grantor <> c.relowner)
                ) OR EXISTS (
                    SELECT 1 FROM pg_catalog.pg_attribute a
                    JOIN pg_catalog.pg_class c ON c.oid = a.attrelid
                    CROSS JOIN LATERAL pg_catalog.aclexplode(
                        CASE WHEN cardinality(a.attacl) > 0 THEN a.attacl ELSE NULL::aclitem[] END) x
                    WHERE c.relnamespace = 'portal'::regnamespace
                      AND c.relname IN ('feedback_release_gate','feedback_invitation','feedback_receipt',
                                         'feedback_revocation','feedback_terminal_claim')
                      AND a.attnum > 0 AND NOT a.attisdropped
                      AND (x.grantee <> c.relowner OR x.grantor <> c.relowner)
                ) THEN
                    RAISE EXCEPTION 'Unexpected private feedback revision privileges';
                END IF;
            END; $acl$;
            REVOKE ALL ON portal.feedback_terminal_claim FROM PUBLIC, craftos_host_runtime;
            ALTER TABLE portal.feedback_terminal_claim ENABLE ROW LEVEL SECURITY;
            ALTER TABLE portal.feedback_terminal_claim FORCE ROW LEVEL SECURITY;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        throw new NotSupportedException("Feedback revision history requires a reviewed preservation migration.");
    }
}

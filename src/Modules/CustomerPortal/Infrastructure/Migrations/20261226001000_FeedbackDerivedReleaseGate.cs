using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CraftOS.CustomerPortal.Migrations;

// Inactive structural stage only. The derived boolean adds no independent
// information to the authorized case_grant row; revoked_at already records it.
// No runtime policy, permission, endpoint, invitation revision or issuance.
[DbContext(typeof(CustomerPortalDbContext))]
[Migration("20261226001000_FeedbackDerivedReleaseGate")]
public sealed class FeedbackDerivedReleaseGate : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE portal.case_grant
                ADD COLUMN feedback_release_active boolean
                    GENERATED ALWAYS AS (revoked_at IS NULL) STORED NOT NULL,
                ADD CONSTRAINT ak_feedback_release_active_scope
                    UNIQUE (tenant_id, id, company_id, customer_id, order_id, feedback_release_active);

            CREATE TABLE portal.feedback_release_gate (
                tenant_id uuid NOT NULL, grant_id uuid NOT NULL, company_id uuid NOT NULL,
                customer_id uuid NOT NULL, order_id uuid NOT NULL, active boolean NOT NULL,
                PRIMARY KEY (tenant_id, grant_id, company_id, customer_id, order_id),
                CONSTRAINT fk_feedback_gate_release FOREIGN KEY
                    (tenant_id, grant_id, company_id, customer_id, order_id, active)
                    REFERENCES portal.case_grant
                        (tenant_id, id, company_id, customer_id, order_id, feedback_release_active)
                    ON UPDATE CASCADE ON DELETE RESTRICT
            );

            -- Normal predecessor profile requires empty private feedback tables.
            -- A validated constraint refuses an unexpected populated predecessor;
            -- do not infer/backfill gate state or rewrite invitation history.
            -- The original exact grant FK remains. Gate history binding excludes
            -- the derived active bit so a revoke does not rewrite an invitation.
            ALTER TABLE portal.feedback_invitation ADD CONSTRAINT fk_feedback_invitation_gate
                FOREIGN KEY (tenant_id, grant_id, company_id, customer_id, order_id)
                REFERENCES portal.feedback_release_gate
                    (tenant_id, grant_id, company_id, customer_id, order_id)
                ON UPDATE NO ACTION ON DELETE RESTRICT;

            DO $acl$
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM pg_catalog.pg_class c
                    CROSS JOIN LATERAL pg_catalog.aclexplode(
                        CASE WHEN cardinality(c.relacl) > 0 THEN c.relacl ELSE NULL::aclitem[] END) a
                    WHERE c.oid = 'portal.feedback_release_gate'::regclass
                      AND (a.grantee <> c.relowner OR a.grantor <> c.relowner)
                ) OR EXISTS (
                    SELECT 1 FROM pg_catalog.pg_attribute a
                    JOIN pg_catalog.pg_class c ON c.oid = a.attrelid
                    CROSS JOIN LATERAL pg_catalog.aclexplode(
                        CASE WHEN cardinality(a.attacl) > 0 THEN a.attacl ELSE NULL::aclitem[] END) x
                    WHERE c.oid = 'portal.feedback_release_gate'::regclass
                      AND a.attnum > 0 AND NOT a.attisdropped
                      AND (x.grantee <> c.relowner OR x.grantor <> c.relowner)
                ) THEN
                    RAISE EXCEPTION 'Unexpected private feedback gate default privileges';
                END IF;
            END; $acl$;
            REVOKE ALL ON portal.feedback_release_gate FROM PUBLIC, craftos_host_runtime;
            ALTER TABLE portal.feedback_release_gate ENABLE ROW LEVEL SECURITY;
            ALTER TABLE portal.feedback_release_gate FORCE ROW LEVEL SECURITY;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        throw new NotSupportedException("Feedback release gate requires a reviewed preservation migration.");
    }
}

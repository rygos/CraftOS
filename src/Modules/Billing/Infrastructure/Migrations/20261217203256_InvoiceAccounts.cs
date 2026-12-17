using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InvoiceAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "payment_activity",
                schema: "billing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    channel = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    reference = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    intent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    request_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    content = table.Column<string>(type: "character varying(65536)", maxLength: 65536, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payment_activity", x => new { x.tenant_id, x.company_id, x.invoice_id, x.revision });
                    table.UniqueConstraint("uk_payment_event", x => new { x.tenant_id, x.company_id, x.invoice_id, x.id });
                    table.CheckConstraint("ck_payment_event", "revision >= 1 AND length(content) > 2 AND request_digest ~ '^[0-9A-F]{64}$' AND kind IN ('terms','schedule','hold','release','simulate','intent','pending','declined','receipt','remind') AND ((kind = 'receipt') = (reference IS NOT NULL)) AND ((kind IN ('pending','declined') OR (kind = 'receipt' AND channel <> 'bank')) = (intent_id IS NOT NULL)) AND ((request_id IS NULL) = (intent_id IS NOT NULL)) AND ((kind IN ('intent','pending','declined','receipt')) = (channel IS NOT NULL)) AND (channel IS NULL OR channel IN ('bank','online','till')) AND (channel <> 'bank' OR kind = 'receipt')");
                    table.ForeignKey(
                        name: "fk_payment_intent",
                        columns: x => new { x.tenant_id, x.company_id, x.invoice_id, x.intent_id },
                        principalSchema: "billing",
                        principalTable: "payment_activity",
                        principalColumns: new[] { "tenant_id", "company_id", "invoice_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_payment_invoice",
                        columns: x => new { x.tenant_id, x.company_id, x.invoice_id },
                        principalSchema: "billing",
                        principalTable: "issued_invoice",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_payment_command",
                schema: "billing",
                table: "payment_activity",
                columns: new[] { "tenant_id", "company_id", "request_id" },
                unique: true,
                filter: "request_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_payment_receipt",
                schema: "billing",
                table: "payment_activity",
                columns: new[] { "tenant_id", "company_id", "channel", "reference" },
                unique: true,
                filter: "reference IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_payment_result",
                schema: "billing",
                table: "payment_activity",
                columns: new[] { "tenant_id", "company_id", "invoice_id", "intent_id" },
                unique: true,
                filter: "intent_id IS NOT NULL AND kind IN ('declined','receipt')");

            migrationBuilder.Sql("""
                ALTER POLICY authorized_read ON billing.invoice_step TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.read','billing.rules','billing.verify','billing.draft','billing.edit','billing.submit',
                        'billing.approve','billing.reject','billing.issue','billing.pause','billing.resume','billing.run','billing.dispatch',
                        'billing.cancel','billing.replace','billing.withdraw',
                        'billing.terms','billing.schedule','billing.hold','billing.release','billing.simulate','billing.collect','billing.connect','billing.remind'));
                ALTER POLICY authorized_read ON billing.issued_invoice TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.read','billing.rules','billing.verify','billing.draft','billing.edit','billing.submit',
                        'billing.approve','billing.reject','billing.issue','billing.pause','billing.resume','billing.run','billing.dispatch',
                        'billing.cancel','billing.replace','billing.withdraw','billing.payment','billing.format',
                        'billing.terms','billing.schedule','billing.hold','billing.release','billing.simulate','billing.collect','billing.connect','billing.remind'));
                ALTER POLICY authorized_read ON billing.recipient_route TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.read','billing.rules','billing.verify','billing.draft','billing.edit','billing.submit',
                        'billing.approve','billing.reject','billing.issue','billing.pause','billing.resume','billing.run','billing.dispatch',
                        'billing.remind'));
                ALTER POLICY authorized_read ON billing.payment_entry TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.read','billing.draft','billing.edit',
                        'billing.submit','billing.approve','billing.issue','billing.payment',
                        'billing.collect'));

                GRANT SELECT, INSERT ON billing.payment_activity TO craftos_host_runtime;
                ALTER TABLE billing.payment_activity ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.payment_activity FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON billing.payment_activity AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON billing.payment_activity FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.read','billing.cancel','billing.payment',
                        'billing.terms','billing.schedule','billing.hold','billing.release','billing.simulate','billing.collect','billing.connect','billing.remind'));
                CREATE POLICY authorized_append ON billing.payment_activity FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND ((current_setting('craftos.operation', true) = 'billing.' || kind AND kind IN ('schedule','terms','hold','release','simulate','remind'))
                         OR (current_setting('craftos.operation', true) = 'billing.collect' AND kind = 'receipt' AND channel = 'bank')
                         OR (current_setting('craftos.operation', true) = 'billing.connect' AND kind IN ('pending','declined','intent','receipt')
                            AND channel IN ('online','till'))));

                CREATE FUNCTION billing.account_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN billing.electronic_grants_ok() AND (
                    SELECT count(*) = 1 AND bool_and(
                        c.relowner = to_regrole('craftos_billing_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'billing'::regnamespace
                        AND c.relname IN ('payment_activity'));
                REVOKE ALL ON FUNCTION billing.account_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION billing.account_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION billing.account_grants_ok();
                ALTER POLICY authorized_read ON billing.invoice_step TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.read','billing.rules','billing.verify','billing.draft','billing.edit','billing.submit',
                        'billing.approve','billing.reject','billing.issue','billing.pause','billing.resume','billing.run','billing.dispatch',
                        'billing.cancel','billing.replace','billing.withdraw'));
                ALTER POLICY authorized_read ON billing.issued_invoice TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.read','billing.rules','billing.verify','billing.draft','billing.edit','billing.submit',
                        'billing.approve','billing.reject','billing.issue','billing.pause','billing.resume','billing.run','billing.dispatch',
                        'billing.cancel','billing.replace','billing.withdraw','billing.payment','billing.format'));
                ALTER POLICY authorized_read ON billing.recipient_route TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.read','billing.rules','billing.verify','billing.draft','billing.edit','billing.submit',
                        'billing.approve','billing.reject','billing.issue','billing.pause','billing.resume','billing.run','billing.dispatch'));
                ALTER POLICY authorized_read ON billing.payment_entry TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.read','billing.draft','billing.edit',
                        'billing.submit','billing.approve','billing.issue','billing.payment'));
                """);
            migrationBuilder.DropTable(
                name: "payment_activity",
                schema: "billing");
        }
    }
}

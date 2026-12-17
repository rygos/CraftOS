using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InvoiceLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "billing");

            migrationBuilder.CreateTable(
                name: "company_rule",
                schema: "billing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    effective = table.Column<DateOnly>(type: "date", nullable: false),
                    content = table.Column<string>(type: "character varying(65536)", maxLength: 65536, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billing_rule", x => new { x.tenant_id, x.company_id, x.revision });
                    table.CheckConstraint("ck_billing_rule", "revision >= 1 AND length(content) > 2");
                });

            migrationBuilder.CreateTable(
                name: "invoice_step",
                schema: "billing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    content = table.Column<string>(type: "character varying(2097152)", maxLength: 2097152, nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billing_step", x => new { x.tenant_id, x.company_id, x.file_id, x.revision });
                    table.CheckConstraint("ck_billing_action", "kind IN ('draft','edit','submit','approve','reject','issue','pause','resume') AND status IN ('draft','submitted','approved','rejected','issued','active','paused')");
                    table.CheckConstraint("ck_billing_step", "revision >= 1 AND length(content) > 2 AND digest ~ '^[0-9A-F]{64}$' AND (request_id IS NOT NULL) = (revision = 1)");
                });

            migrationBuilder.CreateTable(
                name: "recipient_route",
                schema: "billing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    content = table.Column<string>(type: "character varying(65536)", maxLength: 65536, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billing_route", x => new { x.tenant_id, x.company_id, x.customer_id, x.revision });
                    table.CheckConstraint("ck_billing_route", "revision >= 1 AND length(content) > 2");
                });

            migrationBuilder.CreateTable(
                name: "issued_invoice",
                schema: "billing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purpose = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    service_date = table.Column<DateOnly>(type: "date", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false),
                    number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    content = table.Column<string>(type: "character varying(2097152)", maxLength: 2097152, nullable: false),
                    format = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    original = table.Column<byte[]>(type: "bytea", nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_issued_invoice", x => new { x.tenant_id, x.company_id, x.id });
                    table.CheckConstraint("ck_billing_original", "sequence > 0 AND length(content) > 2 AND digest ~ '^[0-9A-F]{64}$' AND octet_length(original) BETWEEN 1 AND 8388608 AND format IN ('pdf','ubl')");
                    table.CheckConstraint("ck_billing_purpose", "purpose IN ('standard','recurring')");
                    table.ForeignKey(
                        name: "fk_billing_basis",
                        columns: x => new { x.tenant_id, x.company_id, x.file_id, x.revision },
                        principalSchema: "billing",
                        principalTable: "invoice_step",
                        principalColumns: new[] { "tenant_id", "company_id", "file_id", "revision" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dispatch_attempt",
                schema: "billing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    attempt = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billing_dispatch", x => new { x.tenant_id, x.company_id, x.invoice_id, x.attempt });
                    table.CheckConstraint("ck_billing_dispatch", "attempt >= 1 AND status IN ('received','unavailable','route_changed','receipt_pending')");
                    table.ForeignKey(
                        name: "fk_billing_dispatch",
                        columns: x => new { x.tenant_id, x.company_id, x.invoice_id },
                        principalSchema: "billing",
                        principalTable: "issued_invoice",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "test_envelope",
                schema: "billing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    receipt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    destination = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    original = table.Column<byte[]>(type: "bytea", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_test_envelope", x => new { x.tenant_id, x.company_id, x.invoice_id });
                    table.CheckConstraint("ck_test_envelope", "digest ~ '^[0-9A-F]{64}$' AND octet_length(original) BETWEEN 1 AND 8388608 AND channel IN ('test-pdf','test-ubl','test-bund')");
                    table.ForeignKey(
                        name: "fk_test_envelope",
                        columns: x => new { x.tenant_id, x.company_id, x.invoice_id },
                        principalSchema: "billing",
                        principalTable: "issued_invoice",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_billing_confirmation",
                schema: "billing",
                table: "dispatch_attempt",
                columns: new[] { "tenant_id", "company_id", "invoice_id" },
                unique: true,
                filter: "status = 'received'");

            migrationBuilder.CreateIndex(
                name: "ix_billing_order",
                schema: "billing",
                table: "invoice_step",
                columns: new[] { "tenant_id", "company_id", "order_id", "revision" });

            migrationBuilder.CreateIndex(
                name: "ux_billing_request",
                schema: "billing",
                table: "invoice_step",
                columns: new[] { "tenant_id", "company_id", "actor_id", "request_id" },
                unique: true,
                filter: "request_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_issued_invoice_tenant_id_company_id_file_id_revision",
                schema: "billing",
                table: "issued_invoice",
                columns: new[] { "tenant_id", "company_id", "file_id", "revision" });

            migrationBuilder.CreateIndex(
                name: "ux_billing_cycle",
                schema: "billing",
                table: "issued_invoice",
                columns: new[] { "tenant_id", "company_id", "order_id", "service_date" },
                unique: true,
                filter: "purpose = 'recurring'");

            migrationBuilder.CreateIndex(
                name: "ux_billing_number",
                schema: "billing",
                table: "issued_invoice",
                columns: new[] { "tenant_id", "company_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_billing_sequence",
                schema: "billing",
                table: "issued_invoice",
                columns: new[] { "tenant_id", "company_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_billing_standard",
                schema: "billing",
                table: "issued_invoice",
                columns: new[] { "tenant_id", "company_id", "order_id" },
                unique: true,
                filter: "purpose = 'standard'");

            migrationBuilder.CreateIndex(
                name: "ux_billing_receipt",
                schema: "billing",
                table: "test_envelope",
                columns: new[] { "tenant_id", "company_id", "receipt_id" },
                unique: true);

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON billing.company_rule TO craftos_host_runtime;
                ALTER TABLE billing.company_rule ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.company_rule FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON billing.company_rule AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON billing.company_rule FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.read','billing.rules','billing.verify','billing.draft','billing.edit','billing.submit',
                        'billing.approve','billing.reject','billing.issue','billing.pause','billing.resume','billing.run','billing.dispatch'));
                CREATE POLICY authorized_append ON billing.company_rule FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('billing.rules'));
                GRANT SELECT, INSERT ON billing.recipient_route TO craftos_host_runtime;
                ALTER TABLE billing.recipient_route ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.recipient_route FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON billing.recipient_route AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON billing.recipient_route FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.read','billing.rules','billing.verify','billing.draft','billing.edit','billing.submit',
                        'billing.approve','billing.reject','billing.issue','billing.pause','billing.resume','billing.run','billing.dispatch'));
                CREATE POLICY authorized_append ON billing.recipient_route FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('billing.verify'));
                GRANT SELECT, INSERT ON billing.invoice_step TO craftos_host_runtime;
                ALTER TABLE billing.invoice_step ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.invoice_step FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON billing.invoice_step AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON billing.invoice_step FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.read','billing.rules','billing.verify','billing.draft','billing.edit','billing.submit',
                        'billing.approve','billing.reject','billing.issue','billing.pause','billing.resume','billing.run','billing.dispatch'));
                CREATE POLICY authorized_append ON billing.invoice_step FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('billing.draft','billing.edit','billing.submit','billing.approve','billing.reject','billing.issue','billing.pause','billing.resume')
                       AND current_setting('craftos.operation', true) = 'billing.' || kind);
                GRANT SELECT, INSERT ON billing.issued_invoice TO craftos_host_runtime;
                ALTER TABLE billing.issued_invoice ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.issued_invoice FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON billing.issued_invoice AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON billing.issued_invoice FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.read','billing.rules','billing.verify','billing.draft','billing.edit','billing.submit',
                        'billing.approve','billing.reject','billing.issue','billing.pause','billing.resume','billing.run','billing.dispatch'));
                CREATE POLICY authorized_append ON billing.issued_invoice FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('billing.issue','billing.run')
                       AND ((current_setting('craftos.operation', true) = 'billing.issue' AND purpose = 'standard') OR
                            (current_setting('craftos.operation', true) = 'billing.run' AND purpose = 'recurring')));
                GRANT SELECT, INSERT ON billing.dispatch_attempt TO craftos_host_runtime;
                ALTER TABLE billing.dispatch_attempt ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.dispatch_attempt FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON billing.dispatch_attempt AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON billing.dispatch_attempt FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.read','billing.rules','billing.verify','billing.draft','billing.edit','billing.submit',
                        'billing.approve','billing.reject','billing.issue','billing.pause','billing.resume','billing.run','billing.dispatch'));
                CREATE POLICY authorized_append ON billing.dispatch_attempt FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('billing.dispatch'));
                GRANT SELECT, INSERT ON billing.test_envelope TO craftos_host_runtime;
                ALTER TABLE billing.test_envelope ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.test_envelope FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON billing.test_envelope AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON billing.test_envelope FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.read','billing.rules','billing.verify','billing.draft','billing.edit','billing.submit',
                        'billing.approve','billing.reject','billing.issue','billing.pause','billing.resume','billing.run','billing.dispatch'));
                CREATE POLICY authorized_append ON billing.test_envelope FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('billing.dispatch'));

                CREATE FUNCTION billing.invoice_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 6 AND bool_and(
                        c.relowner = to_regrole('craftos_billing_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'billing'::regnamespace
                        AND c.relname IN ('company_rule', 'recipient_route', 'invoice_step', 'issued_invoice', 'dispatch_attempt', 'test_envelope'))
                    AND NOT has_schema_privilege('craftos_host_runtime', 'billing', 'CREATE')
                    AND (SELECT count(*) = 3 FROM pg_constraint k WHERE k.connamespace = 'billing'::regnamespace
                        AND k.contype = 'f' AND k.convalidated AND k.conname IN ('fk_billing_basis','fk_billing_dispatch','fk_test_envelope'));
                REVOKE ALL ON FUNCTION billing.invoice_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION billing.invoice_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION billing.invoice_grants_ok();
                """);
            migrationBuilder.DropTable(
                name: "company_rule",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "dispatch_attempt",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "recipient_route",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "test_envelope",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "issued_invoice",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "invoice_step",
                schema: "billing");
        }
    }
}

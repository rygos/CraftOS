using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ElectronicInvoices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "electronic_copy",
                schema: "billing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    profile = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    xml_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    original = table.Column<byte[]>(type: "bytea", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billing_copy", x => new { x.tenant_id, x.company_id, x.invoice_id });
                    table.CheckConstraint("ck_billing_copy", "profile = 'zugferd-2.5.2-en16931' AND digest ~ '^[0-9A-F]{64}$' AND xml_digest ~ '^[0-9A-F]{64}$' AND octet_length(original) BETWEEN 8 AND 3000000");
                    table.ForeignKey(
                        name: "fk_billing_copy",
                        columns: x => new { x.tenant_id, x.company_id, x.invoice_id },
                        principalSchema: "billing",
                        principalTable: "issued_invoice",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "incoming_invoice",
                schema: "billing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    format = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reason = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    business_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    number = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    seller = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    payable = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    xml_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    original = table.Column<byte[]>(type: "bytea", nullable: false),
                    content = table.Column<string>(type: "character varying(4194304)", maxLength: 4194304, nullable: false),
                    rules = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billing_incoming", x => new { x.tenant_id, x.company_id, x.id });
                    table.UniqueConstraint("ak_billing_incoming_status", x => new { x.tenant_id, x.company_id, x.id, x.status, x.digest });
                    table.CheckConstraint("ck_billing_incoming_file", "digest ~ '^[0-9A-F]{64}$' AND length(content) > 2 AND (xml_digest IS NULL OR xml_digest ~ '^[0-9A-F]{64}$') AND ((format = 'ubl' AND octet_length(original) BETWEEN 8 AND 524288) OR (format = 'zugferd' AND octet_length(original) BETWEEN 8 AND 4194304))");
                    table.CheckConstraint("ck_billing_incoming_status", "(status = 'checked' AND reason = 'complete' AND business_key IS NOT NULL AND business_key ~ '^[0-9A-F]{64}$' AND number IS NOT NULL AND seller IS NOT NULL AND payable IS NOT NULL AND xml_digest IS NOT NULL) OR (status = 'rejected' AND reason <> 'complete' AND business_key IS NULL AND number IS NULL AND seller IS NULL AND payable IS NULL)");
                });

            migrationBuilder.CreateTable(
                name: "purchase_handoff",
                schema: "billing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    incoming_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    content = table.Column<string>(type: "character varying(8192)", maxLength: 8192, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billing_handoff", x => new { x.tenant_id, x.company_id, x.id });
                    table.CheckConstraint("ck_billing_handoff", "status = 'checked' AND length(content) > 2");
                    table.ForeignKey(
                        name: "fk_billing_transfer",
                        columns: x => new { x.tenant_id, x.company_id, x.incoming_id, x.status, x.digest },
                        principalSchema: "billing",
                        principalTable: "incoming_invoice",
                        principalColumns: new[] { "tenant_id", "company_id", "id", "status", "digest" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_billing_file",
                schema: "billing",
                table: "incoming_invoice",
                columns: new[] { "tenant_id", "company_id", "digest" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_billing_supplier_number",
                schema: "billing",
                table: "incoming_invoice",
                columns: new[] { "tenant_id", "company_id", "business_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_handoff_tenant_id_company_id_incoming_id_status_di~",
                schema: "billing",
                table: "purchase_handoff",
                columns: new[] { "tenant_id", "company_id", "incoming_id", "status", "digest" });

            migrationBuilder.CreateIndex(
                name: "ux_billing_transfer",
                schema: "billing",
                table: "purchase_handoff",
                columns: new[] { "tenant_id", "company_id", "incoming_id" },
                unique: true);

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON billing.electronic_copy TO craftos_host_runtime;
                ALTER TABLE billing.electronic_copy ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.electronic_copy FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON billing.electronic_copy AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON billing.electronic_copy FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.read','billing.dispatch','billing.format'));
                CREATE POLICY authorized_append ON billing.electronic_copy FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) = 'billing.format');
                GRANT SELECT, INSERT ON billing.incoming_invoice TO craftos_host_runtime;
                ALTER TABLE billing.incoming_invoice ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.incoming_invoice FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON billing.incoming_invoice AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON billing.incoming_invoice FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.incoming','billing.archive','billing.receive','billing.transfer'));
                CREATE POLICY authorized_append ON billing.incoming_invoice FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) = 'billing.receive');
                GRANT SELECT, INSERT ON billing.purchase_handoff TO craftos_host_runtime;
                ALTER TABLE billing.purchase_handoff ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.purchase_handoff FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON billing.purchase_handoff AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON billing.purchase_handoff FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.incoming','billing.receive','billing.transfer','billing.purchases'));
                CREATE POLICY authorized_append ON billing.purchase_handoff FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) = 'billing.transfer');

                CREATE FUNCTION billing.electronic_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN billing.payment_grants_ok() AND (
                    SELECT count(*) = 3 AND bool_and(
                        c.relowner = to_regrole('craftos_billing_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'billing'::regnamespace
                        AND c.relname IN ('electronic_copy', 'incoming_invoice', 'purchase_handoff'))
                    ;
                REVOKE ALL ON FUNCTION billing.electronic_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION billing.electronic_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION billing.electronic_grants_ok();
                """);
            migrationBuilder.DropTable(
                name: "electronic_copy",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "purchase_handoff",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "incoming_invoice",
                schema: "billing");
        }
    }
}

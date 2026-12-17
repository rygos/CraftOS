using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ProgressInvoices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_issued_invoice_tenant_id_company_id_file_id_revision",
                schema: "billing",
                table: "issued_invoice");

            migrationBuilder.DropCheckConstraint(
                name: "ck_billing_purpose",
                schema: "billing",
                table: "issued_invoice");

            migrationBuilder.CreateTable(
                name: "payment_entry",
                schema: "billing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    paid_on = table.Column<DateOnly>(type: "date", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billing_payment", x => new { x.tenant_id, x.company_id, x.id });
                    table.CheckConstraint("ck_billing_payment", "amount > 0 AND amount <> 'NaN'::numeric AND length(reference) BETWEEN 1 AND 80 AND digest ~ '^[0-9A-F]{64}$' AND paid_on BETWEEN DATE '2000-01-01' AND DATE '2199-12-31'");
                    table.ForeignKey(
                        name: "fk_billing_payment",
                        columns: x => new { x.tenant_id, x.company_id, x.invoice_id },
                        principalSchema: "billing",
                        principalTable: "issued_invoice",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_billing_ends",
                schema: "billing",
                table: "issued_invoice",
                columns: new[] { "tenant_id", "company_id", "order_id", "purpose" },
                unique: true,
                filter: "purpose IN ('advance','final')");

            migrationBuilder.CreateIndex(
                name: "ux_billing_issue_version",
                schema: "billing",
                table: "issued_invoice",
                columns: new[] { "tenant_id", "company_id", "file_id", "revision" },
                unique: true,
                filter: "purpose <> 'recurring'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_billing_purpose",
                schema: "billing",
                table: "issued_invoice",
                sql: "purpose IN ('standard','recurring','advance','instalment','partial','final')");

            migrationBuilder.CreateIndex(
                name: "IX_payment_entry_tenant_id_company_id_invoice_id",
                schema: "billing",
                table: "payment_entry",
                columns: new[] { "tenant_id", "company_id", "invoice_id" });

            migrationBuilder.CreateIndex(
                name: "ux_billing_payment_ref",
                schema: "billing",
                table: "payment_entry",
                columns: new[] { "tenant_id", "company_id", "reference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_billing_payment_request",
                schema: "billing",
                table: "payment_entry",
                columns: new[] { "tenant_id", "company_id", "request_id" },
                unique: true);

            migrationBuilder.Sql("""
                ALTER POLICY authorized_read ON billing.issued_invoice TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.read','billing.rules','billing.verify','billing.draft','billing.edit','billing.submit',
                        'billing.approve','billing.reject','billing.issue','billing.pause','billing.resume','billing.run','billing.dispatch','billing.payment'));
                ALTER POLICY authorized_append ON billing.issued_invoice TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('billing.issue','billing.run')
                       AND ((current_setting('craftos.operation', true) = 'billing.issue' AND purpose IN ('standard','advance','instalment','partial','final')) OR
                            (current_setting('craftos.operation', true) = 'billing.run' AND purpose = 'recurring')));
                GRANT SELECT, INSERT ON billing.payment_entry TO craftos_host_runtime;
                ALTER TABLE billing.payment_entry ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.payment_entry FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON billing.payment_entry AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON billing.payment_entry FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.read','billing.draft','billing.edit',
                        'billing.submit','billing.approve','billing.issue','billing.payment'));
                CREATE POLICY authorized_append ON billing.payment_entry FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) = 'billing.payment');

                CREATE FUNCTION billing.payment_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN billing.invoice_grants_ok() AND (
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
                        AND c.relname IN ('payment_entry'))
                    ;
                REVOKE ALL ON FUNCTION billing.payment_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION billing.payment_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION billing.payment_grants_ok();
                ALTER POLICY authorized_read ON billing.issued_invoice TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.read','billing.rules','billing.verify','billing.draft','billing.edit','billing.submit',
                        'billing.approve','billing.reject','billing.issue','billing.pause','billing.resume','billing.run','billing.dispatch'));
                ALTER POLICY authorized_append ON billing.issued_invoice TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('billing.issue','billing.run')
                       AND ((current_setting('craftos.operation', true) = 'billing.issue' AND purpose = 'standard') OR
                            (current_setting('craftos.operation', true) = 'billing.run' AND purpose = 'recurring')));
                """);
            migrationBuilder.DropTable(
                name: "payment_entry",
                schema: "billing");

            migrationBuilder.DropIndex(
                name: "ux_billing_ends",
                schema: "billing",
                table: "issued_invoice");

            migrationBuilder.DropIndex(
                name: "ux_billing_issue_version",
                schema: "billing",
                table: "issued_invoice");

            migrationBuilder.DropCheckConstraint(
                name: "ck_billing_purpose",
                schema: "billing",
                table: "issued_invoice");

            migrationBuilder.CreateIndex(
                name: "IX_issued_invoice_tenant_id_company_id_file_id_revision",
                schema: "billing",
                table: "issued_invoice",
                columns: new[] { "tenant_id", "company_id", "file_id", "revision" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_billing_purpose",
                schema: "billing",
                table: "issued_invoice",
                sql: "purpose IN ('standard','recurring')");
        }
    }
}

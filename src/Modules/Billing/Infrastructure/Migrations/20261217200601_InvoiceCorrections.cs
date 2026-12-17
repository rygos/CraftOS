using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InvoiceCorrections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_billing_purpose",
                schema: "billing",
                table: "issued_invoice");

            migrationBuilder.DropCheckConstraint(
                name: "ck_billing_action",
                schema: "billing",
                table: "invoice_step");

            migrationBuilder.AddColumn<Guid>(
                name: "source_id",
                schema: "billing",
                table: "issued_invoice",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "uk_billing_file_original",
                schema: "billing",
                table: "issued_invoice",
                columns: new[] { "tenant_id", "company_id", "file_id", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_billing_correction",
                schema: "billing",
                table: "issued_invoice",
                columns: new[] { "tenant_id", "company_id", "file_id", "source_id", "purpose" },
                unique: true,
                filter: "source_id IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_billing_purpose",
                schema: "billing",
                table: "issued_invoice",
                sql: "purpose IN ('standard','recurring','advance','instalment','partial','final','cancellation','replacement') AND ((purpose IN ('cancellation','replacement')) = (source_id IS NOT NULL)) AND source_id IS DISTINCT FROM id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_billing_action",
                schema: "billing",
                table: "invoice_step",
                sql: "kind IN ('draft','edit','submit','approve','reject','issue','pause','resume','cancel','replace','withdraw') AND status IN ('draft','submitted','approved','rejected','issued','active','paused','cancelled')");

            migrationBuilder.AddForeignKey(
                name: "fk_billing_correction",
                schema: "billing",
                table: "issued_invoice",
                columns: new[] { "tenant_id", "company_id", "file_id", "source_id" },
                principalSchema: "billing",
                principalTable: "issued_invoice",
                principalColumns: new[] { "tenant_id", "company_id", "file_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                ALTER POLICY authorized_read ON billing.invoice_step TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.read','billing.rules','billing.verify','billing.draft','billing.edit','billing.submit',
                        'billing.approve','billing.reject','billing.issue','billing.pause','billing.resume','billing.run','billing.dispatch',
                        'billing.cancel','billing.replace','billing.withdraw'));
                ALTER POLICY authorized_append ON billing.invoice_step TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('billing.draft','billing.edit','billing.submit','billing.approve','billing.reject','billing.issue','billing.pause','billing.resume',
                        'billing.cancel','billing.replace','billing.withdraw')
                       AND current_setting('craftos.operation', true) = 'billing.' || kind);
                ALTER POLICY authorized_read ON billing.issued_invoice TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.read','billing.rules','billing.verify','billing.draft','billing.edit','billing.submit',
                        'billing.approve','billing.reject','billing.issue','billing.pause','billing.resume','billing.run','billing.dispatch',
                        'billing.cancel','billing.replace','billing.withdraw','billing.payment','billing.format'));
                ALTER POLICY authorized_append ON billing.issued_invoice TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('billing.issue','billing.run')
                       AND ((current_setting('craftos.operation', true) = 'billing.issue' AND purpose IN ('standard','advance','instalment','partial','final','cancellation','replacement')) OR
                            (current_setting('craftos.operation', true) = 'billing.run' AND purpose = 'recurring')));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER POLICY authorized_read ON billing.invoice_step TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.read','billing.rules','billing.verify','billing.draft','billing.edit','billing.submit',
                        'billing.approve','billing.reject','billing.issue','billing.pause','billing.resume','billing.run','billing.dispatch'));
                ALTER POLICY authorized_append ON billing.invoice_step TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('billing.draft','billing.edit','billing.submit','billing.approve','billing.reject','billing.issue','billing.pause','billing.resume')
                       AND current_setting('craftos.operation', true) = 'billing.' || kind);
                ALTER POLICY authorized_read ON billing.issued_invoice TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('billing.read','billing.rules','billing.verify','billing.draft','billing.edit','billing.submit',
                        'billing.approve','billing.reject','billing.issue','billing.pause','billing.resume','billing.run','billing.dispatch','billing.payment'));
                ALTER POLICY authorized_append ON billing.issued_invoice TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('billing.issue','billing.run')
                       AND ((current_setting('craftos.operation', true) = 'billing.issue' AND purpose IN ('standard','advance','instalment','partial','final')) OR
                            (current_setting('craftos.operation', true) = 'billing.run' AND purpose = 'recurring')));
                """);
            migrationBuilder.DropForeignKey(
                name: "fk_billing_correction",
                schema: "billing",
                table: "issued_invoice");

            migrationBuilder.DropUniqueConstraint(
                name: "uk_billing_file_original",
                schema: "billing",
                table: "issued_invoice");

            migrationBuilder.DropIndex(
                name: "ux_billing_correction",
                schema: "billing",
                table: "issued_invoice");

            migrationBuilder.DropCheckConstraint(
                name: "ck_billing_purpose",
                schema: "billing",
                table: "issued_invoice");

            migrationBuilder.DropCheckConstraint(
                name: "ck_billing_action",
                schema: "billing",
                table: "invoice_step");

            migrationBuilder.DropColumn(
                name: "source_id",
                schema: "billing",
                table: "issued_invoice");

            migrationBuilder.AddCheckConstraint(
                name: "ck_billing_purpose",
                schema: "billing",
                table: "issued_invoice",
                sql: "purpose IN ('standard','recurring','advance','instalment','partial','final')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_billing_action",
                schema: "billing",
                table: "invoice_step",
                sql: "kind IN ('draft','edit','submit','approve','reject','issue','pause','resume') AND status IN ('draft','submitted','approved','rejected','issued','active','paused')");
        }
    }
}

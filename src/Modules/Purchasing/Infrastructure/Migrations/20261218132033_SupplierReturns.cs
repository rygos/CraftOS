using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Purchasing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SupplierReturns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "supplier_claim",
                schema: "purchasing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    receipt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    posting_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(15,6)", precision: 15, scale: 6, nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_supplier_claim", x => new { x.tenant_id, x.company_id, x.id });
                    table.CheckConstraint("ck_supplier_claim", "quantity > 0 AND length(reason) > 0");
                    table.ForeignKey(
                        name: "fk_supplier_claim_receipt",
                        columns: x => new { x.tenant_id, x.company_id, x.receipt_id },
                        principalSchema: "purchasing",
                        principalTable: "goods_receipt",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_supplier_claim_supplier",
                        columns: x => new { x.tenant_id, x.supplier_id },
                        principalSchema: "purchasing",
                        principalTable: "supplier",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "claim_step",
                schema: "purchasing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    claim_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    reference = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    net = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_claim_step", x => new { x.tenant_id, x.company_id, x.claim_id, x.revision });
                    table.CheckConstraint("ck_claim_step", "revision > 0 AND length(reason) > 0 AND (\n    (action = 'credit' AND reference IS NOT NULL AND net IS NOT NULL) OR\n    (action = 'dispatch' AND reference IS NOT NULL AND net IS NULL) OR\n    (action IN ('cancel','approve','decline') AND reference IS NULL AND net IS NULL))");
                    table.ForeignKey(
                        name: "fk_claim_step_claim",
                        columns: x => new { x.tenant_id, x.company_id, x.claim_id },
                        principalSchema: "purchasing",
                        principalTable: "supplier_claim",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_claim_step_credit",
                schema: "purchasing",
                table: "claim_step",
                columns: new[] { "tenant_id", "company_id", "supplier_id", "reference" },
                filter: "action = 'credit'");

            migrationBuilder.CreateIndex(
                name: "ux_claim_step_request",
                schema: "purchasing",
                table: "claim_step",
                columns: new[] { "tenant_id", "company_id", "request_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_supplier_claim_tenant_id_company_id_receipt_id",
                schema: "purchasing",
                table: "supplier_claim",
                columns: new[] { "tenant_id", "company_id", "receipt_id" });

            migrationBuilder.CreateIndex(
                name: "IX_supplier_claim_tenant_id_supplier_id",
                schema: "purchasing",
                table: "supplier_claim",
                columns: new[] { "tenant_id", "supplier_id" });

            migrationBuilder.CreateIndex(
                name: "ux_supplier_claim_posting",
                schema: "purchasing",
                table: "supplier_claim",
                columns: new[] { "tenant_id", "company_id", "posting_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_supplier_claim_request",
                schema: "purchasing",
                table: "supplier_claim",
                columns: new[] { "tenant_id", "company_id", "request_id" },
                unique: true);
            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON purchasing.supplier_claim TO craftos_host_runtime;
                ALTER TABLE purchasing.supplier_claim ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.supplier_claim FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON purchasing.supplier_claim AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.operation', true) = 'purchasing.orders');
                CREATE POLICY authorized_read ON purchasing.supplier_claim FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.claim_mode', true) IN
                        ('claims','claim-open','claim-cancel','claim-return','claim-guard','claim-credit','claim-review'));
                CREATE POLICY authorized_append ON purchasing.supplier_claim FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.claim_mode', true) = 'claim-open'
                       AND EXISTS (SELECT FROM purchasing.goods_receipt r WHERE r.id = supplier_claim.receipt_id
                           AND r.supplier_id = supplier_claim.supplier_id));
                GRANT SELECT, INSERT ON purchasing.claim_step TO craftos_host_runtime;
                ALTER TABLE purchasing.claim_step ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.claim_step FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON purchasing.claim_step AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.operation', true) = 'purchasing.orders');
                CREATE POLICY authorized_read ON purchasing.claim_step FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.claim_mode', true) IN
                        ('claims','claim-open','claim-cancel','claim-return','claim-guard','claim-credit','claim-review'));
                CREATE POLICY authorized_append ON purchasing.claim_step FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND EXISTS (SELECT FROM purchasing.supplier_claim c WHERE c.id = claim_step.claim_id
                           AND c.supplier_id = claim_step.supplier_id)
                       AND ((action = 'dispatch' AND current_setting('craftos.claim_mode', true) = 'claim-return')
                         OR (action = 'cancel' AND current_setting('craftos.claim_mode', true) = 'claim-cancel')
                         OR (action = 'credit' AND current_setting('craftos.claim_mode', true) = 'claim-credit')
                         OR (action IN ('approve','decline') AND current_setting('craftos.claim_mode', true) = 'claim-review')));
                CREATE FUNCTION purchasing.claim_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 2 AND bool_and(
                        c.relowner = to_regrole('craftos_purchasing_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'purchasing'::regnamespace
                        AND c.relname IN ('supplier_claim', 'claim_step'));
                REVOKE ALL ON FUNCTION purchasing.claim_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION purchasing.claim_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION purchasing.claim_grants_ok()");
            migrationBuilder.DropTable(
                name: "claim_step",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "supplier_claim",
                schema: "purchasing");
        }
    }
}

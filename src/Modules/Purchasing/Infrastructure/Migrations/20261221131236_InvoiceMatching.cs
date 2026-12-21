using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Purchasing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InvoiceMatching : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "invoice_match",
                schema: "purchasing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    incoming_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    content = table.Column<string>(type: "text", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invoice_match", x => new { x.tenant_id, x.company_id, x.incoming_id });
                    table.CheckConstraint("ck_invoice_match", "length(content) > 2 AND (content::jsonb->>'IncomingId')::uuid IS NOT DISTINCT FROM incoming_id AND (content::jsonb->>'OrderId')::uuid IS NOT DISTINCT FROM order_id AND (content::jsonb->>'MatchedBy')::uuid IS NOT DISTINCT FROM actor_id");
                    table.ForeignKey(
                        name: "fk_invoice_match_order",
                        columns: x => new { x.tenant_id, x.company_id, x.order_id },
                        principalSchema: "purchasing",
                        principalTable: "purchase_order",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_invoice_match_tenant_id_company_id_order_id",
                schema: "purchasing",
                table: "invoice_match",
                columns: new[] { "tenant_id", "company_id", "order_id" });

            migrationBuilder.Sql("""
                ALTER POLICY authorized_read ON purchasing.supplier_revision
                USING (current_setting('craftos.operation', true) IN
                    ('purchasing.read', 'purchasing.register', 'purchasing.update', 'purchasing.profile', 'purchasing.rate',
                     'purchasing.agree', 'purchasing.article', 'purchasing.prepare', 'purchasing.demand', 'purchasing.start',
                     'purchasing.revise', 'purchasing.approve', 'purchasing.send')
                    OR (current_setting('craftos.operation', true) = 'purchasing.reply' AND EXISTS (
                        SELECT 1 FROM purchasing.purchase_order AS o
                        WHERE o.tenant_id = supplier_revision.tenant_id AND o.supplier_id = supplier_revision.supplier_id
                          AND o.company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                          AND o.id = nullif(current_setting('craftos.reply_order', true), '')::uuid
                    ))
                    OR (current_setting('craftos.operation', true) = 'purchasing.orders'
                        AND current_setting('craftos.match_mode', true) IN ('compare', 'match')
                        AND EXISTS (
                            SELECT 1 FROM purchasing.purchase_order o
                            JOIN purchasing.purchase_step s USING (tenant_id, company_id)
                            WHERE o.tenant_id = supplier_revision.tenant_id AND o.supplier_id = supplier_revision.supplier_id
                              AND o.company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                              AND o.id = nullif(current_setting('craftos.match_order', true), '')::uuid
                              AND s.order_id = o.id AND s.status = 'draft'
                              AND (s.content::jsonb #>> '{Version,Supplier,Revision}')::bigint = supplier_revision.revision
                              AND NOT EXISTS (SELECT FROM purchasing.purchase_step newer WHERE newer.order_id = o.id
                                  AND newer.tenant_id = o.tenant_id AND newer.company_id = o.company_id
                                  AND newer.revision > s.revision)
                        )));
                GRANT SELECT, INSERT ON purchasing.invoice_match TO craftos_host_runtime;
                ALTER TABLE purchasing.invoice_match ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.invoice_match FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON purchasing.invoice_match AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) = 'purchasing.orders');
                CREATE POLICY authorized_read ON purchasing.invoice_match FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.match_mode', true) IN ('compare', 'match'));
                CREATE POLICY authorized_append ON purchasing.invoice_match FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.match_mode', true) = 'match'
                       AND EXISTS (SELECT FROM purchasing.purchase_order o WHERE o.tenant_id = invoice_match.tenant_id
                           AND o.company_id = invoice_match.company_id AND o.id = invoice_match.order_id));

                CREATE FUNCTION purchasing.match_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 1 AND bool_and(
                        c.relowner = to_regrole('craftos_purchasing_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'purchasing'::regnamespace
                        AND c.relname IN ('invoice_match'));
                REVOKE ALL ON FUNCTION purchasing.match_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION purchasing.match_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER POLICY authorized_read ON purchasing.supplier_revision
                USING (current_setting('craftos.operation', true) IN
                    ('purchasing.read', 'purchasing.register', 'purchasing.update', 'purchasing.profile', 'purchasing.rate',
                     'purchasing.agree', 'purchasing.article', 'purchasing.prepare', 'purchasing.demand', 'purchasing.start',
                     'purchasing.revise', 'purchasing.approve', 'purchasing.send')
                    OR (current_setting('craftos.operation', true) = 'purchasing.reply' AND EXISTS (
                        SELECT 1 FROM purchasing.purchase_order AS o
                        WHERE o.tenant_id = supplier_revision.tenant_id AND o.supplier_id = supplier_revision.supplier_id
                          AND o.company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                          AND o.id = nullif(current_setting('craftos.reply_order', true), '')::uuid
                    )));
                DROP FUNCTION purchasing.match_grants_ok();
                """);
            migrationBuilder.DropTable(
                name: "invoice_match",
                schema: "purchasing");
        }
    }
}

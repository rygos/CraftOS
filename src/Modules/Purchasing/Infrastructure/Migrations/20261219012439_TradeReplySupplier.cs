using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Purchasing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TradeReplySupplier : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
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
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER POLICY authorized_read ON purchasing.supplier_revision
                USING (current_setting('craftos.operation', true) IN ('purchasing.read', 'purchasing.register', 'purchasing.update', 'purchasing.profile', 'purchasing.rate', 'purchasing.agree', 'purchasing.article', 'purchasing.prepare', 'purchasing.demand', 'purchasing.start', 'purchasing.revise', 'purchasing.approve', 'purchasing.send'));
                """);
        }
    }
}

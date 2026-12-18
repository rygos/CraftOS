using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Purchasing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class StockCoverage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "quantity",
                schema: "purchasing",
                table: "purchase_demand",
                type: "numeric(15,6)",
                precision: 15,
                scale: 6,
                nullable: false,
                computedColumnSql: "(content::jsonb ->> 'Quantity')::numeric",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "unit",
                schema: "purchasing",
                table: "purchase_demand",
                type: "text",
                nullable: true,
                computedColumnSql: "content::jsonb ->> 'Unit'",
                stored: true);

            migrationBuilder.AddColumn<Guid>(
                name: "variant_id",
                schema: "purchasing",
                table: "purchase_demand",
                type: "uuid",
                nullable: true,
                computedColumnSql: "(content::jsonb #>> '{Article,Variant,Id}')::uuid",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "warehouse",
                schema: "purchasing",
                table: "purchase_demand",
                type: "text",
                nullable: true,
                computedColumnSql: "content::jsonb ->> 'Warehouse'",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "ix_demand_stock",
                schema: "purchasing",
                table: "purchase_demand",
                columns: new[] { "tenant_id", "company_id", "variant_id", "warehouse" },
                filter: "warehouse IS NOT NULL");

            migrationBuilder.Sql("""
                ALTER POLICY authorized_read ON purchasing.purchase_demand USING (current_setting('craftos.operation', true) IN ('purchasing.orders', 'purchasing.prepare', 'purchasing.demand', 'purchasing.start', 'purchasing.replenish'));
                ALTER POLICY authorized_read ON purchasing.purchase_origin USING (current_setting('craftos.operation', true) IN ('purchasing.orders', 'purchasing.prepare', 'purchasing.demand', 'purchasing.start', 'purchasing.replenish'));
                ALTER POLICY authorized_read ON purchasing.purchase_step USING (current_setting('craftos.operation', true) IN ('purchasing.orders', 'purchasing.start', 'purchasing.revise', 'purchasing.approve', 'purchasing.send', 'purchasing.verify', 'purchasing.reply', 'purchasing.demand', 'purchasing.replenish'));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER POLICY authorized_read ON purchasing.purchase_demand USING (current_setting('craftos.operation', true) IN ('purchasing.orders', 'purchasing.prepare', 'purchasing.demand', 'purchasing.start')); ALTER POLICY authorized_read ON purchasing.purchase_origin USING (current_setting('craftos.operation', true) IN ('purchasing.orders', 'purchasing.prepare', 'purchasing.demand', 'purchasing.start')); ALTER POLICY authorized_read ON purchasing.purchase_step USING (current_setting('craftos.operation', true) IN ('purchasing.orders', 'purchasing.start', 'purchasing.revise', 'purchasing.approve', 'purchasing.send', 'purchasing.verify', 'purchasing.reply'));");

            migrationBuilder.DropIndex(
                name: "ix_demand_stock",
                schema: "purchasing",
                table: "purchase_demand");

            migrationBuilder.DropColumn(
                name: "quantity",
                schema: "purchasing",
                table: "purchase_demand");

            migrationBuilder.DropColumn(
                name: "unit",
                schema: "purchasing",
                table: "purchase_demand");

            migrationBuilder.DropColumn(
                name: "variant_id",
                schema: "purchasing",
                table: "purchase_demand");

            migrationBuilder.DropColumn(
                name: "warehouse",
                schema: "purchasing",
                table: "purchase_demand");
        }
    }
}

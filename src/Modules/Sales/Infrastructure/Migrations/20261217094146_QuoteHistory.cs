using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Sales.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class QuoteHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "parent_revision",
                schema: "sales",
                table: "quote_revision",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reason",
                schema: "sales",
                table: "quote_revision",
                type: "character varying(240)",
                maxLength: 240,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_quote_parent",
                schema: "sales",
                table: "quote_revision",
                columns: new[] { "tenant_id", "company_id", "id", "parent_revision" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_quote_parent",
                schema: "sales",
                table: "quote_revision",
                sql: "(revision = 1 AND parent_revision IS NULL AND reason IS NULL)\nOR (revision > 1 AND parent_revision IS NOT NULL AND parent_revision = revision - 1\n    AND reason IS NOT NULL AND length(btrim(reason)) > 0)");

            migrationBuilder.AddForeignKey(
                name: "fk_quote_parent",
                schema: "sales",
                table: "quote_revision",
                columns: new[] { "tenant_id", "company_id", "id", "parent_revision" },
                principalSchema: "sales",
                principalTable: "quote_revision",
                principalColumns: new[] { "tenant_id", "company_id", "id", "revision" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                CREATE FUNCTION sales.quote_history_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN sales.quote_grants_ok() AND (
                    SELECT count(*) = 2 AND bool_and(convalidated)
                    FROM pg_constraint
                    WHERE conrelid = to_regclass('sales.quote_revision')
                      AND ((conname = 'fk_quote_parent' AND contype = 'f'
                            AND confrelid = to_regclass('sales.quote_revision') AND confdeltype = 'r')
                           OR (conname = 'ck_quote_parent' AND contype = 'c'))
                );
                REVOKE ALL ON FUNCTION sales.quote_history_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION sales.quote_history_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION sales.quote_history_grants_ok();");
            migrationBuilder.DropForeignKey(
                name: "fk_quote_parent",
                schema: "sales",
                table: "quote_revision");

            migrationBuilder.DropIndex(
                name: "ix_quote_parent",
                schema: "sales",
                table: "quote_revision");

            migrationBuilder.DropCheckConstraint(
                name: "ck_quote_parent",
                schema: "sales",
                table: "quote_revision");

            migrationBuilder.DropColumn(
                name: "parent_revision",
                schema: "sales",
                table: "quote_revision");

            migrationBuilder.DropColumn(
                name: "reason",
                schema: "sales",
                table: "quote_revision");
        }
    }
}

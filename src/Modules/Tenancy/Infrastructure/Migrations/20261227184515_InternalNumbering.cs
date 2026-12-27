using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Tenancy.Migrations
{
    /// <inheritdoc />
    public partial class InternalNumbering : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "change_reason",
                schema: "tenancy",
                table: "number_edition",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "digits",
                schema: "tenancy",
                table: "number_edition",
                type: "integer",
                nullable: false,
                defaultValue: 6);

            migrationBuilder.AddColumn<string>(
                name: "mode",
                schema: "tenancy",
                table: "number_edition",
                type: "character varying(9)",
                maxLength: 9,
                nullable: false,
                defaultValue: "automatic");

            migrationBuilder.AddColumn<string>(
                name: "separator",
                schema: "tenancy",
                table: "number_edition",
                type: "character varying(1)",
                maxLength: 1,
                nullable: false,
                defaultValue: "-");

            migrationBuilder.AddCheckConstraint(
                name: "ck_edition_numbering",
                schema: "tenancy",
                table: "number_edition",
                sql: "mode IN ('automatic','manual') AND separator IN ('-','.') AND digits BETWEEN 1 AND 9 AND ((change_reason IS NULL AND mode = 'automatic' AND separator = '-' AND digits = 6) OR (change_reason IS NOT NULL AND length(btrim(change_reason)) > 0))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new NotSupportedException("Numbering history must be retained. Restore the matching backup instead.");
        }
    }
}

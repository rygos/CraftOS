using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Documents.Migrations
{
    /// <inheritdoc />
    public partial class TemplateLogo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "logo",
                schema: "documents",
                table: "form_edition",
                type: "character varying(92160)",
                maxLength: 92160,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_form_edition_logo",
                schema: "documents",
                table: "form_edition",
                sql: "logo IS NULL OR length(logo) = 92160");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_form_edition_logo",
                schema: "documents",
                table: "form_edition");

            migrationBuilder.DropColumn(
                name: "logo",
                schema: "documents",
                table: "form_edition");
        }
    }
}

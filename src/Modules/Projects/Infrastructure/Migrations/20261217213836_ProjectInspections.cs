using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Projects.Migrations
{
    /// <inheritdoc />
    public partial class ProjectInspections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_project_operation",
                schema: "projects",
                table: "project_revision");

            migrationBuilder.AddCheckConstraint(
                name: "ck_project_operation",
                schema: "projects",
                table: "project_revision",
                sql: "kind IN ('leader','order','site','package','calculation','value','approval','service','progress','close','phase','task','delay','deadline','deadline_review','handover','defect','reassign','repair','verify_repair','warranty')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_project_operation",
                schema: "projects",
                table: "project_revision");

            migrationBuilder.AddCheckConstraint(
                name: "ck_project_operation",
                schema: "projects",
                table: "project_revision",
                sql: "kind IN ('leader','order','site','package','calculation','value','approval','service','progress','close','phase','task','delay','deadline','deadline_review')");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Host.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialHostFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "craftos_host");

            migrationBuilder.CreateTable(
                name: "capability",
                schema: "craftos_host",
                columns: table => new
                {
                    key = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_host_capability", x => x.key);
                    table.CheckConstraint("ck_host_capability_version", "version > 0");
                });

            migrationBuilder.InsertData(
                schema: "craftos_host",
                table: "capability",
                columns: new[] { "key", "version" },
                values: new object[] { "foundation", 1 });

            migrationBuilder.Sql("GRANT SELECT ON TABLE craftos_host.capability TO craftos_host_runtime;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "capability",
                schema: "craftos_host");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.TimeTracking.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialTimeTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "time_tracking");

            migrationBuilder.CreateTable(
                name: "timesheet",
                schema: "time_tracking",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    start_utc_ticks = table.Column<long>(type: "bigint", nullable: false),
                    end_utc_ticks = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_timesheet", x => new { x.tenant_id, x.company_id, x.employee_id, x.id });
                    table.CheckConstraint("ck_timesheet_bounds", "0 <= start_utc_ticks AND start_utc_ticks < end_utc_ticks AND end_utc_ticks <= 3155378975999999999");
                    table.CheckConstraint("ck_timesheet_key", "tenant_id <> '00000000-0000-0000-0000-000000000000' AND company_id <> '00000000-0000-0000-0000-000000000000' AND employee_id <> '00000000-0000-0000-0000-000000000000' AND id <> '00000000-0000-0000-0000-000000000000'");
                });

            migrationBuilder.CreateTable(
                name: "time_entry",
                schema: "time_tracking",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    timesheet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    start_utc_ticks = table.Column<long>(type: "bigint", nullable: false),
                    end_utc_ticks = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_time_entry", x => new { x.tenant_id, x.company_id, x.employee_id, x.timesheet_id, x.position });
                    table.CheckConstraint("ck_time_entry_bounds", "0 <= start_utc_ticks AND start_utc_ticks < end_utc_ticks AND end_utc_ticks <= 3155378975999999999");
                    table.CheckConstraint("ck_time_entry_kind", "kind IN ('Work', 'Travel', 'Break')");
                    table.CheckConstraint("ck_time_entry_position", "position >= 0");
                    table.ForeignKey(
                        name: "fk_time_entry_timesheet",
                        columns: x => new { x.tenant_id, x.company_id, x.employee_id, x.timesheet_id },
                        principalSchema: "time_tracking",
                        principalTable: "timesheet",
                        principalColumns: new[] { "tenant_id", "company_id", "employee_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            // No runtime policies or grants before the access model is integrated.
            migrationBuilder.Sql("""
                ALTER TABLE time_tracking.timesheet ENABLE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.timesheet FORCE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.time_entry ENABLE ROW LEVEL SECURITY;
                ALTER TABLE time_tracking.time_entry FORCE ROW LEVEL SECURITY;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Zeitaufzeichnungen dürfen nicht durch Rückmigration gelöscht werden.");
    }
}

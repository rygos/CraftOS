using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Tenancy.Migrations
{
    /// <inheritdoc />
    public partial class MembershipBinding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "id",
                schema: "tenancy",
                table: "membership",
                type: "uuid",
                nullable: false,
                defaultValueSql: "pg_catalog.uuidv7()");

            migrationBuilder.CreateIndex(
                name: "uq_membership_id",
                schema: "tenancy",
                table: "membership",
                column: "id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_membership_id",
                schema: "tenancy",
                table: "membership");

            migrationBuilder.DropColumn(
                name: "id",
                schema: "tenancy",
                table: "membership");
        }
    }
}

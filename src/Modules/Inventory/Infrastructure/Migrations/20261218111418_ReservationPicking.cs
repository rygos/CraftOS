using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Inventory.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ReservationPicking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_hold_action",
                schema: "inventory",
                table: "material_hold");

            migrationBuilder.AddColumn<decimal>(
                name: "picked_delta",
                schema: "inventory",
                table: "material_hold",
                type: "numeric(15,6)",
                precision: 15,
                scale: 6,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddCheckConstraint(
                name: "ck_hold_action",
                schema: "inventory",
                table: "material_hold",
                sql: "(action = 'reserve' AND revision = 1 AND delta > 0 AND picked_delta = 0) OR (revision > 1 AND ((action = 'release' AND delta < 0 AND picked_delta = 0) OR (action = 'pick' AND delta = 0 AND picked_delta > 0) OR (action = 'put-back' AND delta = 0 AND picked_delta < 0) OR (action = 'issue' AND delta < 0 AND picked_delta = delta)))");

            migrationBuilder.Sql("""
                ALTER POLICY authorized_append ON inventory.material_hold
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.inventory_orders', true) = 'yes'
                       AND current_setting('craftos.inventory_reserve', true) = 'yes'
                       AND ((action IN ('reserve','release','pick','put-back')
                             AND current_setting('craftos.operation', true) = 'inventory.manage'
                             AND current_setting('craftos.inventory_mode', true) = 'reserve')
                           OR (action = 'issue'
                             AND current_setting('craftos.operation', true) = 'inventory.post'
                             AND current_setting('craftos.inventory_mode', true) = 'post'))
                       AND EXISTS (SELECT FROM inventory.stock_account a WHERE a.id = material_hold.account_id
                           AND inventory.storage_access(a.warehouse, true)
                           AND EXISTS (SELECT FROM inventory.storage_bin b
                               JOIN inventory.warehouse w ON w.id = b.warehouse_id
                               WHERE b.id = material_hold.place_id AND w.code = a.warehouse)));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER POLICY authorized_append ON inventory.material_hold
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('inventory.manage')
                       AND current_setting('craftos.inventory_mode', true) IN ('reserve')
                       AND EXISTS (SELECT FROM inventory.stock_account a WHERE a.id = material_hold.account_id
                           AND inventory.storage_access(a.warehouse, true)
                           AND EXISTS (SELECT FROM inventory.storage_bin b
                               JOIN inventory.warehouse w ON w.id = b.warehouse_id
                               WHERE b.id = material_hold.place_id AND w.code = a.warehouse)));
                """);

            migrationBuilder.DropCheckConstraint(
                name: "ck_hold_action",
                schema: "inventory",
                table: "material_hold");

            migrationBuilder.DropColumn(
                name: "picked_delta",
                schema: "inventory",
                table: "material_hold");

            migrationBuilder.AddCheckConstraint(
                name: "ck_hold_action",
                schema: "inventory",
                table: "material_hold",
                sql: "revision > 0 AND ((action = 'reserve' AND revision = 1 AND delta > 0) OR (action = 'release' AND revision > 1 AND delta < 0))");
        }
    }
}

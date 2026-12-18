using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Purchasing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PurchaseOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "authority_level",
                schema: "purchasing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    content = table.Column<string>(type: "text", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_authority_level", x => new { x.tenant_id, x.company_id, x.revision });
                    table.CheckConstraint("ck_authority_level", "revision > 0");
                });

            migrationBuilder.CreateTable(
                name: "purchase_demand",
                schema: "purchasing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plan_id = table.Column<Guid>(type: "uuid", nullable: true),
                    content = table.Column<string>(type: "text", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_demand", x => new { x.tenant_id, x.company_id, x.id });
                    table.ForeignKey(
                        name: "fk_purchase_demand_supplier",
                        columns: x => new { x.tenant_id, x.supplier_id },
                        principalSchema: "purchasing",
                        principalTable: "supplier",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_order",
                schema: "purchasing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_order", x => new { x.tenant_id, x.company_id, x.id });
                    table.ForeignKey(
                        name: "fk_purchase_order_supplier",
                        columns: x => new { x.tenant_id, x.supplier_id },
                        principalSchema: "purchasing",
                        principalTable: "supplier",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_envelope",
                schema: "purchasing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    recipient = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    payload = table.Column<string>(type: "text", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_envelope", x => new { x.tenant_id, x.company_id, x.order_id });
                    table.CheckConstraint("ck_purchase_envelope", "revision > 0 AND length(digest) = 64 AND length(payload) > 2");
                    table.ForeignKey(
                        name: "fk_purchase_envelope_order",
                        columns: x => new { x.tenant_id, x.company_id, x.order_id },
                        principalSchema: "purchasing",
                        principalTable: "purchase_order",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_origin",
                schema: "purchasing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    demand_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_origin", x => new { x.tenant_id, x.company_id, x.demand_id });
                    table.ForeignKey(
                        name: "fk_purchase_origin_demand",
                        columns: x => new { x.tenant_id, x.company_id, x.demand_id },
                        principalSchema: "purchasing",
                        principalTable: "purchase_demand",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_origin_order",
                        columns: x => new { x.tenant_id, x.company_id, x.order_id },
                        principalSchema: "purchasing",
                        principalTable: "purchase_order",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_step",
                schema: "purchasing",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    content = table.Column<string>(type: "text", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_step", x => new { x.tenant_id, x.company_id, x.order_id, x.sequence });
                    table.CheckConstraint("ck_purchase_step", "sequence > 0 AND revision BETWEEN 1 AND sequence AND status IN ('draft','approved','uncertain','sent','confirmed','declined')");
                    table.ForeignKey(
                        name: "fk_purchase_step_order",
                        columns: x => new { x.tenant_id, x.company_id, x.order_id },
                        principalSchema: "purchasing",
                        principalTable: "purchase_order",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_demand_tenant_id_supplier_id",
                schema: "purchasing",
                table: "purchase_demand",
                columns: new[] { "tenant_id", "supplier_id" });

            migrationBuilder.CreateIndex(
                name: "ux_purchase_demand_plan",
                schema: "purchasing",
                table: "purchase_demand",
                columns: new[] { "tenant_id", "company_id", "plan_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_purchase_demand_request",
                schema: "purchasing",
                table: "purchase_demand",
                columns: new[] { "tenant_id", "company_id", "request_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_purchase_envelope_reference",
                schema: "purchasing",
                table: "purchase_envelope",
                columns: new[] { "tenant_id", "company_id", "reference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_order_tenant_id_supplier_id",
                schema: "purchasing",
                table: "purchase_order",
                columns: new[] { "tenant_id", "supplier_id" });

            migrationBuilder.CreateIndex(
                name: "ux_purchase_order_number",
                schema: "purchasing",
                table: "purchase_order",
                columns: new[] { "tenant_id", "company_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_purchase_order_request",
                schema: "purchasing",
                table: "purchase_order",
                columns: new[] { "tenant_id", "company_id", "request_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_origin_tenant_id_company_id_order_id",
                schema: "purchasing",
                table: "purchase_origin",
                columns: new[] { "tenant_id", "company_id", "order_id" });

            migrationBuilder.Sql("""
                ALTER POLICY authorized_read ON purchasing.supplier USING (current_setting('craftos.operation', true) IN ('purchasing.read', 'purchasing.register', 'purchasing.update', 'purchasing.profile', 'purchasing.rate', 'purchasing.agree', 'purchasing.article', 'purchasing.prepare', 'purchasing.demand', 'purchasing.start', 'purchasing.revise', 'purchasing.approve', 'purchasing.send'));
                ALTER POLICY authorized_read ON purchasing.supplier_revision USING (current_setting('craftos.operation', true) IN ('purchasing.read', 'purchasing.register', 'purchasing.update', 'purchasing.profile', 'purchasing.rate', 'purchasing.agree', 'purchasing.article', 'purchasing.prepare', 'purchasing.demand', 'purchasing.start', 'purchasing.revise', 'purchasing.approve', 'purchasing.send'));
                ALTER POLICY authorized_read ON purchasing.supplier_contract USING (current_setting('craftos.operation', true) IN ('purchasing.profile', 'purchasing.agree', 'purchasing.start', 'purchasing.revise', 'purchasing.approve', 'purchasing.send'));

                GRANT SELECT, INSERT ON purchasing.authority_level TO craftos_host_runtime;
                ALTER TABLE purchasing.authority_level ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.authority_level FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON purchasing.authority_level AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON purchasing.authority_level FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('purchasing.orders', 'purchasing.start', 'purchasing.revise', 'purchasing.approve', 'purchasing.send', 'purchasing.verify', 'purchasing.reply', 'purchasing.limit'));
                CREATE POLICY authorized_append ON purchasing.authority_level FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('purchasing.limit'));

                GRANT SELECT, INSERT ON purchasing.purchase_demand TO craftos_host_runtime;
                ALTER TABLE purchasing.purchase_demand ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.purchase_demand FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON purchasing.purchase_demand AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON purchasing.purchase_demand FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('purchasing.orders', 'purchasing.prepare', 'purchasing.demand', 'purchasing.start'));
                CREATE POLICY authorized_append ON purchasing.purchase_demand FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('purchasing.demand'));

                GRANT SELECT, INSERT ON purchasing.purchase_order TO craftos_host_runtime;
                ALTER TABLE purchasing.purchase_order ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.purchase_order FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON purchasing.purchase_order AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON purchasing.purchase_order FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('purchasing.orders', 'purchasing.start', 'purchasing.revise', 'purchasing.approve', 'purchasing.send', 'purchasing.verify', 'purchasing.reply'));
                CREATE POLICY authorized_append ON purchasing.purchase_order FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('purchasing.start'));

                GRANT SELECT, INSERT ON purchasing.purchase_origin TO craftos_host_runtime;
                ALTER TABLE purchasing.purchase_origin ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.purchase_origin FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON purchasing.purchase_origin AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON purchasing.purchase_origin FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('purchasing.orders', 'purchasing.prepare', 'purchasing.demand', 'purchasing.start'));
                CREATE POLICY authorized_append ON purchasing.purchase_origin FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('purchasing.start'));

                GRANT SELECT, INSERT ON purchasing.purchase_step TO craftos_host_runtime;
                ALTER TABLE purchasing.purchase_step ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.purchase_step FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON purchasing.purchase_step AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON purchasing.purchase_step FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('purchasing.orders', 'purchasing.start', 'purchasing.revise', 'purchasing.approve', 'purchasing.send', 'purchasing.verify', 'purchasing.reply'));
                CREATE POLICY authorized_append ON purchasing.purchase_step FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('purchasing.start', 'purchasing.revise', 'purchasing.approve', 'purchasing.send', 'purchasing.verify', 'purchasing.reply'));

                GRANT SELECT, INSERT ON purchasing.purchase_envelope TO craftos_host_runtime;
                ALTER TABLE purchasing.purchase_envelope ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.purchase_envelope FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON purchasing.purchase_envelope AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY authorized_read ON purchasing.purchase_envelope FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('purchasing.orders', 'purchasing.start', 'purchasing.revise', 'purchasing.approve', 'purchasing.send', 'purchasing.verify', 'purchasing.reply'));
                CREATE POLICY authorized_append ON purchasing.purchase_envelope FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) IN ('purchasing.send'));

                CREATE FUNCTION purchasing.order_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN purchasing.supplier_grants_ok() AND (
                    SELECT count(*) = 6 AND bool_and(
                        c.relowner = to_regrole('craftos_purchasing_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'purchasing'::regnamespace
                        AND c.relname IN ('authority_level', 'purchase_demand', 'purchase_order', 'purchase_origin', 'purchase_step', 'purchase_envelope'));
                REVOKE ALL ON FUNCTION purchasing.order_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION purchasing.order_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION purchasing.order_grants_ok(); ALTER POLICY authorized_read ON purchasing.supplier USING (current_setting('craftos.operation', true) IN ('purchasing.read', 'purchasing.register', 'purchasing.update', 'purchasing.profile', 'purchasing.rate', 'purchasing.agree', 'purchasing.article')); ALTER POLICY authorized_read ON purchasing.supplier_revision USING (current_setting('craftos.operation', true) IN ('purchasing.read', 'purchasing.register', 'purchasing.update', 'purchasing.profile', 'purchasing.rate', 'purchasing.agree', 'purchasing.article')); ALTER POLICY authorized_read ON purchasing.supplier_contract USING (current_setting('craftos.operation', true) IN ('purchasing.profile', 'purchasing.agree'));");

            migrationBuilder.DropTable(
                name: "authority_level",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "purchase_envelope",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "purchase_origin",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "purchase_step",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "purchase_demand",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "purchase_order",
                schema: "purchasing");
        }
    }
}

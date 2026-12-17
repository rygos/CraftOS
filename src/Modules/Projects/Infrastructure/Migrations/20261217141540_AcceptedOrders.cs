using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Projects.Migrations
{
    /// <inheritdoc />
    public partial class AcceptedOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "ak_order_party",
                schema: "projects",
                table: "customer_order",
                columns: new[] { "tenant_id", "id", "company_id", "customer_id" });

            migrationBuilder.CreateTable(
                name: "order_origin",
                schema: "projects",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quote_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    acceptance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    release_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    accepted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    net = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_order_origin", x => new { x.tenant_id, x.order_id });
                    table.CheckConstraint("ck_order_contract_amount", "currency IN ('EUR','CHF','GBP','USD') AND net ~ '^[0-9]+[.][0-9]{2}$'");
                    table.CheckConstraint("ck_order_contract_digest", "digest ~ '^[0-9A-F]{64}$'");
                    table.CheckConstraint("ck_order_contract_numbers", "revision >= 1 AND sequence >= 1");
                    table.ForeignKey(
                        name: "fk_order_party",
                        columns: x => new { x.tenant_id, x.order_id, x.company_id, x.customer_id },
                        principalSchema: "projects",
                        principalTable: "customer_order",
                        principalColumns: new[] { "tenant_id", "id", "company_id", "customer_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_order_origin_tenant_id_order_id_company_id_customer_id",
                schema: "projects",
                table: "order_origin",
                columns: new[] { "tenant_id", "order_id", "company_id", "customer_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_order_acceptance",
                schema: "projects",
                table: "order_origin",
                columns: new[] { "tenant_id", "acceptance_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_order_edition",
                schema: "projects",
                table: "order_origin",
                columns: new[] { "tenant_id", "company_id", "quote_id", "revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_order_sequence",
                schema: "projects",
                table: "order_origin",
                columns: new[] { "tenant_id", "company_id", "sequence" },
                unique: true);
            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON projects.order_origin TO craftos_host_runtime;
                ALTER TABLE projects.order_origin ENABLE ROW LEVEL SECURITY;
                ALTER TABLE projects.order_origin FORCE ROW LEVEL SECURITY;
                CREATE POLICY party ON projects.order_origin AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = ANY(string_to_array(current_setting('craftos.companies', true), ',')::uuid[]));
                CREATE POLICY details ON projects.order_origin FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.projects', true) IN ('read','edit'));
                CREATE POLICY transfer ON projects.order_origin FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.projects', true) = 'edit'
                        AND EXISTS (SELECT 1 FROM projects.customer_order o
                            WHERE o.tenant_id = order_origin.tenant_id AND o.id = order_origin.order_id
                                AND o.customer_id = order_origin.customer_id AND o.company_id = order_origin.company_id
                                AND o.actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid));
                CREATE FUNCTION projects.order_origin_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN projects.runtime_grants_ok() AND EXISTS (
                    SELECT 1 FROM pg_class c WHERE c.oid = to_regclass('projects.order_origin')
                        AND c.relrowsecurity AND c.relforcerowsecurity AND c.relowner = to_regrole('craftos_projects_owner')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                             FROM pg_policy p WHERE p.polrelid = c.oid)
                        AND EXISTS (SELECT 1 FROM pg_constraint k WHERE k.conrelid = c.oid AND k.contype = 'f'
                            AND k.conname = 'fk_order_party' AND k.convalidated AND k.confdeltype = 'r'
                            AND k.confrelid = to_regclass('projects.customer_order'))
                        AND (SELECT count(*) = 3 FROM pg_index i WHERE i.indrelid = c.oid
                            AND i.indisvalid AND i.indisunique AND i.indexrelid IN (
                                to_regclass('projects.ux_order_acceptance'), to_regclass('projects.ux_order_edition'),
                                to_regclass('projects.ux_order_sequence')))
                );
                REVOKE ALL ON FUNCTION projects.order_origin_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION projects.order_origin_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION projects.order_origin_grants_ok();");
            migrationBuilder.DropTable(
                name: "order_origin",
                schema: "projects");

            migrationBuilder.DropUniqueConstraint(
                name: "ak_order_party",
                schema: "projects",
                table: "customer_order");
        }
    }
}

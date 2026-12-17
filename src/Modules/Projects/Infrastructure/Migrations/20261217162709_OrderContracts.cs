using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Projects.Migrations
{
    /// <inheritdoc />
    public partial class OrderContracts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "contract_entry",
                schema: "projects",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    grant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    recipient_id = table.Column<Guid>(type: "uuid", nullable: true),
                    content = table.Column<string>(type: "character varying(8388608)", maxLength: 8388608, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_contract_entry", x => new { x.tenant_id, x.order_id, x.revision });
                    table.UniqueConstraint("AK_contract_entry_tenant_id_order_id_company_id_customer_id_en~", x => new { x.tenant_id, x.order_id, x.company_id, x.customer_id, x.entry_id });
                    table.CheckConstraint("ck_contract_item", "revision > 0 AND length(content) > 2 AND kind IN ('base','draft','send','withdraw','decision','hold','guarantee','release','payout','receipt','return')");
                    table.CheckConstraint("ck_contract_recipient", "(grant_id IS NULL) = (recipient_id IS NULL) AND (kind NOT IN ('send','decision') OR grant_id IS NOT NULL) AND (kind IN ('send','withdraw','decision') OR grant_id IS NULL) AND (kind <> 'decision' OR actor_id = recipient_id) AND (kind <> 'send' OR actor_id <> recipient_id)");
                    table.ForeignKey(
                        name: "fk_contract_order",
                        columns: x => new { x.tenant_id, x.order_id, x.company_id, x.customer_id },
                        principalSchema: "projects",
                        principalTable: "customer_order",
                        principalColumns: new[] { "tenant_id", "id", "company_id", "customer_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_deed",
                schema: "projects",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    guarantee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    certificate_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    content = table.Column<string>(type: "character varying(131072)", maxLength: 131072, nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_order_deed", x => new { x.tenant_id, x.order_id, x.guarantee_id });
                    table.CheckConstraint("ck_order_deed", "certificate_key ~ '^[0-9A-F]{64}$' AND digest ~ '^[0-9A-F]{64}$' AND length(content) > 2");
                    table.ForeignKey(
                        name: "fk_deed_guarantee",
                        columns: x => new { x.tenant_id, x.order_id, x.company_id, x.customer_id, x.guarantee_id },
                        principalSchema: "projects",
                        principalTable: "contract_entry",
                        principalColumns: new[] { "tenant_id", "order_id", "company_id", "customer_id", "entry_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_contract_notice",
                schema: "projects",
                table: "contract_entry",
                columns: new[] { "tenant_id", "grant_id", "recipient_id", "revision" },
                filter: "grant_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_order_deed_tenant_id_order_id_company_id_customer_id_guaran~",
                schema: "projects",
                table: "order_deed",
                columns: new[] { "tenant_id", "order_id", "company_id", "customer_id", "guarantee_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_company_guarantee_certificate",
                schema: "projects",
                table: "order_deed",
                columns: new[] { "tenant_id", "company_id", "certificate_key" },
                unique: true);

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON projects.contract_entry TO craftos_host_runtime;
                ALTER TABLE projects.contract_entry ENABLE ROW LEVEL SECURITY;
                ALTER TABLE projects.contract_entry FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON projects.contract_entry AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND order_id = nullif(current_setting('craftos.contract_order', true), '')::uuid
                       AND ((current_setting('craftos.contract_access', true) = 'staff'
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = ANY(string_to_array(current_setting('craftos.companies', true), ',')::uuid[])) OR (current_setting('craftos.contract_access', true) = 'recipient'
                       AND grant_id = nullif(current_setting('craftos.contract_grant', true), '')::uuid
                       AND recipient_id = nullif(current_setting('craftos.actor_id', true), '')::uuid AND kind IN ('send','withdraw','decision'))));
                CREATE POLICY authorized_read ON projects.contract_entry FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.contract_access', true) IN ('staff','recipient'));
                CREATE POLICY authorized_append ON projects.contract_entry FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.contract_command', true) = kind
                       AND ((current_setting('craftos.contract_access', true) = 'staff' AND kind <> 'decision')
                         OR (current_setting('craftos.contract_access', true) = 'recipient' AND kind = 'decision')));
                GRANT SELECT, INSERT ON projects.order_deed TO craftos_host_runtime;
                ALTER TABLE projects.order_deed ENABLE ROW LEVEL SECURITY;
                ALTER TABLE projects.order_deed FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON projects.order_deed AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND order_id = nullif(current_setting('craftos.contract_order', true), '')::uuid
                       AND (current_setting('craftos.contract_access', true) = 'staff'
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = ANY(string_to_array(current_setting('craftos.companies', true), ',')::uuid[])) AND current_setting('craftos.contract_deed', true) = 'allow');
                CREATE POLICY authorized_read ON projects.order_deed FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.contract_command', true) IN ('read_deed','guarantee'));
                CREATE POLICY authorized_append ON projects.order_deed FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.contract_command', true) = 'guarantee'
                       AND EXISTS (SELECT 1 FROM projects.contract_entry e WHERE e.tenant_id = order_deed.tenant_id
                           AND e.order_id = order_deed.order_id AND e.entry_id = order_deed.guarantee_id
                           AND e.actor_id = order_deed.actor_id AND e.kind = 'guarantee'));

                CREATE FUNCTION projects.order_contract_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN projects.project_work_grants_ok() AND (
                    SELECT count(*) = 2 AND bool_and(
                        c.relowner = to_regrole('craftos_projects_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'projects'::regnamespace
                        AND c.relname IN ('contract_entry', 'order_deed'))
                    AND EXISTS (SELECT 1 FROM pg_constraint k WHERE k.conrelid = to_regclass('projects.order_deed')
                        AND k.confrelid = to_regclass('projects.contract_entry') AND k.convalidated AND k.conname = 'fk_deed_guarantee');
                REVOKE ALL ON FUNCTION projects.order_contract_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION projects.order_contract_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION projects.order_contract_grants_ok();
                """);
            migrationBuilder.DropTable(
                name: "order_deed",
                schema: "projects");

            migrationBuilder.DropTable(
                name: "contract_entry",
                schema: "projects");
        }
    }
}

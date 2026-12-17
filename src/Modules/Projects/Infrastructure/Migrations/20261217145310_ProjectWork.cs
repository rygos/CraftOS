using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Projects.Migrations
{
    /// <inheritdoc />
    public partial class ProjectWork : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_project_tenant_id_id_customer_id_company_id",
                schema: "projects",
                table: "project",
                columns: new[] { "tenant_id", "id", "customer_id", "company_id" });

            migrationBuilder.CreateTable(
                name: "project_revision",
                schema: "projects",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    kind = table.Column<string>(type: "character varying(18)", maxLength: 18, nullable: false),
                    content = table.Column<string>(type: "character varying(8388608)", maxLength: 8388608, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_project_revision", x => new { x.tenant_id, x.project_id, x.revision });
                    table.CheckConstraint("ck_project_operation", "kind IN ('leader','order','site','package','calculation','value','approval','service','progress','close')");
                    table.CheckConstraint("ck_project_revision", "revision > 0 AND length(content) > 2");
                    table.ForeignKey(
                        name: "fk_revision_project",
                        columns: x => new { x.tenant_id, x.project_id, x.customer_id, x.company_id },
                        principalSchema: "projects",
                        principalTable: "project",
                        principalColumns: new[] { "tenant_id", "id", "customer_id", "company_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_project_revision_tenant_id_project_id_customer_id_company_id",
                schema: "projects",
                table: "project_revision",
                columns: new[] { "tenant_id", "project_id", "customer_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ux_project_close",
                schema: "projects",
                table: "project_revision",
                columns: new[] { "tenant_id", "project_id" },
                unique: true,
                filter: "kind = 'close'");

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON projects.project_revision TO craftos_host_runtime;
                ALTER TABLE projects.project_revision ENABLE ROW LEVEL SECURITY;
                ALTER TABLE projects.project_revision FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON projects.project_revision AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = ANY(string_to_array(current_setting('craftos.companies', true), ',')::uuid[]));
                CREATE POLICY authorized_read ON projects.project_revision FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.projects', true) IN ('directory','register'));
                CREATE POLICY authorized_append ON projects.project_revision FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.projects', true) = 'register' AND current_setting('craftos.project_change', true) = kind);

                CREATE FUNCTION projects.project_work_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN projects.order_documents_grants_ok() AND (
                    SELECT count(*) = 1 AND bool_and(
                        c.relowner = to_regrole('craftos_projects_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'projects'::regnamespace
                        AND c.relname IN ('project_revision'));
                REVOKE ALL ON FUNCTION projects.project_work_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION projects.project_work_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION projects.project_work_grants_ok();
                """);
            migrationBuilder.DropTable(
                name: "project_revision",
                schema: "projects");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_project_tenant_id_id_customer_id_company_id",
                schema: "projects",
                table: "project");
        }
    }
}

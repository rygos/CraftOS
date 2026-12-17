using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Projects.Migrations
{
    /// <inheritdoc />
    public partial class ProjectDirectory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "project",
                schema: "projects",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_project", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_project_name", "length(btrim(name)) > 0");
                    table.CheckConstraint("ck_project_number", "number ~ '^[A-Z0-9][A-Z0-9_.-]{0,31}$'");
                });

            migrationBuilder.CreateIndex(
                name: "ix_project_customer",
                schema: "projects",
                table: "project",
                columns: new[] { "tenant_id", "customer_id", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_company_project",
                schema: "projects",
                table: "project",
                columns: new[] { "tenant_id", "company_id", "number" },
                unique: true);

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON projects.project TO craftos_host_runtime;
                ALTER TABLE projects.project ENABLE ROW LEVEL SECURITY;
                ALTER TABLE projects.project FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON projects.project AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.projects', true) IN ('directory','register')
                       AND company_id = ANY(string_to_array(current_setting('craftos.companies', true), ',')::uuid[]));
                CREATE POLICY authorized_read ON projects.project FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON projects.project FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.projects', true) = 'register' AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid);

                CREATE FUNCTION projects.directory_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid) = 1 AND bool_and(
                        c.relowner = to_regrole('craftos_projects_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'DELETE') = false
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE WITH GRANT OPTION')
                        AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') =
                            (false))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'projects'::regnamespace
                      AND c.relname IN ('project')
                      AND a.attnum > 0 AND NOT a.attisdropped
                );
                REVOKE ALL ON FUNCTION projects.directory_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION projects.directory_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION projects.directory_grants_ok();");
            migrationBuilder.DropTable(
                name: "project",
                schema: "projects");
        }
    }
}

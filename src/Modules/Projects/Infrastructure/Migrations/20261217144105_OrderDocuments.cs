using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Projects.Migrations
{
    /// <inheritdoc />
    public partial class OrderDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "number_assignment",
                schema: "projects",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false),
                    series_revision = table.Column<long>(type: "bigint", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_number_assignment", x => new { x.tenant_id, x.order_id });
                    table.CheckConstraint("ck_number_assignment", "series_revision >= 0 AND sequence BETWEEN 1 AND 999999999999");
                    table.ForeignKey(
                        name: "fk_assignment_order",
                        columns: x => new { x.tenant_id, x.order_id, x.company_id, x.customer_id },
                        principalSchema: "projects",
                        principalTable: "customer_order",
                        principalColumns: new[] { "tenant_id", "id", "company_id", "customer_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_letter",
                schema: "projects",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    content = table.Column<string>(type: "character varying(1048576)", maxLength: 1048576, nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_order_letter", x => new { x.tenant_id, x.order_id });
                    table.CheckConstraint("ck_letter_digest", "digest ~ '^[0-9A-F]{64}$' AND length(content) > 0");
                    table.ForeignKey(
                        name: "fk_letter_order",
                        columns: x => new { x.tenant_id, x.order_id, x.company_id, x.customer_id },
                        principalSchema: "projects",
                        principalTable: "customer_order",
                        principalColumns: new[] { "tenant_id", "id", "company_id", "customer_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_series",
                schema: "projects",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    pattern = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    digits = table.Column<int>(type: "integer", nullable: false),
                    first = table.Column<long>(type: "bigint", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_order_series", x => new { x.tenant_id, x.company_id, x.revision });
                    table.CheckConstraint("ck_series_counter", "revision >= 1 AND digits BETWEEN 1 AND 12 AND first BETWEEN 1 AND 999999999999");
                    table.CheckConstraint("ck_series_reason", "length(btrim(reason)) > 0");
                });

            migrationBuilder.CreateIndex(
                name: "IX_number_assignment_tenant_id_order_id_company_id_customer_id",
                schema: "projects",
                table: "number_assignment",
                columns: new[] { "tenant_id", "order_id", "company_id", "customer_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_assignment_retry",
                schema: "projects",
                table: "number_assignment",
                columns: new[] { "tenant_id", "company_id", "actor_id", "request_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_assignment_serial",
                schema: "projects",
                table: "number_assignment",
                columns: new[] { "tenant_id", "company_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_order_letter_tenant_id_order_id_company_id_customer_id",
                schema: "projects",
                table: "order_letter",
                columns: new[] { "tenant_id", "order_id", "company_id", "customer_id" },
                unique: true);

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON projects.order_series TO craftos_host_runtime;
                ALTER TABLE projects.order_series ENABLE ROW LEVEL SECURITY;
                ALTER TABLE projects.order_series FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON projects.order_series AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = ANY(string_to_array(current_setting('craftos.companies', true), ',')::uuid[]));
                CREATE POLICY authorized_read ON projects.order_series FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.projects', true) IN ('read','edit'));
                CREATE POLICY authorized_append ON projects.order_series FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.projects', true) = 'edit' AND current_setting('craftos.order_settings', true) = 'allow');
                GRANT SELECT, INSERT ON projects.number_assignment TO craftos_host_runtime;
                ALTER TABLE projects.number_assignment ENABLE ROW LEVEL SECURITY;
                ALTER TABLE projects.number_assignment FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON projects.number_assignment AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = ANY(string_to_array(current_setting('craftos.companies', true), ',')::uuid[]));
                CREATE POLICY authorized_read ON projects.number_assignment FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.projects', true) IN ('read','edit'));
                CREATE POLICY authorized_append ON projects.number_assignment FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.projects', true) = 'edit'
                       AND EXISTS (SELECT 1 FROM projects.customer_order o
                            WHERE o.tenant_id = number_assignment.tenant_id AND o.id = number_assignment.order_id
                                AND o.actor_id = number_assignment.actor_id AND o.company_id = number_assignment.company_id));
                GRANT SELECT, INSERT ON projects.order_letter TO craftos_host_runtime;
                ALTER TABLE projects.order_letter ENABLE ROW LEVEL SECURITY;
                ALTER TABLE projects.order_letter FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON projects.order_letter AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND company_id = ANY(string_to_array(current_setting('craftos.companies', true), ',')::uuid[]));
                CREATE POLICY authorized_read ON projects.order_letter FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.projects', true) IN ('read','edit'));
                CREATE POLICY authorized_append ON projects.order_letter FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.projects', true) = 'edit' AND current_setting('craftos.order_issue', true) = 'allow');

                CREATE FUNCTION projects.order_documents_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN projects.order_origin_grants_ok() AND (
                    SELECT count(*) = 3 AND bool_and(
                        c.relowner = to_regrole('craftos_projects_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'projects'::regnamespace
                        AND c.relname IN ('order_series', 'number_assignment', 'order_letter'))
                    AND (SELECT count(*) = 2 FROM pg_index i WHERE i.indisvalid AND i.indisunique
                        AND i.indexrelid IN (to_regclass('projects.ux_assignment_serial'),to_regclass('projects.ux_assignment_retry')))
                    AND (SELECT count(*) = 2 FROM pg_constraint k WHERE k.confrelid = to_regclass('projects.customer_order')
                        AND k.convalidated AND k.contype = 'f' AND k.conname IN ('fk_assignment_order','fk_letter_order'));
                REVOKE ALL ON FUNCTION projects.order_documents_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION projects.order_documents_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION projects.order_documents_grants_ok();
                """);
            migrationBuilder.DropTable(
                name: "number_assignment",
                schema: "projects");

            migrationBuilder.DropTable(
                name: "order_letter",
                schema: "projects");

            migrationBuilder.DropTable(
                name: "order_series",
                schema: "projects");
        }
    }
}

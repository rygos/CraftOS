using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Communication.Migrations
{
    /// <inheritdoc />
    public partial class CustomerMessages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "communication");

            migrationBuilder.CreateTable(
                name: "customer_message",
                schema: "communication",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: true),
                    scope_kind = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    subject = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    body = table.Column<string>(type: "character varying(4096)", maxLength: 4096, nullable: false),
                    @private = table.Column<bool>(name: "private", type: "boolean", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer_message", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_message_body", "length(btrim(body)) > 0");
                    table.CheckConstraint("ck_message_scope", "(scope_kind = 'tenant' AND company_id IS NULL) OR (scope_kind = 'company' AND company_id IS NOT NULL)");
                    table.CheckConstraint("ck_message_subject", "length(btrim(subject)) > 0");
                });

            migrationBuilder.CreateIndex(
                name: "ix_message_history",
                schema: "communication",
                table: "customer_message",
                columns: new[] { "tenant_id", "customer_id", "occurred_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_actor_message",
                schema: "communication",
                table: "customer_message",
                columns: new[] { "tenant_id", "actor_id", "request_id" },
                unique: true);

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON communication.customer_message TO craftos_host_runtime;
                ALTER TABLE communication.customer_message ENABLE ROW LEVEL SECURITY;
                ALTER TABLE communication.customer_message FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON communication.customer_message AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.communication', true) IN ('read','edit')
                       AND ((scope_kind = 'tenant' AND company_id IS NULL
                             AND current_setting('craftos.tenant_messages', true) IN ('read','edit'))
                         OR (scope_kind = 'company'
                             AND company_id = ANY(string_to_array(current_setting('craftos.companies', true), ',')::uuid[])))
                       AND (NOT private OR actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid));
                CREATE POLICY posting_scope ON communication.customer_message AS RESTRICTIVE FOR INSERT TO craftos_host_runtime
                    WITH CHECK (scope_kind = 'company' OR current_setting('craftos.tenant_messages', true) = 'edit');
                CREATE POLICY authorized_read ON communication.customer_message FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON communication.customer_message FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.communication', true) = 'edit' AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid);

                CREATE FUNCTION communication.runtime_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid) = 1 AND bool_and(
                        c.relowner = to_regrole('craftos_communication_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'DELETE') = false
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE WITH GRANT OPTION')
                        AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') =
                            (false))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'communication'::regnamespace
                      AND c.relname IN ('customer_message')
                      AND a.attnum > 0 AND NOT a.attisdropped
                );
                REVOKE ALL ON FUNCTION communication.runtime_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION communication.runtime_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION communication.runtime_grants_ok();
                """);
            migrationBuilder.DropTable(
                name: "customer_message",
                schema: "communication");
        }
    }
}

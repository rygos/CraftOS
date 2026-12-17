using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Communication.Migrations
{
    /// <inheritdoc />
    public partial class InternalTasks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_customer_message_tenant_id_id_customer_id",
                schema: "communication",
                table: "customer_message",
                columns: new[] { "tenant_id", "id", "customer_id" });

            migrationBuilder.CreateTable(
                name: "internal_task",
                schema: "communication",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_membership = table.Column<Guid>(type: "uuid", nullable: false),
                    responsible_id = table.Column<Guid>(type: "uuid", nullable: false),
                    responsible_membership = table.Column<Guid>(type: "uuid", nullable: false),
                    responsible_name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    due = table.Column<DateOnly>(type: "date", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_internal_task", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("AK_internal_task_tenant_id_id_responsible_id_responsible_membe~", x => new { x.tenant_id, x.id, x.responsible_id, x.responsible_membership });
                    table.CheckConstraint("ck_task_title", "length(btrim(title)) > 0");
                    table.ForeignKey(
                        name: "fk_task_message",
                        columns: x => new { x.tenant_id, x.message_id, x.customer_id },
                        principalSchema: "communication",
                        principalTable: "customer_message",
                        principalColumns: new[] { "tenant_id", "id", "customer_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "task_completion",
                schema: "communication",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    completed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_task_completion", x => new { x.tenant_id, x.task_id });
                    table.ForeignKey(
                        name: "fk_completion_assignee",
                        columns: x => new { x.tenant_id, x.task_id, x.actor_id, x.membership_id },
                        principalSchema: "communication",
                        principalTable: "internal_task",
                        principalColumns: new[] { "tenant_id", "id", "responsible_id", "responsible_membership" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_internal_task_tenant_id_message_id_customer_id",
                schema: "communication",
                table: "internal_task",
                columns: new[] { "tenant_id", "message_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_tasks_customer",
                schema: "communication",
                table: "internal_task",
                columns: new[] { "tenant_id", "customer_id", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_task_request",
                schema: "communication",
                table: "internal_task",
                columns: new[] { "tenant_id", "actor_id", "request_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_task_completion_tenant_id_task_id_actor_id_membership_id",
                schema: "communication",
                table: "task_completion",
                columns: new[] { "tenant_id", "task_id", "actor_id", "membership_id" });

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON communication.internal_task TO craftos_host_runtime;
                ALTER TABLE communication.internal_task ENABLE ROW LEVEL SECURITY;
                ALTER TABLE communication.internal_task FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON communication.internal_task AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND (company_id IS NULL OR company_id = ANY(string_to_array(current_setting('craftos.companies', true), ',')::uuid[]))
                       AND ((actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                             AND actor_membership = nullif(current_setting('craftos.membership_id', true), '')::uuid)
                         OR (responsible_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                             AND responsible_membership = nullif(current_setting('craftos.membership_id', true), '')::uuid)));
                CREATE POLICY authorized_read ON communication.internal_task FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.internal_tasks', true) IN ('assign','tasks','finish'));
                CREATE POLICY authorized_append ON communication.internal_task FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.internal_tasks', true) = 'assign'
                       AND actor_membership = nullif(current_setting('craftos.membership_id', true), '')::uuid
                       AND EXISTS (SELECT 1 FROM communication.customer_message m WHERE m.tenant_id = internal_task.tenant_id
                           AND m.id = internal_task.message_id AND m.customer_id = internal_task.customer_id
                           AND m.company_id IS NOT DISTINCT FROM internal_task.company_id
                           AND (NOT m.private OR m.actor_id = internal_task.responsible_id)));
                GRANT SELECT, INSERT ON communication.task_completion TO craftos_host_runtime;
                ALTER TABLE communication.task_completion ENABLE ROW LEVEL SECURITY;
                ALTER TABLE communication.task_completion FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON communication.task_completion AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND EXISTS (SELECT 1 FROM communication.internal_task t WHERE t.tenant_id = task_completion.tenant_id
                           AND t.id = task_completion.task_id));
                CREATE POLICY authorized_read ON communication.task_completion FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.internal_tasks', true) IN ('assign','tasks','finish'));
                CREATE POLICY authorized_append ON communication.task_completion FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.internal_tasks', true) = 'finish'
                       AND membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid);

                CREATE FUNCTION communication.task_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN communication.runtime_grants_ok() AND (
                    SELECT count(*) = 2 AND bool_and(
                        c.relowner = to_regrole('craftos_communication_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'communication'::regnamespace
                        AND c.relname IN ('internal_task', 'task_completion'))
                    ;
                REVOKE ALL ON FUNCTION communication.task_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION communication.task_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION communication.task_grants_ok();
                """);
            migrationBuilder.DropTable(
                name: "task_completion",
                schema: "communication");

            migrationBuilder.DropTable(
                name: "internal_task",
                schema: "communication");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_customer_message_tenant_id_id_customer_id",
                schema: "communication",
                table: "customer_message");
        }
    }
}

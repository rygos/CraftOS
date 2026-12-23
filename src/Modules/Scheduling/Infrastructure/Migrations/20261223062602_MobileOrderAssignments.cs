using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Scheduling.Migrations
{
    /// <inheritdoc />
    public partial class MobileOrderAssignments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mobile_order_assignment",
                schema: "scheduling",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    appointment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    previous_revision = table.Column<long>(type: "bigint", nullable: true),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    withdrawn = table.Column<bool>(type: "boolean", nullable: false),
                    allocation_revision = table.Column<long>(type: "bigint", nullable: false),
                    team_id = table.Column<Guid>(type: "uuid", nullable: true),
                    employee_revision = table.Column<long>(type: "bigint", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_revision = table.Column<long>(type: "bigint", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    package_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    site_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mobile_order_assignment", x => new { x.tenant_id, x.company_id, x.branch_id, x.appointment_id, x.employee_id, x.revision });
                    table.CheckConstraint("ck_mobile_order_ids", "'00000000-0000-0000-0000-000000000000'::uuid NOT IN (tenant_id, company_id, branch_id, appointment_id, employee_id, id, request_id, COALESCE(team_id, branch_id), user_id, membership_id, customer_id, project_id, task_id, package_id, order_id, site_id, actor_id, actor_membership_id)");
                    table.CheckConstraint("ck_mobile_order_revisions", "allocation_revision > 0 AND employee_revision > 0 AND project_revision > 0 AND ((revision = 1 AND previous_revision IS NULL AND NOT withdrawn) OR (revision > 1 AND previous_revision IS NOT NULL AND previous_revision = revision - 1))");
                    table.ForeignKey(
                        name: "fk_mobile_order_allocation",
                        columns: x => new { x.tenant_id, x.company_id, x.appointment_id, x.allocation_revision },
                        principalSchema: "scheduling",
                        principalTable: "allocation",
                        principalColumns: new[] { "tenant_id", "company_id", "appointment_id", "revision" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mobile_order_previous",
                        columns: x => new { x.tenant_id, x.company_id, x.branch_id, x.appointment_id, x.employee_id, x.previous_revision },
                        principalSchema: "scheduling",
                        principalTable: "mobile_order_assignment",
                        principalColumns: new[] { "tenant_id", "company_id", "branch_id", "appointment_id", "employee_id", "revision" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_mobile_order_assignment_tenant_id_company_id_appointment_id~",
                schema: "scheduling",
                table: "mobile_order_assignment",
                columns: new[] { "tenant_id", "company_id", "appointment_id", "allocation_revision" });

            migrationBuilder.CreateIndex(
                name: "IX_mobile_order_assignment_tenant_id_company_id_branch_id_appo~",
                schema: "scheduling",
                table: "mobile_order_assignment",
                columns: new[] { "tenant_id", "company_id", "branch_id", "appointment_id", "employee_id", "previous_revision" });

            migrationBuilder.CreateIndex(
                name: "ix_mobile_order_person",
                schema: "scheduling",
                table: "mobile_order_assignment",
                columns: new[] { "tenant_id", "company_id", "branch_id", "employee_id", "project_id" });

            migrationBuilder.CreateIndex(
                name: "ux_mobile_order_id",
                schema: "scheduling",
                table: "mobile_order_assignment",
                columns: new[] { "tenant_id", "company_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_mobile_order_request",
                schema: "scheduling",
                table: "mobile_order_assignment",
                columns: new[] { "tenant_id", "company_id", "request_id" },
                unique: true);

            migrationBuilder.Sql("""
                REVOKE ALL ON scheduling.mobile_order_assignment FROM PUBLIC;
                GRANT SELECT (tenant_id, company_id, branch_id, appointment_id, employee_id, revision, id,
                        request_id, withdrawn, allocation_revision, team_id, employee_revision, user_id, membership_id,
                        customer_id, project_id, project_revision, task_id, package_id, order_id, site_id),
                      INSERT (tenant_id, company_id, branch_id, appointment_id, employee_id, revision, previous_revision,
                        id, request_id, withdrawn, allocation_revision, team_id, employee_revision, user_id, membership_id,
                        customer_id, project_id, project_revision, task_id, package_id, order_id, site_id,
                        actor_id, actor_membership_id, occurred_at)
                    ON scheduling.mobile_order_assignment TO craftos_host_runtime;
                ALTER TABLE scheduling.mobile_order_assignment ENABLE ROW LEVEL SECURITY;
                ALTER TABLE scheduling.mobile_order_assignment FORCE ROW LEVEL SECURITY;

                -- Reuse the read-only booking context. Neither a normal calendar read nor a booking write
                -- supplies the extra personal/dispatch scope below.
                CREATE POLICY mobile_context ON scheduling.mobile_order_assignment AS RESTRICTIVE TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'scheduling.read'
                        AND tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                        AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                        AND branch_id = nullif(current_setting('craftos.mobile_branch', true), '')::uuid
                        AND employee_id = nullif(current_setting('craftos.mobile_employee', true), '')::uuid
                        AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                        AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL);
                CREATE POLICY mobile_self ON scheduling.mobile_order_assignment FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.mobile_action', true) = 'self'
                        AND user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                        AND membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                        AND employee_revision = nullif(current_setting('craftos.mobile_staff_version', true), '')::bigint);
                CREATE POLICY mobile_dispatch ON scheduling.mobile_order_assignment FOR SELECT TO craftos_host_runtime
                    USING (appointment_id = nullif(current_setting('craftos.mobile_appointment', true), '')::uuid
                        AND (current_setting('craftos.mobile_action', true) IN ('assign', 'withdraw')
                            OR (current_setting('craftos.mobile_action', true) = 'receipt'
                                AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                                AND actor_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                                AND request_id = nullif(current_setting('craftos.mobile_request', true), '')::uuid)));
                CREATE POLICY mobile_append ON scheduling.mobile_order_assignment FOR INSERT TO craftos_host_runtime
                    WITH CHECK (appointment_id = nullif(current_setting('craftos.mobile_appointment', true), '')::uuid
                        AND request_id = nullif(current_setting('craftos.mobile_request', true), '')::uuid
                        AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                        AND actor_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                        AND ((withdrawn AND current_setting('craftos.mobile_action', true) = 'withdraw'
                            AND EXISTS (SELECT 1 FROM scheduling.mobile_order_assignment prior
                                WHERE prior.appointment_id = mobile_order_assignment.appointment_id
                                  AND prior.revision = mobile_order_assignment.previous_revision AND NOT prior.withdrawn
                                  AND (prior.allocation_revision, prior.team_id, prior.employee_revision, prior.user_id,
                                       prior.membership_id, prior.customer_id, prior.project_id, prior.project_revision,
                                       prior.task_id, prior.package_id, prior.order_id, prior.site_id)
                                      IS NOT DISTINCT FROM
                                      (mobile_order_assignment.allocation_revision, mobile_order_assignment.team_id,
                                       mobile_order_assignment.employee_revision, mobile_order_assignment.user_id,
                                       mobile_order_assignment.membership_id, mobile_order_assignment.customer_id,
                                       mobile_order_assignment.project_id, mobile_order_assignment.project_revision,
                                       mobile_order_assignment.task_id, mobile_order_assignment.package_id,
                                       mobile_order_assignment.order_id, mobile_order_assignment.site_id)))
                          OR (NOT withdrawn AND current_setting('craftos.mobile_action', true) = 'assign'
                            AND user_id = nullif(current_setting('craftos.mobile_target', true), '')::uuid
                            AND membership_id = nullif(current_setting('craftos.mobile_member', true), '')::uuid
                            AND employee_revision = nullif(current_setting('craftos.mobile_staff_version', true), '')::bigint
                            AND EXISTS (SELECT 1 FROM scheduling.allocation a JOIN scheduling.appointment b
                                ON (b.tenant_id, b.company_id, b.id, b.revision) =
                                   (a.tenant_id, a.company_id, a.appointment_id, a.revision)
                                WHERE a.tenant_id = mobile_order_assignment.tenant_id
                                  AND a.company_id = mobile_order_assignment.company_id
                                  AND a.appointment_id = mobile_order_assignment.appointment_id
                                  AND a.revision = mobile_order_assignment.allocation_revision
                                  AND mobile_order_assignment.employee_id = ANY(a.members)
                                  AND NOT b.cancelled AND b.private_member_id IS NULL
                                  AND b.employee_id = ANY(a.members)
                                  AND (mobile_order_assignment.team_id IS NOT NULL OR
                                       (b.employee_id = mobile_order_assignment.employee_id AND cardinality(a.members) = 1))
                                  AND b.content->>'Status' IN ('planned', 'confirmed')
                                  AND (b.content->>'Private')::boolean IS FALSE
                                  AND (b.content->>'BranchId')::uuid = mobile_order_assignment.branch_id
                                  AND (a.content#>>'{Requirements,TeamId}')::uuid IS NOT DISTINCT FROM mobile_order_assignment.team_id
                                  AND NOT EXISTS (SELECT 1 FROM scheduling.appointment later
                                      WHERE later.tenant_id = b.tenant_id AND later.company_id = b.company_id
                                        AND later.id = b.id AND later.revision > b.revision)))));

                CREATE FUNCTION scheduling.mobile_orders_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT c.relowner = to_regrole('craftos_scheduling_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid,
                            'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 25 AND bool_and(
                            has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'INSERT')
                            AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'SELECT') =
                                (a.attname NOT IN ('actor_id', 'actor_membership_id', 'occurred_at', 'previous_revision')))
                            FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped)
                        AND (SELECT count(*) = 4 AND bool_and(p.polroles = ARRAY[to_regrole('craftos_host_runtime')::oid])
                            AND count(*) FILTER (WHERE NOT p.polpermissive AND p.polcmd = '*' AND p.polname = 'mobile_context') = 1
                            AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'r'
                                AND p.polname IN ('mobile_self', 'mobile_dispatch')) = 2
                            AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'a' AND p.polname = 'mobile_append') = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid)
                    FROM pg_class c WHERE c.oid = 'scheduling.mobile_order_assignment'::regclass);
                REVOKE ALL ON FUNCTION scheduling.mobile_orders_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION scheduling.mobile_orders_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Mobile Auftragszuordnungen und Entzüge müssen nachvollziehbar bleiben.");
    }
}

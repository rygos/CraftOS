using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.HumanResources.Migrations
{
    /// <inheritdoc />
    public partial class WarningRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                -- No new table or column grants. Retain the restrictive tenant/company/employee
                -- context and the current, pinned assignment filter of the personal projection.
                ALTER POLICY own_rules ON personnel.work_assignment
                    USING (current_setting('craftos.operation', true) = 'personnel.workmodel.self'
                        OR (current_setting('craftos.operation', true) = 'personnel.workmodel.warning'
                            AND employee_id <> nullif(current_setting('craftos.reviewer_id', true), '')::uuid
                            AND nullif(current_setting('craftos.branch_id', true), '')::uuid IS NOT NULL
                            AND nullif(current_setting('craftos.membership_id', true), '')::uuid
                                <> nullif(current_setting('craftos.subject_membership_id', true), '')::uuid));
                ALTER POLICY own_rules ON personnel.work_model
                    USING (current_setting('craftos.operation', true) IN
                            ('personnel.workmodel.self','personnel.workmodel.warning')
                       AND EXISTS (SELECT FROM personnel.work_assignment a
                           WHERE a.tenant_id = work_model.tenant_id AND a.company_id = work_model.company_id
                             AND a.model_id = work_model.id AND a.model_revision = work_model.revision
                             AND a.employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                             AND NOT a.revoked AND NOT EXISTS (SELECT FROM personnel.work_assignment n
                                 WHERE n.tenant_id = a.tenant_id AND n.company_id = a.company_id
                                   AND n.employee_id = a.employee_id AND n.id = a.id AND n.revision > a.revision)));

                -- The number of work-model policies is unchanged. Require the additional
                -- scoped read on both tables before a host can report an empty review list.
                CREATE FUNCTION personnel.warning_rules_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 2 AND bool_and(p.polpermissive AND p.polcmd = 'r'
                        AND p.polroles = ARRAY[to_regrole('craftos_host_runtime')::oid]
                        AND strpos(pg_get_expr(p.polqual, p.polrelid), 'personnel.workmodel.warning') > 0)
                    FROM pg_policy p WHERE p.polname = 'own_rules' AND p.polrelid IN
                        ('personnel.work_model'::regclass, 'personnel.work_assignment'::regclass));
                REVOKE ALL ON FUNCTION personnel.warning_rules_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION personnel.warning_rules_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new System.NotSupportedException("Geprüfte Modellstände müssen weiterhin auswertbar bleiben.");
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.HumanResources.Migrations
{
    /// <inheritdoc />
    public partial class QualificationDirectory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "qualification_kind",
                schema: "personnel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "character varying(90)", maxLength: 90, nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_qualification_kind", x => new { x.tenant_id, x.id, x.revision });
                    table.CheckConstraint("ck_qualification_kind", "revision > 0 AND length(btrim(name)) > 0");
                });

            migrationBuilder.CreateTable(
                name: "qualification_assignment",
                schema: "personnel",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    qualification_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind_revision = table.Column<long>(type: "bigint", nullable: false),
                    valid_from = table.Column<DateOnly>(type: "date", nullable: false),
                    valid_through = table.Column<DateOnly>(type: "date", nullable: false),
                    revoked = table.Column<bool>(type: "boolean", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_qualification_assignment", x => new { x.tenant_id, x.company_id, x.employee_id, x.id, x.revision });
                    table.CheckConstraint("ck_qualification_assignment", "revision > 0 AND valid_from <= valid_through AND valid_from >= DATE '2000-01-01' AND valid_through <= DATE '2199-12-31' AND (revision > 1 OR NOT revoked)");
                    table.ForeignKey(
                        name: "fk_assignment_employee",
                        columns: x => new { x.tenant_id, x.company_id, x.employee_id },
                        principalSchema: "personnel",
                        principalTable: "employee",
                        principalColumns: new[] { "tenant_id", "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_assignment_kind",
                        columns: x => new { x.tenant_id, x.qualification_id, x.kind_revision },
                        principalSchema: "personnel",
                        principalTable: "qualification_kind",
                        principalColumns: new[] { "tenant_id", "id", "revision" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_assignment_kind",
                schema: "personnel",
                table: "qualification_assignment",
                columns: new[] { "tenant_id", "qualification_id", "kind_revision" });

            migrationBuilder.Sql("""
                REVOKE ALL ON personnel.qualification_kind, personnel.qualification_assignment FROM PUBLIC;
                GRANT SELECT (tenant_id, id, revision, name, active),
                      INSERT (tenant_id, id, revision, name, active, actor_id, occurred_at)
                    ON personnel.qualification_kind TO craftos_host_runtime;
                GRANT SELECT (tenant_id, company_id, employee_id, id, revision, qualification_id, kind_revision,
                              valid_from, valid_through, revoked, actor_membership_id, occurred_at),
                      INSERT (tenant_id, company_id, employee_id, id, revision, qualification_id, kind_revision,
                              valid_from, valid_through, revoked, actor_id, actor_membership_id, occurred_at)
                    ON personnel.qualification_assignment TO craftos_host_runtime;

                ALTER TABLE personnel.qualification_kind ENABLE ROW LEVEL SECURITY;
                ALTER TABLE personnel.qualification_kind FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON personnel.qualification_kind AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.company_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL);
                CREATE POLICY kinds ON personnel.qualification_kind FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('personnel.qualification.read',
                        'personnel.qualification.manage', 'personnel.qualification.edit', 'personnel.qualification.select'));
                CREATE POLICY append_kind ON personnel.qualification_kind FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'personnel.qualification.manage'
                        AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid);

                ALTER TABLE personnel.qualification_assignment ENABLE ROW LEVEL SECURITY;
                ALTER TABLE personnel.qualification_assignment FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON personnel.qualification_assignment AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL);
                CREATE POLICY history ON personnel.qualification_assignment FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) IN ('personnel.qualification.read',
                        'personnel.qualification.edit'));
                CREATE POLICY planning_check ON personnel.qualification_assignment FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.operation', true) = 'personnel.qualification.check'
                       AND qualification_id = nullif(current_setting('craftos.qualification_id', true), '')::uuid);
                CREATE POLICY append_assignment ON personnel.qualification_assignment FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'personnel.qualification.edit'
                       AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND actor_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid);

                CREATE FUNCTION personnel.qualification_directory_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 2 AND bool_and(
                        c.relowner = to_regrole('craftos_personnel_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid,
                            'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT bool_and(has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'INSERT')
                            AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'SELECT') =
                                (a.attname <> 'actor_id' AND (c.relname <> 'qualification_kind' OR a.attname <> 'occurred_at')))
                            FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped)
                        AND (SELECT count(*) FILTER (WHERE NOT p.polpermissive AND p.polcmd = '*') = 1
                            AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'a') = 1
                            AND count(*) FILTER (WHERE p.polpermissive AND p.polcmd = 'r') =
                                CASE c.relname WHEN 'qualification_kind' THEN 1 ELSE 2 END
                            AND count(*) = CASE c.relname WHEN 'qualification_kind' THEN 3 ELSE 4 END
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'personnel'::regnamespace
                        AND c.relname IN ('qualification_kind', 'qualification_assignment'));
                REVOKE ALL ON FUNCTION personnel.qualification_directory_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION personnel.qualification_directory_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION personnel.qualification_directory_grants_ok();");
            migrationBuilder.DropTable(
                name: "qualification_assignment",
                schema: "personnel");

            migrationBuilder.DropTable(
                name: "qualification_kind",
                schema: "personnel");
        }
    }
}

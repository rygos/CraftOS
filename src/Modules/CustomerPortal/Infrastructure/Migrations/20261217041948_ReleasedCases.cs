using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.CustomerPortal.Migrations
{
    /// <inheritdoc />
    public partial class ReleasedCases : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "portal");

            migrationBuilder.CreateTable(
                name: "case_grant",
                schema: "portal",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    label = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    revoked_by = table.Column<Guid>(type: "uuid", nullable: true),
                    revoked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_case_grant", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_case_label", "length(btrim(label)) > 0");
                    table.CheckConstraint("ck_case_revoked", "(revoked_by IS NULL) = (revoked_at IS NULL)");
                });

            migrationBuilder.CreateTable(
                name: "case_rating",
                schema: "portal",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    grant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    score = table.Column<int>(type: "integer", nullable: false),
                    comment = table.Column<string>(type: "character varying(800)", maxLength: 800, nullable: true),
                    submitted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_case_rating", x => new { x.tenant_id, x.grant_id });
                    table.CheckConstraint("ck_rating_scale", "score BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "fk_rating_release",
                        columns: x => new { x.tenant_id, x.grant_id },
                        principalSchema: "portal",
                        principalTable: "case_grant",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_own_cases",
                schema: "portal",
                table: "case_grant",
                columns: new[] { "tenant_id", "user_id", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_released_order",
                schema: "portal",
                table: "case_grant",
                columns: new[] { "tenant_id", "customer_id", "order_id" });

            migrationBuilder.CreateIndex(
                name: "ux_active_release",
                schema: "portal",
                table: "case_grant",
                columns: new[] { "tenant_id", "order_id", "user_id" },
                unique: true,
                filter: "revoked_at IS NULL");

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT, UPDATE (revoked_at, revoked_by) ON portal.case_grant TO craftos_host_runtime;
                GRANT SELECT, INSERT ON portal.case_rating TO craftos_host_runtime;
                ALTER TABLE portal.case_grant ENABLE ROW LEVEL SECURITY;
                ALTER TABLE portal.case_grant FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON portal.case_grant AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND ((current_setting('craftos.portal', true) = 'own' AND user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid AND revoked_at IS NULL)
                         OR (current_setting('craftos.portal', true) IN ('manage','results') AND company_id = ANY(string_to_array(current_setting('craftos.companies', true), ',')::uuid[]))));
                CREATE POLICY authorized_read ON portal.case_grant FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON portal.case_grant FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.portal', true) = 'manage');
                ALTER TABLE portal.case_rating ENABLE ROW LEVEL SECURITY;
                ALTER TABLE portal.case_rating FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON portal.case_rating AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND current_setting('craftos.portal', true) IN ('own','results')
                       AND EXISTS (SELECT FROM portal.case_grant g WHERE g.tenant_id = case_rating.tenant_id
                                   AND g.id = case_rating.grant_id));
                CREATE POLICY authorized_read ON portal.case_rating FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON portal.case_rating FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.portal', true) = 'own');

                CREATE POLICY assigned_lock ON portal.case_grant FOR UPDATE TO craftos_host_runtime
                    USING (current_setting('craftos.portal', true) = 'own' AND user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid AND revoked_at IS NULL)
                    WITH CHECK (false);
                CREATE POLICY initial_case ON portal.case_grant AS RESTRICTIVE FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid AND user_id <> actor_id AND revoked_at IS NULL);
                CREATE POLICY revoke_case ON portal.case_grant AS RESTRICTIVE FOR UPDATE TO craftos_host_runtime
                    USING (revoked_at IS NULL) WITH CHECK (revoked_at IS NOT NULL AND revoked_by = nullif(current_setting('craftos.actor_id', true), '')::uuid);

                CREATE FUNCTION portal.runtime_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid) = 2 AND bool_and(
                        c.relowner = to_regrole('craftos_portal_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'DELETE') = false
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE WITH GRANT OPTION')
                        AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') =
                            ((c.relname = 'case_grant' AND a.attname IN ('revoked_at','revoked_by'))))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'portal'::regnamespace
                      AND c.relname IN ('case_grant','case_rating')
                      AND a.attnum > 0 AND NOT a.attisdropped
                );
                REVOKE ALL ON FUNCTION portal.runtime_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION portal.runtime_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION portal.runtime_grants_ok();
                """);
            migrationBuilder.DropTable(
                name: "case_rating",
                schema: "portal");

            migrationBuilder.DropTable(
                name: "case_grant",
                schema: "portal");
        }
    }
}

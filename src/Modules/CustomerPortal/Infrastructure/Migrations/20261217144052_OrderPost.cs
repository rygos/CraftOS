using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.CustomerPortal.Migrations
{
    /// <inheritdoc />
    public partial class OrderPost : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "order_confirmation",
                schema: "portal",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    grant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sent_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    issued_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    content = table.Column<string>(type: "character varying(1048576)", maxLength: 1048576, nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_order_confirmation", x => new { x.tenant_id, x.grant_id });
                    table.CheckConstraint("ck_confirmation_digest", "digest ~ '^[0-9A-F]{64}$' AND length(content) > 0 AND sent_at >= issued_at");
                    table.ForeignKey(
                        name: "fk_confirmation_grant",
                        columns: x => new { x.tenant_id, x.grant_id },
                        principalSchema: "portal",
                        principalTable: "case_grant",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON portal.order_confirmation TO craftos_host_runtime;
                ALTER TABLE portal.order_confirmation ENABLE ROW LEVEL SECURITY;
                ALTER TABLE portal.order_confirmation FORCE ROW LEVEL SECURITY;
                CREATE POLICY context ON portal.order_confirmation AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND EXISTS (SELECT 1 FROM portal.case_grant g WHERE g.tenant_id = order_confirmation.tenant_id
                           AND g.id = order_confirmation.grant_id AND g.order_id = order_confirmation.order_id AND g.revoked_at IS NULL));
                CREATE POLICY authorized_read ON portal.order_confirmation FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.portal', true) IN ('manage','own'));
                CREATE POLICY authorized_append ON portal.order_confirmation FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.portal', true) = 'manage');

                CREATE FUNCTION portal.confirmation_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN portal.runtime_grants_ok() AND (
                    SELECT count(*) = 1 AND bool_and(
                        c.relowner = to_regrole('craftos_portal_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'portal'::regnamespace
                        AND c.relname IN ('order_confirmation'))
                    AND EXISTS (SELECT 1 FROM pg_constraint k WHERE k.conrelid = to_regclass('portal.order_confirmation')
                        AND k.confrelid = to_regclass('portal.case_grant') AND k.convalidated AND k.conname = 'fk_confirmation_grant');
                REVOKE ALL ON FUNCTION portal.confirmation_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION portal.confirmation_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION portal.confirmation_grants_ok();
                """);
            migrationBuilder.DropTable(
                name: "order_confirmation",
                schema: "portal");
        }
    }
}

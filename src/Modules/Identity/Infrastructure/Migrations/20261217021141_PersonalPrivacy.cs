using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Identity.Migrations
{
    /// <inheritdoc />
    public partial class PersonalPrivacy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "privacy_hold",
                schema: "identity",
                columns: table => new
                {
                    grant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    review_on = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_privacy_hold", x => x.grant_id);
                    table.CheckConstraint("ck_privacy_reason", "reason IN ('legal-obligation', 'legal-claim')");
                    table.ForeignKey(
                        name: "fk_hold_grant",
                        column: x => x.grant_id,
                        principalSchema: "identity",
                        principalTable: "access_grant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "privacy_receipt",
                schema: "identity",
                columns: table => new
                {
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    scope = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    removed = table.Column<int>(type: "integer", nullable: false),
                    blocked = table.Column<int>(type: "integer", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_privacy_receipt", x => new { x.case_id, x.action });
                    table.CheckConstraint("ck_privacy_action", "action IN ('disclose','erase')");
                    table.CheckConstraint("ck_privacy_counts", "removed >= 0 AND blocked >= 0");
                    table.CheckConstraint("ck_privacy_scope", "scope IN ('tenant','tenant-and-profile')");
                    table.ForeignKey(
                        name: "fk_privacy_user",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_privacy_subject",
                schema: "identity",
                table: "privacy_receipt",
                columns: new[] { "user_id", "tenant_id", "occurred_at" });

            migrationBuilder.Sql("""
                ALTER TABLE identity.privacy_hold ENABLE ROW LEVEL SECURITY;
                ALTER TABLE identity.privacy_hold FORCE ROW LEVEL SECURITY;
                ALTER TABLE identity.privacy_receipt ENABLE ROW LEVEL SECURITY;
                ALTER TABLE identity.privacy_receipt FORCE ROW LEVEL SECURITY;

                CREATE POLICY private_receipt ON identity.privacy_receipt TO craftos_host_runtime, craftos_identity_owner
                    USING (user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid);
                CREATE POLICY own_revoked ON identity.access_grant FOR SELECT TO craftos_identity_owner
                    USING (user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                       AND revoked_at IS NOT NULL);
                CREATE POLICY own_hold ON identity.privacy_hold FOR SELECT TO craftos_host_runtime, craftos_identity_owner
                    USING (EXISTS (SELECT 1 FROM identity.access_grant g WHERE g.id = grant_id
                        AND g.user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                        AND g.tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                        AND g.membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid));
                CREATE POLICY purge_revoked ON identity.access_grant FOR DELETE TO craftos_identity_owner
                    USING (user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                       AND revoked_at IS NOT NULL);

                GRANT SELECT ON identity.privacy_hold TO craftos_host_runtime;
                GRANT SELECT, INSERT ON identity.privacy_receipt TO craftos_host_runtime;

                CREATE FUNCTION identity.purge_revoked(request uuid, reviewed uuid[]) RETURNS integer
                LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path = pg_catalog, pg_temp
                AS $purge$
                    WITH removed AS (
                        DELETE FROM identity.access_grant g
                        USING identity.privacy_receipt r
                        WHERE r.case_id = request AND r.action = 'disclose'
                          AND r.occurred_at > clock_timestamp() - interval '5 minutes'
                          AND (g.user_id, g.tenant_id, g.membership_id) = (r.user_id, r.tenant_id, r.membership_id)
                          AND g.id = ANY(reviewed) AND g.revoked_at IS NOT NULL
                          AND NOT EXISTS (SELECT 1 FROM identity.privacy_hold h WHERE h.grant_id = g.id)
                          AND NOT EXISTS (SELECT 1 FROM identity.privacy_receipt done WHERE done.case_id = request AND done.action = 'erase')
                        RETURNING g.id
                    )
                    SELECT count(*)::integer FROM removed;
                $purge$;
                REVOKE ALL ON FUNCTION identity.purge_revoked(uuid,uuid[]) FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION identity.purge_revoked(uuid,uuid[]) TO craftos_host_runtime;

                CREATE FUNCTION identity.privacy_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid) = 2 AND bool_and(
                        c.relowner = to_regrole('craftos_identity_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'INSERT') = (c.relname = 'privacy_receipt')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE')
                        AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum,
                            'REFERENCES,UPDATE,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION'))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'identity'::regnamespace AND c.relname IN ('privacy_hold','privacy_receipt')
                      AND a.attnum > 0 AND NOT a.attisdropped
                ) AND EXISTS (
                    SELECT 1 FROM pg_proc p
                    WHERE p.oid = to_regprocedure('identity.purge_revoked(uuid,uuid[])')
                      AND p.proowner = to_regrole('craftos_identity_owner') AND p.prosecdef
                      AND p.proconfig = ARRAY['search_path=pg_catalog, pg_temp']
                      AND has_function_privilege('craftos_host_runtime', p.oid, 'EXECUTE')
                      AND NOT has_function_privilege('craftos_host_runtime', p.oid, 'EXECUTE WITH GRANT OPTION')
                      AND NOT EXISTS (SELECT FROM aclexplode(p.proacl) acl WHERE acl.grantee = 0)
                );
                REVOKE ALL ON FUNCTION identity.privacy_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION identity.privacy_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION identity.privacy_grants_ok();
                DROP FUNCTION identity.purge_revoked(uuid,uuid[]);
                DROP POLICY purge_revoked ON identity.access_grant;
                DROP POLICY own_revoked ON identity.access_grant;
                """);
            migrationBuilder.DropTable(
                name: "privacy_hold",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "privacy_receipt",
                schema: "identity");
        }
    }
}

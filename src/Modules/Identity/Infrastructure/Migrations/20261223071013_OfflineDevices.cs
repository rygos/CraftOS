using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Identity.Migrations
{
    /// <inheritdoc />
    public partial class OfflineDevices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "offline_revision",
                schema: "identity",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    device_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    workplace_stamp = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    recorded_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_offline_revision", x => new { x.user_id, x.tenant_id, x.membership_id, x.company_id, x.device_id, x.revision });
                    table.CheckConstraint("ck_offline_key", "key_digest ~ '^[0-9A-F]{64}$'");
                    table.CheckConstraint("ck_offline_workplace", "workplace_stamp ~ '^[0-9A-F]{64}$'");
                    table.CheckConstraint("ck_offline_time", "expires_at IS NULL OR (expires_at > recorded_at AND expires_at <= recorded_at + interval '720 hours')");
                    table.CheckConstraint("ck_offline_version", "revision > 0 AND (revision > 1 OR expires_at IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_offline_session",
                        column: x => x.session_id,
                        principalSchema: "identity",
                        principalTable: "access_grant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_offline_user",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_offline_revision_session_id",
                schema: "identity",
                table: "offline_revision",
                column: "session_id");

            migrationBuilder.CreateIndex(
                name: "uq_offline_key",
                schema: "identity",
                table: "offline_revision",
                columns: new[] { "user_id", "tenant_id", "membership_id", "company_id", "key_digest" },
                unique: true,
                filter: "revision = 1");

            migrationBuilder.CreateIndex(
                name: "uq_offline_request",
                schema: "identity",
                table: "offline_revision",
                columns: new[] { "user_id", "tenant_id", "membership_id", "company_id", "request_id" },
                unique: true);

            migrationBuilder.Sql("""
                REVOKE ALL ON identity.offline_revision FROM PUBLIC;
                ALTER TABLE identity.offline_revision ENABLE ROW LEVEL SECURITY;
                ALTER TABLE identity.offline_revision FORCE ROW LEVEL SECURITY;
                CREATE POLICY own_offline_history ON identity.offline_revision FOR SELECT TO craftos_host_runtime
                    USING (user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY append_offline_entry ON identity.offline_revision FOR INSERT TO craftos_host_runtime
                    WITH CHECK (user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND session_id = nullif(current_setting('craftos.offline_session', true), '')::uuid
                       AND workplace_stamp = nullif(current_setting('craftos.offline_workplace', true), '')
                       AND EXISTS (SELECT 1 FROM identity.access_grant g
                         WHERE g.id = session_id AND g.user_id = offline_revision.user_id
                           AND g.tenant_id IS NULL AND g.revoked_at IS NULL
                           AND g.expires_at > clock_timestamp() AND g.absolute_end > clock_timestamp()));

                GRANT SELECT (user_id, tenant_id, membership_id, company_id, device_id, revision,
                              request_id, session_id, key_digest, workplace_stamp, recorded_at, expires_at),
                      INSERT (user_id, tenant_id, membership_id, company_id, device_id, revision,
                              request_id, session_id, key_digest, workplace_stamp, recorded_at, expires_at)
                    ON identity.offline_revision TO craftos_host_runtime;

                CREATE FUNCTION identity.offline_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 12 AND bool_and(
                        c.relowner = to_regrole('craftos_identity_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND a.attname IN ('user_id','tenant_id','membership_id','company_id','device_id','revision',
                                          'request_id','session_id','key_digest','workplace_stamp','recorded_at','expires_at')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'SELECT')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid,
                            'SELECT,INSERT,UPDATE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE')
                        AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum,
                            'REFERENCES,UPDATE,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION'))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'identity'::regnamespace AND c.relname = 'offline_revision'
                      AND a.attnum > 0 AND NOT a.attisdropped
                ) AND (
                    SELECT count(*) = 2 AND coalesce(bool_and(coalesce(
                        polpermissive AND polroles = ARRAY[to_regrole('craftos_host_runtime')::oid]
                        AND (
                            (polname = 'own_offline_history' AND polcmd = 'r' AND polwithcheck IS NULL
                             AND regexp_replace(pg_get_expr(polqual, polrelid), '[[:space:]]+', ' ', 'g') =
                                 $policy$((user_id = (NULLIF(current_setting('craftos.actor_id'::text, true), ''::text))::uuid) AND (tenant_id = (NULLIF(current_setting('craftos.tenant_id'::text, true), ''::text))::uuid) AND (membership_id = (NULLIF(current_setting('craftos.membership_id'::text, true), ''::text))::uuid) AND (company_id = (NULLIF(current_setting('craftos.company_id'::text, true), ''::text))::uuid))$policy$)
                            OR
                            (polname = 'append_offline_entry' AND polcmd = 'a' AND polqual IS NULL
                             AND regexp_replace(pg_get_expr(polwithcheck, polrelid), '[[:space:]]+', ' ', 'g') =
                                 $policy$((user_id = (NULLIF(current_setting('craftos.actor_id'::text, true), ''::text))::uuid) AND (tenant_id = (NULLIF(current_setting('craftos.tenant_id'::text, true), ''::text))::uuid) AND (membership_id = (NULLIF(current_setting('craftos.membership_id'::text, true), ''::text))::uuid) AND (company_id = (NULLIF(current_setting('craftos.company_id'::text, true), ''::text))::uuid) AND (session_id = (NULLIF(current_setting('craftos.offline_session'::text, true), ''::text))::uuid) AND ((workplace_stamp)::text = NULLIF(current_setting('craftos.offline_workplace'::text, true), ''::text)) AND (EXISTS ( SELECT 1 FROM identity.access_grant g WHERE ((g.id = offline_revision.session_id) AND (g.user_id = offline_revision.user_id) AND (g.tenant_id IS NULL) AND (g.revoked_at IS NULL) AND (g.expires_at > clock_timestamp()) AND (g.absolute_end > clock_timestamp())))))$policy$)
                        ), false)), false)
                    FROM pg_policy
                    WHERE polrelid = 'identity.offline_revision'::regclass
                );
                REVOKE ALL ON FUNCTION identity.offline_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION identity.offline_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new NotSupportedException("Gerätefreigaben und ihre Widerrufe müssen erhalten bleiben.");
        }
    }
}

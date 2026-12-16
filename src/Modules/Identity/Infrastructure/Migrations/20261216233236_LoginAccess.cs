using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Identity.Migrations
{
    /// <inheritdoc />
    public partial class LoginAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "access_audit",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    grant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    action = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_access_audit", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "access_grant",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    label = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    issued_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    absolute_end = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    membership_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_access_grant", x => x.id);
                    table.CheckConstraint("ck_grant_kind", "(tenant_id IS NULL) = (membership_id IS NULL)");
                    table.CheckConstraint("ck_grant_label", "length(btrim(label)) > 0");
                    table.CheckConstraint("ck_grant_time", "issued_at < expires_at AND expires_at <= absolute_end");
                    table.ForeignKey(
                        name: "fk_grant_account",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "login_key",
                schema: "identity",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    password_hash = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    code_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    activate_before = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    revision = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_login_key", x => x.user_id);
                    table.CheckConstraint("ck_key_mode", "(password_hash IS NOT NULL AND code_digest IS NULL AND activate_before IS NULL) OR\n(password_hash IS NULL AND code_digest IS NOT NULL AND activate_before IS NOT NULL)");
                    table.CheckConstraint("ck_key_revision", "revision > 0");
                    table.ForeignKey(
                        name: "fk_login_key_account",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_grant_user",
                schema: "identity",
                table: "access_grant",
                columns: new[] { "user_id", "tenant_id", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "uq_grant_digest",
                schema: "identity",
                table: "access_grant",
                column: "digest",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "uq_code_digest",
                schema: "identity",
                table: "login_key",
                column: "code_digest",
                unique: true);

            migrationBuilder.Sql("""
                ALTER TABLE identity.login_key ENABLE ROW LEVEL SECURITY;
                ALTER TABLE identity.login_key FORCE ROW LEVEL SECURITY;
                ALTER TABLE identity.access_grant ENABLE ROW LEVEL SECURITY;
                ALTER TABLE identity.access_grant FORCE ROW LEVEL SECURITY;
                ALTER TABLE identity.access_audit ENABLE ROW LEVEL SECURITY;
                ALTER TABLE identity.access_audit FORCE ROW LEVEL SECURITY;

                CREATE POLICY login_name ON identity.account FOR SELECT TO craftos_host_runtime
                    USING (handle = nullif(current_setting('craftos.login_lookup', true), ''));
                CREATE POLICY login_code ON identity.login_key FOR SELECT TO craftos_host_runtime
                    USING (code_digest = nullif(current_setting('craftos.login_lookup', true), ''));
                CREATE POLICY login_key_owner ON identity.login_key FOR SELECT TO craftos_host_runtime
                    USING (user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       OR current_setting('craftos.user_admin', true) = 'yes');
                CREATE POLICY login_invite ON identity.login_key FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.user_admin', true) = 'yes' AND password_hash IS NULL);
                CREATE POLICY login_update ON identity.login_key FOR UPDATE TO craftos_host_runtime
                    USING (user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       OR (current_setting('craftos.user_admin', true) = 'yes' AND password_hash IS NULL));
                CREATE POLICY login_cancel ON identity.login_key FOR DELETE TO craftos_host_runtime
                    USING (current_setting('craftos.user_admin', true) = 'yes' AND password_hash IS NULL);

                CREATE POLICY grant_lookup ON identity.access_grant FOR SELECT TO craftos_host_runtime
                    USING (digest = nullif(current_setting('craftos.login_lookup', true), ''));
                CREATE POLICY grant_owner ON identity.access_grant TO craftos_host_runtime
                    USING (user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid);
                CREATE POLICY grant_read_admin ON identity.access_grant FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.user_admin', true) = 'yes');
                CREATE POLICY grant_suspend ON identity.access_grant FOR UPDATE TO craftos_host_runtime
                    USING (current_setting('craftos.user_admin', true) = 'yes')
                    WITH CHECK (revoked_at IS NOT NULL);
                CREATE POLICY access_audit ON identity.access_audit FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND (actor_id = user_id OR current_setting('craftos.user_admin', true) = 'yes'));

                GRANT SELECT, INSERT, UPDATE (code_digest, activate_before, password_hash, revision), DELETE
                    ON identity.login_key TO craftos_host_runtime;
                GRANT SELECT, INSERT, UPDATE (digest, expires_at, revoked_at)
                    ON identity.access_grant TO craftos_host_runtime;
                GRANT INSERT ON identity.access_audit TO craftos_host_runtime;

                CREATE FUNCTION identity.access_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid) = 3 AND bool_and(
                        c.relowner = to_regrole('craftos_identity_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE WITH GRANT OPTION')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'DELETE') = (c.relname = 'login_key')
                        AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'SELECT') = (c.relname <> 'access_audit')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') =
                            ((c.relname = 'login_key' AND a.attname IN ('code_digest','activate_before','password_hash','revision'))
                             OR (c.relname = 'access_grant' AND a.attname IN ('digest','expires_at','revoked_at'))))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'identity'::regnamespace
                      AND c.relname IN ('login_key','access_grant','access_audit')
                      AND a.attnum > 0 AND NOT a.attisdropped
                );
                REVOKE ALL ON FUNCTION identity.access_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION identity.access_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION identity.access_grants_ok();
                DROP POLICY login_name ON identity.account;
                """);
            migrationBuilder.DropTable(
                name: "access_audit",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "access_grant",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "login_key",
                schema: "identity");
        }
    }
}

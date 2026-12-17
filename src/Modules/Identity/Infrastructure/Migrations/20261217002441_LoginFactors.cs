using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Identity.Migrations
{
    /// <inheritdoc />
    public partial class LoginFactors : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "factor_use",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_factor_use", x => x.id);
                    table.ForeignKey(
                        name: "fk_use_user",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "passkey",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    label = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    credential_id = table.Column<byte[]>(type: "bytea", nullable: false),
                    lookup = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    user_handle = table.Column<byte[]>(type: "bytea", nullable: false),
                    public_key = table.Column<byte[]>(type: "bytea", nullable: false),
                    counter = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_passkey", x => x.id);
                    table.CheckConstraint("ck_passkey_counter", "counter BETWEEN 0 AND 4294967295");
                    table.CheckConstraint("ck_passkey_data", "octet_length(credential_id) BETWEEN 1 AND 1023 AND octet_length(user_handle) = 32 AND octet_length(public_key) > 0");
                    table.ForeignKey(
                        name: "fk_passkey_user",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "second_factor",
                schema: "identity",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    protected_key = table.Column<byte[]>(type: "bytea", nullable: false),
                    recovery_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    last_step = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_second_factor", x => x.user_id);
                    table.CheckConstraint("ck_factor_step", "last_step >= 0");
                    table.ForeignKey(
                        name: "fk_factor_user",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_factor_expiry",
                schema: "identity",
                table: "factor_use",
                columns: new[] { "user_id", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_passkey_user",
                schema: "identity",
                table: "passkey",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "uq_passkey_lookup",
                schema: "identity",
                table: "passkey",
                column: "lookup",
                unique: true);

            migrationBuilder.Sql("""
                ALTER TABLE identity.second_factor ENABLE ROW LEVEL SECURITY;
                ALTER TABLE identity.second_factor FORCE ROW LEVEL SECURITY;
                ALTER TABLE identity.passkey ENABLE ROW LEVEL SECURITY;
                ALTER TABLE identity.passkey FORCE ROW LEVEL SECURITY;
                ALTER TABLE identity.factor_use ENABLE ROW LEVEL SECURITY;
                ALTER TABLE identity.factor_use FORCE ROW LEVEL SECURITY;

                CREATE POLICY factor_owner ON identity.second_factor TO craftos_host_runtime
                    USING (user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid);
                CREATE POLICY passkey_owner ON identity.passkey TO craftos_host_runtime
                    USING (user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid);
                CREATE POLICY passkey_lookup ON identity.passkey FOR SELECT TO craftos_host_runtime
                    USING (lookup = nullif(current_setting('craftos.login_lookup', true), ''));
                CREATE POLICY use_owner ON identity.factor_use TO craftos_host_runtime
                    USING (user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid);

                GRANT SELECT, INSERT, UPDATE (last_step), DELETE ON identity.second_factor TO craftos_host_runtime;
                GRANT SELECT, INSERT, UPDATE (counter), DELETE ON identity.passkey TO craftos_host_runtime;
                GRANT SELECT, INSERT, DELETE ON identity.factor_use TO craftos_host_runtime;

                CREATE FUNCTION identity.factor_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid) = 3 AND bool_and(
                        c.relowner = to_regrole('craftos_identity_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'DELETE')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE WITH GRANT OPTION')
                        AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') =
                            ((c.relname = 'second_factor' AND a.attname = 'last_step')
                             OR (c.relname = 'passkey' AND a.attname = 'counter')))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'identity'::regnamespace
                      AND c.relname IN ('second_factor','passkey','factor_use')
                      AND a.attnum > 0 AND NOT a.attisdropped
                );
                REVOKE ALL ON FUNCTION identity.factor_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION identity.factor_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION identity.factor_grants_ok();");
            migrationBuilder.DropTable(
                name: "factor_use",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "passkey",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "second_factor",
                schema: "identity");
        }
    }
}

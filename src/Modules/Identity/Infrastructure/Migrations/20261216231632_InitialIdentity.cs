using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Identity.Migrations
{
    /// <inheritdoc />
    public partial class InitialIdentity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "identity");

            migrationBuilder.CreateTable(
                name: "account",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    handle = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    display_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    theme = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    density = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_account", x => x.id);
                    table.CheckConstraint("ck_account_density", "density IN ('standard', 'compact')");
                    table.CheckConstraint("ck_account_display_name", "length(btrim(display_name)) > 0");
                    table.CheckConstraint("ck_account_handle", "handle ~ '^[a-z][a-z0-9._-]{2,47}$'");
                    table.CheckConstraint("ck_account_revision", "revision > 0");
                    table.CheckConstraint("ck_account_theme", "theme IN ('system', 'light', 'dark')");
                });

            migrationBuilder.CreateTable(
                name: "account_audit",
                schema: "identity",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_account_audit", x => new { x.user_id, x.revision });
                    table.ForeignKey(
                        name: "fk_audit_account",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "uq_account_handle",
                schema: "identity",
                table: "account",
                column: "handle",
                unique: true);

            migrationBuilder.Sql("""
                ALTER TABLE identity.account ENABLE ROW LEVEL SECURITY;
                ALTER TABLE identity.account FORCE ROW LEVEL SECURITY;
                ALTER TABLE identity.account_audit ENABLE ROW LEVEL SECURITY;
                ALTER TABLE identity.account_audit FORCE ROW LEVEL SECURITY;

                CREATE POLICY account_read ON identity.account FOR SELECT TO craftos_host_runtime
                    USING (id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       OR id = nullif(current_setting('craftos.account_lookup_id', true), '')::uuid
                       OR current_setting('craftos.user_admin', true) = 'yes');
                CREATE POLICY account_create ON identity.account FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.user_admin', true) = 'yes' AND enabled AND revision = 1);
                CREATE POLICY account_update ON identity.account FOR UPDATE TO craftos_host_runtime
                    USING (current_setting('craftos.user_admin', true) = 'yes'
                       OR (enabled AND id = nullif(current_setting('craftos.actor_id', true), '')::uuid));
                CREATE POLICY account_audit ON identity.account_audit FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND (actor_id = user_id OR current_setting('craftos.user_admin', true) = 'yes'));

                GRANT SELECT, INSERT, UPDATE (display_name, theme, density, enabled, revision) ON identity.account TO craftos_host_runtime;
                GRANT INSERT ON identity.account_audit TO craftos_host_runtime;

                CREATE FUNCTION identity.runtime_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid) = 2 AND bool_and(
                        c.relowner = to_regrole('craftos_identity_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE')
                        AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'SELECT') = (c.relname = 'account')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') =
                            (c.relname = 'account' AND a.attname IN ('display_name','theme','density','enabled','revision')))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'identity'::regnamespace
                      AND c.relname IN ('account','account_audit')
                      AND a.attnum > 0 AND NOT a.attisdropped
                );
                REVOKE ALL ON FUNCTION identity.runtime_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION identity.runtime_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION identity.runtime_grants_ok();");
            migrationBuilder.DropTable(
                name: "account_audit",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "account",
                schema: "identity");
        }
    }
}

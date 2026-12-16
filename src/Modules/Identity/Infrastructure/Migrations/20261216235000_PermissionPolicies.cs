using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Identity.Migrations
{
    /// <inheritdoc />
    public partial class PermissionPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "member_policy",
                schema: "identity",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role_ids = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    allowed = table.Column<string[]>(type: "text[]", nullable: false),
                    denied = table.Column<string[]>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_member_policy", x => new { x.tenant_id, x.membership_id });
                    table.CheckConstraint("ck_policy_disjoint", "NOT (allowed && denied)");
                    table.CheckConstraint("ck_policy_roles", "cardinality(role_ids) <= 64");
                    table.ForeignKey(
                        name: "fk_policy_user",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "network_audit",
                schema: "identity",
                columns: table => new
                {
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    allowed = table.Column<string[]>(type: "text[]", nullable: false),
                    denied = table.Column<string[]>(type: "text[]", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_network_audit", x => x.revision);
                    table.CheckConstraint("ck_network_audit_version", "revision > 0");
                });

            migrationBuilder.CreateTable(
                name: "network_policy",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    allowed = table.Column<string[]>(type: "text[]", nullable: false),
                    denied = table.Column<string[]>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_network_policy", x => x.id);
                    table.CheckConstraint("ck_network_singleton", "id = 1 AND revision >= 0");
                });

            migrationBuilder.CreateTable(
                name: "permission_audit",
                schema: "identity",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    changes = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_permission_audit", x => new { x.tenant_id, x.revision });
                    table.CheckConstraint("ck_permission_audit_version", "revision > 0");
                });

            migrationBuilder.CreateTable(
                name: "permission_role",
                schema: "identity",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    name_key = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    permissions = table.Column<string[]>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_permission_role", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_permission_name", "length(btrim(name)) > 0");
                });

            migrationBuilder.CreateTable(
                name: "permission_version",
                schema: "identity",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_permission_version", x => x.tenant_id);
                    table.CheckConstraint("ck_permission_version", "revision > 0");
                });

            migrationBuilder.CreateIndex(
                name: "ix_policy_user",
                schema: "identity",
                table: "member_policy",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "uq_permission_name",
                schema: "identity",
                table: "permission_role",
                columns: new[] { "tenant_id", "name_key" },
                unique: true);

            migrationBuilder.Sql("""
                INSERT INTO identity.network_policy (id, revision, allowed, denied) VALUES (1, 0, '{}', '{}');

                ALTER TABLE identity.permission_version ENABLE ROW LEVEL SECURITY;
                ALTER TABLE identity.permission_version FORCE ROW LEVEL SECURITY;
                ALTER TABLE identity.permission_role ENABLE ROW LEVEL SECURITY;
                ALTER TABLE identity.permission_role FORCE ROW LEVEL SECURITY;
                ALTER TABLE identity.member_policy ENABLE ROW LEVEL SECURITY;
                ALTER TABLE identity.member_policy FORCE ROW LEVEL SECURITY;
                ALTER TABLE identity.permission_audit ENABLE ROW LEVEL SECURITY;
                ALTER TABLE identity.permission_audit FORCE ROW LEVEL SECURITY;
                ALTER TABLE identity.network_policy ENABLE ROW LEVEL SECURITY;
                ALTER TABLE identity.network_policy FORCE ROW LEVEL SECURITY;
                ALTER TABLE identity.network_audit ENABLE ROW LEVEL SECURITY;
                ALTER TABLE identity.network_audit FORCE ROW LEVEL SECURITY;

                CREATE POLICY role_version ON identity.permission_version TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND current_setting('craftos.role_admin', true) = 'yes');
                CREATE POLICY role_read ON identity.permission_role FOR SELECT TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL);
                CREATE POLICY role_manage ON identity.permission_role TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND current_setting('craftos.role_admin', true) = 'yes');
                CREATE POLICY policy_read ON identity.member_policy FOR SELECT TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid);
                CREATE POLICY policy_manage ON identity.member_policy TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND current_setting('craftos.role_admin', true) = 'yes'
                       AND user_id <> nullif(current_setting('craftos.actor_id', true), '')::uuid);
                CREATE POLICY permission_audit ON identity.permission_audit FOR INSERT TO craftos_host_runtime
                    WITH CHECK (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND current_setting('craftos.role_admin', true) = 'yes'
                       AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid);
                CREATE POLICY network_read ON identity.network_policy FOR SELECT TO craftos_host_runtime USING (id = 1);
                CREATE POLICY network_manage ON identity.network_policy FOR UPDATE TO craftos_host_runtime
                    USING (current_setting('craftos.user_admin', true) = 'yes');
                CREATE POLICY network_audit ON identity.network_audit FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.user_admin', true) = 'yes'
                       AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid);

                GRANT SELECT, INSERT, UPDATE (revision) ON identity.permission_version TO craftos_host_runtime;
                GRANT SELECT, INSERT, UPDATE (name, name_key, permissions) ON identity.permission_role TO craftos_host_runtime;
                GRANT SELECT, INSERT, UPDATE (role_ids, allowed, denied) ON identity.member_policy TO craftos_host_runtime;
                GRANT SELECT, UPDATE (revision, allowed, denied) ON identity.network_policy TO craftos_host_runtime;
                GRANT INSERT ON identity.permission_audit, identity.network_audit TO craftos_host_runtime;

                CREATE FUNCTION identity.permission_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid) = 6 AND bool_and(
                        c.relowner = to_regrole('craftos_identity_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE')
                        AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'INSERT') = (c.relname <> 'network_policy')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'SELECT') =
                            (c.relname NOT IN ('permission_audit','network_audit'))
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') =
                            ((c.relname = 'permission_version' AND a.attname = 'revision')
                             OR (c.relname = 'permission_role' AND a.attname IN ('name','name_key','permissions'))
                             OR (c.relname = 'member_policy' AND a.attname IN ('role_ids','allowed','denied'))
                             OR (c.relname = 'network_policy' AND a.attname IN ('revision','allowed','denied'))))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'identity'::regnamespace
                      AND c.relname IN ('permission_version','permission_role','member_policy','permission_audit','network_policy','network_audit')
                      AND a.attnum > 0 AND NOT a.attisdropped
                );
                REVOKE ALL ON FUNCTION identity.permission_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION identity.permission_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION identity.permission_grants_ok();");
            migrationBuilder.DropTable(
                name: "member_policy",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "network_audit",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "network_policy",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "permission_audit",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "permission_role",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "permission_version",
                schema: "identity");
        }
    }
}

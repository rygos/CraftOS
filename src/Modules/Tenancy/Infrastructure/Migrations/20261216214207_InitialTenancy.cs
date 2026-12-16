using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Tenancy.Migrations
{
    /// <inheritdoc />
    public partial class InitialTenancy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "tenancy");

            migrationBuilder.CreateTable(
                name: "tenant",
                schema: "tenancy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    creator_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tenant", x => x.id);
                    table.CheckConstraint("ck_tenant_name", "length(btrim(name)) > 0");
                    table.CheckConstraint("ck_tenant_revision", "revision > 0");
                });

            migrationBuilder.CreateTable(
                name: "audit",
                schema: "tenancy",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    subject_id = table.Column<Guid>(type: "uuid", nullable: true),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit", x => new { x.tenant_id, x.revision });
                    table.ForeignKey(
                        name: "fk_audit_tenant",
                        column: x => x.tenant_id,
                        principalSchema: "tenancy",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "membership",
                schema: "tenancy",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_membership", x => new { x.tenant_id, x.user_id });
                    table.ForeignKey(
                        name: "fk_membership_tenant",
                        column: x => x.tenant_id,
                        principalSchema: "tenancy",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "outbox",
                schema: "tenancy",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    envelope = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox", x => new { x.tenant_id, x.event_id });
                    table.ForeignKey(
                        name: "fk_outbox_tenant",
                        column: x => x.tenant_id,
                        principalSchema: "tenancy",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_membership_user",
                schema: "tenancy",
                table: "membership",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "uq_tenant_request",
                schema: "tenancy",
                table: "tenant",
                columns: new[] { "creator_id", "request_id" },
                unique: true);

            // The unscoped lookup can only discover the caller's own memberships.
            // It must never authorize writes or expose tenant metadata.
            migrationBuilder.Sql("""
                ALTER TABLE tenancy.tenant ENABLE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.tenant FORCE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.membership ENABLE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.membership FORCE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.audit ENABLE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.audit FORCE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.outbox ENABLE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.outbox FORCE ROW LEVEL SECURITY;

                CREATE POLICY discover ON tenancy.membership FOR SELECT TO craftos_host_runtime
                    USING (current_setting('craftos.tenant_id', true) = ''
                       AND user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid);
                CREATE POLICY scoped ON tenancy.membership TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid);
                CREATE POLICY scoped ON tenancy.tenant TO craftos_host_runtime
                    USING (id = nullif(current_setting('craftos.tenant_id', true), '')::uuid)
                    WITH CHECK (id = nullif(current_setting('craftos.tenant_id', true), '')::uuid);
                CREATE POLICY append ON tenancy.audit FOR INSERT TO craftos_host_runtime
                    WITH CHECK (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                            AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid);
                CREATE POLICY append ON tenancy.outbox FOR INSERT TO craftos_host_runtime
                    WITH CHECK (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                            AND envelope->'scope'->>'tenantId' = tenant_id::text
                            AND envelope->>'eventId' = event_id::text);

                GRANT SELECT, INSERT, UPDATE (name, revision) ON tenancy.tenant TO craftos_host_runtime;
                GRANT SELECT, INSERT, DELETE ON tenancy.membership TO craftos_host_runtime;
                GRANT INSERT ON tenancy.audit, tenancy.outbox TO craftos_host_runtime;

                -- Bootstrap and readiness check the same effective grants, including column grants.
                CREATE FUNCTION tenancy.runtime_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN NOT EXISTS (
                        SELECT FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                        WHERE c.relnamespace = 'tenancy'::regnamespace
                          AND c.relname IN ('tenant', 'membership', 'audit', 'outbox')
                          AND a.attnum > 0 AND NOT a.attisdropped
                          AND (has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE WITH GRANT OPTION')
                            OR has_table_privilege('craftos_host_runtime', c.oid, 'DELETE') <> (c.relname = 'membership')
                            OR NOT has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                            OR has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                            OR has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'SELECT') <> (c.relname IN ('tenant', 'membership'))
                            OR has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') <> (c.relname = 'tenant' AND a.attname IN ('name','revision')))
                );
                REVOKE ALL ON FUNCTION tenancy.runtime_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION tenancy.runtime_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION tenancy.runtime_grants_ok()");
            migrationBuilder.DropTable(
                name: "audit",
                schema: "tenancy");

            migrationBuilder.DropTable(
                name: "membership",
                schema: "tenancy");

            migrationBuilder.DropTable(
                name: "outbox",
                schema: "tenancy");

            migrationBuilder.DropTable(
                name: "tenant",
                schema: "tenancy");
        }
    }
}

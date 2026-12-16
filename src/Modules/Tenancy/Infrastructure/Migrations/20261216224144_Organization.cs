using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Tenancy.Migrations
{
    /// <inheritdoc />
    public partial class Organization : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "company_id", schema: "tenancy", table: "audit", type: "uuid", nullable: true);

            migrationBuilder.CreateTable(
                name: "company_group",
                schema: "tenancy",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_company_group", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_group_name", "length(btrim(name)) > 0");
                    table.ForeignKey(
                        name: "fk_group_tenant",
                        column: x => x.tenant_id,
                        principalSchema: "tenancy",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "company",
                schema: "tenancy",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    group_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_company", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_company_name", "length(btrim(name)) > 0");
                    table.ForeignKey(
                        name: "fk_company_group",
                        columns: x => new { x.tenant_id, x.group_id },
                        principalSchema: "tenancy",
                        principalTable: "company_group",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_company_tenant",
                        column: x => x.tenant_id,
                        principalSchema: "tenancy",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "branch",
                schema: "tenancy",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_branch", x => new { x.tenant_id, x.company_id, x.id });
                    table.CheckConstraint("ck_branch_code", "code ~ '^[A-Z0-9_-]{1,24}$'");
                    table.CheckConstraint("ck_branch_name", "length(btrim(name)) > 0");
                    table.ForeignKey(
                        name: "fk_branch_company",
                        columns: x => new { x.tenant_id, x.company_id },
                        principalSchema: "tenancy",
                        principalTable: "company",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "company_access",
                schema: "tenancy",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_company_access", x => new { x.tenant_id, x.company_id, x.user_id });
                    table.ForeignKey(
                        name: "fk_access_company",
                        columns: x => new { x.tenant_id, x.company_id },
                        principalSchema: "tenancy",
                        principalTable: "company",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_access_membership",
                        columns: x => new { x.tenant_id, x.user_id },
                        principalSchema: "tenancy",
                        principalTable: "membership",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "company_profile",
                schema: "tenancy",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    legal_form = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    seat = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_company_profile", x => new { x.tenant_id, x.company_id });
                    table.CheckConstraint("ck_profile_fields", "length(btrim(legal_form)) > 0 AND length(btrim(seat)) > 0");
                    table.ForeignKey(
                        name: "fk_profile_company",
                        columns: x => new { x.tenant_id, x.company_id },
                        principalSchema: "tenancy",
                        principalTable: "company",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "uq_branch_code",
                schema: "tenancy",
                table: "branch",
                columns: new[] { "tenant_id", "company_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_company_group",
                schema: "tenancy",
                table: "company",
                columns: new[] { "tenant_id", "group_id" });

            migrationBuilder.CreateIndex(
                name: "ix_access_member",
                schema: "tenancy",
                table: "company_access",
                columns: new[] { "tenant_id", "user_id" });

            migrationBuilder.Sql("""
                CREATE POLICY audit_company ON tenancy.audit AS RESTRICTIVE FOR INSERT TO craftos_host_runtime
                    WITH CHECK (company_id IS NULL OR company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);

                ALTER TABLE tenancy.company_group ENABLE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.company_group FORCE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.company ENABLE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.company FORCE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.company_access ENABLE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.company_access FORCE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.company_profile ENABLE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.company_profile FORCE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.branch ENABLE ROW LEVEL SECURITY;
                ALTER TABLE tenancy.branch FORCE ROW LEVEL SECURITY;

                -- Directory and grants resolve an authorized company before its profile can be read.
                CREATE POLICY scoped ON tenancy.company_group TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid);
                CREATE POLICY scoped ON tenancy.company TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid);
                CREATE POLICY scoped ON tenancy.company_access TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid);
                CREATE POLICY scoped ON tenancy.company_profile TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);
                CREATE POLICY scoped ON tenancy.branch TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid);

                GRANT SELECT, INSERT, UPDATE (name) ON tenancy.company_group TO craftos_host_runtime;
                GRANT SELECT, INSERT, UPDATE (name, group_id) ON tenancy.company TO craftos_host_runtime;
                GRANT SELECT, INSERT, DELETE ON tenancy.company_access TO craftos_host_runtime;
                GRANT SELECT, INSERT, UPDATE (legal_form, seat) ON tenancy.company_profile TO craftos_host_runtime;
                GRANT SELECT, INSERT, UPDATE (code, name) ON tenancy.branch TO craftos_host_runtime;

                CREATE FUNCTION tenancy.organization_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid) = 5 AND bool_and(
                        c.relowner = to_regrole('craftos_tenancy_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE WITH GRANT OPTION')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'DELETE') = (c.relname = 'company_access')
                        AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') =
                            (a.attname IN ('name','group_id','legal_form','seat','code')))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'tenancy'::regnamespace
                      AND c.relname IN ('company_group','company','company_access','company_profile','branch')
                      AND a.attnum > 0 AND NOT a.attisdropped
                );
                REVOKE ALL ON FUNCTION tenancy.organization_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION tenancy.organization_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION tenancy.organization_grants_ok();
                DROP POLICY audit_company ON tenancy.audit;
                """);
            migrationBuilder.DropColumn(name: "company_id", schema: "tenancy", table: "audit");
            migrationBuilder.DropTable(
                name: "branch",
                schema: "tenancy");

            migrationBuilder.DropTable(
                name: "company_access",
                schema: "tenancy");

            migrationBuilder.DropTable(
                name: "company_profile",
                schema: "tenancy");

            migrationBuilder.DropTable(
                name: "company",
                schema: "tenancy");

            migrationBuilder.DropTable(
                name: "company_group",
                schema: "tenancy");
        }
    }
}

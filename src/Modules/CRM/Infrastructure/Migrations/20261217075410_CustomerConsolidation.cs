using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.CRM.Migrations
{
    /// <inheritdoc />
    public partial class CustomerConsolidation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "customer_merge",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_revision = table.Column<long>(type: "bigint", nullable: false),
                    target_revision = table.Column<long>(type: "bigint", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer_merge", x => new { x.tenant_id, x.source_id });
                    table.CheckConstraint("ck_merge_distinct", "source_id <> target_id");
                    table.CheckConstraint("ck_merge_revisions", "source_revision > 0 AND target_revision > 0");
                    table.ForeignKey(
                        name: "fk_merge_source",
                        columns: x => new { x.tenant_id, x.source_id },
                        principalSchema: "crm",
                        principalTable: "customer",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_merge_target",
                        columns: x => new { x.tenant_id, x.target_id },
                        principalSchema: "crm",
                        principalTable: "customer",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "import_link",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    origin = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reference = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    imported_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_import_link", x => new { x.tenant_id, x.origin, x.kind, x.reference });
                    table.CheckConstraint("ck_import_link_key", "length(btrim(reference)) > 0");
                    table.CheckConstraint("ck_import_link_origin", "origin IN ('craftos','tooltime')");
                    table.CheckConstraint("ck_import_link_type", "(kind = 'customer' AND customer_id IS NOT NULL AND contact_id IS NULL) OR\n(kind = 'contact' AND customer_id IS NULL AND contact_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_import_link_contact",
                        columns: x => new { x.tenant_id, x.contact_id },
                        principalSchema: "crm",
                        principalTable: "contact",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_import_link_customer",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalSchema: "crm",
                        principalTable: "customer",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_merge_sources",
                schema: "crm",
                table: "customer_merge",
                columns: new[] { "tenant_id", "target_id", "source_id" });

            migrationBuilder.CreateIndex(
                name: "IX_import_link_tenant_id_contact_id",
                schema: "crm",
                table: "import_link",
                columns: new[] { "tenant_id", "contact_id" });

            migrationBuilder.CreateIndex(
                name: "IX_import_link_tenant_id_customer_id",
                schema: "crm",
                table: "import_link",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON crm.customer_merge TO craftos_host_runtime;
                ALTER TABLE crm.customer_merge ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.customer_merge FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON crm.customer_merge AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.crm_customers', true) IN ('read','edit'));
                CREATE POLICY record_read ON crm.customer_merge FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY record_add ON crm.customer_merge FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.consolidate', true) = 'owner'
                       AND current_setting('craftos.crm_customers', true) = 'edit'
                       AND current_setting('craftos.crm_contacts', true) = 'edit');
                GRANT SELECT, INSERT ON crm.import_link TO craftos_host_runtime;
                ALTER TABLE crm.import_link ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.import_link FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON crm.import_link AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.crm_customers', true) IN ('read','edit')
                       AND current_setting('craftos.consolidate', true) = 'owner'
                       AND current_setting('craftos.crm_customers', true) = 'edit'
                       AND current_setting('craftos.crm_contacts', true) = 'edit');
                CREATE POLICY record_read ON crm.import_link FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY record_add ON crm.import_link FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.consolidate', true) = 'owner'
                       AND current_setting('craftos.crm_customers', true) = 'edit'
                       AND current_setting('craftos.crm_contacts', true) = 'edit');
                CREATE FUNCTION crm.consolidation_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 2 AND bool_and(c.relrowsecurity AND c.relforcerowsecurity
                        AND c.relowner = to_regrole('craftos_crm_owner')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION'))
                    FROM pg_class c WHERE c.oid IN (to_regclass('crm.customer_merge'),to_regclass('crm.import_link'))
                );
                REVOKE ALL ON FUNCTION crm.consolidation_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION crm.consolidation_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION crm.consolidation_grants_ok();");
            migrationBuilder.DropTable(
                name: "customer_merge",
                schema: "crm");

            migrationBuilder.DropTable(
                name: "import_link",
                schema: "crm");
        }
    }
}

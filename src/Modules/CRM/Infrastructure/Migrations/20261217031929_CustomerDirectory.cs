using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.CRM.Migrations
{
    /// <inheritdoc />
    public partial class CustomerDirectory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "crm");

            migrationBuilder.CreateTable(
                name: "change_log",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_crm_change", x => new { x.tenant_id, x.subject_id, x.revision });
                    table.CheckConstraint("ck_customer_change_revision", "revision >= 1");
                });

            migrationBuilder.CreateTable(
                name: "contact",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    phone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    revision = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_contact", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_contact_name", "length(btrim(name)) > 0");
                    table.CheckConstraint("ck_contact_revision", "revision >= 1");
                });

            migrationBuilder.CreateTable(
                name: "customer",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    archived = table.Column<bool>(type: "boolean", nullable: false),
                    creator_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_customer_kind", "kind IN ('private','business','prospect')");
                    table.CheckConstraint("ck_customer_name", "length(btrim(name)) > 0");
                    table.CheckConstraint("ck_customer_number", "number ~ '^[A-Z0-9][A-Z0-9_.-]{0,31}$'");
                    table.CheckConstraint("ck_customer_revision", "revision >= 1");
                });

            migrationBuilder.CreateTable(
                name: "customer_contact",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contact_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer_contact", x => new { x.tenant_id, x.customer_id, x.contact_id });
                    table.ForeignKey(
                        name: "fk_customer_contact_contact",
                        columns: x => new { x.tenant_id, x.contact_id },
                        principalSchema: "crm",
                        principalTable: "contact",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_customer_contact_customer",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalSchema: "crm",
                        principalTable: "customer",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_customer_listing",
                schema: "crm",
                table: "customer",
                columns: new[] { "tenant_id", "archived", "id" });

            migrationBuilder.CreateIndex(
                name: "uq_customer_number",
                schema: "crm",
                table: "customer",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "uq_customer_request",
                schema: "crm",
                table: "customer",
                columns: new[] { "tenant_id", "creator_id", "request_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_customer_contact_reverse",
                schema: "crm",
                table: "customer_contact",
                columns: new[] { "tenant_id", "contact_id" });

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT, UPDATE (number, kind, name, revision, archived) ON crm.customer TO craftos_host_runtime;
                GRANT SELECT, INSERT, UPDATE (name, email, phone, revision) ON crm.contact TO craftos_host_runtime;
                GRANT SELECT, INSERT, DELETE ON crm.customer_contact TO craftos_host_runtime;
                GRANT INSERT ON crm.change_log TO craftos_host_runtime;

                ALTER TABLE crm.customer ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.customer FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON crm.customer AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.crm_customers', true) IN ('read','edit'));
                ALTER TABLE crm.contact ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.contact FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON crm.contact AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.crm_customers', true) IN ('read','edit')
                       AND current_setting('craftos.crm_contacts', true) IN ('read','edit'));
                ALTER TABLE crm.customer_contact ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.customer_contact FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON crm.customer_contact AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.crm_customers', true) IN ('read','edit')
                       AND current_setting('craftos.crm_contacts', true) IN ('read','edit'));
                ALTER TABLE crm.change_log ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.change_log FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON crm.change_log AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.crm_customers', true) IN ('read','edit'));
                CREATE POLICY customer_read ON crm.customer FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY customer_add ON crm.customer FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.crm_customers', true) = 'edit'
                        AND creator_id = nullif(current_setting('craftos.actor_id', true), '')::uuid);
                CREATE POLICY customer_edit ON crm.customer FOR UPDATE TO craftos_host_runtime
                    USING (current_setting('craftos.crm_customers', true) = 'edit');
                CREATE POLICY contact_read ON crm.contact FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY contact_add ON crm.contact FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.crm_contacts', true) = 'edit');
                CREATE POLICY contact_edit ON crm.contact FOR UPDATE TO craftos_host_runtime
                    USING (current_setting('craftos.crm_contacts', true) = 'edit');
                CREATE POLICY link_read ON crm.customer_contact FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY link_add ON crm.customer_contact FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.crm_contacts', true) = 'edit'
                        AND current_setting('craftos.crm_customers', true) = 'edit');
                CREATE POLICY link_remove ON crm.customer_contact FOR DELETE TO craftos_host_runtime
                    USING (current_setting('craftos.crm_contacts', true) = 'edit'
                        AND current_setting('craftos.crm_customers', true) = 'edit');
                CREATE POLICY change_add ON crm.change_log FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                        AND (current_setting('craftos.crm_customers', true) = 'edit'
                          OR current_setting('craftos.crm_contacts', true) = 'edit'));

                CREATE FUNCTION crm.runtime_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid) = 4 AND bool_and(
                        c.relowner = to_regrole('craftos_crm_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT') = (c.relname <> 'change_log')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'DELETE') = (c.relname = 'customer_contact')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE WITH GRANT OPTION')
                        AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'SELECT') = (c.relname <> 'change_log')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') =
                            ((c.relname = 'customer' AND a.attname IN ('name','kind','number','archived','revision'))
                              OR (c.relname = 'contact' AND a.attname IN ('name','email','phone','revision'))))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'crm'::regnamespace
                      AND c.relname IN ('customer','contact','customer_contact','change_log')
                      AND a.attnum > 0 AND NOT a.attisdropped
                );
                REVOKE ALL ON FUNCTION crm.runtime_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION crm.runtime_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION crm.runtime_grants_ok();");
            migrationBuilder.DropTable(
                name: "change_log",
                schema: "crm");

            migrationBuilder.DropTable(
                name: "customer_contact",
                schema: "crm");

            migrationBuilder.DropTable(
                name: "contact",
                schema: "crm");

            migrationBuilder.DropTable(
                name: "customer",
                schema: "crm");
        }
    }
}

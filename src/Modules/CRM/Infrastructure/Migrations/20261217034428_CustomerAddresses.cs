using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.CRM.Migrations
{
    /// <inheritdoc />
    public partial class CustomerAddresses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "address",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    street = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    postal_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    country = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_address", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("uq_address_kind", x => new { x.tenant_id, x.customer_id, x.kind, x.id });
                    table.CheckConstraint("ck_address_fields", "length(btrim(street)) > 0 AND length(btrim(city)) > 0 AND length(btrim(postal_code)) > 0 AND country ~ '^[A-Z]{2}$' AND revision >= 1");
                    table.CheckConstraint("ck_address_kind", "kind IN ('billing','delivery','property','site')");
                    table.ForeignKey(
                        name: "fk_address_customer",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalSchema: "crm",
                        principalTable: "customer",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "customer_party",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer_party", x => new { x.tenant_id, x.customer_id, x.role });
                    table.CheckConstraint("ck_customer_party_role", "role IN ('principal','owner','recipient')");
                    table.ForeignKey(
                        name: "fk_party_customer",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalSchema: "crm",
                        principalTable: "customer",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_party_target",
                        columns: x => new { x.tenant_id, x.party_id },
                        principalSchema: "crm",
                        principalTable: "customer",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "selected_address",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    address_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_selected_address", x => new { x.tenant_id, x.customer_id, x.kind });
                    table.ForeignKey(
                        name: "fk_selected_address",
                        columns: x => new { x.tenant_id, x.customer_id, x.kind, x.address_id },
                        principalSchema: "crm",
                        principalTable: "address",
                        principalColumns: new[] { "tenant_id", "customer_id", "kind", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_customer_party_target",
                schema: "crm",
                table: "customer_party",
                columns: new[] { "tenant_id", "party_id" });

            migrationBuilder.CreateIndex(
                name: "ix_selected_address_match",
                schema: "crm",
                table: "selected_address",
                columns: new[] { "tenant_id", "customer_id", "kind", "address_id" });

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT, UPDATE (street, postal_code, city, country, revision) ON crm.address TO craftos_host_runtime;
                GRANT SELECT, INSERT, DELETE, UPDATE (party_id) ON crm.customer_party TO craftos_host_runtime;
                GRANT SELECT, INSERT, DELETE, UPDATE (address_id) ON crm.selected_address TO craftos_host_runtime;
                ALTER TABLE crm.address ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.address FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON crm.address AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.crm_customers', true) IN ('read','edit')
                       AND customer_id = nullif(current_setting('craftos.crm_customer_id', true), '')::uuid
                       AND current_setting('craftos.crm_addresses', true) IN ('read','edit'));
                CREATE POLICY authorized_read ON crm.address FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON crm.address FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.crm_customers', true) = 'edit'
                       AND current_setting('craftos.crm_addresses', true) = 'edit');
                ALTER TABLE crm.customer_party ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.customer_party FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON crm.customer_party AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.crm_customers', true) IN ('read','edit')
                       AND customer_id = nullif(current_setting('craftos.crm_customer_id', true), '')::uuid
                       AND current_setting('craftos.crm_addresses', true) IN ('read','edit'));
                CREATE POLICY authorized_read ON crm.customer_party FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON crm.customer_party FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.crm_customers', true) = 'edit'
                       AND current_setting('craftos.crm_addresses', true) = 'edit');
                ALTER TABLE crm.selected_address ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.selected_address FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON crm.selected_address AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.crm_customers', true) IN ('read','edit')
                       AND customer_id = nullif(current_setting('craftos.crm_customer_id', true), '')::uuid
                       AND current_setting('craftos.crm_addresses', true) IN ('read','edit'));
                CREATE POLICY authorized_read ON crm.selected_address FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON crm.selected_address FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.crm_customers', true) = 'edit'
                       AND current_setting('craftos.crm_addresses', true) = 'edit');

                CREATE FUNCTION crm.address_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid) = 3 AND bool_and(
                        c.relowner = to_regrole('craftos_crm_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'DELETE') = (c.relname IN ('customer_party','selected_address'))
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE WITH GRANT OPTION')
                        AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') =
                            ((c.relname = 'address' AND a.attname IN ('street','postal_code','city','country','revision'))
                              OR (c.relname = 'customer_party' AND a.attname IN ('party_id'))
                              OR (c.relname = 'selected_address' AND a.attname IN ('address_id'))))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'crm'::regnamespace
                      AND c.relname IN ('address','customer_party','selected_address')
                      AND a.attnum > 0 AND NOT a.attisdropped
                );
                REVOKE ALL ON FUNCTION crm.address_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION crm.address_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION crm.address_grants_ok();");
            migrationBuilder.DropTable(
                name: "customer_party",
                schema: "crm");

            migrationBuilder.DropTable(
                name: "selected_address",
                schema: "crm");

            migrationBuilder.DropTable(
                name: "address",
                schema: "crm");
        }
    }
}

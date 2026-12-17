using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Tenancy.Migrations
{
    /// <inheritdoc />
    public partial class CompanyFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "legal_form_access",
                schema: "tenancy",
                table: "company_access",
                type: "character varying(6)",
                maxLength: 6,
                nullable: false,
                defaultValue: "read");

            migrationBuilder.AddColumn<string>(
                name: "seat_access",
                schema: "tenancy",
                table: "company_access",
                type: "character varying(6)",
                maxLength: 6,
                nullable: false,
                defaultValue: "read");

            migrationBuilder.AddCheckConstraint(
                name: "ck_company_field_access",
                schema: "tenancy",
                table: "company_access",
                sql: "legal_form_access IN ('hidden','read','edit') AND seat_access IN ('hidden','read','edit')");

            migrationBuilder.Sql("""
                GRANT UPDATE (legal_form_access, seat_access) ON tenancy.company_access TO craftos_host_runtime;
                CREATE POLICY company_fields ON tenancy.company_access AS RESTRICTIVE FOR UPDATE TO craftos_host_runtime
                    USING (company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND EXISTS (SELECT FROM tenancy.tenant t WHERE t.id = company_access.tenant_id
                           AND t.creator_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                           AND t.creator_id <> company_access.user_id));

                CREATE OR REPLACE FUNCTION tenancy.organization_grants_ok() RETURNS boolean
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
                            (a.attname IN ('name','group_id','legal_form','seat','code')
                             OR (c.relname = 'company_access' AND a.attname IN ('legal_form_access','seat_access'))))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'tenancy'::regnamespace
                      AND c.relname IN ('company_group','company','company_access','company_profile','branch')
                      AND a.attnum > 0 AND NOT a.attisdropped
                );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP POLICY company_fields ON tenancy.company_access;
                REVOKE UPDATE (legal_form_access, seat_access) ON tenancy.company_access FROM craftos_host_runtime;
                CREATE OR REPLACE FUNCTION tenancy.organization_grants_ok() RETURNS boolean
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
                """);
            migrationBuilder.DropCheckConstraint(
                name: "ck_company_field_access",
                schema: "tenancy",
                table: "company_access");

            migrationBuilder.DropColumn(
                name: "legal_form_access",
                schema: "tenancy",
                table: "company_access");

            migrationBuilder.DropColumn(
                name: "seat_access",
                schema: "tenancy",
                table: "company_access");
        }
    }
}

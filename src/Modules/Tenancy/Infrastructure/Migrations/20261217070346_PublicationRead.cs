using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Tenancy.Migrations
{
    /// <inheritdoc />
    public partial class PublicationRead : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE POLICY publication_module ON tenancy.company_module FOR SELECT TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                        AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                        AND code = 'M36' AND nullif(current_setting('craftos.publication', true), '') IS NOT NULL);
                CREATE POLICY publication_header ON tenancy.letterhead FOR SELECT TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                        AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                        AND current_setting('craftos.publication', true) IN ('all', id::text));
                CREATE FUNCTION tenancy.publication_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 2 AND bool_and(polcmd = 'r' AND polroles = ARRAY[to_regrole('craftos_host_runtime')::oid])
                    FROM pg_policy WHERE (polrelid = 'tenancy.company_module'::regclass AND polname = 'publication_module')
                        OR (polrelid = 'tenancy.letterhead'::regclass AND polname = 'publication_header')
                );
                REVOKE ALL ON FUNCTION tenancy.publication_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION tenancy.publication_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION tenancy.publication_grants_ok(); DROP POLICY publication_header ON tenancy.letterhead; DROP POLICY publication_module ON tenancy.company_module;");
        }
    }
}

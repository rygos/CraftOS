using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Projects.Migrations
{
    /// <inheritdoc />
    public partial class ProjectNumberRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "request_id",
                schema: "projects",
                table: "project",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "request_membership_id",
                schema: "projects",
                table: "project",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_project_request",
                schema: "projects",
                table: "project",
                columns: new[] { "tenant_id", "company_id", "actor_id", "request_id" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_project_request",
                schema: "projects",
                table: "project",
                sql: "(request_id IS NULL AND request_membership_id IS NULL) OR (request_id IS NOT NULL AND request_membership_id IS NOT NULL AND request_id <> '00000000-0000-0000-0000-000000000000'::uuid AND request_membership_id <> '00000000-0000-0000-0000-000000000000'::uuid)");

            migrationBuilder.Sql("""
                CREATE POLICY project_request_binding ON projects.project AS RESTRICTIVE
                    FOR INSERT TO craftos_host_runtime WITH CHECK (
                        request_id IS NULL OR request_membership_id =
                            nullif(current_setting('craftos.membership_id', true), '')::uuid);

                CREATE OR REPLACE FUNCTION projects.directory_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid) = 1 AND bool_and(
                        c.relowner = to_regrole('craftos_projects_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'DELETE') = false
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE WITH GRANT OPTION')
                        AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') =
                            (false))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'projects'::regnamespace
                      AND c.relname IN ('project')
                      AND a.attnum > 0 AND NOT a.attisdropped
                )
                AND EXISTS (
                    SELECT FROM pg_class c WHERE c.oid = to_regclass('projects.project')
                        AND cardinality(c.relacl) = 2 AND c.relacl @> ARRAY[
                            'craftos_projects_owner=arwdDxtm/craftos_projects_owner',
                            'craftos_host_runtime=ar/craftos_projects_owner']::aclitem[]
                        AND NOT EXISTS (SELECT FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attacl IS NOT NULL)
                        -- The three ProjectDirectory policies plus the insert binding above.
                        AND (SELECT count(*) = 4 AND bool_and(p.polroles = ARRAY[to_regrole('craftos_host_runtime')::oid])
                            AND encode(sha256(convert_to(string_agg(jsonb_build_array(c.relname, p.polname, p.polcmd,
                                p.polpermissive, pg_get_expr(p.polqual, p.polrelid), pg_get_expr(p.polwithcheck, p.polrelid))::text,
                                chr(10) ORDER BY c.relname COLLATE "C", p.polname COLLATE "C"), 'UTF8')), 'hex') =
                                '37b1dd62382426cb56bce192aafefe639580c5965458c10259587570dbb03041'
                            FROM pg_policy p WHERE p.polrelid = c.oid)
                        AND (SELECT count(*) = 2 FROM pg_index i WHERE i.indrelid = c.oid
                            AND i.indisvalid AND i.indislive AND i.indisready AND i.indisunique AND i.indimmediate
                            AND i.indpred IS NULL AND i.indexprs IS NULL AND NOT i.indnullsnotdistinct
                            AND pg_get_indexdef(i.indexrelid) IN (
                                'CREATE UNIQUE INDEX ux_company_project ON projects.project USING btree (tenant_id, company_id, number)',
                                'CREATE UNIQUE INDEX ux_project_request ON projects.project USING btree (tenant_id, company_id, actor_id, request_id)'))
                );

                DO $check$
                BEGIN
                    IF projects.directory_grants_ok() IS NOT TRUE THEN
                        RAISE EXCEPTION 'Invalid project directory settings';
                    END IF;
                END
                $check$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Existing project request identities cannot be removed.");
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Documents.Migrations
{
    /// <inheritdoc />
    public partial class DocumentTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "form_edition",
                schema: "documents",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    edition = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    letterhead_id = table.Column<Guid>(type: "uuid", nullable: false),
                    brand = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    color = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    body = table.Column<string>(type: "character varying(6000)", maxLength: 6000, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    published_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_form_edition", x => new { x.tenant_id, x.company_id, x.id, x.edition });
                    table.CheckConstraint("ck_form_edition_body", "length(btrim(body)) > 0");
                    table.CheckConstraint("ck_form_edition_color", "color IN ('teal','blue','brick','graphite')");
                    table.CheckConstraint("ck_form_edition_name", "length(btrim(name)) > 0 AND length(btrim(brand)) > 0");
                    table.CheckConstraint("ck_form_edition_number", "edition >= 1");
                });

            migrationBuilder.CreateTable(
                name: "form_field",
                schema: "documents",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    edition = table.Column<long>(type: "bigint", nullable: false),
                    label = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    value = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    access = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    published_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_form_field", x => new { x.tenant_id, x.company_id, x.code, x.edition });
                    table.CheckConstraint("ck_form_field_access", "access IN ('released','restricted','blocked')");
                    table.CheckConstraint("ck_form_field_code", "code ~ '^[A-Z][A-Z0-9_]{0,29}$'");
                    table.CheckConstraint("ck_form_field_number", "edition >= 1");
                    table.CheckConstraint("ck_form_field_value", "length(btrim(label)) > 0 AND length(btrim(value)) > 0");
                });

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON documents.form_edition TO craftos_host_runtime;
                ALTER TABLE documents.form_edition ENABLE ROW LEVEL SECURITY;
                ALTER TABLE documents.form_edition FORCE ROW LEVEL SECURITY;
                CREATE POLICY company_scope ON documents.form_edition AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('forms.view','forms.print','forms.publish'));
                CREATE POLICY form_read ON documents.form_edition FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY form_publish ON documents.form_edition FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'forms.publish'
                        AND current_setting('craftos.forms_owner', true) = 'yes'
                        AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid);

                GRANT SELECT, INSERT ON documents.form_field TO craftos_host_runtime;
                ALTER TABLE documents.form_field ENABLE ROW LEVEL SECURITY;
                ALTER TABLE documents.form_field FORCE ROW LEVEL SECURITY;
                CREATE POLICY company_scope ON documents.form_field AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('forms.view','forms.print','forms.publish'));
                CREATE POLICY form_read ON documents.form_field FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY form_publish ON documents.form_field FOR INSERT TO craftos_host_runtime
                    WITH CHECK (current_setting('craftos.operation', true) = 'forms.publish'
                        AND current_setting('craftos.forms_owner', true) = 'yes'
                        AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid);

                CREATE FUNCTION documents.template_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(*) = 2 AND bool_and(c.relowner = to_regrole('craftos_documents_owner')
                        AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION'))
                    FROM pg_class c WHERE c.oid IN ('documents.form_edition'::regclass, 'documents.form_field'::regclass)
                );
                REVOKE ALL ON FUNCTION documents.template_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION documents.template_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION documents.template_grants_ok();");
            migrationBuilder.DropTable(
                name: "form_edition",
                schema: "documents");

            migrationBuilder.DropTable(
                name: "form_field",
                schema: "documents");
        }
    }
}

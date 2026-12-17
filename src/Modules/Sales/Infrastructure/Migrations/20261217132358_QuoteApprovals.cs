using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Sales.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class QuoteApprovals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "quote_release",
                schema: "sales",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quote_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    language = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    title = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    company = table.Column<string>(type: "text", nullable: false),
                    issued = table.Column<DateOnly>(type: "date", nullable: false),
                    valid_until = table.Column<DateOnly>(type: "date", nullable: false),
                    publication = table.Column<string>(type: "text", nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quote_release", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("ak_release_party", x => new { x.tenant_id, x.id, x.company_id, x.user_id });
                    table.CheckConstraint("ck_release_date", "valid_until >= issued");
                    table.CheckConstraint("ck_release_language", "language IN ('de','en')");
                    table.CheckConstraint("ck_release_party", "user_id <> actor_id");
                    table.CheckConstraint("ck_release_publication", "length(publication) BETWEEN 2 AND 2097152 AND digest ~ '^[0-9A-F]{64}$'");
                    table.CheckConstraint("ck_release_reason", "length(btrim(reason)) > 0");
                    table.ForeignKey(
                        name: "fk_release_revision",
                        columns: x => new { x.tenant_id, x.company_id, x.quote_id, x.revision },
                        principalSchema: "sales",
                        principalTable: "quote_revision",
                        principalColumns: new[] { "tenant_id", "company_id", "id", "revision" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "quote_decision",
                schema: "sales",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    release_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    state = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: true),
                    protected_proof = table.Column<string>(type: "character varying(262144)", maxLength: 262144, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quote_decision", x => new { x.tenant_id, x.release_id });
                    table.CheckConstraint("ck_quote_decision", "(state = 'withdrawn' AND actor_id <> user_id AND reason IS NOT NULL AND length(btrim(reason)) > 0\n    AND protected_proof IS NULL)\nOR (state = 'accepted' AND actor_id = user_id AND reason IS NULL AND protected_proof IS NOT NULL\n    AND length(protected_proof) BETWEEN 64 AND 262144)");
                    table.ForeignKey(
                        name: "fk_decision_recipient",
                        columns: x => new { x.tenant_id, x.release_id, x.company_id, x.user_id },
                        principalSchema: "sales",
                        principalTable: "quote_release",
                        principalColumns: new[] { "tenant_id", "id", "company_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_quote_decision_tenant_id_release_id_company_id_user_id",
                schema: "sales",
                table: "quote_decision",
                columns: new[] { "tenant_id", "release_id", "company_id", "user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_release_recipient",
                schema: "sales",
                table: "quote_release",
                columns: new[] { "tenant_id", "user_id", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_release_revision",
                schema: "sales",
                table: "quote_release",
                columns: new[] { "tenant_id", "company_id", "quote_id", "revision" },
                unique: true);

            migrationBuilder.Sql("""
                ALTER POLICY quote_scope ON sales.quote_revision
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('sales.quote.read', 'sales.quote.edit', 'sales.quote.print',
                           'sales.quote.release', 'sales.quote.withdraw', 'sales.quote.proof'));
                GRANT SELECT, INSERT ON sales.quote_release, sales.quote_decision TO craftos_host_runtime;
                ALTER TABLE sales.quote_decision ENABLE ROW LEVEL SECURITY;
                ALTER TABLE sales.quote_decision FORCE ROW LEVEL SECURITY;
                CREATE POLICY decision_scope ON sales.quote_decision AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL);
                CREATE POLICY decision_read ON sales.quote_decision FOR SELECT TO craftos_host_runtime
                    USING ((company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('sales.quote.read', 'sales.quote.edit',
                           'sales.quote.print', 'sales.quote.release', 'sales.quote.withdraw', 'sales.quote.proof'))
                       OR (current_setting('craftos.operation', true) = 'sales.quote.portal'
                       AND user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid));
                CREATE POLICY decision_create ON sales.quote_decision FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND ((company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.operation', true) = 'sales.quote.withdraw' AND state = 'withdrawn')
                       OR (current_setting('craftos.operation', true) = 'sales.quote.portal'
                       AND user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid AND state = 'accepted')));
                ALTER TABLE sales.quote_release ENABLE ROW LEVEL SECURITY;
                ALTER TABLE sales.quote_release FORCE ROW LEVEL SECURITY;
                CREATE POLICY release_scope ON sales.quote_release AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL);
                CREATE POLICY release_read ON sales.quote_release FOR SELECT TO craftos_host_runtime
                    USING ((company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('sales.quote.read', 'sales.quote.edit',
                           'sales.quote.print', 'sales.quote.release', 'sales.quote.withdraw', 'sales.quote.proof'))
                       OR (current_setting('craftos.operation', true) = 'sales.quote.portal'
                       AND user_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND (issued <= (statement_timestamp() AT TIME ZONE 'UTC')::date
                            AND valid_until >= (statement_timestamp() AT TIME ZONE 'UTC')::date
                            OR EXISTS (SELECT FROM sales.quote_decision d WHERE d.tenant_id = quote_release.tenant_id
                                AND d.release_id = quote_release.id AND d.state = 'accepted'))
                       AND NOT EXISTS (SELECT FROM sales.quote_decision d WHERE d.tenant_id = quote_release.tenant_id
                            AND d.release_id = quote_release.id AND d.state = 'withdrawn')));
                CREATE POLICY release_create ON sales.quote_release FOR INSERT TO craftos_host_runtime
                    WITH CHECK (company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                       AND current_setting('craftos.operation', true) = 'sales.quote.release');
                CREATE FUNCTION sales.quote_approval_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN sales.quote_history_grants_ok() AND (
                    SELECT count(*) = 2 AND bool_and(c.relrowsecurity AND c.relforcerowsecurity
                        AND c.relowner = to_regrole('craftos_sales_owner')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                             FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.oid IN (to_regclass('sales.quote_release'), to_regclass('sales.quote_decision'))
                ) AND (
                    SELECT count(*) = 2 AND bool_and(convalidated AND contype = 'f' AND confdeltype = 'r')
                    FROM pg_constraint WHERE (conrelid = to_regclass('sales.quote_release') AND conname = 'fk_release_revision'
                        AND confrelid = to_regclass('sales.quote_revision'))
                        OR (conrelid = to_regclass('sales.quote_decision') AND conname = 'fk_decision_recipient'
                        AND confrelid = to_regclass('sales.quote_release'))
                );
                REVOKE ALL ON FUNCTION sales.quote_approval_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION sales.quote_approval_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION sales.quote_approval_grants_ok();
                DROP POLICY release_read ON sales.quote_release;
                ALTER POLICY quote_scope ON sales.quote_revision
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '')::uuid IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '')::uuid IS NOT NULL
                       AND current_setting('craftos.operation', true) IN ('sales.quote.read', 'sales.quote.edit', 'sales.quote.print'));
                """);
            migrationBuilder.DropTable(
                name: "quote_decision",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "quote_release",
                schema: "sales");
        }
    }
}

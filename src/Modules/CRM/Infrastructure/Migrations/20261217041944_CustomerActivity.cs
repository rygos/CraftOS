using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.CRM.Migrations
{
    /// <inheritdoc />
    public partial class CustomerActivity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "conversation_note",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    body = table.Column<string>(type: "character varying(1600)", maxLength: 1600, nullable: false),
                    @private = table.Column<bool>(name: "private", type: "boolean", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_conversation_note", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_conversation_note_body", "length(btrim(body)) > 0");
                    table.ForeignKey(
                        name: "fk_conversation_note_customer",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalSchema: "crm",
                        principalTable: "customer",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "credit_permission",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    provider = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    approval = table.Column<string>(type: "character varying(72)", maxLength: 72, nullable: false),
                    basis = table.Column<string>(type: "character varying(72)", maxLength: 72, nullable: false),
                    purpose = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    retention_days = table.Column<int>(type: "integer", nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_credit_permission", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_credit_permission_review", "NOT enabled OR (provider = 'synthetic-v1' AND length(btrim(approval)) > 0 AND length(btrim(basis)) > 0 AND purpose = 'test' AND retention_days BETWEEN 1 AND 30)");
                    table.CheckConstraint("ck_credit_permission_revision", "revision >= 1");
                });

            migrationBuilder.CreateTable(
                name: "customer_rating",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    score = table.Column<int>(type: "integer", nullable: false),
                    comment = table.Column<string>(type: "character varying(800)", maxLength: 800, nullable: true),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer_rating", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_customer_rating_scale", "score BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "fk_customer_rating_customer",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalSchema: "crm",
                        principalTable: "customer",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "opportunity",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    stage = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    qualification = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    follow_up = table.Column<DateOnly>(type: "date", nullable: true),
                    revision = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_opportunity", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_opportunity_follow_up", "(stage IN ('won','lost')) = (follow_up IS NULL)");
                    table.CheckConstraint("ck_opportunity_qualified", "stage IN ('new','lost') OR qualification IS NOT NULL");
                    table.CheckConstraint("ck_opportunity_revision", "revision > 0");
                    table.CheckConstraint("ck_opportunity_stage", "stage IN ('new','qualified','proposal','won','lost')");
                    table.ForeignKey(
                        name: "fk_opportunity_customer",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalSchema: "crm",
                        principalTable: "customer",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "price_group",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    label = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_price_group", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_price_group_code", "code ~ '^[A-Z0-9][A-Z0-9_.-]{0,31}$'");
                });

            migrationBuilder.CreateTable(
                name: "customer_rate",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    group_id = table.Column<Guid>(type: "uuid", nullable: true),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    discount_bps = table.Column<int>(type: "integer", nullable: false),
                    since = table.Column<DateOnly>(type: "date", nullable: false),
                    until = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer_rate", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_customer_rate_currency", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_customer_rate_dates", "until IS NULL OR since < until");
                    table.CheckConstraint("ck_customer_rate_price", "amount >= 0 AND discount_bps BETWEEN 0 AND 10000");
                    table.CheckConstraint("ck_customer_rate_target", "(customer_id IS NULL) <> (group_id IS NULL)");
                    table.ForeignKey(
                        name: "fk_customer_rate_customer",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalSchema: "crm",
                        principalTable: "customer",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_customer_rate_group",
                        columns: x => new { x.tenant_id, x.group_id },
                        principalSchema: "crm",
                        principalTable: "price_group",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "group_selection",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    group_id = table.Column<Guid>(type: "uuid", nullable: true),
                    since = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_group_selection", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_group_selection_customer",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalSchema: "crm",
                        principalTable: "customer",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_group_selection_group",
                        columns: x => new { x.tenant_id, x.group_id },
                        principalSchema: "crm",
                        principalTable: "price_group",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_note_history",
                schema: "crm",
                table: "conversation_note",
                columns: new[] { "tenant_id", "customer_id", "occurred_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_credit_permission",
                schema: "crm",
                table: "credit_permission",
                column: "tenant_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_customer_rate_start",
                schema: "crm",
                table: "customer_rate",
                columns: new[] { "tenant_id", "customer_id", "code", "currency", "since" },
                unique: true,
                filter: "customer_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_group_rate_start",
                schema: "crm",
                table: "customer_rate",
                columns: new[] { "tenant_id", "group_id", "code", "currency", "since" },
                unique: true,
                filter: "group_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_customer_rating_tenant_id_customer_id",
                schema: "crm",
                table: "customer_rating",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "ux_rating_request",
                schema: "crm",
                table: "customer_rating",
                columns: new[] { "tenant_id", "actor_id", "request_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_group_selection_tenant_id_group_id",
                schema: "crm",
                table: "group_selection",
                columns: new[] { "tenant_id", "group_id" });

            migrationBuilder.CreateIndex(
                name: "ux_customer_group_date",
                schema: "crm",
                table: "group_selection",
                columns: new[] { "tenant_id", "customer_id", "since" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_opportunity_tenant_id_customer_id",
                schema: "crm",
                table: "opportunity",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "ix_own_due",
                schema: "crm",
                table: "opportunity",
                columns: new[] { "tenant_id", "owner_membership_id", "follow_up", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_group_code",
                schema: "crm",
                table: "price_group",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT ON crm.conversation_note TO craftos_host_runtime;
                GRANT SELECT, INSERT ON crm.price_group TO craftos_host_runtime;
                GRANT SELECT, INSERT ON crm.customer_rate TO craftos_host_runtime;
                GRANT SELECT, INSERT ON crm.group_selection TO craftos_host_runtime;
                GRANT SELECT, INSERT, UPDATE (stage, qualification, follow_up, revision) ON crm.opportunity TO craftos_host_runtime;
                GRANT SELECT, INSERT ON crm.customer_rating TO craftos_host_runtime;
                GRANT SELECT, INSERT, UPDATE (enabled, provider, approval, basis, purpose, retention_days, revision) ON crm.credit_permission TO craftos_host_runtime;
                ALTER TABLE crm.conversation_note ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.conversation_note FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON crm.conversation_note AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.crm_customers', true) IN ('read','edit')
                       AND current_setting('craftos.crm_activity', true) IN ('notes.read','notes.edit')
                       AND (NOT private OR actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid));
                CREATE POLICY authorized_read ON crm.conversation_note FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON crm.conversation_note FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.crm_activity', true) = 'notes.edit' AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid);
                ALTER TABLE crm.price_group ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.price_group FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON crm.price_group AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.crm_customers', true) IN ('read','edit')
                       AND current_setting('craftos.crm_activity', true) IN ('prices.read','prices.edit'));
                CREATE POLICY authorized_read ON crm.price_group FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON crm.price_group FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.crm_activity', true) = 'prices.edit');
                ALTER TABLE crm.customer_rate ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.customer_rate FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON crm.customer_rate AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.crm_customers', true) IN ('read','edit')
                       AND current_setting('craftos.crm_activity', true) IN ('prices.read','prices.edit'));
                CREATE POLICY authorized_read ON crm.customer_rate FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON crm.customer_rate FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.crm_activity', true) = 'prices.edit');
                ALTER TABLE crm.group_selection ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.group_selection FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON crm.group_selection AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.crm_customers', true) IN ('read','edit')
                       AND current_setting('craftos.crm_activity', true) IN ('prices.read','prices.edit'));
                CREATE POLICY authorized_read ON crm.group_selection FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON crm.group_selection FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.crm_activity', true) = 'prices.edit');
                ALTER TABLE crm.opportunity ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.opportunity FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON crm.opportunity AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.crm_customers', true) IN ('read','edit')
                       AND current_setting('craftos.crm_activity', true) IN ('pipeline.read','pipeline.edit')
                       AND owner_membership_id = nullif(current_setting('craftos.membership_id', true), '')::uuid);
                CREATE POLICY authorized_read ON crm.opportunity FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON crm.opportunity FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.crm_activity', true) = 'pipeline.edit');
                ALTER TABLE crm.customer_rating ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.customer_rating FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON crm.customer_rating AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.crm_customers', true) IN ('read','edit')
                       AND current_setting('craftos.crm_activity', true) IN ('feedback.read','feedback.edit'));
                CREATE POLICY authorized_read ON crm.customer_rating FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON crm.customer_rating FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.crm_activity', true) = 'feedback.edit' AND actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid);
                ALTER TABLE crm.credit_permission ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.credit_permission FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_scope ON crm.credit_permission AS RESTRICTIVE TO craftos_host_runtime
                    USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                       AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                       AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                       AND current_setting('craftos.crm_customers', true) IN ('read','edit')
                       AND current_setting('craftos.crm_activity', true) IN ('credit.read','credit.edit'));
                CREATE POLICY authorized_read ON crm.credit_permission FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY authorized_edit ON crm.credit_permission FOR ALL TO craftos_host_runtime
                    USING (current_setting('craftos.crm_activity', true) = 'credit.edit');

                CREATE POLICY credit_reference_lock ON crm.credit_permission FOR UPDATE TO craftos_host_runtime
                    USING (current_setting('craftos.crm_activity', true) = 'credit.read')
                    WITH CHECK (false);
                CREATE POLICY customer_reference_lock ON crm.customer FOR UPDATE TO craftos_host_runtime
                    USING (id = nullif(current_setting('craftos.crm_link', true), '')::uuid AND NOT archived)
                    WITH CHECK (false);
                CREATE POLICY activity_change ON crm.change_log FOR INSERT TO craftos_host_runtime
                    WITH CHECK (actor_id = nullif(current_setting('craftos.actor_id', true), '')::uuid
                        AND ((current_setting('craftos.crm_activity', true) = 'notes.edit' AND action = 'note.created')
                          OR (current_setting('craftos.crm_activity', true) = 'pipeline.edit' AND action IN ('opportunity.created','opportunity.advanced'))
                          OR (current_setting('craftos.crm_activity', true) = 'prices.edit' AND action IN ('group.created','group.assigned','rate.created'))
                          OR (current_setting('craftos.crm_activity', true) = 'feedback.edit' AND action = 'feedback.created')
                          OR (current_setting('craftos.crm_activity', true) = 'credit.edit' AND action = 'credit.configured')
                          OR (current_setting('craftos.crm_activity', true) = 'credit.read' AND action = 'credit.checked')));

                CREATE POLICY timeline ON crm.change_log FOR SELECT TO craftos_crm_owner
                    USING (subject_id = nullif(current_setting('craftos.crm_history', true), '')::uuid
                        AND nullif(current_setting('craftos.membership_id', true), '') IS NOT NULL
                        AND (action IN ('customer.created','customer.updated','customer.archived','customer.restored')
                            OR (current_setting('craftos.crm_addresses', true) = 'read'
                                AND action IN ('customer.address_added','customer.address_changed','customer.destinations_changed')))
                        AND nullif(current_setting('craftos.actor_id', true), '') IS NOT NULL
                        AND tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid);

                CREATE VIEW crm.customer_timeline WITH (security_barrier = true, security_invoker = false) AS
                    SELECT tenant_id, revision, subject_id, action, occurred_at
                    FROM crm.change_log;
                REVOKE ALL ON crm.customer_timeline FROM PUBLIC;
                GRANT SELECT ON crm.customer_timeline TO craftos_host_runtime;

                CREATE FUNCTION crm.history_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN EXISTS (
                    SELECT FROM pg_class c
                    WHERE c.oid = 'crm.customer_timeline'::regclass
                      AND c.relkind = 'v' AND c.relowner = to_regrole('craftos_crm_owner')
                      AND c.reloptions @> ARRAY['security_barrier=true','security_invoker=false']
                      AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                      AND NOT has_table_privilege('craftos_host_runtime', c.oid,
                          'INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,SELECT WITH GRANT OPTION')
                      AND NOT has_any_column_privilege('craftos_host_runtime', c.oid, 'INSERT,UPDATE,REFERENCES,SELECT WITH GRANT OPTION')
                      AND NOT EXISTS (SELECT FROM aclexplode(c.relacl) acl WHERE acl.grantee = 0)
                      AND (SELECT count(*) FROM pg_policy p JOIN pg_class source ON source.oid = p.polrelid
                           WHERE source.relnamespace = 'crm'::regnamespace
                             AND source.relname IN ('change_log')
                             AND source.relrowsecurity AND source.relforcerowsecurity AND p.polname = 'timeline'
                             AND p.polcmd = 'r' AND p.polroles = ARRAY[to_regrole('craftos_crm_owner')::oid]) = 1
                );
                REVOKE ALL ON FUNCTION crm.history_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION crm.history_grants_ok() TO craftos_host_runtime;

                CREATE FUNCTION crm.activity_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid) = 7 AND bool_and(
                        c.relowner = to_regrole('craftos_crm_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'DELETE') = false
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,DELETE WITH GRANT OPTION')
                        AND NOT has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                        AND has_column_privilege('craftos_host_runtime', c.oid, a.attnum, 'UPDATE') =
                            ((c.relname = 'opportunity' AND a.attname IN ('stage','qualification','follow_up','revision'))
                              OR (c.relname = 'credit_permission' AND a.attname IN ('enabled','provider','approval','basis','purpose','retention_days','revision'))))
                    FROM pg_class c JOIN pg_attribute a ON c.oid = a.attrelid
                    WHERE c.relnamespace = 'crm'::regnamespace
                      AND c.relname IN ('conversation_note','price_group','customer_rate','group_selection','opportunity','customer_rating','credit_permission')
                      AND a.attnum > 0 AND NOT a.attisdropped
                );
                REVOKE ALL ON FUNCTION crm.activity_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION crm.activity_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION crm.activity_grants_ok();
                DROP FUNCTION crm.history_grants_ok();
                DROP VIEW crm.customer_timeline;
                DROP POLICY timeline ON crm.change_log;
                DROP POLICY activity_change ON crm.change_log;
                DROP POLICY customer_reference_lock ON crm.customer;
                """);
            migrationBuilder.DropTable(
                name: "conversation_note",
                schema: "crm");

            migrationBuilder.DropTable(
                name: "credit_permission",
                schema: "crm");

            migrationBuilder.DropTable(
                name: "customer_rate",
                schema: "crm");

            migrationBuilder.DropTable(
                name: "customer_rating",
                schema: "crm");

            migrationBuilder.DropTable(
                name: "group_selection",
                schema: "crm");

            migrationBuilder.DropTable(
                name: "opportunity",
                schema: "crm");

            migrationBuilder.DropTable(
                name: "price_group",
                schema: "crm");
        }
    }
}

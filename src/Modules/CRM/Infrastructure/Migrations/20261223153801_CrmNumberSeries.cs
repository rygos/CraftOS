using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.CRM.Migrations
{
    /// <inheritdoc />
    public partial class CrmNumberSeries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_property_tenant_id_id_customer_id",
                schema: "crm",
                table: "property",
                columns: new[] { "tenant_id", "id", "customer_id" });

            migrationBuilder.CreateTable(
                name: "number_series_edition",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    mode = table.Column<string>(type: "character varying(9)", maxLength: 9, nullable: false),
                    pattern = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    digits = table.Column<int>(type: "integer", nullable: false),
                    start_floor = table.Column<long>(type: "bigint", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_crm_series_edition", x => new { x.tenant_id, x.kind, x.revision });
                    table.CheckConstraint("ck_crm_series_format", "digits BETWEEN 1 AND 12 AND replace(pattern, '{NR}', '999999999999') ~ '^[A-Z0-9][A-Z0-9_.-]{0,31}$' AND length(pattern)-length(replace(pattern,'{NR}',''))=4");
                    table.CheckConstraint("ck_crm_series_kind", "kind IN ('customer','property')");
                    table.CheckConstraint("ck_crm_series_mode", "mode IN ('manual','automatic')");
                    table.CheckConstraint("ck_crm_series_reason", "length(btrim(reason)) > 0");
                    table.CheckConstraint("ck_crm_series_revision", "revision >= 1");
                    table.CheckConstraint("ck_crm_series_start", "start_floor BETWEEN 1 AND 1000000000000 AND (mode = 'manual' OR start_floor <= 999999999999)");
                });

            migrationBuilder.CreateTable(
                name: "property_create_receipt",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    property_id = table.Column<Guid>(type: "uuid", nullable: false),
                    digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_property_create_receipt", x => new { x.tenant_id, x.actor_id, x.request_id });
                    table.CheckConstraint("ck_property_create_digest", "digest ~ '^[A-F0-9]{64}$' AND request_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.ForeignKey(
                        name: "fk_property_request_root",
                        columns: x => new { x.tenant_id, x.property_id, x.customer_id },
                        principalSchema: "crm",
                        principalTable: "property",
                        principalColumns: new[] { "tenant_id", "id", "customer_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "customer_number_claim",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    origin = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: true),
                    edition = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer_number_claim", x => new { x.tenant_id, x.number });
                    table.UniqueConstraint("ak_customer_claim_subject", x => new { x.tenant_id, x.number, x.customer_id });
                    table.CheckConstraint("ck_customer_claim_kind", "kind = 'customer'");
                    table.CheckConstraint("ck_customer_claim_number", "number ~ '^[A-Z0-9][A-Z0-9_.-]{0,31}$'");
                    table.CheckConstraint("ck_customer_claim_origin", "origin IN ('legacy_current','manual','automatic','import') AND ((origin = 'legacy_current') = (actor_id IS NULL))");
                    table.CheckConstraint("ck_customer_claim_sequence", "(origin = 'automatic' AND sequence IS NOT NULL AND edition IS NOT NULL AND sequence BETWEEN 1 AND 999999999999 AND edition >= 1) OR (origin <> 'automatic' AND sequence IS NULL AND edition IS NULL)");
                    table.ForeignKey(
                        name: "fk_customer_claim_edition",
                        columns: x => new { x.tenant_id, x.kind, x.edition },
                        principalSchema: "crm",
                        principalTable: "number_series_edition",
                        principalColumns: new[] { "tenant_id", "kind", "revision" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_customer_claim_root",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalSchema: "crm",
                        principalTable: "customer",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "number_series_floor",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    revision = table.Column<long>(type: "bigint", nullable: false),
                    next = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_crm_series_floor", x => new { x.tenant_id, x.kind });
                    table.CheckConstraint("ck_crm_series_next", "next BETWEEN 1 AND 1000000000000");
                    table.ForeignKey(
                        name: "fk_crm_series_floor_edition",
                        columns: x => new { x.tenant_id, x.kind, x.revision },
                        principalSchema: "crm",
                        principalTable: "number_series_edition",
                        principalColumns: new[] { "tenant_id", "kind", "revision" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "property_number_claim",
                schema: "crm",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    property_id = table.Column<Guid>(type: "uuid", nullable: false),
                    origin = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: true),
                    edition = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_property_number_claim", x => new { x.tenant_id, x.number });
                    table.UniqueConstraint("ak_property_claim_subject", x => new { x.tenant_id, x.number, x.property_id });
                    table.CheckConstraint("ck_property_claim_kind", "kind = 'property'");
                    table.CheckConstraint("ck_property_claim_number", "number ~ '^[A-Z0-9][A-Z0-9_.-]{0,31}$'");
                    table.CheckConstraint("ck_property_claim_origin", "origin IN ('legacy_current','manual','automatic','import') AND ((origin = 'legacy_current') = (actor_id IS NULL)) AND origin <> 'import'");
                    table.CheckConstraint("ck_property_claim_sequence", "(origin = 'automatic' AND sequence IS NOT NULL AND edition IS NOT NULL AND sequence BETWEEN 1 AND 999999999999 AND edition >= 1) OR (origin <> 'automatic' AND sequence IS NULL AND edition IS NULL)");
                    table.ForeignKey(
                        name: "fk_property_claim_edition",
                        columns: x => new { x.tenant_id, x.kind, x.edition },
                        principalSchema: "crm",
                        principalTable: "number_series_edition",
                        principalColumns: new[] { "tenant_id", "kind", "revision" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_property_claim_root",
                        columns: x => new { x.tenant_id, x.property_id },
                        principalSchema: "crm",
                        principalTable: "property",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_customer_claim_subject",
                schema: "crm",
                table: "customer_number_claim",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_number_claim_tenant_id_kind_edition",
                schema: "crm",
                table: "customer_number_claim",
                columns: new[] { "tenant_id", "kind", "edition" });

            migrationBuilder.CreateIndex(
                name: "uq_customer_claim_sequence",
                schema: "crm",
                table: "customer_number_claim",
                columns: new[] { "tenant_id", "sequence" },
                unique: true,
                filter: "sequence IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_number_series_floor_tenant_id_kind_revision",
                schema: "crm",
                table: "number_series_floor",
                columns: new[] { "tenant_id", "kind", "revision" });

            migrationBuilder.CreateIndex(
                name: "IX_property_create_receipt_tenant_id_property_id_customer_id",
                schema: "crm",
                table: "property_create_receipt",
                columns: new[] { "tenant_id", "property_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "uq_property_request_root",
                schema: "crm",
                table: "property_create_receipt",
                columns: new[] { "tenant_id", "property_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_property_claim_subject",
                schema: "crm",
                table: "property_number_claim",
                columns: new[] { "tenant_id", "property_id" });

            migrationBuilder.CreateIndex(
                name: "IX_property_number_claim_tenant_id_kind_edition",
                schema: "crm",
                table: "property_number_claim",
                columns: new[] { "tenant_id", "kind", "edition" });

            migrationBuilder.CreateIndex(
                name: "uq_property_claim_sequence",
                schema: "crm",
                table: "property_number_claim",
                columns: new[] { "tenant_id", "sequence" },
                unique: true,
                filter: "sequence IS NOT NULL");

            migrationBuilder.Sql("""
                -- Backfill only under the existing NOLOGIN CRM migration owner; no FORCE RLS disable.
                CREATE POLICY claim_upgrade ON crm.customer FOR SELECT TO craftos_crm_owner USING (true);
                CREATE POLICY claim_upgrade ON crm.property FOR SELECT TO craftos_crm_owner USING (true);
                INSERT INTO crm.customer_number_claim(tenant_id,number,customer_id,origin,occurred_at,kind)
                    SELECT tenant_id,number,id,'legacy_current',CURRENT_TIMESTAMP,'customer' FROM crm.customer;
                INSERT INTO crm.property_number_claim(tenant_id,number,property_id,origin,occurred_at,kind)
                    SELECT tenant_id,number,id,'legacy_current',CURRENT_TIMESTAMP,'property' FROM crm.property;
                DROP POLICY claim_upgrade ON crm.customer;
                DROP POLICY claim_upgrade ON crm.property;
                -- EF knows the claim-to-root FK. The reverse side must be deferred, not a second immediate EF relationship.
                ALTER TABLE crm.customer ADD CONSTRAINT fk_customer_current_claim FOREIGN KEY(tenant_id,number,id)
                    REFERENCES crm.customer_number_claim(tenant_id,number,customer_id) DEFERRABLE INITIALLY DEFERRED;
                ALTER TABLE crm.property ADD CONSTRAINT fk_property_current_claim FOREIGN KEY(tenant_id,number,id)
                    REFERENCES crm.property_number_claim(tenant_id,number,property_id) DEFERRABLE INITIALLY DEFERRED;

                ALTER TABLE crm.number_series_edition ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.number_series_edition FORCE ROW LEVEL SECURITY;
                ALTER TABLE crm.number_series_floor ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.number_series_floor FORCE ROW LEVEL SECURITY;
                ALTER TABLE crm.customer_number_claim ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.customer_number_claim FORCE ROW LEVEL SECURITY;
                ALTER TABLE crm.property_number_claim ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.property_number_claim FORCE ROW LEVEL SECURITY;
                ALTER TABLE crm.property_create_receipt ENABLE ROW LEVEL SECURITY;
                ALTER TABLE crm.property_create_receipt FORCE ROW LEVEL SECURITY;
                GRANT SELECT, INSERT ON crm.number_series_edition TO craftos_host_runtime;
                GRANT SELECT, INSERT, UPDATE (revision,next) ON crm.number_series_floor TO craftos_host_runtime;
                GRANT SELECT, INSERT ON crm.customer_number_claim TO craftos_host_runtime;
                GRANT SELECT, INSERT ON crm.property_number_claim TO craftos_host_runtime;
                GRANT SELECT, INSERT ON crm.property_create_receipt TO craftos_host_runtime;

                CREATE POLICY tenant_scope ON crm.number_series_edition AS RESTRICTIVE TO craftos_host_runtime USING (
                    tenant_id = nullif(current_setting('craftos.tenant_id',true),'')::uuid AND
                    nullif(current_setting('craftos.actor_id',true),'') IS NOT NULL AND
                    nullif(current_setting('craftos.membership_id',true),'') IS NOT NULL AND
                    current_setting('craftos.crm_customers',true) IN ('read','edit') AND
                    (kind='customer' OR (kind='property' AND current_setting('craftos.crm_properties',true) IN ('read','edit'))));
                CREATE POLICY series_read ON crm.number_series_edition FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY series_configure ON crm.number_series_edition FOR INSERT TO craftos_host_runtime WITH CHECK (
                    current_setting('craftos.crm_number_admin',true)='owner' AND
                    actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid AND
                    ((kind='customer' AND current_setting('craftos.crm_customers',true)='edit') OR
                      (kind='property' AND current_setting('craftos.crm_properties',true)='edit')));

                CREATE POLICY tenant_scope ON crm.number_series_floor AS RESTRICTIVE TO craftos_host_runtime USING (
                    tenant_id=nullif(current_setting('craftos.tenant_id',true),'')::uuid AND
                    nullif(current_setting('craftos.actor_id',true),'') IS NOT NULL AND
                    nullif(current_setting('craftos.membership_id',true),'') IS NOT NULL AND
                    current_setting('craftos.crm_customers',true) IN ('read','edit') AND
                    (kind='customer' OR (kind='property' AND current_setting('craftos.crm_properties',true) IN ('read','edit'))));
                CREATE POLICY series_read ON crm.number_series_floor FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY series_configure ON crm.number_series_floor FOR INSERT TO craftos_host_runtime WITH CHECK (
                    current_setting('craftos.crm_number_admin',true)='owner' AND
                    ((kind='customer' AND current_setting('craftos.crm_customers',true)='edit') OR
                      (kind='property' AND current_setting('craftos.crm_properties',true)='edit')));
                CREATE POLICY series_advance ON crm.number_series_floor FOR UPDATE TO craftos_host_runtime USING (
                    (kind='customer' AND current_setting('craftos.crm_customers',true)='edit') OR
                    (kind='property' AND current_setting('craftos.crm_properties',true)='edit'));

                CREATE POLICY tenant_scope ON crm.customer_number_claim AS RESTRICTIVE TO craftos_host_runtime USING (
                    tenant_id=nullif(current_setting('craftos.tenant_id',true),'')::uuid AND
                    nullif(current_setting('craftos.actor_id',true),'') IS NOT NULL AND nullif(current_setting('craftos.membership_id',true),'') IS NOT NULL AND
                    current_setting('craftos.crm_customers',true) IN ('read','edit'));
                CREATE POLICY claim_read ON crm.customer_number_claim FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY claim_add ON crm.customer_number_claim FOR INSERT TO craftos_host_runtime WITH CHECK (
                    current_setting('craftos.crm_customers',true)='edit' AND actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid AND
                    (origin='manual' OR origin='automatic' OR (origin='import' AND current_setting('craftos.consolidate',true)='owner')));
                CREATE POLICY tenant_scope ON crm.property_number_claim AS RESTRICTIVE TO craftos_host_runtime USING (
                    tenant_id=nullif(current_setting('craftos.tenant_id',true),'')::uuid AND
                    nullif(current_setting('craftos.actor_id',true),'') IS NOT NULL AND nullif(current_setting('craftos.membership_id',true),'') IS NOT NULL AND
                    current_setting('craftos.crm_customers',true) IN ('read','edit') AND current_setting('craftos.crm_properties',true) IN ('read','edit'));
                CREATE POLICY claim_read ON crm.property_number_claim FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY claim_add ON crm.property_number_claim FOR INSERT TO craftos_host_runtime WITH CHECK (
                    current_setting('craftos.crm_properties',true)='edit' AND actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid AND (origin='manual' OR origin='automatic'));

                CREATE POLICY tenant_scope ON crm.property_create_receipt AS RESTRICTIVE TO craftos_host_runtime USING (
                    tenant_id=nullif(current_setting('craftos.tenant_id',true),'')::uuid AND
                    actor_id=nullif(current_setting('craftos.actor_id',true),'')::uuid AND membership_id=nullif(current_setting('craftos.membership_id',true),'')::uuid AND
                    current_setting('craftos.crm_customers',true) IN ('read','edit') AND current_setting('craftos.crm_properties',true) IN ('read','edit'));
                CREATE POLICY receipt_read ON crm.property_create_receipt FOR SELECT TO craftos_host_runtime USING (true);
                CREATE POLICY receipt_add ON crm.property_create_receipt FOR INSERT TO craftos_host_runtime WITH CHECK (current_setting('craftos.crm_properties',true)='edit');

                -- All functions are SECURITY INVOKER, fixed path; no ability to read other tenants or bypass RLS.
                CREATE FUNCTION crm.check_series_floor() RETURNS trigger LANGUAGE plpgsql SECURITY INVOKER SET search_path=pg_catalog,crm AS $$
                BEGIN
                    IF TG_OP='INSERT' AND NEW.revision<>1 THEN
                        RAISE EXCEPTION 'number series must start at first edition' USING ERRCODE='23514';
                    END IF;
                    IF TG_OP='UPDATE' AND (NEW.next<OLD.next OR
                        (NEW.revision<>OLD.revision AND (NEW.revision<>OLD.revision+1 OR current_setting('craftos.crm_number_admin',true) IS DISTINCT FROM 'owner'))) THEN
                        RAISE EXCEPTION 'number series cannot move backwards' USING ERRCODE='23514';
                    END IF;
                    IF NOT EXISTS(SELECT 1 FROM crm.number_series_edition e WHERE e.tenant_id=NEW.tenant_id AND e.kind=NEW.kind AND e.revision=NEW.revision AND NEW.next>=e.start_floor) THEN
                        RAISE EXCEPTION 'number series floor does not match edition' USING ERRCODE='23514';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER series_floor_monotonic BEFORE INSERT OR UPDATE ON crm.number_series_floor FOR EACH ROW EXECUTE FUNCTION crm.check_series_floor();
                CREATE FUNCTION crm.check_series_edition() RETURNS trigger LANGUAGE plpgsql SECURITY INVOKER SET search_path=pg_catalog,crm AS $$
                BEGIN
                    IF NOT EXISTS(SELECT 1 FROM crm.number_series_floor f WHERE f.tenant_id=NEW.tenant_id AND f.kind=NEW.kind AND f.revision=NEW.revision AND f.next>=NEW.start_floor) THEN
                        RAISE EXCEPTION 'number series edition must be installed' USING ERRCODE='23514';
                    END IF;
                    RETURN NULL;
                END $$;
                CREATE CONSTRAINT TRIGGER series_edition_installed AFTER INSERT ON crm.number_series_edition DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION crm.check_series_edition();

                CREATE FUNCTION crm.check_new_customer_claim() RETURNS trigger LANGUAGE plpgsql SECURITY INVOKER SET search_path=pg_catalog,crm AS $$
                BEGIN
                    IF NOT EXISTS(SELECT 1 FROM crm.customer WHERE tenant_id=NEW.tenant_id AND id=NEW.customer_id AND number=NEW.number) THEN
                        RAISE EXCEPTION 'claim does not identify current customer number' USING ERRCODE='23514';
                    END IF;
                    IF NEW.origin='automatic' AND NOT EXISTS(
                        SELECT 1 FROM crm.number_series_edition e JOIN crm.number_series_floor f USING(tenant_id,kind,revision)
                        JOIN crm.customer c ON c.tenant_id=e.tenant_id AND c.id=NEW.customer_id
                        WHERE e.tenant_id=NEW.tenant_id AND e.kind=NEW.kind AND e.revision=NEW.edition AND e.mode='automatic'
                        AND c.creator_id=NEW.actor_id AND c.revision=1 AND NEW.sequence>=e.start_floor AND f.next=NEW.sequence+1
                        AND NOT EXISTS(SELECT 1 FROM crm.customer_number_claim previous WHERE previous.tenant_id=c.tenant_id AND previous.customer_id=c.id AND previous.number<>NEW.number)
                        AND replace(e.pattern,'{NR}',lpad(NEW.sequence::text,greatest(e.digits,length(NEW.sequence::text)),'0'))=NEW.number) THEN
                        RAISE EXCEPTION 'automatic customer claim not bound to exact edition and floor' USING ERRCODE='23514';
                    END IF;
                    IF NEW.origin='import' AND NOT EXISTS(
                        SELECT 1 FROM crm.customer c JOIN crm.import_link l ON l.tenant_id=c.tenant_id AND l.customer_id=c.id
                        WHERE c.tenant_id=NEW.tenant_id AND c.id=NEW.customer_id AND c.revision=1 AND c.creator_id=NEW.actor_id
                        AND l.kind='customer' AND l.actor_id=NEW.actor_id
                        AND NOT EXISTS(SELECT 1 FROM crm.customer_number_claim previous WHERE previous.tenant_id=c.tenant_id AND previous.customer_id=c.id AND previous.number<>NEW.number)) THEN
                        RAISE EXCEPTION 'import customer claim not bound to a new original import' USING ERRCODE='23514';
                    END IF;
                    IF NEW.origin='manual' AND EXISTS(SELECT 1 FROM crm.number_series_edition e JOIN crm.number_series_floor f USING(tenant_id,kind,revision)
                        WHERE e.tenant_id=NEW.tenant_id AND e.kind=NEW.kind AND e.mode='automatic') THEN
                        RAISE EXCEPTION 'manual customer number not allowed in automatic mode' USING ERRCODE='23514';
                    END IF;
                    RETURN NULL;
                END $$;
                CREATE FUNCTION crm.check_new_property_claim() RETURNS trigger LANGUAGE plpgsql SECURITY INVOKER SET search_path=pg_catalog,crm AS $$
                BEGIN
                    IF NOT EXISTS(SELECT 1 FROM crm.property WHERE tenant_id=NEW.tenant_id AND id=NEW.property_id AND number=NEW.number) THEN
                        RAISE EXCEPTION 'claim does not identify current property number' USING ERRCODE='23514';
                    END IF;
                    IF NEW.origin='automatic' AND NOT EXISTS(
                        SELECT 1 FROM crm.number_series_edition e JOIN crm.number_series_floor f USING(tenant_id,kind,revision)
                        JOIN crm.property_create_receipt r ON r.tenant_id=e.tenant_id AND r.property_id=NEW.property_id
                        JOIN crm.property p ON p.tenant_id=r.tenant_id AND p.id=r.property_id
                        WHERE e.tenant_id=NEW.tenant_id AND e.kind=NEW.kind AND e.revision=NEW.edition AND e.mode='automatic'
                        AND r.actor_id=NEW.actor_id AND p.revision=1 AND NEW.sequence>=e.start_floor AND f.next=NEW.sequence+1
                        AND NOT EXISTS(SELECT 1 FROM crm.property_number_claim previous WHERE previous.tenant_id=p.tenant_id AND previous.property_id=p.id AND previous.number<>NEW.number)
                        AND replace(e.pattern,'{NR}',lpad(NEW.sequence::text,greatest(e.digits,length(NEW.sequence::text)),'0'))=NEW.number) THEN
                        RAISE EXCEPTION 'automatic property claim not bound to exact edition, floor and request' USING ERRCODE='23514';
                    END IF;
                    IF NEW.origin='manual' AND EXISTS(SELECT 1 FROM crm.number_series_edition e JOIN crm.number_series_floor f USING(tenant_id,kind,revision)
                        WHERE e.tenant_id=NEW.tenant_id AND e.kind=NEW.kind AND e.mode='automatic') THEN
                        RAISE EXCEPTION 'manual property number not allowed in automatic mode' USING ERRCODE='23514';
                    END IF;
                    RETURN NULL;
                END $$;
                CREATE FUNCTION crm.check_customer_number_amendment() RETURNS trigger LANGUAGE plpgsql SECURITY INVOKER SET search_path=pg_catalog,crm AS $$
                BEGIN
                    IF NEW.number IS DISTINCT FROM OLD.number THEN
                        IF EXISTS(SELECT 1 FROM crm.customer_number_claim WHERE tenant_id=OLD.tenant_id AND customer_id=OLD.id AND origin='automatic') THEN
                            RAISE EXCEPTION 'automatic customer number cannot change' USING ERRCODE='23514';
                        END IF;
                        IF EXISTS(SELECT 1 FROM crm.customer_number_claim WHERE tenant_id=NEW.tenant_id AND number=NEW.number) THEN
                            RAISE EXCEPTION 'historical customer number is permanently reserved' USING ERRCODE='23514';
                        END IF;
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE FUNCTION crm.check_property_receipt() RETURNS trigger LANGUAGE plpgsql SECURITY INVOKER SET search_path=pg_catalog,crm AS $$
                BEGIN
                    IF NOT EXISTS(SELECT 1 FROM crm.property p JOIN crm.property_number_claim c ON c.tenant_id=p.tenant_id AND c.property_id=p.id AND c.number=p.number
                        WHERE p.tenant_id=NEW.tenant_id AND p.id=NEW.property_id AND p.customer_id=NEW.customer_id AND c.actor_id=NEW.actor_id AND c.origin IN ('manual','automatic')) THEN
                        RAISE EXCEPTION 'property request does not bind created property claim' USING ERRCODE='23514';
                    END IF;
                    RETURN NULL;
                END $$;
                CREATE CONSTRAINT TRIGGER customer_claim_current AFTER INSERT ON crm.customer_number_claim DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION crm.check_new_customer_claim();
                CREATE CONSTRAINT TRIGGER property_claim_current AFTER INSERT ON crm.property_number_claim DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION crm.check_new_property_claim();
                CREATE TRIGGER customer_number_amendment BEFORE UPDATE OF number ON crm.customer FOR EACH ROW EXECUTE FUNCTION crm.check_customer_number_amendment();
                CREATE CONSTRAINT TRIGGER property_receipt_current AFTER INSERT ON crm.property_create_receipt DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION crm.check_property_receipt();


                -- Record canonical metadata of these freshly installed definitions, not an external value
                -- or a mutable checksum row. The same constant query is evaluated by an invoker-only
                -- boolean function; role OIDs are deliberately excluded to permit verified restores.
                DO $definitions$
                DECLARE
                    previous_path text := current_setting('search_path');
                    expected text;
                    definition_query constant text := $query$
                        SELECT encode(sha256(convert_to(string_agg(entry, E'\n' ORDER BY entry_key COLLATE "C"), 'UTF8')), 'hex')
                        FROM (
                            SELECT 'policy:' || c.relname || ':' || p.polname AS entry_key,
                                   jsonb_build_array(c.relname,p.polname,p.polcmd,p.polpermissive,
                                       pg_get_expr(p.polqual,p.polrelid,false),pg_get_expr(p.polwithcheck,p.polrelid,false))::text AS entry
                            FROM pg_policy p JOIN pg_class c ON c.oid=p.polrelid
                            WHERE c.relnamespace='crm'::regnamespace AND c.relname IN ('number_series_edition','number_series_floor','customer_number_claim','property_number_claim','property_create_receipt')
                            UNION ALL
                            SELECT 'trigger:' || c.relname || ':' || t.tgname,
                                   jsonb_build_array(c.relname,t.tgname,pg_get_triggerdef(t.oid,false),
                                       p.proname,p.prosrc,p.proconfig,p.provolatile,p.prosecdef,p.proleakproof,p.proparallel,l.lanname)::text
                            FROM pg_trigger t JOIN pg_class c ON c.oid=t.tgrelid JOIN pg_proc p ON p.oid=t.tgfoid JOIN pg_language l ON l.oid=p.prolang
                            WHERE c.relnamespace='crm'::regnamespace AND t.tgname IN ('series_floor_monotonic','series_edition_installed','customer_claim_current','property_claim_current','customer_number_amendment','property_receipt_current')
                            UNION ALL
                            SELECT 'constraint:' || c.relname || ':' || k.conname,
                                   jsonb_build_array(c.relname,k.conname,pg_get_constraintdef(k.oid,false),k.convalidated)::text
                            FROM pg_constraint k JOIN pg_class c ON c.oid=k.conrelid
                            WHERE c.relnamespace='crm'::regnamespace AND k.conname IN ('fk_customer_current_claim','fk_property_current_claim','fk_customer_claim_root','fk_property_claim_root','fk_customer_claim_edition','fk_property_claim_edition','fk_crm_series_floor_edition','fk_property_request_root')
                        ) definitions
                    $query$;
                BEGIN
                    PERFORM set_config('search_path','pg_catalog',true);
                    EXECUTE definition_query INTO expected;
                    IF expected IS NULL OR length(expected)<>64 THEN
                        RAISE EXCEPTION 'number series metadata cannot be recorded';
                    END IF;
                    EXECUTE format('CREATE FUNCTION crm.number_series_definition_ok() RETURNS boolean LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog RETURN (%s) = %L',definition_query,expected);
                    PERFORM set_config('search_path',previous_path,true);
                END $definitions$;
                REVOKE ALL ON FUNCTION crm.number_series_definition_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION crm.number_series_definition_ok() TO craftos_host_runtime;

                CREATE FUNCTION crm.number_series_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog
                RETURN (
                    SELECT count(DISTINCT c.oid)=5 AND bool_and(
                        c.relowner=to_regrole('craftos_crm_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime',c.oid,'SELECT')
                        AND has_table_privilege('craftos_host_runtime',c.oid,'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime',c.oid,'UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'SELECT')
                        AND has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'INSERT')
                        AND NOT has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION,UPDATE WITH GRANT OPTION')
                        AND has_column_privilege('craftos_host_runtime',c.oid,a.attnum,'UPDATE')=(c.relname='number_series_floor' AND a.attname IN ('revision','next')))
                    FROM pg_class c JOIN pg_attribute a ON c.oid=a.attrelid
                    WHERE c.relnamespace='crm'::regnamespace AND c.relname IN ('number_series_edition','number_series_floor','customer_number_claim','property_number_claim','property_create_receipt')
                    AND a.attnum>0 AND NOT a.attisdropped
                ) AND (
                    SELECT count(*)=16 AND bool_and(p.polroles=ARRAY[to_regrole('craftos_host_runtime')::oid]
                        AND p.polpermissive=(p.polname<>'tenant_scope') AND (
                            (p.polname='tenant_scope' AND p.polcmd='*') OR
                            (c.relname IN ('number_series_edition','number_series_floor') AND ((p.polname='series_read' AND p.polcmd='r') OR (p.polname='series_configure' AND p.polcmd='a'))) OR
                            (c.relname='number_series_floor' AND p.polname='series_advance' AND p.polcmd='w') OR
                            (c.relname IN ('customer_number_claim','property_number_claim') AND ((p.polname='claim_read' AND p.polcmd='r') OR (p.polname='claim_add' AND p.polcmd='a'))) OR
                            (c.relname='property_create_receipt' AND ((p.polname='receipt_read' AND p.polcmd='r') OR (p.polname='receipt_add' AND p.polcmd='a')))))
                    FROM pg_policy p JOIN pg_class c ON c.oid=p.polrelid
                    WHERE c.relnamespace='crm'::regnamespace AND c.relname IN ('number_series_edition','number_series_floor','customer_number_claim','property_number_claim','property_create_receipt')
                ) AND NOT EXISTS (
                    SELECT 1 FROM pg_policy p JOIN pg_class c ON c.oid=p.polrelid
                    WHERE c.relnamespace='crm'::regnamespace AND c.relname IN ('customer','property') AND p.polname='claim_upgrade'
                ) AND (
                    SELECT count(*)=6 AND bool_and(t.tgenabled='O' AND NOT t.tgisinternal AND NOT p.prosecdef
                        AND p.proowner=to_regrole('craftos_crm_owner')
                        AND t.tgdeferrable=(t.tgname IN ('series_edition_installed','customer_claim_current','property_claim_current','property_receipt_current'))
                        AND t.tginitdeferred=t.tgdeferrable AND (
                            (c.relname='number_series_floor' AND t.tgname='series_floor_monotonic' AND p.proname='check_series_floor') OR
                            (c.relname='number_series_edition' AND t.tgname='series_edition_installed' AND p.proname='check_series_edition') OR
                            (c.relname='customer_number_claim' AND t.tgname='customer_claim_current' AND p.proname='check_new_customer_claim') OR
                            (c.relname='property_number_claim' AND t.tgname='property_claim_current' AND p.proname='check_new_property_claim') OR
                            (c.relname='customer' AND t.tgname='customer_number_amendment' AND p.proname='check_customer_number_amendment') OR
                            (c.relname='property_create_receipt' AND t.tgname='property_receipt_current' AND p.proname='check_property_receipt')))
                    FROM pg_trigger t JOIN pg_class c ON c.oid=t.tgrelid JOIN pg_proc p ON p.oid=t.tgfoid
                    WHERE c.relnamespace='crm'::regnamespace AND t.tgname IN ('series_floor_monotonic','series_edition_installed','customer_claim_current','property_claim_current','customer_number_amendment','property_receipt_current')
                ) AND (
                    SELECT count(*)=8 AND bool_and(k.contype='f' AND k.convalidated
                        AND k.condeferrable=(k.conname IN ('fk_customer_current_claim','fk_property_current_claim'))
                        AND k.condeferred=k.condeferrable AND (
                            (k.conname='fk_customer_current_claim' AND c.relname='customer' AND r.relname='customer_number_claim') OR
                            (k.conname='fk_property_current_claim' AND c.relname='property' AND r.relname='property_number_claim') OR
                            (k.conname='fk_customer_claim_root' AND c.relname='customer_number_claim' AND r.relname='customer') OR
                            (k.conname='fk_property_claim_root' AND c.relname='property_number_claim' AND r.relname='property') OR
                            (k.conname='fk_customer_claim_edition' AND c.relname='customer_number_claim' AND r.relname='number_series_edition') OR
                            (k.conname='fk_property_claim_edition' AND c.relname='property_number_claim' AND r.relname='number_series_edition') OR
                            (k.conname='fk_crm_series_floor_edition' AND c.relname='number_series_floor' AND r.relname='number_series_edition') OR
                            (k.conname='fk_property_request_root' AND c.relname='property_create_receipt' AND r.relname='property')))
                    FROM pg_constraint k JOIN pg_class c ON c.oid=k.conrelid JOIN pg_class r ON r.oid=k.confrelid
                    WHERE c.relnamespace='crm'::regnamespace AND r.relnamespace='crm'::regnamespace
                    AND k.conname IN ('fk_customer_current_claim','fk_property_current_claim','fk_customer_claim_root','fk_property_claim_root','fk_customer_claim_edition','fk_property_claim_edition','fk_crm_series_floor_edition','fk_property_request_root')
                ) AND crm.number_series_definition_ok();
                REVOKE ALL ON FUNCTION crm.number_series_grants_ok() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION crm.number_series_grants_ok() TO craftos_host_runtime;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("CRM number claim history cannot be removed by a downgrade; restore a verified pre-upgrade backup.");
    }
}

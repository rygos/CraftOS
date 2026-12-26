using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CraftOS.Projects.Migrations
{
    /// <inheritdoc />
    public partial class CompanyNumbering : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Both readiness checks must pass in the same transaction, even during upgrade.
            ConfigureOrderModes(migrationBuilder);
            ProtectProjectRequests(migrationBuilder);
        }

        private static void ConfigureOrderModes(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_series_counter",
                schema: "projects",
                table: "order_series");

            migrationBuilder.DropCheckConstraint(
                name: "ck_number_assignment",
                schema: "projects",
                table: "number_assignment");

            migrationBuilder.AddColumn<string>(
                name: "mode",
                schema: "projects",
                table: "order_series",
                type: "character varying(9)",
                maxLength: 9,
                nullable: false,
                defaultValue: "legacy");

            migrationBuilder.AlterColumn<long>(
                name: "sequence",
                schema: "projects",
                table: "order_origin",
                type: "bigint",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "bigint");

            migrationBuilder.AlterColumn<long>(
                name: "sequence",
                schema: "projects",
                table: "number_assignment",
                type: "bigint",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "bigint");

            migrationBuilder.AddCheckConstraint(
                name: "ck_series_counter",
                schema: "projects",
                table: "order_series",
                sql: "revision >= 1 AND digits BETWEEN 1 AND 12 AND (first BETWEEN 1 AND 999999999999 OR (mode = 'manual' AND first = 1000000000000))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_series_mode",
                schema: "projects",
                table: "order_series",
                sql: "mode IN ('legacy', 'automatic', 'manual')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_number_assignment",
                schema: "projects",
                table: "number_assignment",
                sql: "series_revision >= 0 AND (sequence IS NOT NULL AND sequence BETWEEN 1 AND 999999999999 OR sequence IS NULL AND series_revision > 0 AND request_id IS NULL)");

            migrationBuilder.Sql($"""
                CREATE FUNCTION projects.enforce_order_mode() RETURNS trigger
                LANGUAGE plpgsql SECURITY INVOKER SET search_path = pg_catalog
                AS $guard${ModeGuard}$guard$;
                REVOKE ALL ON FUNCTION projects.enforce_order_mode() FROM PUBLIC;
                CREATE TRIGGER series_floor BEFORE INSERT ON projects.order_series
                    FOR EACH ROW EXECUTE FUNCTION projects.enforce_order_mode();
                CREATE TRIGGER assignment_mode BEFORE INSERT ON projects.number_assignment
                    FOR EACH ROW EXECUTE FUNCTION projects.enforce_order_mode();
                CREATE TRIGGER origin_assignment BEFORE INSERT ON projects.order_origin
                    FOR EACH ROW EXECUTE FUNCTION projects.enforce_order_mode();
                CREATE CONSTRAINT TRIGGER configured_order AFTER INSERT ON projects.customer_order
                    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION projects.enforce_order_mode();

                -- Preserve the original readiness entry point, checks and grants.
                CREATE OR REPLACE FUNCTION projects.order_documents_grants_ok() RETURNS boolean
                LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
                RETURN projects.order_origin_grants_ok() AND (
                    SELECT count(*) = 3 AND bool_and(
                        c.relowner = to_regrole('craftos_projects_owner') AND c.relrowsecurity AND c.relforcerowsecurity
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'SELECT')
                        AND has_table_privilege('craftos_host_runtime', c.oid, 'INSERT')
                        AND NOT has_table_privilege('craftos_host_runtime', c.oid, 'DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                        AND NOT has_any_column_privilege('craftos_host_runtime', c.oid,
                            'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                        AND (SELECT count(*) = 3 AND count(*) FILTER (WHERE NOT p.polpermissive) = 1
                            FROM pg_policy p WHERE p.polrelid = c.oid))
                    FROM pg_class c WHERE c.relnamespace = 'projects'::regnamespace
                        AND c.relname IN ('order_series', 'number_assignment', 'order_letter'))
                    AND NOT EXISTS (
                        SELECT FROM (VALUES
                            ('customer_order', 'pk_customer_order', 'tenant_id, id'),
                            ('customer_order', 'ak_order_party', 'tenant_id, id, company_id, customer_id'),
                            ('customer_order', 'ux_company_order', 'tenant_id, company_id, number'),
                            ('order_series', 'pk_order_series', 'tenant_id, company_id, revision'),
                            ('order_origin', 'pk_order_origin', 'tenant_id, order_id'),
                            ('order_origin', 'ux_order_acceptance', 'tenant_id, acceptance_id'),
                            ('order_origin', 'ux_order_edition', 'tenant_id, company_id, quote_id, revision'),
                            ('order_origin', 'ux_order_sequence', 'tenant_id, company_id, sequence'),
                            ('number_assignment', 'pk_number_assignment', 'tenant_id, order_id'),
                            ('number_assignment', 'ux_assignment_retry', 'tenant_id, company_id, actor_id, request_id'),
                            ('number_assignment', 'ux_assignment_serial', 'tenant_id, company_id, sequence')
                        ) AS required(relation, name, keys)
                        WHERE NOT EXISTS (SELECT FROM pg_index i
                            WHERE i.indrelid = to_regclass('projects.' || required.relation)
                                AND i.indexrelid = to_regclass('projects.' || required.name)
                                AND i.indisvalid AND i.indisready AND i.indislive AND i.indisunique AND i.indimmediate
                                AND i.indpred IS NULL AND i.indexprs IS NULL AND NOT i.indnullsnotdistinct
                                AND pg_get_indexdef(i.indexrelid) = format('CREATE UNIQUE INDEX %I ON projects.%I USING btree (%s)',
                                    required.name, required.relation, required.keys)))
                    AND (SELECT count(*) = 2 FROM pg_constraint k WHERE k.confrelid = to_regclass('projects.customer_order')
                        AND k.convalidated AND k.contype = 'f' AND k.conname IN ('fk_assignment_order','fk_letter_order'))
                    AND (SELECT count(*) = 5 AND bool_and(
                        c.relowner = to_regrole('craftos_projects_owner') AND c.relrowsecurity AND c.relforcerowsecurity AND
                        c.relacl IS NOT NULL AND cardinality(c.relacl) = 2 AND c.relacl @> ARRAY[
                            'craftos_projects_owner=arwdDxtm/craftos_projects_owner',
                            'craftos_host_runtime=ar/craftos_projects_owner']::aclitem[]
                        AND NOT EXISTS (SELECT FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attacl IS NOT NULL))
                        FROM pg_class c WHERE c.relnamespace = 'projects'::regnamespace
                        AND c.relname IN ('customer_order', 'order_origin', 'number_assignment', 'order_series', 'order_letter'))
                    -- The fifteen policies of CustomerOrders, AcceptedOrders and OrderDocuments
                    -- on the pinned PostgreSQL version, including both expressions. Never learn from live data.
                    AND (SELECT count(*) = 15 AND bool_and(p.polroles = ARRAY[to_regrole('craftos_host_runtime')::oid])
                        AND encode(sha256(convert_to(string_agg(jsonb_build_array(c.relname, p.polname, p.polcmd,
                            p.polpermissive, pg_get_expr(p.polqual, p.polrelid), pg_get_expr(p.polwithcheck, p.polrelid))::text,
                            chr(10) ORDER BY c.relname COLLATE "C", p.polname COLLATE "C"), 'UTF8')), 'hex') =
                            '9042eb1cf1d1266c013395648ca10f4eb334da929d67796ac9ecf24623c5b001'
                        FROM pg_policy p JOIN pg_class c ON c.oid = p.polrelid
                        WHERE c.relnamespace = 'projects'::regnamespace AND
                            c.relname IN ('customer_order', 'order_origin', 'number_assignment', 'order_series', 'order_letter'))
                    AND EXISTS (SELECT FROM pg_proc p WHERE p.oid = to_regprocedure('projects.enforce_order_mode()')
                        AND p.proowner = to_regrole('craftos_projects_owner') AND NOT p.prosecdef
                        AND p.prolang = (SELECT oid FROM pg_language WHERE lanname = 'plpgsql')
                        AND p.proconfig = ARRAY['search_path=pg_catalog'] AND p.prosrc = $guard${ModeGuard}$guard$
                        AND p.proacl = ARRAY['craftos_projects_owner=X/craftos_projects_owner']::aclitem[])
                    AND (SELECT count(*) = 4 AND bool_and(
                        t.tgfoid = to_regprocedure('projects.enforce_order_mode()') AND t.tgenabled = 'O'
                        AND t.tgqual IS NULL AND t.tgnargs = 0 AND t.tgparentid = 0 AND
                        (t.tgrelid, t.tgname, t.tgtype, t.tgdeferrable, t.tginitdeferred) IN (
                            ('projects.order_series'::regclass, 'series_floor', 7, false, false),
                            ('projects.number_assignment'::regclass, 'assignment_mode', 7, false, false),
                            ('projects.order_origin'::regclass, 'origin_assignment', 7, false, false),
                            ('projects.customer_order'::regclass, 'configured_order', 5, true, true)))
                        FROM pg_trigger t WHERE NOT t.tgisinternal AND (t.tgrelid IN (
                            'projects.order_series'::regclass, 'projects.number_assignment'::regclass,
                            'projects.customer_order'::regclass, 'projects.order_origin'::regclass)
                            OR t.tgfoid = to_regprocedure('projects.enforce_order_mode()')));

                DO $check$
                BEGIN
                    IF projects.order_documents_grants_ok() IS NOT TRUE THEN
                        RAISE EXCEPTION 'Invalid order permissions or number guards';
                    END IF;
                END
                $check$;
                """);
        }

        // NULL marks manual entry. Keep historic origins without an assignment readable,
        // but require each new origin to match the order's immutable assignment.
        private const string ModeGuard = """
            DECLARE
                active_revision bigint;
                active_mode text;
                active_first bigint;
                active_pattern text;
                active_digits integer;
                last_issued bigint;
                issued_at timestamp;
                issued_number text;
                expected_number text;
                mask record;
                widest text;
                serial_part text;
                matcher text;
                historical bigint;
            BEGIN
                IF TG_TABLE_NAME = 'order_origin' THEN
                    IF NOT EXISTS (SELECT FROM projects.number_assignment a
                        WHERE a.tenant_id = NEW.tenant_id AND a.company_id = NEW.company_id
                            AND a.customer_id = NEW.customer_id AND a.order_id = NEW.order_id
                            AND a.sequence IS NOT DISTINCT FROM NEW.sequence) THEN
                        RAISE check_violation USING CONSTRAINT = 'origin_assignment';
                    END IF;
                    RETURN NEW;
                END IF;

                SELECT s.revision, s.mode, s.first, s.pattern, s.digits
                    INTO active_revision, active_mode, active_first, active_pattern, active_digits
                    FROM projects.order_series s
                    WHERE s.tenant_id = NEW.tenant_id AND s.company_id = NEW.company_id
                    ORDER BY s.revision DESC LIMIT 1;
                IF TG_TABLE_NAME IN ('number_assignment', 'order_series') THEN
                    SELECT greatest(coalesce(active_first, 1) - 1,
                        (SELECT max(a.sequence) FROM projects.number_assignment a
                            WHERE a.tenant_id = NEW.tenant_id AND a.company_id = NEW.company_id),
                        (SELECT max(r.sequence) FROM projects.order_origin r
                            WHERE r.tenant_id = NEW.tenant_id AND r.company_id = NEW.company_id))
                    INTO last_issued;
                END IF;
                IF TG_TABLE_NAME = 'order_series' THEN
                    -- Match both masks, including rows entered manually before assignments existed.
                    -- Keep the same canonical padding and UTC periods as OrderNumbers.Expression.
                    FOR mask IN SELECT DISTINCT pattern, digits FROM (VALUES
                        (coalesce(active_pattern, 'AU-{NR}'), coalesce(active_digits, 6)),
                        (NEW.pattern, NEW.digits)) AS masks(pattern, digits)
                    LOOP
                        widest := replace(replace(replace(replace(mask.pattern, '{JJJJ}', '2000'),
                            '{JJ}', '00'), '{MM}', '12'), '{NR}', '999999999999');
                        IF mask.digits NOT BETWEEN 1 AND 12 OR
                            cardinality(string_to_array(mask.pattern, '{NR}')) <> 2 OR
                            cardinality(string_to_array(mask.pattern, '{JJJJ}')) +
                                cardinality(string_to_array(mask.pattern, '{JJ}')) > 3 OR
                            cardinality(string_to_array(mask.pattern, '{MM}')) > 2 OR
                            widest COLLATE "C" !~ '^[A-Z0-9][A-Z0-9_.-]{0,31}$' THEN
                            RAISE check_violation USING CONSTRAINT = 'series_pattern';
                        END IF;
                        serial_part := CASE WHEN mask.digits = 12 THEN '([0-9]{12})'
                            ELSE format('([0-9]{%s}|[1-9][0-9]{%s,11})', mask.digits, mask.digits) END;
                        matcher := '^' || replace(replace(replace(replace(replace(mask.pattern, '.', '[.]'),
                            '{JJJJ}', '(?:000[1-9]|00[1-9][0-9]|0[1-9][0-9]{2}|[1-9][0-9]{3})'),
                            '{JJ}', '[0-9]{2}'), '{MM}', '(?:0[1-9]|1[0-2])'), '{NR}', serial_part) || '$';
                        SELECT max(substring(o.number COLLATE "C" FROM matcher)::bigint) INTO historical
                            FROM projects.customer_order o
                            WHERE o.tenant_id = NEW.tenant_id AND o.company_id = NEW.company_id;
                        last_issued := greatest(last_issued, historical);
                    END LOOP;
                    IF NEW.revision <> coalesce(active_revision, 0) + 1 OR
                        (active_mode IN ('automatic', 'manual') AND NEW.mode = 'legacy') OR
                        (NEW.first = 1000000000000 AND last_issued < 999999999999) OR
                        NEW.first <= least(last_issued, 999999999999) THEN
                        RAISE check_violation USING CONSTRAINT = 'series_floor';
                    END IF;
                ELSIF TG_TABLE_NAME = 'number_assignment' THEN
                    IF NEW.series_revision <> coalesce(active_revision, 0) OR
                        (NEW.sequence IS NULL) <> coalesce(active_mode = 'manual', false) THEN
                        RAISE check_violation USING CONSTRAINT = 'assignment_mode';
                    END IF;
                    IF NEW.sequence IS NOT NULL THEN
                        SELECT o.occurred_at AT TIME ZONE 'UTC', o.number INTO issued_at, issued_number
                            FROM projects.customer_order o
                            WHERE o.tenant_id = NEW.tenant_id AND o.id = NEW.order_id AND o.company_id = NEW.company_id;
                        expected_number := replace(replace(replace(replace(coalesce(active_pattern, 'AU-{NR}'),
                            '{JJJJ}', to_char(issued_at, 'YYYY')), '{JJ}', to_char(issued_at, 'YY')),
                            '{MM}', to_char(issued_at, 'MM')), '{NR}',
                            lpad(NEW.sequence::text, greatest(coalesce(active_digits, 6), length(NEW.sequence::text)), '0'));
                        IF NEW.sequence <= last_issued OR expected_number IS DISTINCT FROM issued_number THEN
                            RAISE check_violation USING CONSTRAINT = 'assignment_mode';
                        END IF;
                    END IF;
                ELSIF active_revision IS NOT NULL AND NOT EXISTS (SELECT FROM projects.number_assignment a
                    WHERE a.tenant_id = NEW.tenant_id AND a.company_id = NEW.company_id
                        AND a.order_id = NEW.id AND a.series_revision = active_revision) THEN
                    RAISE check_violation USING CONSTRAINT = 'configured_order';
                END IF;
                RETURN NEW;
            END
            """;

        private static void ProtectProjectRequests(MigrationBuilder migrationBuilder)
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
            throw new NotSupportedException("Order assignments, origins and project request identities must remain immutable.");
    }
}

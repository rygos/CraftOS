-- Synthetic reference fixtures, inserted by the disposable cluster administrator.
INSERT INTO craftos_probe_org.tenant (id, label) VALUES
    ('10000000-0000-4000-8000-000000000001', 'Mandant A'),
    ('10000000-0000-4000-8000-000000000002', 'Mandant B');
INSERT INTO craftos_probe_org.company_group (id, tenant_id, label) VALUES
    ('20000000-0000-4000-8000-000000000001','10000000-0000-4000-8000-000000000001','Gruppe A'),
    ('20000000-0000-4000-8000-000000000002','10000000-0000-4000-8000-000000000002','Gruppe B');
INSERT INTO craftos_probe_org.company (id, tenant_id, company_group_id, label) VALUES
    ('30000000-0000-4000-8000-000000000001','10000000-0000-4000-8000-000000000001','20000000-0000-4000-8000-000000000001','Gesellschaft A1'),
    ('30000000-0000-4000-8000-000000000002','10000000-0000-4000-8000-000000000001',NULL,'Gesellschaft A2'),
    ('30000000-0000-4000-8000-000000000003','10000000-0000-4000-8000-000000000002','20000000-0000-4000-8000-000000000002','Gesellschaft B1');
INSERT INTO craftos_probe_org.branch (id, tenant_id, company_id, branch_code, label) VALUES
    ('40000000-0000-4000-8000-000000000001','10000000-0000-4000-8000-000000000001','30000000-0000-4000-8000-000000000001','HQ','Niederlassung A1'),
    ('40000000-0000-4000-8000-000000000002','10000000-0000-4000-8000-000000000001','30000000-0000-4000-8000-000000000002','HQ','Niederlassung A2'),
    ('40000000-0000-4000-8000-000000000003','10000000-0000-4000-8000-000000000002','30000000-0000-4000-8000-000000000003','HQ','Niederlassung B1');
CREATE TEMP TABLE assert_bootstrap (id int);
CREATE FUNCTION pg_temp.assert_true(value boolean, label text) RETURNS void
    LANGUAGE plpgsql SET search_path = pg_catalog AS $assert$
BEGIN
    IF value IS DISTINCT FROM true THEN RAISE EXCEPTION 'Assertion failed: %', label; END IF;
    RAISE NOTICE 'ok - %', label;
END $assert$;

SELECT pg_temp.assert_true((SELECT count(*) = 3 FROM craftos_probe_org.branch), 'fixture: two tenants, three companies, three branches');
SELECT pg_temp.assert_true((SELECT count(*) = 3 FROM craftos_probe_org.branch WHERE branch_code = 'HQ'), 'same business code allowed in distinct company scopes');
SELECT pg_temp.assert_true((SELECT count(*) = 5 FROM pg_catalog.pg_class WHERE relnamespace = 'craftos_probe_org'::regnamespace AND relrowsecurity AND relforcerowsecurity), 'forced RLS on the five tenant/company tables');

SET ROLE craftos_probe_runtime;
SELECT pg_temp.assert_true((SELECT count(*) = 0 FROM craftos_probe_org.branch), 'missing context hides company data');
SELECT pg_temp.assert_true((SELECT count(*) = 0 FROM craftos_probe_org.company), 'missing context hides tenant directory');
SELECT pg_temp.assert_true(NOT pg_catalog.has_table_privilege('craftos_probe_org.tenant','SELECT'), 'runtime cannot read the global tenant registry');
SELECT pg_temp.assert_true(NOT pg_catalog.pg_has_role(current_user,'craftos_probe_owner','MEMBER') AND
    (SELECT NOT rolbypassrls AND NOT rolsuper FROM pg_catalog.pg_roles WHERE rolname = current_user), 'runtime is not owner, superuser or BYPASSRLS');
SELECT pg_temp.assert_true(NOT pg_catalog.has_schema_privilege('craftos_probe_org','CREATE'), 'runtime lacks schema DDL privilege');

BEGIN;
SELECT set_config('craftos.tenant_id', '10000000-0000-4000-8000-000000000001', true);
SELECT set_config('craftos.company_id', '', true);
SELECT pg_temp.assert_true((SELECT count(*) = 2 AND bool_and(tenant_id = '10000000-0000-4000-8000-000000000001'::uuid)
    FROM craftos_probe_org.company), 'tenant directory contains A1 and A2 only');
SELECT pg_temp.assert_true((SELECT count(*) = 0 FROM craftos_probe_org.branch), 'missing company does not widen company access');
SELECT set_config('craftos.company_id', '30000000-0000-4000-8000-000000000003', true);
SELECT pg_temp.assert_true((SELECT count(*) = 0 FROM craftos_probe_org.branch), 'tenant and company must refer to the same scope');
SELECT set_config('craftos.company_id', '30000000-0000-4000-8000-000000000001', true);
SELECT pg_temp.assert_true((SELECT array_agg(label) = ARRAY['Niederlassung A1'] FROM craftos_probe_org.branch), 'A1 sees only its own branch');
DO $probe$
BEGIN
    BEGIN
        INSERT INTO craftos_probe_org.branch (tenant_id, company_id, branch_code, label) VALUES
            ('10000000-0000-4000-8000-000000000002','30000000-0000-4000-8000-000000000003','TEST','Nicht freigegeben');
        RAISE EXCEPTION 'Cross-tenant INSERT should fail';
    EXCEPTION WHEN insufficient_privilege THEN
        PERFORM pg_temp.assert_true(true, 'RLS WITH CHECK rejects cross-tenant INSERT');
    END;
    BEGIN
        INSERT INTO craftos_probe_org.branch (tenant_id, company_id, branch_code, label) VALUES
            ('10000000-0000-4000-8000-000000000001','30000000-0000-4000-8000-000000000002','TEST','Nicht freigegeben');
        RAISE EXCEPTION 'Cross-company INSERT should fail';
    EXCEPTION WHEN insufficient_privilege THEN
        PERFORM pg_temp.assert_true(true, 'RLS WITH CHECK rejects cross-company INSERT');
    END;
    BEGIN
        INSERT INTO craftos_probe_org.branch (tenant_id, company_id, branch_code, label) VALUES
            ('10000000-0000-4000-8000-000000000001','30000000-0000-4000-8000-000000000001','HQ','Doppelte Nummer');
        RAISE EXCEPTION 'Duplicate within a company should fail';
    EXCEPTION WHEN unique_violation THEN
        PERFORM pg_temp.assert_true(true, 'branch code is unique within one company');
    END;
    BEGIN
        INSERT INTO craftos_probe_org.department (tenant_id, company_id, branch_id, label) VALUES
            ('10000000-0000-4000-8000-000000000001','30000000-0000-4000-8000-000000000001','40000000-0000-4000-8000-000000000002','Falsche Niederlassung');
        RAISE EXCEPTION 'Cross-company branch reference should fail';
    EXCEPTION WHEN foreign_key_violation THEN
        PERFORM pg_temp.assert_true(true, 'composite FK rejects a branch in another company');
    END;
END $probe$;
INSERT INTO craftos_probe_org.department (tenant_id, company_id, branch_id, label) VALUES
    ('10000000-0000-4000-8000-000000000001','30000000-0000-4000-8000-000000000001','40000000-0000-4000-8000-000000000001','Werkstatt'),
    ('10000000-0000-4000-8000-000000000001','30000000-0000-4000-8000-000000000001',NULL,'Zentrale');
SELECT pg_temp.assert_true((SELECT count(*) = 2 FROM craftos_probe_org.department), 'valid and deliberately company-wide departments are accepted');
WITH touched AS (UPDATE craftos_probe_org.branch SET label = 'Nicht freigegeben'
    WHERE id = '40000000-0000-4000-8000-000000000002' RETURNING id)
SELECT pg_temp.assert_true((SELECT count(*) = 0 FROM touched), 'RLS USING hides other company for UPDATE');
WITH touched AS (UPDATE craftos_probe_org.branch SET label = 'A1 korrigiert'
    WHERE id = '40000000-0000-4000-8000-000000000001' RETURNING id)
SELECT pg_temp.assert_true((SELECT count(*) = 1 FROM touched), 'authorized UPDATE still works');
SELECT pg_temp.assert_true(NOT pg_catalog.has_column_privilege('craftos_probe_org.branch','company_id','UPDATE'), 'runtime cannot reassign scope columns');
COMMIT;
SELECT pg_temp.assert_true((SELECT count(*) = 0 FROM craftos_probe_org.branch), 'same connection loses transaction scope after COMMIT');
SELECT pg_temp.assert_true((SELECT count(*) = 0 FROM craftos_probe_org.company), 'tenant directory is empty after COMMIT');

BEGIN;
SELECT set_config('craftos.tenant_id', '10000000-0000-4000-8000-000000000002', true);
SELECT set_config('craftos.company_id', '30000000-0000-4000-8000-000000000003', true);
SELECT pg_temp.assert_true((SELECT array_agg(label) = ARRAY['Niederlassung B1'] FROM craftos_probe_org.branch), 'same connection now sees only tenant B');
ROLLBACK;
SELECT pg_temp.assert_true((SELECT count(*) = 0 FROM craftos_probe_org.branch), 'same connection loses transaction scope after ROLLBACK');
SELECT pg_temp.assert_true((SELECT count(*) = 0 FROM craftos_probe_org.company), 'tenant directory is empty after ROLLBACK');

BEGIN;
SELECT set_config('craftos.tenant_id', 'not-a-uuid', true);
SELECT set_config('craftos.company_id', '30000000-0000-4000-8000-000000000001', true);
DO $probe$
BEGIN
    BEGIN
        PERFORM id FROM craftos_probe_org.branch;
        RAISE EXCEPTION 'Malformed tenant scope should fail';
    EXCEPTION WHEN invalid_text_representation THEN
        PERFORM pg_temp.assert_true(true, 'malformed tenant setting is rejected');
    END;
END $probe$;
ROLLBACK;
RESET ROLE;

SET ROLE craftos_probe_owner;
SELECT pg_temp.assert_true((SELECT count(*) = 0 FROM craftos_probe_org.branch), 'FORCE RLS also constrains table owner during normal access');
RESET ROLE;

DO $probe$
BEGIN
    BEGIN
        INSERT INTO craftos_probe_org.company (tenant_id, company_group_id, label) VALUES
            ('10000000-0000-4000-8000-000000000002','20000000-0000-4000-8000-000000000001','Falsche Gruppe');
        RAISE EXCEPTION 'Cross-tenant group reference should fail even for fixture administrator';
    EXCEPTION WHEN foreign_key_violation THEN
        PERFORM pg_temp.assert_true(true, 'composite FK rejects a company group in another tenant independent of RLS');
    END;
END $probe$;

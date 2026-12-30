-- Run only against the dedicated local development DB as bootstrap postgres.
-- The bootstrap tool wraps this and password assignment in one transaction.
DO $$
BEGIN
    IF current_database() <> 'craftos' OR session_user <> 'postgres' THEN
        RAISE EXCEPTION 'This bootstrap is limited to the local CraftOS database';
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'craftos_host_owner') THEN
        CREATE ROLE craftos_host_owner NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'craftos_host_migrator') THEN
        CREATE ROLE craftos_host_migrator LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'craftos_host_runtime') THEN
        CREATE ROLE craftos_host_runtime LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'craftos_identity_owner') THEN
        CREATE ROLE craftos_identity_owner NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'craftos_crm_owner') THEN
        CREATE ROLE craftos_crm_owner NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'craftos_catalog_owner') THEN
        CREATE ROLE craftos_catalog_owner NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'craftos_documents_owner') THEN
        CREATE ROLE craftos_documents_owner NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'craftos_assets_owner') THEN
        CREATE ROLE craftos_assets_owner NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'craftos_projects_owner') THEN
        CREATE ROLE craftos_projects_owner NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'craftos_sales_owner') THEN
        CREATE ROLE craftos_sales_owner NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'craftos_billing_owner') THEN
        CREATE ROLE craftos_billing_owner NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'craftos_inventory_owner') THEN
        CREATE ROLE craftos_inventory_owner NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'craftos_personnel_owner') THEN
        CREATE ROLE craftos_personnel_owner NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'craftos_scheduling_owner') THEN
        CREATE ROLE craftos_scheduling_owner NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'craftos_time_tracking_owner') THEN
        CREATE ROLE craftos_time_tracking_owner NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'craftos_payroll_owner') THEN
        CREATE ROLE craftos_payroll_owner NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'craftos_purchasing_owner') THEN
        CREATE ROLE craftos_purchasing_owner NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'craftos_communication_owner') THEN
        CREATE ROLE craftos_communication_owner NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'craftos_portal_owner') THEN
        CREATE ROLE craftos_portal_owner NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'craftos_tenancy_owner') THEN
        CREATE ROLE craftos_tenancy_owner NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
    END IF;
    IF EXISTS (SELECT FROM pg_roles WHERE rolname IN ('craftos_host_owner','craftos_host_migrator','craftos_host_runtime','craftos_tenancy_owner','craftos_identity_owner','craftos_crm_owner','craftos_sales_owner','craftos_billing_owner','craftos_personnel_owner','craftos_scheduling_owner','craftos_time_tracking_owner','craftos_payroll_owner','craftos_purchasing_owner','craftos_inventory_owner','craftos_projects_owner','craftos_communication_owner','craftos_portal_owner','craftos_catalog_owner','craftos_documents_owner','craftos_assets_owner')
        AND (rolsuper OR rolcreaterole OR rolcreatedb OR rolreplication OR rolbypassrls OR rolinherit
            OR rolcanlogin = (rolname IN ('craftos_host_owner','craftos_tenancy_owner','craftos_identity_owner','craftos_crm_owner','craftos_sales_owner','craftos_billing_owner','craftos_personnel_owner','craftos_scheduling_owner','craftos_time_tracking_owner','craftos_payroll_owner','craftos_purchasing_owner','craftos_inventory_owner','craftos_projects_owner','craftos_communication_owner','craftos_portal_owner','craftos_catalog_owner','craftos_documents_owner','craftos_assets_owner')))) THEN
        RAISE EXCEPTION 'Existing Host roles have unexpected attributes';
    END IF;
    IF EXISTS (SELECT FROM pg_auth_members membership JOIN pg_roles member ON member.oid = membership.member
        JOIN pg_roles granted ON granted.oid = membership.roleid
        WHERE member.rolname IN ('craftos_host_owner','craftos_host_migrator','craftos_host_runtime','craftos_tenancy_owner','craftos_identity_owner','craftos_crm_owner','craftos_sales_owner','craftos_billing_owner','craftos_personnel_owner','craftos_scheduling_owner','craftos_time_tracking_owner','craftos_payroll_owner','craftos_purchasing_owner','craftos_inventory_owner','craftos_projects_owner','craftos_communication_owner','craftos_portal_owner','craftos_catalog_owner','craftos_documents_owner','craftos_assets_owner')
        AND NOT (member.rolname = 'craftos_host_migrator' AND granted.rolname IN ('craftos_host_owner','craftos_tenancy_owner','craftos_identity_owner','craftos_crm_owner','craftos_sales_owner','craftos_billing_owner','craftos_personnel_owner','craftos_scheduling_owner','craftos_time_tracking_owner','craftos_payroll_owner','craftos_purchasing_owner','craftos_inventory_owner','craftos_projects_owner','craftos_communication_owner','craftos_portal_owner','craftos_catalog_owner','craftos_documents_owner','craftos_assets_owner')
            AND NOT membership.inherit_option AND NOT membership.admin_option AND membership.set_option)) THEN
        RAISE EXCEPTION 'Existing Host roles have unexpected memberships';
    END IF;
END $$;
REVOKE ALL ON DATABASE craftos FROM PUBLIC;
REVOKE ALL ON SCHEMA public FROM PUBLIC;
GRANT CONNECT ON DATABASE craftos TO craftos_host_runtime, craftos_host_migrator;
GRANT craftos_host_owner TO craftos_host_migrator WITH INHERIT FALSE, SET TRUE, ADMIN FALSE;
GRANT craftos_tenancy_owner TO craftos_host_migrator WITH INHERIT FALSE, SET TRUE, ADMIN FALSE;
GRANT craftos_identity_owner TO craftos_host_migrator WITH INHERIT FALSE, SET TRUE, ADMIN FALSE;
GRANT craftos_crm_owner TO craftos_host_migrator WITH INHERIT FALSE, SET TRUE, ADMIN FALSE;
GRANT craftos_catalog_owner TO craftos_host_migrator WITH INHERIT FALSE, SET TRUE, ADMIN FALSE;
GRANT craftos_documents_owner TO craftos_host_migrator WITH INHERIT FALSE, SET TRUE, ADMIN FALSE;
GRANT craftos_assets_owner TO craftos_host_migrator WITH INHERIT FALSE, SET TRUE, ADMIN FALSE;
GRANT craftos_projects_owner TO craftos_host_migrator WITH INHERIT FALSE, SET TRUE, ADMIN FALSE;
GRANT craftos_sales_owner TO craftos_host_migrator WITH INHERIT FALSE, SET TRUE, ADMIN FALSE;
GRANT craftos_billing_owner TO craftos_host_migrator WITH INHERIT FALSE, SET TRUE, ADMIN FALSE;
GRANT craftos_inventory_owner TO craftos_host_migrator WITH INHERIT FALSE, SET TRUE, ADMIN FALSE;
GRANT craftos_personnel_owner TO craftos_host_migrator WITH INHERIT FALSE, SET TRUE, ADMIN FALSE;
GRANT craftos_scheduling_owner TO craftos_host_migrator WITH INHERIT FALSE, SET TRUE, ADMIN FALSE;
GRANT craftos_time_tracking_owner TO craftos_host_migrator WITH INHERIT FALSE, SET TRUE, ADMIN FALSE;
GRANT craftos_payroll_owner TO craftos_host_migrator WITH INHERIT FALSE, SET TRUE, ADMIN FALSE;
GRANT craftos_purchasing_owner TO craftos_host_migrator WITH INHERIT FALSE, SET TRUE, ADMIN FALSE;
GRANT craftos_communication_owner TO craftos_host_migrator WITH INHERIT FALSE, SET TRUE, ADMIN FALSE;
GRANT craftos_portal_owner TO craftos_host_migrator WITH INHERIT FALSE, SET TRUE, ADMIN FALSE;
CREATE SCHEMA IF NOT EXISTS tenancy AUTHORIZATION craftos_tenancy_owner;
CREATE SCHEMA IF NOT EXISTS identity AUTHORIZATION craftos_identity_owner;
CREATE SCHEMA IF NOT EXISTS crm AUTHORIZATION craftos_crm_owner;
CREATE SCHEMA IF NOT EXISTS catalog AUTHORIZATION craftos_catalog_owner;
CREATE SCHEMA IF NOT EXISTS documents AUTHORIZATION craftos_documents_owner;
CREATE SCHEMA IF NOT EXISTS assets AUTHORIZATION craftos_assets_owner;
CREATE SCHEMA IF NOT EXISTS projects AUTHORIZATION craftos_projects_owner;
CREATE SCHEMA IF NOT EXISTS sales AUTHORIZATION craftos_sales_owner;
CREATE SCHEMA IF NOT EXISTS billing AUTHORIZATION craftos_billing_owner;
CREATE SCHEMA IF NOT EXISTS communication AUTHORIZATION craftos_communication_owner;
CREATE SCHEMA IF NOT EXISTS portal AUTHORIZATION craftos_portal_owner;
REVOKE ALL ON SCHEMA tenancy FROM PUBLIC;
CREATE SCHEMA IF NOT EXISTS inventory AUTHORIZATION craftos_inventory_owner;
CREATE SCHEMA IF NOT EXISTS personnel AUTHORIZATION craftos_personnel_owner;
CREATE SCHEMA IF NOT EXISTS scheduling AUTHORIZATION craftos_scheduling_owner;
CREATE SCHEMA IF NOT EXISTS time_tracking AUTHORIZATION craftos_time_tracking_owner;
CREATE SCHEMA IF NOT EXISTS payroll AUTHORIZATION craftos_payroll_owner;
CREATE SCHEMA IF NOT EXISTS purchasing AUTHORIZATION craftos_purchasing_owner;
CREATE SCHEMA IF NOT EXISTS communication AUTHORIZATION craftos_communication_owner;
CREATE SCHEMA IF NOT EXISTS portal AUTHORIZATION craftos_portal_owner;
REVOKE ALL ON SCHEMA tenancy FROM PUBLIC;
REVOKE ALL ON SCHEMA identity FROM PUBLIC;
REVOKE ALL ON SCHEMA crm FROM PUBLIC;
REVOKE ALL ON SCHEMA catalog FROM PUBLIC;
REVOKE ALL ON SCHEMA documents FROM PUBLIC;
REVOKE ALL ON SCHEMA assets FROM PUBLIC;
REVOKE ALL ON SCHEMA projects FROM PUBLIC;
REVOKE ALL ON SCHEMA sales FROM PUBLIC;
REVOKE ALL ON SCHEMA billing FROM PUBLIC;
REVOKE ALL ON SCHEMA inventory FROM PUBLIC;
REVOKE ALL ON SCHEMA personnel FROM PUBLIC;
REVOKE ALL ON SCHEMA scheduling FROM PUBLIC;
REVOKE ALL ON SCHEMA time_tracking FROM PUBLIC;
REVOKE ALL ON SCHEMA payroll FROM PUBLIC;
REVOKE ALL ON SCHEMA purchasing FROM PUBLIC;
REVOKE ALL ON SCHEMA communication FROM PUBLIC;
REVOKE ALL ON SCHEMA portal FROM PUBLIC;
GRANT USAGE ON SCHEMA tenancy TO craftos_host_runtime;
GRANT USAGE ON SCHEMA identity TO craftos_host_runtime;
GRANT USAGE ON SCHEMA crm TO craftos_host_runtime;
GRANT USAGE ON SCHEMA catalog TO craftos_host_runtime;
GRANT USAGE ON SCHEMA documents TO craftos_host_runtime;
GRANT USAGE ON SCHEMA assets TO craftos_host_runtime;
GRANT USAGE ON SCHEMA projects TO craftos_host_runtime;
GRANT USAGE ON SCHEMA sales TO craftos_host_runtime;
GRANT USAGE ON SCHEMA billing TO craftos_host_runtime;
GRANT USAGE ON SCHEMA inventory TO craftos_host_runtime;
GRANT USAGE ON SCHEMA personnel TO craftos_host_runtime;
GRANT USAGE ON SCHEMA scheduling TO craftos_host_runtime;
GRANT USAGE ON SCHEMA time_tracking TO craftos_host_runtime;
GRANT USAGE ON SCHEMA payroll TO craftos_host_runtime;
GRANT USAGE ON SCHEMA purchasing TO craftos_host_runtime;
GRANT USAGE ON SCHEMA communication TO craftos_host_runtime;
GRANT USAGE ON SCHEMA portal TO craftos_host_runtime;
ALTER DEFAULT PRIVILEGES FOR ROLE craftos_tenancy_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
ALTER DEFAULT PRIVILEGES FOR ROLE craftos_identity_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
ALTER DEFAULT PRIVILEGES FOR ROLE craftos_crm_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
ALTER DEFAULT PRIVILEGES FOR ROLE craftos_catalog_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
ALTER DEFAULT PRIVILEGES FOR ROLE craftos_documents_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
ALTER DEFAULT PRIVILEGES FOR ROLE craftos_assets_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
ALTER DEFAULT PRIVILEGES FOR ROLE craftos_projects_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
ALTER DEFAULT PRIVILEGES FOR ROLE craftos_sales_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
ALTER DEFAULT PRIVILEGES FOR ROLE craftos_billing_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
ALTER DEFAULT PRIVILEGES FOR ROLE craftos_inventory_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
ALTER DEFAULT PRIVILEGES FOR ROLE craftos_personnel_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
ALTER DEFAULT PRIVILEGES FOR ROLE craftos_scheduling_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
ALTER DEFAULT PRIVILEGES FOR ROLE craftos_time_tracking_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
ALTER DEFAULT PRIVILEGES FOR ROLE craftos_payroll_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
ALTER DEFAULT PRIVILEGES FOR ROLE craftos_purchasing_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
ALTER DEFAULT PRIVILEGES FOR ROLE craftos_communication_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
ALTER DEFAULT PRIVILEGES FOR ROLE craftos_portal_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
CREATE SCHEMA IF NOT EXISTS craftos_host AUTHORIZATION craftos_host_owner;
DO $$
BEGIN
    IF NOT EXISTS (SELECT FROM pg_namespace WHERE nspname = 'identity'
                  AND nspowner = 'craftos_identity_owner'::regrole) THEN
        RAISE EXCEPTION 'Existing Identity schema has unexpected owner';
    END IF;
    IF NOT EXISTS (SELECT FROM pg_namespace WHERE nspname = 'crm'
                  AND nspowner = 'craftos_crm_owner'::regrole) THEN
        RAISE EXCEPTION 'Existing CRM schema has unexpected owner';
    END IF;
    IF NOT EXISTS (SELECT FROM pg_namespace WHERE nspname = 'catalog'
                  AND nspowner = 'craftos_catalog_owner'::regrole) THEN
        RAISE EXCEPTION 'Existing Catalog schema has unexpected owner';
    END IF;
    IF NOT EXISTS (SELECT FROM pg_namespace WHERE nspname = 'documents'
                  AND nspowner = 'craftos_documents_owner'::regrole) THEN
        RAISE EXCEPTION 'Existing Documents schema has unexpected owner';
    END IF;
    IF NOT EXISTS (SELECT FROM pg_namespace WHERE nspname = 'assets'
                  AND nspowner = 'craftos_assets_owner'::regrole) THEN
        RAISE EXCEPTION 'Existing AssetManagement schema has unexpected owner';
    END IF;
    IF NOT EXISTS (SELECT FROM pg_namespace WHERE nspname = 'projects'
                  AND nspowner = 'craftos_projects_owner'::regrole) THEN
        RAISE EXCEPTION 'Existing Projects schema has unexpected owner';
    END IF;
    IF NOT EXISTS (SELECT FROM pg_namespace WHERE nspname = 'sales'
                  AND nspowner = 'craftos_sales_owner'::regrole) THEN
        RAISE EXCEPTION 'Existing Sales schema has unexpected owner';
    END IF;
    IF NOT EXISTS (SELECT FROM pg_namespace WHERE nspname = 'billing'
                  AND nspowner = 'craftos_billing_owner'::regrole) THEN
        RAISE EXCEPTION 'Existing Billing schema has unexpected owner';
    END IF;
    IF NOT EXISTS (SELECT FROM pg_namespace WHERE nspname = 'inventory'
                  AND nspowner = 'craftos_inventory_owner'::regrole) THEN
        RAISE EXCEPTION 'Existing Inventory schema has unexpected owner';
    END IF;
    IF NOT EXISTS (SELECT FROM pg_namespace WHERE nspname = 'personnel'
                  AND nspowner = 'craftos_personnel_owner'::regrole) THEN
        RAISE EXCEPTION 'Existing HumanResources schema has unexpected owner';
    END IF;
    IF NOT EXISTS (SELECT FROM pg_namespace WHERE nspname = 'scheduling'
                  AND nspowner = 'craftos_scheduling_owner'::regrole) THEN
        RAISE EXCEPTION 'Existing Scheduling schema has unexpected owner';
    END IF;
    IF NOT EXISTS (SELECT FROM pg_namespace WHERE nspname = 'time_tracking'
                  AND nspowner = 'craftos_time_tracking_owner'::regrole) THEN
        RAISE EXCEPTION 'Existing TimeTracking schema has unexpected owner';
    END IF;
    IF NOT EXISTS (SELECT FROM pg_namespace WHERE nspname = 'payroll'
                  AND nspowner = 'craftos_payroll_owner'::regrole) THEN
        RAISE EXCEPTION 'Existing Payroll schema has unexpected owner';
    END IF;
    IF NOT EXISTS (SELECT FROM pg_namespace WHERE nspname = 'purchasing'
                  AND nspowner = 'craftos_purchasing_owner'::regrole) THEN
        RAISE EXCEPTION 'Existing Purchasing schema has unexpected owner';
    END IF;
    IF NOT EXISTS (SELECT FROM pg_namespace WHERE nspname = 'communication'
                  AND nspowner = 'craftos_communication_owner'::regrole) THEN
        RAISE EXCEPTION 'Existing Communication schema has unexpected owner';
    END IF;
    IF NOT EXISTS (SELECT FROM pg_namespace WHERE nspname = 'portal'
                  AND nspowner = 'craftos_portal_owner'::regrole) THEN
        RAISE EXCEPTION 'Existing CustomerPortal schema has unexpected owner';
    END IF;
    IF NOT EXISTS (SELECT FROM pg_namespace WHERE nspname = 'tenancy'
                  AND nspowner = 'craftos_tenancy_owner'::regrole) THEN
        RAISE EXCEPTION 'Existing Tenancy schema has unexpected owner';
    END IF;
    IF NOT EXISTS (SELECT FROM pg_namespace WHERE nspname = 'craftos_host'
                  AND nspowner = 'craftos_host_owner'::regrole) THEN
        RAISE EXCEPTION 'Existing Host schema has unexpected owner';
    END IF;
END $$;
REVOKE ALL ON SCHEMA craftos_host FROM PUBLIC;
GRANT USAGE ON SCHEMA craftos_host TO craftos_host_runtime;
ALTER DEFAULT PRIVILEGES FOR ROLE craftos_host_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;

DO $$
DECLARE
    runtime CONSTANT name := 'craftos_host_runtime';
    capability regclass := to_regclass('craftos_host.capability');
    journal regclass := to_regclass('craftos_host.__ef_migrations_history');
BEGIN
    IF has_database_privilege(runtime, current_database(), 'CREATE,TEMP')
       OR has_schema_privilege(runtime, 'craftos_host', 'CREATE')
       OR has_schema_privilege(runtime, 'tenancy', 'CREATE')
       OR has_schema_privilege(runtime, 'identity', 'CREATE')
       OR has_schema_privilege(runtime, 'crm', 'CREATE')
       OR has_schema_privilege(runtime, 'catalog', 'CREATE')
       OR has_schema_privilege(runtime, 'documents', 'CREATE')
       OR has_schema_privilege(runtime, 'assets', 'CREATE')
       OR has_schema_privilege(runtime, 'projects', 'CREATE')
       OR has_schema_privilege(runtime, 'sales', 'CREATE')
       OR has_schema_privilege(runtime, 'billing', 'CREATE')
       OR has_schema_privilege(runtime, 'inventory', 'CREATE')
       OR has_schema_privilege(runtime, 'personnel', 'CREATE')
       OR has_schema_privilege(runtime, 'scheduling', 'CREATE')
       OR has_schema_privilege(runtime, 'time_tracking', 'CREATE')
       OR has_schema_privilege(runtime, 'payroll', 'CREATE')
       OR has_schema_privilege(runtime, 'purchasing', 'CREATE')
       OR has_schema_privilege(runtime, 'communication', 'CREATE')
       OR has_schema_privilege(runtime, 'portal', 'CREATE')
       OR has_table_privilege(runtime, to_regclass('tenancy.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
       OR has_table_privilege(runtime, to_regclass('identity.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
       OR has_table_privilege(runtime, to_regclass('crm.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
       OR has_table_privilege(runtime, to_regclass('catalog.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
       OR has_table_privilege(runtime, to_regclass('documents.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
       OR has_table_privilege(runtime, to_regclass('assets.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
       OR has_table_privilege(runtime, to_regclass('projects.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
       OR has_table_privilege(runtime, to_regclass('sales.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
       OR has_table_privilege(runtime, to_regclass('billing.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
       OR has_table_privilege(runtime, to_regclass('inventory.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
       OR has_table_privilege(runtime, to_regclass('personnel.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
       OR has_table_privilege(runtime, to_regclass('scheduling.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
       OR has_table_privilege(runtime, to_regclass('time_tracking.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
       OR has_table_privilege(runtime, to_regclass('payroll.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
       OR has_table_privilege(runtime, to_regclass('purchasing.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
       OR has_table_privilege(runtime, to_regclass('communication.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
       OR has_table_privilege(runtime, to_regclass('portal.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
       OR has_any_column_privilege(runtime, to_regclass('tenancy.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,REFERENCES')
       OR has_any_column_privilege(runtime, to_regclass('identity.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,REFERENCES')
       OR has_any_column_privilege(runtime, to_regclass('crm.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,REFERENCES')
       OR has_any_column_privilege(runtime, to_regclass('catalog.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,REFERENCES')
       OR has_any_column_privilege(runtime, to_regclass('documents.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,REFERENCES')
       OR has_any_column_privilege(runtime, to_regclass('assets.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,REFERENCES')
       OR has_any_column_privilege(runtime, to_regclass('projects.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,REFERENCES')
       OR has_any_column_privilege(runtime, to_regclass('sales.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,REFERENCES')
       OR has_any_column_privilege(runtime, to_regclass('billing.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,REFERENCES')
       OR has_any_column_privilege(runtime, to_regclass('inventory.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,REFERENCES')
       OR has_any_column_privilege(runtime, to_regclass('personnel.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,REFERENCES')
       OR has_any_column_privilege(runtime, to_regclass('scheduling.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,REFERENCES')
       OR has_any_column_privilege(runtime, to_regclass('time_tracking.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,REFERENCES')
       OR has_any_column_privilege(runtime, to_regclass('payroll.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,REFERENCES')
       OR has_any_column_privilege(runtime, to_regclass('purchasing.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,REFERENCES')
       OR has_any_column_privilege(runtime, to_regclass('communication.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,REFERENCES')
       OR has_any_column_privilege(runtime, to_regclass('portal.__ef_migrations_history'), 'SELECT,INSERT,UPDATE,REFERENCES')
       OR has_table_privilege(runtime, capability, 'INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN,SELECT WITH GRANT OPTION')
       OR has_any_column_privilege(runtime, capability, 'INSERT,UPDATE,REFERENCES,SELECT WITH GRANT OPTION')
       OR has_table_privilege(runtime, journal, 'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
       OR has_any_column_privilege(runtime, journal, 'SELECT,INSERT,UPDATE,REFERENCES') THEN
        RAISE EXCEPTION 'Existing Host runtime role has unexpected effective privileges';
    END IF;
END $$;

-- Never invoke a module-owned routine as the bootstrap administrator.
SET LOCAL ROLE craftos_host_runtime;
DO $$
BEGIN
    IF to_regclass('identity.personal_session_generation') IS NOT NULL
       OR to_regprocedure('identity.personal_session_generation_grants_ok()') IS NOT NULL THEN
        IF identity.personal_session_generation_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing personal session generation grants differ from the module contract';
        END IF;
    END IF;
    IF to_regclass('personnel.transfer_workplace_head') IS NOT NULL
       OR to_regprocedure('personnel.transfer_workplace_head_grants_ok()') IS NOT NULL THEN
        IF personnel.transfer_workplace_head_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing transfer workplace head grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('identity.offline_grants_ok()') IS NOT NULL THEN
        IF identity.offline_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing offline grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('identity.privacy_grants_ok()') IS NOT NULL THEN
        IF identity.privacy_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing privacy grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('crm.runtime_grants_ok()') IS NOT NULL THEN
        IF crm.runtime_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing CRM grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('catalog.assembly_number_ledger_ok()') IS NOT NULL THEN
        IF catalog.assembly_number_ledger_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing assembly number ledger differs from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('catalog.assemblies_grants_ok()') IS NOT NULL THEN
        IF catalog.assemblies_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing assembly grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('catalog.pricing_grants_ok()') IS NOT NULL THEN
        IF catalog.pricing_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing price grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('catalog.runtime_grants_ok()') IS NOT NULL THEN
        IF catalog.runtime_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing Catalog grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('documents.search_grants_ok()') IS NOT NULL THEN
        IF documents.search_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing document search grants or indexes differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('documents.template_grants_ok()') IS NOT NULL THEN
        IF documents.template_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing template grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('tenancy.publication_grants_ok()') IS NOT NULL THEN
        IF tenancy.publication_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing letterhead policies differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('documents.versions_grants_ok()') IS NOT NULL THEN
        IF documents.versions_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing document version grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('documents.storage_grants_ok()') IS NOT NULL THEN
        IF documents.storage_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing document storage grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('sales.gaeb_grants_ok()') IS NOT NULL THEN
        IF sales.gaeb_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing GAEB draft grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('sales.quote_approval_grants_ok()') IS NOT NULL THEN
        IF sales.quote_approval_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing quotation approval grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('sales.quote_history_grants_ok()') IS NOT NULL THEN
        IF sales.quote_history_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing quotation history constraints differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('sales.quote_grants_ok()') IS NOT NULL THEN
        IF sales.quote_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing quotation grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('billing.invoice_grants_ok()') IS NOT NULL THEN
        IF billing.invoice_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing Billing grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('inventory.stock_grants_ok()') IS NOT NULL THEN
        IF inventory.stock_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing Inventory grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('inventory.warehouse_grants_ok()') IS NOT NULL THEN
        IF inventory.warehouse_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing warehouse grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('inventory.journal_grants_ok()') IS NOT NULL THEN
        IF inventory.journal_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing material journal grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('inventory.count_grants_ok()') IS NOT NULL THEN
        IF inventory.count_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing stock count grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('personnel.directory_grants_ok()') IS NOT NULL THEN
        IF personnel.directory_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing HumanResources grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('personnel.qualification_grants_ok()') IS NOT NULL THEN
        IF personnel.qualification_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing qualification grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('personnel.absence_grants_ok()') IS NOT NULL THEN
        IF personnel.absence_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing absence grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('personnel.work_model_grants_ok()') IS NOT NULL THEN
        IF personnel.work_model_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing work model grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('personnel.warning_rules_ok()') IS NOT NULL THEN
        IF personnel.warning_rules_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing warning rules differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('scheduling.mobile_orders_grants_ok()') IS NOT NULL THEN
        IF scheduling.mobile_orders_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing mobile order grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('scheduling.resources_grants_ok()') IS NOT NULL THEN
        IF scheduling.resources_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing scheduling resources grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('scheduling.calendar_grants_ok()') IS NOT NULL THEN
        IF scheduling.calendar_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing Scheduling grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('time_tracking.correction_withdrawal_grants_ok()') IS NOT NULL THEN
        IF time_tracking.correction_withdrawal_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing correction withdrawal grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('time_tracking.withdrawal_grants_ok()') IS NOT NULL THEN
        IF time_tracking.withdrawal_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing period withdrawal grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('time_tracking.warning_grants_ok()') IS NOT NULL THEN
        IF time_tracking.warning_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing warning acknowledgement grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('time_tracking.mobile_attendance_grants_ok()') IS NOT NULL THEN
        IF time_tracking.mobile_attendance_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing mobile attendance receipt grants or bindings differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('time_tracking.stamp_grants_ok()') IS NOT NULL THEN
        IF time_tracking.stamp_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing stamp journal grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('payroll.period_receipt_grants_ok()') IS NOT NULL THEN
        IF payroll.period_receipt_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing payroll receipt grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('projects.period_receipt_grants_ok()') IS NOT NULL THEN
        IF projects.period_receipt_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing project receipt grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('time_tracking.period_handoff_grants_ok()') IS NOT NULL THEN
        IF time_tracking.period_handoff_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing time handoff grants differ or the period migration is incomplete';
        END IF;
    END IF;
    IF to_regprocedure('time_tracking.period_transfer_metadata_grants_ok()') IS NOT NULL THEN
        IF time_tracking.period_transfer_metadata_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing transfer metadata grants or bindings differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('time_tracking.period_grants_ok()') IS NOT NULL THEN
        IF time_tracking.period_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing monthly time grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('time_tracking.correction_grants_ok()') IS NOT NULL THEN
        IF time_tracking.correction_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing correction grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('time_tracking.allocation_grants_ok()') IS NOT NULL THEN
        IF time_tracking.allocation_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing allocation grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('time_tracking.own_grants_ok()') IS NOT NULL THEN
        IF time_tracking.own_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing TimeTracking grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('purchasing.supplier_grants_ok()') IS NOT NULL THEN
        IF purchasing.supplier_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing Purchasing grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('purchasing.order_grants_ok()') IS NOT NULL THEN
        IF purchasing.order_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing purchase order grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('purchasing.goods_grants_ok()') IS NOT NULL THEN
        IF purchasing.goods_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing goods receipt grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('purchasing.claim_grants_ok()') IS NOT NULL THEN
        IF purchasing.claim_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing supplier claim grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('purchasing.match_grants_ok()') IS NOT NULL THEN
        IF purchasing.match_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing purchase match grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('billing.payment_grants_ok()') IS NOT NULL THEN
        IF billing.payment_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing billing grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('billing.electronic_grants_ok()') IS NOT NULL THEN
        IF billing.electronic_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing billing grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('billing.account_grants_ok()') IS NOT NULL THEN
        IF billing.account_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing billing grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('sales.calculation_grants_ok()') IS NOT NULL THEN
        IF sales.calculation_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing Sales grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('projects.directory_grants_ok()') IS NOT NULL THEN
        IF projects.directory_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing project directory grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('projects.order_origin_grants_ok()') IS NOT NULL THEN
        IF projects.order_origin_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing order origin grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('projects.order_documents_grants_ok()') IS NOT NULL THEN
        IF projects.order_documents_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing order document grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('projects.project_work_grants_ok()') IS NOT NULL THEN
        IF projects.project_work_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing project planning grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('projects.order_contract_grants_ok()') IS NOT NULL THEN
        IF projects.order_contract_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing order contract grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('documents.runtime_grants_ok()') IS NOT NULL THEN
        IF documents.runtime_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing Documents grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('assets.runtime_grants_ok()') IS NOT NULL THEN
        IF assets.runtime_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing AssetManagement grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('projects.runtime_grants_ok()') IS NOT NULL THEN
        IF projects.runtime_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing Projects grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('communication.runtime_grants_ok()') IS NOT NULL THEN
        IF communication.runtime_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing Communication grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('communication.task_grants_ok()') IS NOT NULL THEN
        IF communication.task_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing internal task grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('portal.runtime_grants_ok()') IS NOT NULL THEN
        IF portal.runtime_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing CustomerPortal grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('portal.confirmation_grants_ok()') IS NOT NULL THEN
        IF portal.confirmation_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing portal confirmation grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('crm.property_grants_ok()') IS NOT NULL THEN
        IF crm.property_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing CRM property grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('crm.activity_grants_ok()') IS NOT NULL THEN
        IF crm.activity_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing CRM activity grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('crm.consolidation_grants_ok()') IS NOT NULL THEN
        IF crm.consolidation_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing consolidation grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('crm.number_series_grants_ok()') IS NOT NULL THEN
        IF crm.number_series_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing CRM number series grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('crm.history_grants_ok()') IS NOT NULL THEN
        IF crm.history_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing CRM history grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('crm.address_grants_ok()') IS NOT NULL THEN
        IF crm.address_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing CRM address grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('identity.audit_grants_ok()') IS NOT NULL THEN
        IF identity.audit_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing identity audit view differs from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('tenancy.setup_grants_ok()') IS NOT NULL THEN
        IF tenancy.setup_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing setup grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('tenancy.settings_grants_ok()') IS NOT NULL THEN
        IF tenancy.settings_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing company settings grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('tenancy.audit_grants_ok()') IS NOT NULL THEN
        IF tenancy.audit_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing tenancy audit view differs from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('identity.factor_grants_ok()') IS NOT NULL THEN
        IF identity.factor_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing factor runtime grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('identity.permission_grants_ok()') IS NOT NULL THEN
        IF identity.permission_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing permission runtime grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('identity.access_grants_ok()') IS NOT NULL THEN
        IF identity.access_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing access runtime grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('identity.runtime_grants_ok()') IS NOT NULL THEN
        IF identity.runtime_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing identity runtime grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('tenancy.runtime_grants_ok()') IS NOT NULL THEN
        IF tenancy.runtime_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing tenancy runtime grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('tenancy.unit_grants_ok()') IS NOT NULL THEN
        IF tenancy.unit_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing unit runtime grants differ from the module contract';
        END IF;
    END IF;
    IF to_regprocedure('tenancy.organization_grants_ok()') IS NOT NULL THEN
        IF tenancy.organization_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing organization runtime grants differ from the module contract';
        END IF;
    END IF;
END $$;
RESET ROLE;

-- A fresh or genuinely pre-migration installation has neither its new
-- objects nor their recorded migration. A damaged installed schema may be
-- missing BOTH the watched table and guard; history and related objects must
-- still require the exact module guard. Read EF history only as its owner.
-- Read migration history only as each owner. The three exact runtime-callable
-- boolean checks are validated by their existing owner-scoped contracts.
SET LOCAL ROLE craftos_scheduling_owner;
DO $$
DECLARE
    recorded boolean := false;
BEGIN
    IF to_regclass('scheduling.__ef_migrations_history') IS NOT NULL THEN
        SELECT EXISTS (SELECT FROM scheduling.__ef_migrations_history
            WHERE "MigrationId" = '20261230010000_DispatchPreview') INTO recorded;
    END IF;
    IF recorded IS DISTINCT FROM (to_regclass('scheduling.mobile_dispatch_head') IS NOT NULL)
        OR (recorded OR to_regclass('scheduling.mobile_order_assignment') IS NOT NULL)
            AND to_regprocedure('scheduling.mobile_orders_grants_ok()') IS NULL THEN
        RAISE EXCEPTION 'Mobile dispatch projection differs from migration history';
    END IF;
END $$;
RESET ROLE;

SET LOCAL ROLE craftos_time_tracking_owner;
DO $$
DECLARE
    recorded boolean := false;
BEGIN
    IF to_regclass('time_tracking.__ef_migrations_history') IS NOT NULL THEN
        SELECT EXISTS (SELECT 1 FROM time_tracking.__ef_migrations_history
            WHERE "MigrationId" IN ('20261223191000_PeriodTransferVoteJournal',
                '20261223210500_PeriodTransferProofReferences')) INTO recorded;
    END IF;
    IF recorded OR to_regclass('time_tracking.period_transfer_id') IS NOT NULL
       OR to_regclass('time_tracking.period_transfer_request') IS NOT NULL
       OR to_regclass('time_tracking.period_transfer_vote') IS NOT NULL
       OR to_regclass('time_tracking.period_transfer_recheck_intent') IS NOT NULL
       OR to_regprocedure('time_tracking.period_transfer_vote_journal_structure_ok()') IS NOT NULL
       OR to_regprocedure('time_tracking.period_transfer_vote_journal_grants_ok()') IS NOT NULL THEN
        IF to_regprocedure('time_tracking.period_transfer_vote_journal_grants_ok()') IS NULL
           OR to_regprocedure('time_tracking.period_transfer_vote_journal_structure_ok()') IS NULL THEN
            RAISE EXCEPTION 'Existing inert transfer journal differs from the module contract';
        ELSIF time_tracking.period_transfer_vote_journal_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing inert transfer journal differs from the module contract';
        END IF;
    END IF;
END $$;
RESET ROLE;

SET LOCAL ROLE craftos_personnel_owner;
DO $$
DECLARE
    recorded boolean := false;
BEGIN
    IF to_regclass('personnel.__ef_migrations_history') IS NOT NULL THEN
        SELECT EXISTS (SELECT 1 FROM personnel.__ef_migrations_history
            WHERE "MigrationId" = '20261223173000_TransferWorkplaceHead') INTO recorded;
    END IF;
    IF to_regclass('personnel.transfer_workplace_source_contract') IS NOT NULL THEN
        RAISE EXCEPTION 'Existing transfer workplace head grants differ from the module contract';
    END IF;
    IF recorded OR to_regclass('personnel.transfer_workplace_head') IS NOT NULL
       OR to_regprocedure('personnel.sync_transfer_workplace_head()') IS NOT NULL
       OR to_regprocedure('personnel.transfer_workplace_head_grants_ok()') IS NOT NULL
       OR EXISTS (SELECT 1 FROM pg_trigger
            WHERE tgrelid=to_regclass('personnel.employee_revision') AND tgname='transfer_workplace_head_sync') THEN
        IF to_regprocedure('personnel.transfer_workplace_head_grants_ok()') IS NULL THEN
            RAISE EXCEPTION 'Existing transfer workplace head grants differ from the module contract';
        ELSIF personnel.transfer_workplace_head_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing transfer workplace head grants differ from the module contract';
        END IF;
    END IF;
END $$;
RESET ROLE;

SET LOCAL ROLE craftos_identity_owner;
DO $$
DECLARE
    generation_recorded boolean := false;
    proof_recorded boolean := false;
BEGIN
    IF to_regclass('identity.__ef_migrations_history') IS NOT NULL THEN
        SELECT EXISTS (SELECT 1 FROM identity.__ef_migrations_history
                    WHERE "MigrationId" = '20261223161000_PersonalSessionGenerations'),
               EXISTS (SELECT 1 FROM identity.__ef_migrations_history
                    WHERE "MigrationId" = '20261223211000_PeriodTransferVoteProof')
        INTO generation_recorded, proof_recorded;
    END IF;
    IF generation_recorded OR proof_recorded OR to_regclass('identity.personal_session_generation') IS NOT NULL
       OR to_regprocedure('identity.sync_personal_session_generation()') IS NOT NULL
       OR to_regprocedure('identity.personal_session_generation_grants_ok()') IS NOT NULL
       OR EXISTS (SELECT 1 FROM pg_trigger
            WHERE tgrelid=to_regclass('identity.access_grant') AND tgname='personal_session_generation_sync') THEN
        IF to_regprocedure('identity.personal_session_generation_grants_ok()') IS NULL THEN
            RAISE EXCEPTION 'Existing personal session generation grants differ from the module contract';
        ELSIF identity.personal_session_generation_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing personal session generation grants differ from the module contract';
        END IF;
    END IF;
    -- The TimeTracking REFERENCES migration may already be committed after
    -- an interrupted run. Until the Identity proof migration itself exists,
    -- bootstrap must permit the migrator to finish that genuine later phase.
    IF proof_recorded OR to_regclass('identity.period_transfer_vote_proof') IS NOT NULL
       OR to_regprocedure('identity.period_transfer_vote_proof_grants_ok()') IS NOT NULL THEN
        IF to_regprocedure('identity.period_transfer_vote_proof_grants_ok()') IS NULL THEN
            RAISE EXCEPTION 'Existing inert transfer proof differs from the module contract';
        ELSIF identity.period_transfer_vote_proof_grants_ok() IS NOT TRUE THEN
            RAISE EXCEPTION 'Existing inert transfer proof differs from the module contract';
        END IF;
    END IF;
END $$;
RESET ROLE;

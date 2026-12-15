-- Disposable reference only. The runner creates a new, isolated cluster first.
CREATE ROLE craftos_probe_owner NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOINHERIT NOBYPASSRLS;
CREATE ROLE craftos_probe_runtime NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOINHERIT NOBYPASSRLS;
REVOKE ALL ON DATABASE postgres FROM PUBLIC;
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
CREATE SCHEMA craftos_probe_org AUTHORIZATION craftos_probe_owner;
CREATE SCHEMA craftos_probe_security AUTHORIZATION craftos_probe_owner;

SET LOCAL ROLE craftos_probe_owner;
ALTER DEFAULT PRIVILEGES REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
GRANT USAGE ON SCHEMA craftos_probe_org, craftos_probe_security TO craftos_probe_runtime;

-- Server-verified application scope, not an authentication mechanism.
-- For PostgreSQL custom settings, absence can come back as NULL or an empty string.
CREATE FUNCTION craftos_probe_security.tenant_id() RETURNS uuid
    LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
    AS $$ SELECT nullif(pg_catalog.current_setting('craftos.tenant_id', true), '')::pg_catalog.uuid $$;
CREATE FUNCTION craftos_probe_security.company_id() RETURNS uuid
    LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog
    AS $$ SELECT nullif(pg_catalog.current_setting('craftos.company_id', true), '')::pg_catalog.uuid $$;
GRANT EXECUTE ON FUNCTION craftos_probe_security.tenant_id(), craftos_probe_security.company_id() TO craftos_probe_runtime;

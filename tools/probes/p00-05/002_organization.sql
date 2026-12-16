-- Executable reference for the organization boundary, not the ERP's production migration.
SET LOCAL ROLE craftos_probe_owner;
SET LOCAL search_path = pg_catalog;

CREATE TABLE craftos_probe_org.tenant (
    id uuid PRIMARY KEY DEFAULT pg_catalog.uuidv7(),
    label text NOT NULL CHECK (btrim(label) <> '')
);
CREATE TABLE craftos_probe_org.company_group (
    id uuid PRIMARY KEY DEFAULT pg_catalog.uuidv7(),
    tenant_id uuid NOT NULL REFERENCES craftos_probe_org.tenant (id),
    label text NOT NULL CHECK (btrim(label) <> ''),
    UNIQUE (tenant_id, id)
);
CREATE TABLE craftos_probe_org.company (
    id uuid PRIMARY KEY DEFAULT pg_catalog.uuidv7(),
    tenant_id uuid NOT NULL REFERENCES craftos_probe_org.tenant (id),
    company_group_id uuid,
    label text NOT NULL CHECK (btrim(label) <> ''),
    UNIQUE (tenant_id, id),
    FOREIGN KEY (tenant_id, company_group_id) REFERENCES craftos_probe_org.company_group (tenant_id, id)
);
CREATE TABLE craftos_probe_org.branch (
    id uuid PRIMARY KEY DEFAULT pg_catalog.uuidv7(),
    tenant_id uuid NOT NULL,
    company_id uuid NOT NULL,
    branch_code text NOT NULL CHECK (branch_code = btrim(branch_code) AND branch_code <> ''),
    label text NOT NULL CHECK (btrim(label) <> ''),
    UNIQUE (tenant_id, company_id, id),
    UNIQUE (tenant_id, company_id, branch_code),
    FOREIGN KEY (tenant_id, company_id) REFERENCES craftos_probe_org.company (tenant_id, id)
);
CREATE TABLE craftos_probe_org.department (
    id uuid PRIMARY KEY DEFAULT pg_catalog.uuidv7(),
    tenant_id uuid NOT NULL,
    company_id uuid NOT NULL,
    branch_id uuid,
    label text NOT NULL CHECK (btrim(label) <> ''),
    UNIQUE (tenant_id, company_id, id),
    FOREIGN KEY (tenant_id, company_id) REFERENCES craftos_probe_org.company (tenant_id, id),
    FOREIGN KEY (tenant_id, company_id, branch_id) REFERENCES craftos_probe_org.branch (tenant_id, company_id, id)
);
CREATE TABLE craftos_probe_org.team (
    id uuid PRIMARY KEY DEFAULT pg_catalog.uuidv7(),
    tenant_id uuid NOT NULL,
    company_id uuid NOT NULL,
    department_id uuid,
    label text NOT NULL CHECK (btrim(label) <> ''),
    UNIQUE (tenant_id, company_id, id),
    FOREIGN KEY (tenant_id, company_id) REFERENCES craftos_probe_org.company (tenant_id, id),
    FOREIGN KEY (tenant_id, company_id, department_id) REFERENCES craftos_probe_org.department (tenant_id, company_id, id)
);
CREATE INDEX company_group_fk_idx ON craftos_probe_org.company (tenant_id, company_group_id);
CREATE INDEX department_branch_fk_idx ON craftos_probe_org.department (tenant_id, company_id, branch_id);
CREATE INDEX team_department_fk_idx ON craftos_probe_org.team (tenant_id, company_id, department_id);

ALTER TABLE craftos_probe_org.company_group ENABLE ROW LEVEL SECURITY;
ALTER TABLE craftos_probe_org.company_group FORCE ROW LEVEL SECURITY;
ALTER TABLE craftos_probe_org.company ENABLE ROW LEVEL SECURITY;
ALTER TABLE craftos_probe_org.company FORCE ROW LEVEL SECURITY;
ALTER TABLE craftos_probe_org.branch ENABLE ROW LEVEL SECURITY;
ALTER TABLE craftos_probe_org.branch FORCE ROW LEVEL SECURITY;
ALTER TABLE craftos_probe_org.department ENABLE ROW LEVEL SECURITY;
ALTER TABLE craftos_probe_org.department FORCE ROW LEVEL SECURITY;
ALTER TABLE craftos_probe_org.team ENABLE ROW LEVEL SECURITY;
ALTER TABLE craftos_probe_org.team FORCE ROW LEVEL SECURITY;

-- Tenant-scoped directory reads; company-sensitive data is not part of this directory.
CREATE POLICY tenant_directory_read ON craftos_probe_org.company_group FOR SELECT TO craftos_probe_runtime
    USING (tenant_id = craftos_probe_security.tenant_id());
CREATE POLICY tenant_directory_read ON craftos_probe_org.company FOR SELECT TO craftos_probe_runtime
    USING (tenant_id = craftos_probe_security.tenant_id());

-- Apply the identical, conjunctive predicate to both visible and proposed rows.
CREATE POLICY company_scope ON craftos_probe_org.branch TO craftos_probe_runtime
    USING (tenant_id = craftos_probe_security.tenant_id() AND company_id = craftos_probe_security.company_id())
    WITH CHECK (tenant_id = craftos_probe_security.tenant_id() AND company_id = craftos_probe_security.company_id());
CREATE POLICY company_scope ON craftos_probe_org.department TO craftos_probe_runtime
    USING (tenant_id = craftos_probe_security.tenant_id() AND company_id = craftos_probe_security.company_id())
    WITH CHECK (tenant_id = craftos_probe_security.tenant_id() AND company_id = craftos_probe_security.company_id());
CREATE POLICY company_scope ON craftos_probe_org.team TO craftos_probe_runtime
    USING (tenant_id = craftos_probe_security.tenant_id() AND company_id = craftos_probe_security.company_id())
    WITH CHECK (tenant_id = craftos_probe_security.tenant_id() AND company_id = craftos_probe_security.company_id());

GRANT SELECT ON craftos_probe_org.company_group, craftos_probe_org.company TO craftos_probe_runtime;
GRANT SELECT, INSERT ON craftos_probe_org.branch, craftos_probe_org.department, craftos_probe_org.team TO craftos_probe_runtime;
GRANT UPDATE (label) ON craftos_probe_org.branch, craftos_probe_org.department, craftos_probe_org.team TO craftos_probe_runtime;

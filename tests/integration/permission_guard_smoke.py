"""Transactional catalog drift probes for a disposable migrated Host database."""


def verify_permission_guard(sql, require):
    predicate = """tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                   AND current_setting('craftos.role_admin', true) = 'yes'"""
    wrong_scope = predicate.replace('craftos.tenant_id', 'craftos.actor_id')
    policy = 'role_version ON identity.permission_version'
    for label, change in (
        ('false predicate', f'ALTER POLICY {policy} USING (false)'),
        ('different tenant expression', f'ALTER POLICY {policy} USING ({wrong_scope})'),
        ('explicit check', f'ALTER POLICY {policy} WITH CHECK ({predicate})'),
        ('different role', f'ALTER POLICY {policy} TO craftos_identity_owner'),
        ('restrictive', f'DROP POLICY {policy}; CREATE POLICY {policy} AS RESTRICTIVE '
                        f'TO craftos_host_runtime USING ({predicate})'),
        ('select only', f'DROP POLICY {policy}; CREATE POLICY {policy} FOR SELECT '
                        f'TO craftos_host_runtime USING ({predicate})'),
        ('extra policy', 'CREATE POLICY extra ON identity.permission_version FOR SELECT USING (false)'),
        ('missing SELECT', 'REVOKE SELECT ON identity.permission_version FROM craftos_host_runtime'),
        ('redundant column grant', 'GRANT SELECT (revision) ON identity.permission_version TO craftos_host_runtime'),
        ('different owner', 'ALTER TABLE identity.permission_version OWNER TO postgres'),
        ('missing FORCE', 'ALTER TABLE identity.permission_version NO FORCE ROW LEVEL SECURITY'),
    ):
        lines = sql(f"""BEGIN;
            {change};
            SET LOCAL ROLE craftos_host_runtime;
            SELECT identity.permission_grants_ok();
            ROLLBACK;""").stdout.splitlines()
        require([line for line in lines if line in ('t', 'f')] == ['f'],
                'Permission revision guard rejects ' + label)
    require(sql('SELECT identity.permission_grants_ok()', role='craftos_host_runtime').stdout.strip() == 't',
            'Runtime guard accepts original policy and ACL after rollbacks')


def verify_permission_readiness(sql, ready, require):
    # Committed, strictly narrowing drift is visible to the separate Host connection.
    sql('ALTER POLICY role_version ON identity.permission_version USING (false)')
    try:
        require(ready() == 503, 'Readiness rejects the wrong permission revision predicate')
    finally:
        sql("""ALTER POLICY role_version ON identity.permission_version
               USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
                  AND current_setting('craftos.role_admin', true) = 'yes')""")
    require(ready() == 200, 'Exact admin policy restores readiness without restart')

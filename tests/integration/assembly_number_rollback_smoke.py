"""Real EF migration downgrade checks only in an owned disposable host-smoke DB."""
import os
from pathlib import Path
import re
import tempfile
from uuid import uuid4

from assembly_number_ledger_smoke import LEGACY_TENANT, ident, create, valid


def verify_assembly_rollback(sql, run, root, state, db_port, bootstrap_password, runtime_password,
                             configuration, env, require):
    name = 'assembly_rollback_' + uuid4().hex

    def execute(statement, role='postgres', *, allow_error=False):
        assert role in ('postgres', 'craftos_host_runtime')
        return run(['psql', '-X', '-w', '-h', '127.0.0.1', '-p', db_port, '-d', name,
                    '-U', role, '-v', 'ON_ERROR_STOP=1', '-Atc', statement],
                   env={'PGPASSWORD': bootstrap_password if role == 'postgres' else runtime_password,
                        'PGCONNECT_TIMEOUT': '5', 'LC_ALL': 'C'}, capture_output=True, check=not allow_error)

    sql('CREATE DATABASE ' + name)
    try:
        sql(f"COMMENT ON DATABASE {name} IS 'CraftOS disposable assembly rollback QA'")
        execute(f'REVOKE ALL ON DATABASE {name} FROM PUBLIC; REVOKE ALL ON SCHEMA public FROM PUBLIC; '
                f'GRANT CONNECT ON DATABASE {name} TO craftos_host_runtime, craftos_host_migrator; '
                'CREATE SCHEMA catalog AUTHORIZATION craftos_catalog_owner; '
                'REVOKE ALL ON SCHEMA catalog FROM PUBLIC; GRANT USAGE ON SCHEMA catalog TO craftos_host_runtime;')
        source = (state / 'host-migration.conn').read_text()
        if source.count('Database=craftos;') != 1:
            raise RuntimeError('Expected disposable migration connection')
        with tempfile.TemporaryDirectory(prefix='craftos-assembly-rollback-') as scratch:
            file = Path(scratch) / 'migration.conn'
            with os.fdopen(os.open(file, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600), 'w') as stream:
                stream.write(source.replace('Database=craftos;', f'Database={name};'))
            def phase(value):
                result = run(['dotnet', 'test', '--project',
                    str(root / 'tests/unit/CraftOS.Host.Tests/CraftOS.Host.Tests.csproj'),
                    '--configuration', configuration, '--no-build', '--no-restore', '--',
                    '--filter-class', 'CraftOS.Host.Tests.AssemblyNumberMigrationRollbackTests',
                    '--explicit', 'only', '--fail-skips', 'on'], cwd=root,
                    env=env | {'CRAFTOS_QA_ASSEMBLY_CONN': str(file), 'CRAFTOS_QA_ASSEMBLY_PHASE': value},
                    capture_output=True, check=False)
                output = re.sub(r'\x1b\[[0-9;]*m', '', result.stdout + result.stderr)
                # No credentials or raw provider diagnostics are printed.
                require(result.returncode == 0 and re.search(r'total:\s*1\b', output) and
                    re.search(r'succeeded:\s*1\b', output) and re.search(r'skipped:\s*0\b', output),
                    'Actual explicit EF rollback test passed: ' + value)

            phase('empty')
            valid(execute, LEGACY_TENANT,
                  create(LEGACY_TENANT, 91, 'QA-ROLLBACK', 'manual', None, None, ident(99), 0, 1, 1),
                  'Real runtime creates protected head, first edition, claim and receipt in rollback fixture')
            tables = ('assembly_head', 'assembly_version', 'assembly_number_edition', 'assembly_number_floor',
                      'assembly_number_claim', 'assembly_create_receipt')
            def snapshot():
                return tuple(execute(f"""SELECT count(*), coalesce(encode(sha256(convert_to(
                    string_agg(to_jsonb(r)::text, '' ORDER BY to_jsonb(r)::text COLLATE "C"),'UTF8')),'hex'),'')
                    FROM catalog.{table} r""").stdout.strip() for table in tables)
            before = snapshot()
            require(all(int(before[i].split('|')[0]) == 1 for i in (0, 1, 3, 4, 5)),
                    'Rollback fixture contains actual protected number and receipt')
            phase('nonempty')
            require(snapshot() == before, 'Refused EF downgrade preserves every protected row exactly')
    finally:
        sql('DROP DATABASE ' + name)

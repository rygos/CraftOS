#!/usr/bin/env python3
"""Opt-in #344 QA with a private PostgreSQL 18.7 cluster and Release test build.

Only the documents schema in synthetic databases. No existing connection, Host,
object store, portable export, or user-supplied archive is accepted.
"""
import argparse
import os
from pathlib import Path
import re
import secrets
import shutil
import tempfile
from uuid import uuid4

import mobile_media_private_smoke as media
from mobile_personal_https_smoke import (ROOT, free_port, postgres_cluster,
                                       provision_sql, require, run, write_private)


def verify(pg, work, port, admin, pg_env):
    state = work / 'state'
    state.mkdir(mode=0o700)
    address = ['-h', '127.0.0.1', '-p', str(port), '-w']
    privileged = pg_env | {'PGPASSWORD': admin}
    passwords = {'postgres': admin}

    def connect(name):
        def sql(statement, role='postgres', *, allow_error=False):
            return run([pg/'psql', '-X', '-qAt', *address, '-U', role, '-d', name,
                        '-v', 'ON_ERROR_STOP=1', '-f', '-'], data=statement, check=not allow_error,
                       env=pg_env | {'PGPASSWORD': passwords[role]})
        return sql

    control = connect('postgres')
    require(control('SHOW server_version_num').stdout.strip() == '180007', 'PostgreSQL 18.7')
    control('CREATE DATABASE craftos')
    connect('craftos')('BEGIN;\n' + provision_sql(state, port) + '\nCOMMIT;')
    passwords[media.RUNTIME] = (state/'host-runtime.conn').read_text().split('Password=')[1].strip()
    connection = (state/'host-migration.conn').read_text()
    require(connection.count('Database=craftos;') == 1, 'Fresh migration config')

    def database():
        name = 'media_rollback_' + uuid4().hex
        control('CREATE DATABASE ' + name)
        control(f"COMMENT ON DATABASE {name} IS 'CraftOS disposable private media rollback QA'")
        connect(name)(f'REVOKE ALL ON DATABASE {name} FROM PUBLIC; REVOKE ALL ON SCHEMA public FROM PUBLIC; '
                      f'GRANT CONNECT ON DATABASE {name} TO craftos_host_migrator, craftos_host_runtime;')
        write_private(work/name, connection.replace('Database=craftos;', f'Database={name};'))
        return name

    def phase(name, value):
        env = {k: os.environ[k] for k in ('PATH', 'HOME', 'DOTNET_ROOT', 'DOTNET_CLI_HOME', 'NUGET_PACKAGES',
                                         'DOTNET_PROCESSOR_COUNT', 'MSBUILDDISABLENODEREUSE') if k in os.environ}
        env.update(CRAFTOS_QA_MEDIA_CONN=str(work/name), CRAFTOS_QA_MEDIA_PHASE=value,
                   DOTNET_CLI_TELEMETRY_OPTOUT='1', DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='1')
        result = run(['dotnet', 'test', '--project', ROOT/'tests/unit/CraftOS.Host.Tests',
                      '--configuration', 'Release', '--no-build', '--no-restore', '--', '--filter-class',
                      'CraftOS.Host.Tests.MobileMediaMigrationRollbackTests', '--explicit', 'only',
                      '--fail-skips', 'on'], env=env, check=False)
        output = re.sub(r'\x1b\[[0-9;]*m', '', result.stdout + result.stderr)
        require(result.returncode == 0 and re.search(r'total:\s*1\b', output)
                and re.search(r'succeeded:\s*1\b', output) and re.search(r'skipped:\s*0\b', output),
                'Explicit Documents EF phase ' + value)

    def copies(source, *, private):
        # Take the second dump before any EF test can modify the first restore.
        before = media.snapshot(connect(source), private=private)
        restored = []
        for number in (1, 2):
            target = database()
            archive = work / (target + '.dump')
            run([pg/'pg_dump', *address, '-U', 'postgres', '-d', source, '-Fc', '--schema=documents',
                 '--lock-wait-timeout=5000', '--file', archive], env=privileged)
            run([pg/'pg_restore', *address, '-U', 'postgres', '-d', target, '--single-transaction',
                 '--exit-on-error', archive], env=privileged)
            require(media.snapshot(connect(target), private=private) == before,
                    f'Logical round trip {number} preserves all {len(before)} table fingerprints')
            restored.append(target)
            source = target
        return restored

    for initial in ('legacy', 'fresh'):
        name = database()
        source = connect(name)
        source('CREATE SCHEMA documents AUTHORIZATION craftos_documents_owner; '
               'REVOKE ALL ON SCHEMA documents FROM PUBLIC; GRANT USAGE ON SCHEMA documents TO craftos_host_runtime; '
               'ALTER DEFAULT PRIVILEGES FOR ROLE craftos_documents_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;')
        phase(name, initial)
        generic = media.generic_seed(source)
        if initial == 'legacy':
            for target in copies(name, private=False):
                phase(target, 'restored-legacy')
                media.verify_media_readiness(connect(target), require)
                media.generic_visible(connect(target), require, generic)
            # Check the upgraded predecessor through two further logical copies.
            name, source = target, connect(target)
        row = media.ids()
        source(media.private_seed_sql(row))
        source(media.receipt_sql(row))
        for target in copies(name, private=True):
            restored = connect(target)
            media.verify_media_readiness(restored, require)
            phase(target, 'restored')
            media.generic_visible(restored, require, generic)
            media.private_hidden(restored, require, row)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--pg-bin', type=Path, required=True)
    parser.add_argument('--pg-share', type=Path, required=True)
    parser.add_argument('--pg-lib', type=Path)
    args = parser.parse_args()
    pg = args.pg_bin.resolve()
    require(Path.cwd() == ROOT and shutil.which('dotnet'), 'Repository root and local .NET SDK')
    env = {k: os.environ[k] for k in ('PATH', 'HOME') if k in os.environ}
    env.update(LC_ALL='C', PGCONNECT_TIMEOUT='5')
    if args.pg_lib:
        env['LD_LIBRARY_PATH'] = str(args.pg_lib.resolve())
    for tool in ('pg_dump', 'pg_restore'):
        require(re.search(r'\b18\.7\b', run([pg/tool, '--version'], env=env).stdout), tool + ' 18.7')
    with tempfile.TemporaryDirectory(prefix='craftos-media-restore-') as directory:
        work = Path(directory)
        password, port = secrets.token_hex(32), free_port()
        write_private(work/'pw', password + '\n')
        run([pg/'initdb', '-U', 'postgres', '-D', work/'data', '-L', args.pg_share.resolve(), '--no-locale',
             '-E', 'UTF8', '--auth-local=reject', '--auth-host=scram-sha-256', '--pwfile='+str(work/'pw')], env=env)
        with postgres_cluster(pg, work/'data', port, work/'postgres.log', env, password):
            verify(pg, work, port, password, env)


if __name__ == '__main__':
    main()

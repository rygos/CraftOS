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

    def connect(name, *, endpoint=address):
        def sql(statement, role='postgres', *, allow_error=False):
            return run([pg/'psql', '-X', '-qAt', *endpoint, '-U', role, '-d', name,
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

    def layout(sql, slot):
        rows = sql("""
            SELECT attnum, attname, attisdropped FROM pg_attribute
            WHERE attrelid='documents.document_record'::regclass AND attnum>=19 ORDER BY attnum;
        """).stdout.splitlines()
        require(rows == [f'{n}|........pg.dropped.{n}........|t' for n in range(19, slot)]
                + [f'{slot}|mobile_reservation_id|f'], f'Exact marker slot {slot} and preceding dropped tail')
        require(sql('SET ROLE craftos_documents_owner; SELECT documents.mobile_media_private_ok()').stdout.strip() == 't',
                'Owner readiness before another migration')
        media.verify_media_readiness(sql, require)
        # The roles see the same false result for a trailing, no-longer-live
        # column. The server rolls back the entire synthetic change.
        require(sql("""
            BEGIN;
            SET LOCAL ROLE craftos_documents_owner;
            ALTER TABLE documents.document_record ADD COLUMN extra uuid;
            ALTER TABLE documents.document_record DROP COLUMN extra;
            SELECT documents.mobile_media_private_ok();
            SET LOCAL ROLE craftos_host_runtime;
            SELECT documents.mobile_media_private_ok();
            ROLLBACK;
        """).stdout.splitlines() == ['f', 'f'], 'Owner and runtime both reject an unexpected dropped tail')

    def physical_copy(name, slot, generic, row):
        # A real physical copy retains all holes. Use only this temporary
        # cluster, its generated credentials, and a second loopback port.
        copy = work / 'physical'
        before = media.snapshot(connect(name))
        run([pg/'pg_basebackup', *address, '-U', 'postgres', '-D', copy, '--checkpoint=fast',
             '--wal-method=stream'], env=privileged)
        run([pg/'pg_verifybackup', copy], env=pg_env)
        other = free_port()
        with postgres_cluster(pg, copy, other, work/'physical.log', pg_env, admin):
            sql = connect(name, endpoint=['-h', '127.0.0.1', '-p', str(other), '-w'])
            layout(sql, slot)
            require(media.snapshot(sql) == before, 'Verified physical copy preserves all nine table fingerprints')
            media.generic_visible(sql, require, generic)
            media.private_hidden(sql, require, row)

    def empty_copies(name, generic):
        for target in copies(name, private=True):
            restored = connect(target)
            layout(restored, 19)
            phase(target, 'restored-empty')
            media.generic_visible(restored, require, generic)

    for initial in ('legacy', 'fresh', 'empty'):
        name = database()
        source = connect(name)
        source('CREATE SCHEMA documents AUTHORIZATION craftos_documents_owner; '
               'REVOKE ALL ON SCHEMA documents FROM PUBLIC; GRANT USAGE ON SCHEMA documents TO craftos_host_runtime; '
               'ALTER DEFAULT PRIVILEGES FOR ROLE craftos_documents_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;')
        phase(name, 'legacy' if initial == 'empty' else initial)
        generic = media.generic_seed(source)
        if initial == 'legacy':
            predecessors = copies(name, private=False)
            for target in predecessors:
                phase(target, 'restored-legacy')
                media.verify_media_readiness(connect(target), require)
                media.generic_visible(connect(target), require, generic)
            # Check the upgraded predecessor through two further logical copies.
            name, source = predecessors[1], connect(predecessors[1])
            # With restored policies already in place, a re-added column
            # could otherwise recreate the old slot even after compaction.
            phase(predecessors[0], 'restored-reapply')
            layout(connect(predecessors[0]), 20)
            empty_copies(predecessors[0], generic)
        if initial == 'empty':
            phase(name, 'empty')  # 6 → 7 → 6 → 7
            layout(source, 20)
            phase(name, 'reapplied')
            before = media.snapshot(source)
            empty_copies(name, generic)
            phase(name, 'repeat')  # second empty 7 → 6 → 7 in the original database
            layout(source, 21)
            require(media.snapshot(source) == before, 'Second empty downgrade and upgrade preserve existing rows')
        row = media.ids()
        source(media.private_seed_sql(row))
        source(media.receipt_sql(row))
        if initial == 'empty':
            populated = media.snapshot(source)
            phase(name, 'nonempty')
            require(media.snapshot(source) == populated, 'Populated rollback denied before restore, all rows intact')
            physical_copy(name, 21, generic, row)
        for target in copies(name, private=True):
            restored = connect(target)
            layout(restored, 19)
            phase(target, 'restored')
            if initial == 'empty':
                phase(target, 'nonempty')
                require(media.snapshot(restored) == populated, 'Populated rollback denied after restore, all rows intact')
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
    for tool in ('pg_dump', 'pg_restore', 'pg_basebackup', 'pg_verifybackup'):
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

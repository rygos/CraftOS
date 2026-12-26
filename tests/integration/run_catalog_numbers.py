#!/usr/bin/env python3
"""Exercise the built Catalog writers in fresh, disposable loopback instances only."""
import argparse
from contextlib import contextmanager
import os
from pathlib import Path
import re
import secrets
import signal
import subprocess
import sys
import tempfile
import time

from catalog_number_restore_smoke import (prepare_directory_upgrade, verify_directory_prerequisites,
                                          verify_directory_restore, verify_directory_upgrade)
from catalog_number_series_smoke import verify_catalog_number_series
from host_smoke import ROOT, browser_process, free_ports, get, password, require, run

sys.path.insert(0, str(ROOT / 'tools'))
import bootstrap_host_db
import dev
import dev_accounts


def binary(root, project):
    name = 'CraftOS.Host' + ('.Migrator' if project == 'Migrator' else '') + '.dll'
    return root / 'src/Host' / project / 'bin/Release/net10.0' / name


def environment(**local):
    # A test fixture must never inherit existing host connections or identities.
    return {k: v for k, v in os.environ.items() if not k.startswith(('PG', 'CRAFTOS_', 'ASPNETCORE_', 'OTEL_'))
            or k in ('CRAFTOS_CLAMD_SOCKET', 'CRAFTOS_CLAMD_FIXTURE')} | local


class Instance:
    def __init__(self, state, port, admin):
        self.state, self.port, self.admin = state, port, admin
        self.lock_client = [*admin, 'psql', '-X', '-qAt', '-w', '-v', 'ON_ERROR_STOP=1',
                            '-U', 'postgres', '-d', 'craftos', '-f', '-']

    def sql(self, statement, role='postgres', *, allow_error=False):
        command, env = self.lock_client, environment()
        if role == 'craftos_host_runtime':
            command = ['psql', '-X', '-qAt', '-w', '-v', 'ON_ERROR_STOP=1', '-h', '127.0.0.1',
                       '-p', self.port, '-U', role, '-d', 'craftos', '-f', '-']
            env |= {'PGPASSWORD': password(self.state, 'host-runtime.conn'), 'PGCONNECT_TIMEOUT': '5', 'LC_ALL': 'C'}
        elif role != 'postgres':
            raise ValueError('Unknown test role')
        return run(command, input=statement, env=env, capture_output=True, check=not allow_error)

    def provision(self):
        run([*self.lock_client, '--single-transaction'], input=bootstrap_host_db.provision_sql(self.state, self.port),
            capture_output=True)

    def migrate(self, expected=0, root=ROOT):
        result = run(['dotnet', str(binary(root, 'Migrator'))], cwd=self.state, capture_output=True, check=False,
                     env=environment(CRAFTOS_DB_MIGRATION_FILE=str(self.state / 'host-migration.conn')))
        if result.returncode != expected:
            raise RuntimeError(f'Migrator exit {result.returncode}, expected {expected}')
        return result

    @contextmanager
    def host(self, accounts, root=ROOT):
        base = f'http://127.0.0.1:{free_ports(1)[0]}'
        env = environment(DOTNET_ENVIRONMENT='Development', ASPNETCORE_ENVIRONMENT='Development',
                          CRAFTOS_DB_RUNTIME_FILE=str(self.state / 'host-runtime.conn'),
                          CRAFTOS_DEV_ACCOUNTS=str(accounts / 'accounts.json'))
        with browser_process(['dotnet', str(binary(root, 'Web')), '--urls', base], cwd=self.state, env=env,
                             stdout=subprocess.DEVNULL, stderr=subprocess.STDOUT, interrupt=signal.SIGTERM) as server:
            deadline = time.monotonic() + 40
            while server.poll() is None and time.monotonic() < deadline:
                try:
                    ready = get(base + '/health/ready', timeout=6) == (200, b'Healthy')
                except OSError:
                    ready = False
                if ready:
                    yield base
                    return
                time.sleep(.1)
            raise RuntimeError('Temporary Catalog host did not become ready')

    def dump(self):
        return subprocess.run([*self.admin, 'pg_dump', '-Fc', '-d', 'craftos'], capture_output=True,
                              check=True, timeout=120).stdout

    def restore(self, archive):
        # This second fresh instance already has the required cluster roles. Keep its bootstrap DB intact.
        run([*self.admin, 'psql', '-X', '-w', '-v', 'ON_ERROR_STOP=1', '-d', 'postgres',
             '-c', 'ALTER DATABASE craftos RENAME TO empty_fixture',
             '-c', 'CREATE DATABASE craftos TEMPLATE template0'], capture_output=True)
        subprocess.run([*self.admin, 'pg_restore', '--exit-on-error', '--single-transaction', '-d', 'craftos'],
                       input=archive, capture_output=True, check=True, timeout=120)
        self.provision()


@contextmanager
def database(engine, state):
    state.mkdir(mode=0o700)
    secret = state / 'postgres-password'
    secret.write_text(secrets.token_hex(32) + '\n')
    secret.chmod(0o644)  # Only this file is mounted read-only inside the private development fixture.
    image, = re.findall(r'^\s*image: (docker.io/library/postgres@sha256:[0-9a-f]{64})$', dev.COMPOSE.read_text(), re.M)
    container = run([*engine, 'run', '--detach', '--rm', '--pull=never', '--security-opt=no-new-privileges:true',
                     '--publish', '127.0.0.1::5432', '--volume', f'{secret}:/run/craftos-postgres-password:ro,Z',
                     '-e', 'POSTGRES_DB=craftos', '-e', 'POSTGRES_PASSWORD_FILE=/run/craftos-postgres-password',
                     '-e', 'POSTGRES_INITDB_ARGS=--auth-host=scram-sha-256 --auth-local=peer', image],
                    capture_output=True).stdout.strip()
    if not re.fullmatch('[a-f0-9]{64}', container):
        raise RuntimeError('Invalid ephemeral database identity')
    try:
        binding = run([*engine, 'port', container, '5432/tcp'], capture_output=True).stdout.strip()
        match = re.fullmatch(r'127\.0\.0\.1:(\d{1,5})', binding)
        if not match:
            raise RuntimeError('Expected an isolated loopback port')
        db = Instance(state, match[1], [*engine, 'exec', '-i', '--user', 'postgres', container])
        deadline = time.monotonic() + 45
        while run([*db.admin, 'pg_isready', '-q', '-h', '127.0.0.1'], check=False, capture_output=True).returncode:
            if time.monotonic() >= deadline:
                raise RuntimeError('Temporary PostgreSQL did not start')
            time.sleep(.2)
        db.provision()
        yield db
    finally:
        run([*engine, 'stop', container], capture_output=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--engine', choices=('podman', 'docker'), default='podman')
    parser.add_argument('--previous', type=Path, help='Trusted Release build of the pre-migration checkout for upgrade tests')
    args = parser.parse_args()
    if args.engine == 'docker':
        # A saved remote context must never redirect this disposable test, including
        # the initial engine-version check. Only use the machine's local Unix socket.
        socket = Path('/var/run/docker.sock')
        endpoint = 'unix://' + str(socket)
        if (os.environ.get('DOCKER_HOST') not in (None, '', endpoint) or
                os.environ.get('DOCKER_CONTEXT') not in (None, '', 'default') or not socket.is_socket()):
            raise RuntimeError('Use the local Docker Unix socket without a host or context override')
        dev.require_supported_docker('docker', environment(DOCKER_HOST=endpoint, DOCKER_CONTEXT=''), 'up')
        engine = ['docker', '--host', endpoint]
    else:
        if bootstrap_host_db.podman('info', '--format', '{{.Host.Security.Rootless}}') != 'true':
            raise RuntimeError('Use the local rootless Podman account')
        engine = ['podman', '--remote=false']
    with tempfile.TemporaryDirectory(prefix='craftos-catalog-') as name:
        work = Path(name).resolve()
        accounts = work / 'accounts'
        dev_accounts.issue(accounts)
        if args.previous:
            old_root = args.previous.resolve()
            with database(engine, work / 'source') as source:
                source.migrate(root=old_root)
                with source.host(accounts, old_root) as base:
                    old = prepare_directory_upgrade(base, accounts)
                verify_directory_prerequisites(source.sql, source.migrate, require, old)
                require('DirectoryNumberLedger' in source.migrate().stdout, 'Applied the directory migration')
                require('schema current' in source.migrate().stdout, 'Repeated upgrade leaves the schema unchanged')
                with source.host(accounts) as base:
                    saved = verify_directory_upgrade(base, accounts, source.sql, require, old)
                archive = source.dump()
        with database(engine, work / 'target') as target:
            if args.previous:
                target.restore(archive)
                require('schema current' in target.migrate().stdout, 'Restored schema is current')
            else:
                target.migrate()
            with target.host(accounts) as base:
                if args.previous:
                    verify_directory_restore(base, accounts, target.sql, require, saved)
                verify_catalog_number_series(base, accounts, target.sql, require, target.lock_client, environment())


if __name__ == '__main__':
    main()

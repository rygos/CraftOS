"""Run against a disposable local Development host and loopback-only PostgreSQL test container."""
import argparse
import json
import os
from pathlib import Path
import re
from subprocess import run
from uuid import UUID

from host_smoke import get, password, require
from order_number_guard_smoke import verify_order_contention, verify_order_guards
from order_number_history import order_history, verify_order_upgrade, verify_upgraded_order_restore
from order_number_modes_smoke import verify_order_modes, verify_order_restore
from portal_fixture import portal_accounts
from project_number_request_smoke import verify_project_requests, verify_project_restore
from quotes_smoke import verify_quotes
from tenancy_smoke import client


def private(directory):
    if (directory.is_symlink() or not directory.is_dir() or directory.stat().st_uid != os.getuid()
            or directory.stat().st_mode & 0o077):
        raise ValueError('Expected a private, user-owned development directory')
    return directory


def connection(args):
    if not __debug__ or not 1024 <= args.http_port <= 65535:
        raise ValueError('Assertions and an unprivileged local HTTP port are required')
    if not re.fullmatch(r'(?:craftos-p03|projects369)-[a-z0-9-]+', args.container):
        raise ValueError('Require a dedicated, disposable test container')
    if any(os.getenv(name) for name in ('DOCKER_HOST', 'DOCKER_CONTEXT', 'CONTAINER_HOST')):
        raise ValueError('Only local test engines are supported')
    service = [args.engine]
    if args.engine == 'docker':
        service += ['--host', 'unix:///var/run/docker.sock']
    binding = run(service + ['port', args.container, '5432/tcp'], timeout=15, text=True, check=True,
                  capture_output=True).stdout.strip()
    if not re.fullmatch(r'127\.0\.0\.1:[0-9]{4,5}', binding):
        raise ValueError('PostgreSQL must bind only to loopback')
    port = binding.split(':')[1]
    runtime = 'craftos_host_runtime'
    role_file = private(args.state) / 'host-runtime.conn'
    prefix = f'Host=127.0.0.1;Port={port};Database=craftos;Username={runtime};Password='
    if role_file.is_symlink() or role_file.stat().st_mode & 0o077 or not role_file.read_text().startswith(prefix):
        raise ValueError('The private local runtime file must match this database and port')
    accounts = private(args.state / 'accounts')
    base = f'http://127.0.0.1:{args.http_port}'
    require(get(base + '/health/ready', timeout=30)[0] == 200, 'Disposable host is ready')
    admin = service + ['exec', '--user', 'postgres', '-i', args.container, 'psql']
    params = ['-X', '-q', '-w', '-At', '-v', 'ON_ERROR_STOP=1', '-d', 'craftos', '-f', '-']
    lock_client = admin + ['-U', 'postgres'] + params

    def sql(statement, role='postgres', *, allow_error=False):
        if role == 'postgres':
            command, env = lock_client, os.environ.copy()
        elif role == runtime:
            command = ['psql', '-h', '127.0.0.1', '-p', port, '-U', runtime] + params
            env = {key: os.environ[key] for key in ('PATH', 'LD_LIBRARY_PATH') if key in os.environ}
            env |= {'PGPASSWORD': password(args.state, role_file.name), 'PGCONNECT_TIMEOUT': '5', 'LC_ALL': 'C'}
        else:
            raise ValueError('Unexpected test role')
        return run(command, env=env, input=statement, text=True, capture_output=True, timeout=120,
                   check=not allow_error)

    require(sql('SELECT current_user;', role=runtime).stdout.strip() == runtime, 'Runtime client is ready')
    return base, accounts, sql, lock_client


def project_history(call, sql, tenant):
    tenant = str(UUID(tenant))
    customers = sql(f"SELECT DISTINCT customer_id FROM projects.project WHERE tenant_id='{tenant}'").stdout.splitlines()
    paths = ['/' + tenant + '/projects/customers/' + str(UUID(customer)) + '/projects' for customer in customers]
    return {path: call('a', path)['items'] for path in paths}


def capture(base, accounts, call, sql):
    verify_quotes(base, accounts, sql, require, portal_accounts(base, accounts))
    pairs = sql('SELECT DISTINCT tenant_id, company_id FROM projects.order_letter').stdout.strip()
    tenant, company = (str(UUID(key)) for key in pairs.split('|'))
    root = '/' + tenant
    settings = root + '/projects/companies/' + company + '/order-series'
    if not call('a', settings)['licensed']:
        call('a', root + '/organization/companies/' + company + '/configuration/modules/M36', method='PUT',
             body={'revision': call('a', root)['revision'], 'enabled': True})
    before = order_history(base, accounts, call, sql, tenant, company)
    series = call('a', settings)
    projects = project_history(call, sql, tenant)
    require('mode' not in series and series['revision'] == 2 and series['next'] == 102 and bool(projects),
            'The historical application has saved projects, accepted offers and two confirmations before upgrade')
    return dict(tenant=tenant, company=company, before=before, series=series, projects=projects)


def run_phase(args):
    checkpoint = private(args.checkpoint)
    path = checkpoint / 'before.json'
    snapshot = checkpoint / 'after.json'
    if (args.phase == 'before' and path.exists()) or (args.phase in ('fresh', 'upgrade') and snapshot.exists()):
        raise ValueError('Use an empty private checkpoint directory for each independent test database')
    base, accounts, sql, lock_client = connection(args)
    call = client(base, accounts)

    def write(target, value):
        with target.open('x') as stream:
            json.dump(value, stream)

    if args.phase == 'before':
        write(path, capture(base, accounts, call, sql))
        return
    # Only the disposable test administrator reads control data. The application needs no new privilege.
    instance = sql('SELECT system_identifier FROM pg_control_system();').stdout.strip()
    if not instance.isdecimal():
        raise ValueError('PostgreSQL cluster identity is unavailable')
    if args.phase == 'restore':
        data = json.loads(snapshot.read_text())
        require(data['sourceCluster'].isdecimal() and data['sourceCluster'] != instance,
                'A restored database must run on a different PostgreSQL cluster')
        if 'history' in data:
            verify_upgraded_order_restore(base, accounts, call, sql, require, data['history'])
            require(project_history(call, sql, data['history']['tenant']) == data['projects'],
                    'Historical project IDs, customer assignments, names and numbers match after restore')
        verify_order_restore(call, data['orders'], require)
        verify_order_guards(sql, require, data['orders'])
        verify_project_restore(call, sql, require, data['requests'])
        return

    result = {'sourceCluster': instance}
    if args.phase == 'upgrade':
        before = json.loads(path.read_text())
        result['projects'] = before['projects']
        require(project_history(call, sql, before['tenant']) == result['projects'],
                'Existing projects remain unchanged when request identities are introduced')
        result['history'] = verify_order_upgrade(base, accounts, call, sql, require, before)
    recipient = portal_accounts(base, accounts)[0]
    result['orders'] = verify_order_modes(base, accounts, sql, require, recipient)
    verify_order_guards(sql, require, result['orders'])
    verify_order_contention(base, accounts, sql, require, recipient, lock_client, os.environ.copy())
    result['requests'] = verify_project_requests(base, accounts, sql, require, recipient, lock_client, os.environ.copy())
    write(snapshot, result)


if __name__ == '__main__':
    os.umask(0o077)
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('phase', choices=('before', 'fresh', 'upgrade', 'restore'))
    parser.add_argument('--disposable-synthetic-only', action='store_true', required=True)
    parser.add_argument('--engine', choices=('docker', 'podman'), default='podman')
    parser.add_argument('--container', required=True)
    parser.add_argument('--http-port', required=True, type=int)
    parser.add_argument('--state', required=True, type=Path)
    parser.add_argument('--checkpoint', required=True, type=Path)
    run_phase(parser.parse_args())

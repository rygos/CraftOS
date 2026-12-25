"""Restore only into a new loopback-only Podman project. Never replace a live database."""
import contextlib
import json
import os
from pathlib import Path
import re
import selectors
import shutil
import signal
import socket
import subprocess
import sys
import tempfile
import time
from urllib.error import HTTPError
from urllib.request import build_opener, ProxyHandler

from .source import Objects, PODMAN, SCHEMAS, command, database, fingerprints, project, sql, tables, verify_library, restore_profile
from .tenant import tenant_data
from .vault import RecoveryError, check, encode, private_directory, read_file, scope, write_file

ROOT = Path(__file__).resolve().parents[2]


def service_ports():
    names = ('CRAFTOS_POSTGRES_PORT', 'CRAFTOS_VALKEY_PORT', 'CRAFTOS_S3_PORT')
    with contextlib.ExitStack() as stack:
        values = {}
        for name in names:
            sock = stack.enter_context(socket.socket())
            sock.bind(('127.0.0.1', 0))
            values[name] = str(sock.getsockname()[1])
        return values


def run_host(root, app):
    environment = {name: os.environ[name] for name in ('PATH', 'HOME', 'DOTNET_ROOT', 'DOTNET_CLI_HOME') if name in os.environ}
    environment.update({'CRAFTOS_DB_RUNTIME_FILE': str(root / '.craftos-dev/host-runtime.conn'),
                        'ASPNETCORE_ENVIRONMENT': 'Production', 'DOTNET_ENVIRONMENT': 'Production'})
    args = ['dotnet', str(app / 'CraftOS.Host.dll'), '--urls', 'http://127.0.0.1:0']
    with subprocess.Popen(args, cwd=root, env=environment, stdout=subprocess.PIPE,
                          stderr=subprocess.DEVNULL, bufsize=0) as host:
        try:
            until = time.monotonic() + 30
            message = b''
            with selectors.DefaultSelector() as selector:
                selector.register(host.stdout, selectors.EVENT_READ)
                while True:
                    check(selector.select(max(0, until - time.monotonic())), 'Zeitüberschreitung beim Hoststart.')
                    chunk = os.read(host.stdout.fileno(), 8192)
                    check(chunk and len(message) < 65536, 'Host hat keinen lokalen Start gemeldet.')
                    message += chunk
                    match = re.search(rb'Now listening on: http://127\.0\.0\.1:(\d+)"', message)
                    if match:
                        break
            url = 'http://127.0.0.1:' + match[1].decode()
            opener = build_opener(ProxyHandler({}))
            with opener.open(url + '/health/ready', timeout=10) as response:
                check(response.status == 200 and response.read() == b'Healthy', 'Host ist nicht bereit.')
            with opener.open(url + '/api/v1/system/info', timeout=5) as response:
                check(response.status == 200 and json.load(response) == {'product': 'CraftOS', 'apiVersion': 'v1'},
                      'System-API ist nicht verfügbar.')
        except HTTPError as error:
            raise RecoveryError(f'Hostprüfung fehlgeschlagen (HTTP {error.code}).') from None
        finally:
            if host.poll() is None:
                host.send_signal(signal.SIGTERM)
                try:
                    host.wait(timeout=10)
                except subprocess.TimeoutExpired:
                    host.kill()
                    host.wait()


def check_tenants(db, tenants):
    observed = sql(db, 'SELECT id FROM tenancy.tenant ORDER BY id;').splitlines()
    check(observed == tenants and tenants, 'Mandantenbestand stimmt nicht.')
    statements = ['BEGIN; SET LOCAL ROLE craftos_host_runtime;', 'SELECT count(*) FROM tenancy.tenant;']
    for tenant in observed:
        statements += [f"SET LOCAL craftos.tenant_id='{tenant}';", 'SELECT id FROM tenancy.tenant ORDER BY id;']
    result = sql(db, '\n'.join([*statements, 'ROLLBACK;'])).splitlines()
    check(result == ['0', *tenants], 'Mandantentrennung der Laufzeitrolle fehlgeschlagen.')


def restore_contents(root, app, manifest, files, profile):
    db = database(root)
    # Bootstrap created roles and empty schemas. RESTRICT refuses to touch a non-empty schema.
    sql(db, 'BEGIN; DROP SCHEMA ' + ', '.join(SCHEMAS) + ' RESTRICT; COMMIT;')
    command([*db, 'pg_restore', '-w', '-U', 'postgres', '-d', 'craftos', '--single-transaction', '--exit-on-error'],
            data=files['database.dump'])
    check(fingerprints(db, tables(db, profile=profile)) == manifest['rows'], 'Abweichung bei Datenbankzeilen oder Prüfsummen.')
    check_tenants(db, manifest['tenants'])
    verify_library(db, files)
    store = Objects(root)
    check(not store.list(), 'Neuer Objektspeicher ist nicht leer.')
    objects = {name.removeprefix('objects/'): value for name, value in files.items() if name.startswith('objects/')}
    for name, value in objects.items():
        store.put(name, value)
    check(set(store.list()) == set(objects) and all(store.get(name) == value for name, value in objects.items()),
          'Wiederhergestellte Objekte stimmen nicht überein.')
    state = root / '.craftos-dev'
    for prefix, destination in (('keys/', 'identity-keys'), ('config/extra/', 'recovery-config')):
        directory = state / destination
        directory.mkdir(mode=0o700)
        for key, data in files.items():
            if key.startswith(prefix):
                name = key.removeprefix(prefix)
                check('/' not in name, 'Unzulässige Konfigurationsdatei.')
                write_file(directory / name, data)
                check(read_file(directory / name, private=True) == data, 'Konfiguration unvollständig.')
    write_file(root / 'recovery-policy.json', files['config/policy.json'])
    check(read_file(app / 'appsettings.json') == files['config/appsettings.json'], 'Anwendungseinstellungen weichen ab.')
    check(restore_profile(manifest, app) == profile, 'Anwendungsprofil hat sich während der Wiederherstellung geändert.')
    run_host(root, app)
    return len(objects)


def isolated(root, app, manifest, files, temporary, transfer=None):
    profile = restore_profile(manifest, app)
    check(root.absolute() == root.resolve() and not root.exists() and not root.is_symlink(), 'Das Wiederherstellungsziel muss neu sein.')
    root.mkdir(mode=0o700)
    private_directory(root)
    label = project(root)
    for resource in (['ps', '-aq'], ['volume', 'ls', '-q'], ['network', 'ls', '-q']):
        check(not command([*PODMAN, *resource, '--filter', 'label=com.docker.compose.project=' + label]).strip(),
              'Zielprojekt ist bereits belegt.')
    check(not command([*PODMAN, 'volume', 'ls', '-q', '--filter', 'name=^' + label + '_']).strip()
          and not command([*PODMAN, 'network', 'ls', '-q', '--filter', 'name=^' + label + '_']).strip(),
          'Ressourcen eines früheren Zielprojekts gefunden.')
    for item in ('tools/dev.py', 'tools/bootstrap_host_db.py', 'infrastructure/docker/compose.dev.yaml',
                 'infrastructure/docker/host-roles.sql'):
        target = root / item
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(ROOT / item, target)
    ports = service_ports()
    write_file(root / 'ports.json', encode(ports))
    environment = {name: value for name, value in os.environ.items() if not name.startswith(('CRAFTOS_', 'COMPOSE_'))}
    environment.update(ports)
    cli = [sys.executable, '-B', str(root / 'tools/dev.py')]
    try:
        command([*cli, 'up'], env=environment, timeout=130)
        command([sys.executable, '-B', str(root / 'tools/bootstrap_host_db.py')], env=environment)
        count = restore_contents(root, app, manifest, files, profile)
        if transfer:
            return tenant_data(database(root), manifest, files, transfer)
        return count
    finally:
        command([*cli, 'down'], env=environment)
        if temporary:
            names = command([*PODMAN, 'volume', 'ls', '-q', '--filter',
                             'label=com.docker.compose.project=' + label]).decode().splitlines()
            check(set(names) <= {label + '_pgdata', label + '_s3data'}, 'Unbekannte Volumes im Übungsprojekt.')
            if names:
                command([*PODMAN, 'volume', 'rm', *names])


def rehearse(vault, name, app, destination=None):
    incident = time.time()
    start = time.monotonic()
    vault.begin_drill(name)
    manifest, files, fingerprint = vault.load(name)
    # Before even creating a temporary drill destination, authenticate
    # the exact application/profile/inventory combination. isolated() also
    # checks immediately before creating its actual target.
    restore_profile(manifest, app)
    saved_scope = scope(json.loads(files['config/policy.json']))
    check(saved_scope == scope(vault.settings), 'Angeforderter Sicherungsumfang stimmt nicht.')
    loss = incident - manifest['snapshot']
    check(loss >= 0, 'Sicherung liegt in der Zukunft.')
    if destination:
        count = isolated(destination, app, manifest, files, False)
    else:
        with tempfile.TemporaryDirectory(prefix='craftos-drill-') as scratch:
            count = isolated(Path(scratch) / 'recovered', app, manifest, files, True)
    elapsed = time.monotonic() - start
    check(loss <= vault.settings['rpoSeconds'] and elapsed <= vault.settings['rtoSeconds'],
          'RPO oder RTO überschritten. Keine Freigabe.')
    result = {'set': name, 'sha256': fingerprint, 'scope': saved_scope, 'snapshot': manifest['snapshot'], 'verifiedAt': time.time(),
              'dataAgeSeconds': round(loss, 3), 'recoverySeconds': round(elapsed, 3), 'tenants': len(manifest['tenants']),
              'tables': len(manifest['rows']), 'objects': count, 'result': 'verified'}
    vault.seal(name + '.ok', encode(result), replace=True)
    if destination:
        write_file(destination / 'verified.json', encode(result))
    return result

#!/usr/bin/env python3
"""Start the local CraftOS development services, with Podman as the default."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import secrets
import shutil
import stat
import subprocess
import sys
import time

ROOT = Path(__file__).resolve().parents[1]
COMPOSE = ROOT / 'infrastructure/docker/compose.dev.yaml'
STATE = ROOT / '.craftos-dev'
SERVICES = ('postgres', 'valkey', 's3')
SECRET_FILES = ('postgres-password', 'valkey-users.acl', 's3.json')
PORT_VARIABLES = ('CRAFTOS_POSTGRES_PORT', 'CRAFTOS_VALKEY_PORT', 'CRAFTOS_S3_PORT')


def init_state():
    try:
        STATE.mkdir(mode=0o700)
    except FileExistsError:
        directory = STATE.lstat()
        if (not stat.S_ISDIR(directory.st_mode) or directory.st_uid != os.getuid()
                or stat.S_IMODE(directory.st_mode) != 0o700):
            raise ValueError(f'{STATE.name} muss ein eigenes Verzeichnis mit Modus 0700 sein.')
        for name in SECRET_FILES:
            path = STATE / name
            if not path.exists():
                raise ValueError(f'{STATE.name} ist unvollständig; Zugangsdaten nicht automatisch ersetzen.')
            metadata = path.lstat()
            if (not stat.S_ISREG(metadata.st_mode) or metadata.st_uid != os.getuid()
                    or stat.S_IMODE(metadata.st_mode) != 0o644 or metadata.st_size == 0):
                raise ValueError(f'Ungültige lokale Secret-Datei: {name}')
        return

    pg, cache, s3 = (secrets.token_hex(32) for _ in range(3))
    data = {
        'postgres-password': pg + '\n',
        'valkey-users.acl': f'user default off\nuser craftos on >{cache} ~* &* +@all -@admin -@dangerous\n',
        's3.json': json.dumps({'identities': [{
            'name': 'craftos-dev',
            'credentials': [{'accessKey': 'craftos-dev', 'secretKey': s3}],
            'actions': ['Read:craftos-dev', 'Write:craftos-dev', 'List:craftos-dev'],
        }]}, indent=2) + '\n',
    }
    # The host directory is private. Inside individually mounted files, the
    # unprivileged service processes need read access regardless of their UID.
    for name in SECRET_FILES:
        with (STATE / name).open('x', encoding='utf-8') as file:
            file.write(data[name])
            os.fchmod(file.fileno(), 0o644)


def run(command, env, *, capture=False, timeout=None):
    return subprocess.run(command, cwd=ROOT, env=env, check=True, text=True,
                          stdout=subprocess.PIPE if capture else None,
                          timeout=timeout).stdout


def wait_for_health(engine, project, env):
    deadline = time.monotonic() + 90
    while True:
        pending = set(SERVICES)
        for name in SERVICES:
            container = run([engine, 'ps', '--all', '--quiet',
                             '--filter', f'label=com.docker.compose.project={project}',
                             '--filter', f'label=com.docker.compose.service={name}'],
                            env, capture=True, timeout=10).strip()
            if re.fullmatch(r'[0-9a-f]{12,64}', container):
                status = run([engine, 'inspect', '--format', '{{.State.Status}} {{.State.Health.Status}}', container],
                             env, capture=True, timeout=10).strip()
                if status == 'running healthy':
                    pending.remove(name)
                elif status.partition(' ')[0] in ('exited', 'dead', 'removing'):
                    raise ValueError(f'{name} ist nicht mehr aktiv. Details: dev.py logs.')
        if not pending:
            print('Bereit: PostgreSQL, Valkey und S3.')
            return
        if time.monotonic() >= deadline:
            raise ValueError('Healthcheck fehlgeschlagen: ' + ', '.join(sorted(pending))
                             + '. Container und Logs bleiben zur Diagnose erhalten.')
        time.sleep(1)


def verify_down(engine, project, env):
    containers = run([engine, 'ps', '--all', '--quiet', '--filter',
                      f'label=com.docker.compose.project={project}'], env, capture=True, timeout=10).strip()
    # Compose's default network name is stable even if a provider omits labels.
    network_name = f'{project}_default'
    networks = run([engine, 'network', 'ls', '--filter', f'name={network_name}',
                    '--format', '{{.Name}}'], env, capture=True, timeout=10).splitlines()
    if containers or network_name in networks:
        raise ValueError(f'{project} wurde nicht vollständig entfernt. Container und Netzwerk prüfen; '
                         'Datenvolumes bleiben unangetastet.')


def require_supported_docker(engine, env, action):
    if not run([engine, '--version'], env, capture=True, timeout=10).startswith('Docker version '):
        raise ValueError('Kein nativer Docker-Client erkannt. Für Podman --engine weglassen.')
    if action == 'up':
        version = run([engine, 'version', '--format', '{{.Server.Version}}'],
                      env, capture=True, timeout=10).strip()
        match = re.fullmatch(r'(\d{1,4})\.(\d{1,4})\.(\d{1,4})(?:\+[a-zA-Z0-9.-]+)?', version)
        if not match or tuple(map(int, match.groups())) < (28, 0, 0):
            raise ValueError('Für sichere Loopback-Portfreigaben ist eine stabile Docker Engine ab 28.0.0 erforderlich.')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--engine', choices=('podman', 'docker'), default='podman')
    checkout_id = hashlib.sha256(os.fsencode(ROOT)).hexdigest()[:16]
    project = f'craftos-dev-{checkout_id}'
    parser.add_argument('action', choices=('init', 'up', 'ps', 'logs', 'down'))
    args = parser.parse_args()

    try:
        if args.action == 'init':
            init_state()
            print('Lokale Entwicklungszugänge sind eingerichtet.')
            return 0
        env = os.environ.copy()
        for key in PORT_VARIABLES:
            value = env.get(key, '')
            if value and (not re.fullmatch(r'[0-9]{1,5}', value) or not 1024 <= int(value) <= 65535):
                raise ValueError(f'{key}: Nur ganze Portnummern von 1024 bis 65535 sind zulässig.')
        engine = shutil.which(args.engine)
        if not engine:
            raise ValueError(f'{args.engine} wurde nicht gefunden.')
        if args.engine == 'podman':
            provider = shutil.which('podman-compose')
            if not provider:
                raise ValueError('podman-compose fehlt; es ist kein Docker erforderlich.')
            env['PODMAN_COMPOSE_PROVIDER'] = provider
        else:
            require_supported_docker(engine, env, args.action)
        compose = [engine, 'compose', '--env-file', os.devnull, '-f', str(COMPOSE), '-p', project]
        if args.action == 'up':
            init_state()
            run([*compose, 'up', '-d'], env)
            wait_for_health(engine, project, env)
        else:
            run([*compose, args.action], env)
            if args.action == 'down':
                verify_down(engine, project, env)
    except (OSError, ValueError, subprocess.SubprocessError) as error:
        print(f'CraftOS-Entwicklungsumgebung: {error}', file=sys.stderr)
        return 1
    return 0


if __name__ == '__main__':
    sys.exit(main())

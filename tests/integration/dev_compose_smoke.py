#!/usr/bin/env python3
"""Integration check for an isolated, disposable CraftOS Compose project."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import socket
import subprocess
import sys
import tempfile
from xml.etree import ElementTree

ROOT = Path(__file__).resolve().parents[2]
FIXTURE = 'craftos-p00-06-synthetic'


def execute(args, *, env=None, data=None, check=True):
    return subprocess.run(args, env=env, input=data, text=True, capture_output=True,
                          check=check, timeout=120)


def pg(port, statement, password, *, succeeds=True):
    # Resolve the client before switching to the minimal environment below.
    psql = shutil.which('psql')
    if psql is None:
        raise FileNotFoundError('psql fehlt im PATH. Bitte den PostgreSQL-Client installieren oder PATH ergänzen.')
    result = execute([str(Path(psql).absolute()), '-X', '-w', '-h', '127.0.0.1', '-p', str(port),
                      '-U', 'postgres', '-d', 'craftos', '-v', 'ON_ERROR_STOP=1', '-Atc', statement],
                     env={'PGPASSWORD': password, 'PGCONNECT_TIMEOUT': '5', 'LC_ALL': 'C'}, check=False)
    if succeeds:
        result.check_returncode()
    else:
        require(result.returncode != 0 and 'password authentication failed' in result.stderr,
                'PostgreSQL antwortet bei falschem Passwort mit einem Authentifizierungsfehler')
    return result.stdout.strip()


def cache(port, *commands):
    with socket.create_connection(('127.0.0.1', port), timeout=5) as conn, conn.makefile('rb') as reply:
        results = []
        for command in commands:
            parts = [arg.encode('ascii') for arg in command]
            conn.sendall(f'*{len(parts)}\r\n'.encode() + b''.join(
                f'${len(part)}\r\n'.encode() + part + b'\r\n' for part in parts))
            value = reply.readline()
            if value.startswith(b'$') and value != b'$-1\r\n':
                value = reply.read(int(value[1:]) + 2)
            results.append(value.rstrip(b'\r\n'))
    return results


def s3(port, method, access=None, *, write=False):
    command = ['curl', '-q', '--noproxy', '*', '--silent', '--show-error', '--max-time', '10',
               '-w', '\n%{http_code}', '-X', method]
    if write:
        command.extend(['--header', 'Expect:', '--data-binary', FIXTURE])
    command.append(f'http://127.0.0.1:{port}/craftos-dev/{FIXTURE}.txt')
    config = None
    if access:
        command.extend(['--aws-sigv4', 'aws:amz:us-east-1:s3', '--config', '-'])
        config = f'user = "{access["accessKey"]}:{access["secretKey"]}"\n'
    body, _, code = execute(command, data=config).stdout.rpartition('\n')
    if int(code) >= 400:
        try:
            print(f'S3 {method}: HTTP {code}, {ElementTree.fromstring(body).findtext("Code")}', flush=True)
        except ElementTree.ParseError:
            print(f'S3 {method}: HTTP {code}', flush=True)
    return int(code), body


def require(condition, label):
    if not condition:
        raise RuntimeError(label)
    print(f'ok - {label}', flush=True)


def port_reservations():
    sockets = []
    try:
        for _ in range(3):
            handle = socket.socket()
            sockets.append(handle)
            handle.bind(('127.0.0.1', 0))
        return [handle.getsockname()[1] for handle in sockets]
    finally:
        for handle in sockets:
            handle.close()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--engine', choices=('podman', 'docker'), default='podman')
    engine = parser.parse_args().engine
    for program in (engine, 'psql', 'curl'):
        if not shutil.which(program):
            parser.error(f'Benötigtes Programm fehlt: {program}')
    with tempfile.TemporaryDirectory(prefix='craftos-compose-smoke-') as directory:
        checkout = Path(directory)
        for name in ('tools/dev.py', 'infrastructure/docker/compose.dev.yaml'):
            target = checkout / name
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(ROOT / name, target)
        project = 'craftos-dev-' + hashlib.sha256(os.fsencode(checkout.resolve())).hexdigest()[:16]
        db_port, cache_port, s3_port = port_reservations()
        env = os.environ | dict(zip(('CRAFTOS_POSTGRES_PORT', 'CRAFTOS_VALKEY_PORT', 'CRAFTOS_S3_PORT'),
                                    map(str, (db_port, cache_port, s3_port))))
        cli = [sys.executable, str(checkout / 'tools/dev.py'), '--engine', engine]

        def dev(action):
            return subprocess.run([*cli, action], env=env, check=True, timeout=150)

        try:
            dev('up')
            state = checkout / '.craftos-dev'
            db_key = (state / 'postgres-password').read_text().strip()
            cache_key = (state / 'valkey-users.acl').read_text().split('>')[1].split()[0]
            s3_key = json.loads((state / 's3.json').read_text())['identities'][0]['credentials'][0]
            for service, internal, external in (('postgres', 5432, db_port), ('valkey', 6379, cache_port), ('s3', 8333, s3_port)):
                ids = execute([engine, 'ps', '-q', '--filter', f'label=com.docker.compose.project={project}',
                               '--filter', f'label=com.docker.compose.service={service}']).stdout.splitlines()
                require(len(ids) == 1 and execute([engine, 'port', ids[0]]).stdout.splitlines() ==
                        [f'{internal}/tcp -> 127.0.0.1:{external}'], f'{service}: nur ein veröffentlichter Loopback-Port')
            # Never target a listener until the uniquely named project is healthy.
            require(pg(db_port, 'SHOW server_version_num', db_key) == '180007', 'PostgreSQL 18.7 antwortet per TCP')
            pg(db_port, 'SELECT 1', 'invalid-dev-password', succeeds=False)
            pg(db_port, f"CREATE TABLE smoke (marker text); INSERT INTO smoke VALUES ('{FIXTURE}');", db_key)
            require(True, 'PostgreSQL lehnt falsches Passwort ab und speichert Testzeile')
            require(cache(cache_port, ('PING',))[0].startswith(b'-NOAUTH'), 'Valkey verweigert anonymen Zugriff')
            authenticated, denied, stored, loaded = cache(
                cache_port, ('AUTH', 'craftos', cache_key), ('INFO', 'server'),
                ('SET', 'smoke', FIXTURE), ('GET', 'smoke'))
            require(authenticated == stored == b'+OK' and denied.startswith(b'-NOPERM ')
                    and loaded == FIXTURE.encode(),
                    'Valkey ACL erlaubt SET/GET, nicht INFO')
            require(s3(s3_port, 'PUT', s3_key, write=True)[0] == 200 and
                    s3(s3_port, 'GET', s3_key) == (200, FIXTURE), 'S3-PUT und GET per SigV4')
            require(s3(s3_port, 'GET')[0] == 403 and
                    s3(s3_port, 'GET', s3_key | {'secretKey': 'invalid-dev-key'})[0] == 403,
                    'S3 verweigert anonyme und falsch signierte Objektzugriffe')
            dev('down')
            require(not execute([engine, 'ps', '-aq', '--filter',
                                  f'label=com.docker.compose.project={project}']).stdout.strip(),
                    'Down entfernt die Testcontainer')
            dev('up')
            require(pg(db_port, 'SELECT marker FROM smoke', db_key) == FIXTURE,
                    'PostgreSQL behält Daten über Down/Up')
            require(s3(s3_port, 'GET', s3_key) == (200, FIXTURE), 'S3 behält Objekte über Down/Up')
            require(cache(cache_port, ('AUTH', 'craftos', cache_key), ('GET', 'smoke')) == [b'+OK', b'$-1'],
                    'Valkey bleibt nach Neuerstellung ein flüchtiger Cache')
        finally:
            test_error = sys.exc_info()[1]
            try:
                dev('down')  # independently verifies removal of containers and the default network
                volumes = execute([engine, 'volume', 'ls', '-q', '--filter',
                                   f'label=com.docker.compose.project={project}']).stdout.splitlines()
                allowed = {f'{project}_pgdata', f'{project}_s3data'}
                if not set(volumes) <= allowed:
                    raise RuntimeError('Unerwartete Volumes; keine Daten gelöscht')
                if volumes:
                    execute([engine, 'volume', 'rm', *volumes])
                require(not execute([engine, 'volume', 'ls', '-q', '--filter',
                                     f'label=com.docker.compose.project={project}']).stdout.strip(),
                        'Temporäre Testvolumes entfernt')
            except Exception as cleanup_error:
                print(f'Cleanup für {project} fehlgeschlagen: {cleanup_error}', file=sys.stderr)
                if test_error is None:
                    raise


if __name__ == '__main__':
    main()

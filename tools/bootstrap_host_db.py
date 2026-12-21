#!/usr/bin/env python3
"""Provision Host database identities in this checkout's local Podman stack."""

from base64 import b64encode
import hashlib
import hmac
import os
import re
import secrets
import stat
import subprocess
import sys

import dev

RUNTIME = 'craftos_host_runtime'
MIGRATOR = 'craftos_host_migrator'


class BootstrapError(Exception):
    pass


def podman(*args, sql=None):
    result = subprocess.run(['podman', '--remote=false', *args], input=sql, text=True, capture_output=True, timeout=30)
    if result.returncode:
        # Never echo driver/SQL details or credentials.
        raise BootstrapError(f'Podman operation {args[0]} failed for the local Host database.')
    return result.stdout.strip()


def connection_file(role, filename, port, state=dev.STATE):
    path = state / filename
    prefix = f'Host=127.0.0.1;Port={port};Database=craftos;Username={role};Password='
    if not path.exists():
        password = secrets.token_hex(32)
        with os.fdopen(os.open(path, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600), 'w') as stream:
            stream.write(prefix + password + '\n')
        return password
    metadata = path.lstat()
    if (not stat.S_ISREG(metadata.st_mode) or metadata.st_uid != os.getuid()
            or stat.S_IMODE(metadata.st_mode) != 0o600 or metadata.st_size != len(prefix) + 65):
        raise BootstrapError(f'{filename} is not a private local Host configuration.')
    text = path.read_text().strip()
    if not text.startswith(prefix) or not re.fullmatch(r'[0-9a-f]{64}', text[len(prefix):]):
        raise BootstrapError(f"{filename} does not match this checkout's PostgreSQL endpoint.")
    return text[len(prefix):]


def scram_verifier(password):
    """Use SCRAM-SHA-256 with a fresh salt; bootstrap passwords are ASCII hex."""
    salt = secrets.token_bytes(16)
    iterations = 4096
    salted = hashlib.pbkdf2_hmac('sha256', password.encode('ascii'), salt, iterations)
    client_key = hmac.digest(salted, b'Client Key', 'sha256')
    stored_key = hashlib.sha256(client_key).digest()
    server_key = hmac.digest(salted, b'Server Key', 'sha256')
    salt64, stored64, server64 = (b64encode(value).decode('ascii') for value in (salt, stored_key, server_key))
    return f'SCRAM-SHA-256${iterations}:{salt64}${stored64}:{server64}'


def provision_sql(state, port):
    config = ((RUNTIME, 'host-runtime.conn'), (MIGRATOR, 'host-migration.conn'))
    assignments = []
    for role, name in config:
        password = connection_file(role, name, port, state)
        # Role names are constants and verifier alphabet is restricted. No cleartext reaches SQL.
        assignments.append(f"ALTER ROLE {role} PASSWORD '{scram_verifier(password)}';")
    sql = (dev.ROOT / 'infrastructure/docker/host-roles.sql').read_text()
    return """SET LOCAL log_statement = none;
SET LOCAL log_min_error_statement = panic;
SET LOCAL log_duration = off;
SET LOCAL log_min_duration_statement = -1;
SET LOCAL log_min_duration_sample = -1;
SET LOCAL log_transaction_sample_rate = 0;
""" + sql + '\n'.join(assignments)


def main():
    if podman('info', '--format', '{{.Host.Security.Rootless}}') != 'true':
        raise BootstrapError('Run the local Host bootstrap as the rootless Podman user.')
    project = 'craftos-dev-' + hashlib.sha256(os.fsencode(dev.ROOT)).hexdigest()[:16]
    container = podman('ps', '--quiet', '--filter', f'label=com.docker.compose.project={project}',
                       '--filter', 'label=com.docker.compose.service=postgres')
    if not re.fullmatch(r'[0-9a-f]{12,64}', container):
        raise BootstrapError("Start this checkout's Podman stack with python3 tools/dev.py up.")
    port_match = re.fullmatch(r'127\.0\.0\.1:([0-9]{1,5})', podman('port', container, '5432/tcp'))
    if not port_match:
        raise BootstrapError('The local PostgreSQL container is not bound to a single loopback port.')
    dev.init_state()
    podman('exec', '-i', '--user', 'postgres', container, 'psql', '-X', '-q', '-w',
           '--single-transaction', '-v', 'ON_ERROR_STOP=1', '-U', 'postgres', '-d', 'craftos',
           '-f', '-', sql=provision_sql(dev.STATE, port_match[1]))
    print('CraftOS Host: lokale Datenbankrollen eingerichtet; Verbindungsdateien in .craftos-dev/.')


if __name__ == '__main__':
    try:
        main()
    except BootstrapError as error:
        print(f'CraftOS Host: {error}', file=sys.stderr)
        sys.exit(1)
    except (ValueError, OSError, subprocess.SubprocessError):
        print('CraftOS Host: lokales Bootstrap fehlgeschlagen.', file=sys.stderr)
        sys.exit(1)

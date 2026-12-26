"""Opt-in Linux developer fixture. Only owns ephemeral, synthetic, loopback resources.

Build Host and Migrator in Release. Put .NET, PostgreSQL 18.7 and OpenSSL on PATH.
A dump here covers the database only, never the independent keys, objects or installer.
"""
from contextlib import ExitStack, contextmanager, suppress
from http.client import HTTPSConnection
import json
import os
from pathlib import Path
import re
import secrets
from select import select
import shutil
import signal
import socket
import ssl
import subprocess
import sys
import tempfile
import time

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools'))
from bootstrap_host_db import provision_sql

LOCAL = '127.0.0.1'


def fresh_step():
    # Keep previous-step exchanges away from the rollover boundary.
    remaining = 30 - (time.time() % 30)
    if remaining < 3:
        time.sleep(remaining + .05)
    return int(time.time()) // 30


def _port():
    with socket.socket() as sock:
        sock.bind((LOCAL, 0))
        return sock.getsockname()[1]


def _private(path, value):
    with os.fdopen(os.open(path, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600), 'w') as stream:
        stream.write(value)


def _stop(process, how):
    if process is not None and process.poll() is None:
        process.send_signal(how)
        try:
            process.wait(12)
        except subprocess.TimeoutExpired:
            # Only the process group created for this invocation.
            with suppress(ProcessLookupError):
                os.killpg(process.pid, signal.SIGKILL)
            process.wait(5)


class _Api:
    def __init__(self, port, ca):
        self.port = port
        self.origin = f'https://{LOCAL}:{port}'
        self.ca = ca
        # A caller's SSLKEYLOGFILE must not enable private session-key logging.
        self.tls = ssl.SSLContext(ssl.PROTOCOL_TLS_CLIENT)
        self.tls.load_verify_locations(cafile=ca)

    def request(self, path, method='GET', body=None, access=None):
        # Direct, verified connection. No proxy, redirects, cookies or global CA.
        connection = HTTPSConnection(LOCAL, self.port, context=self.tls, timeout=12)
        try:
            headers = {'Content-Type': 'application/json'}
            if access is not None:
                headers['Authorization'] = 'Bearer ' + access
            connection.request(method, path, None if body is None else json.dumps(body).encode(), headers)
            response = connection.getresponse()
            return response.status, response.read()
        finally:
            connection.close()

    def __call__(self, path, method='GET', body=None, access=None, expected=200):
        status, content = self.request('/api/v1' + path, method, body, access)
        if expected is None:
            return status
        if status != expected:
            raise AssertionError(f'Expected HTTP {expected}, received {status}')
        return json.loads(content) if content else None


class Lab:
    """No connection parameters accepted. Always initialize a private new cluster."""

    def __enter__(self):
        if os.geteuid() == 0:
            raise RuntimeError('Run the disposable identity checks as a non-root user')
        postgres = shutil.which('postgres')
        self.dotnet = shutil.which('dotnet')
        self.host = ROOT / 'src/Host/Web/bin/Release/net10.0/CraftOS.Host.dll'
        self.migrator = ROOT / 'src/Host/Migrator/bin/Release/net10.0/CraftOS.Host.Migrator.dll'
        if not self.dotnet or not postgres or not self.host.is_file() or not self.migrator.is_file():
            raise RuntimeError('PostgreSQL 18.7, .NET and built Release Host and Migrator required')
        self.pg = Path(postgres).resolve().parent
        with ExitStack() as stack:
            self.work = Path(stack.enter_context(tempfile.TemporaryDirectory(prefix='craftos-identity-'))).resolve()
            self.state = self.work / 'state'
            self.state.mkdir(mode=0o700)
            self.migration_file = self.state / 'host-migration.conn'
            self.runtime_file = self.state / 'host-runtime.conn'
            self.env = {k: os.environ[k] for k in ('PATH', 'LD_LIBRARY_PATH', 'DOTNET_ROOT') if k in os.environ}
            self.env.update(HOME=str(self.work), TMPDIR=str(self.work), DOTNET_CLI_TELEMETRY_OPTOUT='1',
                            DOTNET_ENVIRONMENT='Production', ASPNETCORE_ENVIRONMENT='Production')
            self.migration_env = self.env | {'CRAFTOS_DB_MIGRATION_FILE': str(self.migration_file)}
            self._secrets = set()
            self._db = self._witness = self._roles = None
            stack.callback(self._check_logs)
            stack.callback(self._stop_db)
            self._init_db()
            self._start_db()
            self.sql('CREATE DATABASE craftos', 'postgres')
            self._stack = stack.pop_all()
        return self

    def __exit__(self, *_):
        self._stack.close()

    def protect(self, *values):
        self._secrets.update(value.encode() for value in values if value)

    def _check_logs(self):
        for log in self.work.glob('*.log'):
            self._check_output(log.read_bytes())

    def _check_output(self, data):
        if any(value in data for value in self._secrets) or re.search(rb'(?:ss_|ac_|rc_|at_)[0-9a-f]{64}', data):
            raise AssertionError('Sensitive test value appeared in process output')

    def _run(self, *args, data=b'', env=None, timeout=60):
        # Never put SQL, credentials, response bodies or arbitrary diagnostics in errors.
        result = subprocess.run(args, cwd=self.work, env=env or self.env, input=data, capture_output=True,
                                timeout=timeout, umask=0o077)
        if args[0] == self.dotnet:
            self._check_output(result.stdout + result.stderr)
        if result.returncode:
            if args[0] == 'node' and re.fullmatch(rb'Browser check failed at [a-z]{3,24}\n', result.stderr):
                raise RuntimeError(result.stderr.decode().strip())
            raise RuntimeError(f'{Path(args[0]).name} failed ({result.returncode})')
        return result.stdout

    def _certificates(self):
        self._run('openssl', 'req', '-x509', '-newkey', 'rsa:2048', '-nodes', '-days', '1',
                  '-subj', '/CN=CraftOS Synthetic Lab CA', '-addext', 'basicConstraints=critical,CA:TRUE',
                  '-keyout', 'ca.key', '-out', 'ca.pem')
        _private(self.work / 'leaf.ext', 'subjectAltName=IP:127.0.0.1\nbasicConstraints=critical,CA:FALSE\n'
                                         'extendedKeyUsage=serverAuth\n')
        for leaf in ('postgres', 'host'):
            self._run('openssl', 'req', '-new', '-newkey', 'rsa:2048', '-nodes', '-subj', '/CN=localhost',
                      '-keyout', leaf + '.key', '-out', leaf + '.csr')
            self._run('openssl', 'x509', '-req', '-in', leaf + '.csr', '-CA', 'ca.pem', '-CAkey', 'ca.key',
                      '-CAcreateserial', '-days', '1', '-extfile', 'leaf.ext', '-out', leaf + '.pem')

    def _init_db(self):
        if not re.match(rb'postgres \(PostgreSQL\) 18\.7(?:\s|$)', self._run(self.pg / 'postgres', '--version')):
            raise RuntimeError('PostgreSQL 18.7 required')
        self._certificates()
        self.pgport = _port()
        password = secrets.token_hex(32)
        self.protect(password)
        _private(self.work / 'pgpass', f'{LOCAL}:{self.pgport}:*:postgres:{password}\n')
        self.pg_env = self.env | dict(PGUSER='postgres', PGHOST=LOCAL, PGPORT=str(self.pgport),
                                      PGSSLMODE='verify-full', PGSSLROOTCERT=str(self.work / 'ca.pem'),
                                      PGGSSENCMODE='disable', PGPASSFILE=str(self.work / 'pgpass'), PGCONNECT_TIMEOUT='2')
        _private(self.work / 'initial.password', password + '\n')
        self._run(self.pg / 'initdb', '-U', 'postgres', '-D', 'data', '--no-locale', '-E', 'UTF8',
                  '--auth-local=reject', '--auth-host=scram-sha-256', '--pwfile=initial.password')
        (self.work / 'initial.password').unlink()
        (self.work / 'data/pg_hba.conf').write_text('hostssl all all 127.0.0.1/32 scram-sha-256\n')
        self._psql = [self.pg / 'psql', '-X', '-qAt', '-w', '-v', 'ON_ERROR_STOP=1', '-f', '-', '-d']

    def _start_db(self):
        command = [self.pg / 'postgres', '-D', 'data', '-p', str(self.pgport), '-c', 'listen_addresses=' + LOCAL,
                   '-c', 'unix_socket_directories=', '-c', 'shared_buffers=32MB', '-c', 'dynamic_shared_memory_type=mmap',
                   '-c', 'ssl=on', '-c', 'ssl_cert_file=../postgres.pem', '-c', 'ssl_key_file=../postgres.key',
                   '-c', 'log_min_error_statement=panic', '-c', 'log_parameter_max_length_on_error=0']
        with (self.work / 'postgres.log').open('ab') as log:
            self._db = subprocess.Popen(command, cwd=self.work, env=self.env, stdout=log, stderr=subprocess.STDOUT,
                                        stdin=subprocess.DEVNULL, start_new_session=True, umask=0o077)
        end = time.monotonic() + 30
        while self._db.poll() is None and time.monotonic() < end:
            try:
                if self.sql("SELECT ssl FROM pg_stat_ssl WHERE pid=pg_backend_pid()", 'postgres') == 't':
                    return
            except RuntimeError:
                pass
            time.sleep(.1)
        raise TimeoutError('Private PostgreSQL TLS startup failed')

    def _stop_db(self):
        try:
            self.close_witness()
        finally:
            _stop(self._db, signal.SIGINT)

    def restart_db(self):
        self._stop_db()
        self._start_db()

    def sql(self, sql, db='craftos'):
        if db not in ('craftos', 'postgres'):
            raise ValueError('Unknown lab database')
        return self._run(*self._psql, db, env=self.pg_env, data=sql.encode()).decode().strip()

    def bootstrap(self, *, witness=None):
        if self._witness is not None:
            raise RuntimeError('Previous bootstrap session still open')
        if self._roles is None:
            self._roles = provision_sql(self.state, self.pgport)
            for path in (self.runtime_file, self.migration_file):
                raw = path.read_text().strip()
                self.protect(raw.partition('Password=')[2])
                path.write_text(raw + f';SSL Mode=VerifyFull;Root Certificate={self.work}/ca.pem\n')
        if witness is None:
            self.sql('BEGIN;\n' + self._roles + '\nCOMMIT;')
            return
        if not re.fullmatch('craftos_first_[0-9a-f]{48}', witness):
            raise ValueError('Invalid synthetic bootstrap witness')
        # Create it *before* all schemas. Repeated GRANTs can rewrite pg_namespace.xmin
        # even on pre-existing schemas, whereas their original OIDs remain unchanged.
        payload = (f'BEGIN; CREATE TEMP TABLE {witness} () ON COMMIT PRESERVE ROWS;\n' + self._roles +
                   '\nREVOKE CONNECT ON DATABASE craftos FROM craftos_host_runtime; COMMIT;\n'
                   f"BEGIN; LOCK TABLE {witness} IN ACCESS SHARE MODE; SELECT 'ready';\n").encode()
        # The marker disappears with this exact live session. Bound both pipe directions.
        proc = self._witness = subprocess.Popen([*self._psql, 'craftos'], cwd=self.work, env=self.pg_env,
            stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, start_new_session=True)
        end = time.monotonic() + 30
        while payload:
            if not select([], [proc.stdin], [], max(0, end - time.monotonic()))[1]:
                raise TimeoutError('Synthetic bootstrap did not accept input')
            payload = payload[os.write(proc.stdin.fileno(), payload[:4096]):]
        if not select([proc.stdout], [], [], max(0, end - time.monotonic()))[0] or os.read(proc.stdout.fileno(), 6) != b'ready\n':
            raise RuntimeError('Synthetic bootstrap did not commit')

    def close_witness(self):
        proc, self._witness = self._witness, None
        if proc is not None:
            try:
                if select([], [proc.stdin], [], 1)[1]:
                    with suppress(BrokenPipeError):
                        os.write(proc.stdin.fileno(), b'ROLLBACK;\n')
                proc.stdin.close()
                proc.wait(5)
            finally:
                _stop(proc, signal.SIGTERM)
                proc.stdout.close()

    def migrate(self):
        return self._run(self.dotnet, self.migrator, env=self.migration_env, timeout=180).decode().strip()

    @contextmanager
    def server(self):
        api = _Api(_port(), self.work / 'ca.pem')
        env = self.env | {'CRAFTOS_DB_RUNTIME_FILE': str(self.runtime_file),
                          'ASPNETCORE_Kestrel__Certificates__Default__Path': str(self.work / 'host.pem'),
                          'ASPNETCORE_Kestrel__Certificates__Default__KeyPath': str(self.work / 'host.key')}
        with (self.work / 'host.log').open('ab') as log:
            process = subprocess.Popen([self.dotnet, self.host, '--urls', api.origin], cwd=self.work, env=env,
                stdout=log, stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL, start_new_session=True, umask=0o077)
        try:
            end = time.monotonic() + 30
            while process.poll() is None and time.monotonic() < end:
                try:
                    if api.request('/health/ready') == (200, b'Healthy'):
                        break
                except OSError:
                    pass
                time.sleep(.1)
            else:
                raise TimeoutError('Production-mode HTTPS readiness failed')
            yield api
        finally:
            _stop(process, signal.SIGTERM)

    def browser(self, api, script, **fields):
        # Trust the throwaway CA only in the throwaway NSS profile. No global
        # certificate changes, TLS exceptions, traces or plaintext test inputs.
        profile = self.work / '.pki/nssdb'
        profile.mkdir(mode=0o700, parents=True)
        self._run('certutil', '-d', 'sql:' + str(profile), '-N', '--empty-password')
        self._run('certutil', '-d', 'sql:' + str(profile), '-A', '-n', 'Synthetic QA', '-t', 'C,,', '-i', api.ca)
        browser = shutil.which('chromium')
        if not browser:
            raise RuntimeError('Chromium required for the opt-in browser exercise')
        config = json.dumps(fields | dict(origin=api.origin, browserPath=browser)).encode()
        out = self._run('node', ROOT / 'tests/integration' / script, data=config, timeout=90)
        if out.strip() != b'ok':
            raise RuntimeError('Browser exercise did not complete')

    def dump(self):
        return self._run(self.pg / 'pg_dump', '-Fc', '--lock-wait-timeout=5000', '-w', '-d', 'craftos', env=self.pg_env)

    def restore(self, dump):
        # Only after normal bootstrap in another fresh Lab. RESTRICT rejects a populated target.
        if self._roles is None or self._witness is not None or not dump.startswith(b'PGDMP'):
            raise ValueError('Expected a synthetic database dump and fresh bootstrap')
        schemas = self.sql("""SELECT string_agg(quote_ident(nspname), ',') FROM pg_namespace
            WHERE nspowner::regrole::text ~ '^craftos_[a-z_]+_owner$'""")
        self.sql('DROP SCHEMA ' + schemas + ' RESTRICT;')
        self._run(self.pg / 'pg_restore', '-w', '-d', 'craftos', '--single-transaction', '--exit-on-error',
                  env=self.pg_env, data=dump)

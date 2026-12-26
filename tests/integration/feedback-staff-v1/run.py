"""Run only in a freshly initialized, private PostgreSQL 18.7 instance."""
import os
from pathlib import Path
import secrets
import signal
import socket
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
sys.path.insert(0, str(ROOT / 'tools'))
from bootstrap_host_db import provision_sql


def require(check):
    if not check:
        raise RuntimeError('Staff rehearsal invariant failed')


def run(cwd, *args, env=None, data=None):
    return subprocess.run(args, cwd=cwd, env=env, text=True, capture_output=True, input=data,
                          timeout=180, check=True).stdout


def stop(*_):
    raise InterruptedError()


def main():
    require(sys.flags.isolated and sys.dont_write_bytecode and len(sys.argv) == 1 and os.getuid() != 0)
    require(run(ROOT, 'dotnet', '--version').strip() == '10.0.405')
    require(run(ROOT, 'postgres', '--version').strip() == 'postgres (PostgreSQL) 18.7')
    os.umask(0o077)
    signal.signal(signal.SIGTERM, stop)
    signal.signal(signal.SIGINT, stop)
    with tempfile.TemporaryDirectory(prefix='staff-431-') as path:
        work = Path(path)
        require(work == work.resolve() and not work.is_relative_to(ROOT))
        for project in ('tests/integration/CraftOS.PostgreSql.Tests/CraftOS.PostgreSql.Tests.csproj',
                        'src/Host/Web/CraftOS.Host.csproj'):
            run(ROOT, 'dotnet', 'build', project, '-c', 'Release', '--no-restore', '--no-dependencies',
                '--disable-build-servers', '-p:CustomBeforeMicrosoftCommonTargets=' + str(HERE / 'Staff.targets'),
                '-p:StaffTestOutput=' + path)
        print('PASS isolated test entry built', flush=True)
        env = {k: os.environ[k] for k in ('PATH', 'DOTNET_ROOT') if k in os.environ}
        env.update(HOME=path, TMPDIR=path, DOTNET_CLI_HOME=path, LC_ALL='C.UTF-8',
                   DOTNET_CLI_TELEMETRY_OPTOUT='1', DOTNET_NOLOGO='1')
        with socket.socket() as listener:
            listener.bind(('127.0.0.1', 0))
            port = str(listener.getsockname()[1])
        init = secrets.token_hex(32)
        (work / 'init-pass').write_text(init + '\n')
        state = work / '.craftos-dev'
        state.mkdir(mode=0o700)
        run(work, 'initdb', '--locale=C', '--encoding=UTF8', '-U', 'postgres', '--auth-local=scram-sha-256',
            '--auth-host=scram-sha-256', '--pwfile=init-pass', '-D', 'pg', env=env)
        try:
            run(work, 'pg_ctl', '-D', 'pg', '-o', f'-h 127.0.0.1 -p {port} -k {path} '
                '-c log_min_error_statement=panic -c log_error_verbosity=terse', '-l', 'pg.log', '-w', 'start', env=env)

            def sql(database, statement):
                return run(work, 'psql', '-XqAtw', '-v', 'ON_ERROR_STOP=1', '-h', '127.0.0.1', '-p', port,
                           '-U', 'postgres', '-d', database, '-f', '-', data=statement, env=env | {'PGPASSWORD': init})

            require(sql('postgres', 'SHOW server_version_num;').strip() == '180007')
            sql('postgres', 'CREATE DATABASE craftos;')
            sql('craftos', 'BEGIN;\n' + provision_sql(state, port) + '\nCOMMIT;')
            result = run(work, 'dotnet', ROOT / 'src/Host/Migrator/bin/Release/net10.0/CraftOS.Host.Migrator.dll',
                         env=env | {'CRAFTOS_DB_MIGRATION_FILE': str(state / 'host-migration.conn')})
            require('20261226013500_FeedbackAccess' in result)
            print('PASS PostgreSQL 18.7 and actual host migrations', flush=True)
            result = subprocess.run(['dotnet', work / 'CraftOS.Host/CraftOS.Host.dll'], cwd=work, env=env,
                                    text=True, capture_output=True, timeout=100)
            # Only static, source-defined success markers. Never forward raw
            # tool output, SQL, driver diagnostics, authorities or test values.
            expected = [line.split('"')[1] for line in (HERE / 'StaffFixture.cs').read_text().splitlines()
                        if line.strip().startswith('Console.WriteLine("PASS ')]
            require(len(expected) == 9 and result.returncode == 0 and result.stdout.splitlines() == expected)
            for marker in expected:
                print(marker)
        finally:
            if (work / 'pg/postmaster.pid').exists():
                run(work, 'pg_ctl', '-D', 'pg', '-m', 'fast', '-w', 'stop', env=env)
    require(not work.exists())
    print('PASS private cluster stopped and removed')


if __name__ == '__main__':
    try:
        main()
    except Exception as error:
        print('FAIL isolated staff run', type(error).__name__, file=sys.stderr)
        sys.exit(1)

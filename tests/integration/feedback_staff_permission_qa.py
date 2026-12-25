#!/usr/bin/env python3
"""Actual existing synthetic permissions smoke, including feedback preparation, on a disposable hosted runner.

No engine provisioning, user credential access, product configuration change,
routing or production activation. Raw command/DB/account logs stay private. No browser or eligibility callback is invoked.
"""
from pathlib import Path
from contextlib import redirect_stdout, redirect_stderr
import os
import json
import re
import secrets
import signal
import socket
import stat
import subprocess
import sys
import time
from uuid import uuid4
import traceback

ROOT = Path(__file__).resolve().parents[2]
sys.path[:0] = [str(ROOT / "tools"), str(ROOT / "tests/integration")]
from bootstrap_host_db import provision_sql
from dev_accounts import issue
from host_smoke import browser_process, free_ports, get, password, require as host_require
from tenancy_smoke import client
from permissions_smoke import verify_permissions

CLI = ["docker", "--host", "unix:///var/run/docker.sock"]


class QaFailure(Exception):
    pass


def require(condition, label):
    if not condition:
        raise QaFailure(label)


def passed(label):
    print("ok - " + label, flush=True)


def run(command, env, *, data=None, check=True, timeout=120):
    result = subprocess.run([str(x) for x in command], input=data, text=True,
                            capture_output=True, env=env, timeout=timeout)
    if check and result.returncode:
        # Never disclose command, arguments, SQL, paths, or subprocess output.
        raise QaFailure("Private command failed.")
    return result


def ready(process, address):
    deadline = time.monotonic() + 40
    while time.monotonic() < deadline and process.poll() is None:
        try:
            if get(address)[0] == 200 and process.poll() is None:
                return
        except OSError:
            pass
        time.sleep(.25)
    raise QaFailure("Private local service not ready.")


def main():
    require(len(sys.argv) == 2 and os.geteuid() != 0, "Invalid private runner.")
    base = Path(sys.argv[1])
    meta = base.lstat()
    require(base.is_absolute() and base.resolve() == base and stat.S_ISDIR(meta.st_mode)
            and meta.st_uid == os.geteuid() and stat.S_IMODE(meta.st_mode) == 0o700,
            "Invalid private runner workspace.")
    os.umask(0o077)
    work = base / "actual"
    work.mkdir(mode=0o700)
    state = work / "state"
    state.mkdir(mode=0o700)
    config = work / "docker"
    config.mkdir(mode=0o700)
    # Explicit anonymous public registry entry prevents automatic discovery
    # of a hosted runner credential helper from an otherwise empty config.
    (config / "config.json").write_text('{"auths":{"https://index.docker.io/v1/":{}}}\n', encoding="utf-8")
    scratch = work / "tmp"
    scratch.mkdir(mode=0o700)
    # Pass only local executable/cache context to child processes; no inherited
    # provider, engine endpoint, credential, or DB configuration.
    env = {key: os.environ[key] for key in
           ("PATH", "HOME", "DOTNET_ROOT", "DOTNET_CLI_HOME")
           if key in os.environ}
    env |= {"CI": "true", "TMPDIR": str(scratch), "DOTNET_CLI_TELEMETRY_OPTOUT": "1"}
    docker_env = env | {"DOCKER_CONFIG": str(config)}
    endpoint = Path("/var/run/docker.sock")
    sock = endpoint.lstat()
    require(stat.S_ISSOCK(sock.st_mode), "Expected existing local Docker socket.")
    socket_id = (sock.st_dev, sock.st_ino, sock.st_ctime_ns)

    def docker(*args, **kwargs):
        now = endpoint.lstat()
        require(stat.S_ISSOCK(now.st_mode) and
                (now.st_dev, now.st_ino, now.st_ctime_ns) == socket_id,
                "Local engine socket changed.")
        return run([*CLI, *args], docker_env, **kwargs)

    version = docker("version", "--format", "{{.Server.Version}}").stdout.strip()
    match = re.fullmatch(r"([0-9]{1,4})\.[0-9]{1,4}\.[0-9]{1,4}(?:\+[A-Za-z0-9.-]+)?", version)
    require(match and int(match[1]) >= 28 and
            docker("version", "--format", "{{.Server.Os}} {{.Server.Arch}}").stdout.strip() == "linux amd64",
            "Supported existing local engine required.")
    passed("Existing local Docker engine")

    # Exact repository development DB digest, synthetic only; no production image
    # release or broader service setup. No ports except one DB loopback bind.
    source = (ROOT / "infrastructure/docker/compose.dev.yaml").read_text()
    images = re.findall(r"^\s*image: (docker\.io/library/postgres@sha256:[0-9a-f]{64})\s*$",
                        source, re.MULTILINE)
    require(images == ["docker.io/library/postgres@sha256:64c8b0d31e4ab6ea665e8426ea406a94bf52de3c05b3a4a8bf713704eefa9328"],
            "Expected exact PostgreSQL 18.7 reference image lock.")
    name = "craftos-feedback-staff-qa-" + uuid4().hex
    label = "craftos.qa.feedback-staff=" + name
    require(docker("ps", "-a", "--filter", f"name=^/{name}$", "--format", "{{.ID}}").stdout.strip() == "",
            "Disposable name not confirmed absent.")
    pwd = work / "postgres.pwd"
    with os.fdopen(os.open(pwd, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600), "w") as stream:
        stream.write(secrets.token_hex(32) + "\n")
    container = None
    volumes = []
    try:
        result = docker("run", "--rm", "-d", "--name", name, "--label", label,
                        "--security-opt", "no-new-privileges:true", "-p", "127.0.0.1::5432",
                        "--mount", f"type=bind,src={pwd},dst=/run/craftos-postgres-password,readonly",
                        "-e", "POSTGRES_DB=craftos", "-e", "POSTGRES_USER=postgres",
                        "-e", "POSTGRES_PASSWORD_FILE=/run/craftos-postgres-password",
                        "-e", "POSTGRES_INITDB_ARGS=--auth-host=scram-sha-256 --auth-local=peer",
                        images[0], timeout=300)
        candidate = result.stdout.strip()
        require(re.fullmatch(r"[a-f0-9]{64}", candidate), "Disposable container identity not established.")
        container = candidate
        observed = docker("container", "inspect", "--format",
                          '{{.Id}} {{.Name}} {{index .Config.Labels "craftos.qa.feedback-staff"}}',
                          container).stdout.strip()
        require(observed == f"{container} /{name} {name}", "Disposable container identity mismatch.")
        mounts = json.loads(docker("container", "inspect", "--format", "{{json .Mounts}}", container).stdout)
        require(isinstance(mounts, list), "Disposable mount identity unavailable.")
        for mount in mounts:
            require(isinstance(mount, dict), "Unexpected disposable mount.")
            if mount.get("Type") == "bind":
                require(mount.get("Source") == str(pwd) and
                        mount.get("Destination") == "/run/craftos-postgres-password" and mount.get("RW") is False,
                        "Unexpected disposable bind mount.")
            else:
                volume = mount.get("Name")
                require(mount.get("Type") == "volume" and isinstance(volume, str) and
                        re.fullmatch(r"[a-f0-9]{64}", volume) and volume not in volumes,
                        "Unexpected disposable anonymous volume.")
                volumes.append(volume)
        port = docker("port", container, "5432/tcp").stdout.strip()
        match = re.fullmatch(r"127\.0\.0\.1:([0-9]{1,5})", port)
        require(match and 1024 <= int(match[1]) <= 65535, "Expected private DB loopback port.")
        pgport = int(match[1])
        hostport = free_ports(1)[0]
        require(pgport != hostport, "Private ports not distinct.")
        passed("Disposable loopback PostgreSQL")

        def sql(statement, check=True):
            return docker("exec", "-i", "--user", "postgres", container, "psql", "-X", "-q", "-w",
                          "-h", "/var/run/postgresql", "-U", "postgres", "-d", "craftos", "-v", "ON_ERROR_STOP=1", "-At", "-f", "-",
                          data=statement, check=check, timeout=30)

        # Mirror the pinned reference migration suite: the temporary initdb
        # server can accept Unix-socket connections before the final PID 1
        # server is running. Require PID 1, its socket readiness, the actual
        # published loopback TCP endpoint and exact server version before
        # role bootstrap or migration. No connection to another interface.
        deadline = time.monotonic() + 60
        while time.monotonic() < deadline:
            final = docker("exec", "--user", "postgres", container, "/bin/sh", "-ec",
                           'test "$(cat /proc/1/comm)" = postgres && pg_isready -q -h /var/run/postgresql -U postgres -d craftos',
                           check=False, timeout=5)
            if final.returncode == 0:
                try:
                    with socket.create_connection(("127.0.0.1", pgport), timeout=2):
                        pass
                except OSError:
                    time.sleep(.3)
                    continue
                reply = sql("SHOW server_version_num;", check=False)
                if reply.returncode == 0:
                    require(reply.stdout.strip() == "180007", "Unexpected PostgreSQL server version.")
                    break
            time.sleep(.3)
        else:
            raise QaFailure("Final pinned PostgreSQL server not ready.")
        passed("Final PostgreSQL PID 1, exact 18.7 and local TCP readiness")
        sql("BEGIN;\n" + provision_sql(state, pgport) + "\nCOMMIT;")
        accounts = state / "accounts"
        issue(accounts)
        migrator = ROOT / "src/Host/Migrator/bin/Release/net10.0/CraftOS.Host.Migrator.dll"
        host = ROOT / "src/Host/Web/bin/Release/net10.0/CraftOS.Host.dll"
        origin = f"http://127.0.0.1:{hostport}"
        run(["dotnet", migrator], env | {"CRAFTOS_DB_MIGRATION_FILE": str(state / "host-migration.conn")},
            timeout=300)
        sql("BEGIN;\n" + provision_sql(state, pgport) + "\nCOMMIT;")
        passed("Actual fresh migrations and repository role SQL")
        server_env = env | {"CRAFTOS_DB_RUNTIME_FILE": str(state / "host-runtime.conn"),
                            "DOTNET_ENVIRONMENT": "Development", "ASPNETCORE_ENVIRONMENT": "Development",
                            "CRAFTOS_DEV_ACCOUNTS": str(accounts / "accounts.json"),
                            "CRAFTOS_PASSKEY_ORIGIN": f"http://localhost:{hostport}"}
        with (work / "host.log").open("x") as hostlog, browser_process(
                ["dotnet", str(host), "--urls", origin], interrupt=signal.SIGTERM,
                cwd=work, env=server_env, stdout=hostlog, stderr=subprocess.STDOUT) as server:
            ready(server, origin + "/health/ready")
            passed("Actual local Kestrel readiness with synthetic development manifest")

            # Use the actual host smoke's TCP login pattern, never SET ROLE
            # as a substitute for the runtime login. These passwords were
            # created exclusively for this disposable DB just above.
            def fixture_sql(statement, role='postgres', *, allow_error=False):
                require(role in ('postgres', 'craftos_host_runtime'), "Unexpected fixture SQL role.")
                secret = pwd.read_text().strip() if role == 'postgres' else password(state, 'host-runtime.conn')
                return run(['psql', '-X', '-w', '-h', '127.0.0.1', '-p', pgport, '-d', 'craftos',
                            '-U', role, '-v', 'ON_ERROR_STOP=1', '-Atc', statement],
                           {'PGPASSWORD': secret, 'PGCONNECT_TIMEOUT': '5', 'LC_ALL': 'C'},
                           check=not allow_error)

            # Explicitly prove genuine runtime login before the existing fixture.
            require(fixture_sql("SELECT current_user", 'craftos_host_runtime').stdout.strip() ==
                    'craftos_host_runtime', "Runtime role login did not match.")
            calls = 0

            def fixture_require(condition, label):
                nonlocal calls
                # Delegate the actual assertion to the existing smoke helper.
                host_require(condition, label)
                calls += 1

            with (work / "permissions.log").open("x") as fixture_log:
                try:
                    with redirect_stdout(fixture_log), redirect_stderr(fixture_log):
                        returned = verify_permissions(origin, client(origin, accounts), fixture_sql, fixture_require)
                    require(isinstance(returned, tuple) and len(returned) == 3
                            and all(isinstance(item, str) and item for item in returned),
                            "Existing permissions smoke did not finish.")
                    require(calls == 26, "Expected exact original and preparation assertion count.")
                except Exception as error:
                    # Report only exact reviewed fixture source basenames and
                    # bounded line numbers, never exception or response contents.
                    print(f"Permissions smoke completed assertions: {calls}", flush=True)
                    allowed = {
                        (ROOT / 'tests/integration/permissions_smoke.py').resolve(),
                        (ROOT / 'tests/integration/tenancy_smoke.py').resolve(),
                    }
                    seen = set()
                    for frame in traceback.extract_tb(error.__traceback__):
                        file = Path(frame.filename).resolve()
                        if file not in allowed or not 1 <= frame.lineno <= len(file.read_bytes().splitlines()):
                            continue
                        value = (file.name, frame.lineno)
                        if value not in seen and len(seen) < 8:
                            seen.add(value)
                            print(f"Diagnostic fixture={value[0]} line={value[1]}", flush=True)
                    raise QaFailure("Actual existing permissions smoke failed.") from None
            passed("Actual existing permissions smoke: 26 assertions, including synthetic feedback assignment helper")
            passed("Host eligibility adapter compiled only; not invoked or registered")

    finally:
        if container is not None:
            observed = docker("container", "inspect", "--format",
                              '{{.Id}} {{.Name}} {{index .Config.Labels "craftos.qa.feedback-staff"}}',
                              container).stdout.strip()
            require(observed == f"{container} /{name} {name}", "Cleanup identity mismatch; refused.")
            docker("stop", "--time", "10", container, timeout=30)
            require(docker("ps", "-a", "--filter", f"id={container}", "--format", "{{.ID}}").stdout.strip() == "" and
                    docker("ps", "-a", "--filter", f"name=^/{name}$", "--format", "{{.ID}}").stdout.strip() == "",
                    "Disposable database cleanup not established.")
            for volume in volumes:
                observed = docker("volume", "ls", "--filter", f"name={volume}", "--format", "{{.Name}}").stdout.splitlines()
                require(volume not in observed, "Disposable anonymous volume cleanup not established.")
            passed("Exact disposable database container and observed anonymous volumes removed")
        else:
            # Never remove an unidentified resource.
            require(docker("ps", "-a", "--filter", f"name=^/{name}$", "--format", "{{.ID}}").stdout.strip() == "",
                    "Unidentified resource; cleanup refused.")


if __name__ == "__main__":
    try:
        main()
    except QaFailure as error:
        print("Feedback staff QA diagnostic: " + str(error), file=sys.stderr)
        sys.exit(1)
    except Exception:
        print("Feedback staff QA diagnostic: private operation failed or timed out.", file=sys.stderr)
        sys.exit(1)

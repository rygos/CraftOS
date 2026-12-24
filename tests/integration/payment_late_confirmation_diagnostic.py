#!/usr/bin/env python3
"""Exact existing billing/payment HTTP smoke on disposable hosted PostgreSQL.
Only existing synthetic test mailbox/provider and offline document fixtures.
"""
from pathlib import Path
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

ROOT = Path(__file__).resolve().parents[2]
sys.path[:0] = [str(ROOT / "tools"), str(ROOT / "tests/integration")]
from bootstrap_host_db import provision_sql
from dev_accounts import issue
from host_smoke import browser_process, free_ports, get, password
from billing_smoke import verify_billing
from document_scanner import scanner
from document_processor import processor

# Workflow sends raw stdout/stderr to its private log; only these fixed
# stage records go to the original stdout descriptor. Never pass it to children.
REPORT = os.fdopen(os.dup(3), "w", buffering=1)
os.close(3)

CLI = ["docker", "--host", "unix:///var/run/docker.sock"]


class QaFailure(Exception):
    pass


def require(condition, label):
    if not condition:
        raise QaFailure(label)


def passed(label):
    print("ok - " + label, file=REPORT, flush=True)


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
    name = "craftos-payment-late-confirmation-" + uuid4().hex
    label = "craftos.qa.payment-late-confirmation=" + name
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
                          '{{.Id}} {{.Name}} {{index .Config.Labels "craftos.qa.payment-late-confirmation"}}',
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
                            "CRAFTOS_DEMO_CREDIT": "synthetic-v1",
                            "Billing__TestInterruptDelivery": "true"}
        # Reuse the repository's real isolated scanner and processor.
        # The scanner helper also constructs unused DMS S3 settings; do not
        # start an object store or pass those settings to the billing host.
        with scanner(work, {"CRAFTOS_S3_PORT": "0"}) as scan, processor() as processing:
            require(scan.get("CRAFTOS_CLAMD_FIXTURE") == "synthetic-hsb" and
                    Path(scan["CRAFTOS_CLAMD_SOCKET"]).is_socket() and
                    Path(processing["CRAFTOS_DOCUMENT_PROCESSOR_SOCKET"]).is_socket(),
                    "Existing offline document fixtures unavailable.")
            server_env |= {
                "CRAFTOS_CLAMD_SOCKET": scan["CRAFTOS_CLAMD_SOCKET"],
                "CRAFTOS_CLAMD_FIXTURE": scan["CRAFTOS_CLAMD_FIXTURE"],
                "CRAFTOS_DOCUMENT_PROCESSOR_SOCKET": processing["CRAFTOS_DOCUMENT_PROCESSOR_SOCKET"],
            }
            passed("Actual existing isolated ClamAV and document processor fixtures")
            with (work / "host.log").open("x") as hostlog, browser_process(
                    ["dotnet", str(host), "--urls", origin], interrupt=signal.SIGTERM,
                    cwd=work, env=server_env, stdout=hostlog, stderr=subprocess.STDOUT) as server:
                ready(server, origin + "/health/ready")
                passed("Actual local Kestrel readiness with synthetic development manifest")
                # Match the existing billing smoke's TCP password authentication and -Atc
                # output exactly, without requiring a separately installed psql.
                # Only the existing two fixture roles are permitted; pass the synthetic
                # password over stdin, never an argument or a logged environment.
                def smoke_sql(statement, role="postgres", *, allow_error=False):
                    require(role in ("postgres", "craftos_host_runtime"), "Unexpected smoke role.")
                    key = pwd.read_text().strip() if role == "postgres" else password(state, "host-runtime.conn")
                    require(re.fullmatch(r"[a-f0-9]{64}", key), "Unexpected private password format.")
                    return docker("exec", "-i", "--user", "postgres", container, "/bin/sh", "-ec",
                                  'IFS= read -r PGPASSWORD; export PGPASSWORD; export PGCONNECT_TIMEOUT=5 LC_ALL=C; '
                                  'exec psql -X -w -h 127.0.0.1 -p 5432 -d craftos -U "$1" -v ON_ERROR_STOP=1 -Atc "$2"',
                                  "craftos-billing", role, statement, data=key + "\n",
                                  check=not allow_error, timeout=30)

                payment_assertions = 0
                prerequisite_assertions = 0
                payment_path = ROOT / "tests/integration/payment_smoke.py"
                expected_new = {
                    message + channel
                    for message in (
                        "A delayed valid reply cannot settle a declined test intent: ",
                        "The replacement intent has its own identity: ",
                        "A delayed valid reply cannot change the replacement intent: ",
                        "A late discarded intent cannot alter the settled account, receipt or invoice original: ",
                    )
                    for channel in ("online", "till")
                }
                seen_new = set()

                def smoke_require(condition, label):
                    nonlocal payment_assertions, prerequisite_assertions
                    direct = Path(sys._getframe(1).f_code.co_filename).resolve() == payment_path
                    if direct:
                        require(condition, f"Payment assertion {payment_assertions + 1} failed.")
                        payment_assertions += 1
                        passed(f"Payment assertion {payment_assertions}")
                        if label in expected_new:
                            require(label not in seen_new, "Repeated delayed confirmation assertion.")
                            seen_new.add(label)
                    else:
                        require(condition, f"Billing prerequisite assertion {prerequisite_assertions + 1} failed.")
                        prerequisite_assertions += 1

                # This full existing billing function creates the actual invoice
                # and cancelled payment context, and calls the entire payment
                # smoke through its unchanged normal dependency chain.
                template = verify_billing(origin, accounts, smoke_sql, smoke_require, interrupted=True)
                require(isinstance(template, bytes) and 0 < len(template) <= 524288,
                        "Exact complete billing function return not established.")
                require(prerequisite_assertions > 0 and payment_assertions == 44 and seen_new == expected_new,
                        "Exact payment smoke assertion count/cases not established.")
                passed(f"Complete billing prerequisite assertions: {prerequisite_assertions}")
                passed("Actual full payment smoke: 44 direct assertions, 8 exact delayed confirmation checks across both channels")
        require(not Path(scan["CRAFTOS_CLAMD_SOCKET"]).exists() and
                not Path(processing["CRAFTOS_DOCUMENT_PROCESSOR_SOCKET"]).exists(),
                "Offline document fixture cleanup not established.")
        passed("Existing offline document fixtures stopped and removed")
    finally:
        if container is not None:
            observed = docker("container", "inspect", "--format",
                              '{{.Id}} {{.Name}} {{index .Config.Labels "craftos.qa.payment-late-confirmation"}}',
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
        print("Payment diagnostic: " + str(error), file=REPORT, flush=True)
        sys.exit(1)
    except Exception:
        print("Payment diagnostic: private operation failed or timed out.", file=REPORT, flush=True)
        sys.exit(1)

#!/usr/bin/env python3
"""One actual synthetic CRM number-range browser case on a disposable hosted runner.

No engine provisioning, user credential access, product configuration change,
routing or production activation. Raw command/browser/DB logs stay private.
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
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
sys.path[:0] = [str(ROOT / "tools"), str(ROOT / "tests/integration")]
from bootstrap_host_db import provision_sql
from dev_accounts import issue
from host_smoke import browser_process, free_ports, get

CASE = "configures tenant-wide CRM numbers and creates immutable automatic customers and properties after migration"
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


def exact_report(report):
    with os.fdopen(os.open(report, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK), "rb") as stream:
        before = os.fstat(stream.fileno())
        require(stat.S_ISREG(before.st_mode) and before.st_uid == os.getuid()
                and before.st_nlink == 1 and not (before.st_mode & 0o077)
                and 0 < before.st_size <= 1024 * 1024, "Missing private browser report.")
        raw = stream.read(1024 * 1024 + 1)
        after = os.fstat(stream.fileno())
        require(len(raw) == before.st_size == after.st_size
                and before.st_dev == after.st_dev and before.st_ino == after.st_ino
                and before.st_mtime_ns == after.st_mtime_ns
                and before.st_ctime_ns == after.st_ctime_ns, "Private browser report changed.")
    text = raw.decode("utf-8", "strict")
    require("\0" not in text and "<!DOCTYPE" not in text and "<!ENTITY" not in text,
            "Invalid private browser report.")
    root = ET.fromstring(text)
    suites = root.findall("testsuite")
    cases = root.findall("testsuite/testcase")
    require(root.tag == "testsuites" and len(suites) == 1 and len(cases) == 1 and
            len(root.findall(".//testcase")) == 1, "Exact browser case count not established.")
    case = cases[0]
    require(case.get("name") == CASE and case.get("classname") == "crm-number-series.spec.ts" and
            suites[0].get("name") == "crm-number-series.spec.ts", "Unexpected browser case.")
    for counter in (root, suites[0]):
        require(all(counter.get(k) == v for k, v in
                    {"tests": "1", "failures": "0", "errors": "0", "skipped": "0"}.items()),
                "Browser case did not pass.")
    require(not any(case.findall(tag) for tag in
                    ("skipped", "failure", "error", "flakyFailure", "flakyError", "rerunFailure", "rerunError")),
            "Browser case contains nonpassing results.")



def private_diagnostic_bytes(report, limit):
    with os.fdopen(os.open(report, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK), "rb") as stream:
        before = os.fstat(stream.fileno())
        require(stat.S_ISREG(before.st_mode) and before.st_uid == os.getuid()
                and before.st_nlink == 1 and not (before.st_mode & 0o077)
                and 0 < before.st_size <= limit, "Private diagnostic missing.")
        raw = stream.read(limit + 1)
        after = os.fstat(stream.fileno())
        require(len(raw) == before.st_size == after.st_size
                and before.st_dev == after.st_dev and before.st_ino == after.st_ino
                and before.st_mtime_ns == after.st_mtime_ns
                and before.st_ctime_ns == after.st_ctime_ns, "Private diagnostic changed.")
    return raw.decode("utf-8", "strict")


def diagnostic_report(report, actual_exit):
    def unique(pairs):
        result = {}
        for key, value in pairs:
            require(key not in result, "Invalid private diagnostic.")
            result[key] = value
        return result
    row = json.loads(private_diagnostic_bytes(report, 4096), object_pairs_hook=unique)
    require(isinstance(row, dict) and set(row) == {
        "schema", "valid", "results", "status", "overall", "begun", "ended",
        "lastBegin", "lastEnd", "lastFailed", "kind", "errorLine"},
        "Invalid private diagnostic.")
    require(type(row["schema"]) is int and row["schema"] == 1 and row["valid"] is True
            and type(row["results"]) is int and row["results"] == 1
            and row["status"] in ("passed", "failed", "timedOut", "skipped", "interrupted")
            and row["overall"] in ("passed", "failed", "timedout", "interrupted"),
            "Invalid private diagnostic status.")
    require(all(type(row[key]) is int and 0 <= row[key] <= 2000 for key in ("begun", "ended"))
            and row["ended"] <= row["begun"], "Invalid private diagnostic counters.")
    def point(value):
        if value is None:
            return "none:0"
        require(isinstance(value, dict) and set(value) == {"line", "category"}
                and type(value["line"]) is int and 9 <= value["line"] <= 160
                and value["category"] in ("api", "expect"), "Invalid private diagnostic source point.")
        return value["category"] + ":" + str(value["line"])
    points = [point(row[key]) for key in ("lastBegin", "lastEnd", "lastFailed")]
    require((row["begun"] == 0) == (row["lastBegin"] is None)
            and (row["ended"] == 0) == (row["lastEnd"] is None)
            and row["kind"] in ("none", "test-timeout", "expect-timeout", "locator-timeout",
                                 "locator", "assertion", "framework", "unknown")
            and type(row["errorLine"]) is int
            and (row["errorLine"] == 0 or 9 <= row["errorLine"] <= 160),
            "Invalid private diagnostic category.")
    if actual_exit == 0:
        require(row["status"] == row["overall"] == "passed" and row["kind"] == "none"
                and row["errorLine"] == 0 and row["lastFailed"] is None
                and row["begun"] > 0, "Diagnostic cannot confirm actual successful case.")
    else:
        require(row["status"] != "passed" and row["overall"] != "passed" and row["kind"] != "none",
                "Diagnostic cannot confirm actual failed case.")
    print("CRM native diagnostic: status=" + row["status"] + " overall=" + row["overall"]
          + " kind=" + row["kind"] + " source=crm-number-series.spec.ts"
          + " error-line=" + str(row["errorLine"])
          + " begun=" + str(row["begun"]) + " ended=" + str(row["ended"])
          + " last-begin=" + points[0] + " last-end=" + points[1] + " last-failed=" + points[2],
          flush=True)


def failed_report(report):
    text = private_diagnostic_bytes(report, 1024 * 1024)
    require("\0" not in text and "<!DOCTYPE" not in text and "<!ENTITY" not in text,
            "Invalid private browser failure report.")
    root = ET.fromstring(text)
    suites = root.findall("testsuite")
    cases = root.findall("testsuite/testcase")
    require(root.tag == "testsuites" and len(suites) == 1 and len(cases) == 1
            and len(root.findall(".//testcase")) == 1, "Exact failed browser case count not established.")
    case = cases[0]
    require(case.get("name") == CASE and case.get("classname") == "crm-number-series.spec.ts"
            and suites[0].get("name") == "crm-number-series.spec.ts", "Unexpected failed browser case.")
    counters = []
    for element in (root, suites[0]):
        failure, error = element.get("failures"), element.get("errors")
        require(element.get("tests") == "1" and element.get("skipped") == "0"
                and (failure, error) in (("1", "0"), ("0", "1")), "Invalid failed browser counters.")
        counters.append((failure, error))
    require(counters[0] == counters[1]
            and len(case.findall("failure")) == int(counters[0][0])
            and len(case.findall("error")) == int(counters[0][1])
            and not any(case.findall(tag) for tag in
                        ("skipped", "flakyFailure", "flakyError", "rerunFailure", "rerunError")),
            "Invalid failed browser case structure.")
    print("Native JUnit confirms one exact failed CRM browser case", flush=True)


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
           ("PATH", "HOME", "DOTNET_ROOT", "DOTNET_CLI_HOME", "PLAYWRIGHT_BROWSERS_PATH")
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
    name = "craftos-crm-number-help-" + uuid4().hex
    label = "craftos.qa.crm-number-help=" + name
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
                          '{{.Id}} {{.Name}} {{index .Config.Labels "craftos.qa.crm-number-help"}}',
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
        hostport, webport = free_ports(2)
        require(len({pgport, hostport, webport}) == 3, "Private ports not distinct.")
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
        web = f"http://127.0.0.1:{webport}"
        run(["dotnet", migrator], env | {"CRAFTOS_DB_MIGRATION_FILE": str(state / "host-migration.conn")},
            timeout=300)
        sql("BEGIN;\n" + provision_sql(state, pgport) + "\nCOMMIT;")
        passed("Actual fresh migrations and repository role SQL")
        server_env = env | {"CRAFTOS_DB_RUNTIME_FILE": str(state / "host-runtime.conn"),
                            "DOTNET_ENVIRONMENT": "Development", "ASPNETCORE_ENVIRONMENT": "Development",
                            "CRAFTOS_DEV_ACCOUNTS": str(accounts / "accounts.json"),
                            "CRAFTOS_PASSKEY_ORIGIN": f"http://localhost:{webport}"}
        with (work / "host.log").open("x") as hostlog, browser_process(
                ["dotnet", str(host), "--urls", origin], interrupt=signal.SIGTERM,
                cwd=work, env=server_env, stdout=hostlog, stderr=subprocess.STDOUT) as server:
            ready(server, origin + "/health/ready")
            passed("Actual local Kestrel readiness with synthetic development manifest")

            with (work / "vite.log").open("x") as vitelog, browser_process(
                    ["node", "node_modules/vite/bin/vite.js", "preview", "--host", "127.0.0.1",
                     "--port", str(webport)], interrupt=signal.SIGTERM, cwd=ROOT / "apps/web",
                    env=env | {"CRAFTOS_DEV_API_TARGET": origin},
                    stdout=vitelog, stderr=subprocess.STDOUT) as preview:
                ready(preview, web)
                passed("Actual local Vite preview")
                report = work / "browser.xml"
                diagnostic = work / "browser-diagnostic.json"
                reporter = ROOT / "tests/integration/crm_number_series_help_diagnostic_reporter.cjs"
                test_env = env | {"CRAFTOS_E2E_PHASE": "after", "CRAFTOS_E2E_WEB_PORT": str(webport),
                                  "CRAFTOS_E2E_ACCOUNTS": str(accounts),
                                  "PLAYWRIGHT_JUNIT_OUTPUT_FILE": str(report),
                                  "CRAFTOS_QA_DIAG_REPORT": str(diagnostic)}
                command = ["node", "node_modules/@playwright/test/cli.js", "test", "crm-number-series.spec.ts",
                           "--grep", CASE + "$", "--workers", "1", "--retries", "0",
                           "--reporter", "junit," + str(reporter), "--output", str(work / "browser-output")]
                with (work / "browser.log").open("x") as browserlog, browser_process(
                        command, interrupt=signal.SIGINT, cwd=ROOT / "tests/e2e", env=test_env,
                        stdout=browserlog, stderr=subprocess.STDOUT) as browser:
                    status = browser.wait(timeout=180)
                print(f"CRM number help browser exit: {status}", flush=True)
                if status != 0:
                    # No raw diagnostic, report, trace or browser log escapes.
                    try:
                        diagnostic_report(diagnostic, status)
                    except (QaFailure, OSError, ValueError, TypeError, KeyError):
                        print("CRM native diagnostic unavailable or invalid", flush=True)
                    try:
                        failed_report(report)
                    except (QaFailure, OSError, ValueError, TypeError, KeyError, ET.ParseError):
                        print("Native JUnit exact failure report unavailable or invalid", flush=True)
                    raise QaFailure("Actual targeted browser case failed.")
                exact_report(report)
                diagnostic_report(diagnostic, status)
                passed("Exact one actual synthetic CRM numbering case, keyboard/touch help and 320 px Axe checks")
    finally:
        if container is not None:
            observed = docker("container", "inspect", "--format",
                              '{{.Id}} {{.Name}} {{index .Config.Labels "craftos.qa.crm-number-help"}}',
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
        print("CRM number help diagnostic: " + str(error), file=sys.stderr)
        sys.exit(1)
    except Exception:
        print("CRM number help diagnostic: private operation failed or timed out.", file=sys.stderr)
        sys.exit(1)

#!/usr/bin/env python3
"""One actual synthetic monthly context-help browser case on a disposable hosted runner.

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
from staffing_fixture import Staffing
from time_periods_smoke import READ, REVIEW, DECIDE

CASE = "submits precise Berlin actuals and preserves another person’s monthly decision after migration"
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


def exact_unit_report(report):
    require(report.is_file() and not report.is_symlink() and
            0 < report.stat().st_size <= 16 * 1024 * 1024, "Missing private web unit report.")
    summary = json.loads(report.read_text(encoding="utf-8"))
    require(summary.get("success") is True and summary.get("numFailedTests") == 0,
            "Full web unit suite did not pass.")
    suites = summary.get("testResults")
    require(isinstance(suites, list), "Missing web unit suite results.")
    target = ROOT / "apps/web/src/TimePeriodPanels.test.tsx"
    matching = [suite for suite in suites if isinstance(suite.get("name"), str)
                and Path(suite["name"]) == target]
    require(len(matching) == 1, "Exact month panel unit suite missing.")
    cases = matching[0].get("assertionResults")
    expected = {
        "only the last completed Berlin month is suggested across a year and both DST boundaries",
        "a readable snapshot displays offsets and exact durations with no decision for a reader",
        "a reviewed zero successor explains why its previous approval is still referenced",
        "outdated submissions allow only rejection and pagination stays available",
    }
    require(isinstance(cases, list) and len(cases) == len(expected)
            and {case.get("title") for case in cases} == expected
            and all(case.get("status") == "passed" for case in cases),
            "Exact four month panel unit cases did not pass.")
    counters = [summary.get(name) for name in
                ("numPassedTests", "numFailedTests", "numPendingTests", "numTodoTests")]
    require(all(type(value) is int and value >= 0 for value in counters)
            and counters[0] >= 4 and counters[1] == 0, "Invalid web unit counters.")
    print("Web units: passed=%d failed=%d pending=%d todo=%d; monthly panel=4/4 passed" %
          tuple(counters), flush=True)


def exact_report(report):
    require(report.is_file() and not report.is_symlink() and
            0 < report.stat().st_size <= 1024 * 1024, "Missing private browser report.")
    text = report.read_text(encoding="utf-8")
    require("\0" not in text and "<!DOCTYPE" not in text and "<!ENTITY" not in text,
            "Invalid private browser report.")
    root = ET.fromstring(text)
    suites = root.findall("testsuite")
    cases = root.findall("testsuite/testcase")
    require(root.tag == "testsuites" and len(suites) == 1 and len(cases) == 1 and
            len(root.findall(".//testcase")) == 1, "Exact browser case count not established.")
    case = cases[0]
    require(case.get("name") == CASE and case.get("classname") == "time-periods.spec.ts" and
            suites[0].get("name") == "time-periods.spec.ts", "Unexpected browser case.")
    for counter in (root, suites[0]):
        require(all(counter.get(k) == v for k, v in
                    {"tests": "1", "failures": "0", "errors": "0", "skipped": "0"}.items()),
                "Browser case did not pass.")
    require(not any(case.findall(tag) for tag in
                    ("skipped", "failure", "error", "flakyFailure", "flakyError", "rerunFailure", "rerunError")),
            "Browser case contains nonpassing results.")


def safe_failure_position(report):
    # Report only fixed repository filenames and numeric positions, never the
    # raw error message, account value, trace, screenshot or arbitrary output.
    try:
        if not report.is_file() or report.is_symlink() or report.stat().st_size > 1024 * 1024:
            return
        text = report.read_text(encoding="utf-8")
        if "<!DOCTYPE" in text or "<!ENTITY" in text:
            return
        root = ET.fromstring(text)
        for label in ("time-periods.spec.ts", "planning.ts", "navigation.ts"):
            for element in root.findall(".//failure") + root.findall(".//error"):
                match = re.search(re.escape(label) + r":([0-9]{1,5}):([0-9]{1,4})",
                                  (element.text or "") + (element.get("message") or ""))
                if match:
                    print(f"Browser failure position: {label}:{int(match[1])}:{int(match[2])}", flush=True)
                    break
    except (OSError, UnicodeError, ET.ParseError):
        return


def main():
    require(len(sys.argv) == 2 and os.geteuid() != 0, "Invalid private runner.")
    base = Path(sys.argv[1])
    meta = base.lstat()
    require(base.is_absolute() and base.resolve() == base and stat.S_ISDIR(meta.st_mode)
            and meta.st_uid == os.geteuid() and stat.S_IMODE(meta.st_mode) == 0o700,
            "Invalid private runner workspace.")
    exact_unit_report(base / "web-unit.json")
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
    name = "craftos-monthly-help-" + uuid4().hex
    label = "craftos.qa.monthly-help=" + name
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
                          '{{.Id}} {{.Name}} {{index .Config.Labels "craftos.qa.monthly-help"}}',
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

            # Seed the October case of the existing time_periods_smoke
            # fixture using the same Staffing and ordinary HTTP endpoints.
            # The September transfer case is independent and not selected.
            shop = Staffing(origin, accounts, "Monatsprüfung · Montage")
            shop.crew()
            owner, = [a["membershipId"] for a in shop.call("a", shop.staff)["workplace"]["accounts"]
                      if a["membershipId"] != shop.member]
            applicant = shop.add("MP-01", "Alex Werk", "Montage", membershipId=owner, changeAccount=True)

            def transfer(person):
                details = {key: person[key] for key in ("name", "job", "branchId", "teamId", "active")}
                return shop.post(shop.staff + "/" + person["id"],
                                 {"revision": person["revision"], "details": details |
                                  {"branchId": shop.other, "teamId": None}})

            # The source fixture ends after both linked people transfer to
            # Kiel. Recreate that exact current context before the October
            # recording, and use only its existing explicit peer grants.
            reviewer = transfer(shop.lead)
            applicant = transfer(applicant)
            require(reviewer["active"] and applicant["active"] and
                    reviewer["branchId"] == applicant["branchId"] == shop.other and
                    reviewer["teamId"] is None and applicant["teamId"] is None and
                    reviewer["membershipId"] == shop.member and applicant["membershipId"] == owner,
                    "Expected exact current synthetic monthly branch scope.")
            shop.allow(READ, REVIEW, DECIDE)
            scope = shop.root + "/time-tracking/companies/" + shop.company
            own = scope + "/me/timesheets"
            month = scope + "/me/periods/2025-10"
            queue = scope + "/periods"

            # Exact existing DST-fold work, one additional 100-ns tick,
            # travel, five-minute gap and break from verify_periods.
            start, work_end = "2025-10-26T02:30:00+02:00", "2025-10-26T02:30:00.0000001+01:00"
            travel_end = "2025-10-26T02:40:00.0000001+01:00"
            resume, end = "2025-10-26T02:45:00.0000001+01:00", "2025-10-26T03:00:00.0000001+01:00"
            shop.post(own, {"requestId": str(uuid4()), "start": start, "end": end,
                            "intervals": [{"kind": kind, "start": left, "end": right}
                                          for kind, left, right in (
                                              ("Work", start, work_end), ("Travel", work_end, travel_end),
                                              ("Break", resume, end))]}, 201)
            observed = shop.call("a", month)
            review = shop.call("b", queue)
            require(observed["current"]["totalsTicks"] == {"work": "36000000001", "travel": "6000000000",
                                                            "break": "9000000000", "gaps": "3000000000"} and
                    observed["month"] == "2025-10" and bool(observed["preview"]) and
                    not observed["items"] and not observed["blocked"] and
                    review["canDecide"] and not review["items"] and
                    not shop.call("a", queue)["items"], "Expected exact untouched synthetic October fixture.")
            shop.call("b", month, expected=403)
            passed("Existing synthetic October Berlin actuals and exact applicant/reviewer branch scope")
            with (work / "vite.log").open("x") as vitelog, browser_process(
                    ["node", "node_modules/vite/bin/vite.js", "preview", "--host", "127.0.0.1",
                     "--port", str(webport)], interrupt=signal.SIGTERM, cwd=ROOT / "apps/web",
                    env=env | {"CRAFTOS_DEV_API_TARGET": origin},
                    stdout=vitelog, stderr=subprocess.STDOUT) as preview:
                ready(preview, web)
                passed("Actual local Vite preview")
                report = work / "browser.xml"
                test_env = env | {"CRAFTOS_E2E_PHASE": "after", "CRAFTOS_E2E_WEB_PORT": str(webport),
                                  "CRAFTOS_E2E_ACCOUNTS": str(accounts),
                                  "PLAYWRIGHT_JUNIT_OUTPUT_FILE": str(report)}
                command = ["node", "node_modules/@playwright/test/cli.js", "test", "time-periods.spec.ts",
                           "--grep", CASE + "$", "--workers", "1", "--retries", "0",
                           "--reporter", "junit", "--output", str(work / "browser-output")]
                with (work / "browser.log").open("x") as browserlog, browser_process(
                        command, interrupt=signal.SIGINT, cwd=ROOT / "tests/e2e", env=test_env,
                        stdout=browserlog, stderr=subprocess.STDOUT) as browser:
                    status = browser.wait(timeout=180)
                print(f"Monthly browser exit: {status}", flush=True)
                if status != 0:
                    safe_failure_position(report)
                    raise QaFailure("Actual targeted browser case failed.")
                exact_report(report)
                passed("Exact one actual monthly browser case, keyboard/touch, Axe and four explicit period writes")
    finally:
        if container is not None:
            observed = docker("container", "inspect", "--format",
                              '{{.Id}} {{.Name}} {{index .Config.Labels "craftos.qa.monthly-help"}}',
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
        print("Monthly diagnostic: " + str(error), file=sys.stderr)
        sys.exit(1)
    except Exception:
        print("Monthly diagnostic: private operation failed or timed out.", file=sys.stderr)
        sys.exit(1)

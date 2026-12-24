#!/usr/bin/env python3
"""One actual synthetic monthly context-help browser case on a disposable hosted runner.

No engine provisioning, user credential access, product configuration change,
routing or production activation. Raw command/browser/DB logs stay private.
"""
from contextlib import contextmanager
import hashlib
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
SPEC = "monthly-context-diagnostic.spec.ts"
SOURCE_BLOB = "a802f34284bede0191ea680caacc266a715f4fff"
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


def original_hash(content):
    # Git blob identity, not authenticity. The workflow verifies the exact
    # product commit/tree and the exclusive QA additions.
    return hashlib.sha1(f"blob {len(content)}\0".encode("ascii") + content).hexdigest()


def expected_stages():
    applicant = list(range(21, 28))
    submit = list(range(30, 43))
    review = list(range(45, 56))
    reviewer_help = list(range(57, 76))
    review_end = list(range(77, 85))
    # Exact original first case, including repeated helper calls and the
    # approved-only touch path. The independent September case is not selected.
    return ([87] + applicant + list(range(88, 115)) + [115] + submit +
            list(range(116, 120)) + [121] + review + reviewer_help + review_end +
            [122, 123] + applicant + list(range(124, 134)) + [134] + applicant +
            [135, 136] + submit + [137, 138] + review + review_end +
            [139] + applicant + list(range(140, 147)))


@contextmanager
def instrumented_spec():
    source = ROOT / "tests/e2e/time-periods.spec.ts"
    diagnostic = source.with_name(SPEC)
    original = source.read_bytes()
    require(original_hash(original) == SOURCE_BLOB, "Exact monthly source mismatch.")
    lines = original.decode("utf-8").splitlines(keepends=True)
    require(len(lines) == 217 and lines[145].strip() == "});"
            and lines[147].startswith("test('withdraws the original branch request"),
            "Unexpected pinned monthly source structure.")
    expected_lines = expected_stages()
    marked = set(expected_lines)
    require(len(marked) == 117 and len(expected_lines) == 170,
            "Expected fixed monthly stage trajectory.")
    output = []
    for line_no, line in enumerate(lines, 1):
        # Insert fixed observations before complete statements only. No
        # operation, assertion, wait, timeout or source bytes are replaced.
        if line_no in marked:
            value = f"{line_no:03d}"
            indent = line[:len(line) - len(line.lstrip())] if line_no != 146 else "  "
            output.append(f"{indent}test.info().annotations.push({{ type: 'monthly-qa-stage', description: '{value}' }});\n")
            output.append(f"{indent}console.log('MONTHLY_QA_STAGE {value}');\n")
        output.append(line)
    expected = "".join(output).encode("utf-8")
    fd = os.open(diagnostic, os.O_CREAT | os.O_EXCL | os.O_WRONLY | os.O_NOFOLLOW, 0o600)
    try:
        meta = os.fstat(fd)
        with os.fdopen(fd, "wb") as stream:
            fd = -1
            stream.write(expected)
        require(diagnostic.read_bytes() == expected and source.read_bytes() == original,
                "Diagnostic spec creation mismatch.")
        yield diagnostic, [f"{number:03d}" for number in expected_lines]
    finally:
        if fd >= 0:
            os.close(fd)
        observed = diagnostic.lstat()
        require(stat.S_ISREG(observed.st_mode) and observed.st_nlink == 1 and
                (observed.st_dev, observed.st_ino) == (meta.st_dev, meta.st_ino) and
                diagnostic.read_bytes() == expected,
                "Diagnostic spec identity changed; cleanup refused.")
        diagnostic.unlink()
        require(source.read_bytes() == original, "Product monthly spec changed.")
        passed("Temporary diagnostic copy removed; original monthly source unchanged")


def observed_report(report):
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
    require(case.get("name") == CASE and case.get("classname") == SPEC and
            suites[0].get("name") == SPEC, "Unexpected browser case.")
    return root, suites[0], case


def stage_evidence(case, expected, complete):
    annotations = [p.get("value") for p in case.findall("properties/property")
                   if p.get("name") == "monthly-qa-stage"]
    output = []
    for item in case.findall("system-out"):
        for line in (item.text or "").splitlines():
            match = re.fullmatch(r"MONTHLY_QA_STAGE ([0-9]{3})", line.strip())
            if match:
                output.append(match[1])
    require(not (annotations and output) or annotations == output,
            "Diagnostic stage streams disagree.")
    stages = annotations or output
    require(stages == expected[:len(stages)] and (not complete or stages == expected),
            "Diagnostic stages do not match exact expected progression.")
    print(f"Monthly diagnostic progress: {len(stages)}/{len(expected)} fixed stages; "
          + (f"last original source line {int(stages[-1])}" if stages else "no stage reached"), flush=True)
    if not complete:
        # Only fixed categories; never print error text, data, paths, or raw
        # stack. Last stage gives precise original source line even when the
        # JUnit failure position is only the test declaration.
        failures = case.findall("failure") + case.findall("error")
        require(len(failures) == 1, "Expected one private browser failure.")
        failure = failures[0]
        body = (failure.text or "") + (failure.get("message") or "")
        category = "other"
        for literal, label in (
            ("Test timeout", "test-timeout"),
            ("TimeoutError", "operation-timeout"),
            ("strict mode violation", "strict-locator"),
            ("toHaveCSS", "css-assertion"),
            ("toHaveCount", "count-assertion"),
            ("toHaveValue", "value-assertion"),
            ("toHaveText", "text-assertion"),
            ("toContainText", "text-assertion"),
            ("toBeEnabled", "enabled-assertion"),
            ("toBeDisabled", "enabled-assertion"),
            ("toBeHidden", "visibility-assertion"),
            ("toBeVisible", "visibility-assertion"),
            ("toBeFocused", "focus-assertion"),
            ("toHaveAttribute", "attribute-assertion"),
            ("toEqual", "equality-assertion"),
            ("toBe", "boolean-assertion"),
        ):
            if literal in body:
                category = label
                break
        print("Monthly diagnostic failure category: " + category, flush=True)


def exact_report(report, expected, status):
    root, suite, case = observed_report(report)
    stage_evidence(case, expected, status == 0)
    if status != 0:
        raise QaFailure("Actual targeted browser case failed.")
    for counter in (root, suite):
        require(all(counter.get(k) == v for k, v in
                    {"tests": "1", "failures": "0", "errors": "0", "skipped": "0"}.items()),
                "Browser case did not pass.")
    require(not any(case.findall(tag) for tag in
                    ("skipped", "failure", "error", "flakyFailure", "flakyError", "rerunFailure", "rerunError")),
            "Browser case contains nonpassing results.")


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
            # verify_periods creates this second company for the foreign-
            # company checks. It is also necessary for the existing browser
            # case: the tenant owner sees two companies and must choose one;
            # the reviewer sees only their explicit Nordhafen grant.
            second = shop.post(shop.root + "/organization/companies", {
                "revision": shop.call("a", shop.organization)["revision"],
                "name": "Zweites Werk", "legalForm": "KG", "seat": "Ulm"})["selected"]["id"]
            require(second != shop.company, "Expected distinct synthetic company.")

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
            search = shop.root + "/organization/search"
            owner_companies = shop.post(search, {"query": ""})
            peer_companies = shop.call("b", search, method="POST", body={"query": ""})
            require(len(owner_companies["items"]) == 2 and owner_companies["next"] is None and
                    {(item["id"], item["name"]) for item in owner_companies["items"]} ==
                    {(shop.company, "Nordhafen Gebäudetechnik"), (second, "Zweites Werk")} and
                    len(peer_companies["items"]) == 1 and peer_companies["next"] is None and
                    peer_companies["items"][0]["id"] == shop.company and
                    peer_companies["items"][0]["name"] == "Nordhafen Gebäudetechnik",
                    "Expected exact owner picker and peer company scope.")
            passed("Exact two owner companies and one peer company for picker")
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
                with instrumented_spec() as (_, markers):
                    command = ["node", "node_modules/@playwright/test/cli.js", "test", SPEC,
                               "--grep", CASE + "$", "--workers", "1", "--retries", "0",
                               "--reporter", "junit", "--output", str(work / "browser-output")]
                    with (work / "browser.log").open("x") as browserlog, browser_process(
                            command, interrupt=signal.SIGINT, cwd=ROOT / "tests/e2e", env=test_env,
                            stdout=browserlog, stderr=subprocess.STDOUT) as browser:
                        status = browser.wait(timeout=180)
                    print(f"Monthly browser exit: {status}", flush=True)
                    exact_report(report, markers, status)
                    passed("Exact one instrumented actual monthly browser case, all original assertions preserved")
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

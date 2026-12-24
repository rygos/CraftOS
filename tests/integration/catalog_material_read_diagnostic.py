#!/usr/bin/env python3
"""Actual synthetic catalog read QA on a disposable hosted runner.

No engine provisioning, user credential access, product configuration change,
routing or production activation. Raw command/test/DB logs stay private.
"""
from pathlib import Path
import os
import json
import re
import secrets
import socket
import stat
import subprocess
import sys
import time
from uuid import uuid4
from collections import Counter
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
sys.path[:0] = [str(ROOT / "tools"), str(ROOT / "tests/integration")]
from bootstrap_host_db import provision_sql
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


PURE_CLASS = "CraftOS.Host.Tests.MobileMaterialLookupTests"
PG_CLASS = "CraftOS.Host.Tests.CatalogMaterialLookupPgDiagnostic"
PURE = {
    "ScanIsOrdinalAndQrRemainsLiteralText": 1,
    "InvalidScanIsNeverNormalized": 6,
    "ExactLimitsAndDuplicateLabelsFailBeforeAnyVariantSelection": 1,
    "OnlyOneExactActiveProductVariantRevisionCanLeaveTheLookup": 1,
    "InternalReadUsesExistingCatalogPermissionAndRejectsForeignActorBeforeDatabase": 1,
}
PG = {
    "ActualTenantRlsExactReadAndRetiredLabelDenial": 1,
    "ActualRepeatableReadKeepsBothQueriesOnOneSnapshotDuringCommittedRetirement": 1,
}


def exact_report(report, expected_class, expected):
    require(report.is_file() and not report.is_symlink() and
            0 < report.stat().st_size <= 1024 * 1024,
            "Missing private exact test report.")
    text = report.read_text(encoding="utf-8")
    require("\0" not in text and "<!DOCTYPE" not in text and "<!ENTITY" not in text,
            "Invalid private exact test report.")
    root = ET.fromstring(text)
    assemblies = root.findall("assembly")
    cases = root.findall(".//test")
    total = sum(expected.values())
    require(root.tag == "assemblies" and len(assemblies) == 1 and len(cases) == total,
            "Exact test count not established.")
    assembly = assemblies[0]
    require(all(assembly.get(k) == v for k, v in
                {"total": str(total), "passed": str(total), "failed": "0",
                 "skipped": "0", "not-run": "0", "errors": "0"}.items()), "Exact test suite did not pass.")
    require(not root.findall(".//failure") and not root.findall(".//error") and
            not root.findall(".//reason"), "Nonpassing private result.")
    require(all(case.get("type") == expected_class and case.get("result") == "Pass"
                and case.get("name") for case in cases) and
            len({case.get("name") for case in cases}) == total and
            Counter(case.get("method") for case in cases) == Counter(expected),
            "Unexpected or duplicate exact test case.")
    for method, count in expected.items():
        passed(f"{method}: {count} passed")


def main():
    require(len(sys.argv) == 2 and os.geteuid() != 0 and os.environ.get("GITHUB_ACTIONS") == "true",
            "Invalid private runner.")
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
    name = "craftos-catalog-read-" + uuid4().hex
    label = "craftos.qa.catalog-read=" + name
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
                          '{{.Id}} {{.Name}} {{index .Config.Labels "craftos.qa.catalog-read"}}',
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
        migrator = ROOT / "src/Host/Migrator/bin/Release/net10.0/CraftOS.Host.Migrator.dll"
        require(migrator.is_file(), "Actual reviewed migrator not built.")
        run(["dotnet", migrator], env | {"CRAFTOS_DB_MIGRATION_FILE": str(state / "host-migration.conn")},
            timeout=300)
        sql("BEGIN;\n" + provision_sql(state, pgport) + "\nCOMMIT;")
        passed("Actual fresh migrations and existing repository role SQL")
        runtime = state / "host-runtime.conn"
        meta = runtime.lstat()
        require(stat.S_ISREG(meta.st_mode) and meta.st_uid == os.geteuid() and
                stat.S_IMODE(meta.st_mode) == 0o600, "Private runtime connection not established.")
        tests = ROOT / "tests/unit/CraftOS.Host.Tests/CraftOS.Host.Tests.csproj"
        assembly = ROOT / "tests/unit/CraftOS.Host.Tests/bin/Release/net10.0/CraftOS.Host.Tests.dll"
        require(tests.is_file() and assembly.is_file(), "Actual reviewed Host.Tests assembly not built.")
        test_env = env | {"GITHUB_ACTIONS": "true", "CRAFTOS_QA_CATALOG_ROOT": str(base),
                          "CRAFTOS_QA_CATALOG_RUNTIME_FILE": str(runtime),
                          "CRAFTOS_QA_CATALOG_PORT": str(pgport)}
        for label, test_class, expected in (("pure", PURE_CLASS, PURE), ("pg", PG_CLASS, PG)):
            results = work / (label + "-results")
            results.mkdir(mode=0o700)
            filename = label + ".xml"
            # global.json selects Microsoft.Testing.Platform. Use its native
            # class filter and XML reporter, not the legacy assembly runner.
            run(["dotnet", "test", "--project", tests, "--configuration", "Release",
                 "--no-build", "--no-restore", "--filter-class", test_class,
                 "--report-xunit-xml", "--report-xunit-xml-filename", filename,
                 "--results-directory", results], test_env, timeout=180)
            exact_report(results / filename, test_class, expected)
        passed("Exact ten ordinary and two actual PostgreSQL catalog cases")
    finally:
        if container is not None:
            observed = docker("container", "inspect", "--format",
                              '{{.Id}} {{.Name}} {{index .Config.Labels "craftos.qa.catalog-read"}}',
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
        print("Catalog diagnostic: " + str(error), file=sys.stderr)
        sys.exit(1)
    except Exception:
        print("Catalog diagnostic: private operation failed or timed out.", file=sys.stderr)
        sys.exit(1)

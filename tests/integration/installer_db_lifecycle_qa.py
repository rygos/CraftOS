#!/usr/bin/env python3
"""Isolated rootless-Podman DB-only installer lifecycle QA (not installation)."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import platform
import re
import secrets
import signal
import stat
import subprocess
import sys
import tarfile
import tempfile
import time
import uuid

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT))
sys.path.insert(0, str(ROOT / "tools"))
import bootstrap_host_db
from tools.recovery import source as recovery

PG_IMAGE = "docker.io/library/postgres@sha256:64c8b0d31e4ab6ea665e8426ea406a94bf52de3c05b3a4a8bf713704eefa9328"
IMAGE_ID = re.compile(r"(?:sha256:)?([a-f0-9]{64})\Z")
REVISION = re.compile(r"[a-f0-9]{40}\Z")
PODMAN = ["podman", "--remote=false"]


class QaError(Exception):
    pass


def require(condition, stage):
    if not condition:
        raise QaError(stage)


def run(args, stage, *, data=None, expected=0, timeout=90):
    completed = subprocess.run(args, input=data, capture_output=True, timeout=timeout)
    require(completed.returncode == expected, stage)
    return completed.stdout


def engine(args, stage, **kwargs):
    return run([*PODMAN, *args], stage, **kwargs)


def inspect(kind, value):
    data = json.loads(engine([kind, "inspect", value], "resource inspect"))
    require(isinstance(data, list) and len(data) == 1, "unique resource inspect")
    return data[0]


def image_id(value):
    match = IMAGE_ID.fullmatch(value)
    require(match, "exact local image identity")
    return match.group(1)


def private_directory(path):
    meta = path.lstat()
    require(path.is_absolute() and path.resolve() == path and stat.S_ISDIR(meta.st_mode)
            and meta.st_uid == os.geteuid() and stat.S_IMODE(meta.st_mode) == 0o700,
            "private run directory")


def private_file(path, maximum, *, exact_mode=False):
    meta = path.lstat()
    require(path.resolve() == path and stat.S_ISREG(meta.st_mode) and meta.st_uid == os.geteuid()
            and meta.st_nlink == 1 and 0 < meta.st_size <= maximum
            and not meta.st_mode & 0o022 and (not exact_mode or stat.S_IMODE(meta.st_mode) == 0o600),
            "private regular generated file")
    return meta


def write_private(path, data):
    fd = os.open(path, os.O_CREAT | os.O_EXCL | os.O_WRONLY | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, "wb") as stream:
        stream.write(data)


def sha_file(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def verify_backend(root, revision, backend):
    # Own candidate from the unchanged, scanned CI recipe. This pins source
    # bytes and actual image ID, not authenticity or a customer distribution.
    bundle = root / "backend"
    private_directory(bundle)
    name = f"craftos-backend-linux-amd64-{revision}.oci.tar"
    require(set(p.name for p in bundle.iterdir()) == {name, "BUILD-INFO.txt", "SHA256SUMS"},
            "exact own backend bundle set")
    archive, info, sums = bundle / name, bundle / "BUILD-INFO.txt", bundle / "SHA256SUMS"
    private_file(archive, 8 * 1024**3)
    private_file(info, 4096)
    private_file(sums, 4096)
    information = f"version={revision}\ncommit={revision}\nartifact={name}\n".encode("ascii")
    require(info.read_bytes() == information and sums.read_bytes() ==
            f"{sha_file(archive)}  {name}\n{hashlib.sha256(information).hexdigest()}  BUILD-INFO.txt\n".encode("ascii"),
            "exact own backend checksums")
    with tarfile.open(archive, "r:") as tar:
        entries = {}
        for member in tar:
            canonical = member.name.removeprefix("./")
            require(len(entries) < 256 and canonical not in entries and (member.isfile() or member.isdir()),
                    "bounded own OCI structure")
            entries[canonical] = member

        def fixed_json(path, expected=None):
            item = entries.get(path)
            require(item is not None and item.isfile() and 0 < item.size <= 4 * 1024**2,
                    "bounded own OCI metadata")
            with tar.extractfile(item) as stream:
                raw = stream.read(item.size + 1)
            require(len(raw) == item.size and
                    (expected is None or hashlib.sha256(raw).hexdigest() == expected),
                    "own OCI metadata integrity")
            return json.loads(raw)

        index = fixed_json("index.json")
        require(index.get("schemaVersion") == 2 and len(index.get("manifests", [])) == 1,
                "single own OCI manifest")
        require(index["manifests"][0]["digest"].startswith("sha256:"), "OCI manifest digest format")
        manifest_hash = image_id(index["manifests"][0]["digest"])
        manifest = fixed_json("blobs/sha256/" + manifest_hash, manifest_hash)
        require(manifest["config"]["digest"].startswith("sha256:"), "OCI config digest format")
        config_hash = image_id(manifest["config"]["digest"])
        require(config_hash == backend, "OCI config identifies exact local backend")
        config = fixed_json("blobs/sha256/" + config_hash, config_hash)
        require(config.get("architecture") == "amd64" and config.get("os") == "linux"
                and config["config"]["Labels"]["org.opencontainers.image.revision"] == revision,
                "OCI exact revision and platform")
    local = inspect("image", backend)
    require(image_id(local["Id"]) == backend and local["Architecture"] == "amd64" and local["Os"] == "linux"
            and local["Config"]["Labels"]["org.opencontainers.image.revision"] == revision,
            "local backend identity and revision")
    print("Genuine own OCI candidate and exact local backend image identity verified.")


def tls(directory, name, hostname):
    # Short-lived test-only CA/key, never imported into the host/global trust.
    ca, ca_key = directory / (name + "-ca.crt"), directory / (name + "-ca.key")
    cert, key = directory / (name + ".crt"), directory / (name + ".key")
    csr, ext = directory / (name + ".csr"), directory / (name + ".ext")
    run(["openssl", "req", "-x509", "-newkey", "rsa:2048", "-nodes", "-days", "1",
         "-subj", "/CN=CraftOS Synthetic QA CA", "-keyout", str(ca_key), "-out", str(ca),
         "-addext", "basicConstraints=critical,CA:TRUE",
         "-addext", "keyUsage=critical,keyCertSign,cRLSign"], "synthetic CA")
    run(["openssl", "req", "-newkey", "rsa:2048", "-nodes", "-subj", "/CN=" + hostname,
         "-keyout", str(key), "-out", str(csr)], "synthetic TLS key")
    write_private(ext, ("basicConstraints=critical,CA:FALSE\nkeyUsage=critical,digitalSignature,keyEncipherment\n"
                        "extendedKeyUsage=serverAuth\nsubjectAltName=DNS:" + hostname + "\n").encode("ascii"))
    run(["openssl", "x509", "-req", "-in", str(csr), "-CA", str(ca), "-CAkey", str(ca_key),
         "-CAcreateserial", "-days", "1", "-extfile", str(ext), "-out", str(cert)], "synthetic TLS certificate")
    for item in (ca, ca_key, cert, key):
        private_file(item, 16384, exact_mode=True)
    # CA key never enters a service; both certificates must match fixed SAN.
    run(["openssl", "verify", "-CAfile", str(ca), "-no-CApath", "-no-CAstore", "-verify_hostname", hostname, str(cert)],
        "synthetic TLS SAN")
    return ca, cert, key


class Site:
    def __init__(self, path, backend, pg, pg_uid, pg_gid):
        path.mkdir(mode=0o700)
        private_directory(path)
        self.root, self.backend, self.pg = path, backend, pg
        self.uid, self.gid = pg_uid, pg_gid
        self.token = uuid.uuid4().hex
        self.prefix = "craftos-db-qa-" + self.token
        self.label = "org.craftos.db-lifecycle-qa=" + self.token
        self.net = self.prefix + "-internal"
        self.data = self.prefix + "-pgdata"
        self.keys = self.prefix + "-identity-keys"
        self.containers, self.volumes = {}, {}
        self.network = None
        self.db = self.web = None
        self.empty_ca_path = path / "empty-ca-path"
        self.empty_ca_path.mkdir(mode=0o700)
        self.db_ca, self.db_cert, self.db_key = tls(path, "postgres", "postgres")
        self.web_ca, self.web_cert, self.web_key = tls(path, "https", "craftos.test")
        self.hba = path / "pg-hba.conf"
        write_private(self.hba, b"local all postgres peer\nlocal all all reject\n"
                      b"hostssl craftos craftos_host_runtime all scram-sha-256\n"
                      b"hostssl craftos craftos_host_migrator all scram-sha-256\n"
                      b"host all all all reject\n")
        self.admin = path / "postgres-password"
        write_private(self.admin, (secrets.token_hex(32) + "\n").encode("ascii"))
        # Reuse the exact existing SCRAM + host-roles.sql contract. Its local
        # generated connection files are privately replaced with fixed DNS/TLS
        # connections only for this run-owned non-loopback container test.
        self.provision = bootstrap_host_db.provision_sql(path, "5432").encode("utf-8")
        for role, filename in ((bootstrap_host_db.RUNTIME, "host-runtime.conn"),
                               (bootstrap_host_db.MIGRATOR, "host-migration.conn")):
            file = path / filename
            private_file(file, 4096, exact_mode=True)
            prefix = f"Host=127.0.0.1;Port=5432;Database=craftos;Username={role};Password="
            local = file.read_text(encoding="ascii")
            require(local.startswith(prefix) and re.fullmatch(r"[a-f0-9]{64}\n", local[len(prefix):]),
                    "fixed synthetic bootstrap connection")
            connection = ("Host=postgres;Port=5432;Database=craftos;Username=" + role
                          + ";Password=" + local[len(prefix):].strip()
                          + ";SSL Mode=VerifyFull;Root Certificate=/run/craftos/ca/postgres-ca.crt\n")
            file.write_text(connection, encoding="ascii")
            private_file(file, 4096, exact_mode=True)
        self.runtime = path / "host-runtime.conn"
        self.migration = path / "host-migration.conn"

    def resource_label(self, value):
        labels = value.get("labels", value.get("Labels", {}))
        return isinstance(labels, dict) and labels.get("org.craftos.db-lifecycle-qa") == self.token

    def unique(self, kind, name):
        engine([kind, "exists", name], "new run-owned resource", expected=1)

    def prepare(self):
        for kind, name in (("network", self.net), ("volume", self.data), ("volume", self.keys)):
            self.unique(kind, name)
        engine(["network", "create", "--driver", "bridge", "--internal", "--label", self.label, self.net],
               "new internal QA network")
        config = inspect("network", self.net)
        require(self.resource_label(config) and config.get("name") == self.net
                and re.fullmatch(r"[a-f0-9]{64}", config["id"]), "exact owned network identity")
        self.network = config["id"]
        require(config.get("internal") is True and config.get("dns_enabled") is True
                and config.get("ipv6_enabled") is False and config.get("driver") == "bridge",
                "actual internal IPv4 DNS bridge")
        for name in (self.data, self.keys):
            engine(["volume", "create", "--label", self.label, name], "new labeled persistent volume")
            observed = inspect("volume", name)
            require(self.resource_label(observed) and observed["Name"] == name, "owned persistent volume")
            self.volumes[name] = self.volume_identity(observed)

    @staticmethod
    def volume_identity(value):
        return (value["Name"], value["CreatedAt"], value["Mountpoint"])

    def options(self, name, uid, gid, network):
        return ["--name", name, "--label", self.label, "--pull", "never",
                "--userns", f"keep-id:uid={uid},gid={gid}", "--user", f"{uid}:{gid}",
                "--cap-drop=ALL", "--security-opt=no-new-privileges",
                "--network", network, "--http-proxy=false", "--image-volume", "ignore"]

    def bind(self, path, target):
        private_file(path, 16384, exact_mode=True)
        return ["--volume", f"{path}:{target}:ro,Z"]

    def create(self, suffix, options, image, command=()):
        name = self.prefix + "-" + suffix
        self.unique("container", name)
        created = engine(["create", *options, image, *command], "create " + suffix).decode().strip()
        require(re.fullmatch(r"[a-f0-9]{64}", created), "exact new container ID")
        self.containers[name] = created
        actual = inspect("container", created)
        require(actual["Id"] == created and actual["Name"] == name
                and self.resource_label(actual["Config"]) and image_id(actual["Image"]) == image
                and not actual["HostConfig"]["Privileged"], "owned unprivileged container identity")
        expected = {}
        for i, option in enumerate(options):
            if option == "--volume":
                source, target, mode = options[i + 1].split(":")
                require(target not in expected, "unique fixed mount target")
                expected[target] = ("bind" if source.startswith("/") else "volume", source, mode.startswith("rw"))
        observed = {}
        for entry in actual["Mounts"]:
            if entry["Type"] == "tmpfs" and entry["Destination"] == "/tmp" and "--tmpfs" in options:
                continue
            target = entry["Destination"]
            require(target not in observed, "unique actual mount target")
            observed[target] = (entry["Type"], entry["Source"] if entry["Type"] == "bind" else entry["Name"], entry["RW"])
        require(observed == expected, "exact per-service mounted file and volume boundary")
        return created

    def remove(self, instance):
        name = next((name for name, value in self.containers.items() if value == instance), None)
        require(name is not None, "cleanup container owned by this run")
        actual = inspect("container", instance)
        require(actual["Id"] == instance and actual["Name"] == name and self.resource_label(actual["Config"]),
                "cleanup exact labeled container")
        if actual["State"]["Running"]:
            engine(["stop", "-t", "10", instance], "stop owned container", timeout=20)
        engine(["rm", instance], "remove owned stopped container", timeout=20)
        del self.containers[name]

    def cleanup(self):
        failed = False
        for instance in tuple(reversed(tuple(self.containers.values()))):
            try:
                self.remove(instance)
            except Exception:
                failed = True
        for name in reversed(tuple(self.volumes)):
            try:
                actual = inspect("volume", name)
                require(self.resource_label(actual) and self.volume_identity(actual) == self.volumes[name], "cleanup exact labeled volume")
                engine(["volume", "rm", name], "remove owned QA volume", timeout=20)
                del self.volumes[name]
            except Exception:
                failed = True
        if self.network:
            try:
                actual = inspect("network", self.net)
                require(self.resource_label(actual) and actual["id"] == self.network, "cleanup exact labeled network")
                engine(["network", "rm", self.net], "remove owned QA network", timeout=20)
                self.network = None
            except Exception:
                failed = True
        require(not failed, "exact owned QA resource cleanup")

    def boundary(self, instance, published):
        actual = inspect("container", instance)
        require(actual["Id"] == instance and self.resource_label(actual["Config"])
                and actual["State"]["Running"] and set(actual["NetworkSettings"]["Networks"]) == {self.net},
                "exact one internal container network")
        # Observe only the actual owned running synthetic container namespace.
        # No external traffic or host/network configuration changes.
        pid = actual["State"]["Pid"]
        require(isinstance(pid, int) and pid > 0, "owned running container PID")
        route_data = Path(f"/proc/{pid}/net/route").read_text(encoding="ascii")
        routes = route_data.splitlines()
        require(len(route_data) <= 65536 and len(routes) > 1 and
                all(len(line.split()) >= 2 and line.split()[1] != "00000000" for line in routes[1:]),
                "internal network without default IPv4 route")
        again = inspect("container", instance)
        require(again["Id"] == instance and again["State"]["Pid"] == pid and again["State"]["Running"]
                and set(again["NetworkSettings"]["Networks"]) == {self.net}, "running network identity unchanged")
        ports = engine(["port", instance], "actual port binding").decode().splitlines()
        if not published:
            require(not ports, "no database host ports")
            return None
        require(len(ports) == 1, "sole Host published port")
        match = re.fullmatch(r"8443/tcp -> 127\.0\.0\.1:([0-9]{1,5})", ports[0])
        require(match and 1024 <= int(match.group(1)) <= 65535, "actual loopback-only HTTPS bind")
        return int(match.group(1))

    def postgres(self, fresh):
        suffix = "pg-initial" if fresh else "pg-restart"
        name = self.prefix + "-" + suffix
        options = self.options(name, self.uid, self.gid, self.net)
        options += ["--network-alias", "postgres", "--volume", self.data + ":/var/lib/postgresql:rw",
                    "-e", "POSTGRES_DB=craftos", "-e", "POSTGRES_USER=postgres",
                    "-e", "PGDATA=/var/lib/postgresql/18/docker",
                    "-e", "POSTGRES_INITDB_ARGS=--auth-host=scram-sha-256 --auth-local=peer"]
        options += self.bind(self.db_cert, "/run/craftos/postgres/server.crt")
        options += self.bind(self.db_key, "/run/craftos/postgres/server.key")
        options += self.bind(self.hba, "/run/craftos/postgres/pg_hba.conf")
        if fresh:
            options += self.bind(self.admin, "/run/craftos/db-bootstrap/postgres-password")
            options += ["-e", "POSTGRES_PASSWORD_FILE=/run/craftos/db-bootstrap/postgres-password"]
        self.db = self.create(suffix, options, self.pg, [
            "postgres", "-c", "listen_addresses=*", "-c", "ssl=on",
            "-c", "ssl_cert_file=/run/craftos/postgres/server.crt",
            "-c", "ssl_key_file=/run/craftos/postgres/server.key",
            "-c", "hba_file=/run/craftos/postgres/pg_hba.conf",
        ])
        engine(["start", self.db], "start persistent PostgreSQL")
        self.boundary(self.db, False)
        deadline = time.monotonic() + 90
        while time.monotonic() < deadline:
            try:
                if self.sql("SELECT current_setting('server_version_num')||'|'||current_setting('ssl')||'|'||current_setting('listen_addresses');") == "180007|on|*":
                    break
            except Exception:
                pass
            time.sleep(1)
        else:
            raise QaError("actual PG18.7 TLS startup")
        if fresh:
            run([*self.db_command(), "psql", "-X", "-q", "-w", "--single-transaction", "-v", "ON_ERROR_STOP=1",
                 "-U", "postgres", "-d", "craftos", "-f", "-"], "unchanged existing role bootstrap", data=self.provision)
        else:
            mounts = {entry["Destination"] for entry in inspect("container", self.db)["Mounts"]}
            require("/run/craftos/db-bootstrap/postgres-password" not in mounts, "restart without DB initialization secret")

    def db_command(self):
        require(self.db is not None, "owned PostgreSQL required")
        return [*PODMAN, "exec", "-i", "--user", "postgres", self.db]

    def sql(self, text):
        return recovery.sql(self.db_command(), text)

    def one_shot(self, suffix, options, image, command, expected=0):
        instance = self.create(suffix, options, image, command)
        try:
            result = engine(["start", "--attach", instance], "actual " + suffix, expected=expected, timeout=180)
            actual = inspect("container", instance)
            require(actual["State"]["ExitCode"] == expected, "actual one-shot container exit")
            if "--network" in options and options[options.index("--network") + 1] == self.net:
                require(set(actual["NetworkSettings"]["Networks"]) == {self.net}, "one-shot internal network only")
            return result
        finally:
            self.remove(instance)

    def migrate(self, suffix, bad_ca=False):
        name = self.prefix + "-" + suffix
        options = self.options(name, 1654, 1654, self.net)
        options += ["--read-only", "--read-only-tmpfs=false", "--tmpfs", "/tmp:rw,nosuid,nodev,size=128m,mode=1777",
                    "-e", "CRAFTOS_DB_MIGRATION_FILE=/run/craftos/migrator/migration.conn"]
        options += self.bind(self.migration, "/run/craftos/migrator/migration.conn")
        options += self.bind(self.web_ca if bad_ca else self.db_ca, "/run/craftos/ca/postgres-ca.crt")
        self.one_shot(suffix, options, self.backend, ["/app/migrator/CraftOS.Host.Migrator.dll"],
                      expected=1 if bad_ca else 0)

    def unmigrated_catalog(self):
        # Same already authorized fresh-DB local peer session. Compare
        # exact business-schema identities and all pg_class objects,
        # including tables, indexes, sequences and EF history relations.
        # Neither the catalog rows nor their digest are output.
        schemas = ", ".join("'" + schema + "'" for schema in recovery.SCHEMAS)
        catalog = self.sql(f"""
            SELECT jsonb_build_object(
                'schemas', COALESCE((
                    SELECT jsonb_agg(jsonb_build_array(n.nspname, n.oid, n.nspowner)
                                     ORDER BY n.nspname, n.oid)
                    FROM pg_catalog.pg_namespace n WHERE n.nspname IN ({schemas})
                ), '[]'::jsonb),
                'relations', COALESCE((
                    SELECT jsonb_agg(jsonb_build_array(n.nspname, c.relname, c.oid, c.relkind,
                                                       c.relpersistence, c.relowner, c.relfilenode)
                                     ORDER BY n.nspname, c.relname, c.oid)
                    FROM pg_catalog.pg_class c
                    JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
                    WHERE n.nspname IN ({schemas})
                ), '[]'::jsonb)
            )::text;
        """)
        observed = json.loads(catalog)
        require(len(observed["schemas"]) == len(recovery.SCHEMAS)
                and {item[0] for item in observed["schemas"]} == set(recovery.SCHEMAS)
                and observed["relations"] == [], "fresh business schema catalog empty")
        return catalog, hashlib.sha256(catalog.encode("utf-8")).hexdigest()

    def fingerprints(self):
        db = self.db_command()
        return recovery.fingerprints(db, recovery.tables(db))

    def no_accounts(self):
        require(self.sql("SELECT count(*) FROM identity.account; SELECT count(*) FROM tenancy.tenant;") == "0\n0",
                "no account or tenant seeded by lifecycle QA")

    def start_host(self, suffix):
        name = self.prefix + "-" + suffix
        options = self.options(name, 1654, 1654, self.net)
        options += ["--read-only", "--read-only-tmpfs=false", "--tmpfs", "/tmp:rw,nosuid,nodev,size=128m,mode=1777",
                    "--publish", "127.0.0.1::8443",
                    "--volume", self.keys + ":/run/craftos/host/identity-keys:rw",
                    "-e", "ASPNETCORE_ENVIRONMENT=Production", "-e", "DOTNET_ENVIRONMENT=Production",
                    "-e", "ASPNETCORE_URLS=https://0.0.0.0:8443",
                    "-e", "CRAFTOS_DB_RUNTIME_FILE=/run/craftos/host/runtime.conn",
                    "-e", "ASPNETCORE_Kestrel__Certificates__Default__Path=/run/craftos/host/https.crt",
                    "-e", "ASPNETCORE_Kestrel__Certificates__Default__KeyPath=/run/craftos/host/https.key"]
        for file, target in ((self.runtime, "/run/craftos/host/runtime.conn"),
                             (self.db_ca, "/run/craftos/ca/postgres-ca.crt"),
                             (self.web_cert, "/run/craftos/host/https.crt"),
                             (self.web_key, "/run/craftos/host/https.key")):
            options += self.bind(file, target)
        self.web = self.create(suffix, options, self.backend)
        engine(["start", self.web], "start actual Production Host")
        port = self.boundary(self.web, True)
        curl = ["curl", "-q", "--proto", "=https", "--noproxy", "*", "--cacert", str(self.web_ca),
                "--capath", str(self.empty_ca_path), "--resolve", f"craftos.test:{port}:127.0.0.1", "--silent", "--show-error", "--fail", "--max-time", "3"]
        origin = f"https://craftos.test:{port}"
        deadline = time.monotonic() + 90
        while time.monotonic() < deadline:
            try:
                if run([*curl, origin + "/health/ready"], "actual HTTPS readiness", timeout=5) == b"Healthy":
                    break
            except QaError:
                pass
            time.sleep(1)
        else:
            raise QaError("actual Production Host HTTPS readiness")
        require(json.loads(run([*curl, origin + "/api/v1/system/info"], "actual HTTPS system info", timeout=5)) ==
                {"product": "CraftOS", "apiVersion": "v1"}, "actual HTTPS system info")
        require(self.sql("""SELECT count(*) > 0 AND bool_and(s.ssl)
          FROM pg_stat_activity a JOIN pg_stat_ssl s USING (pid)
          WHERE a.usename = 'craftos_host_runtime';""") == "t", "actual pooled runtime connections use TLS")
        self.no_accounts()

    def stop_host(self):
        self.remove(self.web)
        self.web = None

    def stop_postgres(self):
        self.remove(self.db)
        self.db = None

    def key_fingerprint(self, suffix):
        # The existing generated test key XML stays private. A no-network,
        # exact read-only volume probe runs as the same mapped UID; no bytes
        # or filenames are reported, only equality in the lifecycle.
        name = self.prefix + "-" + suffix
        options = self.options(name, 1654, 1654, "none")
        options += ["--read-only", "--read-only-tmpfs=false", "--tmpfs", "/tmp:rw,nosuid,nodev,size=128m,mode=1777",
                    "--volume", self.keys + ":/keys:ro", "--entrypoint", "bash"]
        data = self.one_shot(suffix, options, self.pg, ["-euo", "pipefail", "-c",
            "test -z \"$(find /keys -mindepth 1 -maxdepth 1 \\( ! -type f -o ! -name 'key-*.xml' \\) -print -quit)\"; "
            "find /keys -maxdepth 1 -type f -name 'key-*.xml' -print0 | sort -z | xargs -0 -r sha256sum"])
        lines = data.decode().splitlines()
        require(0 < len(lines) <= 64 and all(re.fullmatch(r"[a-f0-9]{64}  /keys/key-[a-f0-9-]{36}\.xml", line) for line in lines),
                "actual persisted identity keyring")
        return lines


def probe_pg_identity(pg):
    # One explicitly labeled, network-none identity probe on pinned local PG.
    token = uuid.uuid4().hex
    name = "craftos-db-qa-" + token + "-identity-probe"
    label = "org.craftos.db-lifecycle-qa=" + token
    engine(["container", "exists", name], "new identity probe", expected=1)
    instance = engine(["create", "--name", name, "--label", label, "--pull", "never",
                       "--network", "none", "--user", "postgres", "--cap-drop=ALL",
                       "--security-opt=no-new-privileges", "--http-proxy=false", "--image-volume", "ignore", "--entrypoint", "sh",
                       pg, "-ec", "id -u; id -g"], "create pinned PostgreSQL identity probe").decode().strip()
    require(re.fullmatch(r"[a-f0-9]{64}", instance), "exact identity probe ID")
    try:
        actual = inspect("container", instance)
        require(actual["Id"] == instance and actual["Name"] == name
                and actual["Config"]["Labels"]["org.craftos.db-lifecycle-qa"] == token
                and image_id(actual["Image"]) == pg and not actual["HostConfig"]["Privileged"],
                "owned non-network identity probe")
        numbers = engine(["start", "--attach", instance], "pinned PostgreSQL identity").decode().splitlines()
        require(len(numbers) == 2 and all(re.fullmatch(r"[0-9]{1,5}", number) for number in numbers),
                "actual PostgreSQL UID and GID")
        uid, gid = map(int, numbers)
        require(0 < uid < 65536 and 0 < gid < 65536, "nonroot PostgreSQL identity")
        return uid, gid
    finally:
        actual = inspect("container", instance)
        require(actual["Id"] == instance and actual["Name"] == name
                and actual["Config"]["Labels"]["org.craftos.db-lifecycle-qa"] == token,
                "cleanup exact identity probe")
        if actual["State"]["Running"]:
            engine(["stop", "-t", "10", instance], "stop owned identity probe", timeout=20)
        engine(["rm", instance], "remove owned identity probe", timeout=20)


def check_run(root, revision, backend):
    private_directory(root)
    require(platform.system() == "Linux" and platform.machine() == "x86_64" and os.geteuid() != 0
            and REVISION.fullmatch(revision), "Linux amd64 nonroot exact revision")
    backend = image_id(backend)
    require(engine(["info", "--format", "{{.Host.Security.Rootless}} {{.Host.NetworkBackend}} {{.Host.ServiceIsRemote}}"],
                   "existing rootless Netavark").decode().strip() == "true netavark false",
            "existing local rootless Netavark required")
    verify_backend(root, revision, backend)
    pg = image_id(inspect("image", PG_IMAGE)["Id"])
    uid, gid = probe_pg_identity(pg)
    with tempfile.TemporaryDirectory(prefix="db-lifecycle-", dir=root) as work:
        source = Site(Path(work) / "source", backend, pg, uid, gid)
        target = None
        try:
            source.prepare()
            source.postgres(True)
            require(source.sql("SELECT to_regclass('craftos_host.capability') IS NULL;") == "t", "new empty schema")
            before_bad_ca = source.unmigrated_catalog()
            source.migrate("wrong-ca", bad_ca=True)
            require(source.sql("SELECT to_regclass('craftos_host.capability') IS NULL;") == "t", "wrong CA did not migrate")
            require(source.unmigrated_catalog() == before_bad_ca, "wrong CA left exact unmigrated catalog unchanged")
            source.migrate("migrator-first")
            initial = source.fingerprints()
            source.migrate("migrator-repeat")
            require(source.fingerprints() == initial, "repeat migration preserved database")
            source.start_host("host-first")
            print("Actual verified PostgreSQL TLS, wrong CA denial, repeat migration and direct HTTPS readiness passed.")
            source.stop_host()
            keys = source.key_fingerprint("keys-first")
            source.stop_postgres()
            source.postgres(False)
            require(source.fingerprints() == initial, "database persisted across stop and recreate")
            source.start_host("host-restart")
            source.stop_host()
            require(source.key_fingerprint("keys-restart") == keys and source.fingerprints() == initial,
                    "Host keyring and database persisted across restart")
            print("Actual same-volume PostgreSQL/Host recreation and identity keyring equality passed.")

            # Exact documented DB-only component of recovery.capture/drill:
            # no encrypted-vault/S3/tenant-anchor or full recovery claim.
            db = source.db_command()
            tables = recovery.tables(db)
            with recovery.barrier(db, tables):
                rows = recovery.fingerprints(db, tables)
                dump = recovery.command([*db, "pg_dump", "-Fc", "--lock-wait-timeout=5000", "-w", "-U", "postgres",
                                         "-d", "craftos", *["--schema=" + schema for schema in recovery.SCHEMAS]])
                require(dump.startswith(b"PGDMP") and len(dump) <= 64 * 1024**2 and recovery.tables(db) == tables,
                        "bounded DB-only PostgreSQL backup")
            require(rows == initial, "backup fingerprint matches persisted database")
            backup = source.root / "database.dump"
            write_private(backup, dump)
            checksum = hashlib.sha256(dump).hexdigest()
            target = Site(Path(work) / "restored", backend, pg, uid, gid)
            require(target.net != source.net and target.data != source.data and target.keys != source.keys,
                    "distinct isolated restore target resources")
            target.prepare()
            target.postgres(True)
            require(target.sql("SELECT to_regclass('craftos_host.capability') IS NULL;") == "t", "fresh isolated restore target")
            # RESTRICT is the original recovery drill guard; new run-owned
            # target only; cannot delete populated schemas.
            target.sql("BEGIN; DROP SCHEMA " + ", ".join(recovery.SCHEMAS) + " RESTRICT; COMMIT;")
            supplied = backup.read_bytes()
            require(hashlib.sha256(supplied).hexdigest() == checksum, "DB-only backup bytes unchanged")
            recovery.command([*target.db_command(), "pg_restore", "-w", "-U", "postgres", "-d", "craftos",
                              "--single-transaction", "--exit-on-error"], data=supplied)
            require(target.fingerprints() == rows, "separate restored DB exact fingerprints")
            target.start_host("host-restored")
            target.stop_host()
            require(source.fingerprints() == initial and target.fingerprints() == rows,
                    "source and separate restored DB remain equal")
            print("Actual DB-only pg_dump/pg_restore into separate isolated target, equality and HTTPS readiness passed; not encrypted full recovery.")
        finally:
            try:
                if target is not None:
                    target.cleanup()
            finally:
                source.cleanup()
    print("Run-owned synthetic lifecycle cleanup passed. No admin, installation or production approval.")


def main():
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--root", type=Path, required=True)
    parser.add_argument("--revision", required=True)
    parser.add_argument("--backend-id", required=True)
    args = parser.parse_args()
    try:
        # Workflow fixes the QA root and explicit local anonymous profile.
        runner_temp = os.environ.get("RUNNER_TEMP", "")
        require(bool(runner_temp) and args.root == Path(runner_temp) / "craftos-installer-db-lifecycle-qa"
                and args.revision == os.environ.get("GITHUB_SHA"),
                "exact isolated QA root and revision")
        require(os.umask(0o077) == 0o077, "private QA umask")
        def interrupted(_signum, _frame):
            raise QaError("interrupted synthetic run")
        signal.signal(signal.SIGTERM, interrupted)
        signal.signal(signal.SIGINT, interrupted)
        check_run(args.root, args.revision, args.backend_id)
    except QaError as error:
        print("DB lifecycle QA failed at fixed stage: " + str(error), file=sys.stderr)
        return 1
    except Exception:
        print("DB lifecycle QA failed: local operation or evidence invalid.", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())

#!/usr/bin/env python3
"""Private bridge HTTPS QA on existing non-rootless Docker. No host ingress or installation."""
import base64
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import time
import tempfile
import uuid
import signal
import platform
import argparse
import tarfile

import installer_db_lifecycle_qa as q
import installer_artifact_preflight as pre
import installer_docker_archive as projection
import installer_docker_private_https as https
from installer_docker_lifecycle_diagnostics import Diagnostic

require, run, image_id, QaError = q.require, q.run, q.image_id, q.QaError
recovery, write_private = q.recovery, q.write_private
DIAG = Diagnostic()
PG_HBA_NAME = "pg-hba.conf"


class Docker:
    def __init__(self, root):
        self.env = pre.clean_env(root / "engine")
        self.endpoint, self.version, rootless, self.stamp, self.daemon = pre.docker_identity(self.env)
        require(not rootless, "existing non-rootless local Docker daemon")
        self.cli = ["docker", "--host", "unix://" + str(self.endpoint)]
        # Never change daemon settings, including user namespace configuration.
        options = json.loads(self.call(["info", "--format", "{{json .SecurityOptions}}"], "daemon security"))
        require(not any("name=userns" in item.split(",") for item in options), "existing ordinary Docker UID mapping")

    def guard(self):
        require(pre.socket_stamp(self.endpoint) == self.stamp, "exact local Docker socket")

    def call(self, args, stage, *, data=None, stream=None, expected=0, timeout=90):
        self.guard()
        require(data is None or stream is None, "single Docker input source")
        result = subprocess.run([*self.cli, *args], input=data, stdin=stream, capture_output=True, timeout=timeout, env=self.env)
        self.guard()
        require(result.returncode == expected, stage)
        return result.stdout

    def identity(self):
        require(self.call(["info", "--format", "{{.ID}}"], "daemon identity").decode().strip() == self.daemon,
                "same local Docker daemon")

    def inspect(self, kind, value):
        data = json.loads(self.call([kind, "inspect", value], "Docker resource inspect"))
        require(isinstance(data, list) and len(data) == 1, "unique Docker resource")
        return data[0]

    def absent(self, kind, value):
        self.guard()
        result = subprocess.run([*self.cli, kind, "inspect", value], capture_output=True, env=self.env, timeout=15)
        self.guard()
        # A transport/permission failure is not absence.
        errors = {"container": "No such container", "volume": "no such volume",
                  "network": "network " + value + " not found", "image": "No such image"}
        require(result.returncode == 1 and result.stdout.strip() in (b"", b"[]")
                and errors[kind] in result.stderr.decode(errors="strict"), "new Docker resource absent")


class DockerSite(q.Site):
    def __init__(self, path, backend, pg, pg_uid, pg_gid, docker, diagnostic_site):
        super().__init__(path, backend, pg, pg_uid, pg_gid)
        self.https_digests = tuple(hashlib.sha256(path.read_bytes()).digest() for path in (self.web_ca, self.web_cert))
        self.docker = docker
        self.diagnostic_site = diagnostic_site
        self.secrets = {role: self.prefix + "-" + role for role in
                        ("pg-secrets", "pg-init", "host-secrets", "migrator-secrets", "wrong-ca-secrets")}

    def e(self, args, stage, **kwargs):
        return self.docker.call(args, stage, **kwargs)

    def options(self, name, uid, gid, network):
        return ["--name", name, "--label", self.label, "--pull", "never",
                "--user", f"{uid}:{gid}", "--cap-drop", "ALL",
                "--security-opt", "no-new-privileges", "--network", network,
                "--log-driver", "none"]

    def tmp_pg(self):
        return ["--tmpfs", f"/var/lib/postgresql:rw,noexec,nosuid,nodev,size=16m,mode=0700,uid={self.uid},gid={self.gid}"]

    def mount(self, volume, target, ro=False, seed=False):
        require(volume in self.volumes, "exact owned mount")
        return ["--mount", f"type=volume,source={volume},target={target}"
                + ("" if seed else ",volume-nocopy") + (",readonly" if ro else "")]

    def create(self, suffix, options, image, command=()):
        name = self.prefix + "-" + suffix
        self.docker.absent("container", name)
        require("--publish" not in options and "--publish-all" not in options, "private QA only")
        instance = self.e(["create", *options, image, *command], "create " + suffix).decode().strip()
        require(re.fullmatch(r"[a-f0-9]{64}", instance), "exact new Docker container ID")
        self.containers[name] = instance
        actual = self.docker.inspect("container", instance)
        host = actual["HostConfig"]
        require(actual["Id"] == instance and actual["Name"] == "/" + name
                and self.resource_label(actual["Config"]) and image_id(actual["Image"]) == image
                and actual["Config"]["User"] == options[options.index("--user") + 1]
                and host["Privileged"] is False and host["CapDrop"] == ["ALL"]
                and not host.get("CapAdd") and "no-new-privileges" in host["SecurityOpt"]
                and host["NetworkMode"] == options[options.index("--network") + 1]
                and host["LogConfig"]["Type"] == "none"
                and host["ReadonlyRootfs"] == ("--read-only" in options)
                and actual["State"]["Status"] == "created", "exact unprivileged created Docker container")
        expected, tmpfs, no_copy = {}, {}, {}
        for i, option in enumerate(options):
            if option == "--mount":
                fields = dict(item.split("=", 1) for item in options[i+1].split(",") if "=" in item)
                require(fields["target"] not in expected, "unique fixed mount target")
                expected[fields["target"]] = (fields["source"], "readonly" not in options[i+1].split(","))
                no_copy[fields["target"]] = "volume-nocopy" in options[i+1].split(",")
            elif option == "--tmpfs":
                target, flags = options[i+1].split(":", 1)
                tmpfs[target] = flags
        observed = {}
        for entry in actual["Mounts"]:
            if entry["Type"] == "tmpfs" and entry["Destination"] in tmpfs:
                continue
            require(entry["Type"] == "volume" and entry["Destination"] not in observed, "only exact named volumes")
            observed[entry["Destination"]] = (entry["Name"], entry["RW"])
        actual_copy = {entry["Target"]: bool((entry.get("VolumeOptions") or {}).get("NoCopy"))
                       for entry in (host.get("Mounts") or []) if entry["Type"] == "volume"}
        require(observed == expected and actual_copy == no_copy and (host.get("Tmpfs") or {}) == tmpfs,
                "exact per-service mounted volume boundary")
        require(not host.get("PortBindings") and host["PublishAllPorts"] is False, "no configured host ports")
        return instance

    def remove(self, instance):
        name = next((name for name, value in self.containers.items() if value == instance), None)
        require(name is not None, "cleanup Docker container owned")
        actual = self.docker.inspect("container", instance)
        require(actual["Id"] == instance and actual["Name"] == "/" + name and self.resource_label(actual["Config"]),
                "cleanup exact labeled Docker container")
        if actual["State"]["Running"]:
            self.e(["stop", "-t", "10", instance], "stop owned Docker container", timeout=20)
        self.e(["rm", instance], "remove owned Docker container", timeout=20)
        self.docker.absent("container", instance)
        del self.containers[name]

    def cleanup(self):
        self.docker.identity()
        failed = False
        for instance in tuple(reversed(tuple(self.containers.values()))):
            try:
                self.remove(instance)
            except Exception:
                failed = True
        for name in reversed(tuple(self.volumes)):
            try:
                actual = self.docker.inspect("volume", name)
                require(self.resource_label(actual) and self.volume_identity(actual) == self.volumes[name],
                        "cleanup exact labeled Docker volume")
                self.e(["volume", "rm", name], "remove owned Docker volume", timeout=20)
                self.docker.absent("volume", name)
                del self.volumes[name]
            except Exception:
                failed = True
        if self.network:
            try:
                actual = self.docker.inspect("network", self.network)
                require(self.resource_label(actual) and actual["Id"] == self.network and actual["Name"] == self.net,
                        "cleanup exact labeled Docker network")
                self.e(["network", "rm", self.network], "remove owned Docker network", timeout=20)
                self.docker.absent("network", self.network)
                self.network = None
            except Exception:
                failed = True
        require(not failed, "exact owned QA resource cleanup")

    def one_shot(self, suffix, options, image, command, expected=0, data=None):
        instance = self.create(suffix, options + (["-i"] if data is not None else []), image, command)
        try:
            with DIAG.phase(DIAG.current):
                result = self.e(["start", "--attach", *(["--interactive"] if data is not None else []), instance],
                                "actual " + suffix, expected=expected, timeout=180, data=data)
                actual = self.docker.inspect("container", instance)
                require(actual["State"]["Status"] == "exited" and actual["State"]["ExitCode"] == expected,
                        "actual one-shot Docker exit")
                if options[options.index("--network")+1] == self.net:
                    require(set(actual["NetworkSettings"]["Networks"]) == {self.net}, "one-shot internal network only")
                return result
        finally:
            with DIAG.cleanup("ONE_SHOT_CONTAINER"):
                self.remove(instance)

    def volume(self, name, suffix, owner, mode, image, target, files, subdir=False):
        self.docker.absent("volume", name)
        require(self.e(["volume", "create", "--driver", "local", "--label", self.label, name],
                       "new labeled Docker volume").decode().strip() == name, "exact volume name")
        actual = self.docker.inspect("volume", name)
        require(self.resource_label(actual) and actual["Name"] == name and actual["Driver"] == "local"
                and actual["Scope"] == "local" and not actual.get("Options"), "exact local volume")
        self.volumes[name] = self.volume_identity(actual)
        uid, gid = owner
        # Standard Docker create-time copy-up only; no running root helper.
        seed = self.options(self.prefix + "-seed-" + suffix, uid, gid, "none")
        seed += self.mount(name, target, seed=True)
        if image == self.pg and target != "/var/lib/postgresql":
            seed += self.tmp_pg()
        instance = self.create("seed-" + suffix, seed, image)
        with DIAG.cleanup("SEED_CONTAINER"):
            self.remove(instance)
        # Actual nonroot owner, exact initial metadata and empty content. If
        # copy-up behavior or image metadata differs, stop rather than repair.
        options = self.options(self.prefix + "-seal-" + suffix, uid, gid, "none")
        options += ["--read-only", *self.tmp_pg(), *self.mount(name, "/qa"), "--entrypoint", "bash"]
        script = [
            f'test "$(id -u):$(id -g)" = "{uid}:{gid}"',
            f'test "$(stat -c "%u:%g:%a" /qa)" = "{uid}:{gid}:{mode}"',
            'test -z "$(find /qa -mindepth 1 -maxdepth 1 -print -quit)"',
            'chmod 00700 /qa',
            f'test "$(stat -c "%u:%g:%a" /qa)" = "{uid}:{gid}:700"',
            'umask 077; set -o noclobber',
        ]
        for filename, blob in files.items():
            require(re.fullmatch(r"[a-z][a-z0-9.-]{1,39}", filename) and 0 < len(blob) <= 16384, "fixed secret stream file")
            script += [f'IFS= read -r line; printf "%s" "$line" | base64 --decode > /qa/{filename}',
                       f'test -f /qa/{filename} && test ! -L /qa/{filename} && test -s /qa/{filename}',
                       f'test "$(stat -c "%u:%g:%a:%h" /qa/{filename})" = "{uid}:{gid}:600:1"']
        if subdir:
            script += ['mkdir -m 700 /qa/identity-keys']
        script += ['! IFS= read -r extra']
        data = b"".join(base64.b64encode(blob) + b"\n" for blob in files.values())
        self.one_shot("seal-" + suffix, options, self.pg, ["-euo", "pipefail", "-c", "; ".join(script)], data=data)

    def prepare(self):
        with DIAG.phase(self.diagnostic_site + "_BRIDGE"):
            self.docker.identity()
            self.docker.absent("network", self.net)
            self.network = self.e(["network", "create", "--driver", "bridge", "--internal", "--label", self.label, self.net],
                                  "new internal Docker network").decode().strip()
            require(re.fullmatch(r"[a-f0-9]{64}", self.network), "exact network ID")
            actual = self.docker.inspect("network", self.network)
            require(self.resource_label(actual) and actual["Id"] == self.network and actual["Name"] == self.net
                    and actual["Internal"] is True and actual["EnableIPv6"] is False and actual["Driver"] == "bridge",
                    "actual internal IPv4 Docker bridge")
            self.created_bridge = actual
        pgowner, appowner = (self.uid, self.gid), (1654, 1654)
        with DIAG.phase(self.diagnostic_site + "_DATA"):
            self.volume(self.data, "data", pgowner, "1777", self.pg, "/var/lib/postgresql", {})
        with DIAG.phase(self.diagnostic_site + "_KEYS"):
            self.volume(self.keys, "keys", appowner, "755", self.backend, "/home/app", {})
        with DIAG.phase(self.diagnostic_site + "_PG_SECRETS"):
            self.volume(self.secrets["pg-secrets"], "pg-secrets", pgowner, "3777", self.pg, "/run/postgresql",
                        {"server.crt": self.db_cert.read_bytes(), "server.key": self.db_key.read_bytes(), PG_HBA_NAME: self.hba.read_bytes()})
        with DIAG.phase(self.diagnostic_site + "_PG_INIT"):
            self.volume(self.secrets["pg-init"], "pg-init", pgowner, "3777", self.pg, "/run/postgresql",
                        {"postgres-password": self.admin.read_bytes()})
        def connection(path, role):
            return path.read_bytes().replace(b"/run/craftos/ca/", f"/run/craftos/{role}/".encode())
        with DIAG.phase(self.diagnostic_site + "_HOST_SECRETS"):
            self.volume(self.secrets["host-secrets"], "host-secrets", appowner, "755", self.backend, "/home/app",
                        {"runtime.conn": connection(self.runtime, "host"), "postgres-ca.crt": self.db_ca.read_bytes(),
                         "https.crt": self.web_cert.read_bytes(), "https.key": self.web_key.read_bytes()}, subdir=True)
        for role, ca in (("migrator-secrets", self.db_ca), ("wrong-ca-secrets", self.web_ca)):
            with DIAG.phase(self.diagnostic_site + ("_MIGRATOR_SECRETS" if role == "migrator-secrets" else "_WRONG_CA_SECRETS")):
                self.volume(self.secrets[role], role, appowner, "755", self.backend, "/home/app",
                            {"migration.conn": connection(self.migration, "migrator"), "postgres-ca.crt": ca.read_bytes()})

    def boundary(self, instance):
        self.docker.identity()
        actual = self.docker.inspect("container", instance)
        require(actual["Id"] == instance and self.resource_label(actual["Config"]) and actual["State"]["Running"]
                and set(actual["NetworkSettings"]["Networks"]) == {self.net}, "exact one internal Docker network")
        # Scoped nonroot probe shares only this owned synthetic namespace.
        options = self.options(self.prefix + "-route-probe", self.uid, self.gid, "container:" + instance)
        options += ["--read-only", *self.tmp_pg(), "--entrypoint", "cat"]
        data = self.one_shot("route-probe", options, self.pg, ["/proc/net/route"])
        require(len(data) <= 65536, "bounded route evidence")
        routes = data.decode("ascii").splitlines()
        require(len(routes) > 1 and all(len(line.split()) >= 2 and line.split()[1] != "00000000" for line in routes[1:]),
                "internal network without default IPv4 route")
        again = self.docker.inspect("container", instance)
        require(again["State"]["Running"] and again["State"]["Pid"] == actual["State"]["Pid"]
                and set(again["NetworkSettings"]["Networks"]) == {self.net}, "same running Docker network")
        ports = self.e(["port", instance], "actual Docker port binding").decode().splitlines()
        require(not ports and not again["HostConfig"].get("PortBindings")
                and again["HostConfig"]["PublishAllPorts"] is False, "no service host ports")
        return again["State"]["Pid"]

    def db_command(self):
        self.docker.guard()
        require(self.db is not None, "owned PostgreSQL required")
        return [*self.docker.cli, "exec", "-i", "--user", f"{self.uid}:{self.gid}", self.db]

    def sql(self, text):
        try:
            return super().sql(text)
        finally:
            self.docker.guard()

    def fingerprints(self):
        try:
            return super().fingerprints()
        finally:
            self.docker.guard()

    def postgres(self, fresh):
        suffix = "pg-initial" if fresh else "pg-restart"
        name = self.prefix + "-" + suffix
        options = self.options(name, self.uid, self.gid, self.net)
        options += ["--network-alias", "postgres", 
                    "-e", "POSTGRES_DB=craftos", "-e", "POSTGRES_USER=postgres",
                    "-e", "PGDATA=/var/lib/postgresql/18/docker",
                    "-e", "POSTGRES_INITDB_ARGS=--auth-host=scram-sha-256 --auth-local=peer"]
        options += self.mount(self.data, "/var/lib/postgresql")
        options += self.mount(self.secrets["pg-secrets"], "/run/craftos/postgres", ro=True)
        if fresh:
            options += self.mount(self.secrets["pg-init"], "/run/craftos/db-bootstrap", ro=True)
            options += ["-e", "POSTGRES_PASSWORD_FILE=/run/craftos/db-bootstrap/postgres-password"]
        self.db = self.create(suffix, options, self.pg, [
            "postgres", "-c", "listen_addresses=*", "-c", "ssl=on",
            "-c", "ssl_cert_file=/run/craftos/postgres/server.crt",
            "-c", "ssl_key_file=/run/craftos/postgres/server.key",
            "-c", f"hba_file=/run/craftos/postgres/{PG_HBA_NAME}",
        ])
        self.e(["start", self.db], "start persistent PostgreSQL")
        self.boundary(self.db)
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
            self.docker.guard()
        else:
            mounts = {entry["Destination"] for entry in self.docker.inspect("container", self.db)["Mounts"]}
            require("/run/craftos/db-bootstrap" not in mounts, "restart without DB initialization secret")

    def migrate(self, suffix, bad_ca=False):
        name = self.prefix + "-" + suffix
        options = self.options(name, 1654, 1654, self.net)
        options += ["--read-only", "--tmpfs", "/tmp:rw,nosuid,nodev,size=128m,mode=1777",
                    "-e", "CRAFTOS_DB_MIGRATION_FILE=/run/craftos/migrator/migration.conn"]
        options += self.mount(self.secrets["wrong-ca-secrets" if bad_ca else "migrator-secrets"], "/run/craftos/migrator", ro=True)
        self.one_shot(suffix, options, self.backend, ["/app/migrator/CraftOS.Host.Migrator.dll"],
                      expected=1 if bad_ca else 0)

    def start_host(self, suffix):
        name = self.prefix + "-" + suffix
        options = self.options(name, 1654, 1654, self.net)
        options += ["--read-only", "--tmpfs", "/tmp:rw,nosuid,nodev,size=128m,mode=1777",
                    "-e", "ASPNETCORE_ENVIRONMENT=Production", "-e", "DOTNET_ENVIRONMENT=Production",
                    "-e", "ASPNETCORE_URLS=https://0.0.0.0:8443",
                    "-e", "CRAFTOS_DB_RUNTIME_FILE=/run/craftos/host/runtime.conn",
                    "-e", "ASPNETCORE_Kestrel__Certificates__Default__Path=/run/craftos/host/https.crt",
                    "-e", "ASPNETCORE_Kestrel__Certificates__Default__KeyPath=/run/craftos/host/https.key"]
        options += self.mount(self.secrets["host-secrets"], "/run/craftos/host", ro=True)
        options += self.mount(self.keys, "/run/craftos/host/identity-keys")
        self.web = self.create(suffix, options, self.backend)
        self.e(["start", self.web], "start actual Production Host")
        phase = DIAG.current + "_PRIVATE_"
        with DIAG.phase(phase + "TARGET"):
            pid = self.boundary(self.web)
            client = https.PrivateHttps(self, name, pid)
        with DIAG.phase(phase + "READY"):
            deadline = time.monotonic() + 90
            while time.monotonic() < deadline:
                response = client.get(https.READY)
                if response is not None:
                    require(response == b"Healthy", "actual HTTPS readiness")
                    break
                time.sleep(1)
            else:
                raise QaError("actual Production Host HTTPS readiness")
        with DIAG.phase(phase + "INFO"):
            require(json.loads(client.get(https.INFO)) == {"product": "CraftOS", "apiVersion": "v1"},
                    "actual HTTPS system info")
        with DIAG.phase(phase + "RUNTIME"):
            require(self.sql("""SELECT count(*) > 0 AND bool_and(s.ssl)
              FROM pg_stat_activity a JOIN pg_stat_ssl s USING (pid)
              WHERE a.usename = 'craftos_host_runtime';""") == "t", "actual pooled runtime connections use TLS")
            self.no_accounts()

    def key_fingerprint(self, suffix):
        # The existing generated test key XML stays private. A no-network,
        # exact read-only volume probe runs as the same mapped UID; no bytes
        # or filenames are reported, only equality in the lifecycle.
        name = self.prefix + "-" + suffix
        options = self.options(name, 1654, 1654, "none")
        options += ["--read-only", "--tmpfs", "/tmp:rw,nosuid,nodev,size=128m,mode=1777",
                    *self.tmp_pg(), *self.mount(self.keys, "/keys", ro=True), "--entrypoint", "bash"]
        data = self.one_shot(suffix, options, self.pg, ["-euo", "pipefail", "-c",
            "test -z \"$(find /keys -mindepth 1 -maxdepth 1 \\( ! -type f -o ! -name 'key-*.xml' \\) -print -quit)\"; "
            "find /keys -maxdepth 1 -type f -name 'key-*.xml' -print0 | sort -z | xargs -0 -r sha256sum"])
        lines = data.decode().splitlines()
        require(0 < len(lines) <= 64 and all(re.fullmatch(r"[a-f0-9]{64}  /keys/key-[a-f0-9-]{36}\.xml", line) for line in lines),
                "actual persisted identity keyring")
        return lines


def pg_identity(docker, pg):
    token = uuid.uuid4().hex
    name = "craftos-db-qa-" + token + "-identity-probe"
    label = "org.craftos.db-lifecycle-qa=" + token
    docker.absent("container", name)
    instance = docker.call(["create", "--name", name, "--label", label, "--pull", "never",
                            "--network", "none", "--user", "postgres", "--cap-drop", "ALL",
                            "--security-opt", "no-new-privileges", "--log-driver", "none", "--read-only",
                            "--tmpfs", "/var/lib/postgresql:rw,noexec,nosuid,nodev,size=16m",
                            "--entrypoint", "sh", pg, "-ec", "id -u; id -g"], "create Docker identity probe").decode().strip()
    require(re.fullmatch(r"[a-f0-9]{64}", instance), "exact Docker identity probe ID")
    def checked():
        actual = docker.inspect("container", instance)
        require(actual["Id"] == instance and actual["Name"] == "/" + name
                and image_id(actual["Image"]) == pg and actual["Config"]["User"] == "postgres"
                and actual["Config"]["Labels"]["org.craftos.db-lifecycle-qa"] == token,
                "exact owned Docker identity probe")
        return actual
    try:
        with DIAG.phase("PG_NUMERIC_ID"):
            actual = checked()
            host = actual["HostConfig"]
            require(host["NetworkMode"] == "none" and host["Privileged"] is False
                    and host["CapDrop"] == ["ALL"] and not host.get("CapAdd") and host["ReadonlyRootfs"]
                    and "no-new-privileges" in host["SecurityOpt"]
                    and host["Tmpfs"] == {"/var/lib/postgresql": "rw,noexec,nosuid,nodev,size=16m"}
                    and all(item["Type"] == "tmpfs" and item["Destination"] == "/var/lib/postgresql"
                            for item in actual["Mounts"]), "nonroot Docker identity probe isolation")
            numbers = docker.call(["start", "--attach", instance], "actual PostgreSQL numeric UID/GID").decode().splitlines()
            require(len(numbers) == 2 and all(re.fullmatch(r"[0-9]{1,5}", value) for value in numbers)
                    and checked()["State"]["ExitCode"] == 0, "actual PostgreSQL UID/GID")
            uid, gid = map(int, numbers)
            require(0 < uid < 65536 and 0 < gid < 65536, "nonroot PostgreSQL numeric identity")
            return uid, gid
    finally:
        with DIAG.cleanup("PROBE_CONTAINER"):
            if checked()["State"]["Running"]:
                docker.call(["stop", "-t", "10", instance], "stop owned identity probe", timeout=20)
            docker.call(["rm", instance], "remove owned identity probe", timeout=20)
            docker.absent("container", instance)


def verify_derivative(path, expected, backend, revision, tag):
    q.private_file(path, 8 * 1024**3)
    require(q.sha_file(path) == expected, "exact producer Docker derivative SHA")
    with tarfile.open(path, "r:") as archive:
        entries = {}
        for member in archive:
            require(len(entries) < 512 and member.name not in entries and (member.isfile() or member.isdir())
                    and not member.name.startswith("/") and all(part not in ("", ".", "..") for part in member.name.split("/")),
                    "bounded own Docker derivative structure")
            entries[member.name] = member
        def read(name):
            item = entries.get(name)
            require(item is not None and item.isfile() and 0 < item.size <= 4 * 1024**2,
                    "bounded own Docker derivative metadata")
            with archive.extractfile(item) as stream:
                raw = stream.read(item.size + 1)
            require(len(raw) == item.size, "exact Docker derivative metadata length")
            return raw
        manifest = json.loads(read("manifest.json"))
        require(isinstance(manifest, list) and len(manifest) == 1 and manifest[0]["RepoTags"] == [tag],
                "exact single own Docker derivative tag")
        configname = manifest[0]["Config"]
        require(configname in (backend + ".json", "blobs/sha256/" + backend), "exact Docker config path")
        raw = read(configname)
        require(hashlib.sha256(raw).hexdigest() == backend, "exact OCI to Docker config identity")
        config = json.loads(raw)
        require(config["architecture"] == "amd64" and config["os"] == "linux"
                and config["config"]["Labels"]["org.opencontainers.image.revision"] == revision,
                "exact derivative revision and platform")
        layers = config["rootfs"]["diff_ids"]
        require(0 < len(layers) <= 64 and all(re.fullmatch(r"sha256:[a-f0-9]{64}", x) for x in layers)
                and len(manifest[0]["Layers"]) == len(layers)
                and len(set(manifest[0]["Layers"])) == len(layers)
                and all(layer in entries and entries[layer].isfile() for layer in manifest[0]["Layers"]),
                "exact derivative rootfs layer set")
    return layers


def check_run(root, revision, backend, expected):
    with DIAG.phase("OCI_CHECK"):
        q.private_directory(root)
        require(platform.system() == "Linux" and platform.machine() == "x86_64" and os.geteuid() != 0
                and q.REVISION.fullmatch(revision) and re.fullmatch(r"[a-f0-9]{64}", expected), "Linux amd64 nonroot exact revision")
        backend = image_id(backend)
        q.verify_backend(root, revision, backend)
    tag = "localhost/craftos-host:" + revision
    producer = root / "backend-docker.tar"
    derivative = root / "backend-docker-verified.tar"
    with DIAG.phase("PROJECTION_BUILD"):
        try:
            layers, verified_sha = projection.project(root, expected, backend, revision)
        except projection.ArchiveError as error:
            raise QaError(str(error)) from None
    # Retain the original strict no-links and exact config/tag guard on the
    # separately verified projection. The original producer is never loaded.
    with DIAG.phase("PROJECTION_CHECK"):
        require(verify_derivative(derivative, verified_sha, backend, revision, tag) == layers,
                "exact link-free Docker projection independent verification")
        print("Exact Podman legacy metadata and physical layer hashes verified; link-free Docker projection prepared.")
    with DIAG.phase("DOCKER_IDENTITY"):
        docker = Docker(root)
        docker.identity()
        require(docker.version == "28.0.4", "same Docker version as the internal bridge observation")
        docker.absent("image", tag)
        docker.absent("image", backend)
    loaded = False
    try:
        # Load the pinned, already verified regular input FD, never the
        # link-bearing producer path. No extraction by the QA harness.
        with DIAG.phase("DOCKER_LOAD"):
            verified, identity = projection.open_owned(derivative, exact=True)
            with verified:
                require(hashlib.file_digest(verified, "sha256").hexdigest() == verified_sha,
                        "exact link-free Docker load bytes")
                projection.still_owned(verified, derivative, identity)
                verified.seek(0)
                docker.call(["load"], "load exact owned Docker derivative", stream=verified, timeout=180)
                projection.still_owned(verified, derivative, identity)
        with DIAG.phase("BACKEND_IDENTITY"):
            actual = docker.inspect("image", tag)
            require(image_id(actual["Id"]) == backend and actual["Architecture"] == "amd64" and actual["Os"] == "linux"
                    and actual["Config"]["Labels"]["org.opencontainers.image.revision"] == revision
                    and actual["RootFS"]["Layers"] == layers and actual["RepoTags"] == [tag]
                    and q.sha_file(derivative) == verified_sha and q.sha_file(producer) == expected,
                    "exact loaded Docker image revision and rootfs")
            loaded = True
            print("Exact own OCI-to-Docker derivative loaded on existing non-rootless local Docker daemon.")
        # Pinned public synthetic PG only; no auth or daemon setup.
        with DIAG.phase("PG_REFERENCE"):
            try:
                actual_pg = docker.inspect("image", q.PG_IMAGE)
            except QaError:
                docker.absent("image", q.PG_IMAGE)
                docker.call(["pull", q.PG_IMAGE], "pinned synthetic PostgreSQL pull", timeout=240)
                actual_pg = docker.inspect("image", q.PG_IMAGE)
            # Moby emits familiar names for official Docker Hub image digests:
            # docker.io/library/postgres, library/postgres, or postgres. The
            # exact independently pinned digest is unchanged in all three.
            repo_digests = actual_pg.get("RepoDigests")
            require(isinstance(repo_digests, list) and all(isinstance(item, str) for item in repo_digests),
                    "pinned actual synthetic PostgreSQL digest metadata")
            full = q.PG_IMAGE
            library = q.PG_IMAGE.removeprefix("docker.io/")
            familiar = q.PG_IMAGE.removeprefix("docker.io/library/")
            require(familiar.startswith("postgres@sha256:"), "exact official PostgreSQL reference")
            digest_matches = full in repo_digests or library in repo_digests or familiar in repo_digests
            if not digest_matches:
                # No raw names or digest values: only whether the exact digest
                # was observed with a different, nonaccepted name.
                suffix = "@" + full.split("@", 1)[1]
                print("Pinned PostgreSQL digest under nonaccepted name: " +
                      ("yes" if any(item.endswith(suffix) for item in repo_digests) else "no"), flush=True)
            require(digest_matches, "pinned actual synthetic PostgreSQL digest")
            require(actual_pg["Architecture"] == "amd64" and actual_pg["Os"] == "linux",
                    "pinned actual synthetic PostgreSQL platform")
            pg = image_id(actual_pg["Id"])
        with DIAG.phase("PG_NUMERIC_ID"):
            uid, gid = pg_identity(docker, pg)
        lifecycle(root, revision, backend, docker, pg, uid, gid)
    finally:
        with DIAG.cleanup("EXACT_IMAGE"):
            docker.identity()
            if loaded:
                actual = docker.inspect("image", tag)
                require(image_id(actual["Id"]) == backend and actual["RepoTags"] == [tag], "cleanup exact owned Docker image")
                docker.call(["image", "rm", "--no-prune", tag], "remove exact owned Docker image", timeout=30)
                docker.absent("image", tag)
                docker.absent("image", backend)
            else:
                DIAG.refuse_cleanup("EXACT_IMAGE")
                print("No unidentified Docker image removed.", file=sys.stderr)
    print("Exact Docker synthetic resource and candidate cleanup passed.")


def lifecycle(root, revision, backend, docker, pg, uid, gid):
    with DIAG.phase("SOURCE_INIT"):
        temporary = tempfile.TemporaryDirectory(prefix="db-lifecycle-", dir=root)
    try:
        work = temporary.name
        with DIAG.phase("SOURCE_INIT"):
            source = DockerSite(Path(work) / "source", backend, pg, uid, gid, docker, "SOURCE")
        target = None
        try:
            with DIAG.phase("SOURCE_BRIDGE"):
                source.prepare()
            with DIAG.phase("SOURCE_PG_START"):
                source.postgres(True)
            with DIAG.phase("SOURCE_EMPTY_CATALOG"):
                require(source.sql("SELECT to_regclass('craftos_host.capability') IS NULL;") == "t", "new empty schema")
                before_bad_ca = source.unmigrated_catalog()
            with DIAG.phase("WRONG_CA"):
                source.migrate("wrong-ca", bad_ca=True)
                require(source.sql("SELECT to_regclass('craftos_host.capability') IS NULL;") == "t", "wrong CA did not migrate")
                require(source.unmigrated_catalog() == before_bad_ca, "wrong CA left exact unmigrated catalog unchanged")
            with DIAG.phase("MIGRATE_FIRST"):
                source.migrate("migrator-first")
                initial = source.fingerprints()
            with DIAG.phase("MIGRATE_REPEAT"):
                source.migrate("migrator-repeat")
                require(source.fingerprints() == initial, "repeat migration preserved database")
            with DIAG.phase("HOST_FIRST"):
                source.start_host("host-first")
                print("Actual verified PostgreSQL TLS, wrong CA denial, repeat migration and direct HTTPS readiness passed.")
            with DIAG.phase("SOURCE_STOP"):
                source.stop_host()
            with DIAG.phase("KEY_FIRST"):
                keys = source.key_fingerprint("keys-first")
            with DIAG.phase("PG_RECREATE"):
                source.stop_postgres()
                source.postgres(False)
                require(source.fingerprints() == initial, "database persisted across stop and recreate")
            with DIAG.phase("HOST_RESTART"):
                source.start_host("host-restart")
                source.stop_host()
            with DIAG.phase("KEY_RESTART"):
                require(source.key_fingerprint("keys-restart") == keys and source.fingerprints() == initial,
                        "Host keyring and database persisted across restart")
                print("Actual same-volume PostgreSQL/Host recreation and identity keyring equality passed.")

            # Exact documented DB-only component of recovery.capture/drill:
            # no encrypted-vault/S3/tenant-anchor or full recovery claim.
            with DIAG.phase("BACKUP"):
                docker.identity()
                db = source.db_command()
                tables = recovery.tables(db)
                with recovery.barrier(db, tables):
                    rows = recovery.fingerprints(db, tables)
                    dump = recovery.command([*db, "pg_dump", "-Fc", "--lock-wait-timeout=5000", "-w", "-U", "postgres",
                                             "-d", "craftos", *["--schema=" + schema for schema in recovery.SCHEMAS]])
                    require(dump.startswith(b"PGDMP") and len(dump) <= 64 * 1024**2 and recovery.tables(db) == tables,
                            "bounded DB-only PostgreSQL backup")
                docker.guard()
                require(rows == initial, "backup fingerprint matches persisted database")
                backup = source.root / "database.dump"
                write_private(backup, dump)
                checksum = hashlib.sha256(dump).hexdigest()
            with DIAG.phase("TARGET_INIT"):
                target = DockerSite(Path(work) / "restored", backend, pg, uid, gid, docker, "TARGET")
                require(target.net != source.net and target.data != source.data and target.keys != source.keys,
                        "distinct isolated restore target resources")
            with DIAG.phase("TARGET_BRIDGE"):
                target.prepare()
            with DIAG.phase("TARGET_PG_START"):
                target.postgres(True)
            with DIAG.phase("TARGET_EMPTY_CATALOG"):
                require(target.sql("SELECT to_regclass('craftos_host.capability') IS NULL;") == "t", "fresh isolated restore target")
            with DIAG.phase("RESTORE"):
                # RESTRICT is the original recovery drill guard; new run-owned
                # target only; cannot delete populated schemas.
                target.sql("BEGIN; DROP SCHEMA " + ", ".join(recovery.SCHEMAS) + " RESTRICT; COMMIT;")
                supplied = backup.read_bytes()
                require(hashlib.sha256(supplied).hexdigest() == checksum, "DB-only backup bytes unchanged")
                recovery.command([*target.db_command(), "pg_restore", "-w", "-U", "postgres", "-d", "craftos",
                                  "--single-transaction", "--exit-on-error"], data=supplied)
                docker.guard()
                require(target.fingerprints() == rows, "separate restored DB exact fingerprints")
            with DIAG.phase("TARGET_HOST"):
                target.start_host("host-restored")
                target.stop_host()
            with DIAG.phase("FINAL_EQUALITY"):
                require(source.fingerprints() == initial and target.fingerprints() == rows,
                        "source and separate restored DB remain equal")
                print("Actual DB-only pg_dump/pg_restore into separate isolated target, equality and HTTPS readiness passed; not encrypted full recovery.")
        finally:
            try:
                if target is not None:
                    with DIAG.cleanup("TARGET_RESOURCES"):
                        target.cleanup()
            finally:
                with DIAG.cleanup("SOURCE_RESOURCES"):
                    source.cleanup()
    finally:
        with DIAG.cleanup("TEMP_DIRECTORY"):
            temporary.cleanup()
    print("Run-owned synthetic lifecycle cleanup passed. No admin, installation or production approval.")


def main():
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--root", type=Path, required=True)
    parser.add_argument("--revision", required=True)
    parser.add_argument("--backend-id", required=True)
    parser.add_argument("--derivative-sha", required=True)
    args = parser.parse_args()
    try:
        with DIAG.phase("ROOT_GUARDS"):
            # Workflow fixes the QA root and explicit local anonymous profile.
            runner_temp = os.environ.get("RUNNER_TEMP", "")
            require(bool(runner_temp) and args.root == Path(runner_temp) / "craftos-installer-docker-db-lifecycle-qa"
                    and args.revision == os.environ.get("GITHUB_SHA"),
                    "exact isolated QA root and revision")
            require(os.environ.get("GITHUB_REPOSITORY") == "rygos/CraftOS"
                    and os.environ.get("GITHUB_EVENT_NAME") == "push"
                    and os.environ.get("GITHUB_REF") == "refs/heads/test/installer-docker-private-https-411"
                    and os.environ.get("GITHUB_RUN_ATTEMPT") == "1"
                    and os.environ.get("RUNNER_ENVIRONMENT") == "github-hosted", "single approved hosted QA run")
            require(os.umask(0o077) == 0o077, "private QA umask")
            def interrupted(_signum, _frame):
                raise QaError("interrupted synthetic run")
            signal.signal(signal.SIGTERM, interrupted)
            signal.signal(signal.SIGINT, interrupted)
            check_run(args.root, args.revision, args.backend_id, args.derivative_sha)
    except Exception:
        return 1
    finally:
        for line in DIAG.lines():
            print(line, flush=True)
    return 0 if DIAG.passed else 1


if __name__ == "__main__":
    sys.exit(main())

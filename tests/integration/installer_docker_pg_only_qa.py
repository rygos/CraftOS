#!/usr/bin/env python3
"""CI-only pinned PG identity and copy-up diagnostic; never starts PostgreSQL."""
import argparse
import os
from pathlib import Path
import platform
import re
import signal
import subprocess
import sys
import uuid

import installer_db_lifecycle_qa as q
import installer_docker_db_lifecycle_qa as lifecycle

require, image_id = q.require, q.image_id

MARKERS = (
    "Pinned official PostgreSQL digest, platform and exact local config identity verified.",
    "Actual PostgreSQL nonroot numeric identity verified.",
    "Actual PGdata copy-up and nonroot sealing passed.",
    "Actual PG secrets directory copy-up and nonroot sealing passed.",
    "Exact owned PG-only QA cleanup passed.",
)
PHASES = ("fixed-arguments", "local-daemon", "pinned-image-inspect", "pinned-image-pull",
          "pinned-image-identity", "numeric-identity", "pgdata-copyup", "pg-secrets-copyup", "cleanup")
CLI_STAGES = (
    "daemon security", "daemon identity", "Docker resource inspect", "pinned synthetic PostgreSQL pull",
    "create Docker identity probe", "actual PostgreSQL numeric UID/GID", "stop owned identity probe",
    "remove owned identity probe", "new labeled Docker volume", "create seed-data", "create seal-data",
    "create seed-pg-secrets", "create seal-pg-secrets", "actual seal-data", "actual seal-pg-secrets",
    "stop owned Docker container", "remove owned Docker container", "remove owned Docker volume",
)
ERROR_STAGES = (
    "exact isolated PG-only QA root", "private QA umask", "Linux amd64 nonroot",
    "existing non-rootless local Docker daemon", "existing ordinary Docker UID mapping", "exact local Docker socket",
    "same local Docker daemon", "unique Docker resource", "new Docker resource absent",
    "exact official PostgreSQL reference", "pinned actual synthetic PostgreSQL digest metadata",
    "pinned actual synthetic PostgreSQL digest", "pinned actual synthetic PostgreSQL platform",
    "exact local image identity", "exact pinned PostgreSQL config identity",
    "exact Docker identity probe ID", "exact owned Docker identity probe", "nonroot Docker identity probe isolation",
    "actual PostgreSQL UID/GID", "nonroot PostgreSQL numeric identity", "exact volume name", "exact local volume",
    "exact owned mount", "exact new Docker container ID", "exact unprivileged created Docker container",
    "unique fixed mount target", "only exact named volumes", "exact per-service mounted volume boundary",
    "exact configured loopback-only port boundary", "no configured host ports", "cleanup Docker container owned",
    "cleanup exact labeled Docker container", "cleanup exact labeled Docker volume", "exact owned QA resource cleanup",
    "actual one-shot Docker exit", "one-shot internal network only", "fixed secret stream file",
    "single Docker input source", "interrupted PG-only QA", "exact probe helper arguments",
    "private run directory", *CLI_STAGES,
)
COPY_FLAGS = ("numeric-identity", "root-owner", "initial-mode", "empty")
CONTAINER_FLAGS = ("nonroot-user", "network-none", "not-privileged", "drop-all", "no-added-caps",
                   "no-new-privileges", "no-log-driver", "readonly-root", "created", "pgdata-tmpfs",
                   "only-scoped-mount-types")
DIGEST_FLAGS = ("full", "library", "familiar", "other-exact-digest", "linux-amd64", "config-id-shape", "config-id-equal")
KINDS = ("image", "container", "volume")
EXCEPTION_KINDS = ("local-daemon", "local-os", "subprocess", "metadata-key", "metadata-type", "metadata-value", "other")


def phase(name):
    require(name in PHASES, "exact probe helper arguments")
    print("PG QA phase: " + name, flush=True)


def flag(group, name, value):
    print("PG QA " + group + " " + name + "=" + ("1" if value else "0"), flush=True)


def allowed_lines():
    return (set(MARKERS) | {"PG QA phase: " + name for name in PHASES}
            | {"PG QA CLI " + result + ": " + stage
               for result in ("begin", "ok", "failed") for stage in (*CLI_STAGES, "other-reviewed-call")}
            | {"PG QA " + operation + " " + result + ": " + kind
               for operation in ("inspect", "absence") for result in ("begin", "ok", "failed") for kind in KINDS}
            | {"PG QA " + group + " " + label + "=" + value
               for group, labels in (("digest", DIGEST_FLAGS), ("copyup", COPY_FLAGS), ("container", CONTAINER_FLAGS))
               for label in labels for value in ("0", "1")}
            | {"PG QA failed at fixed stage: " + stage for stage in (*ERROR_STAGES, "other-reviewed-stage")}
            | {"PG QA exception category: " + name for name in EXCEPTION_KINDS})


class DiagnosticDocker(lifecycle.Docker):
    """Same local CLI and socket guard; only fixed observations added."""
    def __init__(self, root):
        self.seen = set()
        super().__init__(root)

    def call(self, args, stage, *, data=None, stream=None, expected=0, timeout=90):
        label = stage if stage in CLI_STAGES else "other-reviewed-call"
        print("PG QA CLI begin: " + label, flush=True)
        self.guard()
        require(data is None or stream is None, "single Docker input source")
        result = subprocess.run([*self.cli, *args], input=data, stdin=stream, capture_output=True,
                                timeout=timeout, env=self.env)
        self.guard()
        # The only inspected subprocess stdout consists of our own inert,
        # exact fixed boolean lines from the two known nonroot seal helpers.
        # Never pass along an unrecognized line or raw stderr.
        if stage in ("actual seal-data", "actual seal-pg-secrets"):
            if len(result.stdout) <= 8192:
                for line in result.stdout.splitlines():
                    for name in COPY_FLAGS:
                        for value in ("0", "1"):
                            fixed = "PG QA copyup " + name + "=" + value
                            if line == fixed.encode("ascii"):
                                print(fixed, flush=True)
        print("PG QA CLI " + ("ok" if result.returncode == expected else "failed") + ": " + label, flush=True)
        require(result.returncode == expected, stage)
        return result.stdout

    def inspect(self, kind, value):
        require(kind in KINDS, "exact probe helper arguments")
        print("PG QA inspect begin: " + kind, flush=True)
        try:
            actual = super().inspect(kind, value)
        except Exception:
            print("PG QA inspect failed: " + kind, flush=True)
            raise
        print("PG QA inspect ok: " + kind, flush=True)
        if kind == "container" and actual.get("Id") not in self.seen:
            # Only inspect the exact freshly returned run-owned container.
            label = ((actual.get("Config") or {}).get("Labels") or {}).get("org.craftos.db-lifecycle-qa")
            instance = actual.get("Id")
            name = actual.get("Name", "")
            if (isinstance(label, str) and re.fullmatch(r"[a-f0-9]{32}", label)
                    and instance == value and isinstance(name, str) and name.startswith("/craftos-db-qa-" + label + "-")):
                self.seen.add(instance)
                config, host = actual["Config"], actual["HostConfig"]
                user = config.get("User", "")
                numeric = re.fullmatch(r"[1-9][0-9]*:[1-9][0-9]*", user) is not None
                flag("container", "nonroot-user", user == "postgres" or numeric)
                flag("container", "network-none", host.get("NetworkMode") == "none")
                flag("container", "not-privileged", host.get("Privileged") is False)
                flag("container", "drop-all", host.get("CapDrop") == ["ALL"])
                flag("container", "no-added-caps", not host.get("CapAdd"))
                flag("container", "no-new-privileges", "no-new-privileges" in (host.get("SecurityOpt") or []))
                flag("container", "no-log-driver", host.get("LogConfig", {}).get("Type") == "none")
                flag("container", "readonly-root", host.get("ReadonlyRootfs") is True)
                flag("container", "created", actual.get("State", {}).get("Status") == "created")
                flag("container", "pgdata-tmpfs", "/var/lib/postgresql" in (host.get("Tmpfs") or {}))
                flag("container", "only-scoped-mount-types", all(
                    (mount.get("Type") == "tmpfs" and mount.get("Destination") == "/var/lib/postgresql")
                    or (mount.get("Type") == "volume" and mount.get("Name", "").startswith("craftos-db-qa-" + label + "-")
                        and mount.get("Destination") in ("/var/lib/postgresql", "/run/postgresql", "/qa"))
                    for mount in actual.get("Mounts", [])))
        return actual

    def absent(self, kind, value):
        require(kind in KINDS, "exact probe helper arguments")
        print("PG QA absence begin: " + kind, flush=True)
        try:
            super().absent(kind, value)
        except Exception:
            print("PG QA absence failed: " + kind, flush=True)
            raise
        print("PG QA absence ok: " + kind, flush=True)


def pinned_pg(docker):
    phase("pinned-image-inspect")
    try:
        actual = docker.inspect("image", q.PG_IMAGE)
    except q.QaError:
        docker.absent("image", q.PG_IMAGE)
        phase("pinned-image-pull")
        docker.call(["pull", q.PG_IMAGE], "pinned synthetic PostgreSQL pull", timeout=240)
        actual = docker.inspect("image", q.PG_IMAGE)
    phase("pinned-image-identity")
    # Same exact expected forms and conditions as reviewed e51dd74.
    digests = actual.get("RepoDigests")
    require(isinstance(digests, list) and all(isinstance(item, str) for item in digests),
            "pinned actual synthetic PostgreSQL digest metadata")
    full = q.PG_IMAGE
    library = full.removeprefix("docker.io/")
    familiar = full.removeprefix("docker.io/library/")
    require(familiar.startswith("postgres@sha256:"), "exact official PostgreSQL reference")
    for label, form in (("full", full), ("library", library), ("familiar", familiar)):
        flag("digest", label, form in digests)
    suffix = "@" + full.split("@", 1)[1]
    flag("digest", "other-exact-digest", any(item.endswith(suffix) and item not in (full, library, familiar) for item in digests))
    require(full in digests or library in digests or familiar in digests, "pinned actual synthetic PostgreSQL digest")
    platform_ok = actual["Architecture"] == "amd64" and actual["Os"] == "linux"
    flag("digest", "linux-amd64", platform_ok)
    require(platform_ok, "pinned actual synthetic PostgreSQL platform")
    flag("digest", "config-id-shape", isinstance(actual.get("Id"), str) and q.IMAGE_ID.fullmatch(actual["Id"]) is not None)
    pg = image_id(actual["Id"])
    exact = docker.inspect("image", pg)
    equal = image_id(exact["Id"]) == pg and exact["Architecture"] == "amd64" and exact["Os"] == "linux"
    flag("digest", "config-id-equal", equal)
    require(equal, "exact pinned PostgreSQL config identity")
    print(MARKERS[0], flush=True)
    return pg


class ProbeSite(lifecycle.DockerSite):
    """Only existing network-none PG volume seed/seal methods; no Site bootstrap."""
    def __init__(self, docker, pg, uid, gid):
        self.docker, self.pg, self.uid, self.gid = docker, pg, uid, gid
        self.token = uuid.uuid4().hex
        self.prefix = "craftos-db-qa-" + self.token
        self.label = "org.craftos.db-lifecycle-qa=" + self.token
        self.containers, self.volumes = {}, {}
        self.network = None
        self.net = self.prefix + "-unused"
        self.data = self.prefix + "-pgdata"
        self.secret_volume = self.prefix + "-pg-secrets"

    def one_shot(self, suffix, options, image, command, expected=0, data=None):
        require(suffix in ("seal-data", "seal-pg-secrets") and image == self.pg
                and command[:3] == ["-euo", "pipefail", "-c"] and len(command) == 4,
                "exact probe helper arguments")
        mode = "1777" if suffix == "seal-data" else "3777"
        uid, gid = self.uid, self.gid
        # Diagnostic-only fixed boolean observations under the original
        # nonroot helper identity. The existing seal script follows exactly
        # as supplied, including strict initial mode/owner/empty/final checks.
        checks = (
            ("numeric-identity", f'test "$(id -u):$(id -g)" = "{uid}:{gid}"'),
            ("root-owner", f'test "$(stat -c "%u:%g" /qa)" = "{uid}:{gid}"'),
            ("initial-mode", f'test "$(stat -c "%a" /qa)" = "{mode}"'),
            ("empty", 'test -z "$(find /qa -mindepth 1 -maxdepth 1 -print -quit)"'),
        )
        prelude = "; ".join(
            f'if {condition}; then printf "%s\\n" "PG QA copyup {name}=1"; '
            f'else printf "%s\\n" "PG QA copyup {name}=0"; fi'
            for name, condition in checks)
        return super().one_shot(suffix, options, image, [*command[:3], prelude + "; " + command[3]],
                                expected=expected, data=data)


def run(root):
    phase("fixed-arguments")
    q.private_directory(root)
    require(platform.system() == "Linux" and platform.machine() == "x86_64" and os.geteuid() != 0,
            "Linux amd64 nonroot")
    phase("local-daemon")
    docker = DiagnosticDocker(root)
    docker.identity()
    pg = pinned_pg(docker)
    phase("numeric-identity")
    uid, gid = lifecycle.pg_identity(docker, pg)
    print(MARKERS[1], flush=True)
    site = ProbeSite(docker, pg, uid, gid)
    try:
        phase("pgdata-copyup")
        site.volume(site.data, "data", (uid, gid), "1777", pg, "/var/lib/postgresql", {})
        print(MARKERS[2], flush=True)
        phase("pg-secrets-copyup")
        site.volume(site.secret_volume, "pg-secrets", (uid, gid), "3777", pg, "/run/postgresql",
                    {"probe.txt": b"synthetic inert fixture\n"})
        print(MARKERS[3], flush=True)
    finally:
        phase("cleanup")
        site.cleanup()
    print(MARKERS[4], flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--root", type=Path, required=True)
    args = parser.parse_args()
    try:
        runner_temp = os.environ.get("RUNNER_TEMP", "")
        require(bool(runner_temp) and args.root == Path(runner_temp) / "craftos-installer-docker-pg-probe-qa",
                "exact isolated PG-only QA root")
        require(os.umask(0o077) == 0o077, "private QA umask")
        def interrupted(_signum, _frame):
            raise q.QaError("interrupted PG-only QA")
        signal.signal(signal.SIGTERM, interrupted)
        signal.signal(signal.SIGINT, interrupted)
        run(args.root)
    except q.QaError as error:
        stage = str(error)
        print("PG QA failed at fixed stage: " + (stage if stage in ERROR_STAGES else "other-reviewed-stage"), file=sys.stderr)
        return 1
    except Exception as error:
        kind = next((name for cls, name in ((lifecycle.pre.PreflightError, "local-daemon"),
                   (OSError, "local-os"), (subprocess.SubprocessError, "subprocess"),
                   (KeyError, "metadata-key"), (TypeError, "metadata-type"),
                   (ValueError, "metadata-value")) if isinstance(error, cls)), "other")
        print("PG QA exception category: " + kind, file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())

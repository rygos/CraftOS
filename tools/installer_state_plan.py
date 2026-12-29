#!/usr/bin/env python3
"""Read-only, synthetic installer layout plan. No engine or provisioning calls."""

import argparse
from contextlib import contextmanager
import json
import os
import platform
import re
import stat
import sys
import uuid

MAX_PLAN = 16 * 1024
REVISION = re.compile(r"[a-f0-9]{40}\Z")
DIGEST = re.compile(r"[a-f0-9]{64}\Z")
PORT = re.compile(r"[1-9][0-9]{3,4}\Z")
DIR_FLAGS = os.O_RDONLY | os.O_DIRECTORY | os.O_NOFOLLOW
READ_FLAGS = os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK


class PlanError(ValueError):
    """Fixed diagnostic only; never interpolate paths or plan content."""


class FixedParser(argparse.ArgumentParser):
    def error(self, _message):
        fail()


def fail():
    raise PlanError("Invalid synthetic installation state plan or private layout.")


def canonical_path(value):
    # Lexical absolute path, not a path silently rewritten with resolve().
    if (not isinstance(value, str) or not value.startswith("/") or value == "/"
            or any(part in {"", ".", ".."} for part in value.split("/")[1:])
            or any(ord(char) < 32 or ord(char) == 127 for char in value)
            or len(os.fsencode(value)) > 4096):
        fail()
    return value


def identity(st):
    # Reading metadata/contents may change atime; write-related identity may not.
    return (st.st_dev, st.st_ino, st.st_mode, st.st_uid, st.st_gid, st.st_nlink,
            st.st_size, st.st_mtime_ns, st.st_ctime_ns)


@contextmanager
def directory(path):
    # Start at the filesystem root and open every component relative to the
    # already opened parent without following any symlink, including ancestors.
    path = canonical_path(path)
    fd = os.open("/", DIR_FLAGS)
    try:
        for component in path.split("/")[1:]:
            next_fd = os.open(component, DIR_FLAGS, dir_fd=fd)
            os.close(fd)
            fd = next_fd
        yield fd
    finally:
        os.close(fd)


def private_directory(fd):
    observed = os.fstat(fd)
    if (not stat.S_ISDIR(observed.st_mode) or observed.st_uid != os.geteuid()
            or stat.S_IMODE(observed.st_mode) != 0o700):
        fail()
    return identity(observed)


def empty_state(path):
    with directory(path) as fd:
        before = private_directory(fd)
        # No discovered filename is opened or reported.
        if os.listdir(fd) or private_directory(fd) != before:
            fail()
        # Detect replacement observed by a fresh no-follow traversal; not an
        # atomic guarantee against another process after this read-only check.
        with directory(path) as again:
            if private_directory(again) != before:
                fail()
        return before


def read_private_plan(path, state_dir):
    path = canonical_path(path)
    if path == state_dir or path.startswith(state_dir + "/"):
        fail()
    parent, name = path.rsplit("/", 1)
    if not parent:
        fail()
    with directory(parent) as fd:
        parent_before = private_directory(fd)
        file_fd = os.open(name, READ_FLAGS, dir_fd=fd)
        try:
            before = os.fstat(file_fd)
            if (not stat.S_ISREG(before.st_mode) or before.st_uid != os.geteuid()
                    or before.st_nlink != 1 or stat.S_IMODE(before.st_mode) != 0o600
                    or not 0 < before.st_size <= MAX_PLAN):
                fail()
            data = bytearray()
            while True:
                chunk = os.read(file_fd, 4096)
                if not chunk:
                    break
                data.extend(chunk)
                if len(data) > before.st_size:
                    fail()
            if (len(data) != before.st_size or identity(os.fstat(file_fd)) != identity(before)
                    or identity(os.stat(name, dir_fd=fd, follow_symlinks=False)) != identity(before)
                    or private_directory(fd) != parent_before):
                fail()
            with directory(parent) as again:
                if private_directory(again) != parent_before:
                    fail()
            return bytes(data)
        finally:
            os.close(file_fd)


def installation_uuid(value):
    if not isinstance(value, str):
        fail()
    try:
        parsed = uuid.UUID(value)
    except ValueError:
        fail()
    if str(parsed) != value or parsed.variant != uuid.RFC_4122 or parsed.version != 4:
        fail()
    return parsed


def mount(source_kind, source, target, read_only, owner):
    return {"sourceKind": source_kind, "source": source, "target": target,
            "readOnly": read_only, "ownerRole": owner}


def state_file(source, target, owner):
    return mount("state-file", source, target, True, owner)


def expected_plan(state_dir, installation, engine, revision, index_sha256, https_port):
    state_dir = canonical_path(state_dir)
    install_id = installation_uuid(installation)
    if (engine not in ("podman", "docker") or not isinstance(revision, str)
            or not REVISION.fullmatch(revision) or not isinstance(index_sha256, str)
            or not DIGEST.fullmatch(index_sha256) or not isinstance(https_port, str)
            or not PORT.fullmatch(https_port) or not 1024 <= int(https_port) <= 65535):
        fail()
    resource = "craftos-" + install_id.hex
    pgdata = resource + "-pgdata"
    keys = resource + "-identity-keys"
    labels = {"org.craftos.installation": installation,
              "org.craftos.profile": "synthetic-candidate-only"}
    ca = state_file("config/postgres/ca.crt", "/run/craftos/ca/postgres-ca.crt", "operator-public-ca")
    return {
        "format": "craftos-install-state-plan-v1",
        "profile": "synthetic-candidate-only",
        "execution": "not-implemented-plan-only",
        "installation": installation,
        "engine": engine,
        "engineObservationRequired": True,
        "stateDir": state_dir,
        "stateMode": "0700",
        "requiresEmptyState": True,
        "releaseExpectation": {
            "revision": revision, "candidateIndexSha256": index_sha256,
            "platform": "linux/amd64", "authenticatedExternallyRequired": True,
            "verification": "not-performed-by-state-plan",
        },
        "network": {
            "name": resource + "-private", "labels": labels,
            "scope": "private-network-egress-isolation-to-prove",
            "databaseAlias": "postgres", "publicBind": False,
        },
        "volumes": [
            {"name": pgdata, "role": "postgres-data", "labels": labels,
             "target": "/var/lib/postgresql", "ownerRole": "postgres-image-owner-to-prove"},
            {"name": keys, "role": "identity-keys", "labels": labels,
             "target": "/run/craftos/host/identity-keys", "ownerRole": "host-runtime-1654"},
        ],
        "database": {
            "host": "postgres", "port": 5432, "database": "craftos",
            "sslMode": "VerifyFull", "tlsServerName": "postgres",
            "rootCertificate": "/run/craftos/ca/postgres-ca.crt",
            "roleBootstrap": "unchanged-role-SQL-operator-flow-not-implemented",
        },
        "https": {
            "bindAddress": "127.0.0.1", "hostPort": int(https_port), "containerPort": 8443,
            "syntheticDnsName": "craftos.test", "directPeer": True, "forwardedHeaders": False,
        },
        "services": [
            {
                "role": "postgres", "name": resource + "-postgres", "labels": labels,
                "image": "approved-postgres-image-digest-required",
                "identity": "postgres-image-owner-to-prove",
                "publishedPorts": [],
                "mounts": [
                    mount("engine-volume", pgdata, "/var/lib/postgresql", False, "postgres-image-owner-to-prove"),
                    state_file("config/postgres/server.crt", "/run/craftos/postgres/server.crt", "operator-public-certificate"),
                    state_file("secrets/postgres/server.key", "/run/craftos/postgres/server.key", "postgres-image-owner-to-prove"),
                ],
                "initializationOnlyMounts": [
                    state_file("secrets/db-bootstrap/postgres-password", "/run/craftos/db-bootstrap/postgres-password",
                               "operator-bootstrap-only"),
                ],
            },
            {
                "role": "migrator", "name": resource + "-migrator", "labels": labels,
                "image": "externally-verified-backend-candidate-required",
                "identity": "1654:1654", "run": "one-shot-operator-only", "publishedPorts": [],
                "mounts": [
                    state_file("secrets/migrator/migration.conn", "/run/craftos/migrator/migration.conn", "migrator-1654"),
                    ca,
                ],
                "connectionFileEnvironment": "CRAFTOS_DB_MIGRATION_FILE",
                "connectionFilePath": "/run/craftos/migrator/migration.conn",
            },
            {
                "role": "host", "name": resource + "-host", "labels": labels,
                "image": "externally-verified-backend-candidate-required",
                "identity": "1654:1654", "environment": "Production",
                "publishedPorts": [{"address": "127.0.0.1", "host": int(https_port), "container": 8443}],
                "mounts": [
                    state_file("secrets/host/runtime.conn", "/run/craftos/host/runtime.conn", "host-runtime-1654"),
                    ca,
                    state_file("config/host/https.crt", "/run/craftos/host/https.crt", "operator-public-certificate"),
                    state_file("secrets/host/https.key", "/run/craftos/host/https.key", "host-runtime-1654"),
                    mount("engine-volume", keys, "/run/craftos/host/identity-keys", False, "host-runtime-1654"),
                ],
                "connectionFileEnvironment": "CRAFTOS_DB_RUNTIME_FILE",
                "connectionFilePath": "/run/craftos/host/runtime.conn",
                "webArchiveRegistration": "not-implemented-in-state-plan",
            },
        ],
        "mountPolicy": {
            "privateOperatorRoot": True, "singleFixedFileMounts": True,
            "noEngineSocketInServices": True, "noPrivilegedOrHostNetwork": True,
            "noNewPrivilegesOrCapabilityExpansion": True,
            "secretOwnerMapping": "actual-per-service-readonly-access-and-modes-to-prove-on-both-engines",
        },
        "freshLifecycle": [
            "check-empty-state-and-plan", "authenticate-release-externally",
            "operator-authorize-synthetic-initialization", "provision-private-state",
            "initialize-postgres-tls", "bootstrap-existing-role-contract",
            "migrate-once", "repeat-migrator", "start-host-direct-https-loopback",
            "check-readiness", "repeat-restart-on-same-state",
        ],
        "separateGates": [
            "first-platform-admin-approved-bootstrap", "web-archive-registration-and-ids-decision",
            "approved-service-images-bl-004", "document-object-store-and-scanner",
            "independent-encrypted-backup-and-key", "isolated-tested-restore",
            "verified-release-upgrade", "production-field-test-approval",
        ],
    }


def plan_bytes(*args):
    data = (json.dumps(expected_plan(*args), sort_keys=True, separators=(",", ":"), ensure_ascii=True) + "\n").encode("ascii")
    if len(data) > MAX_PLAN:
        fail()
    return data


def run(args):
    if platform.system() != "Linux" or platform.machine() != "x86_64" or os.geteuid() == 0:
        fail()
    data = plan_bytes(args.state_dir, args.installation, args.engine, args.revision,
                      args.expected_index_sha256, args.https_port)
    before = empty_state(args.state_dir)
    if args.command == "verify":
        # No general JSON parser of untrusted input: require the exact canonical
        # bytes constructed from the separately supplied operator expectation.
        if read_private_plan(args.plan, args.state_dir) != data:
            fail()
    if empty_state(args.state_dir) != before:
        fail()
    if args.command == "generate":
        sys.stdout.buffer.write(data)
    else:
        print("Synthetic state plan matches fixed layout; no state, secrets or engine changed.")


def main(argv=None):
    parser = FixedParser(description=__doc__, allow_abbrev=False)
    commands = parser.add_subparsers(dest="command", required=True)
    for name in ("generate", "verify"):
        command = commands.add_parser(name, allow_abbrev=False)
        command.add_argument("--state-dir", required=True)
        command.add_argument("--installation", required=True)
        command.add_argument("--engine", required=True)
        command.add_argument("--revision", required=True)
        command.add_argument("--expected-index-sha256", required=True)
        command.add_argument("--https-port", required=True)
        if name == "verify":
            command.add_argument("--plan", required=True)
    try:
        run(parser.parse_args(argv))
    except (PlanError, OSError, UnicodeError):
        print("Installer state plan: invalid synthetic plan or private layout.", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())

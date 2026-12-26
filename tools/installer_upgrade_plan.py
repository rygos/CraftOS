"""Build-side, in-memory review of a paused synthetic change. No executor."""

from dataclasses import asdict, dataclass
from decimal import Decimal
from hashlib import sha256
import json
import re

from tools.installer_state_plan import DIGEST, PORT, REVISION, PlanError, installation_uuid


@dataclass(frozen=True)
class Release:
    revision: str
    installer_revision: str
    index_sha256: str
    manifest_sha256: str
    release_sha256: str
    installer_sha256: str


@dataclass(frozen=True)
class Inventory:
    """Separate pins and freshly compared copies. Hashes are not provenance."""

    installation: str
    engine: str
    https_port: str
    source: Release
    target: Release
    card_sha256: str
    backup_id: str
    snapshot_unix: str
    backup_sha256: str
    scope_sha256: str


@dataclass(frozen=True)
class State:
    journals_sha256: str
    data_sha256: str


@dataclass(frozen=True)
class Change:
    operation: str
    retained: Inventory
    resources_sha256: str
    before: State
    after: State
    restore_report_sha256: str


@dataclass(frozen=True)
class Observation:
    """Fresh comparison under exclusion. Only () means no app process."""

    operation: str
    retained: Inventory
    resources_sha256: str
    current: State
    isolated_resources_sha256: str
    archived_proof_sha256: str
    verified_unix: str
    exclusive: bool
    writers_fenced: bool
    ingress_closed: bool
    running_manifests: tuple[str, ...]
    pending: bool
    first_probe_process: str | None = None
    current_probe_process: str | None = None


# Each entry is a confirmed outcome, never an instruction to run that step.
CHECKS = (
    "isolated-restore", "old-runtime-stopped", "bootstrap", "migration",
    "unchanged-second-migration", "roles-rls", "tls-and-readiness",
    "business-probe", "restart",
)


STAMP = re.compile(r"[1-9][0-9]{0,9}(?:\.[0-9]{1,9})?")


def require(condition):
    if not condition:
        raise PlanError("Synthetic upgrade on hold. Preserve both versions and recovery evidence.")


def valid(pattern, value):
    # A well-shaped null commit or digest is still a missing identity.
    return (type(value) is str and pattern.fullmatch(value) is not None
            and (pattern not in (REVISION, DIGEST) or value != "0" * len(value)))


def validate(change):
    require(type(change) is Change and type(change.retained) is Inventory)
    inventory = change.retained
    require(installation_uuid(change.operation) != installation_uuid(inventory.installation))
    require(inventory.engine in ("docker", "podman") and valid(PORT, inventory.https_port)
            and 1024 <= int(inventory.https_port) <= 65535)
    require(valid(re.compile(r"[0-9]{20}-[0-9a-f]{32}\.cob"), inventory.backup_id))
    require(valid(STAMP, inventory.snapshot_unix))
    digests = [inventory.card_sha256, inventory.backup_sha256, inventory.scope_sha256,
               change.resources_sha256, change.restore_report_sha256]
    for state in (change.before, change.after):
        require(type(state) is State)
        digests.extend((state.journals_sha256, state.data_sha256))
    for release in (inventory.source, inventory.target):
        require(type(release) is Release and valid(REVISION, release.revision)
                and valid(REVISION, release.installer_revision))
        digests.extend((release.index_sha256, release.manifest_sha256,
                        release.release_sha256, release.installer_sha256))
    require(all(valid(DIGEST, value) for value in digests))
    old, new = inventory.source, inventory.target
    require(old.revision != new.revision and old.index_sha256 != new.index_sha256
            and old.manifest_sha256 != new.manifest_sha256 and old.release_sha256 != new.release_sha256)
    # Only identity consistency is observable here. Version order belongs to the verifier.
    require((old.installer_revision == new.installer_revision) == (old.installer_sha256 == new.installer_sha256))


def encoded(value):
    return json.dumps(value, sort_keys=True, separators=(",", ":")).encode("ascii")


def check_restore(change, observed, report):
    # Synthetic projection of an independently retained full drill, never a
    # vault .ok file, mutable 'latest' lookup or a successful DB-only smoke.
    require(type(report) is bytes and 0 < len(report) <= 4096
            and sha256(report).hexdigest() == change.restore_report_sha256)
    inventory = change.retained
    require(valid(STAMP, observed.verified_unix)
            and Decimal(observed.verified_unix) >= Decimal(inventory.snapshot_unix))
    require(valid(DIGEST, observed.isolated_resources_sha256)
            and observed.isolated_resources_sha256 != change.resources_sha256
            and valid(DIGEST, observed.archived_proof_sha256))
    require(report == encoded({
        "format": "synthetic-isolated-full-comparison-v1", "result": "synthetic-match-only",
        "operation": change.operation, "installation": inventory.installation,
        "manifest": inventory.source.manifest_sha256, "targetManifest": inventory.target.manifest_sha256,
        "resources": change.resources_sha256, "card": inventory.card_sha256,
        "set": inventory.backup_id, "snapshot": inventory.snapshot_unix,
        "sha256": inventory.backup_sha256, "scope": inventory.scope_sha256,
        "proof": observed.archived_proof_sha256, "verifiedAt": observed.verified_unix,
        "isolatedTarget": observed.isolated_resources_sha256, "restored": asdict(change.before),
    }))


def next_review(change, observed, *, report, confirmed, expected_checkpoint_sha256):
    """Compare a frozen observation to the separately pinned latest checkpoint.

    The only successful output is the next review question. It grants no
    start, replay, cutover, deletion or rollback permission, even at the end.
    """
    validate(change)
    require(type(observed) is Observation and observed.exclusive is True
            and observed.writers_fenced is True and observed.ingress_closed is True
            and observed.pending is False)
    require(observed.operation == change.operation and observed.retained == change.retained
            and observed.resources_sha256 == change.resources_sha256)
    check_restore(change, observed, report)

    # A valid prefix alone is insufficient: the protected control copy must
    # identify that exact prefix for this operation, A -> B, and frozen report.
    require(type(confirmed) is tuple and 1 <= len(confirmed) <= len(CHECKS)
            and confirmed == CHECKS[:len(confirmed)])
    running = ()
    if "old-runtime-stopped" not in confirmed:
        running = (change.retained.source.manifest_sha256,)
    elif "tls-and-readiness" in confirmed:
        running = (change.retained.target.manifest_sha256,)
    require(observed.running_manifests == running)
    require(observed.current == (change.after if "migration" in confirmed else change.before))
    # Identical journals and data do not demonstrate a new process.
    first, current = observed.first_probe_process, observed.current_probe_process
    if "tls-and-readiness" in confirmed:
        require(valid(DIGEST, first) and valid(DIGEST, current))
        require((first != current) == ("restart" in confirmed))
    else:
        require(first is None and current is None)
    checkpoint = encoded({
        "format": "synthetic-upgrade-review-v1", "change": asdict(change),
        "confirmed": confirmed, "firstProcess": first, "currentProcess": current,
    })
    require(valid(DIGEST, expected_checkpoint_sha256)
            and sha256(checkpoint).hexdigest() == expected_checkpoint_sha256)
    if confirmed == CHECKS:
        return "separate-operator-review"
    return "review-" + CHECKS[len(confirmed)]

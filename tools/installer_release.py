"""Synthetic verifier for the independently pinned helper. No paths or signing API.

The trusted launcher binds a private stage to the explicit revision and index.
The only other inputs are fixed, length-delimited byte strings on standard input.
"""
import ctypes
from dataclasses import dataclass
import hashlib
import io
import json
import re
import sys
import time
from typing import BinaryIO

from cryptography.exceptions import InvalidSignature, UnsupportedAlgorithm
from cryptography.hazmat.primitives.asymmetric.ed25519 import Ed25519PublicKey


ROLES = ("backend", "cache", "maintenance", "objects", "postgres", "scanner")
EVIDENCE = ("tests", "scan", "sbom", "licences")
VERSION = r"(?:0|[1-9][0-9]{0,5})(?:\.(?:0|[1-9][0-9]{0,5})){2}"
HEX = r"[0-9a-f]{64}"
COMMIT = r"(?!0{40})[0-9a-f]{40}"
NUMBER = r"[1-9][0-9]{0,9}"
SCOPE = ("profile=synthetic-only", "repository=rygos/CraftOS", "channel=synthetic",
         "platform=linux/amd64")
DAY = 86400
MAX_KEY_EPOCH = 16


class Refused(Exception):
    pass


def require(condition: bool) -> None:
    if not condition:
        raise Refused


def sha(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def lines(*rows: str) -> bytes:
    return ("\n".join(rows) + "\n").encode("ascii")


def frame(data: bytes) -> bytes:
    return lines(str(len(data))) + data


def length(stream: BinaryIO, limit: int) -> int:
    header = stream.readline(12)
    require(re.fullmatch(rb"[1-9][0-9]{0,9}\n", header) is not None)
    size = int(header)
    require(size <= limit)
    return size


def read(stream: BinaryIO, limit: int) -> bytes:
    size = length(stream, limit)
    body = stream.read(size)
    require(len(body) == size)
    return body


def installer_digest(stream: BinaryIO) -> str:
    remaining = length(stream, 8 * 1024**3)
    digest = hashlib.sha256()
    while remaining:
        chunk = stream.read(min(remaining, 1024**2))
        require(bool(chunk))
        digest.update(chunk)
        remaining -= len(chunk)
    return digest.hexdigest()


class Record:
    """Ordered, fixed ASCII records. No optional fields, coercions or extensions."""

    def __init__(self, data: bytes, kind: str) -> None:
        self.content = io.BytesIO(data)
        self.match(f"format=craftos-offline-{kind}-v1")

    def match(self, *expected: str) -> None:
        for line in expected:
            require(self.content.readline() == lines(line))

    def field(self, name: str, pattern: str = HEX) -> str:
        line = self.content.readline().decode("ascii")
        match = re.fullmatch(f"{name}=({pattern})\n", line)
        if match is None:
            raise Refused
        return match[1]

    def number(self, name: str) -> int:
        return int(self.field(name, NUMBER))

    def end(self) -> None:
        require(not self.content.read(1))


@dataclass(frozen=True)
class Pins:
    verifier: str
    anchor: str
    checkpoint: str
    installation: str
    release: str
    installer: str
    index: str

    def __post_init__(self) -> None:
        for value in (self.verifier, self.anchor, self.checkpoint, self.index):
            require(re.fullmatch(HEX, value) is not None)
        for value in (self.release, self.installer):
            require(re.fullmatch(COMMIT, value) is not None)
        require(re.fullmatch(r"[a-f0-9]{8}-[a-f0-9]{4}-4[a-f0-9]{3}-[89ab][a-f0-9]{3}-[a-f0-9]{12}",
                             self.installation) is not None)


@dataclass(frozen=True)
class VerificationKey:
    fingerprint: str
    value: Ed25519PublicKey

    @classmethod
    def load(cls, raw: bytes) -> "VerificationKey":
        require(len(raw) == 32)
        # This fixed ABI belongs to the independently pinned linux/amd64
        # helper. No library lookup in the delivery, no permissive fallback.
        try:
            sodium = ctypes.CDLL("/usr/lib/x86_64-linux-gnu/libsodium.so.23")
            initialize = sodium.sodium_init
            valid = sodium.crypto_core_ed25519_is_valid_point
        except (AttributeError, OSError) as exc:
            raise Refused from exc
        initialize.argtypes = ()
        initialize.restype = ctypes.c_int
        valid.argtypes = (ctypes.POINTER(ctypes.c_ubyte),)
        valid.restype = ctypes.c_int
        require(initialize() in (0, 1) and valid((ctypes.c_ubyte * 32).from_buffer_copy(raw)) == 1)
        return cls(sha(raw), Ed25519PublicKey.from_public_bytes(raw))

    def verify(self, signature: bytes, message: bytes) -> None:
        require(len(signature) == 64)
        self.value.verify(signature, message)


def version(value: str) -> tuple[int, ...]:
    return tuple(int(part) for part in value.split("."))


def compact(value: dict) -> bytes:
    return json.dumps(value, separators=(",", ":"), sort_keys=True).encode("ascii")


def image_records(bundle: bytes, revision: str) -> list[str]:
    """Measure the six inert image fixtures, never parse arbitrary JSON or tar."""
    data = io.BytesIO(bundle)
    require(data.readline(64) == b"format=craftos-synthetic-images-v1\n")
    result = []
    for role in ROLES:
        require(data.readline(32) == lines(f"role={role}"))
        layer = read(data, 1024**2)
        diff_id = f"sha256:{sha(layer)}"
        config = compact({
            "architecture": "amd64", "os": "linux",
            "config": {"Labels": {"org.craftos.synthetic.role": role,
                                  "org.opencontainers.image.revision": revision}},
            "rootfs": {"type": "layers", "diff_ids": [diff_id]},
        })
        image_id = f"sha256:{sha(config)}"
        manifest = compact({
            "schemaVersion": 2, "mediaType": "application/vnd.oci.image.manifest.v1+json",
            "config": {"mediaType": "application/vnd.oci.image.config.v1+json",
                       "size": len(config), "digest": image_id},
            "layers": [{"mediaType": "application/vnd.oci.image.layer.v1.tar",
                        "size": len(layer), "digest": diff_id}],
        })
        require(read(data, 4096) == config and read(data, 4096) == manifest)
        result.append(f"image.{role}=sha256:{sha(manifest)},{image_id}")
    require(not data.read(1))
    return result


@dataclass(frozen=True)
class Trust:
    origin: VerificationKey
    approval: VerificationKey
    epoch: int
    start: int
    expiry: int
    fresh_until: int


def verify_key_history(checkpoint: Record, anchor: str, epoch: int, active: tuple[str, str]) -> None:
    # The independent checkpoint contains every accepted pair, starting
    # with epoch one. A proposed next pair undergoes exactly the same checks.
    checkpoint.match("key_history=all-from-1-v1")
    last = checkpoint.number("previous_epoch")
    require(epoch <= MAX_KEY_EPOCH and epoch in (last, last + 1))
    seen = {anchor, "0" * 64}
    previous = None
    for generation in range(1, epoch + 1):
        if generation <= last:
            row = checkpoint.field(f"signers_{generation}", f"{HEX},{HEX}")
            origin, approval = row.split(",")
            pair = origin, approval
        else:
            pair = active
        require(pair != previous and pair[0] != pair[1])
        for role, fingerprint in enumerate(pair):
            # Only uninterrupted service in the same role may reuse an ID.
            if previous is None or fingerprint != previous[role]:
                require(fingerprint not in seen)
        seen.update(pair)
        previous = pair
    require(previous == active)


def verify_trust(stream: BinaryIO, pins: Pins, now: int) -> tuple[Trust, Record]:
    current = read(stream, 4096)
    require(sha(current) == pins.checkpoint)
    checkpoint = Record(current, "checkpoint")
    checkpoint.match(f"verifier_sha256={pins.verifier}", *SCOPE,
                     f"installation={pins.installation}", f"anchor_sha256={pins.anchor}",
                     "anchor_status=active")
    anchor_start = checkpoint.number("anchor_valid_from")
    anchor_expiry = checkpoint.number("anchor_expires")
    observed = checkpoint.number("observed")
    fresh_until = checkpoint.number("expires")
    require(observed <= now < fresh_until <= min(observed + DAY, anchor_expiry))

    # The separately pinned checkpoint chooses exactly one current, root-signed
    # status. Neither a newer self-declaration nor a still-valid old status wins.
    anchor = read(stream, 32)
    status = read(stream, 4096)
    require(sha(anchor) == pins.anchor)
    checkpoint.match(f"status_sha256={sha(status)}")
    VerificationKey.load(anchor).verify(read(stream, 64), status)
    trust = Record(status, "trust")
    trust.match(*SCOPE, f"anchor_sha256={pins.anchor}")
    epoch = trust.number("epoch")
    start = trust.number("valid_from")
    expiry = trust.number("expires")
    require(anchor_start <= start <= observed and fresh_until <= expiry <= anchor_expiry)
    origin = VerificationKey.load(bytes.fromhex(trust.field("origin_key")))
    trust.match("origin_status=active")
    approval = VerificationKey.load(bytes.fromhex(trust.field("approval_key")))
    trust.match("approval_status=active")
    trust.end()
    verify_key_history(checkpoint, pins.anchor, epoch, (origin.fingerprint, approval.fingerprint))
    return Trust(origin, approval, epoch, start, expiry, fresh_until), checkpoint


@dataclass(frozen=True)
class History:
    sequence: int
    release: str
    installer: str
    installer_commit: str
    installer_sha: str

    @classmethod
    def read(cls, checkpoint: Record, pins: Pins) -> "History":
        if checkpoint.field("history", r"empty|installed") == "empty":
            # Only an explicit external statement of an empty history allows
            # sequence one. A missing, truncated or reset record is not empty.
            checkpoint.match("last_sequence=0")
            return cls(0, "0.0.0", "0.0.0", "", "")
        sequence = checkpoint.number("last_sequence")
        previous = checkpoint.field("last_release_version", VERSION)
        require(previous != "0.0.0")
        require(checkpoint.field("last_release_commit", COMMIT) != pins.release)
        require(checkpoint.field("last_index_sha256") != pins.index)
        installer = checkpoint.field("last_installer_version", VERSION)
        require(installer != "0.0.0")
        return cls(sequence, previous, installer, checkpoint.field("last_installer_commit", COMMIT),
                   checkpoint.field("last_installer_sha256"))


def verify(stream: BinaryIO, pins: Pins) -> None:
    now = int(time.time())
    trust, checkpoint = verify_trust(stream, pins, now)
    history = History.read(checkpoint, pins)

    statement = read(stream, 4096)
    media = read(stream, 4096)
    proof = read(stream, 64)
    decision = read(stream, 64)
    signed = frame(statement) + frame(media)
    trust.origin.verify(proof, b"craftos-origin-v1\n" + signed)
    trust.approval.verify(decision, b"craftos-approval-v1\n" + signed + proof)
    checkpoint.match(f"statement_sha256={sha(statement)}", f"provenance_sha256={sha(proof)}",
                     f"approval_sha256={sha(decision)}")
    checkpoint.end()

    release = Record(statement, "release")
    release.match(*SCOPE, f"origin_sha256={trust.origin.fingerprint}", f"approval_sha256={trust.approval.fingerprint}",
                  f"epoch={trust.epoch}")
    require(release.number("sequence") == history.sequence + 1)
    valid_from = release.number("valid_from")
    valid_until = release.number("expires")
    require(trust.start <= valid_from <= now < valid_until <= trust.expiry)
    target = release.field("release_version", VERSION)
    installer = release.field("installer_version", VERSION)
    require(version(target) > version(history.release) and version(installer) >= version(history.installer))
    release.match(f"release_commit={pins.release}", f"installer_commit={pins.installer}",
                  f"index_sha256={pins.index}", f"manifest_sha256={sha(media)}")
    release_digest = release.field("release_sha256")
    installer_sha = release.field("installer_sha256")
    unchanged = installer == history.installer
    require((pins.installer == history.installer_commit) == unchanged)
    require((installer_sha == history.installer_sha) == unchanged)
    for kind in EVIDENCE:
        release.match(f"{kind}_sha256={sha(read(stream, 1024**2))}")
    release.end()

    bundle = read(stream, 8 * 1024**2)
    require(sha(bundle) == release_digest)
    require(media == lines(
        "manifest_format=craftos-candidate-media-v1", "repository=rygos/CraftOS",
        "platform=linux/amd64", f"release_version={pins.release}", f"installer_version={pins.installer}",
        f"index_sha256={pins.index}", f"release_sha256={release_digest}",
        f"installer_sha256={installer_sha}", *image_records(bundle, pins.release)))
    require(installer_digest(stream) == installer_sha and not stream.read(1))
    require(now <= int(time.time()) < min(trust.fresh_until, valid_until))


if __name__ == "__main__":
    try:
        require(len(sys.argv) == 8)
        verify(sys.stdin.buffer, Pins(*sys.argv[1:]))
    except (Refused, InvalidSignature, UnsupportedAlgorithm, OSError, ValueError):
        sys.exit(1)
    print("craftos-synthetic-verification-v1")

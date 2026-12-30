"""Synthetic, in-memory check before verify-release. No engine, package, paths or keys.

Pins must be supplied together by the independent operator control. Matching
bytes cannot establish their authority, freshness or the truth of provenance.
"""
from dataclasses import dataclass, fields
import hashlib
import io
import json
import re
import tarfile


@dataclass(frozen=True, slots=True, repr=False)
class Pins:
    engine: str
    config: str
    manifest: str
    runtime: str
    verifier: str
    launcher: str
    provenance: str
    anchor: str
    checkpoint: str
    installation: str
    release: str
    installer: str
    index: str


def require(ok):
    if not ok:
        raise ValueError("Verifier identity comparison refused")


def digest(data, limit):
    require(type(data) is bytes and 0 < len(data) <= limit)
    return hashlib.sha256(data).hexdigest()


def canonical(value):
    return json.dumps(value, sort_keys=True, separators=(",", ":")).encode("ascii")


def source_layer(source):
    # Reconstruct exactly one uncompressed upper layer. Never unpack an input.
    entry = tarfile.TarInfo("opt/craftos/verify.py")
    entry.size, entry.mode = len(source), 0o444
    buf = io.BytesIO()
    with tarfile.open(fileobj=buf, mode="w", format=tarfile.USTAR_FORMAT) as archive:
        archive.addfile(entry, io.BytesIO(source))
    return buf.getvalue()


def compare(pins, *, launcher, verifier, runtime, config, manifest, provenance, evidence, observation):
    """Compare a fixed synthetic OCI profile and normalized pre-start observation.

    No launch token or success marker. The existing complete release check
    remains mandatory, including its separately pinned input stream.
    """
    require(type(pins) is Pins and all(type(getattr(pins, f.name)) is str for f in fields(Pins)))
    require(pins.engine in ("docker", "podman"))
    for value in (pins.release, pins.installer):
        require(re.fullmatch(r"(?!0{40})[0-9a-f]{40}", value))
    require(re.fullmatch(r"[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}",
                         pins.installation))
    for value in (pins.anchor, pins.checkpoint, pins.index):
        require(re.fullmatch(r"(?!0{64})[0-9a-f]{64}", value))
    require(digest(launcher, 1024**2) == pins.launcher and digest(verifier, 1024**2) == pins.verifier)
    require(digest(runtime, 1024**2) == pins.runtime and digest(config, 4096) == pins.config)
    require(digest(manifest, 4096) == pins.manifest and digest(provenance, 4096) == pins.provenance)
    require(type(observation) is bytes and 0 < len(observation) <= 4096)

    upper = source_layer(verifier)
    layers = ["sha256:" + pins.runtime, "sha256:" + hashlib.sha256(upper).hexdigest()]
    image = "sha256:" + pins.config
    require(config == canonical({
        "architecture": "amd64", "os": "linux",
        "config": {"User": "1654:1654", "Env": ["CRYPTOGRAPHY_OPENSSL_NO_LEGACY=1"]},
        "rootfs": {"type": "layers", "diff_ids": layers},
    }))
    require(manifest == canonical({
        "schemaVersion": 2, "mediaType": "application/vnd.oci.image.manifest.v1+json",
        "config": {"mediaType": "application/vnd.oci.image.config.v1+json",
                   "digest": image, "size": len(config)},
        "layers": [{"mediaType": "application/vnd.oci.image.layer.v1.tar",
                    "digest": identity, "size": len(data)}
                   for identity, data in zip(layers, (runtime, upper))],
    }))
    require(provenance == canonical({
        "profile": "craftos-synthetic-verifier-v1", "platform": "linux/amd64",
        "config": pins.config, "manifest": pins.manifest, "runtime": pins.runtime,
        "launcher": pins.launcher, "verifier": pins.verifier, "evidence": digest(evidence, 1024**2),
    }))
    # Compare the effective local identities, not an image reference or tag.
    require(observation == canonical({
        "engine": pins.engine, "platform": "linux/amd64", "image": image,
        "manifest": "sha256:" + pins.manifest, "pull": "never", "network": "none",
        **({"rootless": True} if pins.engine == "podman" else {}),
        "local": True, "proxy": False, "env": ["CRYPTOGRAPHY_OPENSSL_NO_LEGACY=1"], "ports": [],
        "user": "1654:1654", "privileged": False, "noNewPrivileges": True,
        "readOnly": True, "mounts": [], "devices": [], "capabilities": [],
        "pids": 64, "log": "none", "healthcheck": False, "stdin": True,
        "argv": ["/usr/bin/python3", "-I", "-B", "/opt/craftos/verify.py", pins.config,
                 pins.anchor, pins.checkpoint, pins.installation, pins.release, pins.installer, pins.index],
    }))

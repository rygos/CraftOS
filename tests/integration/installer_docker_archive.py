#!/usr/bin/env python3
"""CI-only, fixed Podman 4.9.3 archive-to-link-free Docker load projection.

Only the modern one-image manifest/config/physical layers are carried forward.
Legacy metadata is validated but never followed, extracted or passed to Docker.
"""
from dataclasses import dataclass
import hashlib
import json
import os
from pathlib import Path
import re
import stat
import tarfile

LIMIT = 8 * 1024**3
METADATA_LIMIT = 4 * 1024**2
BLOCK = 512
HEX = re.compile(r"[a-f0-9]{64}\Z")
REVISION = re.compile(r"[a-f0-9]{40}\Z")
ROOT_LAYER = re.compile(r"[a-f0-9]{64}\.tar\Z")
LEGACY_LINK = re.compile(r"[a-f0-9]{64}/layer\.tar\Z")
LEGACY_TARGET = re.compile(r"\.\./[a-f0-9]{64}\.tar\Z")
LEGACY_FILE = re.compile(r"[a-f0-9]{64}/(?:VERSION|json)\Z")
TOP_FIELDS = ("architecture", "config", "container", "container_config", "created", "docker_version", "os")


class ArchiveError(Exception):
    pass


def require(condition, stage):
    if not condition:
        raise ArchiveError(stage)


@dataclass(frozen=True)
class Entry:
    offset: int
    size: int
    kind: bytes
    link: str


def stamp(meta):
    return (meta.st_dev, meta.st_ino, meta.st_mode, meta.st_uid, meta.st_gid,
            meta.st_nlink, meta.st_size, meta.st_mtime_ns, meta.st_ctime_ns)


def private_root(root):
    meta = root.lstat()
    require(root.is_absolute() and root.resolve() == root and stat.S_ISDIR(meta.st_mode)
            and meta.st_uid == os.geteuid() and stat.S_IMODE(meta.st_mode) == 0o700,
            "private Docker projection root")


def open_owned(path, exact=False):
    meta = path.lstat()
    require(stat.S_ISREG(meta.st_mode) and meta.st_uid == os.geteuid() and meta.st_nlink == 1
            and 0 < meta.st_size <= LIMIT and not meta.st_mode & 0o022
            and (not exact or stat.S_IMODE(meta.st_mode) == 0o600), "owned regular Docker archive")
    fd = os.open(path, os.O_RDONLY | os.O_NOFOLLOW)
    stream = os.fdopen(fd, "rb")
    try:
        require(stamp(os.fstat(fd)) == stamp(meta), "Docker archive identity stable")
    except BaseException:
        stream.close()
        raise
    return stream, stamp(meta)


def still_owned(stream, path, expected):
    require(stamp(os.fstat(stream.fileno())) == expected and stamp(path.lstat()) == expected,
            "Docker archive identity stable")


def exact_read(stream, size):
    data = stream.read(size)
    require(len(data) == size, "complete bounded Docker archive bytes")
    return data


def nul_field(field):
    value, zero, rest = field.partition(b"\0")
    require(bool(zero) and not any(rest), "canonical Docker archive header")
    try:
        return value.decode("ascii")
    except UnicodeError:
        raise ArchiveError("canonical Docker archive header") from None


def scan(stream, total, *, legacy):
    """Physical USTAR header scan, no transparent PAX/GNU/link interpretation."""
    require(0 < total <= LIMIT and total % BLOCK == 0, "bounded Docker archive length")
    entries = {}
    stream.seek(0)
    while True:
        require(stream.tell() + BLOCK <= total, "complete Docker archive terminator")
        header = exact_read(stream, BLOCK)
        if not any(header):
            # Go writer uses two terminal zero blocks. Permit only ordinary
            # zero record padding (Python's output uses 10240-byte records).
            remaining = total - stream.tell()
            require(BLOCK <= remaining <= 10240 and not any(exact_read(stream, remaining)),
                    "canonical Docker archive terminator")
            return entries
        require(len(entries) < 512 and header[257:265] == b"ustar\0" + b"00"
                and not any(header[345:512]) and header[156:157] in (b"0", b"2"),
                "only canonical Docker USTAR member headers")
        name, link = nul_field(header[:100]), nul_field(header[157:257])
        try:
            item = tarfile.TarInfo.frombuf(header, "ascii", "strict")
        except (tarfile.HeaderError, UnicodeError, ValueError):
            raise ArchiveError("canonical Docker archive header") from None
        kind = header[156:157]
        require(item.name == name and item.linkname == link and item.type == kind
                and item.uid == 0 and item.gid == 0 and item.mtime == 0 and name not in entries
                and item.size >= 0, "canonical unique Docker archive member")
        if kind == b"2":
            require(legacy and item.size == 0 and item.mode == 0
                    and LEGACY_LINK.fullmatch(name) and LEGACY_TARGET.fullmatch(link),
                    "only exact Podman legacy leaf link")
        else:
            regular_name = name == "manifest.json" or re.fullmatch(r"[a-f0-9]{64}\.json", name) or ROOT_LAYER.fullmatch(name)
            if legacy:
                regular_name = regular_name or name == "repositories" or LEGACY_FILE.fullmatch(name)
            require(regular_name and not link and item.size > 0
                    and item.mode == (0o444 if legacy else 0o600),
                    "only exact Docker regular members")
        offset = stream.tell()
        padding = (-item.size) % BLOCK
        require(offset + item.size + padding + 2 * BLOCK <= total, "complete bounded Docker archive member")
        stream.seek(item.size, os.SEEK_CUR)
        require(not any(exact_read(stream, padding)), "canonical Docker archive member padding")
        entries[name] = Entry(offset, item.size, kind, link)


def read_metadata(stream, entries, name):
    item = entries.get(name)
    require(item is not None and item.kind == b"0" and 0 < item.size <= METADATA_LIMIT,
            "bounded regular Docker metadata")
    stream.seek(item.offset)
    return exact_read(stream, item.size)


def json_metadata(data):
    def pairs(items):
        result = {}
        for key, value in items:
            require(key not in result, "unique Docker JSON properties")
            result[key] = value
        return result

    def invalid(_value):
        raise ArchiveError("valid Docker metadata JSON")
    try:
        return json.loads(data.decode("utf-8"), object_pairs_hook=pairs, parse_constant=invalid)
    except (UnicodeError, ValueError, RecursionError):
        raise ArchiveError("valid Docker metadata JSON") from None


def layer_digest(stream, entry):
    require(entry.kind == b"0" and entry.size > 0, "regular physical Docker layer")
    stream.seek(entry.offset)
    digest = hashlib.sha256()
    remaining = entry.size
    while remaining:
        chunk = exact_read(stream, min(1024**2, remaining))
        digest.update(chunk)
        remaining -= len(chunk)
    return "sha256:" + digest.hexdigest()


def modern(stream, entries, backend, revision):
    tag = "localhost/craftos-host:" + revision
    manifest = json_metadata(read_metadata(stream, entries, "manifest.json"))
    require(isinstance(manifest, list) and len(manifest) == 1 and isinstance(manifest[0], dict)
            and set(manifest[0]) == {"Config", "RepoTags", "Layers"}, "exact single modern Docker manifest")
    item = manifest[0]
    configname = backend + ".json"
    require(item["Config"] == configname and item["RepoTags"] == [tag], "exact modern Docker config and tag")
    raw = read_metadata(stream, entries, configname)
    require(hashlib.sha256(raw).hexdigest() == backend, "exact original OCI config digest")
    config = json_metadata(raw)
    require(isinstance(config, dict) and config.get("architecture") == "amd64" and config.get("os") == "linux"
            and isinstance(config.get("config"), dict) and isinstance(config["config"].get("Labels"), dict)
            and config["config"]["Labels"].get("org.opencontainers.image.revision") == revision,
            "exact original OCI platform and revision")
    rootfs = config.get("rootfs")
    require(isinstance(rootfs, dict) and rootfs.get("type") == "layers" and isinstance(rootfs.get("diff_ids"), list),
            "exact OCI rootfs format")
    layers = rootfs["diff_ids"]
    require(0 < len(layers) <= 64 and all(isinstance(d, str) and re.fullmatch(r"sha256:[a-f0-9]{64}", d) for d in layers)
            and len(set(layers)) == len(layers), "exact bounded ordered OCI diff IDs")
    physical = [digest.removeprefix("sha256:") + ".tar" for digest in layers]
    require(item["Layers"] == physical, "exact ordered physical Docker layers")
    for name, digest in zip(physical, layers):
        require(name in entries and layer_digest(stream, entries[name]) == digest,
                "exact physical Docker layer diff ID")
    return config, layers, physical, {"manifest.json", configname, *physical}


def validate_legacy(stream, entries, config, physical, selected, revision):
    """Fixed historical metadata from the Podman 4.9.3 vendored writer.

    The link target is only an inert string. There is deliberately no filesystem
    extraction, path resolution, link following, or legacy image loading.
    """
    aliases = {}
    for name, entry in entries.items():
        if entry.kind == b"2":
            target = entry.link[3:]
            require(target in physical and target not in aliases, "unique Podman legacy layer alias")
            aliases[target] = name.split("/")[0]
    require(set(aliases) == set(physical), "complete Podman legacy layer aliases")
    expected = set(selected) | {"repositories"}
    parent = None
    for target in physical:
        layer_id = aliases[target]
        prefix = layer_id + "/"
        expected.update((prefix + "layer.tar", prefix + "VERSION", prefix + "json"))
        require(read_metadata(stream, entries, prefix + "VERSION") == b"1.0", "exact Podman legacy VERSION")
        legacy = json_metadata(read_metadata(stream, entries, prefix + "json"))
        wanted = {"id": layer_id}
        if parent is not None:
            wanted["parent"] = parent
        if target == physical[-1]:
            wanted.update({key: config.get(key) for key in TOP_FIELDS})
        require(isinstance(legacy, dict) and legacy == wanted, "exact Podman legacy JSON parent chain")
        parent = layer_id
    repositories = json_metadata(read_metadata(stream, entries, "repositories"))
    require(repositories == {"localhost/craftos-host": {revision: parent}}, "exact Podman legacy repository tag")
    require(set(entries) == expected, "exact Podman archive member set")


def project(root, expected_digest, backend, revision):
    """Validate original owned producer archive; create only a link-free USTAR."""
    private_root(root)
    require(isinstance(expected_digest, str) and HEX.fullmatch(expected_digest)
            and isinstance(backend, str) and HEX.fullmatch(backend)
            and isinstance(revision, str) and REVISION.fullmatch(revision), "exact Docker projection expectations")
    producer = root / "backend-docker.tar"
    output = root / "backend-docker-verified.tar"
    stream, identity = open_owned(producer)
    with stream:
        require(hashlib.file_digest(stream, "sha256").hexdigest() == expected_digest, "exact producer Docker derivative SHA")
        entries = scan(stream, identity[6], legacy=True)
        config, layers, physical, selected = modern(stream, entries, backend, revision)
        validate_legacy(stream, entries, config, physical, selected, revision)
        still_owned(stream, producer, identity)
        # New file only. Never transfer symlink members or their metadata.
        fd = os.open(output, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
        with os.fdopen(fd, "wb") as target, tarfile.open(fileobj=target, mode="w:", format=tarfile.USTAR_FORMAT) as archive:
            for name in ["manifest.json", backend + ".json", *physical]:
                entry = entries[name]
                require(entry.kind == b"0", "only modern regular projection members")
                info = tarfile.TarInfo(name)
                info.mode, info.uid, info.gid, info.mtime, info.size = 0o600, 0, 0, 0, entry.size
                stream.seek(entry.offset)
                archive.addfile(info, stream)
        still_owned(stream, producer, identity)
        stream.seek(0)
        require(hashlib.file_digest(stream, "sha256").hexdigest() == expected_digest, "exact producer Docker derivative SHA")
        still_owned(stream, producer, identity)
    verified, verified_identity = open_owned(output, exact=True)
    with verified:
        output_entries = scan(verified, verified_identity[6], legacy=False)
        require(set(output_entries) == selected, "exact link-free Docker projection member set")
        _, output_layers, output_physical, output_selected = modern(verified, output_entries, backend, revision)
        require(output_layers == layers and output_physical == physical and output_selected == selected,
                "exact link-free Docker projection identity")
        verified.seek(0)
        result = hashlib.file_digest(verified, "sha256").hexdigest()
        still_owned(verified, output, verified_identity)
    return layers, result

"""Build-only synthetic #338 QA artifact/staging and OCI digest checks.
No extraction, execution, network, key generation, or production artifacts.
"""
from contextlib import contextmanager
import hashlib
import json
import os
from pathlib import Path
import re
import stat
import sys
import tarfile

SOURCE = "3ea1a68ada64a1a8432502cb25eae042f295716e"
ROOT = Path(__file__).resolve().parents[2]
ARTIFACTS = ("CraftOS.MobileLab.HttpsProbe.dll", "CraftOS.MobileLab.HttpsProbe.deps.json",
             "CraftOS.MobileLab.HttpsProbe.runtimeconfig.json")
SOURCES = {
    "tls_identity.py": "60385ce8bb344201c8aecb65c2544dc670744cad",
    "tls_channel.py": "298fd5b4b06f8a29df58ea0d5bd43d75610667d0",
    "tls_supervisor.py": "d9b6886aceafcccb3199d607ab24e7ee8abcbe07",
    "HttpsProbe.Containerfile": "e6934116b6f22b0de8e675b135e0c56dcfda333c",
}
MAX_SMALL = 16 * 1024 * 1024
MAX_ARCHIVE = 2 * 1024 * 1024 * 1024


def require(condition):
    if not condition:
        raise ValueError("Invalid synthetic build evidence")


def fixed_bytes(path, maximum=MAX_SMALL):
    require(path.is_absolute() and path.resolve(strict=True) == path)
    fd = os.open(path, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK)
    with os.fdopen(fd, "rb") as stream:
        info = os.fstat(stream.fileno())
        require(stat.S_ISREG(info.st_mode) and info.st_nlink == 1
                and 0 < info.st_size <= maximum)
        value = stream.read(maximum + 1)
        require(len(value) == info.st_size)
        return value


def private_dir(path):
    info = path.lstat()
    require(path.is_absolute() and path.resolve(strict=True) == path and stat.S_ISDIR(info.st_mode)
            and info.st_uid == os.geteuid() and stat.S_IMODE(info.st_mode) == 0o700)


def exclusive(path, value):
    fd = os.open(path, os.O_CREAT | os.O_EXCL | os.O_WRONLY | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, "wb") as stream:
        stream.write(value)


def digest(value):
    return hashlib.sha256(value).hexdigest()


def stage(scratch):
    private_dir(scratch)
    publish = scratch / "publish"
    context = scratch / "context"
    private_dir(context)
    require(not any(context.iterdir()))
    expect = {}
    # Producer bytes and digest are observed before copying into the new context.
    captured = {}
    for filename in ARTIFACTS:
        value = fixed_bytes(publish / filename)
        captured[filename] = value
        expect["publish/" + filename] = digest(value)
    for filename, pin in SOURCES.items():
        value = fixed_bytes(ROOT / "infrastructure/mobile-lab" / filename)
        require(hashlib.sha1(b"blob " + str(len(value)).encode() + b"\0" + value).hexdigest() == pin)
        captured[filename] = value
        target = "Containerfile" if filename == "HttpsProbe.Containerfile" else filename
        expect[target] = digest(value)
    exclusive(scratch / "producer.json", json.dumps(expect, sort_keys=True).encode())
    (context / "publish").mkdir(mode=0o700)
    for filename in ARTIFACTS:
        exclusive(context / "publish" / filename, captured[filename])
    for filename in SOURCES:
        target = "Containerfile" if filename == "HttpsProbe.Containerfile" else filename
        exclusive(context / target, captured[filename])
    verify_stage(scratch)


def verify_stage(scratch):
    private_dir(scratch)
    context = scratch / "context"
    private_dir(context)
    private_dir(context / "publish")
    expected = json.loads(fixed_bytes(scratch / "producer.json"))
    names = {"publish/" + name for name in ARTIFACTS} | {"Containerfile", "tls_identity.py", "tls_channel.py", "tls_supervisor.py"}
    require(set(expected) == names)
    require(set(p.name for p in context.iterdir()) == {"publish", "Containerfile", "tls_identity.py", "tls_channel.py", "tls_supervisor.py"})
    require(set(p.name for p in (context / "publish").iterdir()) == set(ARTIFACTS))
    for name in names:
        require(digest(fixed_bytes(context / name)) == expected[name])


def strict_json(data):
    def pairs(items):
        result = {}
        for key, value in items:
            require(key not in result)
            result[key] = value
        return result
    return json.loads(data, object_pairs_hook=pairs)


def _octal(raw, *, empty_zero=False):
    # No base-256 numbers, signs, embedded NUL or ambiguous extensions.
    text = raw.rstrip(b"\0 ").lstrip(b" ")
    if empty_zero and not text:
        require(all(byte in (0, 32) for byte in raw))
        return 0
    require(bool(text) and re.fullmatch(rb"[0-7]+", text) is not None
            and raw.endswith((b"\0", b" ")))
    return int(text, 8)


def _tar_name(raw):
    name, separator, tail = raw.partition(b"\0")
    require(bool(name) and (not separator or not any(tail)))
    return name.decode("ascii")


def physical_tar(stream, size):
    """Bounded raw USTAR outer archive grammar; no logical extensions."""
    require(type(size) is int and 1024 <= size <= MAX_ARCHIVE and size % 512 == 0)
    entries = {}
    position = 0
    while position + 512 <= size:
        head = stream.read(512)
        require(len(head) == 512)
        if not any(head):
            require(stream.read(512) == b"\0" * 512)
            remaining = size - position - 1024
            # Standard tar records may pad up to the remainder of 10240 bytes.
            require(0 <= remaining <= 9216 and stream.read(remaining) == b"\0" * remaining)
            require(stream.read(1) == b"")
            return entries
        require(len(entries) < 256)
        # Exact ordinary USTAR fields only. GNU/PAX/longlink/longname/sparse
        # physical headers and path prefixes are deliberately unsupported.
        require(head[257:265] == b"ustar\x0000" and not any(head[345:512])
                and not any(head[157:257]))
        checksum = _octal(head[148:156])
        require(checksum == sum(head[:148]) + 8 * 32 + sum(head[156:]))
        mode = _octal(head[100:108])
        _octal(head[108:116])
        _octal(head[116:124])
        length = _octal(head[124:136])
        _octal(head[136:148])
        require(mode <= 0o777 and _octal(head[329:337], empty_zero=True) == 0
                and _octal(head[337:345], empty_zero=True) == 0)
        kind = head[156:157]
        name = _tar_name(head[:100])
        is_dir = kind == b"5"
        if is_dir:
            require(name in ("blobs", "blobs/", "blobs/sha256", "blobs/sha256/") and length == 0)
            name = name.removesuffix("/")
        else:
            require(kind in (b"0", b"\0") and 0 < length <= MAX_ARCHIVE
                    and (name in ("index.json", "oci-layout")
                         or re.fullmatch(r"blobs/sha256/[0-9a-f]{64}", name) is not None))
        require(name not in entries)
        padding = (-length) % 512
        data_at = position + 512
        require(data_at + length + padding <= size)
        entries[name] = (is_dir, mode, length, position, data_at)
        stream.seek(length, os.SEEK_CUR)
        require(stream.read(padding) == b"\0" * padding)
        position = data_at + length + padding
    raise ValueError("Missing canonical tar terminator")


@contextmanager
def _physical_archive(archive, before):
    fd = os.open(archive, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK)
    with os.fdopen(fd, "rb") as stream:
        opened = os.fstat(stream.fileno())
        stamp = lambda value: (value.st_dev, value.st_ino, value.st_mode,
                               value.st_uid, value.st_nlink, value.st_size,
                               value.st_mtime_ns, value.st_ctime_ns)
        require(stamp(opened) == stamp(before))
        physical = physical_tar(stream, opened.st_size)
        stream.seek(0)
        with tarfile.open(fileobj=stream, mode="r:") as tar:
            yield tar, physical
        require(stamp(os.fstat(stream.fileno())) == stamp(before)
                and stamp(archive.lstat()) == stamp(before))


def verify_oci(scratch, image_id, run):
    private_dir(scratch)
    archive = scratch / "backend.oci.tar"
    info = archive.lstat()
    require(stat.S_ISREG(info.st_mode) and info.st_nlink == 1 and info.st_uid == os.geteuid()
            and 0 < info.st_size <= MAX_ARCHIVE and archive.resolve(strict=True) == archive)
    require(re.fullmatch(r"(?:sha256:)?[0-9a-f]{64}", image_id) is not None
            and re.fullmatch(r"craftos-mobile-qa-[0-9a-f]{32}", run) is not None)
    image_hash = image_id.removeprefix("sha256:")
    with _physical_archive(archive, info) as (tar, physical):
        files = {}
        dirs = set()
        sizes = {}
        total = count = 0
        for member in tar:
            count += 1
            require(count <= 256 and not member.pax_headers)
            name = member.name
            require(name in physical and physical[name] == (member.isdir(), member.mode, member.size, member.offset, member.offset_data))
            require(name not in files and name not in dirs)
            if member.isdir():
                require(name in ("blobs", "blobs/sha256"))
                dirs.add(name)
                continue
            require(member.type in (tarfile.REGTYPE, tarfile.AREGTYPE) and not member.issparse()
                    and (name in ("index.json", "oci-layout")
                         or re.fullmatch(r"blobs/sha256/[0-9a-f]{64}", name) is not None))
            total += member.size
            require(0 < member.size <= MAX_ARCHIVE and total <= MAX_ARCHIVE)
            files[name] = member
            sizes[name] = member.size
        require(set(physical) == set(files) | dirs)
        require({"index.json", "oci-layout"} <= set(files))
        # Validate all outer members and digests before the existing scanner
        # extracts the own OCI layout. Never extract layer tar content here.
        for name, member in files.items():
            if name.startswith("blobs/"):
                sha = hashlib.sha256()
                with tar.extractfile(member) as stream:
                    for part in iter(lambda: stream.read(1024 * 1024), b""):
                        sha.update(part)
                require(sha.hexdigest() == name.rsplit("/", 1)[1])

        def read(name):
            require(name in files and sizes[name] <= MAX_SMALL)
            with tar.extractfile(files[name]) as stream:
                return strict_json(stream.read(MAX_SMALL + 1))

        visited = set()
        def descriptor(value, media):
            require(isinstance(value, dict) and value.get("mediaType") in media
                    and isinstance(value.get("digest"), str)
                    and re.fullmatch(r"sha256:[0-9a-f]{64}", value["digest"]) is not None
                    and type(value.get("size")) is int)
            name = "blobs/sha256/" + value["digest"][7:]
            require(name in files and sizes[name] == value["size"])
            visited.add(name)
            return name

        require(read("oci-layout") == {"imageLayoutVersion": "1.0.0"})
        index = read("index.json")
        require(index.get("schemaVersion") == 2 and isinstance(index.get("manifests"), list)
                and len(index["manifests"]) == 1)
        manifest = read(descriptor(index["manifests"][0], {"application/vnd.oci.image.manifest.v1+json"}))
        require(manifest.get("schemaVersion") == 2)
        config_name = descriptor(manifest["config"], {"application/vnd.oci.image.config.v1+json"})
        require(config_name == "blobs/sha256/" + image_hash)
        config = read(config_name)
        layers = manifest.get("layers")
        require(isinstance(layers, list) and 0 < len(layers) <= 64)
        for layer in layers:
            descriptor(layer, {"application/vnd.oci.image.layer.v1.tar",
                               "application/vnd.oci.image.layer.v1.tar+gzip",
                               "application/vnd.oci.image.layer.v1.tar+zstd"})
        require(visited == set(files) - {"index.json", "oci-layout"})
        meta = config.get("config")
        require(config.get("architecture") == "amd64" and config.get("os") == "linux"
                and isinstance(meta, dict) and meta.get("User") == "1654:1654"
                and meta.get("Entrypoint") == ["/usr/bin/sleep", "3600"]
                and meta.get("Cmd") in (None, []) and meta.get("ExposedPorts") in (None, {})
                and meta.get("Volumes") in (None, {})
                and meta.get("Labels", {}).get("io.craftos.mobile-lab.run") == run
                and meta.get("Labels", {}).get("org.opencontainers.image.revision") == SOURCE)
        diff_ids = config.get("rootfs", {}).get("diff_ids")
        require(isinstance(diff_ids, list) and len(diff_ids) == len(layers)
                and all(isinstance(item, str) and re.fullmatch(r"sha256:[0-9a-f]{64}", item) for item in diff_ids))


def main():
    try:
        require(os.geteuid() != 0 and len(sys.argv) in (3, 5))
        operation, scratch = sys.argv[1:3]
        scratch = Path(scratch)
        if operation == "stage" and len(sys.argv) == 3:
            stage(scratch)
        elif operation == "verify-stage" and len(sys.argv) == 3:
            verify_stage(scratch)
        elif operation == "verify-oci" and len(sys.argv) == 5:
            verify_oci(scratch, sys.argv[3], sys.argv[4])
        else:
            raise ValueError()
    except (OSError, ValueError, TypeError, KeyError, tarfile.TarError):
        print("Invalid synthetic build/staging/OCI evidence", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())

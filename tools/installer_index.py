#!/usr/bin/env python3
"""Build-side candidate index. This tool neither signs nor installs anything."""
import argparse
import hashlib
import os
from pathlib import Path
import re
import stat
import sys

MAX_ARCHIVE = 8 * 1024**3  # Candidate-tool bound, not a deployment capacity promise.
MAX_METADATA = 4096
HEX = re.compile(r"[0-9a-f]{64}")
REVISION = re.compile(r"[0-9a-f]{40}")


class CandidateError(Exception):
    pass


def fail(message):
    raise CandidateError(message)


def canonical_path(value):
    path = Path(value)
    if not path.is_absolute() or path == Path("/") or str(path) != value:
        fail("Absolute canonical path required.")
    try:
        if path.resolve(strict=True) != path:
            fail("Symbolic or noncanonical path refused.")
    except (OSError, RuntimeError):
        fail("Path is not accessible.")
    return path


def directory(path, parent_fd=None):
    return os.open(path, os.O_RDONLY | os.O_DIRECTORY | os.O_NOFOLLOW, dir_fd=parent_fd)


def exact_names(fd, expected):
    if set(os.listdir(fd)) != set(expected):
        fail("Candidate directory contains missing or unexpected entries.")


def identity(st):
    return (st.st_dev, st.st_ino, st.st_mode, st.st_nlink, st.st_size,
            st.st_mtime_ns, st.st_ctime_ns)


def inspect_file(name, maximum, parent_fd=None, capture=False):
    # Fixed basename for bundle members; an explicitly supplied canonical
    # index path is separately checked by verify. Never follow a final link.
    fd = os.open(name, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK, dir_fd=parent_fd)
    try:
        before = os.fstat(fd)
        if not stat.S_ISREG(before.st_mode) or before.st_nlink != 1:
            fail("Nonregular, linked or unexpected file refused.")
        if not 0 < before.st_size <= maximum:
            fail("Empty or oversized candidate file.")
        digest = hashlib.sha256()
        length = 0
        data = bytearray() if capture else None
        while True:
            chunk = os.read(fd, 1024 * 1024)
            if not chunk:
                break
            length += len(chunk)
            if length > maximum or length > before.st_size:
                fail("Candidate changed during inspection.")
            digest.update(chunk)
            if data is not None:
                data.extend(chunk)
        if length != before.st_size or identity(os.fstat(fd)) != identity(before):
            fail("Candidate changed during inspection.")
        return length, digest.hexdigest(), bytes(data) if data is not None else None
    finally:
        os.close(fd)


def expected_members(fd, revision):
    exact_names(fd, ("backend", "web"))
    for folder, kind, suffix in (
        ("backend", "backend-linux-amd64", "oci.tar"),
        ("web", "web", "tar.gz"),
    ):
        bundle = directory(folder, fd)
        try:
            archive = f"craftos-{kind}-{revision}.{suffix}"
            exact_names(bundle, (archive, "BUILD-INFO.txt", "SHA256SUMS"))
            archive_len, archive_hash, _ = inspect_file(archive, MAX_ARCHIVE, bundle)
            info_len, info_hash, info = inspect_file("BUILD-INFO.txt", MAX_METADATA, bundle, True)
            sums_len, sums_hash, sums = inspect_file("SHA256SUMS", MAX_METADATA, bundle, True)
            expected_info = f"version={revision}\ncommit={revision}\nartifact={archive}\n".encode("ascii")
            expected_sums = f"{archive_hash}  {archive}\n{info_hash}  BUILD-INFO.txt\n".encode("ascii")
            if info != expected_info or sums != expected_sums:
                fail("Candidate revision, manifest or checksums do not match.")
            # Canonical, fixed member order; no filenames are parsed from input.
            yield folder, archive, archive_len, archive_hash
            yield folder, "BUILD-INFO.txt", info_len, info_hash
            yield folder, "SHA256SUMS", sums_len, sums_hash
            exact_names(bundle, (archive, "BUILD-INFO.txt", "SHA256SUMS"))
        finally:
            os.close(bundle)
    exact_names(fd, ("backend", "web"))


def make_index(root, revision):
    if not REVISION.fullmatch(revision):
        fail("Expected revision must be a full lowercase commit SHA.")
    fd = directory(canonical_path(root))
    try:
        lines = [
            "format=craftos-install-index-v1",
            "profile=candidate-only",
            f"revision={revision}",
            "platform=linux/amd64",
        ]
        for folder, name, length, digest in expected_members(fd, revision):
            lines.append(f"member={folder}/{name}\t{length}\t{digest}")
        return ("\n".join(lines) + "\n").encode("ascii")
    finally:
        os.close(fd)


def verify(root, revision, index, expected_sha):
    if not HEX.fullmatch(expected_sha):
        fail("Expected index SHA-256 must be lowercase hex.")
    _, digest, actual = inspect_file(canonical_path(index), MAX_METADATA, capture=True)
    if digest != expected_sha:
        fail("Index does not match independently supplied digest.")
    if actual != make_index(root, revision):
        fail("Index is not the exact canonical candidate index.")


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    commands = parser.add_subparsers(dest="command", required=True)
    for name in ("generate", "verify"):
        command = commands.add_parser(name, allow_abbrev=False)
        command.add_argument("--root", required=True)
        command.add_argument("--revision", required=True)
        if name == "verify":
            command.add_argument("--index", required=True)
            command.add_argument("--expected-index-sha256", required=True)
    args = parser.parse_args(argv)
    try:
        if args.command == "generate":
            # Build all bytes before emitting a manifest; no partial manifest.
            output = make_index(args.root, args.revision)
            sys.stdout.buffer.write(output)
        else:
            verify(args.root, args.revision, args.index, args.expected_index_sha256)
            print("Candidate index verified. Integrity only; not a signature or release approval.")
    except CandidateError as error:
        print(f"CraftOS candidate index: {error}", file=sys.stderr)
        return 1
    except OSError:
        # Never echo supplied file paths or OS exception details.
        print("CraftOS candidate index: required file could not be inspected.", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())

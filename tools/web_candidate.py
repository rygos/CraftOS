"""Validate the static Web candidate without extracting archive contents (build-side only)."""
import argparse
import gzip
from html.parser import HTMLParser
import os
from pathlib import Path
import re
import stat
import tarfile
import zlib

MAX_COMPRESSED = 128 * 1024**2
MAX_EXPANDED = 256 * 1024**2
MAX_FILE = 64 * 1024**2
MAX_INDEX = 128 * 1024
MAX_MEMBERS = 4096
MAX_TAIL = 10240
BLOCK = 512
SEGMENT = re.compile(r"[A-Za-z0-9][A-Za-z0-9._-]{0,99}\Z")
REVISION = re.compile(r"[a-f0-9]{40}\Z")
PUBLIC_FILES = frozenset({
    "index.html", "craftos.svg", "robots.txt", "calendar-callback.js",
    "calendar-google.html", "calendar-outlook.html",
    "licenses/dm-sans.txt", "licenses/lucide.txt",
    "licenses/ts-custom-error.txt", "licenses/zxing-browser.txt",
    "licenses/zxing-library.txt", "licenses/zxing-text-encoding.txt",
    "vorlagen/bmecat-12.xml", "vorlagen/datanorm-4.001",
    "vorlagen/datanorm-5.001",
})


class InvalidCandidate(ValueError):
    """Fixed diagnostic only; never interpolate untrusted names/content."""


def require(condition, reason):
    if not condition:
        raise InvalidCandidate(reason)


class IndexReferences(HTMLParser):
    def __init__(self):
        super().__init__(convert_charrefs=True)
        self.scripts = set()
        self.styles = set()
        self.root = False

    def handle_starttag(self, tag, attrs):
        values = dict(attrs)
        if tag == "div" and values.get("id") == "root":
            self.root = True
        if tag == "script" and values.get("type") == "module":
            require(len(attrs) == len(values), "duplicate index attributes")
            self.scripts.add(values.get("src"))
        if tag == "link" and values.get("rel") == "stylesheet":
            require(len(attrs) == len(values), "duplicate index attributes")
            self.styles.add(values.get("href"))


def validate_index(index, files):
    try:
        parser = IndexReferences()
        parser.feed(index.decode("utf-8", errors="strict"))
        parser.close()
    except UnicodeError as exc:
        raise InvalidCandidate("invalid UTF-8 index") from exc
    require(parser.root and parser.scripts and parser.styles, "missing index entry points")
    for references, suffix in ((parser.scripts, ".js"), (parser.styles, ".css")):
        for ref in references:
            require(isinstance(ref, str) and ref.startswith("/assets/")
                    and ref.endswith(suffix) and files.get(ref[1:], 0) > 0,
                    "invalid or missing index asset")


def field_text(field):
    value, _, padding = field.partition(b"\x00")
    require(not any(padding), "noncanonical tar text field")
    return value.decode("ascii", errors="strict")


def name_of(info, header):
    prefix = field_text(header[345:500])
    raw = field_text(header[:100])
    full = prefix + "/" + raw if prefix else raw
    expected = info.name + ("/" if info.isdir() else "")
    require(full == expected, "noncanonical tar member name")
    if info.type == tarfile.DIRTYPE and info.name == ".":
        return "."
    require(info.name.startswith("./"), "noncanonical member path")
    name = info.name[2:]
    parts = name.split("/")
    require(all(SEGMENT.fullmatch(part) and part not in {".", ".."} for part in parts),
            "invalid member path")
    return name


def validate(archive, revision):
    archive = Path(archive)
    require(REVISION.fullmatch(revision), "invalid expected revision")
    require(archive.name == f"craftos-web-{revision}.tar.gz", "wrong candidate name")
    fd = os.open(archive, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK)
    with os.fdopen(fd, "rb") as raw:
        status = os.fstat(raw.fileno())
        require(stat.S_ISREG(status.st_mode) and status.st_nlink == 1
                and 0 < status.st_size <= MAX_COMPRESSED, "invalid candidate file or size")
        with gzip.GzipFile(fileobj=raw) as stream:
            seen = set()
            dirs = set()
            files = {}
            expanded = 0
            index = b""

            def read(size):
                nonlocal expanded
                require(expanded + size <= MAX_EXPANDED, "expanded candidate too large")
                data = stream.read(size)
                expanded += len(data)
                require(len(data) == size, "truncated archive")
                return data

            while True:
                header = read(BLOCK)
                if header == bytes(BLOCK):
                    require(read(BLOCK) == bytes(BLOCK), "invalid archive terminator")
                    tail = stream.read(MAX_TAIL + 1)
                    require(len(tail) <= MAX_TAIL and not any(tail)
                            and expanded + len(tail) <= MAX_EXPANDED, "invalid archive padding")
                    break
                require(len(seen) < MAX_MEMBERS, "too many archive members")
                require(header[257:265] == b"ustar\x0000"
                        and header[156:157] in (tarfile.REGTYPE, tarfile.DIRTYPE)
                        and not any(header[157:257]), "unsupported archive member type")
                info = tarfile.TarInfo.frombuf(header, encoding="ascii", errors="strict")
                name = name_of(info, header)
                require(name not in seen, "duplicate archive member")
                require((name == "." and not seen) or
                        (name != "." and (name.rpartition("/")[0] or ".") in dirs),
                        "missing or invalid parent directory")
                seen.add(name)
                require(info.uid == 0 and info.gid == 0 and not info.mode & 0o7000,
                        "unexpected archive ownership or mode")
                require(0 <= info.size <= MAX_FILE, "invalid member size")
                if info.isdir():
                    require(info.size == 0 and (name in {".", "assets", "licenses", "vorlagen"}
                            or name.startswith("assets/")), "invalid directory layout")
                    dirs.add(name)
                    continue
                require(name in PUBLIC_FILES or name.startswith("assets/"), "unexpected web file")
                if name == "index.html":
                    require(0 < info.size <= MAX_INDEX, "invalid index size")
                    index = read(info.size)
                else:
                    remaining = info.size
                    while remaining:
                        n = min(remaining, 65536)
                        read(n)
                        remaining -= n
                require(not any(read((-info.size) % BLOCK)), "invalid member padding")
                files[name] = info.size

            require(PUBLIC_FILES.issubset(files) and all(files[x] > 0 for x in PUBLIC_FILES),
                    "missing or empty public file")
            validate_index(index, files)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive")
    parser.add_argument("revision")
    args = parser.parse_args()
    try:
        validate(args.archive, args.revision)
    except InvalidCandidate as exc:
        parser.exit(1, f"Web candidate rejected: {exc}\n")
    except (OSError, EOFError, ValueError, tarfile.TarError, zlib.error):
        parser.exit(1, "Web candidate rejected: malformed or unreadable archive\n")
    print("Web candidate layout verified (not release or deployment approval)")


if __name__ == "__main__":
    main()

"""Validate a fresh vendor observation. Never mark the Debian package as fixed."""

from datetime import datetime, timezone
from email.utils import parsedate_to_datetime, format_datetime
import re
import zlib

from lineage import VERSION, fetch, require, run, sha


NAME = re.compile(r'rapid[ ._-]*json', re.I)
FEED = 'https://security-tracker.debian.org/tracker/debsecan/release/1/sid'
# Closed observation profile, including the exact advisory texts. Even a new
# fixed record or Debian closing the open record requires a new review.
FIXES = {
    'CVE-2024-38517': ('1.1.0+dfsg2-7.4', ['reader.h']),
    'CVE-2024-39684': ('1.1.0+dfsg2-7.7', ['reader.h']),
    'CVE-2026-116620': ('1.1.0+dfsg2-7.7', ['encodings.h']),
    'CVE-2026-124586': ('1.1.0+dfsg2-7.8', ['internal/diyfp.h', 'internal/strtod.h']),
    'CVE-2026-137415': ('1.1.0+dfsg2-7.8', ['writer.h']),
}
BACKPORT = 'CVE-2026-151564'
TEXT = {
    'CVE-2024-38517': 'b61f190b7816f0845f2f44664e7c6ec2d9865aaf91feefd594a1af73b4e88125',
    'CVE-2024-39684': '60eb492b3b3bd363629f9a0591560e7c797b0dc48706e8595bacf4f06ac82342',
    'CVE-2026-116620': '3782b8808e3ca56735611b3194969927f87b5097875c5255a5d50afd3d26078f',
    'CVE-2026-124586': '3a010d686a12729f0fca73df959001a1b6a3d0c68a2d2ab436edd781b67b551f',
    'CVE-2026-137415': '5f5a9d0dbbfef898685649ce15e8acf89a0f337d1c6fd0cdfd1205067ac9d9cc',
    BACKPORT: '4c1de1de2a45650a4de11815fd55d0543cfa69eac63153ad94df0331a2f9f73b',
}


def observation(data, modified):
    timestamp = parsedate_to_datetime(modified)
    require(format_datetime(timestamp, usegmt=True) == modified and
            0 <= (datetime.now(timezone.utc) - timestamp).total_seconds() <= 6 * 3600,
            'missing, stale or future Last-Modified')
    stream = zlib.decompressobj()
    text = stream.decompress(data, 64 << 20)
    require(len(data) <= 8 << 20 and stream.eof and not stream.unused_data and not stream.unconsumed_tail
            and text.endswith(b'\n'), 'invalid vendor stream')
    a, b, c = text.decode().split('\n\n')
    title, *entries = a.splitlines()
    packages, mappings = b.splitlines(), c.splitlines()
    require(title == 'VERSION 1' and len(entries) >= 83737 and len(packages) >= 87369 and len(mappings) >= 5945,
            'incomplete sid feed')
    ids = [e.partition(',')[0] for e in entries]
    require(len(set(ids)) == len(ids) and all(re.fullmatch(
        r'(CVE-[0-9]{4}-[0-9]{4,}|TEMP-[0-9]+-[A-F0-9]+),[^,]*,.*', e) for e in entries), 'bad identifiers')
    aliases = {'rapidjson-dev', 'rapidjson-doc'}
    owners = {}
    for mapping in mappings:
        source, names = mapping.split(',')
        require(re.fullmatch(r'[a-z0-9+.-]+,[a-z0-9+. -]*', mapping) and source not in owners, 'bad aliases')
        owners[source] = set(names.split())
        require(source == 'rapidjson' or not NAME.search(mapping), 'unexpected binary mapping')
    require(owners.get('rapidjson') == aliases, 'incomplete source mapping')

    require([m for m in mappings if m.startswith('rapidjson,')] ==
            ['rapidjson,' + ' '.join(['rapidjson-dev'] * 3 + ['rapidjson-doc'] * 3)], 'changed aliases')

    result, seen = {}, set()
    for line in packages:
        require(re.fullmatch(r'[a-z0-9+.-]+,[0-9]+,[S ][LHM ][? ][F ],[0-9a-zA-Z.+:~-]*,[0-9a-zA-Z.+:~ -]*',
                             line), 'invalid package record')
        name, idx, status, version, extra = line.split(',')
        index = int(idx)
        require(index < len(ids) and idx == str(index) and name not in aliases, 'unexpected index or binary')
        require((name, index) not in seen, 'duplicate package advisory')
        seen.add((name, index))
        if name != 'rapidjson':
            require(not NAME.search(name) and ids[index] not in TEXT, 'unmapped package or advisory')
            continue
        key = ids[index]
        require(key in TEXT and key not in result and sha(entries[index].encode()) == TEXT[key],
                'new, changed or repeated advisory')
        if key == BACKPORT:
            require((status, version, extra) == ('S   ', '', ''), 'recheck Debian and retire backport')
        else:
            require((status, version, extra) == ('S  F', FIXES[key][0], ''), 'Debian fix changed')
            run('dpkg', '--compare-versions', VERSION, 'ge', version)
        result[key] = {'vendorRow': line, 'entrySha256': TEXT[key], 'vendorFixedVersion': version or None}
    require(result.keys() == TEXT.keys(), 'incomplete RapidJSON coverage')
    require({ids[i] for i, e in enumerate(entries) if NAME.search(e)} == result.keys(),
            'unmapped RapidJSON advisory')
    return {'url': FEED, 'lastModified': modified, 'sha256': sha(data), 'records': result}


def current(folder):
    path = folder / 'sid.debsecan'
    code, modified, declared, size = fetch(FEED, path, 8 << 20).decode().splitlines()
    data = path.read_bytes()
    require(code == '200' and str(len(data)) == size == declared, 'incomplete fetch')
    return observation(data, modified)

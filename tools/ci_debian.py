"""Check the exact RapidJSON source against Debian's public debsecan v1 feed."""

import hashlib
from pathlib import Path
import re
import subprocess
import zlib


FEED = 'https://security-tracker.debian.org/tracker/debsecan/release/1/sid'


class OpenDebianSource(ValueError):
    """An explicitly open source row still rejects the original distribution package."""

    def __init__(self, identifier, row):
        super().__init__('review Debian security status before updating the routing image')
        self.identifier = identifier
        self.row = row


def verify_debian(data, version):
    stream = zlib.decompressobj()
    raw = stream.decompress(data, 64 * 1024 * 1024)
    if not stream.eof or stream.unused_data or stream.unconsumed_tail:
        raise ValueError('incomplete or oversized Debian feed')
    identifiers, packages, _ = raw.decode().split('\n\n')
    title, *entries = identifiers.splitlines()
    if title != 'VERSION 1' or version != '1.1.0+dfsg2-7.8':
        raise ValueError('unexpected Debian format or source version')
    checked = {}
    for line in packages.splitlines():
        if line.partition(',')[0] != 'rapidjson':
            continue
        _, index, status, fixed, extra = line.split(',', 4)
        if (not index.isdigit() or int(index) >= len(entries) or status != 'S  F'
                or not re.fullmatch(r'[0-9][0-9A-Za-z.+:~-]*', fixed)
                or subprocess.run(['dpkg', '--compare-versions', version, 'ge', fixed], timeout=5).returncode):
            # Same rejection. Only an exact open source record has a typed diagnostic.
            if (status == 'S   ' and not fixed and not extra and re.fullmatch('0|[1-9][0-9]{0,8}', index)
                    and int(index) < len(entries)):
                identifier = entries[int(index)].partition(',')[0]
                if re.fullmatch(r'CVE-[0-9]{4}-[0-9]{4,}', identifier):
                    raise OpenDebianSource(identifier, line)
            raise ValueError('review Debian security status before updating the routing image')
        identifier = entries[int(index)].partition(',')[0]
        if not re.fullmatch(r'CVE-[0-9]{4}-[0-9]{4,}', identifier) or identifier in checked:
            raise ValueError('invalid Debian advisory identifier')
        checked[identifier] = fixed
    if len(checked) < 5:
        raise ValueError('incomplete RapidJSON coverage')
    return {'url': FEED, 'sha256': hashlib.sha256(data).hexdigest(),
            'package': 'rapidjson', 'version': version, 'fixed': checked}


def download(destination: Path):
    subprocess.run(['curl', '-q', '-fsSL', '--proto', '=https', '--proto-redir', '=https',
                    '--retry', '2', '--max-time', '60', '--max-filesize', '8388608',
                    '--output', destination, FEED], check=True, timeout=200)
    return destination.read_bytes()

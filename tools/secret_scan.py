#!/usr/bin/env python3
"""Reject committed credential material without a third-party scanner."""

import re
import subprocess
import sys
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
MARKERS = (
    '-----BEGIN ' + 'OPENSSH ' + 'PRIVATE KEY-----',
    '-----BEGIN ' + 'RSA ' + 'PRIVATE KEY-----',
    '-----BEGIN ' + 'PRIVATE KEY-----',
    '-----BEGIN ' + 'CERTIFICATE-----',
)
TOKEN = re.compile(r'\b(?:AKIA[0-9A-Z]{16}|gh[pousr]_[A-Za-z0-9]{36}|xox[baprs]-[A-Za-z0-9-]{10,})\b')


def findings_in_text(path, text):
    found = []
    for marker in MARKERS:
        if marker in text:
            found.append(f'{path}: {marker.split()[1]}')
    for match in TOKEN.findall(text):
        found.append(f'{path}: {match[:4]}…')
    return found


def tracked_files():
    result = subprocess.run(['git', 'ls-files', '-z'], cwd=ROOT, check=True, capture_output=True)
    return [ROOT / item.decode() for item in result.stdout.split(b'\0') if item]


def scan_repository():
    found = []
    for path in tracked_files():
        if not path.is_file() or path.is_symlink():
            continue
        data = path.read_bytes()
        if b'\0' in data:
            continue
        found.extend(findings_in_text(path.relative_to(ROOT).as_posix(), data.decode('utf-8', 'replace')))
    return found


def main():
    found = scan_repository()
    if found:
        print('\n'.join(found), file=sys.stderr)
        return 1
    print('ok - no tracked credential markers')
    return 0


if __name__ == '__main__':
    sys.exit(main())

"""Two primary Debian publications. Neither the Debian package nor this feed is modified."""

import json
import re
from datetime import datetime, timezone
from email.utils import format_datetime, parsedate_to_datetime

from advisories import BACKPORT, FIXES, current
from lineage import VERSION, fetch, pinned, regular, require, sha

TRACKER = 'https://security-tracker.debian.org/tracker/data/json'
# Full source record (including descriptions and all suites). Not an exception list.
PROFILE = 'bfcb3761549accad887dc92d6ba0f638d5c6ee266e5079ef4da22ed295973401'
NAME = re.compile(r'rapid[ ._-]*json', re.I)
IDENTIFIER = re.compile(r'(CVE-[0-9]{4}-[0-9]{4,}|TEMP-[0-9]+-[A-F0-9]+)')
RELEASE = {'status': str, 'urgency': str, 'repositories': dict, 'fixed_version': str,
           'nodsa': str, 'nodsa_reason': str, 'next_point_update': bool}


def unique(items):
    data = dict(items)
    require(len(data) == len(items), 'repeated JSON key')
    return data


def invalid_number(_):
    raise ValueError('non-finite number')


def decode(data):
    return json.loads(data.decode('utf-8'), object_pairs_hook=unique, parse_constant=invalid_number)


def validate(records):
    count = 0
    require(isinstance(records, dict) and len(records) >= 4348, 'partial package index')
    for name, entries in records.items():
        require(re.fullmatch('[a-z0-9+.-]+', name) and isinstance(entries, dict) and entries,
                'invalid source entry')
        count += len(entries)
        for identifier, entry in entries.items():
            require(IDENTIFIER.fullmatch(identifier) and isinstance(entry, dict) and
                    entry.keys() <= {'description', 'scope', 'debianbug', 'releases'} and
                    isinstance(entry.get('description', ''), str) and isinstance(entry.get('scope', ''), str)
                    and type(entry.get('debianbug', 0)) is int and isinstance(entry.get('releases'), dict)
                    and entry['releases'], 'malformed advisory')
            if NAME.search(name) or NAME.search(entry.get('description', '')) or identifier in FIXES or identifier == BACKPORT:
                require(name == 'rapidjson', 'unmapped source or advisory')
            for suite, state in entry['releases'].items():
                require(suite in {'bookworm', 'trixie', 'forky', 'sid'} and isinstance(state, dict)
                        and {'status', 'urgency', 'repositories'} <= state.keys() <= RELEASE.keys()
                        and all(type(value) is RELEASE[key] for key, value in state.items())
                        and state['status'] in {'open', 'resolved', 'undetermined'}
                        and ('fixed_version' in state) == (state['status'] == 'resolved')
                        and state['repositories'] and all(isinstance(r, str) and r
                                                           for r in state['repositories'].values()),
                        'malformed release')
    require(count >= 92599, 'partial advisory index')
    return records['rapidjson']


def reconcile(entries, vendor):
    require(entries.keys() == vendor['records'].keys() == FIXES.keys() | {BACKPORT}, 'coverage changed')
    for key, definition in entries.items():
        sid = definition['releases']['sid']
        fixed = FIXES[key][0] if key in FIXES else None
        require(sid['repositories'] == {'sid': VERSION}
                and sid['status'] == ('resolved' if fixed else 'open')
                and sid.get('fixed_version') == vendor['records'][key]['vendorFixedVersion'] == fixed,
                'retire backport or re-evaluate source requirements')
    require(sha(json.dumps(entries, sort_keys=True, separators=(',', ':')).encode()) == PROFILE,
            'review changed source record')
    return {key: entry['releases']['sid'] for key, entry in entries.items()}


def tracker(data, modified, vendor):
    stamp = parsedate_to_datetime(modified)
    require(format_datetime(stamp, usegmt=True) == modified and
            0 <= (datetime.now(timezone.utc) - stamp).total_seconds() <= 6 * 3600,
            'stale or future tracker')
    entries = validate(decode(data))
    return {'url': TRACKER, 'lastModified': modified, 'sha256': sha(data),
            'sourceRecordSha256': PROFILE, 'sid': reconcile(entries, vendor)}


def observe(folder):
    vendor = current(folder)
    path = folder / 'tracker.json'
    status, modified, length, received = fetch(TRACKER, path, 128 << 20).decode().splitlines()
    data = regular(path)
    require(status == '200' and length == received == str(len(data)), 'incomplete tracker')
    comparison = tracker(data, modified, vendor)
    pinned(folder / 'sid.debsecan', vendor['sha256'])
    return {'source': 'rapidjson', 'version': VERSION, 'officialFixAvailable': False,
            'debsecan': vendor, 'tracker': comparison}

"""Only synthetic full sets. All successful snapshots, drills and restores use backup.py."""
from dataclasses import dataclass
import json
import os
import sys
from uuid import uuid4

from history import ANCHOR, ATTACHMENT, PAYLOAD, TENANTS
from prepare import require
from projects import run_backup
from recovery.feedback_active import ACTIVE_PROFILE, verify_active_restored_rows
from recovery.source import (PORTAL_INERT, PORTAL_LEGACY, PORTAL_PROFILE_CURRENT,
                             barrier, fingerprints, restore_profile, tables)
from recovery.vault import Vault, digest, encode, pack, policy, read_file, write_file

PROFILES = {'legacy': PORTAL_LEGACY, 'three': PORTAL_INERT, 'inert': PORTAL_PROFILE_CURRENT, 'active': ACTIVE_PROFILE}


def rows(db, profile):
    names = tables(db, profile=profile)
    with barrier(db, names):
        require(tables(db, profile=profile) == names)
        return fingerprints(db, names)


@dataclass(frozen=True)
class Generation:
    name: str
    manifest: dict
    checksum: str
    dump: str

    def confirm(self, vault, app, profile):
        manifest, files, checksum = vault.load(self.name)
        require(self.manifest == manifest and self.checksum == checksum
                and self.dump == digest(files['database.dump'])
                and restore_profile(manifest, app) == profile
                and manifest['tenants'] == TENANTS
                and files['objects/' + ATTACHMENT] == PAYLOAD
                and files['config/extra/site.json'] == encode({'synthetic': True})
                and files['config/appsettings.json'] == read_file(app / 'appsettings.json'))
        return files

    def verify_db(self, db, profile):
        if profile == ACTIVE_PROFILE:
            verify_active_restored_rows(db, self.manifest)
        require(rows(db, profile) == self.manifest['rows'])


class FullSets:
    def __init__(self, work, apps, label):
        self.work, self.apps, self.label = work, apps, label
        self.reader = work / 'reader'
        self.writer = self.reader if label == 'active' else work / label
        self.profile = PROFILES[label]
        self.app = apps[label]
        self.folder = work / (label + '-data')
        self.folder.mkdir(mode=0o700)
        self.path = self.folder / 'vault'
        self.key = self.folder / 'keys' / 'aes'
        self.config = self.folder / 'policy.json'
        self.path.mkdir(mode=0o700)
        self.key.parent.mkdir(mode=0o700)
        write_file(self.config, encode({'installation': str(uuid4()), 'anchor': ANCHOR,
                                       'attachments': {ATTACHMENT: digest(PAYLOAD)}, 'configuration': ['site.json'],
                                       'intervalSeconds': 600, 'rpoSeconds': 900, 'rtoSeconds': 14400, 'keep': 2}))
        require(self.cli('keygen') == {'result': 'created'})
        self.vault = Vault(self.path, self.key, policy(self.config))

    def cli(self, action, *, source=None, tool=None, app=None, archive=None, target=None, vault=None,
            key=None, config=None, reject=False):
        require(action in ('keygen', 'snapshot', 'status', 'restore', 'drill'))
        require((source is not None) == (action == 'snapshot'))
        args = [sys.executable, '-B', str((tool or self.reader) / 'tools/backup.py'), action,
                '--key', key or self.key, '--policy', config or self.config, '--vault', vault or self.path,
                '--source', source or self.folder / 'offline', '--application', app or self.app]
        if archive:
            args.extend(['--archive', archive])
        if target:
            args.extend(['--destination', target])
        result = run_backup(args, self.folder)
        if reject:
            require(result.returncode == 1 and not result.stdout and 0 < len(result.stderr) < 512)
            return result.stderr.decode().strip()
        require(result.returncode == 0 and not result.stderr)
        return json.loads(result.stdout)

    def snapshot(self, source, db):
        expected = rows(db, self.profile)
        result = self.cli('snapshot', source=source, tool=self.writer)
        name = result['set']
        require(result == {'set': name, 'result': 'pending'} and self.vault.latest() == name)
        self.cli('status', reject=True)
        manifest, files, checksum = self.vault.load(name)
        require(manifest['rows'] == expected and not (self.path / (name + '.ok')).exists())
        generation = Generation(name, manifest, checksum, digest(files['database.dump']))
        generation.confirm(self.vault, self.app, self.profile)
        generation.verify_db(db, self.profile)
        return generation

    def recover(self, generation, target=None):
        generation.confirm(self.vault, self.app, self.profile)
        proof = self.cli('restore' if target else 'drill', archive=generation.name, target=target)
        require(self.vault.verified(generation.name) == proof and proof['sha256'] == generation.checksum
                and proof['tenants'] == len(TENANTS) and proof['objects'] == 1
                and proof['tables'] == len(generation.manifest['rows']))
        if target:
            require(json.loads(read_file(target / 'verified.json', private=True)) == proof)
        if self.vault.latest() == generation.name:
            require(self.cli('status')['sha256'] == generation.checksum)
        generation.confirm(self.vault, self.app, self.profile)

    def negative_copy(self, generation, folder, *, update=None, alternate=None):
        # Deliberately invalid copies never replace an original or its proof.
        folder.mkdir(mode=0o700)
        name = generation.name
        if update is None and alternate is None:
            write_file(folder / name, read_file(self.path / name, private=True))
        else:
            manifest, files, _ = self.vault.load(name)
            copy = Vault(folder, self.key, self.vault.settings)
            copy.seal(name, pack(manifest | (update or {}), files | (alternate or {})))

    def wrong_pairs(self, generation):
        folder = self.folder / (generation.name + '-pairs')
        self.negative_copy(generation, folder)
        for label, app in self.apps.items():
            if label != self.label:
                self.reject_before_target(generation, folder, app=app, reason='Hostversion stimmt nicht.')
        generation.confirm(self.vault, self.app, self.profile)

    def reject_before_target(self, generation, folder, *, reason, **options):
        target = self.folder / 'must-stay-absent'
        require(not os.path.lexists(target))
        error = self.cli('restore', vault=folder, archive=generation.name, target=target, reject=True, **options)
        require(not os.path.lexists(target) and not (folder / (generation.name + '.ok')).exists())
        require(reason == error)


def distinct(a, b):
    require(a.name != b.name and a.checksum != b.checksum and a.dump != b.dump
            and a.manifest['snapshot'] < b.manifest['snapshot']
            and a.manifest['application'] == b.manifest['application'])
    first, later = a.manifest['rows'], b.manifest['rows']
    require(first.keys() == later.keys())
    require({key for key in first if first[key] != later[key]} == {
        'portal.case_grant', 'portal.case_rating', 'portal.feedback_release_gate',
        'portal.feedback_terminal_claim', 'portal.feedback_receipt', 'portal.feedback_revocation'})

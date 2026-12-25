"""Isolated encrypted full-manifest compatibility fixtures, not a DB restore.

Run with an extracted reviewed predecessor tools/recovery/vault.py:
  python3 -B tests/integration/recovery_manifest_format_test.py PREDECESSOR_FILE
The predecessor bytes are pinned before execution. No external service or
existing archive, key, account or database is used.
"""
import hashlib
import io
from pathlib import Path
import sys
import tempfile
import types
import unittest
from uuid import uuid4
import zipfile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools'))
try:
    from recovery import vault as current
finally:
    sys.path.pop(0)

PREDECESSOR_BLOB = 'f433db487172977d0f0c59b21a4303b2d2ca4e02'


def predecessor(path):
    raw = current.read_file(path, limit=65536)
    identity = hashlib.sha1(b'blob ' + str(len(raw)).encode() + b'\0' + raw,
                            usedforsecurity=False).hexdigest()
    if identity != PREDECESSOR_BLOB:
        raise RuntimeError('Unexpected predecessor source bytes.')
    module = types.ModuleType('reviewed_predecessor_vault')
    exec(compile(raw, str(path), 'exec'), module.__dict__)
    return module


def replace_inventory(payload, transform):
    # Only the synthetic authenticated test fixtures, never an old real set.
    output = io.BytesIO()
    with zipfile.ZipFile(io.BytesIO(payload)) as source, zipfile.ZipFile(output, 'w') as destination:
        for name in source.namelist():
            data = source.read(name)
            destination.writestr(name, transform(data) if name == 'inventory.json' else data)
    return output.getvalue()


class FullManifestFormatTests(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(prefix='craftos-manifest-format-')
        self.addCleanup(scratch.cleanup)
        root = Path(scratch.name).resolve()
        target, keys = root / 'vault', root / 'keys'
        target.mkdir(mode=0o700)
        keys.mkdir(mode=0o700)
        key = keys / 'aes'
        current.new_key(key)
        self.settings = {'installation': str(uuid4()), 'anchor': str(uuid4()),
                         'attachments': {}, 'configuration': [], 'keep': 2,
                         'intervalSeconds': 600, 'rpoSeconds': 900, 'rtoSeconds': 14400}
        self.target = target
        self.vault = current.Vault(target, key, self.settings)
        self.old = OLD.Vault(target, key, self.settings)
        self.files = {'database.dump': b'synthetic-format-only-not-a-database',
                      'config/appsettings.json': b'{}',
                      'config/policy.json': current.encode(self.settings),
                      'keys/synthetic-test-key': b'synthetic-not-an-identity-key'}
        self.legacy = {'format': 1, 'snapshot': 1766620800.0, 'site': self.settings['installation'],
                       'tenants': [self.settings['anchor']], 'rows': {},
                       'application': 'a' * 64}
        self.latest = self.legacy | {'format': 2, 'portal_profile': current.PORTAL_PROFILE_CURRENT,
                                     'portal_migrations': list(current.PORTAL_MIGRATIONS_CURRENT)}

    def seal(self, fields, *, legacy=False, transform=None):
        implementation = OLD if legacy else current
        writer = self.old if legacy else self.vault
        name = f'{1:020d}-{uuid4().hex}.cob'
        manifest = fields | {'set': name}
        payload = implementation.pack(manifest, self.files)
        if transform is not None:
            payload = replace_inventory(payload, transform)
        digest = writer.seal(name, payload)
        return name, manifest, digest

    def reject(self, fields, transform=None):
        name, _, _ = self.seal(fields, transform=transform)
        with self.assertRaises(current.RecoveryError):
            self.vault.load(name)

    def verify_proof(self, name, manifest, fingerprint, vault, implementation):
        proof = {'set': name, 'sha256': fingerprint, 'snapshot': manifest['snapshot'],
                 'scope': implementation.scope(self.settings), 'result': 'verified'}
        vault.seal(name + '.ok', implementation.encode(proof))
        self.assertEqual(self.vault.verified(name), proof)
        return proof

    def test_exact_legacy_ciphertext_and_proof_unchanged(self):
        name, manifest, fingerprint = self.seal(self.legacy, legacy=True)
        raw = (self.target / name).read_bytes()
        self.assertTrue(raw.startswith(OLD.MAGIC))
        self.assertEqual(self.old.load(name), (manifest, self.files, fingerprint))
        self.assertEqual(self.vault.load(name), (manifest, self.files, fingerprint))
        proof = self.verify_proof(name, manifest, fingerprint, self.old, OLD)
        self.assertEqual(self.old.verified(name), proof)
        self.assertEqual((self.target / name).read_bytes(), raw)

    def test_current_ciphertext_and_proof_old_tool_rejects(self):
        name, manifest, fingerprint = self.seal(self.latest)
        raw = (self.target / name).read_bytes()
        self.assertEqual(current.MAGIC, OLD.MAGIC)
        self.assertTrue(raw.startswith(OLD.MAGIC))
        self.assertEqual(self.vault.load(name), (manifest, self.files, fingerprint))
        # Actual old loader still rejects format 2 even though envelope decrypts.
        self.assertEqual(self.old.open(name), self.vault.open(name))
        with self.assertRaises(OLD.RecoveryError):
            self.old.load(name)
        self.verify_proof(name, manifest, fingerprint, self.vault, current)
        self.assertEqual((self.target / name).read_bytes(), raw)

    def test_format_must_be_exact_known_integer(self):
        for value in (True, False, '1', '2', 1.0, 2.0, 0, 3, None, [], {}):
            with self.subTest(value=value):
                self.reject(self.legacy | {'format': value})
        self.reject({key: value for key, value in self.legacy.items() if key != 'format'})

    def test_legacy_fields_must_be_exact(self):
        for value in ({'portal_profile': current.PORTAL_PROFILE_CURRENT},
                      {'portal_migrations': list(current.PORTAL_MIGRATIONS_CURRENT)}, {'unknown': 1}):
            with self.subTest(value=value):
                self.reject(self.legacy | value)
        for key in ('snapshot', 'site', 'tenants', 'rows', 'application'):
            with self.subTest(key=key):
                self.reject({k: v for k, v in self.legacy.items() if k != key})

    def test_current_fields_and_profile_must_be_exact(self):
        for key in ('portal_profile', 'portal_migrations'):
            with self.subTest(key=key):
                self.reject({k: v for k, v in self.latest.items() if k != key})
        for profile in ('portal-inert-feedback', 'portal-inert-derived-gate-v1', '', None, 2,
                        {'portal_profile': current.PORTAL_PROFILE_CURRENT}):
            with self.subTest(profile=profile):
                self.reject(self.latest | {'portal_profile': profile})
        self.reject(self.latest | {'unexpected': 'extra'})
        self.reject(self.latest | {'format': 1})

    def test_current_migrations_must_be_exact_and_ordered(self):
        migrations = self.latest['portal_migrations']
        for values in (migrations[:-1], migrations[:3], list(reversed(migrations)),
                       migrations + [migrations[-1]], migrations[:-1] + ['unknown'],
                       migrations[:1] + migrations[:1] + migrations[2:],
                       migrations[:-1] + [None], migrations[:-1] + [{'id': migrations[-1]}],
                       ','.join(migrations), {}, 5, None):
            with self.subTest(values=values):
                self.reject(self.latest | {'portal_migrations': values})

    def test_existing_content_fields_have_strict_types(self):
        for field, value in (('snapshot', True), ('snapshot', -1), ('site', []),
                             ('tenants', self.settings['anchor']), ('tenants', []),
                             ('tenants', [self.settings['anchor'], 1]), ('rows', []),
                             ('application', 'A' * 64), ('application', 'a' * 63)):
            with self.subTest(field=field, value=value):
                self.reject(self.latest | {field: value})

    def test_duplicate_and_nonfinite_authenticated_inventory_rejected(self):
        for fields in (self.legacy, self.latest):
            for transform in (
                lambda data: data.replace(b'"format":', b'"format":2,"format":', 1),
                lambda data: data.replace(b'"rows":{}', b'"rows":{"portal.marker":"one","portal.marker":"two"}', 1),
                lambda data: data.replace(b'"snapshot":1766620800.0', b'"snapshot":NaN', 1),
                lambda data: data.replace(b'"snapshot":1766620800.0', b'"snapshot":Infinity', 1),
                lambda data: data.replace(b'"snapshot":1766620800.0', b'"snapshot":1e999', 1),
            ):
                self.reject(fields, transform=transform)
        self.reject(self.latest, transform=lambda data: data.replace(
            b'"portal_profile":', b'"portal_profile":"wrong","portal_profile":', 1))
        self.reject(self.latest, transform=lambda data: data.replace(
            b'"portal_migrations":', b'"portal_migrations":[],"portal_migrations":', 1))

    def test_portable_shared_pack_unpack_unchanged_and_marker_canonical(self):
        # Format-1 portable manifests do not share the full-backup field set.
        manifest, files = {'format': 1, 'portable': True}, {'synthetic.dat': b'x'}
        data = current.pack(manifest, files)
        self.assertEqual(current.unpack(data), (manifest, files))
        self.assertEqual(OLD.unpack(data), (manifest, files))
        self.assertEqual(current.unpack(replace_inventory(
            data, lambda value: value.replace(b'"portable":true', b'"portable":false,"portable":true'))),
            (manifest, files))
        expected_marker = current.encode({'format': 2, 'portal_profile': current.PORTAL_PROFILE_CURRENT,
                                          'portal_migrations': list(current.PORTAL_MIGRATIONS_CURRENT)}) + b'\n'
        source = ROOT / 'src/Host/Web' / current.PORTAL_PROFILE_MARKER
        self.assertEqual(current.PORTAL_PROFILE_MARKER_BYTES, expected_marker)
        self.assertEqual(current.read_file(source, limit=4096), expected_marker)


if __name__ == '__main__':
    if len(sys.argv) != 2:
        sys.exit('Usage: recovery_manifest_format_test.py PREDECESSOR_FILE')
    OLD = predecessor(Path(sys.argv.pop(1)))
    unittest.main()

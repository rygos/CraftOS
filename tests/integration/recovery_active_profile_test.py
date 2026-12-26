"""Isolated #431 metadata and composition checks, without a full restore.

Run with python3 -B tests/integration/recovery_active_profile_test.py.
The application files below are inert fixtures. The PostgreSQL integration
suite tests the identical active operator SQL on the real migrated schema.
"""
from copy import deepcopy
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch
from uuid import uuid4

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools'))
try:
    from recovery import drill, feedback_active as active, feedback_current, source, vault
finally:
    sys.path.pop(0)


def rows(count, salt='synthetic'):
    return f'{count}|' + vault.digest(b'[]' if count == 0 else f'{salt}-{count}'.encode())


class ActiveProfileTests(unittest.TestCase):
    def setUp(self):
        work = tempfile.TemporaryDirectory(prefix='craftos-active-profile-')
        self.addCleanup(work.cleanup)
        self.root = Path(work.name).resolve()
        self.app = self.application('active', active.ACTIVE_MARKER)
        self.prior = self.application('prior', vault.PORTAL_PROFILE_MARKER_BYTES)
        self.legacy = self.application('legacy', None)
        inventory = dict.fromkeys(source.REQUIRED_TABLES | active.ACTIVE_TABLES, rows(0))
        inventory.update({
            'tenancy.tenant': rows(1), 'portal.__ef_migrations_history': rows(6),
            'portal.case_grant': rows(7), 'portal.case_rating': rows(4),
            'portal.feedback_release_gate': rows(6), 'portal.feedback_invitation': rows(7),
            'portal.feedback_terminal_claim': rows(5), 'portal.feedback_receipt': rows(3),
            'portal.feedback_revocation': rows(3),
        })
        self.manifest = {
            'format': 2, 'set': '1'.zfill(20) + '-' + uuid4().hex + '.cob',
            'snapshot': 1766620800.0, 'site': str(uuid4()), 'tenants': [str(uuid4())],
            'rows': inventory, 'application': source.application_id(self.app),
            'portal_profile': active.ACTIVE_PROFILE, 'portal_migrations': list(active.ACTIVE_MIGRATIONS),
        }

    def application(self, name, marker):
        directory = self.root / name
        directory.mkdir(mode=0o700)
        (directory / 'CraftOS.Host.dll').write_bytes(b'inert test fixture ' + name.encode())
        (directory / 'appsettings.json').write_bytes(b'{}')
        if marker is not None:
            (directory / vault.PORTAL_PROFILE_MARKER).write_bytes(marker)
        return directory

    def reject(self, **fields):
        with self.assertRaises(vault.RecoveryError):
            active.active_restore_profile(self.manifest | fields, self.app)

    def test_fixed_contracts_and_canonical_markers(self):
        marker = vault.PORTAL_PROFILE_MARKER
        self.assertEqual((ROOT / 'src/Host/Web' / marker).read_bytes(), vault.PORTAL_PROFILE_MARKER_BYTES)
        self.assertEqual((Path(__file__).parent / 'feedback-active-v1' / marker).read_bytes(), active.ACTIVE_MARKER)
        self.assertNotEqual(active.ACTIVE_MARKER, vault.PORTAL_PROFILE_MARKER_BYTES)
        self.assertEqual(active.ACTIVE_MIGRATIONS, (*vault.PORTAL_MIGRATIONS_CURRENT, '20261226013500_FeedbackAccess'))
        self.assertEqual(active.ACTIVE_TABLES, source.PORTAL_BASE_TABLES | source.FEEDBACK_TABLES_CURRENT)
        migration = ROOT / 'src/Modules/CustomerPortal/Infrastructure/Migrations'
        frozen = (migration / '20261226013500_FeedbackAccess.Predecessor.sql').read_text()
        self.assertIn(feedback_current.verify_current_feedback_catalog().rstrip(), frozen)
        contract = active._operator_sql()
        self.assertIn('ISOLATION LEVEL REPEATABLE READ READ ONLY', contract)
        self.assertTrue(contract.endswith('ROLLBACK;\n'))
        # Logical catalog projection is identical. Expected values stay separate.
        common = frozen[frozen.index('WITH\n    relations AS'):frozen.index('    expected(part,entries,digest)')]
        self.assertIn(common, contract)
        self.assertIn(',\n'.join(f"            '{name}'" for name in active.ACTIVE_MIGRATIONS), contract)
        self.assertNotIn(active.ACTIVE_MIGRATIONS[-1], frozen)

    def test_valid_open_closed_annotated_and_empty_profiles(self):
        original = deepcopy(self.manifest)
        self.assertEqual(active.active_restore_profile(self.manifest, self.app), active.ACTIVE_PROFILE)
        self.assertEqual(self.manifest, original)
        for gates, issued, claims, receipts, revoked in (
            (0, 0, 0, 0, 0), (1, 1, 0, 0, 0), (1, 1, 1, 0, 1),
            (1, 1, 1, 1, 0), (1, 1, 1, 1, 1), (1, 3, 2, 0, 0), (1, 3, 3, 1, 1),
        ):
            inventory = self.manifest['rows'] | {
                'portal.feedback_release_gate': rows(gates), 'portal.feedback_invitation': rows(issued),
                'portal.feedback_terminal_claim': rows(claims), 'portal.feedback_receipt': rows(receipts),
                'portal.feedback_revocation': rows(revoked),
            }
            self.assertEqual(active.active_restore_profile(self.manifest | {'rows': inventory}, self.app),
                             active.ACTIVE_PROFILE)

    def test_no_fallback_on_missing_or_substituted_profile(self):
        for field in self.manifest:
            invalid = self.manifest.copy()
            del invalid[field]
            with self.assertRaises(vault.RecoveryError):
                active.active_restore_profile(invalid, self.app)
        for value in (True, 1, 2.0, 3, '2', None):
            self.reject(format=value)
        for value in (True, 0, -1, float('inf'), float('nan'), '1'):
            self.reject(snapshot=value)
        for value in (None, '', vault.PORTAL_PROFILE_CURRENT, active.ACTIVE_PROFILE + ' '):
            self.reject(portal_profile=value)
        for index in range(6):
            ids = list(active.ACTIVE_MIGRATIONS)
            ids[index] += '_substitute'
            self.reject(portal_migrations=ids)
        for value in (None, active.ACTIVE_MIGRATIONS, list(active.ACTIVE_MIGRATIONS[:-1]),
                      list(reversed(active.ACTIVE_MIGRATIONS)), [*active.ACTIVE_MIGRATIONS, 'extra']):
            self.reject(portal_migrations=value)
        for value in ([], [None], ['wrong'], self.manifest['tenants'] * 2):
            self.reject(tenants=value)
        self.reject(set='../invalid.cob')
        self.reject(site='invalid')
        self.reject(extra='unreviewed')
        self.reject(application='a' * 64)
        for app in (self.prior, self.legacy):
            with self.assertRaises(vault.RecoveryError):
                active.active_restore_profile(self.manifest, app)
            with self.assertRaises(vault.RecoveryError):
                active.active_restore_profile(self.manifest | {'application': source.application_id(app)}, app)

    def test_shared_rehearsal_still_rejects_candidate_before_target_or_service(self):
        target = self.root / 'target'
        for app in (self.app, self.prior, self.legacy):
            with patch.object(drill, 'command') as command, self.assertRaises(vault.RecoveryError):
                drill.isolated(target, app, self.manifest, {}, temporary=True)
            command.assert_not_called()
            self.assertFalse(target.exists())

    def test_probe_rejects_a_changed_local_sql_file_before_execution(self):
        with patch.object(active, 'read_file', return_value=b'SELECT true;'), \
             patch.object(active, 'sql') as command, self.assertRaises(vault.RecoveryError):
            active.verify_active_feedback_history(object())
        command.assert_not_called()

    def test_strict_marker_bytes_even_if_application_digest_matches(self):
        path = self.app / vault.PORTAL_PROFILE_MARKER
        for value in (b'', b'{}', active.ACTIVE_MARKER[:-1], active.ACTIVE_MARKER + b'\n',
                      b' ' + active.ACTIVE_MARKER, b'x' * 1025, vault.PORTAL_PROFILE_MARKER_BYTES):
            path.write_bytes(value)
            self.reject(application=source.application_id(self.app))
        path.unlink()
        self.reject(application=source.application_id(self.app))
        path.symlink_to(self.prior / vault.PORTAL_PROFILE_MARKER)
        self.reject()
        path.unlink()
        path.write_bytes(active.ACTIVE_MARKER)
        (self.app / 'CraftOS.Host.dll').write_bytes(b'another build')
        self.reject()

    def test_impossible_counts_and_malformed_fingerprints(self):
        original = self.manifest['rows']
        for key in active.ACTIVE_TABLES | {'tenancy.tenant'}:
            self.reject(rows={k: v for k, v in original.items() if k != key})
        for name in ('portal.unregistered', 'portal.extra.trick', 'other_schema.history', 'portal.X', 'portal.\n'):
            self.reject(rows=original | {name: rows(0)})
        for name, count in (
            ('__ef_migrations_history', 5), ('case_grant', 5), ('case_rating', 8), ('order_confirmation', 8),
            ('feedback_release_gate', 0), ('feedback_release_gate', 8), ('feedback_invitation', 5),
            ('feedback_invitation', 13), ('feedback_terminal_claim', 3), ('feedback_terminal_claim', 8),
            ('feedback_receipt', 5), ('feedback_revocation', 0), ('feedback_revocation', 5),
        ):
            self.reject(rows=original | {'portal.' + name: rows(count)})
        for value in (None, 3, [], '1|x', '01|' + 'a' * 64, '-1|' + 'a' * 64, '1|' + 'A' * 64,
                      rows(1) + '\n', '0|' + 'a' * 64, '6|' + vault.digest(b'[]'), rows(2**63),
                      '9' * 5000 + '|' + 'a' * 64):
            self.reject(rows=original | {'portal.feedback_release_gate': value})

    def test_inactive_and_legacy_validators_remain_separate(self):
        with self.assertRaises(vault.RecoveryError):
            vault.validate_full_manifest(self.manifest)
        with self.assertRaises(vault.RecoveryError):
            source.restore_profile(self.manifest, self.app)
        for profile, app, private, migrations in (
            (source.PORTAL_LEGACY, self.legacy, set(), 2),
            (source.PORTAL_INERT, self.legacy, source.FEEDBACK_TABLES, 3),
            (vault.PORTAL_PROFILE_CURRENT, self.prior, source.FEEDBACK_TABLES_CURRENT, 5),
        ):
            older = deepcopy(self.manifest)
            older['application'] = source.application_id(app)
            older['rows']['portal.__ef_migrations_history'] = rows(migrations)
            for name in source.FEEDBACK_TABLES_CURRENT:
                if name in private:
                    older['rows'][name] = rows(0)
                else:
                    del older['rows'][name]
            if migrations < 5:
                older['format'] = 1
                del older['portal_migrations'], older['portal_profile']
            else:
                older['portal_profile'] = profile
                older['portal_migrations'] = list(vault.PORTAL_MIGRATIONS_CURRENT)
            self.assertEqual(source.restore_profile(older, app), profile)
            with self.assertRaises(vault.RecoveryError):
                active.active_restore_profile(older, app)
            with self.assertRaises(vault.RecoveryError):
                source.restore_profile(older, self.app)
            for name in private:
                with self.assertRaises(vault.RecoveryError):
                    source.restore_profile(older | {'rows': older['rows'] | {name: rows(1)}}, app)

    def test_shared_vault_rejects_authenticated_candidate_without_issuing_proof(self):
        directory, keys = self.root / 'vault', self.root / 'keys'
        directory.mkdir(mode=0o700)
        keys.mkdir(mode=0o700)
        key = keys / 'synthetic'
        vault.new_key(key)
        settings = {'installation': self.manifest['site'], 'anchor': self.manifest['tenants'][0],
                    'configuration': [], 'attachments': {}, 'intervalSeconds': 600,
                    'rpoSeconds': 900, 'rtoSeconds': 14400, 'keep': 2}
        config = self.root / 'policy.json'
        vault.write_file(config, vault.encode(settings))
        archive = vault.Vault(directory, key, settings)
        files = {'database.dump': b'synthetic metadata fixture', 'config/appsettings.json': b'{}',
                 'keys/synthetic': b'fixture', 'config/policy.json': vault.encode(settings)}
        name = archive.start()
        identity = archive.seal(name, vault.pack(self.manifest | {'set': name}, files))
        with self.assertRaises(vault.RecoveryError) as error:
            archive.load(name)
        result = subprocess.run([sys.executable, '-B', ROOT / 'tools/backup.py', 'status', '--key', key,
                                 '--policy', config, '--vault', directory, '--application', self.app],
                                text=True, capture_output=True, timeout=15)
        self.assertEqual((result.returncode, result.stdout), (1, ''))
        self.assertEqual(result.stderr.strip(), str(error.exception))
        self.assertNotIn(name, result.stderr)
        self.assertNotIn(self.manifest['tenants'][0], result.stderr)
        self.assertNotIn(self.manifest['site'], result.stderr)
        self.assertEqual(vault.digest((directory / name).read_bytes()), identity)
        self.assertEqual(set(directory.iterdir()), {directory / name, directory / 'latest'})

    def test_complete_observed_inventory_and_exact_fingerprints(self):
        inventory = self.manifest['rows']
        listed = '\n'.join(sorted(inventory))
        db = object()
        with patch.object(active, 'sql', side_effect=[listed, 't']), \
             patch.object(active, 'fingerprints', return_value=inventory) as compute:
            active.verify_active_restored_rows(db, self.manifest)
            compute.assert_called_once_with(db, sorted(inventory))
        for name in active.ACTIVE_TABLES | {'tenancy.tenant'}:
            count = int(inventory[name].partition('|')[0])
            changed = inventory | {name: rows(max(count, 1), 'different')}
            with patch.object(active, 'sql', side_effect=[listed, 't']), \
                 patch.object(active, 'fingerprints', return_value=changed), self.assertRaises(vault.RecoveryError):
                active.verify_active_restored_rows(db, self.manifest)
        for observed, healthy in ((listed, 'f'), (listed + '\nportal.other', 't'),
                                  (listed + '\nportal.feedback_receipt', 't'), (listed + '\ncrm.extra', 't')):
            with patch.object(active, 'sql', side_effect=[observed, healthy]), \
                 patch.object(active, 'fingerprints') as compute, self.assertRaises(vault.RecoveryError):
                active.verify_active_restored_rows(db, self.manifest)
            compute.assert_not_called()


if __name__ == '__main__':
    unittest.main()

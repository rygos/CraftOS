"""Synthetic tenant archives. The PostgreSQL/HTTP counterpart runs in recovery_smoke."""
from copy import deepcopy
import json
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch
from uuid import UUID

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'tools'))
from recovery import tenant, tenant_m36
from recovery.vault import RecoveryError, encode, new_key, pack, unpack


def uid(number):
    return str(UUID(int=number))


SITE, TENANT, COMPANY, ACTOR, HEADER, SERIES = map(uid, range(1, 7))
INFO = dict(format='tenant-2', profile='crm-assembly-m36-ledger-1', site=SITE, tenant=TENANT, snapshot=123)
HEAD, EDITIONS, DOCS, AUDIT = ('tenancy.' + table + '.json' for table in
                               ('number_series', 'number_edition', 'company_document', 'audit'))


def fixture(value=100):
    scope = dict(tenant_id=TENANT, company_id=COMPANY)
    profile = dict(Country='DE', Version='DE-REGEL-2026.1', From='2026-01-01', Until='2026-12-31',
                   StandardRateBasisPoints=1900, Currency='EUR', Evidence='UStG-12-1/2026-12-17',
                   Review='pending', Purpose='Interner Rechenbeleg zum deutschen Regelsteuersatz')
    common = dict(**scope, letterhead_id=HEADER, profile=profile['Version'])
    edition = dict(**common, series_id=SERIES, evidence=profile['Evidence'], review='pending')
    events = [('tenant.created', None), ('company.created', None), ('module.M36.enabled', None),
              ('letterhead.created', HEADER), ('series.created', SERIES), ('document.issued', uid(10)),
              ('series.updated', SERIES)]

    def document(i, revision, sequence, number):
        snap = dict(Id=uid(i), Edition=revision, Sequence=sequence, Number=number, DocumentDate='2026-04-07',
                    Company='Probe', Letterhead='Werk', Title='Montage', NetCents=50, TaxCents=10,
                    GrossCents=60, Profile=profile, Rounding='cent-away-from-zero-v1')
        return dict(**scope, id=uid(i), request_id=uid(i+10), series_id=SERIES, sequence_number=sequence,
                    document_date=snap['DocumentDate'], title='Montage', net_amount=0.50, tax_amount=0.10,
                    gross_amount=0.60, currency='EUR', snapshot=snap)

    docs = [document(10, 5, 40, 'PROBE-000040')]
    if value is not None:
        events.append(('document.issued', uid(11)))
        docs.append(document(11, 7, value, f'PROBE.{value:04d}'))
    return {table + '.json': b'[]' for table in tenant.TABLES} | {
        'tenancy.tenant.json': encode([dict(id=TENANT, creator_id=ACTOR, name='Probe', request_id=uid(7),
                                            revision=len(events))]),
        'tenancy.company.json': encode([dict(tenant_id=TENANT, id=COMPANY, name='Probe', group_id=None)]),
        'tenancy.company_module.json': encode([dict(**scope, code='M36', enabled=True)]),
        'tenancy.letterhead.json': encode([dict(**scope, id=HEADER, lines='Werk')]),
        HEAD: encode([dict(**common, id=SERIES, prefix='PROBE', next_number=100 if value is None else value + 1)]),
        EDITIONS: encode([dict(**edition, revision=5, next_number=40, mode='automatic', separator='-',
                               digits=6, change_reason=None),
                          dict(**edition, revision=7, next_number=100, mode='manual', separator='.',
                               digits=4, change_reason='Prüfsprung')]),
        DOCS: encode(docs),
        AUDIT: encode([dict(tenant_id=TENANT, company_id=None if i == 1 else COMPANY, actor_id=ACTOR,
                            revision=i, action=action, subject_id=subject, occurred_at='2026-04-07T00:00:00+00:00')
                       for i, (action, subject) in enumerate(events, 1)])}


def change(files, table, fn):
    rows = json.loads(files[table])
    fn(rows)
    return files | {table: encode(rows)}


class TenantM36(unittest.TestCase):
    def setUp(self):
        tmp = TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        key, vault = self.root / 'keys' / 'key', self.root / 'vault'
        key.parent.mkdir(mode=0o700)
        new_key(key)
        vault.mkdir(mode=0o700)
        self.transfer = tenant.transfer_vault(vault, key, SITE, TENANT)

    def stage(self, files, info=INFO, *, denied=False):
        payload = pack(info, files)
        self.transfer.seal(tenant.TRANSFER, payload, replace=True)
        path = self.root / str(len(list(self.root.iterdir())))
        if denied:
            with self.assertRaises(RecoveryError):
                tenant.stage(self.transfer, path)
            self.assertFalse(path.exists())
            return
        result = tenant.stage(self.transfer, path)
        self.assertIs(result['continuationAuthorized'], False)
        scope = json.loads((path / 'scope.json').read_bytes())
        self.assertIs(scope['continuationAuthorized'], False)
        self.assertEqual(scope['recordedHistory'], result['recordedHistory'])
        self.assertEqual(self.transfer.open(tenant.TRANSFER)[0], payload)
        for name in (HEAD, EDITIONS, DOCS, AUDIT):
            self.assertEqual((path / name).read_bytes(), files[name])
        return scope

    def test_two_verified_exports(self):
        for value, live in [(None, 100), (100, 101)]:
            files = fixture(value)
            responses = ['t', encode(tenant_m36.SCHEMA)] + [files[t + '.json'].decode() for t in tenant.TABLES]
            with patch.object(tenant, 'sql', side_effect=responses):
                payload = tenant.tenant_data(None, INFO | {'tenants': [TENANT]}, {}, self.transfer)
            self.assertEqual(unpack(payload), (INFO, files))
            self.assertEqual(self.stage(files)['profile'], INFO['profile'])
            self.stage(change(files, HEAD, lambda r: r[0].update(next_number=41 if live == 100 else 100)), denied=True)

    def test_schema_drift_refused_before_table_read(self):
        for key, value in [('digits', 'bigint'), ('separator', 'character varying(1)?'), ('extra', 'uuid'),
                           ('mode', None)]:
            schema = deepcopy(tenant_m36.SCHEMA)
            if value:
                schema['number_edition'][key] = value
            else:
                del schema['number_edition'][key]
            with patch.object(tenant, 'sql', side_effect=['t', encode(schema)]), self.assertRaises(RecoveryError):
                tenant.tenant_data(None, INFO | {'tenants': [TENANT]}, {}, self.transfer)

    def test_legacy_shapes_retain_their_scope(self):
        files = fixture(None)
        files = change(files, AUDIT, lambda r: r.pop())
        files = change(files, 'tenancy.tenant.json', lambda r: r[0].update(revision=6))
        files = change(files, HEAD, lambda r: r[0].update(next_number=41))
        first = json.loads(files[EDITIONS])[0]
        files[EDITIONS] = encode([{k: v for k, v in first.items() if k not in
                                   ('mode', 'separator', 'digits', 'change_reason')}])
        old = INFO | {'profile': 'crm-assembly-ledger-1'}
        self.assertEqual(self.stage(files, old)['recordedHistory'], old['profile'])
        self.stage(files, denied=True)
        self.stage(fixture(), old, denied=True)
        for tables in (tenant.PRE_CRM_TABLES, tenant.POST_CRM_TABLES):
            info = dict(format='tenant-1', site=SITE, tenant=TENANT, snapshot=123)
            historic = {t + '.json': files[t + '.json'] for t in tables}
            self.assertIs(self.stage(historic, info)['inspectionOnly'], True)
            self.stage(historic | {EDITIONS: fixture()[EDITIONS]}, info, denied=True)

    def test_legacy_edition_stripping_and_document_references(self):
        stripped = fixture()
        stripped[EDITIONS] = encode([{k: v for k, v in row.items() if k not in
                                      ('mode', 'separator', 'digits', 'change_reason')}
                                     for row in json.loads(stripped[EDITIONS])])
        for tables in (tenant.PRE_CRM_TABLES, tenant.POST_CRM_TABLES, tenant.TABLES):
            info = (INFO | {'profile': tenant.OLD_PROFILE} if tables == tenant.TABLES else
                    dict(format='tenant-1', site=SITE, tenant=TENANT, snapshot=123))
            files = {t + '.json': stripped[t + '.json'] for t in tables}
            with self.subTest(files=len(files)):
                self.stage(files, info, denied=True)
                self.stage(change(files, DOCS, lambda r: r[1]['snapshot'].update(Number='PROBE-0100')),
                           info, denied=True)
                # A consistent D6 projection cannot establish its producer or recover removed settings.
                valid = change(files, DOCS, lambda r: r[1]['snapshot'].update(Number='PROBE-000100'))
                self.stage(valid, info)
                wide = change(valid, HEAD, lambda r: r[0].update(next_number=1_000_001))
                wide = change(wide, EDITIONS, lambda r: r[1].update(next_number=1_000_000))
                wide = change(wide, DOCS, lambda r: r[1].update(sequence_number=1_000_000))
                wide = change(wide, DOCS, lambda r: r[1]['snapshot'].update(Sequence=1_000_000, Number='PROBE-1000000'))
                self.stage(wide | {AUDIT: b'[]'}, info)
                self.stage(valid | {HEAD: b'[]', EDITIONS: b'[]', DOCS: b'[]', AUDIT: b'[]'}, info)
                for table, alter in [
                        (EDITIONS, lambda r: r.pop()),
                        (EDITIONS, lambda r: r[1].update(company_id=uid(99))),
                        (EDITIONS, lambda r: r.append(r[1] | {'next_number': 101})),
                        (EDITIONS, lambda r: r[1].update(next_number=101)),
                        (HEAD, lambda r: r[0].update(next_number=100)),
                        (DOCS, lambda r: r.pop()),
                        (DOCS, lambda r: r[1].update(series_id=uid(99))),
                        (DOCS, lambda r: r[1]['snapshot'].pop('Edition')),
                        (DOCS, lambda r: r[1]['snapshot'].update(Id=uid(10))),
                        (DOCS, lambda r: r[1]['snapshot'].update(Sequence='100')),
                        (DOCS, lambda r: r.append(r[1] | {'request_id': uid(99)})),
                        (DOCS, lambda r: r.append(r[1] | {'id': uid(98), 'request_id': uid(99),
                                                         'snapshot': r[1]['snapshot'] | {'Id': uid(98)}}))]:
                    self.stage(change(valid, table, alter), info, denied=True)

    def test_company_creation_and_optional_group(self):
        companies, groups = 'tenancy.company.json', 'tenancy.company_group.json'
        files = fixture()
        self.stage(change(files, companies, lambda r: r.append(r[0] | {'id': uid(99)})), denied=True)
        files = change(files, companies, lambda r: r[0].update(group_id=uid(99)))
        self.stage(files, denied=True)
        group = dict(tenant_id=TENANT, id=uid(99), name='Gruppe')
        self.stage(files | {groups: encode([group])})
        self.stage(files | {groups: encode([group | {'tenant_id': uid(98)}])}, denied=True)
        self.stage(files | {groups: encode([group, group | {'name': 'Andere'}])}, denied=True)

    def test_invalid_document_tokens_fail_before_output(self):
        files = fixture()
        for token in (b'1e9999', b'1e-999999999999999999999999', b'NaN', b'Infinity', b'-Infinity',
                      br'"\ud800"', br'"\udfff"'):
            with self.subTest(token=token):
                self.stage(files | {DOCS: files[DOCS].replace(b'0.5,', token + b',', 1)}, denied=True)

        cents = change(files, DOCS, lambda r: r[0].update(net_amount=0.01, tax_amount=0.0, gross_amount=0.01))
        cents = change(cents, DOCS, lambda r: r[0]['snapshot'].update(NetCents=1, TaxCents=0, GrossCents=1))
        self.stage(cents)
        for token in (b'0e9999', b'0e-9999'):
            self.stage(cents | {DOCS: cents[DOCS].replace(b'0.0,', token + b',', 1)}, denied=True)

    def test_forward_jump_and_exhaustion_no_phantom_claims(self):
        self.stage(fixture(107))
        self.stage(fixture(999_999_999))
        for value in (40, 99, 1_000_000_000):
            self.stage(fixture(value), denied=True)
        self.stage(change(fixture(107), EDITIONS, lambda r: r[1].update(mode='automatic')), denied=True)
        self.stage(change(fixture(), EDITIONS, lambda r: r[0].update(next_number=39)), denied=True)

    def test_rename_and_deactivation_do_not_rewrite_prior_documents(self):
        files = change(fixture(), 'tenancy.company.json', lambda r: r[0].update(name='Neu'))
        self.stage(files, denied=True)
        files = change(files, 'tenancy.company_module.json', lambda r: r[0].update(enabled=False))
        files = change(files, 'tenancy.tenant.json', lambda r: r[0].update(revision=10))
        events = json.loads(files[AUDIT])
        for action in ('company.updated', 'module.M36.disabled'):
            events.append(events[-1] | dict(revision=len(events) + 1, action=action, subject_id=None))
        files[AUDIT] = encode(events[::-1])
        self.stage(files)
        self.stage(change(files, AUDIT, lambda r: r[0].update(revision=8)), denied=True)

    def test_exact_minimum_digits_and_explicit_automatic_mode(self):
        files = change(fixture(), EDITIONS, lambda r: r[-1].update(mode='automatic', digits=1))
        self.stage(files, denied=True)
        files = change(files, DOCS, lambda r: r[-1]['snapshot'].update(Number='PROBE.100'))
        self.stage(files)
        for digits in (0, 10, '1', 1.0, True):
            self.stage(change(files, EDITIONS, lambda r: r[-1].update(digits=digits)), denied=True)
        for reason in (' ', 'x' * 121, 1, 'x' + chr(9) + 'y'):
            self.stage(change(files, EDITIONS, lambda r: r[-1].update(change_reason=reason)), denied=True)

    def test_authenticated_tampering_before_output(self):
        files = fixture()
        for table, fields in [
                (HEAD, dict(profile='other', letterhead_id=uid(99), prefix='BAD', next_number='101')),
                (EDITIONS, dict(mode='auto', next_number=40, separator='/', digits=True, revision=6,
                                change_reason=None, evidence='unknown', review='approved', company_id=uid(99),
                                tenant_id=uid(99), series_id=uid(99), extra=True)),
                (DOCS, dict(sequence_number=101, request_id=uid(20), tax_amount='0.10', currency='USD',
                            net_amount=True, gross_amount=0.61, document_date='2026-04-08', series_id=uid(99))),
                (AUDIT, dict(action='series.updated', subject_id=uid(10), actor_id=uid(99), revision=7))]:
            for key, value in fields.items():
                with self.subTest(table=table, key=key):
                    self.stage(change(files, table, lambda r: r[-1].update({key: value})), denied=True)
            self.stage(change(files, table, lambda r: r.pop()), denied=True)
        for key, value in dict(Number='PROBE.100', Edition=5, Sequence=100.0, Id=uid(10), Title='X',
                               Letterhead='X', Profile={}, Rounding='other', NetCents=51, TaxCents=9).items():
            with self.subTest(key=key):
                self.stage(change(files, DOCS, lambda r: r[-1]['snapshot'].update({key: value})), denied=True)
        self.stage(change(files, DOCS, lambda r: r[0]['snapshot'].update(Number='PROBE.0040')), denied=True)
        self.stage(files | {DOCS: files[DOCS].replace(b'0.5,', b'0.50000000000000001,')}, denied=True)
        self.stage(files | {HEAD: files[HEAD].replace(b'"next_number":', b'"next_number":1,"next_number":')},
                   denied=True)
        self.stage(files | {'catalog.assembly_create_receipt.json': b'[]'}, denied=True)
        self.stage({k: v for k, v in files.items() if k != EDITIONS}, denied=True)
        self.stage(files, INFO | {'profile': 'unknown'}, denied=True)


if __name__ == '__main__':
    unittest.main()

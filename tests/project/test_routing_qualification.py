"""Offline regressions for the derived source. No synthetic image or scan can grant approval."""

from copy import deepcopy
from datetime import datetime, timezone
from email.utils import format_datetime
from hashlib import sha256
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch
import zlib

from tools.ci_debian import OpenDebianSource, verify_debian
from tools.ci_native import sums

ROOT = Path(__file__).resolve().parents[2]
previous = sys.path[:]
try:
    sys.path.insert(0, str(ROOT / 'tools/probes/p05-11'))
    from advisories import BACKPORT, FIXES
    from lineage import NEW, OLD, VERSION
    from preflight import encode, evidence
    from qualify import original_rejection, scan_view, verified_source, verify_vendor
    import reconcile
finally:
    sys.path[:] = previous


class RoutingQualificationTests(unittest.TestCase):
    def setUp(self):
        # Only hashes from the authenticated reconstruction. No third-party source text.
        values = sums(Path(__file__).with_name('routing_header_inputs.sha256').read_text())
        series = {key: dict(headers=paths, debianPatchSha256=values.pop(key + '.patch'))
                  for key, (_, paths) in FIXES.items()}
        self.headers = values
        self.proof = evidence(values, series)

    def test_exact_reconstructed_profile_and_separate_trees(self):
        source = verified_source(self.headers, self.proof)
        original, derived = source['sbom']['components']
        self.assertEqual((original['name'], original['version']), ('rapidjson-dev', VERSION))
        self.assertEqual((derived['name'], derived['version']), ('craftos-rapidjson-headers', 'backport.1'))
        self.assertEqual(len(derived['components']), 35)
        changes = [(a['name'], a['hashes'][0]['content'], b['hashes'][0]['content'])
                   for a, b in zip(original['components'], derived['components'], strict=True) if a != b]
        self.assertEqual(changes, [('rapidjson/schema.h', OLD, NEW)])
        self.assertEqual(source['lineage'].keys(), FIXES.keys() | {BACKPORT})

    def test_unpatched_missing_extra_and_relabelled_headers_fail(self):
        for patch in [{'rapidjson/schema.h': OLD}, {'rapidjson/reader.h': 'a' * 64},
                      {'rapidjson/extra.h': NEW}, {'rapidjson/allocators.h': OLD}]:
            with self.subTest(change=patch), self.assertRaises(ValueError):
                verified_source(self.headers | patch, self.proof)
        with self.assertRaises(ValueError):
            verified_source({k: v for k, v in self.headers.items() if k != 'rapidjson/allocators.h'}, self.proof)

    def test_each_patch_binding_is_required(self):
        for identifier in self.proof:
            changed = deepcopy(self.proof)
            with self.subTest(missing=identifier), self.assertRaises(ValueError):
                changed.pop(identifier)
                verified_source(self.headers, changed)
            changed = deepcopy(self.proof)
            key = 'patchSha256' if identifier == BACKPORT else 'debianPatchSha256'
            changed[identifier][key] = '0' * 64
            with self.subTest(tampered=identifier), self.assertRaises(ValueError):
                verified_source(self.headers, changed)
        with self.assertRaises(ValueError):
            verified_source(self.headers, self.proof | {'CVE-2099-0001': {}})

    def test_original_failure_is_typed_but_never_sufficient(self):
        rows = [f'rapidjson,{i},S  F,{FIXES[k][0]},' for i, k in enumerate(FIXES)]
        opened = 'rapidjson,5,S   ,,'
        ids = [*FIXES, BACKPORT]
        header = 'VERSION 1\n' + '\n'.join(k + ',,fixture' for k in ids) + '\n\n'

        def feed(entries):
            return zlib.compress((header + '\n'.join(entries) + '\n\n').encode())

        raw = feed([*rows, opened])
        records = {BACKPORT: {'vendorRow': opened}}
        with self.assertRaises(OpenDebianSource):
            verify_debian(raw, VERSION)
        self.assertEqual(original_rejection(raw, records)['result'], 'blocked')
        for altered in ([*rows, 'rapidjson,0,S   ,,'], [*rows, opened + 'x'], [*rows, 'rapidjson,5,S  F,9,']):
            with self.assertRaises(ValueError):
                original_rejection(feed(altered), records)
        with self.assertRaises(ValueError):
            original_rejection(raw, {BACKPORT: {'vendorRow': 'other'}})
        fixed = feed([*rows, 'rapidjson,5,S  F,' + VERSION + ','])
        self.assertIn(BACKPORT, verify_debian(fixed, VERSION)['fixed'])
        with self.assertRaisesRegex(ValueError, 'retire'):
            original_rejection(fixed, records)
        with tempfile.TemporaryDirectory() as name:
            folder = Path(name)
            (folder / 'sid.debsecan').write_bytes(raw)
            (folder / 'tracker.json').write_bytes(b'{}')
            observed = {'debsecan': {'records': records, 'sha256': sha256(raw).hexdigest(),
                                     'lastModified': format_datetime(datetime.now(timezone.utc), usegmt=True)},
                        'tracker': {'sha256': sha256(b'{}').hexdigest()}}
            with self.assertRaisesRegex(ValueError, 'incomplete sid feed'):
                verify_vendor(folder, observed)
            for name in ('sid.debsecan', 'tracker.json'):
                path = folder / name
                original = path.read_bytes()
                path.write_bytes(original + b' ')
                with self.assertRaisesRegex(ValueError, 'digest'):
                    verify_vendor(folder, observed)
                path.write_bytes(original)

    def test_tracker_profile_binds_bug_reference_and_all_releases(self):
        fixed = {k: v[0] for k, v in FIXES.items()} | {BACKPORT: None}
        vendor = {'records': {k: {'vendorFixedVersion': v} for k, v in fixed.items()}}
        sid = {k: dict(repositories={'sid': VERSION}, urgency='low', status='resolved' if v else 'open',
                       **({'fixed_version': v} if v else {})) for k, v in fixed.items()}
        other = dict(repositories={'trixie': '1'}, urgency='low', status='open')
        entries = {k: dict(description='fixture', releases=dict(sid=row, trixie=other)) for k, row in sid.items()}
        entries[BACKPORT]['debianbug'] = 42
        # Only this synthetic six-entry fixture, never a live feed.
        fixture = '0ad347adcb1ff1bd52d002628106414995f146770d4aaf86179cb5504554c846'
        with patch.object(reconcile, 'PROFILE', fixture):
            self.assertEqual(reconcile.reconcile(entries, vendor), sid)
            current = entries[BACKPORT]
            for change in (dict(debianbug=41), dict(debianbug=43), dict(description='changed'),
                           dict(releases={'sid': sid[BACKPORT]})):
                with self.subTest(change=change), self.assertRaisesRegex(ValueError, 'source record'):
                    reconcile.reconcile(entries | {BACKPORT: current | change}, vendor)
            missing_bug = deepcopy(entries)
            del missing_bug[BACKPORT]['debianbug']
            with self.assertRaisesRegex(ValueError, 'source record'):
                reconcile.reconcile(missing_bug, vendor)
            for key, change in ((BACKPORT, dict(status='resolved')), (BACKPORT, dict(repositories={'sid': '2'})),
                                ('CVE-2024-38517', dict(fixed_version=VERSION))):
                changed = deepcopy(entries)
                changed[key]['releases']['sid'].update(change)
                with self.subTest(change=change), self.assertRaisesRegex(ValueError, 'source requirements'):
                    reconcile.reconcile(changed, vendor)
            for changed in (entries | {'CVE-2099-1000': current}, {k: v for k, v in entries.items() if k != BACKPORT}):
                with self.assertRaisesRegex(ValueError, 'coverage changed'):
                    reconcile.reconcile(changed, vendor)

    def test_closed_projection_and_unknown_severity(self):
        stamp = '2026-12-28T01:08:34Z'
        row = dict(created=stamp, database=dict.fromkeys(('DownloadedAt', 'UpdatedAt', 'NextUpdate'), stamp),
                   sha256='1' * 64, sbomSha256='2' * 64)
        hit = dict(Severity='LOW', VulnerabilityID='test-record', Description='PRIVATE')
        pkg = dict(Name='PRIVATE', Arch='amd64', Version='1', Identifier={'PURL': 'pkg:deb/ubuntu/example@1'})
        bom = dict(bomFormat='CycloneDX', components=[{'purl': pkg['Identifier']['PURL']}],
                   vulnerabilities=[{'id': hit['VulnerabilityID']}])
        report = dict(Metadata=dict(OS=dict(Family='ubuntu', Name='26.04')),
                      Results=[dict(Type='ubuntu', Packages=[pkg],
                                    Licenses=['PRIVATE'], Vulnerabilities=[hit])])
        result = scan_view('native', row, report, bom)
        self.assertNotIn(b'PRIVATE', encode(result))
        self.assertEqual({'LOW': 1}, result['findings'])
        for field in ('components', 'vulnerabilities'):
            with self.assertRaisesRegex(ValueError, 'inconsistent scan SBOM'):
                scan_view('native', row, report, bom | {field: []})
        extra = bom['components'] + [{'purl': 'pkg:deb/ubuntu/extra@2'}]
        with self.assertRaisesRegex(ValueError, 'inconsistent scan SBOM'):
            scan_view('native', row, report, bom | {'components': extra})
        for severity in ('UNKNOWN', 'HIGH', 'CRITICAL', '', 'PRIVATE'):
            hit['Severity'] = severity
            with self.assertRaises(ValueError):
                scan_view('native', row, report, bom)

        hit.update(Severity='LOW', VulnerabilityID='')
        with self.assertRaisesRegex(ValueError, 'missing advisory ID'):
            scan_view('native', row, report, bom)

    def test_no_public_routing_files_when_stage_missing(self):
        # Stop before engine access and leave unrelated, already approved reports intact.
        with tempfile.TemporaryDirectory() as name:
            folder = Path(name)
            reports = folder / 'backend-reports'
            reports.mkdir()
            sentinel = reports / 'existing.xml'
            sentinel.write_bytes(b'fixture')
            record = folder / 'lab.json'
            record.write_text('{"image":"' + '1' * 64 + '"}')
            status = subprocess.run(['bash', 'tools/ci_scan.sh', 'routing-images', str(reports), 'podman',
                                     str(record)], cwd=ROOT, timeout=10, capture_output=True)
            self.assertNotEqual(status.returncode, 0)
            self.assertEqual(list(reports.iterdir()), [sentinel])
            self.assertEqual(sentinel.read_bytes(), b'fixture')
            self.assertFalse(list(folder.glob('routing-private.*')))

"""Offline contract regressions. No package status or OCI measurement is synthesized as a pass."""

from copy import deepcopy
from datetime import datetime, timedelta, timezone
from email.utils import format_datetime
from pathlib import Path
import sys
import tempfile
import unittest
import zlib

from tests.integration.routing_binary import evidence_hash
from tools.ci_native import PROGRAMS, require_distribution_fix, write_json
from tools.ci_routing import sbom as combined_sbom

PROBE = Path(__file__).resolve().parents[2] / 'tools/probes/p05-11'
previous = sys.path[:]
try:
    sys.path.insert(0, str(PROBE))
    from advisories import BACKPORT, FIXES
    from lineage import DEB, FILES, LOCK, NEW, NOTICE, PATCH, ROOT, VERSION, pinned
    from preflight import sbom
    from receipt import ENTRY, clock, components, config, instant
    from stage import identity, tree, verify_programs
    from reconcile import decode, reconcile, tracker, validate
    from verify_image import CHECK, COMMON, CONSUMERS, PREFIX, USED, compilation, dependencies
finally:
    sys.path[:] = previous


class RoutingCandidateTests(unittest.TestCase):
    def test_pinned_recipe_and_separate_raw_blocker(self):
        pinned(ROOT / 'infrastructure/routing/sources.lock', LOCK)
        pinned(PROBE / 'rapidjson.patch', PATCH)
        pinned(PROBE / 'check.cpp', CHECK)
        ids = [*FIXES, BACKPORT]
        rows = [f'rapidjson,{i},S  F,{FIXES[key][0]},' for i, key in enumerate(FIXES)]
        rows.append('rapidjson,5,S   ,,')
        raw = 'VERSION 1\n' + '\n'.join(k + ',,test' for k in ids) + '\n\n' + '\n'.join(rows) + '\n\n'
        with tempfile.TemporaryDirectory() as folder:
            with self.assertRaisesRegex(ValueError, 'review Debian security status'):
                require_distribution_fix(Path(folder), zlib.compress(raw.encode()), VERSION)
            self.assertFalse(list(Path(folder).iterdir()))

    def test_tracker_schema_and_dates(self):
        for data in (b'{"source":{"a":1,"a":2}}', b'{"a":NaN}', b'{"a":Infinity}'):
            with self.assertRaises(ValueError):
                decode(data)
        with self.assertRaisesRegex(ValueError, 'partial'):
            validate({'rapidjson': {}})
        with self.assertRaisesRegex(ValueError, 'malformed'):
            validate({str(n): {BACKPORT: {'scope': []}} for n in range(4348)})
        for hours in [-7, 1]:
            stamp = format_datetime(datetime.now(timezone.utc) + timedelta(hours=hours), usegmt=True)
            with self.assertRaisesRegex(ValueError, 'stale'):
                tracker(b'{}', stamp, {})

    def test_unproved_or_different_tracker_records_never_pass(self):
        fixed = {k: v[0] for k, v in FIXES.items()} | {BACKPORT: None}
        vendor = {'records': {k: {'vendorFixedVersion': v} for k, v in fixed.items()}}
        records = {k: {'releases': {'sid': {'repositories': {'sid': VERSION},
                                           'status': 'resolved' if v else 'open',
                                           **({'fixed_version': v} if v else {})}}} for k, v in fixed.items()}
        # Even perfectly matching statuses do not prove the full signed-off profile.
        with self.assertRaisesRegex(ValueError, 'source record'):
            reconcile(records, vendor)
        for changed in (records | {'CVE-2099-1000': {}}, {k: v for k, v in records.items() if k != BACKPORT}):
            with self.assertRaisesRegex(ValueError, 'coverage changed'):
                reconcile(changed, vendor)
        for key, patch in ((BACKPORT, {'status': 'resolved'}), (BACKPORT, {'repositories': {'sid': '1'}}),
                           ('CVE-2024-38517', {'fixed_version': VERSION})):
            changed = deepcopy(records)
            changed[key]['releases']['sid'].update(patch)
            with self.assertRaisesRegex(ValueError, 'source requirements'):
                reconcile(changed, vendor)

    def test_real_compiler_inputs_and_per_object_membership_required(self):
        headers = {'rapidjson/' + h: 'a' * 64 for h in USED}
        inputs = {PREFIX + h: 'a' * 64 for h in USED}
        owners = {p: 'rapidjson-dev' for p in inputs}
        commands = '\n'.join('/usr/bin/c++ -o ' + o + ' -c source.cpp' for o in CONSUMERS)
        consumers = ''.join(sorted(o + '\t' + PREFIX + h + '\n' for o, deps in CONSUMERS.items()
                                   for h in deps)).encode()
        compilation(headers, inputs, owners, consumers, commands)
        for bad in (inputs | {PREFIX + 'reader.h': 'b' * 64}, inputs | {'/other/rapidjson/document.h': 'a' * 64},
                    inputs | {PREFIX + 'schema.h': 'a' * 64}, {}):
            with self.assertRaisesRegex(ValueError, 'compiler owner'):
                compilation(headers, bad, owners, consumers, commands)
        with self.assertRaises(ValueError):
            compilation(headers, inputs, owners | {PREFIX + 'reader.h': 'other'}, consumers, commands)
        for change in (consumers * 2, consumers[1:], consumers.replace(b'UPDATER', b'UTIL')):
            with self.assertRaisesRegex(ValueError, 'consumer'):
                compilation(headers, inputs, owners, change, commands)
        for change in ('', commands + ' -DRAPIDJSON_NO_SIZETYPEDEFINE', commands + '\n' + commands,
                       commands.replace('/usr/bin/c++', '/other/c++'), commands.replace(' -o ', ' -m32 -o ')):
            with self.assertRaises(ValueError):
                compilation(headers, inputs, owners, consumers, change)

    def test_depfile_cannot_change_target_or_physical_header(self):
        def check(data):
            dependencies(data, 'verify_table', 'verify_table.cpp', COMMON)
        data = ('verify_table: verify_table.cpp ' + ' '.join(PREFIX + h for h in COMMON)).encode()
        check(data)
        check(data + b' /usr/include/rapidjson/rapidjson.h')
        for bad in (data[1:], data.replace(b'/usr/include/', b'/elsewhere/'),
                    data.replace(b'allocators.h', b'schema.h'), data + b' /usr/other/rapidjson/document.h'):
            with self.assertRaises(ValueError):
                check(bad)

    def test_evidence_binds_names_contents_and_plain_files(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder)
            (path / 'osrm').mkdir()
            file = path / 'osrm/proof'
            file.write_bytes(b'one')
            original = evidence_hash(path)
            file.write_bytes(b'two')
            self.assertNotEqual(original, evidence_hash(path))
            file.write_bytes(b'one')
            moved = file.rename(path / 'osrm/other')
            self.assertNotEqual(original, evidence_hash(path))
            file.symlink_to(moved)
            with self.assertRaises(ValueError):
                evidence_hash(path)

    def test_distinct_input_and_derived_inventory_in_the_build(self):
        # Minimal unit fixture. The live verifier additionally requires both complete manifests.
        expected = sbom({'rapidjson/schema.h': NEW})
        catalog = {'packages': {'rapidjson-dev': {'version': VERSION, 'source': 'rapidjson',
                                                  'sourceSha256': FILES[DEB][1], 'noticeSha256': NOTICE}},
                   'headers': ['rapidjson-dev'], 'tools': {}}
        with tempfile.TemporaryDirectory() as folder:
            reports = Path(folder)
            write_json(reports / 'routing-uapi.json', {})
            write_json(reports / 'routing-rapidjson.cdx.json', expected)
            combined_sbom(reports, catalog, [])
            combined = decode((reports / 'routing-build.cdx.json').read_bytes())
            components(combined, expected)
            with self.assertRaisesRegex(ValueError, 'wrong RapidJSON package'):
                catalog['packages']['rapidjson-dev']['sourceSha256'] = '0' * 64
                combined_sbom(reports, catalog, [])
        self.assertNotEqual(*[c['components'] for c in expected['components']])
        for key in ('licenses', 'properties', 'components'):
            for entry in range(2):
                altered = deepcopy(combined)
                altered['components'][entry][key] = []
                with self.assertRaises(ValueError):
                    components(altered, expected)
        for key in ('components', 'dependencies'):
            with self.assertRaises(ValueError):
                components(combined | {key: combined[key] * 2}, expected)
        combined['dependencies'][-1]['dependsOn'] = ['rapidjson-dev']
        with self.assertRaisesRegex(ValueError, 'ambiguous build'):
            components(combined, expected)

    def test_stage_accepts_only_an_immutable_id_and_plain_measured_files(self):
        self.assertEqual(identity('sha256:' + 'b' * 64), 'b' * 64)
        for tag in ('router:latest', '', 'a' * 63, 'sha256:sha256:' + 'a' * 64):
            with self.assertRaises(ValueError):
                identity(tag)
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            with self.assertRaises(ValueError):
                tree(root)
            file = root / 'first'
            file.write_bytes(b'one')
            first = tree(root)
            file.write_bytes(b'two')
            self.assertNotEqual(tree(root), first)
            (root / 'alias').symlink_to(file)
            with self.assertRaises(ValueError):
                tree(root)

    def test_extraction_only_library_and_actual_runtime_must_match(self):
        programs = {}
        tools = {}
        for name, value in PROGRAMS.items():
            lib = 'libfixture_' + name + '.so'
            item = {'sha256': value, 'needed': [lib]}
            programs[name] = item | {'closure': {lib: {'sha256': 'b' * 64, 'needed': []}}}
            tools[name] = item | {'libraries': {lib: {'sha256': 'b' * 64, 'owner': 'fixture'}}}
        live = {'libraries': programs['osrm-routed']['closure']}
        verify_programs(programs, tools, live)
        for name in PROGRAMS:
            other = deepcopy(programs)
            next(iter(other[name]['closure'].values()))['sha256'] = 'f' * 64
            with self.assertRaisesRegex(ValueError, 'ELF'):
                verify_programs(other, tools, live)
        changed = deepcopy(live)
        next(iter(changed['libraries'].values()))['needed'] = ['additional.so']
        with self.assertRaisesRegex(ValueError, 'runtime'):
            verify_programs(programs, tools, changed)

    def test_full_runtime_not_just_first_entrypoint_argument(self):
        live = {'image': 'b' * 64, 'layers': ['sha256:' + 'a' * 64]}
        settings = {'User': '65532:65532', 'Entrypoint': ENTRY}
        image = {'config': settings, 'os': 'linux', 'architecture': 'amd64',
                 'rootfs': {'type': 'layers', 'diff_ids': live['layers']}}
        data = {'ImageConfig': image, 'DiffIDs': live['layers'], 'ImageID': 'sha256:' + live['image']}
        config('runtime', data, live)
        for key, value in [('User', '0'), ('Cmd', ['other']), ('Entrypoint', ENTRY[:-1]),
                           ('Entrypoint', [*ENTRY[:2], 'other', *ENTRY[3:]])]:
            with self.assertRaises(ValueError):
                config('runtime', data | {'ImageConfig': image | {'config': settings | {key: value}}}, live)
        for patch in [{'os': 'other'}, {'architecture': '386'}, {'rootfs': {}}]:
            with self.assertRaises(ValueError):
                config('runtime', data | {'ImageConfig': image | patch}, live)
        for patch in [{'layers': []}, {'image': 'a' * 64}]:
            with self.assertRaises(ValueError):
                config('runtime', data, live | patch)

    def test_next_update_is_not_db_creation_and_future_stale_or_old_scans_fail(self):
        db = {'Version': 2, 'UpdatedAt': '2026-12-27T19:05:59.730111224Z',
              'DownloadedAt': '2026-12-27T23:39:09.554772592Z', 'NextUpdate': '2026-12-28T19:05:59.730110723Z'}
        start = instant('2026-12-27T23:38:00Z')
        now = instant('2026-12-27T23:40:00Z')

        def check(fields, created='2026-12-27T23:39:15Z'):
            clock({'Trivy': {'Version': '0.77.0'}, 'CreatedAt': created},
                  {'Version': '0.77.0', 'VulnerabilityDB': fields}, start, now)
        check(db)
        for field, value in [('UpdatedAt', db['NextUpdate']), ('UpdatedAt', '2026-12-25T12:00:00Z'),
                             ('DownloadedAt', '2026-12-28T00:00:00Z'), ('NextUpdate', db['DownloadedAt']),
                             ('DownloadedAt', 'not-a-time'), ('Version', 1)]:
            with self.assertRaises(ValueError):
                check(db | {field: value})
        for created in ('2026-12-27T22:00:00Z', '2026-12-27T23:41:01Z'):
            with self.assertRaises(ValueError):
                check(db, created)

"""An empty or unrelated image scan must not qualify as a routing proof."""

from copy import deepcopy
import gzip
from pathlib import Path
import tempfile
import unittest
import zlib

from tools.ci_debian import verify_debian
from tools.ci_native import libraries, status, sums, verify_link
from tools.ci_routing import OSRM, UBUNTU, verify, version


class RoutingProofTests(unittest.TestCase):
    def setUp(self):
        self.base = {'Metadata': {'OS': {'Family': 'ubuntu', 'Name': '26.04'}, 'DiffIDs': UBUNTU.copy()},
                     'Results': [{'Type': 'ubuntu', 'Packages': [{'Name': 'libc6', 'Version': '1', 'Arch': 'amd64'}]},
                                 {'Licenses': [{'Name': 'LGPL-2.1'}]}]}
        self.runtime = deepcopy(self.base)
        self.runtime['Metadata'].update({
            'DiffIDs': [*UBUNTU, 'new-layer'], 'ImageID': 'sha256:' + 'b' * 64,
            'ImageConfig': {'config': {'User': '65532:65532', 'Entrypoint': ['/usr/local/bin/osrm-routed']}}})
        self.record = {'layers': [*UBUNTU, 'new-layer'], 'osrm': OSRM, 'image': 'b' * 64}

    def check(self):
        return verify(self.record, self.base, self.runtime)

    def test_pinned_runtime_and_matching_daemon(self):
        self.assertEqual(self.check(), 1)

    def test_different_running_image_is_rejected(self):
        self.record['layers'][-1] = 'different-layer'
        with self.assertRaisesRegex(ValueError, 'live routing image'):
            self.check()

    def test_changed_configuration_id_with_same_layers_is_rejected(self):
        self.record['image'] = 'a' * 64
        with self.assertRaisesRegex(ValueError, 'image ID'):
            self.check()

    def test_matching_unpinned_base_is_rejected(self):
        for layers in (self.base['Metadata']['DiffIDs'], self.runtime['Metadata']['DiffIDs'], self.record['layers']):
            layers[0] = 'different-base'
        with self.assertRaisesRegex(ValueError, 'pinned base'):
            self.check()

    def test_unverified_binary_is_rejected(self):
        self.record['osrm'] = '0' * 64
        with self.assertRaisesRegex(ValueError, 'OSRM binary'):
            self.check()

    def test_privileged_user_or_different_daemon_is_rejected(self):
        options = self.runtime['Metadata']['ImageConfig']['config']
        for field, value in [('User', '0'), ('Entrypoint', ['/bin/sh'])]:
            old, options[field] = options[field], value
            with self.assertRaisesRegex(ValueError, 'user or daemon'):
                self.check()
            options[field] = old

    def test_added_system_package_is_rejected(self):
        self.runtime['Results'][0]['Packages'].append({'Name': 'apt', 'Version': '1', 'Arch': 'amd64'})
        with self.assertRaisesRegex(ValueError, 'unexpected package'):
            self.check()

    def test_missing_licenses_or_packages_are_rejected(self):
        for index in (0, 1):
            previous = self.base['Results'][index]
            self.base['Results'][index] = {}
            with self.assertRaisesRegex(ValueError, 'missing routing'):
                self.check()
            self.base['Results'][index] = previous

    def test_wrong_distribution_is_rejected(self):
        self.runtime['Metadata']['OS']['Family'] = 'debian'
        with self.assertRaisesRegex(ValueError, 'routing OS'):
            self.check()

    def test_only_exact_package_owners_and_versions_can_be_added(self):
        linked = {('zlib1g', '1:1.3.1-9', 'amd64')}
        package = {'Name': 'zlib1g', 'Version': '1.3.1', 'Epoch': 1, 'Release': '9', 'Arch': 'amd64'}
        self.runtime['Results'][0]['Packages'].append(package)
        self.assertEqual('1:1.3.1-9', version(package))
        self.assertEqual(verify(self.record, self.base, self.runtime, linked), 2)
        for field in ('Epoch', 'Release', 'Arch', 'Name'):
            old, package[field] = package[field], 'different'
            with self.assertRaisesRegex(ValueError, 'unexpected package'):
                verify(self.record, self.base, self.runtime, linked)
            package[field] = old

    def test_elf_closure_must_match_by_name_and_hash(self):
        listing = 'osrm-routed\tlibc.so.6\tlibc6:amd64\t' + 'a' * 64
        self.record['libraries'] = {'libc.so.6': {'sha256': 'a' * 64}}
        self.assertEqual(libraries(listing, self.record)['osrm-routed']['libc.so.6']['owner'], 'libc6')
        for bad in (listing[:-1] + 'b', listing.replace('libc.so.6', 'libz.so.1'), listing + '\n' + listing, ''):
            with self.assertRaises(ValueError):
                libraries(bad, self.record)

    def test_duplicate_or_invalid_checksums_and_controls_fail(self):
        with self.assertRaises(ValueError):
            sums('bad  program')
        with self.assertRaises(ValueError):
            sums(('a' * 64 + '  program\n') * 2)
        with self.assertRaises(ValueError):
            status('Package: example\n\nPackage: example\n')

    def test_debian_advisory_requires_complete_and_fixed_records(self):
        ids = '\n'.join(f'CVE-2000-{i:04d},,test' for i in range(5))
        rows = '\n'.join(f'rapidjson,{i},S  F,1.1.0+dfsg2-7.8,' for i in range(5))

        def feed(records):
            return zlib.compress(f'VERSION 1\n{ids}\n\n{records}\n\n'.encode())

        installed = '1.1.0+dfsg2-7.8'
        self.assertEqual(len(verify_debian(feed(rows), installed)['fixed']), 5)
        for bad in (rows.replace('S  F', 'S   '), rows.replace('7.8', '7.9'), rows.replace('7.8', '7.10'),
                    rows.replace('0,S', '9,S'), rows.split('\n', 1)[1]):
            with self.assertRaises(ValueError):
                verify_debian(feed(bad), installed)
        for data in (feed(rows)[:-1], feed(rows) + b'unexpected'):
            with self.assertRaises(ValueError):
                verify_debian(data, installed)

    def test_link_evidence_rejects_rpath_unknown_archive_and_incomplete_closure(self):
        with tempfile.TemporaryDirectory() as work:
            folder = Path(work)
            needed = '(NEEDED) Shared library: [libc.so.6]\n'
            linked = 'LOAD libosrm.a\nLOAD libc_nonshared.a\nLOAD libgcc.a\n'

            def apply(dynamic=needed, inputs=linked, loaded=None):
                (folder / 'tool.map.gz').write_bytes(gzip.compress(inputs.encode()))
                (folder / 'tool.link').write_text(inputs)
                (folder / 'tool.dynamic').write_text(dynamic)
                return verify_link(folder, 'tool', {'libc.so.6': {}} if loaded is None else loaded)

            self.assertEqual(apply()['archives'], ['libc_nonshared.a', 'libgcc.a', 'libosrm.a'])
            for bad in [dict(dynamic=needed + '(RUNPATH) [/tmp]'), dict(dynamic=needed + '(RPATH) [/tmp]'),
                        dict(inputs=linked + 'LOAD /tmp/other.a\n'), dict(loaded={}), dict(inputs='')]:
                with self.assertRaises(ValueError):
                    apply(**bad)

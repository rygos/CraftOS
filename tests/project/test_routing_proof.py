"""An empty or unrelated image scan must not qualify as a routing proof."""

from copy import deepcopy
import unittest

from tools.ci_routing import OSRM, UBUNTU, verify


class RoutingProofTests(unittest.TestCase):
    def setUp(self):
        self.base = {'Metadata': {'OS': {'Family': 'ubuntu'}, 'DiffIDs': UBUNTU.copy()},
                     'Results': [{'Packages': [{'Name': 'libc6', 'Version': '1', 'Arch': 'amd64'}]},
                                 {'Licenses': [{'Name': 'LGPL-2.1'}]}]}
        self.runtime = deepcopy(self.base)
        self.runtime['Metadata'].update({
            'DiffIDs': [*UBUNTU, 'new-layer'],
            'ImageConfig': {'config': {'User': '65532:65532', 'Entrypoint': ['/usr/local/bin/osrm-routed']}}})
        self.record = {'layers': [*UBUNTU, 'new-layer'], 'osrm': OSRM}

    def check(self):
        return verify(self.record, self.base, self.runtime)

    def test_pinned_runtime_and_matching_daemon(self):
        self.assertEqual(self.check(), 1)

    def test_different_running_image_is_rejected(self):
        self.record['layers'][-1] = 'different-layer'
        with self.assertRaisesRegex(ValueError, 'live routing image'):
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

"""Negative controls on disposable copies from a *fresh* isolated preflight."""

from datetime import datetime, timedelta, timezone
from email.utils import format_datetime
import json
from pathlib import Path
import shutil
import subprocess
import sys
from tempfile import TemporaryDirectory
import unittest
import zlib

from advisories import BACKPORT, FIXES, observation
from lineage import (DEB, FILES, HERE, NIX_PATCH, ORIG, PATCH, QUILT, ROOT, VERSION, authenticate, pinned,
                     regular, run)
from preflight import PROBE, abi, check_outputs, consumption, inventory, main, smoke

sys.path.insert(0, str(ROOT))
from tools.ci_debian import verify_debian


class Controls(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.reports = {name: json.loads(regular(SOURCE / name))
                       for name in ('source.json', 'headers.cdx.json', 'vendor.json')}
        check_outputs(SOURCE, cls.reports)
        cls.raw = regular(SOURCE / 'inputs/sid.debsecan')
        cls.when = cls.reports['vendor.json']['lastModified']
        cls.observed = observation(cls.raw, cls.when)
        cls.ids, cls.packages, cls.aliases = zlib.decompress(cls.raw).decode().split('\n\n')

    def copy(self, name):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        return shutil.copytree(SOURCE / name, Path(temp.name) / name)

    def test_vendor_is_still_blocked(self):
        self.assertEqual(self.observed, self.reports['vendor.json'])
        self.assertEqual(self.observed['records'].keys(), FIXES.keys() | {BACKPORT})
        with self.assertRaisesRegex(ValueError, 'review Debian security status'):
            verify_debian(self.raw, VERSION)

    def test_changed_source_or_correspondence(self):
        inputs = self.copy('inputs')
        for name in (DEB, 'InRelease', 'Sources.xz', 'Packages.xz', ORIG, QUILT, NIX_PATCH, 'after.h'):
            with self.subTest(name=name):
                target = inputs / name
                data = target.read_bytes()
                target.unlink()
                with self.assertRaisesRegex(ValueError, 'plain source'):
                    authenticate(inputs, inputs.parent)
                target.write_bytes(data + b'x')
                with self.assertRaisesRegex(ValueError, 'digest'):
                    authenticate(inputs, inputs.parent)
                target.write_bytes(data)
        patch = inputs / 'other.patch'
        patch.write_bytes(regular(HERE / 'rapidjson.patch') + b'x')
        with self.assertRaisesRegex(ValueError, 'digest'):
            pinned(patch, PATCH)

    def test_candidate_metadata_and_headers(self):
        candidate = self.copy('candidate')
        for name in ('copyright', 'rapidjson-dev.control', 'license.txt', 'rapidjson.patch',
                     'cmake/RapidJSON/RapidJSONConfig.cmake', 'include/rapidjson/schema.h',
                     'include/rapidjson/writer.h', 'include/rapidjson/msinttypes/stdint.h'):
            with self.subTest(name=name):
                path = candidate / name
                data = regular(path)
                path.unlink()
                with self.assertRaises(ValueError):
                    inventory(candidate)
                path.write_bytes(data + b'x')
                with self.assertRaises(ValueError):
                    inventory(candidate)
                path.write_bytes(data)
        extra = candidate / 'include/rapidjson/other.h'
        extra.write_bytes(b'')
        with self.assertRaises(ValueError):
            inventory(candidate)
        extra.unlink()
        extra.symlink_to(candidate / 'include/rapidjson/reader.h')
        with self.assertRaises(ValueError):
            inventory(candidate)
        extra.unlink()
        run('patch', '--batch', '--reverse', '--fuzz=0', '-p1', input=regular(candidate / 'rapidjson.patch'),
            cwd=candidate)
        with self.assertRaisesRegex(ValueError, 'wrong header set'):
            inventory(candidate)

    def test_incomplete_evidence_and_old_output(self):
        with TemporaryDirectory() as temp:
            root = Path(temp)
            for name in [*self.reports, 'smoke', 'inputs/sid.debsecan']:
                (root / name).parent.mkdir(exist_ok=True)
                shutil.copyfile(SOURCE / name, root / name)
            shutil.copytree(SOURCE / 'candidate', root / 'candidate')
            check_outputs(root, self.reports)
            for name in [*self.reports, 'smoke', 'inputs/sid.debsecan']:
                path = root / name
                data = regular(path)
                path.unlink()
                with self.assertRaisesRegex(ValueError, 'plain source'):
                    check_outputs(root, self.reports)
                path.write_bytes(b'old')
                with self.assertRaisesRegex(ValueError, 'digest'):
                    check_outputs(root, self.reports)
                path.write_bytes(data)
            with self.assertRaisesRegex(ValueError, 'pre-existing output'):
                smoke(root, root / 'candidate')
            with self.assertRaises(FileExistsError):
                main(root)

    def test_original_smoke_cannot_substitute_for_candidate(self):
        # Both builds may pass ordinary small-document tests. Check actual input
        # identity and measured output independently. Never run a supplied binary.
        with TemporaryDirectory() as temp:
            root = Path(temp)
            deb = SOURCE / 'inputs' / DEB
            pinned(deb, FILES[DEB][1])
            run('dpkg-deb', '-x', deb, root)
            deps, binary = root / 'original.d', root / 'original'
            run(COMPILER, '-std=c++20', '-O2', '-Wall', '-Wextra', '-Werror', '-DNDEBUG',
                '-isystem', root / 'usr/include', '-MD', '-MF', deps, HERE / 'check.cpp', '-o', binary)
            run(binary)
            with self.assertRaisesRegex(ValueError, 'alternate'):
                consumption(SOURCE / 'candidate/include', regular(deps).decode().split(), PROBE)
            with self.assertRaisesRegex(ValueError, 'digest'):
                pinned(binary, self.reports['source.json']['smoke']['binarySha256'])

    def test_source_path(self):
        include = SOURCE / 'candidate/include'
        paths = regular(SOURCE / 'smoke.d').decode().split()
        self.assertEqual(set(consumption(include, paths, PROBE)), PROBE)
        with self.assertRaises(ValueError):
            consumption(include, [p for p in paths if not p.endswith('/schema.h')], PROBE)
        second = self.copy('candidate')
        with self.assertRaisesRegex(ValueError, 'alternate'):
            consumption(include, paths + [second / 'include/rapidjson/schema.h'], PROBE)

    def test_scope_and_size_type(self):
        for args in [('Linux', 'i686', 'i686-linux-gnu'), ('Linux', 'x86_64', 'x86_64-linux-gnux32'),
                     ('Darwin', 'x86_64', 'x86_64-linux-gnu')]:
            with self.assertRaises(ValueError):
                abi(*args)
        with self.assertRaises(subprocess.CalledProcessError) as error:
            run(COMPILER, '-fsyntax-only', '-std=c++20', '-DRAPIDJSON_NO_SIZETYPEDEFINE',
                '-isystem', SOURCE / 'candidate/include', HERE / 'check.cpp')
        self.assertIn(b'Do not override the reviewed RapidJSON SizeType', error.exception.stderr)

    def test_incomplete_or_stale_observation(self):
        for raw in [self.raw[:-1], self.raw + b'x', zlib.compress(b'VERSION 1\n\n\n\n')]:
            with self.assertRaises(ValueError):
                observation(raw, self.when)
        for hours in [-7, 1]:
            stamp = format_datetime(datetime.now(timezone.utc) + timedelta(hours=hours), usegmt=True)
            with self.assertRaisesRegex(ValueError, 'stale'):
                observation(self.raw, stamp)

    def test_changed_vendor_coverage(self):
        rows = self.observed['records']
        fixed = rows['CVE-2024-38517']['vendorRow']
        open_row = rows[BACKPORT]['vendorRow']
        extra = 'CVE-2099-12345,,Synthetic RapidJSON test entry'
        index = len(self.ids.splitlines()) - 1
        for change in [fixed + '\n' + fixed, '', 'rapidjson,invalid,S   ,,',
                       fixed.replace('7.4', '7.8'), fixed.replace('S  F', 'S   '),
                       fixed.replace('rapidjson,', 'rapidjson-dev,')]:
            with self.subTest(change=change):
                self.reject(self.ids, self.packages.replace(fixed, change), self.aliases)
        self.reject(self.ids, self.packages.replace(open_row + '\n', ''), self.aliases)
        self.reject(self.ids, self.packages.replace(open_row, open_row.replace('S   ,,', 'S  F,1.2,')), self.aliases)
        self.reject(self.ids.replace(BACKPORT + ',', BACKPORT + ',changed'), self.packages, self.aliases)
        self.reject(self.ids + '\n' + extra, self.packages + f'\nrapidjson,{index},S   ,,', self.aliases)
        self.reject(self.ids + '\n' + extra, self.packages, self.aliases)
        self.reject(self.ids, self.packages, self.aliases.replace('rapidjson,', 'incomplete,'))

    def reject(self, ids, packages, aliases):
        data = zlib.compress(('\n\n'.join([ids, packages, aliases])).encode(), level=1)
        with self.assertRaises(ValueError):
            observation(data, self.when)


if __name__ == '__main__':
    import os
    SOURCE = Path(sys.argv[1]).resolve(strict=True)
    COMPILER = os.environ.get('CXX', 'g++')
    unittest.main(argv=[sys.argv[0], '-v'])

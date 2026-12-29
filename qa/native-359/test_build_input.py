"""Offline Git fixtures and synthetic mismatches. No container or device."""
import io, os, subprocess, tarfile, unittest
from pathlib import Path
from unittest.mock import patch

from build_input import BASE, PRODUCT, PINS, build_input


class InputTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.raw = {ref: subprocess.check_output(
            ['git', '--no-replace-objects', '-c', 'tar.umask=0022', 'archive', '--format=tar',
             ref, '--', 'apps/mobile'], cwd=Path(__file__).resolve().parents[2],
            env={'PATH': os.environ['PATH'], 'GIT_NO_LAZY_FETCH': '1', 'GIT_CONFIG_GLOBAL': os.devnull,
                 'GIT_CONFIG_NOSYSTEM': '1'}, timeout=20) for ref in (BASE, PRODUCT)}

    def test_exact_sources(self):
        files = {}
        for ref, count in ((BASE, 72), (PRODUCT, 74)):
            with tarfile.open(fileobj=io.BytesIO(build_input(ref, self.raw[ref])), mode='r:') as src:
                self.assertEqual(len(src.getmembers()), count)
                files[ref] = {}
                for item in src:
                    self.assertTrue(item.isfile() and item.name.startswith('apps/mobile/'))
                    self.assertEqual((item.uid, item.gid, item.mode, item.mtime), (1654, 1654, 0o600, 0))
                    files[ref][item.name] = src.extractfile(item).read()
                self.assertEqual(len(files[ref]), count)
        old, new = files[BASE], files[PRODUCT]
        prefix = 'apps/mobile/android/app/'
        self.assertEqual(set(new)-set(old), {
            prefix+'src/androidTest/kotlin/de/craftos/craftos_mobile/'+name+'.kt'
            for name in ('OfflineProfileFiles', 'ProfileFiles359')})
        self.assertEqual([name for name in old if old[name] != new[name]], [prefix+'build.gradle.kts'])
        self.assertIn('apps/mobile/pubspec.lock', old)
        self.assertIn('apps/mobile/android/gradle/wrapper/gradle-wrapper.properties', old)

    def test_reject_before_parse(self):
        raw = self.raw[BASE]
        with patch('tarfile.open') as parse:
            for ref, data in [(PRODUCT, raw), ('HEAD', raw), (BASE, raw[:-1]),
                              (BASE, raw+b'x'), (BASE, bytearray(raw))]:
                with self.assertRaises(ValueError):
                    build_input(ref, data)
            parse.assert_not_called()

    def test_changed_selection(self):
        with patch('build_input.selected', return_value=True), self.assertRaises(ValueError):
            build_input(BASE, self.raw[BASE])
        with patch.dict(PINS, {BASE: (PINS[BASE][0], PINS[PRODUCT][1])}), self.assertRaises(ValueError):
            build_input(BASE, self.raw[BASE])


if __name__ == '__main__':
    unittest.main()

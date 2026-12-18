"""Check the shared CraftOS palette against the documented sRGB contrast targets."""

from pathlib import Path
import re
import unittest


APPS = Path(__file__).resolve().parents[2] / 'apps'


def palette():
    css = (APPS / 'web/src/style.css').read_text(encoding='utf-8')
    colors = {role: (light, dark) for role, light, dark in re.findall(
        r'--craft-([a-z-]+):\s*light-dark\(#([0-9a-f]{6}),\s*#([0-9a-f]{6})\)', css)}
    for role, value in re.findall(r'--craft-([a-z-]+):\s*#([0-9a-f]{6});', css):
        colors[role] = (value, value)
    return colors


def luminance(color):
    def linear(channel):
        value = channel / 255
        return value / 12.92 if value <= 0.04045 else ((value + 0.055) / 1.055) ** 2.4

    red, green, blue = map(linear, bytes.fromhex(color))
    return 0.2126 * red + 0.7152 * green + 0.0722 * blue


class DesignTokens(unittest.TestCase):
    def test_readability_in_each_scheme(self):
        colors = palette()
        pairs = [('on-accent', 'accent', 4.5), ('muted', 'neutral-bg', 4.5), ('control', 'neutral-bg', 3.0)]
        for surface in ('canvas', 'surface'):
            pairs.extend((role, surface, 4.5) for role in ('ink', 'muted', 'brand'))
            pairs.extend((role, surface, 3.0) for role in ('focus', 'control'))
        for tone in ('neutral', 'success', 'warning', 'danger'):
            pairs.append((tone + '-ink', tone + '-bg', 4.5))
        for mode, name in enumerate(('light', 'dark')):
            for foreground, background, minimum in pairs:
                with self.subTest(scheme=name, ink=foreground, surface=background):
                    low, high = sorted(luminance(colors[role][mode]) for role in (foreground, background))
                    self.assertGreaterEqual((high + 0.05) / (low + 0.05), minimum)

    def test_flutter_includes_the_shared_colors(self):
        colors = palette()
        dart = (APPS / 'mobile/lib/design_system.dart').read_text(encoding='utf-8')
        mobile = set(re.findall(r'0xff([0-9a-f]{6})\b', dart))
        shared = ['canvas', 'surface', 'ink', 'muted', 'brand', 'border', 'control', 'focus', 'accent', 'on-accent']
        for tone in ('neutral', 'success', 'warning', 'danger'):
            shared.extend((tone + '-ink', tone + '-bg'))
        for role in shared:
            with self.subTest(role=role):
                self.assertFalse(set(colors[role]) - mobile)

"""Exact vendor archive metadata conversion, without SDK/network dependencies."""
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2] / "infrastructure/mobile-lab"
SPEC = importlib.util.spec_from_file_location("sdk_metadata", ROOT / "sdk_metadata.py")
MODULE = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(MODULE)


class MobileSdkMetadata(unittest.TestCase):
    def setup_sdk(self, root):
        for row in (ROOT / "sdk.lock").read_text().splitlines():
            (root / row.split()[2]).mkdir(parents=True)

    def test_exact_package_descriptors_and_existing_preservation(self):
        with tempfile.TemporaryDirectory() as tmp:
            sdk = Path(tmp)
            self.setup_sdk(sdk)
            MODULE.materialize(sdk, ROOT / "sdk.lock", ROOT / "sdk-metadata.json")
            files = sorted(sdk.rglob("package.xml"))
            self.assertEqual(len(files), 7)
            emulator = ET.parse(sdk / "emulator/package.xml").getroot()
            local = emulator.find("localPackage")
            self.assertEqual(local.get("path"), "emulator")
            self.assertEqual([x.text for x in local.find("revision")], ["37", "3", "10"])
            self.assertEqual(local.find("uses-license").get("ref"), "android-sdk-license")
            image_root = ET.parse(sdk / "system-images/android-34/default/x86_64/package.xml").getroot()
            self.assertEqual(image_root.tag, "{http://schemas.android.com/repository/android/common/02}repository")
            image = image_root.find("localPackage")
            self.assertEqual(image.findtext("revision/major"), "4")
            self.assertEqual(image.findtext("type-details/api-level"), "34")
            self.assertEqual(image.findtext("type-details/abi"), "x86_64")
            self.assertEqual(image.findtext("type-details/abis"), "x86_64")
            self.assertEqual(image.findtext("type-details/tag/id"), "default")
            self.assertEqual(image.findtext("type-details/base-extension"), "true")
            self.assertIn("sys-img2/05", (sdk / "system-images/android-34/default/x86_64/package.xml").read_text())
            self.assertEqual(image.find("dependencies/dependency").get("path"), "emulator")
            original = {f: f.read_bytes() for f in files}
            MODULE.materialize(sdk, ROOT / "sdk.lock", ROOT / "sdk-metadata.json")
            self.assertEqual(original, {f: f.read_bytes() for f in files})

    def test_mismatched_pin_and_existing_descriptor_refused(self):
        with tempfile.TemporaryDirectory() as tmp:
            sdk = Path(tmp)
            self.setup_sdk(sdk)
            manifest = json.loads((ROOT / "sdk-metadata.json").read_text())
            manifest["packages"][0]["sha1"] = "0"*40
            invalid = sdk / "invalid.json"
            invalid.write_text(json.dumps(manifest))
            with self.assertRaises(AssertionError):
                MODULE.materialize(sdk, ROOT / "sdk.lock", invalid)
            bad = sdk / "emulator/package.xml"
            bad.write_text('<repository><localPackage path="wrong"/></repository>')
            with self.assertRaises(AssertionError):
                MODULE.materialize(sdk, ROOT / "sdk.lock", ROOT / "sdk-metadata.json")


if __name__ == "__main__":
    unittest.main()

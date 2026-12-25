"""Only inert source staging: no SDK, engine, certificate trust or listener."""
import base64
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
import xml.etree.ElementTree as ET

spec = importlib.util.spec_from_file_location(
    "stage_mobile_https_qa", Path(__file__).with_name("stage_app.py"))
stage = importlib.util.module_from_spec(spec)
spec.loader.exec_module(stage)

RUN = "1" * 32
# Deliberately only PEM-shaped bytes. The separately tested TLS identity
# fixture and the real Dart TLS handshake establish certificate validity.
CA = b"-----BEGIN CERTIFICATE-----\nAQID\n-----END CERTIFICATE-----\n"
PIN = hashlib.sha256(CA).hexdigest()
ANDROID = "{http://schemas.android.com/apk/res/android}"


class StageTests(unittest.TestCase):
    def setUp(self):
        require_nonroot = os.geteuid() != 0
        self.assertTrue(require_nonroot)
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.destination = self.root / "destination"
        self.ca_parent = self.root / "certificates"
        self.destination.mkdir(mode=0o700)
        self.ca_parent.mkdir(mode=0o700)
        self.run_dir = self.ca_parent / RUN
        self.run_dir.mkdir(mode=0o700)
        self.ca = self.run_dir / "ca.pem"
        self.ca.write_bytes(CA)
        self.ca.chmod(0o600)
        # This is not a real key. A source-stage operation must not read it.
        (self.run_dir / "server-key.pem").write_bytes(b"synthetic unreadable marker")
        (self.run_dir / "server-key.pem").chmod(0o000)

    def prepare(self, run=RUN, pin=PIN):
        stage.stage(self.destination, self.ca_parent, run, pin)

    def test_exact_separate_app_and_public_defines(self):
        self.prepare()
        app = self.destination / "app"
        package = "de.craftos.mobile_lab_https.r" + RUN
        expected = {
            relative.removeprefix(stage.QA) if relative.startswith(stage.QA)
            else relative.removeprefix("apps/mobile/")
            for relative in stage.LOCKED_FILES
        }
        expected |= {
            "android/app/src/main/AndroidManifest.xml",
            "android/app/src/main/res/values/styles.xml",
            "android/app/src/main/kotlin/" + package.replace(".", "/") + "/MainActivity.kt",
        }
        self.assertEqual({p.relative_to(app).as_posix() for p in app.rglob("*")
                          if p.is_file()}, expected)
        self.assertEqual({p.name for p in self.destination.iterdir()}, {"app", "qa-defines.json"})
        self.assertFalse((app / "lib/auth").exists())
        self.assertFalse((app / "lib/offline").exists())
        self.assertFalse((app / "android/app/src/main/kotlin/de/craftos/craftos_mobile").exists())
        gradle = (app / "android/app/build.gradle.kts").read_text()
        self.assertIn('namespace = "' + package + '"', gradle)
        self.assertIn('applicationId = "' + package + '"', gradle)
        self.assertNotIn(stage.ORIGINAL_PACKAGE, gradle)
        manifest = ET.parse(app / "android/app/src/main/AndroidManifest.xml").getroot()
        self.assertEqual([p.get(ANDROID + "name") for p in manifest.findall("uses-permission")],
                         ["android.permission.INTERNET"])
        application = manifest.find("application")
        self.assertEqual(application.get(ANDROID + "label"), "CraftOS HTTPS-Testkanal (QA)")
        self.assertEqual(application.get(ANDROID + "allowBackup"), "false")
        self.assertEqual(application.get(ANDROID + "fullBackupContent"), "false")
        self.assertEqual(application.get(ANDROID + "usesCleartextTraffic"), "false")
        self.assertIsNone(application.get(ANDROID + "networkSecurityConfig"))
        receivers = application.findall("receiver")
        self.assertEqual(len(receivers), 1)
        self.assertEqual(receivers[0].attrib, {
            ANDROID + "name": "androidx.profileinstaller.ProfileInstallReceiver",
            "{http://schemas.android.com/tools}node": "remove",
        })
        self.assertEqual(len(receivers[0]), 0)
        self.assertEqual(json.loads((self.destination / "qa-defines.json").read_text()), {
            "CRAFTOS_QA_RUN": RUN,
            "CRAFTOS_QA_CA_PEM_B64": base64.b64encode(CA).decode("ascii"),
            "CRAFTOS_QA_CA_SHA256": PIN,
        })
        self.assertEqual(stage._pinned_sources()["apps/mobile/android/app/build.gradle.kts"],
                         (stage.ROOT / "apps/mobile/android/app/build.gradle.kts").read_bytes())

    def test_wrong_pin_invalid_run_and_nonempty_destination(self):
        for run, pin in ((RUN, "0" * 64), ("A" * 32, PIN), ("../escape", PIN)):
            with self.assertRaises(stage.StageError):
                self.prepare(run, pin)
            self.assertEqual(list(self.destination.iterdir()), [])
        marker = self.destination / "do-not-overwrite"
        marker.write_text("unchanged")
        with self.assertRaises(stage.StageError):
            self.prepare()
        self.assertEqual(marker.read_text(), "unchanged")
        self.assertEqual({p.name for p in self.destination.iterdir()}, {marker.name})

    def test_ca_link_bad_mode_or_multiple_pems_rejected(self):
        self.ca.chmod(0o644)
        with self.assertRaises(stage.StageError):
            self.prepare()
        self.ca.chmod(0o600)
        other = self.run_dir / "other.pem"
        self.ca.rename(other)
        self.ca.symlink_to(other)
        with self.assertRaises((stage.StageError, OSError)):
            self.prepare()
        self.ca.unlink()
        other.rename(self.ca)
        self.ca.write_bytes(CA + CA)
        with self.assertRaises(stage.StageError):
            self.prepare(pin=hashlib.sha256(CA + CA).hexdigest())
        self.assertEqual(list(self.destination.iterdir()), [])

    def test_locked_source_mismatch_fails_before_stage(self):
        locked = stage.LOCKED_FILES | {"apps/mobile/pubspec.yaml": "0" * 40}
        with patch.object(stage, "LOCKED_FILES", locked):
            with self.assertRaises(stage.StageError):
                self.prepare()
        self.assertEqual(list(self.destination.iterdir()), [])

    def test_normal_lab_sources_do_not_reference_qa_build(self):
        for relative in ("test-mobile.sh", "infrastructure/mobile-lab/Containerfile"):
            text = (stage.ROOT / relative).read_text()
            self.assertNotIn("mobile_lab_https", text)
            self.assertNotIn("CRAFTOS_QA_CA", text)


if __name__ == "__main__":
    unittest.main()

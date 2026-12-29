"""Synthetic read-only installer state-plan fixtures. No engines or secrets."""
import contextlib
import io
import json
import os
from pathlib import Path
import stat
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
from tools import installer_state_plan as plan


ID = "09f34ea9-9508-45e8-946f-f5ffbf8f6df5"
OTHER = "e8f0544b-f7a1-4f13-8ab5-077629578364"
REV = "a" * 40
DIGEST = "b" * 64


class InstallerStatePlanTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name).resolve()
        self.state = self.root / "state"
        self.state.mkdir(mode=0o700)
        self.file = self.root / "plan.json"

    def args(self, **overrides):
        values = {"state-dir": str(self.state), "installation": ID, "engine": "podman",
                  "revision": REV, "expected-index-sha256": DIGEST, "https-port": "8443"}
        values.update(overrides)
        return [part for key, value in values.items() for part in ("--" + key, value)]

    def content(self, state=None, installation=ID, engine="podman", revision=REV, digest=DIGEST, port="8443"):
        return plan.plan_bytes(str(state or self.state), installation, engine, revision, digest, port)

    def write(self, data=None):
        with self.file.open("wb") as stream:
            os.fchmod(stream.fileno(), 0o600)
            stream.write(self.content() if data is None else data)

    def verify(self, file=None, **overrides):
        output, error = io.StringIO(), io.StringIO()
        with contextlib.redirect_stdout(output), contextlib.redirect_stderr(error):
            result = plan.main(["verify", *self.args(**overrides), "--plan", str(file or self.file)])
        return result, output.getvalue(), error.getvalue()

    def refused(self, file=None, **overrides):
        result, output, error = self.verify(file, **overrides)
        self.assertEqual(result, 1)
        self.assertEqual(output, "")
        self.assertEqual(error, "Installer state plan: invalid synthetic plan or private layout.\n")

    def test_exact_plan_fixed_isolation_and_no_claim_of_execution(self):
        value = json.loads(self.content())
        self.assertEqual(value["profile"], "synthetic-candidate-only")
        self.assertEqual(value["execution"], "not-implemented-plan-only")
        self.assertTrue(value["engineObservationRequired"])
        self.assertTrue(value["releaseExpectation"]["authenticatedExternallyRequired"])
        self.assertEqual(value["releaseExpectation"]["verification"], "not-performed-by-state-plan")
        self.assertEqual(value["database"]["sslMode"], "VerifyFull")
        self.assertEqual(value["database"]["host"], value["database"]["tlsServerName"])
        self.assertEqual(value["https"]["bindAddress"], "127.0.0.1")
        self.assertFalse(value["https"]["forwardedHeaders"])
        self.assertTrue(value["mountPolicy"]["noEngineSocketInServices"])
        self.assertTrue(value["mountPolicy"]["noPrivilegedOrHostNetwork"])
        self.assertTrue(value["mountPolicy"]["noNewPrivilegesOrCapabilityExpansion"])
        service = {item["role"]: item for item in value["services"]}
        for role in ("host", "migrator"):
            self.assertEqual(service[role]["identity"], "1654:1654")
            sources = [entry["source"] for entry in service[role]["mounts"]]
            self.assertNotIn("secrets/db-bootstrap/postgres-password", sources)
            self.assertNotIn("secrets/postgres/server.key", sources)
            self.assertTrue(all(entry["target"] != "/var/run/docker.sock" for entry in service[role]["mounts"]))
        host_sources = {entry["source"] for entry in service["host"]["mounts"]}
        migrator_sources = {entry["source"] for entry in service["migrator"]["mounts"]}
        self.assertEqual(host_sources & migrator_sources, {"config/postgres/ca.crt"})
        self.assertIn("secrets/host/runtime.conn", host_sources)
        self.assertIn("secrets/migrator/migration.conn", migrator_sources)
        self.assertNotIn("secrets/migrator/migration.conn", host_sources)
        self.assertNotIn("secrets/host/https.key", migrator_sources)
        self.assertEqual(service["postgres"]["publishedPorts"], [])
        self.assertEqual(service["migrator"]["publishedPorts"], [])
        self.assertEqual(service["host"]["environment"], "Production")
        self.assertIn("first-platform-admin-approved-bootstrap", value["separateGates"])
        self.assertEqual(value["freshLifecycle"][0], "check-empty-state-and-plan")
        self.assertLess(value["freshLifecycle"].index("authenticate-release-externally"),
                        value["freshLifecycle"].index("provision-private-state"))
        self.assertEqual(self.content(), self.content())

    def test_resource_names_change_only_with_installation_identity(self):
        first = json.loads(self.content())
        second = json.loads(self.content(installation=OTHER))
        self.assertNotEqual(first["network"]["name"], second["network"]["name"])
        self.assertNotEqual(first["volumes"][0]["name"], second["volumes"][0]["name"])
        self.assertEqual(first["network"]["labels"]["org.craftos.installation"], ID)
        self.assertEqual(second["network"]["labels"]["org.craftos.installation"], OTHER)
        docker = json.loads(self.content(engine="docker"))
        self.assertEqual(docker["engine"], "docker")
        self.assertEqual(docker["network"], first["network"])

    def test_exact_private_plan_roundtrip_does_not_change_state_or_plan(self):
        self.write()
        before = plan.identity(self.state.stat())
        file_before = plan.identity(self.file.stat())
        result, output, error = self.verify()
        self.assertEqual(result, 0)
        self.assertEqual(output, "Synthetic state plan matches fixed layout; no state, secrets or engine changed.\n")
        self.assertEqual(error, "")
        self.assertEqual(plan.identity(self.state.stat()), before)
        self.assertEqual(plan.identity(self.file.stat()), file_before)
        self.assertEqual(list(self.state.iterdir()), [])
        self.assertEqual(self.file.read_bytes(), self.content())

    def test_unknown_mount_role_secret_or_lifecycle_changes_refused(self):
        value = json.loads(self.content())
        options = [
            ("extra", True),
            ("releaseExpectation", {**value["releaseExpectation"], "verification": "claimed"}),
            ("network", {**value["network"], "publicBind": True}),
            ("mountPolicy", {**value["mountPolicy"], "noEngineSocketInServices": False}),
            ("services", [{**value["services"][0], "mounts": [{"source": "/etc", "target": "/host"}]}]),
            ("services", [{**value["services"][1], "password": "synthetic-forbidden-value"}]),
            ("freshLifecycle", ["start-host-direct-https-loopback"]),
        ]
        for key, change in options:
            with self.subTest(key=key):
                self.write((json.dumps({**value, key: change}, separators=(",", ":"), sort_keys=True) + "\n").encode())
                self.refused()
        self.write(self.content().replace(b'"format":', b'"format":"duplicate","format":', 1))
        self.refused()
        self.write(self.content() + b"\n")
        self.refused()

    def test_independent_expectation_and_installation_mismatch_refused(self):
        self.write()
        for overrides in ({"installation": OTHER}, {"revision": "c" * 40},
                          {"expected-index-sha256": "c" * 64}, {"https-port": "8444"},
                          {"engine": "docker"}):
            self.refused(**overrides)
        other = self.root / "other-state"
        other.mkdir(mode=0o700)
        self.refused(**{"state-dir": str(other)})

    def test_invalid_uuid_engine_revision_digest_and_port_refused(self):
        self.write()
        for overrides in ({"installation": ID.upper()}, {"installation": str(__import__("uuid").UUID(int=0))},
                          {"engine": "remote"}, {"revision": "main"}, {"expected-index-sha256": "B" * 64},
                          {"https-port": "443"}, {"https-port": "08443"}, {"https-port": "65536"}):
            self.refused(**overrides)

    def test_nonempty_or_wrong_mode_state_is_not_a_fresh_plan(self):
        self.write()
        marker = self.state / "foreign"
        marker.write_text("synthetic", encoding="ascii")
        self.refused()
        self.assertEqual(marker.read_text(), "synthetic")
        marker.unlink()
        self.state.chmod(0o755)
        self.refused()
        self.state.chmod(0o700)

    def test_final_state_symlink_and_symlink_ancestor_are_refused(self):
        self.write()
        linked = self.root / "linked-state"
        linked.symlink_to(self.state, target_is_directory=True)
        self.refused(**{"state-dir": str(linked)})
        ancestor = self.root / "ancestor-link"
        ancestor.symlink_to(self.root, target_is_directory=True)
        self.refused(**{"state-dir": str(ancestor / "state")})
        self.assertEqual(list(self.state.iterdir()), [])

    def test_plan_symlink_hardlink_and_wrong_mode_are_refused(self):
        self.write()
        link = self.root / "plan-link"
        link.symlink_to(self.file)
        self.refused(link)
        link.unlink()
        os.link(self.file, link)
        self.refused()
        link.unlink()
        self.file.chmod(0o644)
        self.refused()
        self.file.chmod(0o600)
        directory = self.root / "public-plan"
        directory.mkdir(mode=0o755)
        directory.chmod(0o755)
        self.assertEqual(stat.S_IMODE(directory.stat().st_mode), 0o755)
        copied = directory / "plan.json"
        copied.write_bytes(self.content())
        copied.chmod(0o600)
        self.refused(copied)

    def test_plan_inside_state_and_noncanonical_paths_refused(self):
        self.write()
        inside = self.state / "plan.json"
        inside.write_bytes(self.content())
        inside.chmod(0o600)
        self.refused(inside)
        inside.unlink()
        self.refused(**{"state-dir": str(self.state) + "/"})
        self.refused(**{"state-dir": str(self.root) + "/./state"})
        self.refused(**{"state-dir": str(self.root) + "//state"})

    def test_plan_nonregular_and_oversized_refused(self):
        os.mkfifo(self.file, mode=0o600)
        self.refused()
        self.file.unlink()
        self.write(b"x" * (plan.MAX_PLAN + 1))
        self.refused()

    def test_unknown_cli_value_is_not_echoed_in_error(self):
        self.write()
        output, error = io.StringIO(), io.StringIO()
        with contextlib.redirect_stdout(output), contextlib.redirect_stderr(error):
            result = plan.main(["verify", *self.args(), "--plan", str(self.file), "--forbidden", "synthetic-value"])
        self.assertEqual(result, 1)
        self.assertEqual(output.getvalue(), "")
        self.assertEqual(error.getvalue(), "Installer state plan: invalid synthetic plan or private layout.\n")


if __name__ == "__main__":
    unittest.main()

"""Private fixture only. Exercise stage -> verify-stage -> plan -> verify-stage."""
from dataclasses import replace
import fcntl
import os
import shlex
import subprocess
from unittest.mock import patch

from tests.integration import installer_staged_plan as staged
from tools import installer_state_plan as layout

if __package__:
    from .test_install_preflight import INSTALL, REVISION, InstallerFixture, free_port
else:
    from test_install_preflight import INSTALL, REVISION, InstallerFixture, free_port


class StagedPlanTests(InstallerFixture):
    def setUp(self):
        super().setUp()
        self.expected = staged.Expectation(
            "09f34ea9-9508-45e8-946f-f5ffbf8f6df5", "podman", str(free_port()), REVISION,
            "1cb223ff9c22232cb3948291549da97e03f4b763f4112c6a87eb2c315062ff9b",
        )
        index = self.indexed_options()["index"]
        result = self.invoke(command="stage", index=index, **self.expected.pins())
        self.assertEqual(result.returncode, 0)
        # Remove every original input from its former location, including the
        # build-side index generator's copy. Only TemporaryDirectory owns them.
        for source in (index, self.backend, self.web, self.root / "candidate bundle"):
            source.rename(self.root / ("offline-" + source.name))
        self.target = self.root / "empty target"
        self.target.mkdir(mode=0o700)
        self.candidate = self.state / "candidate"
        self.receipt = self.candidate / "installation.v1"
        self.calls = []
        self.log.unlink()

    def run_cli(self, command, options):
        self.assertIn(command, ("verify-stage", "plan"))
        if command == "plan":
            self.assertEqual(options["engine"], "podman")
            self.assertTrue((self.bin / "podman").is_file())
        argv = [str(INSTALL), command]
        for key, value in options.items():
            argv.extend(["--" + key, str(value)])
        result = subprocess.run(argv, cwd=self.root, env=self.env, capture_output=True,
                                text=True, timeout=40, check=False)
        self.calls.append((command, result.returncode))
        return result

    def refused(self, target=None, expected=None, invoke=None):
        with self.assertRaises(layout.PlanError) as failure:
            staged.check(self.state, target or self.target, expected or self.expected, invoke or self.run_cli)
        self.assertEqual(str(failure.exception), "Synthetic staged plan refused.")

    def test_only_private_copy_used_and_both_roots_preserved(self):
        before = self.snapshot()
        self.assertIsNone(staged.check(self.state, self.target, self.expected, self.run_cli))
        self.assertEqual(self.calls, [("verify-stage", 0), ("plan", 0), ("verify-stage", 0)])
        self.assertTrue(before == self.snapshot())
        requests = [line.split()[1] for line in self.log.read_text().splitlines()
                    if line.startswith("--remote=false ")]
        self.assertEqual(requests, ["--version", "info"])

    def test_all_independent_pins_required_even_when_standalone_plan_accepts_another_id(self):
        other = "e8f0544b-f7a1-4f13-8ab5-077629578364"
        for field, value in (("installation", other), ("engine", "docker"),
                             ("port", "8443" if self.expected.port != "8443" else "9443"),
                             ("revision", "b" * 40), ("digest", "0" * 64)):
            with self.subTest(field=field):
                self.refused(expected=replace(self.expected, **{field: value}))
                self.assert_before_engine()
        result = self.invoke(command="plan", **{
            **self.expected.pins(), "installation": other, "state-dir": self.target,
            "backend-dir": self.candidate / "backend", "web-dir": self.candidate / "web",
            "index": self.candidate / "candidate.index",
        })
        self.assertEqual(result.returncode, 0)
        self.assertIn("Installations-ID: " + other, result.stdout)

    def test_target_separation_links_ownership_and_empty_state(self):
        link = self.root / "alias"
        link.symlink_to(self.target, target_is_directory=True)
        for path in (self.state, self.root, link):
            self.refused(target=path)
        nested = self.state / "nested"
        nested.mkdir(mode=0o700)
        self.refused(target=nested)
        nested.rmdir()
        # Simulate foreign ownership without changing any OS account or owner.
        with patch.object(layout.os, "geteuid", return_value=os.geteuid() + 1):
            self.refused()
        (self.target / "existing").write_bytes(b"keep")
        before = self.snapshot()
        self.refused()
        self.assertTrue(before == self.snapshot())
        self.assertFalse(self.calls)

    def test_occupied_stage_or_target_not_used(self):
        for path in (self.state, self.target):
            with layout.directory(str(path)) as fd:
                fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
                self.refused()
                self.assert_before_engine()

    def test_incomplete_or_unbound_copy_not_repaired(self):
        for extra in (self.state / ".pending.abcd", self.candidate / "unexpected"):
            extra.mkdir(mode=0o700)
            self.refused()
            extra.rmdir()
        self.receipt.write_bytes(b"broken\n")
        before = self.snapshot()
        self.refused()
        self.assertTrue(before == self.snapshot())
        self.assert_before_engine()

    def test_identical_receipt_replaced_during_plan_even_both_verifications_succeed(self):
        replacement = self.root / "replacement"
        replacement.write_bytes(self.receipt.read_bytes())
        replacement.chmod(0o600)
        inode = replacement.stat().st_ino
        self.mutate_on_mock_info(f"mv -- {shlex.quote(str(replacement))} {shlex.quote(str(self.receipt))}")
        self.refused()
        self.assertEqual(self.receipt.stat().st_ino, inode)
        self.assertEqual(self.calls, [("verify-stage", 0), ("plan", 0), ("verify-stage", 0)])
        self.assertFalse(list(self.target.iterdir()))

    def test_target_replaced_between_successful_plan_and_return(self):
        def swap(command, options):
            result = self.run_cli(command, options)
            if command == "plan":
                self.target.rename(self.root / "previous")
                self.target.mkdir(mode=0o700)
            return result

        self.refused(invoke=swap)
        self.assertEqual(self.calls[1], ("plan", 0))

    def test_plan_drift_cannot_pass_by_exit_code_alone(self):
        for fragment in ("-pgdata", "secrets/host/runtime.conn", "127.0.0.1:"):
            def changed(command, options):
                result = self.run_cli(command, options)
                if command == "plan":
                    self.assertEqual(result.returncode, 0)
                    self.assertTrue(fragment in result.stdout)
                    result.stdout = result.stdout.replace(fragment, "unexpected")
                return result

            with self.subTest(fragment=fragment):
                self.refused(invoke=changed)

"""Synthetic unit fixtures for the CI-only host preflight orchestration."""
import argparse
import hashlib
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch

from tools.installer_index import CandidateError, make_index
from tests.integration import installer_artifact_preflight as harness


def sha(value):
    return hashlib.sha256(value).hexdigest()


class ArtifactPreflightTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        ports = patch.object(harness, "free_port", return_value=18443)
        ports.start()
        self.addCleanup(ports.stop)
        base = Path(self.temp.name).resolve()
        self.root = base / "candidate"
        self.root.mkdir(mode=0o700)
        revision = "a" * 40
        for folder, kind, suffix in (("backend", "backend-linux-amd64", "oci.tar"),
                                     ("web", "web", "tar.gz")):
            directory = self.root / folder
            directory.mkdir(mode=0o700)
            archive = f"craftos-{kind}-{revision}.{suffix}"
            data = b"synthetic fixture bytes"
            info = f"version={revision}\ncommit={revision}\nartifact={archive}\n".encode()
            (directory / archive).write_bytes(data)
            (directory / "BUILD-INFO.txt").write_bytes(info)
            (directory / "SHA256SUMS").write_text(f"{sha(data)}  {archive}\n{sha(info)}  BUILD-INFO.txt\n")
        self.index = base / "index"
        self.index.write_bytes(make_index(str(self.root), revision))
        self.args = argparse.Namespace(root=str(self.root), index=str(self.index),
                                      expected_index_sha256=sha(self.index.read_bytes()),
                                      revision=revision, min_free_mib=1)

    def test_docker_daemon_mode_is_honest(self):
        self.assertTrue(harness.docker_rootless('["name=rootless","name=seccomp,profile=builtin"]'))
        self.assertFalse(harness.docker_rootless('["name=seccomp,profile=builtin"]'))
        self.assertFalse(harness.docker_rootless('["name=rootless-not"]'))
        for value in (None, "private unknown", '["name=rootless",0]', '{"name":"rootless"}'):
            with self.assertRaises(harness.PreflightError):
                harness.docker_rootless(value)

    def test_wrong_expected_digest_refused_before_any_engine(self):
        self.args.expected_index_sha256 = "0" * 64
        with patch.object(harness, "invoke") as invoke:
            with self.assertRaises(CandidateError):
                harness.preflight(self.args)
        invoke.assert_not_called()

    def test_changed_candidate_refused_before_any_engine(self):
        (self.root / "web" / "BUILD-INFO.txt").write_bytes(b"altered")
        with patch.object(harness, "invoke") as invoke:
            with self.assertRaises(CandidateError):
                harness.preflight(self.args)
        invoke.assert_not_called()

    def test_error_cleans_private_state_and_does_not_count_success(self):
        observed = []
        def refused(args, env, timeout):
            observed.append(Path(args[args.index("--state-dir") + 1]))
            return subprocess.CompletedProcess(args, 1, "private text", "private error")
        with patch.object(harness, "invoke", side_effect=refused), patch("builtins.print") as output:
            with self.assertRaisesRegex(harness.PreflightError, "Actual podman artifact preflight did not pass"):
                harness.preflight(self.args)
        self.assertEqual(len(observed), 1)
        self.assertFalse(observed[0].parent.exists())
        output.assert_not_called()

    def test_both_success_markers_and_exact_expected_digest_required(self):
        observed = []
        def result(args, env, timeout):
            engine = args[args.index("--engine") + 1]
            observed.append((engine, Path(args[args.index("--state-dir") + 1])))
            self.assertEqual(args[args.index("--expected-index-sha256") + 1], self.args.expected_index_sha256)
            self.assertEqual(timeout, 300)
            marker = ("Lokales Rootless-Podman/amd64: geprüft." if engine == "podman"
                      else "Lokale Docker Engine >=28/amd64: geprüft.")
            return subprocess.CompletedProcess(args, 0,
                marker + "\nKandidatenindex: sechs Dateien, Revision, Größen und unabhängiger Digest geprüft.\n"
                "Vorprüfung bestanden – nicht installiert, kein Dienst gestartet, keine Produktionsfreigabe.\n", "")
        with (patch.object(harness, "invoke", side_effect=result),
              patch.object(harness, "docker_identity", return_value=(Path("/var/run/docker.sock"), "28.0.4", False, (1, 2, 3, 4, 5), "synthetic-id")),
              patch("builtins.print") as output):
            harness.preflight(self.args)
        self.assertEqual([engine for engine, _ in observed], ["podman", "docker"])
        self.assertTrue(all(not state.parent.exists() for _, state in observed))
        output.assert_any_call("Actual candidate preflight passed: local Docker (daemon not rootless).")

    def test_zero_exit_with_missing_expected_index_marker_is_failure(self):
        with (patch.object(harness, "invoke", return_value=subprocess.CompletedProcess([], 0, "fake success", "")),
              patch("builtins.print") as output):
            with self.assertRaises(harness.PreflightError):
                harness.preflight(self.args)
        output.assert_not_called()


    @staticmethod
    def successful_result(args):
        engine = args[args.index("--engine") + 1]
        marker = ("Lokales Rootless-Podman/amd64: geprüft." if engine == "podman"
                  else "Lokale Docker Engine >=28/amd64: geprüft.")
        return subprocess.CompletedProcess(args, 0,
            marker + "\nKandidatenindex: sechs Dateien, Revision, Größen und unabhängiger Digest geprüft.\n"
            "Vorprüfung bestanden – nicht installiert, kein Dienst gestartet, keine Produktionsfreigabe.\n", "")

    def test_candidate_directory_symlink_is_refused_before_any_engine(self):
        old = self.root / "backend"
        moved = self.root.parent / "actual-backend"
        old.rename(moved)
        old.symlink_to(moved, target_is_directory=True)
        with patch.object(harness, "invoke") as invoke:
            with self.assertRaises(harness.PreflightError):
                harness.preflight(self.args)
        invoke.assert_not_called()
        self.assertTrue(moved.is_dir())

    def test_candidate_mutated_then_restored_bytes_is_not_accepted(self):
        path = self.root / "web" / "BUILD-INFO.txt"
        original = path.read_bytes()
        def rewrite(args, env, timeout):
            if args[args.index("--engine") + 1] == "podman":
                path.write_bytes(b"temporary change")
                path.write_bytes(original)
            return self.successful_result(args)
        with (patch.object(harness, "invoke", side_effect=rewrite),
              patch.object(harness, "docker_identity", return_value=(Path("/var/run/docker.sock"), "28.0.4", False, (1,), "fixture")),
              patch("builtins.print") as output):
            with self.assertRaisesRegex(harness.PreflightError, "Candidate file identity changed"):
                harness.preflight(self.args)
        output.assert_not_called()

    def test_state_replaced_by_symlink_is_refused_and_target_preserved(self):
        target = self.root.parent / "target"
        target.mkdir(mode=0o700)
        sentinel = target / "sentinel"
        sentinel.write_bytes(b"untouched")
        observed = []
        def substitute(args, env, timeout):
            state = Path(args[args.index("--state-dir") + 1])
            observed.append(state.parent)
            state.rename(state.with_name("old-state"))
            state.symlink_to(target, target_is_directory=True)
            return self.successful_result(args)
        with (patch.object(harness, "invoke", side_effect=substitute), patch("builtins.print") as output):
            with self.assertRaises(harness.PreflightError):
                harness.preflight(self.args)
        self.assertFalse(observed[0].exists())
        self.assertEqual(sentinel.read_bytes(), b"untouched")
        output.assert_not_called()

    def test_state_mutation_even_if_empty_is_refused(self):
        def modify(args, env, timeout):
            state = Path(args[args.index("--state-dir") + 1])
            transient = state / "transient"
            transient.write_bytes(b"temporary")
            transient.unlink()
            return self.successful_result(args)
        with (patch.object(harness, "invoke", side_effect=modify), patch("builtins.print") as output):
            with self.assertRaisesRegex(harness.PreflightError, "Unexpected podman state directory modification"):
                harness.preflight(self.args)
        output.assert_not_called()

    def test_docker_socket_replacement_during_read_is_refused(self):
        before, after = (1, 2), (1, 3)
        with (patch.object(harness, "socket_stamp", side_effect=[before, after]),
              patch.object(harness, "read_cli", return_value="fixture")):
            with self.assertRaisesRegex(harness.PreflightError, "Docker socket identity changed"):
                harness.socket_cli(Path("/var/run/docker.sock"), before, ["docker", "info"], {})

    def test_daemon_id_replacement_refuses_both_success_claim(self):
        before = (Path("/var/run/docker.sock"), "28.0.4", False, (1,), "fixture-a")
        after = (Path("/var/run/docker.sock"), "28.0.4", False, (1,), "fixture-b")
        with (patch.object(harness, "invoke", side_effect=lambda args, env, timeout: self.successful_result(args)),
              patch.object(harness, "docker_identity", side_effect=[before, after]),
              patch("builtins.print") as output):
            with self.assertRaisesRegex(harness.PreflightError, "Docker daemon identity changed"):
                harness.preflight(self.args)
        output.assert_not_called()


if __name__ == "__main__":
    unittest.main()

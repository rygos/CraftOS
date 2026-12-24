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
        base = Path(self.temp.name).resolve()
        self.root = base / "candidate"
        self.root.mkdir()
        revision = "a" * 40
        for folder, kind, suffix in (("backend", "backend-linux-amd64", "oci.tar"),
                                     ("web", "web", "tar.gz")):
            directory = self.root / folder
            directory.mkdir()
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
              patch.object(harness, "docker_identity", return_value=(Path("/var/run/docker.sock"), "28.0.4", False)),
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


if __name__ == "__main__":
    unittest.main()

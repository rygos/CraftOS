"""Negative preflight checks only. No hosted runner, account provisioning or engine."""
from contextlib import ExitStack, redirect_stdout
from io import StringIO
import hashlib
import json
import os
from pathlib import Path
import sys
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import Mock, patch

sys.path.insert(0, str(Path(__file__).resolve().parent))
import installer_release_hosted as hosted


def resources():
    def mapping(owner):
        return [{"container_id": 0, "host_id": owner, "size": 1},
                {"container_id": 1, "host_id": 100000, "size": 1654}]

    return {"cgroupVersion": "v2", "cgroupControllers": ["pids"],
            "idMappings": {"uidmap": mapping(os.geteuid()), "gidmap": mapping(os.getegid())}}


class HostedPreflightTests(unittest.TestCase):
    def test_only_first_push_on_named_hosted_image_and_account(self):
        with (patch.dict(os.environ, hosted.EXPECTED, clear=True),
              patch.object(sys, "argv", [hosted.__file__]), patch.object(sys, "executable", "/usr/bin/python3"),
              patch.object(sys, "flags", SimpleNamespace(isolated=1, dont_write_bytecode=1)),
              patch.object(sys, "version_info", SimpleNamespace(major=3, minor=12)),
              patch.object(hosted.platform, "machine", return_value="x86_64"),
              patch.object(hosted.platform, "freedesktop_os_release", return_value={"ID": "ubuntu", "VERSION_ID": "24.04"}),
              patch.object(Path, "cwd", return_value=hosted.native.ROOT)):
            hosted.check_context()
            for name in hosted.EXPECTED:
                with self.subTest(name=name), patch.dict(os.environ, {name: "other"}), self.assertRaises(SystemExit):
                    hosted.check_context()
            with patch.object(sys, "argv", ["guard", "--fallback"]), self.assertRaises(SystemExit):
                hosted.check_context()
            with patch.object(hosted.platform, "machine", return_value="aarch64"), self.assertRaises(SystemExit):
                hosted.check_context()

    def test_checkout_requires_exact_history_and_clean_tree(self):
        expected = [""] + [f"{commit} {tree} {parent}" for (commit, tree), (parent, _)
                           in zip(hosted.CHAIN, hosted.CHAIN[1:])]
        expected += [hosted.CHAIN[-1][1], hosted.SOURCE + "\n" + hosted.TREE, hosted.SOURCE,
                     "\n".join("A\t" + path for path in hosted.ADDITIONS), ""]
        with patch.object(hosted.native, "command", side_effect=expected):
            hosted.check_checkout()  # Includes the real seven reviewed source hashes.
        for i in range(len(expected)):
            changed = expected.copy()
            changed[i] += "\nM\tinstall.sh"
            with (self.subTest(i=i), patch.object(hosted.native, "command", side_effect=changed),
                  self.assertRaises(SystemExit)):
                hosted.check_checkout()

    def test_unexpected_identity_or_local_podman_rejected_before_access(self):
        with patch.object(hosted.pwd, "getpwuid", return_value=SimpleNamespace(pw_name="other")), self.assertRaises(SystemExit):
            hosted.check_account()
        for path in (None, "/usr/local/bin/podman"):
            with patch.object(hosted.shutil, "which", return_value=path), self.assertRaises(SystemExit):
                hosted.check_tools()

    def test_existing_profile_hooks_or_mounts_stop_without_mutation(self):
        with tempfile.TemporaryDirectory() as tmp:
            home, runtime, config, defaults = [Path(tmp) / name for name in ("home", "run", "etc", "share")]
            args = home, runtime, config, defaults
            hosted.check_profile(*args)
            for path in (home / ".config/containers", home / ".local/share/containers", runtime / "libpod",
                         runtime / "podman", config / "containers.conf", config / "storage.conf",
                         defaults / "oci/hooks.d/example", config / "containers.conf.d/override"):
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(b"unchanged")
                with self.subTest(path=path.name), self.assertRaises(SystemExit):
                    hosted.check_profile(*args)
                self.assertEqual(path.read_bytes(), b"unchanged")
                path.unlink()
            (defaults / "mounts.conf").touch()
            with patch.object(hosted.native, "read_file", return_value=b"example"), self.assertRaises(SystemExit):
                hosted.check_profile(*args)
            (runtime / "containers").symlink_to(runtime / "missing")
            with self.assertRaises(SystemExit):
                hosted.check_profile(*args)

    def test_package_identity_and_floor_before_engine(self):
        expected = ["installed 4.9.3+ds1-1ubuntu0.2", "installed 1.0.18-1ubuntu0.24.04.1"]
        with patch.object(hosted.native, "archive", return_value=b"fixture") as files:
            for versions in (["unknown"], [expected[0], "installed 1.0.18-1"], [expected[0], "not-installed"]):
                with patch.object(hosted.native, "command", side_effect=versions), self.assertRaises(SystemExit):
                    hosted.check_packages()
            with (patch.object(hosted.native, "command", side_effect=expected),
                  patch.dict(hosted.native.PROFILES, {hosted.PROFILE: "other"}), self.assertRaises(SystemExit)):
                hosted.check_packages()
            files.assert_not_called()
            with patch.object(hosted.native, "command", side_effect=expected), self.assertRaises(SystemExit):
                hosted.check_packages()
            with (patch.object(hosted.native, "command", side_effect=expected),
                  patch.object(hosted, "FILESYSTEM", hashlib.sha256(b"fixture").hexdigest())):
                hosted.check_packages()
            self.assertEqual(files.call_count, 2)

    def test_verifier_uid_gid_and_pid_limit_are_supported(self):
        hosted.check_resources(resources())
        for kind in ("uidmap", "gidmap"):
            for key, value in (("container_id", 1655), ("host_id", 0), ("size", 1653)):
                host = resources()
                host["idMappings"][kind][1][key] = value
                with self.subTest(kind=kind, key=key), self.assertRaises(SystemExit):
                    hosted.check_resources(host)
        for change in ({"cgroupVersion": "v1"}, {"cgroupControllers": []}):
            with self.assertRaises(SystemExit):
                hosted.check_resources(resources() | change)

    def test_existing_objects_or_wrong_engine_version_stop_without_removal(self):
        expected = [json.dumps({"host": resources()}), "podman version 4.9.3", "", "", "", ""]
        for i in range(1, len(expected) + 1):
            reply = expected.copy()
            if i < len(reply):
                reply[i] = "unexpected"
            cli = Mock(side_effect=reply)
            with patch.object(hosted.native, "local_engine", return_value=(cli, ["/usr/bin/podman", "--remote=false"])) as preflight:
                if i < len(reply):
                    with self.assertRaises(SystemExit):
                        hosted.check_engine()
                else:
                    hosted.check_engine()
            self.assertEqual(preflight.call_args.args[0], "podman")
            self.assertFalse(preflight.call_args.args[1].exists())
            for call in cli.call_args_list:
                self.assertTrue(call.args[0] in ("info", "--version") or call.args[1] == "ls")

    def test_no_docker_remote_or_substituted_podman(self):
        for prefix in (["/usr/bin/docker"], ["/usr/bin/podman", "--remote=true"],
                       ["/tmp/podman", "--remote=false"], ["/usr/bin/podman", "--remote=false", "--url"]):
            cli = Mock()
            with patch.object(hosted.native, "local_engine", return_value=(cli, prefix)), self.assertRaises(SystemExit):
                hosted.check_engine()
            cli.assert_not_called()

    def test_native_docker_requires_distinct_rootless_identity(self):
        # No daemon, socket or real CLI. The normal hosted Docker evidence cannot suffice.
        sock = Path(f"/run/user/{os.geteuid()}/docker.sock")
        with (tempfile.TemporaryDirectory() as profile,
              patch.object(hosted.shutil, "which", return_value="/usr/bin/docker"),
              patch.object(Path, "exists", return_value=True),
              patch.object(Path, "is_socket", return_value=True),
              patch.object(Path, "resolve", return_value=sock),
              patch.object(Path, "stat", return_value=SimpleNamespace(st_uid=os.geteuid()))):
            for version, options in (("28.0.4 linux amd64", '["name=seccomp"]'),
                                     ("28.0.4 linux amd64", '["name=rootless-not"]'),
                                     ("27.0.0 linux amd64", '["name=rootless"]'),
                                     ("28.0.4 linux arm64", '["name=rootless"]')):
                with (patch.object(hosted.native, "command", side_effect=[version, options]),
                      self.assertRaises(SystemExit)):
                    hosted.native.local_engine("docker", Path(profile))
            with (patch.object(hosted.native, "command", side_effect=["28.0.4 linux amd64", '["name=rootless"]']),
                  redirect_stdout(StringIO())):
                _, endpoint = hosted.native.local_engine("docker", Path(profile))
                self.assertEqual(endpoint, ["/usr/bin/docker", "--host", "unix://" + str(sock)])

    def test_inert_template_and_fixed_entry_hashes(self):
        draft = (hosted.native.ROOT / hosted.ADDITIONS[2]).read_text()
        self.assertNotIn("docker", draft.lower())
        self.assertNotIn("workflow_dispatch", draft)
        self.assertIn(hosted.EXPECTED["GITHUB_REF"], draft)
        self.assertIn(hosted.SOURCE, draft)
        self.assertIn(hosted.TREE, draft)
        self.assertIn("fetch-depth: 7", draft)
        self.assertIn("GIT_NO_REPLACE_OBJECTS=1", draft)
        self.assertIn("refs/replace/", draft)
        self.assertIn("set -euo pipefail", draft)
        for flag in ("created", "deleted", "forced"):
            self.assertIn("toJSON(github.event." + flag + ") == 'false'", draft)
        pins = draft.split("<<'PINS'\n", 1)[1].split("\n          PINS\n", 1)[0].splitlines()
        self.assertEqual(len(pins), 5)
        for line in pins:
            digest, name = line.strip().split("  ")
            self.assertEqual(digest, hashlib.sha256((hosted.native.ROOT / name).read_bytes()).hexdigest())

    def test_product_lineage_from_actual_checkout(self):
        def git(*args):
            return hosted.native.command(["/usr/bin/git", "--no-replace-objects", "-C", str(hosted.native.ROOT), *args])
        for (commit, tree), (parent, _) in zip(hosted.CHAIN, hosted.CHAIN[1:]):
            self.assertEqual(git("show", "-s", "--format=%H %T %P", commit), f"{commit} {tree} {parent}")
        self.assertEqual(git("rev-parse", hosted.CHAIN[-1][0] + "^{tree}"), hosted.CHAIN[-1][1])

    def test_no_execution_after_failed_gate_and_only_one_fixed_command(self):
        gates = ("check_context", "check_checkout", "check_account", "check_tools", "check_packages", "check_engine")
        for fail in (*gates, None):
            with self.subTest(fail=fail), ExitStack() as stack:
                run = stack.enter_context(patch.object(hosted.os, "execve"))
                for gate in gates:
                    check = stack.enter_context(patch.object(hosted, gate))
                    if gate == fail:
                        check.side_effect = SystemExit("stop")
                if fail:
                    with self.assertRaises(SystemExit):
                        hosted.main()
                    run.assert_not_called()
                else:
                    with redirect_stdout(StringIO()):
                        hosted.main()
                    run.assert_called_once_with("/usr/bin/python3", ["/usr/bin/python3", "-I", "-B",
                        "tests/integration/installer_release_native.py", "--engine", "podman"],
                        {"HOME": "/home/runner", "PATH": "/usr/local/bin:/usr/bin:/bin"})


if __name__ == "__main__":
    unittest.main()

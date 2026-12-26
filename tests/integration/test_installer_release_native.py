"""Local guard tests. These use no engine and provide no native evidence."""
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import Mock, call, patch

sys.path.insert(0, str(Path(__file__).resolve().parent))
import installer_release_native as native


TOKEN = "a" * 64
IMAGE = "b" * 64


def inspect_result(**fields):
    config = {"Labels": {native.LABEL: TOKEN, "org.craftos.qa.source": native.PINS[native.SOURCE]},
              "User": "1654:1654"}
    return json.dumps([dict({"Id": IMAGE, "Config": config, "Architecture": "amd64", "Os": "linux"}, **fields)])


class NativeGuardTests(unittest.TestCase):
    def test_endpoint_guard_passes_through_only_the_preflighted_engine(self):
        with tempfile.TemporaryDirectory(prefix="test engine ") as tmp:
            root = Path(tmp)
            target = root / "probe"
            target.write_text("""#!/bin/bash
set -eu
if [[ $1 == --host ]]; then shift 2; else shift; fi
case "$1 $2" in
    "container start") cat; exit 1 ;;
    "container inspect") echo 'exited 1' ;;
    *) exit 7 ;;
esac
""")
            target.chmod(0o700)
            for engine, good, other in (
                ("docker", ["--host", "unix:///one"], ["--host", "unix:///two"]),
                ("podman", ["--remote=false"], ["--remote=true"]),
            ):
                native.engine_guard(root, engine, [str(target), *good])
                start = ["container", "start", "--attach", "--interactive", IMAGE]
                for endpoint, code in ((other, 96), (good, 1)):
                    result = subprocess.run([str(root / engine), *endpoint, *start], input=b"packet",
                                            env={"PATH": "/usr/bin:/bin"}, capture_output=True, timeout=5)
                    self.assertEqual(result.returncode, code)
                    self.assertEqual(result.stdout, b"packet" if code == 1 else b"")
                    self.assertEqual(result.stderr, b"")
                    native.observe_exit(tmp, 1 if code == 1 else None)

    def test_launcher_refusal_cannot_mask_missing_or_wrong_helper_exit(self):
        with tempfile.TemporaryDirectory() as tmp:
            file = Path(tmp) / "observed"
            with self.assertRaises(SystemExit):
                native.observe_exit(tmp, 1)
            for data in (b"started\n", b"started\nexited 0\n", b"started\nexited 125\n",
                         b"started\nexited 1\nstarted\nexited 1\n"):
                file.write_bytes(data)
                with self.assertRaises(SystemExit):
                    native.observe_exit(tmp, 1)
                with self.assertRaises(SystemExit):
                    native.observe_exit(tmp, None)

    def test_source_mismatch_blocks_before_import(self):
        with patch.dict(native.PINS, {native.SOURCE: "0" * 64}):
            with self.assertRaisesRegex(SystemExit, "Source differs"):
                native.check_sources()

    def test_no_fallback_for_absent_remote_rootful_or_incompatible_podman(self):
        with tempfile.TemporaryDirectory() as profile, patch.object(native, "command") as command:
            with patch.object(native.shutil, "which", return_value=None):
                with self.assertRaisesRegex(SystemExit, "unavailable"):
                    native.local_engine("podman", Path(profile))
                command.assert_not_called()
            with patch.object(native.shutil, "which", return_value="/usr/bin/podman"):
                for info in ("true linux amd64 true", "false linux amd64 false", "true linux arm64 false"):
                    command.return_value = info
                    with self.assertRaisesRegex(SystemExit, "Local rootless Podman"):
                        native.local_engine("podman", Path(profile))
                    argv = command.call_args.args[0]
                    self.assertEqual(argv[:3], ["/usr/bin/podman", "--remote=false", "info"])
                    env = command.call_args.kwargs["env"]
                    self.assertEqual(set(env), {"PATH", "HOME", "XDG_RUNTIME_DIR", "LC_ALL", "TMPDIR",
                                                "DOCKER_CONFIG", "REGISTRY_AUTH_FILE"})
                    self.assertEqual(env["TMPDIR"], profile)
                    self.assertEqual(Path(env["REGISTRY_AUTH_FILE"]).read_bytes(), b"{}\n")

    def test_missing_import_acknowledgement_removes_only_own_untagged_image(self):
        interrupted = subprocess.TimeoutExpired("import", 60)
        cli = Mock(side_effect=["", interrupted, IMAGE, inspect_result(), "", ""])
        with patch.object(native.secrets, "token_hex", return_value=TOKEN):
            with self.assertRaises(subprocess.TimeoutExpired):
                native.run_matrix("podman", cli, b"test", "/unused")
        self.assertEqual(cli.call_args_list[1].args[:2], ("image", "import"))
        self.assertEqual(cli.call_args_list[1].args[-1], "-")
        self.assertEqual(cli.call_args_list[1].kwargs["payload"], b"test")
        lookup = call("image", "ls", "--all", "--no-trunc", "--quiet", "--filter",
                      f"label={native.LABEL}={TOKEN}")
        self.assertEqual(cli.call_args_list[2:], [lookup, call("image", "inspect", IMAGE),
                                                  call("image", "rm", "--no-prune", IMAGE), lookup])

    def test_ambiguous_or_foreign_image_never_removed(self):
        other = "c" * 64
        for result in (
            inspect_result(RepoTags=["unrelated:local"]), inspect_result(Id=other),
            inspect_result(Config={"Labels": {native.LABEL: other}}),
            inspect_result(Config={"Labels": {native.LABEL: TOKEN, "org.craftos.qa.source": other}}),
        ):
            cli = Mock(side_effect=["", subprocess.TimeoutExpired("import", 60), IMAGE, result])
            with patch.object(native.secrets, "token_hex", return_value=TOKEN):
                with self.assertRaisesRegex(SystemExit, "ambiguous test image"):
                    native.run_matrix("podman", cli, b"test", "/unused")
            self.assertEqual(cli.call_count, 4)
            self.assertEqual(cli.call_args, call("image", "inspect", IMAGE))

    def test_no_cleanup_on_preexisting_or_multiple_matches(self):
        for responses in ([IMAGE, inspect_result()], [IMAGE + "\n" + IMAGE]):
            cli = Mock(side_effect=responses)
            with patch.object(native.secrets, "token_hex", return_value=TOKEN):
                with self.assertRaises(SystemExit):
                    native.run_matrix("podman", cli, b"test", "/unused")
            for request in cli.call_args_list:
                self.assertIn(request.args[:2], (("image", "ls"), ("image", "inspect")))


if __name__ == "__main__":
    unittest.main()

"""Runner regressions using only synthetic profiles and a Unix API stub."""

import json
import os
from pathlib import Path
import signal
import subprocess
import sys
import tempfile
import time
import unittest

RUNNER = Path(__file__).with_name("run-podman.sh")

PODMAN = '''
import json, os, socket, sys
from pathlib import Path

state = Path(__file__).parent
args = sys.argv[1:]
if "--version" in args:
    print("podman version 4.9.3")
elif "info" in args:
    if (state / "foreign-store").exists():
        print("true", Path(os.environ["XDG_DATA_HOME"]).parent.parent / "foreign-store",
              args[args.index("--runroot") + 1])
    else:
        print("true", args[args.index("--root") + 1], args[args.index("--runroot") + 1])
elif "service" in args:
    (state / "server-env").write_text(json.dumps(dict(os.environ)))
    if (state / "fail-startup").exists():
        sys.exit("PRIVATE_PODMAN_LOG_SENTINEL")
    with socket.socket(socket.AF_UNIX) as server:
        server.bind(args[-1].removeprefix("unix://"))
        server.listen()
        while True:
            with server.accept()[0] as client:
                client.recv(4096)
                client.sendall(b"HTTP/1.1 200 OK\\r\\nContent-Length: 2\\r\\n\\r\\nOK")
elif "ps" in args:
    def live(pid):
        stat = Path(f"/proc/{pid}/stat")
        try:
            return stat.read_text().rsplit(")", 1)[1].split()[0] != "Z"
        except FileNotFoundError:
            return False

    if (state / "test-pids").exists():
        if any(live(pid) for pid in json.loads((state / "test-pids").read_text())):
            (state / "premature-cleanup").touch()
    if (state / "container").exists():
        if "--filter" in args:
            (state / "ps-filter").write_text(args[args.index("--filter") + 1])
        print("feed123")
elif "rm" in args:
    assert args[-1] == "feed123", args
    (state / "container").unlink()
elif "reset" in args:
    (state / "reset-called").touch()
else:
    sys.exit(f"Unexpected arguments: {args}")
'''

DOTNET = '''
import json, os, signal, subprocess, sys, time
from pathlib import Path

state = Path(__file__).parent
if (state / "block-tests").exists():
    # Wait until a descendant has installed its TERM handler. It must not be
    # able to outlive the runner's cleanup even if it ignores TERM.
    child = subprocess.Popen([sys.executable, "-c",
        "import signal, time; signal.signal(signal.SIGTERM, signal.SIG_IGN); "
        "print('ready', flush=True); time.sleep(60)"], stdout=subprocess.PIPE)
    assert child.stdout.readline() == b"ready\\n"
    (state / "container").touch()
    (state / "test-pids").write_text(json.dumps([os.getpid(), child.pid]))
    print("ready", flush=True)
    time.sleep(60)
'''


class PodmanRunnerTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix="pg-runner.", dir=os.environ["TMPDIR"])
        self.addCleanup(self.temp.cleanup)
        self.directory = Path(self.temp.name)
        self.commands = self.directory / "bin"
        self.commands.mkdir()
        for name, script in {"podman": PODMAN, "dotnet": DOTNET}.items():
            executable = self.commands / name
            executable.write_text(f"#!{sys.executable}\n{script}")
            executable.chmod(0o700)
        home = self.directory / "home"
        self.env = {
            "PATH": f"{self.commands}{os.pathsep}{os.defpath}",
            "HOME": str(home),
            "TMPDIR": str(self.directory),
            "XDG_CONFIG_HOME": str(home / "config"),
            "XDG_RUNTIME_DIR": str(home / "runtime"),
            "XDG_DATA_HOME": str(home / "data"),
            "DOCKER_CONFIG": str(home / "docker"),
            "REGISTRY_AUTH_FILE": str(home / "auth.json"),
        }
        for name in (".dockercfg", "config/containers/auth.json", "runtime/containers/auth.json",
                     "docker/config.json", "auth.json"):
            canary = home / name
            canary.parent.mkdir(parents=True, exist_ok=True)
            canary.write_text("SYNTHETIC_AUTH_SENTINEL")

    def run_runner(self):
        return subprocess.run(["bash", RUNNER], env=self.env, capture_output=True, text=True, timeout=15)

    def test_api_cannot_see_caller_registry_auth_paths(self):
        result = self.run_runner()
        self.assertEqual(0, result.returncode, result.stderr)
        server = json.loads((self.commands / "server-env").read_text())
        for key in ("HOME", "XDG_CONFIG_HOME", "XDG_RUNTIME_DIR", "XDG_DATA_HOME", "DOCKER_CONFIG",
                    "REGISTRY_AUTH_FILE"):
            with self.subTest(key=key):
                value = Path(server[key])
                self.assertFalse(value.is_relative_to(Path(self.env["HOME"])), value)
                self.assertTrue(value.is_relative_to(self.directory))
        self.assertTrue((self.commands / "reset-called").exists())
        self.assertEqual([], list(self.directory.glob("craftos-pg.*")))

    def test_refuses_to_start_or_reset_a_foreign_store(self):
        (self.commands / "foreign-store").touch()
        result = self.run_runner()
        self.assertEqual(1, result.returncode)
        self.assertIn("expected rootless Podman with a private store", result.stderr)
        self.assertFalse((self.commands / "server-env").exists())
        self.assertFalse((self.commands / "reset-called").exists())
        self.assertEqual([], list(self.directory.glob("craftos-pg.*")))

    def test_api_startup_failure_reports_step_without_raw_log(self):
        (self.commands / "fail-startup").touch()
        result = self.run_runner()
        self.assertEqual(1, result.returncode)
        self.assertIn("podman version 4.9.3", result.stderr)
        self.assertIn("service exited before readiness", result.stderr)
        self.assertNotIn("PRIVATE_PODMAN_LOG_SENTINEL", result.stderr)
        self.assertEqual([], list(self.directory.glob("craftos-pg.*")))

    def test_term_stops_test_process_group_before_container_cleanup(self):
        (self.commands / "block-tests").touch()
        with subprocess.Popen(["bash", RUNNER], env=self.env, stdout=subprocess.PIPE,
                              stderr=subprocess.PIPE, start_new_session=True, text=True) as runner:
            try:
                marker = self.commands / "test-pids"
                deadline = time.monotonic() + 5
                while time.monotonic() < deadline and not marker.exists() and runner.poll() is None:
                    time.sleep(0.05)
                self.assertTrue(marker.exists(), "test process did not start")
                runner.send_signal(signal.SIGTERM)
                _, stderr = runner.communicate(timeout=10)
                self.assertEqual(143, runner.returncode, stderr)
            finally:
                # Also reap our fixture when the runner under test is broken.
                if runner.poll() is None:
                    if marker.is_file():
                        for pid in json.loads(marker.read_text()):
                            try:
                                os.kill(pid, signal.SIGKILL)
                            except ProcessLookupError:
                                pass
                    os.killpg(runner.pid, signal.SIGKILL)
        self.assertFalse((self.commands / "premature-cleanup").exists())
        self.assertFalse((self.commands / "container").exists())
        self.assertRegex((self.commands / "ps-filter").read_text(),
                         r"^label=org\.craftos\.test\.postgresql-run=craftos-pg\.[A-Za-z0-9]+$")
        self.assertEqual([], list(self.directory.glob("craftos-pg.*")))


if __name__ == "__main__":
    unittest.main()

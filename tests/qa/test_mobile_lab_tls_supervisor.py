"""Mock-only synthetic backend supervisor tests; no listener or process."""
from contextlib import contextmanager
from pathlib import Path
import os
import stat
import subprocess
import sys
import threading
import unittest
from unittest.mock import Mock, patch

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "infrastructure/mobile-lab"))
import tls_supervisor as supervisor

RUN = "a" * 32
PIN = "b" * 64
BUNDLE = (b"public", b"leaf", b"private")


class Child:
    status = None
    terminated = False
    killed = False

    def poll(self):
        return self.status

    def terminate(self):
        self.terminated = True

    def kill(self):
        self.killed = True
        self.status = -9

    def wait(self, timeout):
        self.status = -15
        return self.status


class SupervisorTests(unittest.TestCase):
    def test_prepare_retains_generated_pin_and_verifies_exact_fixed_parent(self):
        with patch.object(supervisor, "_identity"), \
                patch.object(supervisor.tls_identity, "write_fixture", return_value=PIN) as write, \
                patch.object(supervisor.tls_identity, "verify_fixture") as verify:
            self.assertEqual(supervisor.prepare(RUN), PIN)
            write.assert_called_once_with(supervisor.PARENT, RUN)
            verify.assert_called_once_with(supervisor.PARENT, RUN, PIN)

    def test_only_public_ca_exported_and_independent_pin_used(self):
        with patch.object(supervisor, "_identity"), \
                patch.object(supervisor.tls_identity, "_read_verified_fixture", return_value=BUNDLE) as read:
            self.assertEqual(supervisor.public_ca(RUN, PIN), BUNDLE[0])
            read.assert_called_once_with(supervisor.PARENT, RUN, PIN)
            read.side_effect = supervisor.tls_identity.FixtureError("invalid")
            with self.assertRaises(supervisor.SupervisorError):
                supervisor.public_ca(RUN, "c" * 64)

    def test_spawn_is_fixed_sanitized_non_shell(self):
        with patch.object(supervisor, "_fixed_binary") as binary, \
                patch.object(supervisor.subprocess, "Popen") as popen:
            supervisor._spawn(RUN)
            self.assertEqual(binary.call_count, 2)
            args, kw = popen.call_args
            self.assertEqual(args[0], [supervisor.DOTNET, supervisor.DLL])
            self.assertEqual(kw["env"]["CRAFTOS_QA_RUN"], RUN)
            self.assertEqual(kw["env"]["DOTNET_EnableDiagnostics"], "0")
            self.assertEqual(set(kw["env"]), {"PATH", "DOTNET_ROOT", "HOME", "CRAFTOS_QA_RUN",
                                             "DOTNET_CLI_TELEMETRY_OPTOUT", "DOTNET_NOLOGO", "DOTNET_EnableDiagnostics"})
            self.assertFalse(kw["shell"])
            self.assertTrue(kw["close_fds"])
            self.assertEqual(kw["stdout"], subprocess.DEVNULL)
            self.assertEqual(kw["stderr"], subprocess.DEVNULL)

    def test_verified_serve_order_and_exact_child_cleanup(self):
        child = Child()
        stop = threading.Event()
        with patch.object(supervisor, "_identity"), patch.object(supervisor, "_claim_start") as claim, \
                patch.object(supervisor.tls_identity, "_read_verified_fixture", return_value=BUNDLE), \
                patch.object(supervisor, "_listener_state", side_effect=[False, True]), \
                patch.object(supervisor, "_spawn", return_value=child) as spawn, \
                patch.object(supervisor.tls_channel, "serve_verified", return_value=1) as relay:
            self.assertEqual(supervisor.serve(RUN, PIN, stop), 1)
            claim.assert_called_once_with(RUN)
            spawn.assert_called_once_with(RUN)
            relay.assert_called_once_with(RUN, BUNDLE, PIN, stop)
        self.assertTrue(child.terminated)
        self.assertFalse(child.killed)

    def test_existing_listener_or_used_run_refuses_child_and_relay(self):
        for used, listener in ((True, False), (False, True)):
            with self.subTest(used=used, listener=listener), \
                    patch.object(supervisor, "_identity"), \
                    patch.object(supervisor, "_claim_start", side_effect=FileExistsError if used else None), \
                    patch.object(supervisor.tls_identity, "_read_verified_fixture", return_value=BUNDLE), \
                    patch.object(supervisor, "_listener_state", return_value=listener), \
                    patch.object(supervisor, "_spawn") as spawn, \
                    patch.object(supervisor.tls_channel, "serve_verified") as relay:
                with self.assertRaises(supervisor.SupervisorError):
                    supervisor.serve(RUN, PIN, threading.Event())
                spawn.assert_not_called()
                relay.assert_not_called()

    def test_relay_failure_stops_exact_child(self):
        child = Child()
        with patch.object(supervisor, "_identity"), patch.object(supervisor, "_claim_start"), \
                patch.object(supervisor.tls_identity, "_read_verified_fixture", return_value=BUNDLE), \
                patch.object(supervisor, "_listener_state", side_effect=[False, True]), \
                patch.object(supervisor, "_spawn", return_value=child), \
                patch.object(supervisor.tls_channel, "serve_verified",
                             side_effect=supervisor.tls_channel.ChannelError("fixed failure")):
            with self.assertRaises(supervisor.SupervisorError):
                supervisor.serve(RUN, PIN, threading.Event())
        self.assertTrue(child.terminated)

    def test_fails_closed_on_wrong_namespace_or_listener(self):
        with patch.object(supervisor.tls_channel.socket, "if_nameindex", return_value=[(1, "lo"), (2, "eth0")]), \
                patch.object(supervisor.tls_channel, "read_table") as read:
            with self.assertRaises(supervisor.SupervisorError):
                supervisor._listener_state()
            read.assert_not_called()

    def test_wrong_listener_fails_instead_of_waiting(self):
        with patch.object(supervisor.tls_channel.socket, "if_nameindex", return_value=[(1, "lo")]), \
                patch.object(supervisor.tls_channel, "read_table", return_value=b"synthetic"), \
                patch.object(supervisor.tls_channel, "listeners", side_effect=[["00000000:1543"], []]), \
                patch.object(supervisor.tls_channel, "empty_udp"):
            with self.assertRaises(supervisor.SupervisorError):
                supervisor._listener_state()

    def test_start_marker_is_fixed_exclusive_and_never_reusable(self):
        @contextmanager
        def private_parent(path):
            self.assertEqual(path, supervisor.PARENT)
            yield 8
        info = Mock(st_mode=stat.S_IFREG | 0o600, st_uid=1654, st_gid=1654, st_nlink=1)
        with patch.object(supervisor.tls_identity, "_directory", private_parent), \
                patch.object(supervisor.os, "open", side_effect=[9, FileExistsError]) as open_file, \
                patch.object(supervisor.os, "fstat", return_value=info), \
                patch.object(supervisor.os, "close") as close:
            supervisor._claim_start(RUN)
            args, kw = open_file.call_args
            self.assertEqual(args, (".started-" + RUN, os.O_WRONLY | os.O_CREAT |
                                    os.O_EXCL | os.O_NOFOLLOW, 0o600))
            self.assertEqual(kw, {"dir_fd": 8})
            close.assert_called_once_with(9)
            with self.assertRaises(FileExistsError):
                supervisor._claim_start(RUN)

    def test_child_timeout_uses_only_exact_child_kill(self):
        child = Mock()
        child.poll.side_effect = [None, -9]
        child.wait.side_effect = [subprocess.TimeoutExpired("synthetic", 5), -9]
        supervisor._stop_child(child)
        child.terminate.assert_called_once()
        child.kill.assert_called_once()
        self.assertEqual(child.wait.call_count, 2)


if __name__ == "__main__":
    unittest.main()

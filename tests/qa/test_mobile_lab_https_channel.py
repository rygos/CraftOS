"""Pure source fixtures for the unregistered #338 host/container substrate.

All socket objects are mocks; no ADB, engine, listener or real network access.
"""
from contextlib import contextmanager, ExitStack
from pathlib import Path
import stat
import struct
import subprocess
import sys
import threading
from types import SimpleNamespace
import unittest
from unittest.mock import MagicMock, Mock, patch

ROOT = Path(__file__).resolve().parents[2]
LAB = ROOT / "infrastructure/mobile-lab"
sys.path.insert(0, str(LAB))
import tls_channel as channel

HEADER = b"  sl  local_address rem_address   st tx_queue rx_queue\n"
LOCAL = b"   0: 0100007F:1543 00000000:0000 0A 00000000:00000000\n"
WILDCARD = b"   1: 00000000:1543 00000000:0000 0A 00000000:00000000\n"
OTHER = b"   2: 0100007F:1234 00000000:0000 0A 00000000:00000000\n"
IPV6 = b"   0: 00000000000000000000000000000000:1543 00000000000000000000000000000000:0000 0A 00000000:00000000\n"
DIRSTAT = SimpleNamespace(st_mode=stat.S_IFDIR | 0o700, st_uid=1654, st_gid=1654, st_dev=11, st_ino=12)
SOCKSTAT = SimpleNamespace(st_mode=stat.S_IFSOCK | 0o600, st_uid=1654, st_gid=1654, st_dev=11, st_ino=13, st_nlink=1)


class RelaySourceTests(unittest.TestCase):
    def test_exact_loopback_listener(self):
        channel.exact_backend_listener(HEADER + LOCAL, HEADER)
        self.assertEqual(channel.listeners(HEADER + LOCAL, 8), [channel.TARGET_HEX])

    def test_reject_wildcard_listener(self):
        with self.assertRaises(channel.ChannelError):
            channel.exact_backend_listener(HEADER + WILDCARD, HEADER)

    def test_reject_other_or_duplicate_listener(self):
        for value in (HEADER + LOCAL + OTHER, HEADER + LOCAL + LOCAL, HEADER):
            with self.subTest(value=value), self.assertRaises(channel.ChannelError):
                channel.exact_backend_listener(value, HEADER)

    def test_reject_ipv6_listener(self):
        with self.assertRaises(channel.ChannelError):
            channel.exact_backend_listener(HEADER + LOCAL, HEADER + IPV6)

    def test_reject_malformed_or_oversized_table(self):
        for value in (b"", b"bad", HEADER + b"bad\n", HEADER + b"x" * channel.MAX_TABLE,
                      HEADER + LOCAL.replace(b"0A", b"ZZ")):
            with self.subTest(value=value[:32]), self.assertRaises(channel.ChannelError):
                channel.listeners(value, 8)

    def test_backend_no_udp_sockets(self):
        channel.empty_udp(HEADER)
        for value in (HEADER + LOCAL, b"bad", b""):
            with self.assertRaises(channel.ChannelError):
                channel.empty_udp(value)

    def test_exact_peer_credentials_and_cross_namespace_pid_zero(self):
        self.assertTrue(channel.exact_peer(struct.pack("iII", 12, 1654, 1654)))
        self.assertTrue(channel.exact_peer(struct.pack("iII", 0, 1654, 1654)))

    def test_reject_peer_uid_gid_and_malformed_credentials(self):
        for raw in (struct.pack("iII", 12, 0, 1654), struct.pack("iII", 12, 1654, 0),
                    struct.pack("iII", 12, 65534, 65534), struct.pack("iII", -1, 1654, 1654),
                    b"", b"x" * 13, None):
            with self.subTest(raw=raw):
                self.assertFalse(channel.exact_peer(raw))

    def test_private_socket_and_directory_stamps(self):
        self.assertEqual(channel.directory_stamp(DIRSTAT), (11, 12, DIRSTAT.st_mode, 1654, 1654))
        self.assertEqual(channel.socket_stamp(SOCKSTAT), (11, 13, SOCKSTAT.st_mode, 1654, 1654, 1))

    def test_reject_socket_modes_links_owner_and_non_socket(self):
        for changes in ({"st_mode": stat.S_IFSOCK | 0o660}, {"st_mode": stat.S_IFLNK | 0o600},
                        {"st_uid": 0}, {"st_gid": 0}, {"st_nlink": 2}):
            candidate = SimpleNamespace(**(vars(SOCKSTAT) | changes))
            with self.subTest(changes=changes), self.assertRaises(channel.ChannelError):
                channel.socket_stamp(candidate)

    def test_reject_directory_mode_owner_or_non_directory(self):
        for changes in ({"st_mode": stat.S_IFDIR | 0o755}, {"st_uid": 0},
                        {"st_gid": 0}, {"st_mode": stat.S_IFLNK | 0o700}):
            candidate = SimpleNamespace(**(vars(DIRSTAT) | changes))
            with self.subTest(changes=changes), self.assertRaises(channel.ChannelError):
                channel.directory_stamp(candidate)

    @staticmethod
    @contextmanager
    def fake_directory():
        yield 7

    def fake_listener(self, *, entries=None, changed=False):
        stack = ExitStack()
        self.addCleanup(stack.close)
        listener = Mock()
        stack.enter_context(patch.object(channel, "open_directory", self.fake_directory))
        stack.enter_context(patch.object(channel.os, "fstat", return_value=DIRSTAT))
        stack.enter_context(patch.object(channel.os, "listdir", side_effect=entries or [[], []]))
        stack.enter_context(patch.object(channel.os, "stat", return_value=SOCKSTAT))
        stack.enter_context(patch.object(channel.os, "umask", return_value=0o077))
        bind = stack.enter_context(patch.object(channel.socket, "socket", return_value=listener))
        unlink = stack.enter_context(patch.object(channel.os, "unlink"))
        stack.enter_context(patch.object(channel, "check_directory"))
        verification = stack.enter_context(patch.object(channel, "check_socket",
            side_effect=[None, channel.ChannelError("changed")] if changed else None))
        return listener, bind, unlink, verification

    def test_socket_creation_and_cleanup_are_exact_mock_only(self):
        listener, bind, unlink, verification = self.fake_listener()
        with channel.private_listener() as value:
            self.assertIs(value[0], listener)
        bind.assert_called_once_with(channel.socket.AF_UNIX, channel.socket.SOCK_STREAM)
        listener.bind.assert_called_once_with(channel.SOCKET_PATH)
        listener.close.assert_called_once()
        unlink.assert_called_once_with(channel.SOCKET_NAME, dir_fd=7)
        self.assertEqual(verification.call_count, 2)

    def test_never_unlink_preexisting_path(self):
        listener, bind, unlink, _ = self.fake_listener(entries=[["foreign"]])
        with self.assertRaises(channel.ChannelError):
            with channel.private_listener():
                self.fail("must not enter")
        bind.assert_not_called()
        unlink.assert_not_called()

    def test_never_unlink_replaced_socket(self):
        listener, _, unlink, _ = self.fake_listener(changed=True)
        with self.assertRaises(channel.ChannelError):
            with channel.private_listener():
                pass
        listener.close.assert_called_once()
        unlink.assert_not_called()

    def test_wrong_peer_never_connects_to_backend(self):
        client = MagicMock()
        client.__enter__.return_value = client
        client.__exit__.return_value = False
        client.getsockopt.return_value = struct.pack("iII", 1, 0, 0)
        listener = Mock()
        listener.accept.return_value = (client, "")
        @contextmanager
        def fake():
            yield listener, 7, None, None
        with patch.object(channel, "verify_backend_tls"), patch.object(channel, "private_listener", fake), \
                patch.object(channel, "check_socket"), patch.object(channel, "backend_socket") as backend, \
                patch("builtins.print"):
            with self.assertRaises(channel.ChannelError):
                channel.serve_verified("a" * 32, (), "b" * 64, threading.Event())
            backend.assert_not_called()


class HostGuardSourceTests(unittest.TestCase):
    guard = LAB / "https-channel-guards.sh"
    header = "State Recv-Q Send-Q Local Address:Port Peer Address:Port\n"
    local = "LISTEN 0 128 127.0.0.1:5443 0.0.0.0:*\n"

    def shell(self, script, *args):
        return subprocess.run(
            ["bash", "-c", 'set -euo pipefail; source "$1"; shift; ' + script, "bash", str(self.guard), *args],
            capture_output=True, text=True, timeout=5, check=False)

    podman_caps = '["CAP_CHOWN","CAP_DAC_OVERRIDE","CAP_FOWNER","CAP_FSETID","CAP_KILL","CAP_NET_BIND_SERVICE","CAP_SETFCAP","CAP_SETGID","CAP_SETPCAP","CAP_SETUID","CAP_SYS_CHROOT"]'

    def test_exact_podman_capability_representation(self):
        for empty in ("[]", "null"):
            for nnp in ('["no-new-privileges"]', '["no-new-privileges=true"]'):
                result = self.shell('qa_podman_capability_metadata "$@"',
                                    "podman version 5.7.0", empty, self.podman_caps, nnp, empty, empty)
                self.assertEqual(result.returncode, 0)
                self.assertEqual(result.stdout, "")

    def test_capability_metadata_rejects_unproven_engine_or_drop_set(self):
        good = ["podman version 5.7.0", "[]", self.podman_caps, '["no-new-privileges"]', "[]", "[]"]
        for index, value in ((0, "podman version 5.7.1"), (0, "Docker version 28.0.4"),
                             (2, '["ALL"]'), (2, "[]"), (2, "null"),
                             (2, self.podman_caps.replace('"CAP_CHOWN",', "")),
                             (2, self.podman_caps.replace('"CAP_CHOWN"', '"CAP_SYS_ADMIN"')),
                             (2, self.podman_caps.replace('"CAP_CHOWN"', '"CAP_CHOWN","CAP_CHOWN"'))):
            candidate = good.copy()
            candidate[index] = value
            self.assertNotEqual(self.shell('qa_podman_capability_metadata "$@"', *candidate).returncode, 0)
        self.assertNotEqual(self.shell('qa_podman_capability_metadata "$@"', *good[:-1]).returncode, 0)

    def test_capability_metadata_rejects_added_bounding_effective_or_nnp_drift(self):
        good = ["podman version 5.7.0", "[]", self.podman_caps, '["no-new-privileges"]', "[]", "[]"]
        for index, value in ((1, '["CAP_CHOWN"]'), (4, '["CAP_CHOWN"]'), (5, '["CAP_CHOWN"]'),
                             (3, "[]"), (3, '["no-new-privileges=false"]'),
                             (3, '["no-new-privileges","seccomp=unconfined"]'),
                             (1, ""), (4, ""), (5, "")):
            candidate = good.copy()
            candidate[index] = value
            self.assertNotEqual(self.shell('qa_podman_capability_metadata "$@"', *candidate).returncode, 0)

    def test_guest_exact_ipv4_listener(self):
        for value in (self.header + self.local, (self.header + self.local).rstrip("\n")):
            self.assertEqual(self.shell('qa_guest_listener active "$1"', value).returncode, 0)
        for value in (self.header, self.header.rstrip("\n")):
            self.assertEqual(self.shell('qa_guest_listener absent "$1"', value).returncode, 0)

    def test_guest_wildcard_ipv6_and_multiple_listeners_refused(self):
        for value in (self.header + self.local.replace("127.0.0.1", "0.0.0.0"),
                      self.header + self.local.replace("127.0.0.1", "[::]"),
                      self.header + self.local.replace("127.0.0.1", "*"),
                      self.header + self.local + self.local, self.header + self.local + "\n",
                      self.header + "\n" + self.local, self.header):
            self.assertNotEqual(self.shell('qa_guest_listener active "$1"', value).returncode, 0)

    def test_guest_absent_rejects_existing_listener_and_malformed_output(self):
        for value in (self.header + self.local, "missing header", self.header + "bad\n", self.header + "\n"):
            self.assertNotEqual(self.shell('qa_guest_listener absent "$1"', value).returncode, 0)

    def test_channel_mounts_only_fixed_rw_backend_ro_emulator(self):
        script = 'qa_channel_volume=owned; qa_mount_set "$1" "$2"'
        rw = "volume|owned|/run/craftos-mobile-qa|true"
        ro = "volume|owned|/run/craftos-mobile-qa|false"
        self.assertEqual(self.shell(script, "backend", rw).returncode, 0)
        self.assertEqual(self.shell(script, "emulator", ro).returncode, 0)
        self.assertEqual(self.shell(script, "emulator", ro + "\nbind|/dev/kvm|/dev/kvm|true").returncode, 0)
        for role, value in (("backend", ro), ("emulator", rw), ("emulator", ro + "\n" + ro),
                            ("viewer", ro), ("emulator", ro + "\nbind|/var/run/docker.sock|/var/run/docker.sock|true"),
                            ("backend", rw + "\nbind|/dev/kvm|/dev/kvm|true")):
            self.assertNotEqual(self.shell(script, role, value).returncode, 0)

    def test_adb_reverse_literal_no_arbitrary_command_or_fallback(self):
        script = r'''
qa_run_context() { return 0; }
qa_emulator_id=synthetic
cli=(mock)
timeout() { printf '%s\n' "$@"; }
qa_reverse_attempted=yes
qa_adb "$1"
'''
        result = self.shell(script, "install-reverse")
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("reverse\n--no-rebind\ntcp:localhost:5443\nlocalfilesystem:/run/craftos-mobile-qa/channel.sock", result.stdout)
        self.assertNotIn("\ntcp:5443\n", result.stdout)
        for action in ("arbitrary", "reverse --remove-all", "forward"):
            self.assertNotEqual(self.shell(script, action).returncode, 0)

    def test_failed_install_reverse_attempt_has_no_fallback(self):
        script = r'''
qa_verify_channel() { return 0; }
qa_reverse_state() { [[ $1 == absent ]]; }
calls=0
qa_adb() { [[ $1 == install-reverse ]] || return 2; calls=$((calls+1)); return 1; }
if qa_install_reverse; then exit 3; fi
if qa_install_reverse; then exit 4; fi
[[ $calls == 1 && $qa_reverse_used == yes && $qa_reverse_attempted == yes ]]
'''
        result = self.shell(script)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(result.stdout, "")

    def test_cleanup_refuses_unknown_reverse_mapping(self):
        script = r'''
qa_reverse_attempted=yes
qa_verify_emulator_adb() { return 0; }
qa_adb() { case "$1" in reverses) printf '%s\n' '(reverse) tcp:5443 localfilesystem:/unknown';; *) printf '%s\n' 'unexpected action';; esac; }
qa_remove_reverse
'''
        result = self.shell(script)
        self.assertNotEqual(result.returncode, 0)
        self.assertEqual(result.stdout, "")

    def test_channel_pins_exact_socket_identity_for_same_run(self):
        script = r'''
qa_verify_container() { return 0; }
qa_run_context() { return 0; }
qa_backend_id=backend
qa_emulator_id=emulator
phase=initial
qa_socket_observation() {
  if [[ $phase == initial ]]; then printf '%s\n' 1:2 1:3
  else printf '%s\n' 1:2 1:4; fi
}
qa_verify_channel
[[ $qa_socket_identity == $'1:2\n1:3' ]]
phase=changed
if qa_verify_channel; then exit 8; fi
[[ $qa_socket_identity == $'1:2\n1:3' ]]
'''
        self.assertEqual(self.shell(script).returncode, 0)

    def test_reverse_state_requires_exact_single_mapping_and_no_forward(self):
        script = r'''
qa_verify_emulator_adb() { return 0; }
fixture_reverses=$1
fixture_forwards=$2
fixture_listeners=$3
qa_adb() {
  case "$1" in
    reverses) printf '%s' "$fixture_reverses" ;;
    forwards) printf '%s' "$fixture_forwards" ;;
    listeners) printf '%s' "$fixture_listeners" ;;
    *) return 1 ;;
  esac
}
qa_reverse_state active
'''
        mapping = "(reverse) tcp:localhost:5443 localfilesystem:/run/craftos-mobile-qa/channel.sock"
        evidence = self.header + self.local
        self.assertEqual(self.shell(script, mapping, "", evidence).returncode, 0)
        for reverse, forward in ((mapping + "\n" + mapping, ""), (mapping.replace("localhost:", ""), ""),
                                 (mapping, "emulator-5554 tcp:1234 tcp:1234")):
            self.assertNotEqual(self.shell(script, reverse, forward, evidence).returncode, 0)


if __name__ == "__main__":
    unittest.main()

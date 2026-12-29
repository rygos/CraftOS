"""No engine, socket, process inspection or database. Only synthetic observations."""
import json
from pathlib import Path
from types import SimpleNamespace
import stat
import struct
import unittest
from unittest.mock import patch

import first_admin_runner as guard


class RunnerTests(unittest.TestCase):
    def setUp(self):
        self.path = Path("/mock/podman.sock")
        self.endpoint = "unix:///mock/podman.sock"
        self.argv = ["podman", "--remote=false", "--root", "/mock/data/containers/storage", "--runroot",
                     "/mock/run/s", "--tmpdir", "/mock/p", "--cgroup-manager=cgroupfs", "system", "service",
                     "--time=0", self.endpoint]
        self.shell = guard.Process(10, 2, 2, 2, 100, (1001,) * 4, "/usr/bin/bash", ["bash"], 1, 2, 3, 4, (0, 0, 4294967295))
        leader = self.shell._replace(pid=20, ppid=10, group=20, session=20, start=110, exe="/usr/bin/podman", argv=self.argv)
        child = leader._replace(pid=30, ppid=20, start=120, user=5, mnt=6, mapping=(0, 1001, 1))
        self.rows = {10: self.shell, 20: leader, 30: child}
        self.node = SimpleNamespace(st_mode=stat.S_IFSOCK | 0o600, st_uid=1001, st_nlink=1,
                                    st_dev=1, st_ino=23, st_ctime_ns=90)
        self.info = {"host": {"security": {"rootless": True}},
                     "store": {"graphRoot": self.argv[3], "runRoot": self.argv[5]}}

    def probe(self, rows, peer=30, owner=1001, after=None, changed=None):
        with (patch.object(guard, "process", side_effect=rows.__getitem__),
              patch.object(Path, "lstat", return_value=self.node) as status,
              patch.object(guard.socket, "socket") as socket,
              patch.object(guard.http.client, "HTTPResponse") as response):
            stamp = guard.socket_stamp(self.path, 1001)
            client = socket.return_value.__enter__.return_value
            client.getsockopt.return_value = struct.pack("3i", peer, owner, 1001)

            def sent(_):
                rows.update(after or {})
                status.return_value = changed or self.node

            client.sendall.side_effect = sent
            reply = response.return_value.__enter__.return_value
            reply.status = 200
            reply.read.return_value = json.dumps(self.info)
            guard.attest_service(self.shell, 1001, self.path, stamp, Path(self.argv[3]), Path(self.argv[5]), self.endpoint)
            client.sendall.assert_called_once()

    def test_direct(self):
        direct = self.rows[30]._replace(pid=20, ppid=10)
        self.probe({10: self.shell, 20: direct}, peer=20)

    def test_single_reexec(self):
        self.probe(self.rows)

    def test_foreign_or_extra_supervisor(self):
        for change in (dict(ppid=40), dict(ppid=1), dict(user=5), dict(mnt=6), dict(start=121)):
            with self.subTest(change=change), self.assertRaises(RuntimeError):
                self.probe({**self.rows, 20: self.rows[20]._replace(**change), 40: self.rows[20]._replace(pid=40)})

    def test_both_podman_processes_are_bound(self):
        for pid in (20, 30):
            for change in (dict(argv=self.argv[:-1]), dict(argv=["other", *self.argv[1:]]),
                           dict(exe="/tmp/podman"), dict(uids=(1001, 0, 1001, 1001)), dict(session=80),
                           dict(group=80), dict(pidns=80), dict(net=80), dict(start=99)):
                with self.subTest(pid=pid, change=change), self.assertRaises(RuntimeError):
                    self.probe({**self.rows, pid: self.rows[pid]._replace(**change)})

    def test_peer_namespace_or_parent_mismatch(self):
        for change in (dict(user=1), dict(mnt=2), dict(mapping=(0, 1002, 1)), dict(ppid=10), dict(ppid=60)):
            with self.subTest(change=change), self.assertRaises(RuntimeError):
                self.probe({**self.rows, 30: self.rows[30]._replace(**change)})

    def test_observations_cannot_change_during_request(self):
        for pid, change in ((10, dict(start=99)), (20, dict(start=111)), (30, dict(start=121)),
                            (30, dict(user=99)), (30, dict(mnt=99)), (20, dict(ppid=40)), (30, dict(ppid=10))):
            with self.subTest(pid=pid, change=change), self.assertRaises(RuntimeError):
                self.probe(self.rows.copy(), after={pid: self.rows[pid]._replace(**change)})

    def test_wrong_socket(self):
        with self.assertRaises(RuntimeError):
            self.probe(self.rows, owner=1002)
        for change in (dict(st_uid=1002), dict(st_mode=stat.S_IFSOCK | 0o660),
                       dict(st_mode=stat.S_IFLNK | 0o700), dict(st_ino=24), dict(st_dev=2)):
            with self.subTest(change=change), self.assertRaises(RuntimeError):
                self.probe(self.rows, changed=SimpleNamespace(**(vars(self.node) | change)))

    def test_wrong_store_or_rootful(self):
        for key in ("graphRoot", "runRoot"):
            with patch.dict(self.info["store"], {key: "/foreign"}), self.assertRaises(RuntimeError):
                self.probe(self.rows)
        self.info["host"]["security"]["rootless"] = False
        with self.assertRaises(RuntimeError):
            self.probe(self.rows)


if __name__ == "__main__":
    unittest.main()

"""Exercise the actual observation and disposal paths with no engine or credentials."""
import contextlib
from copy import deepcopy
import io
import os
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parent))
import installer_docker_publish_qa as probe

Error = probe.qa.QaError
PG = probe.PG
IMAGE, NETWORK, ID = "1" * 64, "2" * 64, "3" * 64
EMPTY = {"5432/tcp": None, "8443/tcp": None}
BINDING = {"8443/tcp": [{"HostIp": "127.0.0.1", "HostPort": "34321"}], "5432/tcp": None}
CLI = b"8443/tcp -> 127.0.0.1:34321\n"
ROUTES = (b"Iface Destination Gateway Flags RefCnt Use Metric Mask MTU Window IRTT\n"
          b"eth0 00001AAC 00000000 0001 0 0 0 0000FFFF 0 0 0\n")


class FakeDocker:
    version = "28.0.4"

    def __init__(self, ports=None, cli=b"", cached=True):
        self.ports, self.cli, self.cached = ports, cli, cached
        self.net = self.name = None
        self.commands, self.running = [], False
        self.routes = ROUTES
        self.pid, self.network_id = 41, NETWORK
        self.internal, self.privileged = True, False
        self.digest, self.process = PG, "sleep"
        self.after_port = lambda: None

    def identity(self):
        pass

    def absent(self, kind, name):
        if kind == "image":
            assert name == PG and not self.cached
        elif kind == "container":
            assert self.name is None and (name == ID or name.endswith("-sleep"))
        else:
            assert kind == "network" and self.net is None and (name == NETWORK or name.endswith("-internal"))

    def inspect(self, kind, value):
        if kind == "image":
            assert value in (PG, IMAGE)
            if not self.cached:
                raise Error("not cached")
            return dict(Id="sha256:" + IMAGE, RepoDigests=[self.digest], Architecture="amd64", Os="linux")
        if kind == "network":
            assert value == NETWORK and self.net
            return dict(Id=NETWORK, Name=self.net, Internal=self.internal, Driver="bridge", EnableIPv6=False, Scope="local",
                        Labels=self.labels, Containers={ID: {}} if self.running else {})
        assert kind == "container" and value == ID and self.name
        return dict(Id=ID, Name="/" + self.name, Image="sha256:" + IMAGE, Path=self.process, Args=["180"],
                    Config=dict(Labels=self.labels, User="1654:1654"),
                    HostConfig=dict(Privileged=self.privileged, CapDrop=["ALL"], SecurityOpt=["no-new-privileges"],
                                    LogConfig={"Type": "none"}, ReadonlyRootfs=True, NetworkMode=self.net,
                                    PublishAllPorts=False, PortBindings={probe.PORT: [{"HostIp": "127.0.0.1", "HostPort": ""}]},
                                    Tmpfs={"/var/lib/postgresql": "rw,noexec,nosuid,nodev,size=16m,mode=0700,uid=1654,gid=1654"}),
                    State=dict(Running=self.running, Pid=self.pid, Status="running" if self.running else "created"),
                    Mounts=[], NetworkSettings=dict(Networks={self.net: {"NetworkID": self.network_id}}, Ports=deepcopy(self.ports)))

    def call(self, args, stage, **kwargs):
        self.commands.append(args)
        if args == ["pull", PG]:
            assert not self.cached
            self.cached = True
        elif args == ["image", "rm", "--no-prune", PG]:
            assert not self.name and not self.net
            self.cached = False
        elif args[:2] == ["network", "create"]:
            assert args[:-2] == ["network", "create", "--driver", "bridge", "--internal", "--label"]
            self.net, self.label = args[-1], args[-2]
            self.labels = dict([self.label.split("=")])
            return NETWORK.encode()
        elif args[0] == "create":
            self.name = self.net.removesuffix("-internal") + "-sleep"
            assert args == [
                "create", "--name", self.name, "--label", self.label, "--pull", "never",
                "--user", "1654:1654", "--cap-drop", "ALL", "--security-opt", "no-new-privileges",
                "--network", self.net, "--log-driver", "none", "--read-only", "--tmpfs",
                "/var/lib/postgresql:rw,noexec,nosuid,nodev,size=16m,mode=0700,uid=1654,gid=1654",
                "--publish", "127.0.0.1::8443", "--entrypoint", "sleep", IMAGE, "180",
            ]
            return ID.encode()
        elif args == ["start", ID]:
            self.running = True
        elif args == ["exec", "--user", "1654:1654", ID, "cat", "/proc/net/route"]:
            return self.routes
        elif args == ["port", ID]:
            self.after_port()
            return self.cli
        elif args == ["stop", "-t", "10", ID]:
            self.running = False
        elif args == ["rm", ID]:
            assert not self.running
            self.name = None
        elif args == ["network", "rm", NETWORK]:
            assert not self.name
            self.net = None
        else:
            raise AssertionError("unexpected engine operation")
        return b""


class PublishChecks(unittest.TestCase):
    def setUp(self):
        for target, method in ((probe.qa.subprocess, "run"), (probe.qa.q.Site, "__init__")):
            guard = patch.object(target, method, side_effect=AssertionError("no live operations"))
            guard.start()
            self.addCleanup(guard.stop)
        self.flags = set()

    def test_other_daemon_versions_stop_before_any_image_or_resource_operation(self):
        for version in ("28.0.3", "28.0.5", "28.0.4+build", "29.0.0"):
            with self.subTest(version=version):
                engine = FakeDocker(cached=False)
                engine.version = version
                flags = set()
                with patch.object(engine, "inspect", wraps=engine.inspect) as inspect:
                    with self.assertRaises(Error):
                        probe.observe(engine, flags)
                    inspect.assert_not_called()
                self.assertEqual(engine.commands, [])
                self.assertEqual(flags, {"local_daemon"})

    def test_only_concordant_absence_is_counted_as_missing(self):
        for value in (None, {}, EMPTY, {"8443/tcp": []}):
            engine = FakeDocker(value)
            self.flags.clear()
            probe.observe(engine, self.flags)
            self.assertTrue({"inspect_empty", "cli_empty", "observations_agree", "resources_clean"} <= self.flags)
            self.assertNotIn("inspect_loopback", self.flags)
            self.assertEqual([c[0] for c in engine.commands],
                             ["network", "create", "start", "exec", "port", "stop", "rm", "network"])

    def test_exact_mapping_and_pull_cleanup(self):
        engine = FakeDocker(BINDING, CLI, cached=False)
        probe.observe(engine, self.flags)
        self.assertTrue({"inspect_loopback", "cli_loopback", "observations_agree", "resources_clean"} <= self.flags)
        self.assertFalse(engine.cached)
        self.assertEqual(engine.commands[0], ["pull", PG])
        self.assertEqual(engine.commands[-1], ["image", "rm", "--no-prune", PG])

    def test_unexpected_binding_or_disagreement_is_inconclusive(self):
        for ports, cli in (
            (EMPTY, CLI), (BINDING, b""), (BINDING, CLI.replace(b"34321", b"34322")),
            (BINDING, CLI * 2), (BINDING, b"\n"), (BINDING, CLI.replace(b"127.0.0.1", b"0.0.0.0")),
            ({"8443/tcp": [{"HostIp": "::", "HostPort": "34321"}]}, CLI),
            ({"5432/tcp": BINDING["8443/tcp"]}, b""), ({"8080/tcp": None}, b""), ([], b""),
        ):
            self.flags.clear()
            with self.assertRaises(Error):
                probe.observe(FakeDocker(ports, cli), self.flags)
            self.assertNotIn("observations_agree", self.flags)
            self.assertIn("resources_clean", self.flags)

    def test_foreign_digest_or_unexpected_process_never_started(self):
        for field, value in (("digest", "example.invalid/postgres@" + PG.split("@")[1]), ("process", "other"),
                             ("internal", False), ("privileged", True)):
            self.flags.clear()
            engine = FakeDocker()
            setattr(engine, field, value)
            with self.assertRaises(Error):
                probe.observe(engine, self.flags)
            self.assertNotIn(["start", ID], engine.commands)

    def test_default_route_or_empty_route_evidence_ends_observation(self):
        for routes in (b"", ROUTES.splitlines(True)[0], ROUTES.replace(b"00001AAC", b"00000000"),
                       ROUTES.replace(b"0000FFFF", b"00000000"), ROUTES + b"x" * 65537):
            engine = FakeDocker()
            engine.routes = routes
            with self.assertRaises(Error):
                probe.observe(engine, self.flags)
            self.assertNotIn(["port", ID], engine.commands)
            self.assertIn("resources_clean", self.flags)

    def test_changed_process_or_mapping_blocks_result(self):
        for field, value in (("pid", 42), ("ports", BINDING), ("running", False), ("network_id", "4" * 64)):
            engine = FakeDocker()
            engine.after_port = lambda: setattr(engine, field, value)
            with self.assertRaises(Error):
                probe.observe(engine, self.flags)
            self.assertNotIn("observations_agree", self.flags)
            self.assertIn("resources_clean", self.flags)

    def test_port_read_failure_produces_only_fixed_inconclusive_markers(self):
        engine = FakeDocker(EMPTY)

        def fail():
            raise Error("mock detail")

        engine.after_port = fail
        with patch.object(probe, "run", lambda flags: probe.observe(engine, flags)), \
                contextlib.redirect_stdout(io.StringIO()) as output:
            self.assertEqual(probe.main(), 1)
        lines = output.getvalue().splitlines()
        self.assertEqual([line[:-2] for line in lines], ["Docker observation " + key for key in probe.MARKERS])
        self.assertTrue(all(line.endswith(("=0", "=1")) for line in lines))
        self.assertIn("Docker observation cli_empty=0", lines)
        self.assertIn("Docker observation observations_agree=0", lines)
        self.assertIn("Docker observation resources_clean=1", lines)
        self.assertIn("Docker observation diagnostic_complete=0", lines)

    def test_changed_owner_refuses_removal(self):
        engine = FakeDocker()
        engine.after_port = lambda: setattr(engine, "labels", {})
        with self.assertRaises(Error):
            probe.observe(engine, self.flags)
        self.assertFalse(any("stop" in cmd or "rm" in cmd for cmd in engine.commands))
        self.assertNotIn("resources_clean", self.flags)

    def test_hosted_entry_point_with_synthetic_daemon_only(self):
        with tempfile.TemporaryDirectory() as work:
            env = dict(GITHUB_REPOSITORY="rygos/CraftOS", GITHUB_EVENT_NAME="push", RUNNER_TEMP=work,
                       GITHUB_REF="refs/heads/test/installer-docker-internal-publish-411",
                       GITHUB_RUN_ATTEMPT="1", RUNNER_ENVIRONMENT="github-hosted")
            with patch.dict(os.environ, env), patch.object(sys, "argv", ["probe"]), \
                    patch.object(probe.qa, "Docker", return_value=FakeDocker(EMPTY)) as factory, \
                    contextlib.redirect_stdout(io.StringIO()) as output:
                old = os.umask(0o077)
                try:
                    for key, value in (("GITHUB_RUN_ATTEMPT", "2"), ("RUNNER_ENVIRONMENT", "self-hosted"),
                                       ("GITHUB_REF", "refs/heads/main"), ("GITHUB_EVENT_NAME", "pull_request")):
                        with patch.dict(os.environ, {key: value}), self.assertRaises(Error):
                            probe.run(self.flags)
                    factory.assert_not_called()
                    probe.run(self.flags)
                finally:
                    os.umask(old)
                self.assertFalse(output.getvalue())
                self.assertEqual(self.flags, set(probe.MARKERS) - {"inspect_loopback", "cli_loopback"})
                self.assertEqual(list(Path(work).iterdir()), [])


if __name__ == "__main__":
    unittest.main()

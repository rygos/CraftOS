"""Inert #411 regression fixtures. All process, Docker and TLS inputs are synthetic."""
import base64
from contextlib import redirect_stderr, redirect_stdout
from copy import deepcopy
import hashlib
import io
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import Mock, patch

sys.path.insert(0, str(Path(__file__).resolve().parent))
import installer_docker_db_lifecycle_qa as qa
import installer_docker_lifecycle_diagnostics as diagnostics
import installer_docker_private_https as https

TOKEN = "a" * 32
PREFIX = "craftos-db-qa-" + TOKEN
NET, NAME, PG_NAME = PREFIX + "-internal", PREFIX + "-host-first", PREFIX + "-pg-initial"
BRIDGE, WEB, DB, ENDPOINT, IMAGE = (c * 64 for c in "12345")
LABEL = {"org.craftos.db-lifecycle-qa": TOKEN}
ADDRESS = "172.21.0.3"
DEVICE = "br-" + BRIDGE[:12]
PEER = b" 172.21.0.3 8443 0 0"
READY = b"Healthy\n200" + PEER
INFO = b'{"product":"CraftOS","apiVersion":"v1"}\n200' + PEER
PIN = "sha256//" + base64.b64encode(hashlib.sha256(b"fixture-public").digest()).decode()


def fixture(site, root, backend, pg, uid, gid):
    site.root, site.backend, site.pg, site.uid, site.gid = root, backend, pg, uid, gid
    site.prefix, site.token, site.label = PREFIX, TOKEN, "org.craftos.db-lifecycle-qa=" + TOKEN
    site.network, site.net, site.db, site.web = BRIDGE, NET, DB, WEB
    site.containers, site.volumes, site.keys = {PG_NAME: DB, NAME: WEB}, {}, PREFIX + "-keys"
    site.web_ca, site.web_cert = root / "https-ca.crt", root / "https.crt"
    site.empty_ca_path = root / "empty-ca-path"
    site.empty_ca_path.mkdir(mode=0o700)
    for path in (site.web_ca, site.web_cert):
        path.write_bytes(b"fixture-" + path.name.encode())
        path.chmod(0o600)


class PrivateBridgeChecks(unittest.TestCase):
    def setUp(self):
        self.events, self.requests, self.replies = [], [], []
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name).resolve()
        self.docker = Mock(spec=qa.Docker)
        with patch.object(qa.q.Site, "__init__", fixture):
            self.site = qa.DockerSite(self.root, IMAGE, "6" * 64, 999, 999, self.docker, "SOURCE")
        self.route = dict(dst=ADDRESS, dev=DEVICE, prefsrc="172.21.0.1")
        self.database = dict(Name=PG_NAME, IPv4Address="172.21.0.2/16")
        self.wrong_name = (2, b"error 62 at 0 depth lookup: hostname mismatch")
        self.volumes = {}
        self.member = dict(EndpointID=ENDPOINT, Name=NAME, IPv4Address=ADDRESS + "/16")
        self.endpoint = dict(EndpointID=ENDPOINT, NetworkID=BRIDGE, IPAddress=ADDRESS, IPPrefixLen=16)
        self.network = dict(Id=BRIDGE, Name=NET, Labels=LABEL.copy(), Internal=True, EnableIPv6=False,
                            Scope="local", Driver="bridge", Containers={WEB: self.member, DB: self.database},
                            IPAM={"Config": [dict(Subnet="172.21.0.0/16", Gateway="172.21.0.1")]})
        self.site.created_bridge = dict(deepcopy(self.network), Containers={})
        self.config = dict(User="1654:1654", Labels=LABEL.copy(), Env=["ASPNETCORE_URLS=https://0.0.0.0:8443"])
        self.host = dict(NetworkMode=NET, PublishAllPorts=False, PortBindings={}, Privileged=False,
                         CapDrop=["ALL"], SecurityOpt=["no-new-privileges"], ReadonlyRootfs=True,
                         LogConfig=dict(Type="none"), Tmpfs={"/tmp": "rw,nosuid,nodev,size=128m,mode=1777"})
        self.state = dict(Status="running", Running=True, Pid=31, StartedAt="first")
        self.settings = dict(Networks={NET: self.endpoint}, Ports={"8080/tcp": None})
        self.container = dict(Id=WEB, Name="/" + NAME, Image="sha256:" + IMAGE, State=self.state,
                              Config=self.config, HostConfig=self.host, NetworkSettings=self.settings, RestartCount=0)
        self.pg = dict(Id=DB, Name="/" + PG_NAME, Config=dict(Labels=LABEL.copy()), State=dict(Running=True))
        self.docker.identity.side_effect = lambda: self.events.append("identity")
        self.docker.inspect.side_effect = self.inspect
        self.docker.call.side_effect = self.command
        self.patched(qa, "DIAG", new=qa.Diagnostic())
        self.sleep = self.patched(qa.time, "sleep")
        self.patched(subprocess, "run", side_effect=self.process)
        pem = self.patched(https.x509, "load_pem_x509_certificate")
        pem.return_value.public_key.return_value.public_bytes.return_value = b"fixture-public"
        self.after_request = lambda: None

    def patched(self, obj, name, **kwargs):
        guard = patch.object(obj, name, **kwargs)
        self.addCleanup(guard.stop)
        return guard.start()

    def inspect(self, kind, resource):
        self.events.append(kind)
        if kind == "volume":
            return deepcopy(self.volumes[resource])
        return deepcopy({("network", BRIDGE): self.network, ("container", WEB): self.container,
                         ("container", DB): self.pg}[kind, resource])

    def command(self, argv, stage, **opts):
        if argv[0] == "create":
            self.assertNotIn("--publish", argv)
            self.assertNotIn("--publish-all", argv)
            self.assertEqual(argv[argv.index("--network") + 1], NET)
            self.assertEqual(argv[-1], IMAGE)
            self.assertIn("ASPNETCORE_URLS=https://0.0.0.0:8443", argv)
            self.state.update(Running=False, Status="created")
            return WEB.encode()
        if argv == ["start", WEB]:
            self.state.update(Running=True, Status="running")
        elif argv not in (["volume", "rm", self.site.keys], ["volume", "rm", self.site.secrets["host-secrets"]],
                           ["port", WEB], ["stop", "-t", "10", WEB], ["rm", WEB],
                           ["stop", "-t", "10", DB], ["rm", DB], ["network", "rm", BRIDGE]):
            self.fail("unexpected Docker action")
        return b""

    def process(self, argv, **opts):
        self.assertEqual(opts["env"], {"LC_ALL": "C"})
        self.assertEqual(opts["stdin"], subprocess.DEVNULL)
        if argv[0] == "/usr/bin/openssl":
            self.assertEqual(argv[1:], ["verify", "-CAfile", str(self.site.web_ca), "-no-CApath", "-no-CAstore",
                                        "-verify_hostname", "postgres", str(self.site.web_cert)])
            self.assertEqual(opts["stdout"], subprocess.DEVNULL)
            self.assertEqual(opts["stderr"], subprocess.PIPE)
            return subprocess.CompletedProcess(argv, self.wrong_name[0], b"", self.wrong_name[1])
        self.assertEqual(opts["stdout"], subprocess.PIPE)
        self.assertEqual(opts["stderr"], subprocess.DEVNULL)
        if argv == ["/usr/sbin/ip", "-j", "-4", "route", "get", ADDRESS]:
            self.events.append("route")
            return subprocess.CompletedProcess(argv, 0, json.dumps([self.route]).encode())
        self.assertEqual(argv[0], "/usr/bin/curl")
        self.events.append("curl")
        self.requests.append(argv)
        status, data = self.replies.pop(0)
        self.after_request()
        return subprocess.CompletedProcess(argv, status, data)

    def client(self):
        return https.PrivateHttps(self.site, NAME, 31)

    def start(self):
        self.site.web = None
        del self.site.containers[NAME]
        volumes = ((self.site.secrets["host-secrets"], "/run/craftos/host", False),
                   (self.site.keys, "/run/craftos/host/identity-keys", True))
        self.volumes = {name: dict(Name=name, Labels=LABEL.copy(), CreatedAt="now", Mountpoint="owned-" + name)
                        for name, _, _ in volumes}
        self.site.volumes = {key: self.site.volume_identity(value) for key, value in self.volumes.items()}
        self.host["Mounts"] = [dict(Type="volume", Target=path, VolumeOptions={"NoCopy": True})
                               for _, path, _ in volumes]
        self.container["Mounts"] = [dict(Type="volume", Destination=path, Name=name, RW=rw)
                                    for name, path, rw in volumes]
        self.site.one_shot = Mock(return_value=b"Iface Destination\neth0 000015AC\n")
        self.site.sql = Mock(side_effect=["t", "0\n0"])
        with qa.DIAG.phase("HOST_FIRST"):
            self.site.start_host("host-first")

    def test_startup_every_attempt_and_info_are_independently_checked(self):
        self.replies = [(7, b""), (22, b"\n503" + PEER), (0, READY), (0, INFO)]
        self.start()
        self.assertEqual(self.sleep.call_count, 2)
        self.assertEqual(self.site.sql.call_count, 2)
        self.assertIn("pg_stat_ssl", self.site.sql.call_args_list[0].args[0])
        self.assertIn("identity.account", self.site.sql.call_args_list[1].args[0])
        self.assertEqual(len(self.requests), 4)
        for i, argv in enumerate(self.requests):
            self.assertEqual(argv, [
                "/usr/bin/curl", "-q", "--ipv4", "--interface", "if!" + DEVICE,
                "--proto", "=https", "--proxy", "", "--noproxy", "*", "--no-location", "--max-redirs", "0",
                "--cacert", str(self.site.web_ca), "--capath", str(self.site.empty_ca_path),
                "--pinnedpubkey", PIN, "--resolve", "craftos.test:8443:172.21.0.3",
                "--silent", "--fail", "--max-time", "3", "--max-filesize", "4096",
                "--write-out", "\n%{response_code} %{remote_ip} %{remote_port} %{num_redirects} %{ssl_verify_result}",
                "--url", "https://craftos.test:8443" + ("/api/v1/system/info" if i == 3 else "/health/ready"),
            ])
        check = ["identity", "network", "container"]
        expected = (check + ["route", "curl"] + check) * 4
        self.assertEqual(self.events[-len(expected):], expected)
        self.assertIsNone(qa.DIAG.primary)

    def test_even_a_loopback_publication_is_refused_in_the_private_path(self):
        def published(argv, stage, **opts):
            if argv == ["port", WEB]:
                return b"8443/tcp -> 127.0.0.1:33333\n"
            return self.command(argv, stage, **opts)
        self.docker.call.side_effect = published
        with self.assertRaises(qa.QaError):
            self.start()
        self.assertEqual(qa.DIAG.primary, "HOST_FIRST_PRIVATE_TARGET")
        self.assertEqual(self.requests, [])

    def test_info_requires_the_exact_public_payload_before_any_database_confirmation(self):
        self.replies = [(0, READY), (0, INFO.replace(b"CraftOS", b"other"))]
        with self.assertRaises(qa.QaError):
            self.start()
        self.assertEqual(qa.DIAG.primary, "HOST_FIRST_PRIVATE_INFO")
        self.site.sql.assert_not_called()

    def test_each_host_stage_reports_fixed_evidence_without_exception_text(self):
        for stage in ("HOST_FIRST", "HOST_RESTART", "TARGET_HOST"):
            for step in ("TARGET", "READY", "INFO", "RUNTIME"):
                nested = stage + "_PRIVATE_" + step
                observation = diagnostics.Diagnostic()
                with self.assertRaises(qa.QaError), observation.phase(stage), observation.phase(nested):
                    raise qa.QaError("fixture detail")
                passed, valid, safe = diagnostics.evaluate(observation.lines(), 1)
                self.assertFalse(passed)
                self.assertTrue(valid)
                self.assertEqual(safe, ["Docker diagnostic primary: " + nested,
                                        "Docker diagnostic cleanup: NOT_STARTED"])

    def test_wrong_container_network_membership_or_binding_prevents_any_request(self):
        client = self.client()
        edits = (
            (self.container, "Id", "0" * 64), (self.container, "Image", "7" * 64),
            (self.container, "Name", "/other"), (self.container, "RestartCount", 1),
            (self.state, "Running", False), (self.state, "Pid", 32), (self.state, "StartedAt", "second"),
            (self.config, "Labels", {}), (self.config, "User", "0"),
            (self.config, "Env", ["ASPNETCORE_URLS=https://0.0.0.0:8444"]),
            (self.host, "NetworkMode", "other"), (self.host, "PublishAllPorts", True),
            (self.host, "PortBindings", {"8443/tcp": [{}]}), (self.settings, "Ports", {"8443/tcp": [{}]}),
            (self.settings, "Networks", {NET: self.endpoint, "other": {}}),
            (self.network, "Internal", False), (self.network, "Driver", "other"),
            (self.network, "Id", "8" * 64), (self.network, "Name", "other"),
            (self.network, "Labels", {"org.craftos.db-lifecycle-qa": "b" * 32}),
            (self.network, "Containers", {DB: {}}), (self.network, "Containers", {**self.network["Containers"], "other": {}}),
            (self.network, "IPAM", {"Config": [{"Subnet": "172.21.0.0/17", "Gateway": "172.21.0.1"}]}),
            (self.network, "IPAM", {"Config": self.network["IPAM"]["Config"] * 2}),
            (self.endpoint, "NetworkID", "9" * 64), (self.endpoint, "IPPrefixLen", 24),
            (self.endpoint, "IPAddress", "172.21.0.5"), (self.member, "IPv4Address", "172.21.0.7/16"),
            (self.database, "IPv4Address", ADDRESS + "/16"), (self.database, "Name", NAME),
            (self.member, "EndpointID", "f" * 64), (self.member, "Name", "other"),
        )
        for obj, key, value in edits:
            with self.subTest(key=key), patch.dict(obj, {key: value}), self.assertRaises(qa.QaError):
                client.get(https.READY)
        self.assertNotIn("route", self.events)
        self.assertEqual(self.requests, [])

    def change_address(self, ip):
        self.member["IPv4Address"] = ip + "/16"
        self.endpoint["IPAddress"] = ip

    def test_initial_views_agreeing_on_wrong_address_are_rejected(self):
        for address in ("172.22.0.3", "172.21.0.0", "172.21.255.255", "172.21.0.1", "127.0.0.1"):
            self.change_address(address)
            with self.subTest(address=address), self.assertRaises(qa.QaError):
                self.client()
        for prefix in ("192.0.2", "169.254.0", "127.0.0"):
            self.change_address(prefix + ".3")
            self.endpoint["IPPrefixLen"] = 24
            self.member["IPv4Address"] = prefix + ".3/24"
            for item in (self.network, self.site.created_bridge):
                item["IPAM"]["Config"] = [dict(Subnet=prefix + ".0/24", Gateway=prefix + ".1")]
            with self.assertRaises(qa.QaError):
                self.client()
        self.assertEqual(self.requests, [])

    def test_new_ip_between_readiness_attempts_is_never_contacted(self):
        self.replies = [(7, b"")]
        self.sleep.side_effect = lambda _seconds: self.change_address("172.21.0.4")
        with self.assertRaises(qa.QaError):
            self.start()
        self.assertEqual(len(self.requests), 1)
        self.assertEqual(qa.DIAG.primary, "HOST_FIRST_PRIVATE_READY")

    def test_replacement_between_ready_and_info_is_not_accepted(self):
        client = self.client()
        self.replies = [(0, READY)]
        self.assertEqual(client.get(https.READY), b"Healthy")
        self.member["EndpointID"] = self.endpoint["EndpointID"] = "f" * 64
        with self.assertRaises(qa.QaError):
            client.get(https.INFO)
        self.assertEqual(len(self.requests), 1)

    def test_process_change_during_request_discards_success(self):
        client = self.client()
        self.after_request = lambda: self.state.update(Pid=32)
        self.replies = [(0, READY)]
        with self.assertRaises(qa.QaError):
            client.get(https.READY)
        self.assertEqual(len(self.requests), 1)

    def test_route_must_be_direct_on_the_pinned_bridge(self):
        client = self.client()
        for change in ({"gateway": "172.21.0.1"}, {"dev": "other"}, {"prefsrc": "172.21.0.2"},
                       {"dst": "172.21.0.2"}, {"type": "local"}):
            with patch.dict(self.route, change), self.assertRaises(qa.QaError):
                client.get(https.READY)
        self.assertEqual(self.requests, [])

    def test_unapproved_paths_are_rejected_before_lookup(self):
        client = self.client()
        self.events.clear()
        for path in ("", "/", "/health/ready?next=1", "https://other.invalid", "/api/v1/users"):
            with self.assertRaises(qa.QaError):
                client.get(path)
        self.assertEqual(self.events, [])

    def test_replaced_leaf_ca_or_extra_trust_is_rejected_before_contact(self):
        client = self.client()
        for path in (self.site.web_cert, self.site.web_ca):
            original = path.read_bytes()
            path.write_bytes(b"other")
            with self.assertRaises(qa.QaError):
                client.get(https.READY)
            path.write_bytes(original)
        (self.site.empty_ca_path / "other").write_bytes(b"unexpected")
        with self.assertRaises(qa.QaError):
            client.get(https.READY)
        self.assertEqual(self.requests, [])

    def test_offline_other_name_check_requires_specific_rejection_before_any_contact(self):
        for self.wrong_name in ((0, b""), (2, b"other error")):
            with self.assertRaises(qa.QaError):
                self.client()
        self.assertEqual(self.requests, [])

    def test_unverified_peer_redirect_or_wrong_service_never_passes(self):
        client = self.client()
        for response in ((60, READY), (90, READY), (0, READY[:-1] + b"1"),
                         (0, READY.replace(b"200", b"302")), (0, READY.replace(b"8443", b"8080")),
                         (0, READY.replace(b"8443 0", b"8443 1")), (0, READY.replace(b"0.3", b"0.2"))):
            self.replies = [response]
            with self.assertRaises(qa.QaError):
                client.get(https.READY)

    def test_failed_certificate_is_terminal_private_and_still_cleans_exact_resources(self):
        self.replies = [(60, b"private fixture")]
        with redirect_stdout(io.StringIO()) as out, redirect_stderr(io.StringIO()) as err:
            with self.assertRaises(qa.QaError):
                self.start()
            self.sleep.assert_not_called()
            self.assertEqual(len(self.requests), 1)
            self.docker.call.reset_mock()
            with qa.DIAG.cleanup("SOURCE_RESOURCES"):
                self.site.cleanup()
        self.assertEqual(out.getvalue() + err.getvalue(), "")
        self.assertEqual([call.args[0] for call in self.docker.call.call_args_list], [
            ["stop", "-t", "10", WEB], ["rm", WEB], ["stop", "-t", "10", DB], ["rm", DB],
            ["volume", "rm", self.site.keys], ["volume", "rm", self.site.secrets["host-secrets"]],
            ["network", "rm", BRIDGE]])
        passed, valid, safe = diagnostics.evaluate(qa.DIAG.lines(), 1)
        self.assertFalse(passed)
        self.assertTrue(valid)
        self.assertEqual(safe, ["Docker diagnostic primary: HOST_FIRST_PRIVATE_READY",
                                "Docker diagnostic cleanup: COMPLETE"])

    def test_cleanup_refuses_replaced_volume_even_with_same_label(self):
        self.replies = [(60, b"")]
        with self.assertRaises(qa.QaError):
            self.start()
        self.volumes[self.site.keys]["CreatedAt"] = "different"
        self.docker.call.reset_mock()
        with self.assertRaises(qa.QaError):
            self.site.cleanup()
        self.assertNotIn(["volume", "rm", self.site.keys], [call.args[0] for call in self.docker.call.call_args_list])

    def test_cleanup_never_stops_unowned_container_or_removes_unowned_network(self):
        self.config["Labels"] = self.network["Labels"] = self.pg["Config"]["Labels"] = {}
        with self.assertRaises(qa.QaError):
            self.site.cleanup()
        self.docker.call.assert_not_called()


if __name__ == "__main__":
    unittest.main()

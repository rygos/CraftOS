"""QA-only HTTPS from the hosted runner to its own internal Docker bridge.

Run 51877831242 (4f0506e6) showed no loopback mapping on Docker 28.0.4.
This path measures private readiness only. It cannot establish host ingress.
"""
import base64
import hashlib
from ipaddress import IPv4Address, IPv4Network
import json
import re
import subprocess

from cryptography import x509
from cryptography.hazmat.primitives.serialization import Encoding, PublicFormat

import installer_db_lifecycle_qa as q

require = q.require
READY = "/health/ready"
INFO = "/api/v1/system/info"
PRIVATE = tuple(IPv4Network(value) for value in ("10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16"))


def leaf_pin(certificate):
    # Additional pin of the public leaf from this site's existing synthetic TLS
    # setup. The separate CA, SAN and normal TLS verification remain mandatory.
    public = x509.load_pem_x509_certificate(certificate).public_key()
    der = public.public_bytes(Encoding.DER, PublicFormat.SubjectPublicKeyInfo)
    return "sha256//" + base64.b64encode(hashlib.sha256(der).digest()).decode("ascii")


def tls_material(site):
    q.private_directory(site.root)
    require(site.web_ca == site.root / "https-ca.crt" and site.web_cert == site.root / "https.crt"
            and site.empty_ca_path == site.root / "empty-ca-path", "fixed site TLS files")
    q.private_directory(site.empty_ca_path)
    require(not any(site.empty_ca_path.iterdir()), "no additional trust entries")
    for path in (site.web_ca, site.web_cert):
        q.private_file(path, 16384, exact_mode=True)
    ca, cert = site.web_ca.read_bytes(), site.web_cert.read_bytes()
    require((hashlib.sha256(ca).digest(), hashlib.sha256(cert).digest()) == site.https_digests,
            "same original synthetic CA and leaf")
    return cert


def check_other_name_rejected(site):
    # The same leaf has already passed q.tls() for craftos.test. Offline only.
    result = subprocess.run(["/usr/bin/openssl", "verify", "-CAfile", str(site.web_ca),
                             "-no-CApath", "-no-CAstore", "-verify_hostname", "postgres", str(site.web_cert)],
                            stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE,
                            env={"LC_ALL": "C"}, timeout=5)
    require(result.returncode == 2 and b"error 62 at 0 depth lookup: hostname mismatch" in result.stderr,
            "offline wrong hostname must be rejected")


def bridge(site, network):
    require(network["Id"] == site.network and re.fullmatch("[0-9a-f]{64}", site.network)
            and network["Name"] == site.net and site.resource_label(network)
            and network["Scope"] == "local" and network["Driver"] == "bridge"
            and network["Internal"] is True and network["EnableIPv6"] is False,
            "exact owned internal IPv4 bridge")
    pools = network["IPAM"]["Config"]
    require(isinstance(pools, list) and len(pools) == 1, "single IPv4 subnet")
    pool = pools[0]
    subnet = IPv4Network(pool["Subnet"])
    require(str(subnet) == pool["Subnet"] and any(subnet.subnet_of(block) for block in PRIVATE),
            "canonical private IPv4 subnet")
    gateway = IPv4Address(pool["Gateway"])
    require(gateway in subnet and gateway not in (subnet.network_address, subnet.broadcast_address),
            "bridge gateway within subnet")
    device = "br-" + site.network[:12]
    require((network.get("Options") or {}).get("com.docker.network.bridge.name", device) == device,
            "only the default run-owned bridge device")
    return subnet, gateway, device


def route(address, device, gateway):
    # Read the kernel's actual choice. Never add a route or accept a fallback.
    result = subprocess.run(["/usr/sbin/ip", "-j", "-4", "route", "get", address],
                            stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                            env={"LC_ALL": "C"}, timeout=3)
    require(result.returncode == 0 and 0 < len(result.stdout) <= 4096, "local route observation")
    routes = json.loads(result.stdout)
    require(isinstance(routes, list) and len(routes) == 1 and routes[0]["dst"] == address
            and routes[0]["dev"] == device and routes[0]["prefsrc"] == str(gateway)
            and not routes[0].get("gateway") and not routes[0].get("via")
            and routes[0].get("type", "unicast") == "unicast", "direct route on this bridge only")


class PrivateHttps:
    def __init__(self, site, name, pid):
        self.site, self.name, self.pid = site, name, pid
        self.web, self.db, self.network = site.web, site.db, site.network
        self.token, self.net, self.backend = site.token, site.net, site.backend
        require(self.web != self.db and all(re.fullmatch("[0-9a-f]{64}", value)
                for value in (self.web, self.db, self.backend)) and type(pid) is int and pid > 0,
                "full owned service identities")
        self.bridge = bridge(site, site.created_bridge)
        self.endpoint = self.snapshot()
        self.pin = leaf_pin(tls_material(site))
        check_other_name_rejected(site)

    def snapshot(self):
        site = self.site
        site.docker.identity()
        require((site.token, site.network, site.net, site.backend, site.web, site.db)
                == (self.token, self.network, self.net, self.backend, self.web, self.db)
                and site.containers.get(self.name) == self.web and set(site.containers.values()) == {self.web, self.db},
                "unchanged site and service handles")
        network = site.docker.inspect("network", self.network)
        require(bridge(site, network) == self.bridge and set(network["Containers"]) == {self.web, self.db},
                "same original bridge, subnet and two owned services")
        actual = site.docker.inspect("container", self.web)
        config, state = actual["Config"], actual["State"]
        host, net = actual["HostConfig"], actual["NetworkSettings"]
        require(actual["Id"] == self.web and actual["Name"] == "/" + self.name
                and q.image_id(actual["Image"]) == self.backend and site.resource_label(config)
                and config["User"] == "1654:1654" and state["Running"] is True
                and state["Status"] == "running" and state["Pid"] == self.pid and actual["RestartCount"] == 0
                and [x for x in config["Env"] if x.startswith("ASPNETCORE_URLS=")]
                == ["ASPNETCORE_URLS=https://0.0.0.0:8443"], "same running CraftOS HTTPS process")
        ports = net["Ports"]
        require(host["NetworkMode"] == self.net and set(net["Networks"]) == {self.net}
                and host["PublishAllPorts"] is False and not host.get("PortBindings")
                and (ports is None or isinstance(ports, dict) and all(v in (None, []) for v in ports.values())),
                "single network without published ports")
        endpoint = net["Networks"][self.net]
        member = network["Containers"][self.web]
        database = network["Containers"][self.db]
        require(site.containers.get(database["Name"]) == self.db and database["IPv4Address"] != member["IPv4Address"],
                "distinct database and web endpoints")
        subnet, gateway, _ = self.bridge
        address = IPv4Address(endpoint["IPAddress"])
        require(endpoint["NetworkID"] == self.network and member["Name"] == self.name
                and re.fullmatch("[0-9a-f]{64}", endpoint["EndpointID"])
                and member["EndpointID"] == endpoint["EndpointID"]
                and str(address) == endpoint["IPAddress"] and address in subnet
                and address not in (gateway, subnet.network_address, subnet.broadcast_address)
                and endpoint["IPPrefixLen"] == subnet.prefixlen
                and member["IPv4Address"] == f"{address}/{subnet.prefixlen}",
                "same host endpoint in both Docker views")
        return str(address), endpoint["EndpointID"], state["StartedAt"]

    def verify(self):
        require(self.snapshot() == self.endpoint, "no stale or replaced endpoint")
        tls_material(self.site)

    def get(self, path):
        require(path in (READY, INFO), "fixed public QA paths only")
        address = self.endpoint[0]
        _, gateway, device = self.bridge
        self.verify()
        route(address, device, gateway)
        # One process, one URL, one non-expiring, exact IPv4 resolution. Disable
        # inherited proxy/config settings, redirects and curl-internal retries.
        args = ["/usr/bin/curl", "-q", "--ipv4", "--interface", "if!" + device,
                "--proto", "=https", "--proxy", "", "--noproxy", "*", "--no-location", "--max-redirs", "0",
                "--cacert", str(self.site.web_ca), "--capath", str(self.site.empty_ca_path),
                "--pinnedpubkey", self.pin, "--resolve", "craftos.test:8443:" + address,
                "--silent", "--fail", "--max-time", "3", "--max-filesize", "4096",
                "--write-out", "\n%{response_code} %{remote_ip} %{remote_port} %{num_redirects} %{ssl_verify_result}",
                "--url", "https://craftos.test:8443" + path]
        result = subprocess.run(args, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                                env={"LC_ALL": "C"}, timeout=5)
        self.verify()
        # Only transient startup failures may lead to a fresh, independently
        # checked readiness request. Never retry a certificate/identity failure.
        if path == READY and result.returncode in (7, 28):
            return None
        body, separator, metadata = result.stdout.rpartition(b"\n")
        require(separator and len(body) <= 4096, "bounded HTTPS response")
        peer = f" {address} 8443 0 0".encode("ascii")
        if path == READY and result.returncode == 22 and metadata == b"503" + peer:
            return None
        require(result.returncode == 0 and metadata == b"200" + peer, "verified HTTPS peer, TLS and status")
        return body

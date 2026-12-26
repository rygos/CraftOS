#!/usr/bin/env python3
"""Observe an internal Docker bridge without a listener, application or database."""
import os
from pathlib import Path
import re
import signal
import sys
import uuid

sys.path.insert(0, str(Path(__file__).resolve().parent))
import installer_docker_db_lifecycle_qa as qa

require = qa.require
PG = qa.q.PG_IMAGE
PORT = "8443/tcp"
MARKERS = (
    "local_daemon", "version_28_0_4", "pinned_image", "owned_internal_bridge",
    "loopback_requested", "running_single_network", "no_default_ipv4",
    "stable_identity", "inspect_empty", "inspect_loopback", "cli_empty",
    "cli_loopback", "observations_agree", "resources_clean", "workspace_clean",
    "diagnostic_complete",
)


def pinned_image(docker):
    actual = docker.inspect("image", PG)
    forms = (PG, PG.removeprefix("docker.io/"), PG.removeprefix("docker.io/library/"))
    digests = actual["RepoDigests"]
    require(isinstance(digests, list) and all(isinstance(item, str) for item in digests)
            and any(form in digests for form in forms), "exact official digest")
    config = qa.image_id(actual["Id"])
    for image in (actual, docker.inspect("image", config)):
        require(qa.image_id(image["Id"]) == config and image["Architecture"] == "amd64"
                and image["Os"] == "linux", "pinned linux amd64 config")
    return config


def inspect_port(ports):
    # EXPOSE 5432 in the inert base image is not an operational binding.
    if ports is None:
        return None
    require(isinstance(ports, dict) and set(ports) <= {"5432/tcp", PORT}
            and ports.get("5432/tcp") in (None, []), "no other publication")
    values = ports.get(PORT)
    if values in (None, []):
        return None
    require(isinstance(values, list) and len(values) == 1 and isinstance(values[0], dict)
            and set(values[0]) == {"HostIp", "HostPort"} and values[0]["HostIp"] == "127.0.0.1",
            "one loopback mapping")
    number = values[0]["HostPort"]
    require(isinstance(number, str) and re.fullmatch(r"[1-9][0-9]{3,4}", number)
            and 1024 <= int(number) <= 65535, "ephemeral host port")
    return number


def cli_port(raw):
    if raw == b"":
        return None
    match = re.fullmatch(rb"8443/tcp -> 127\.0\.0\.1:([1-9][0-9]{3,4})\n", raw)
    require(match and 1024 <= int(match[1]) <= 65535, "one operational CLI mapping")
    return match[1].decode("ascii")


def check_routes(raw):
    require(0 < len(raw) <= 65536, "bounded route output")
    rows = [line.split() for line in raw.decode("ascii").splitlines()]
    require(len(rows) > 1 and rows[0] == "Iface Destination Gateway Flags RefCnt Use Metric Mask MTU Window IRTT".split(),
            "complete route table")
    for row in rows[1:]:
        require(len(row) == 11 and all(re.fullmatch("[0-9a-fA-F]{8}", row[i]) for i in (1, 2, 7))
                and row[1] != "00000000" and row[7] != "00000000", "no default IPv4 route")


class SleepSite(qa.DockerSite):
    """Reuse owned-resource guards only. Never call the DB/TLS constructor."""
    def __init__(self, docker, config):
        self.docker, self.pg = docker, config
        self.uid = self.gid = 1654
        self.token = uuid.uuid4().hex
        self.prefix = "craftos-publish-qa-" + self.token
        self.label = "org.craftos.db-lifecycle-qa=" + self.token
        self.net, self.name = self.prefix + "-internal", self.prefix + "-sleep"
        self.network = None
        self.volumes, self.containers = {}, {}

    def bridge(self, members):
        network = self.docker.inspect("network", self.network)
        require(network["Id"] == self.network and network["Name"] == self.net and self.resource_label(network)
                and network["Internal"] is True and network["Driver"] == "bridge"
                and network["EnableIPv6"] is False and network["Scope"] == "local"
                and isinstance(network["Containers"], dict) and set(network["Containers"]) == members,
                "only the owned internal bridge")

    def checked(self, instance):
        self.docker.identity()
        actual = self.docker.inspect("container", instance)
        host = actual["HostConfig"]
        require(actual["Id"] == instance and actual["Name"] == "/" + self.name
                and self.resource_label(actual["Config"]) and qa.image_id(actual["Image"]) == self.pg
                and actual["Config"]["User"] == "1654:1654" and actual["Path"] == "sleep"
                and actual["Args"] == ["180"] and host["NetworkMode"] == self.net
                and not actual["Config"].get("Healthcheck") and host["PublishAllPorts"] is False
                and not host.get("Binds") and not host.get("VolumesFrom"), "only an inert sleeper")
        return actual

    def running(self, instance):
        self.bridge({instance})
        actual = self.checked(instance)
        state, net = actual["State"], actual["NetworkSettings"]
        require(state["Status"] == "running" and state["Running"] is True and type(state["Pid"]) is int
                and state["Pid"] > 0
                and set(net["Networks"]) == {self.net} and net["Networks"][self.net]["NetworkID"] == self.network,
                "exact running sleeper")
        return state["Pid"], net["Ports"]

    def observe(self, flags):
        self.docker.absent("network", self.net)
        network = self.e(["network", "create", "--driver", "bridge", "--internal", "--label", self.label, self.net],
                         "create owned bridge").decode().strip()
        require(re.fullmatch("[a-f0-9]{64}", network), "exact network id")
        self.network = network
        self.bridge(set())
        flags.add("owned_internal_bridge")
        options = self.options(self.name, self.uid, self.gid, self.net)
        # Mask PG's declared data volume with the existing ephemeral tmpfs.
        options += ["--read-only", *self.tmp_pg(), "--publish", "127.0.0.1::8443", "--entrypoint", "sleep"]
        instance = self.create("sleep", options, self.pg, ["180"])
        self.checked(instance)
        flags.add("loopback_requested")  # create() inspected HostConfig and all isolation settings.
        self.e(["start", instance], "start only sleep")
        pid, first = self.running(instance)
        flags.add("running_single_network")
        check_routes(self.e(["exec", "--user", "1654:1654", instance, "cat", "/proc/net/route"],
                            "inspect owned namespace routes", timeout=10))
        flags.add("no_default_ipv4")
        # docker port renders another ContainerInspect. Neither view tests connectivity.
        raw = self.e(["port", instance], "read operational port list", timeout=10)
        last_pid, last = self.running(instance)
        require(last_pid == pid and first == last, "stable process and observations")
        flags.add("stable_identity")
        inspected = inspect_port(last)
        flags.add("inspect_empty" if inspected is None else "inspect_loopback")
        listed = cli_port(raw)
        flags.add("cli_empty" if listed is None else "cli_loopback")
        require(inspected == listed, "observations disagree")
        flags.add("observations_agree")


def observe(docker, flags):
    docker.identity()
    flags.add("local_daemon")
    require(docker.version == "28.0.4", "exact Docker daemon version for this observation")
    flags.add("version_28_0_4")
    site = config = None
    pulled = False
    try:
        try:
            docker.inspect("image", PG)
        except qa.QaError:
            docker.absent("image", PG)
            pulled = True
            docker.call(["pull", PG], "pinned public reference only", timeout=240)
        config = pinned_image(docker)
        flags.add("pinned_image")
        site = SleepSite(docker, config)
        site.observe(flags)
    finally:
        if site is not None:
            site.cleanup()
            docker.absent("container", site.name)
            docker.absent("network", site.net)
        if pulled:
            docker.identity()
            require(config is not None and pinned_image(docker) == config, "own new reference only")
            docker.call(["image", "rm", "--no-prune", PG], "remove exact new reference")
            docker.absent("image", PG)
        flags.add("resources_clean")


def run(flags):
    env = os.environ
    require(len(sys.argv) == 1 and env["GITHUB_REPOSITORY"] == "rygos/CraftOS" and env["GITHUB_EVENT_NAME"] == "push"
            and env["GITHUB_REF"] == "refs/heads/test/installer-docker-internal-publish-411"
            and env["GITHUB_RUN_ATTEMPT"] == "1" and env["RUNNER_ENVIRONMENT"] == "github-hosted"
            and os.geteuid() != 0 and os.umask(0o077) == 0o077, "dedicated hosted probe only")
    parent = Path(env["RUNNER_TEMP"])
    require(parent.is_absolute() and parent.is_dir() and parent.resolve() == parent, "local temporary parent")
    root = parent / "craftos-docker-internal-publish-411"
    directories = (root, root / "engine", root / "engine/docker")
    created = []
    try:
        for directory in directories:
            directory.mkdir(mode=0o700)
            qa.q.private_directory(directory)
            created.append((directory, directory.stat()))
        observe(qa.Docker(root), flags)
    finally:
        for directory, original in reversed(created):
            qa.q.private_directory(directory)
            require(os.path.samestat(original, directory.stat()), "unchanged own directory")
            directory.rmdir()  # No recursive deletion or purge.
        if len(created) == len(directories):
            flags.add("workspace_clean")
    flags.add("diagnostic_complete")


def interrupted(_signum, _frame):
    raise qa.QaError("interrupted observation")


def main():
    flags = set()
    try:
        run(flags)
    except Exception:
        pass
    for marker in MARKERS:
        print("Docker observation " + marker + "=" + str(int(marker in flags)))
    return 0 if "diagnostic_complete" in flags else 1


if __name__ == "__main__":
    signal.signal(signal.SIGTERM, interrupted)
    signal.signal(signal.SIGINT, interrupted)
    sys.exit(main())

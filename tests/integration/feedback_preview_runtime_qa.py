#!/usr/bin/env python3
"""Isolated QA: real engine delegation, mandatory same-ID scan before runtime."""
import hashlib
import json
import os
from pathlib import Path
import re
import signal
import shutil
import stat
import subprocess
import sys
import tarfile
import tempfile
import tomllib

BASES = (
    "mcr.microsoft.com/dotnet/sdk@sha256:75e4e163eab3277548a21815b44d3ac4aef3ecfd86150ab7543ba9074555dc2e",
    "mcr.microsoft.com/dotnet/aspnet@sha256:48d998547a4ababd526e52f9d11420393ca8671648025978813ec7f46feae8b4",
)
REPO = Path(__file__).resolve().parents[2]
FIXTURE = Path("tools/probes/feedback-import/Fixtures/clean.csv")
EXPECTED = [
    "CraftOS-Lab-Phase: engine",
    "CraftOS: synthetische Feedback-Vorschau wird gebaut …",
    "Synthetische Feedback-Vorschau (kein Import)",
    "Ausgangsdatei: 2 neue Vorschau-Fakten.",
    "Folgedatei: 1 neu, 1 dateiinterne und 2 bekannte Wiederholungen.",
    "Nur Wiederholungen: 0 neue, 2 bekannte Wiederholungen.",
    "Konfliktdatei: 2 Konfliktzeilen, 0 Vorschau-Fakten.",
    "Ungültige Datei: 1 ungültige Zeile, 0 Vorschau-Fakten.",
    "Keine Daten gespeichert oder übertragen.",
]
ID = re.compile(r"(?:sha256:)?([a-f0-9]{64})\Z")
NAME = re.compile(r"craftos-lab-[a-z0-9]{10}-feedback\Z")

class Rejected(Exception):
    pass

def need(ok):
    if not ok:
        raise Rejected()

def identity(text):
    match = ID.fullmatch(text.strip())
    need(match is not None)
    return match.group(1)

def private_dir(path):
    s = path.lstat()
    need(stat.S_ISDIR(s.st_mode) and s.st_uid == os.getuid() and stat.S_IMODE(s.st_mode) == 0o700)

def read_small(path, limit=65536):
    fd = os.open(path, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK)
    with os.fdopen(fd, "rb") as f:
        before = os.fstat(f.fileno())
        need(stat.S_ISREG(before.st_mode) and before.st_uid == os.getuid() and before.st_nlink == 1 and before.st_size <= limit)
        data = f.read(limit + 1)
        after = os.fstat(f.fileno())
        need(len(data) == before.st_size and (before.st_dev, before.st_ino, before.st_size, before.st_mtime_ns, before.st_ctime_ns) == (after.st_dev, after.st_ino, after.st_size, after.st_mtime_ns, after.st_ctime_ns))
        return data

def write_once(path, data):
    with open(path, "xb") as f:
        f.write(data.encode("ascii"))

def run(args, *, env=None, capture=False, timeout=600):
    result = subprocess.run(args, env=env, stdin=subprocess.DEVNULL,
                            stdout=subprocess.PIPE if capture else subprocess.DEVNULL,
                            stderr=subprocess.DEVNULL, timeout=timeout, check=False)
    need(result.returncode == 0)
    if capture:
        need(len(result.stdout) <= 1024 * 1024)
        return result.stdout.decode("utf-8", "strict").strip()

def id_seen(prefix, image):
    return identity(run(prefix + ["image", "inspect", "--format", "{{.Id}}", image], capture=True))

def archive_identity(engine, archive, image):
    # Bind the actual saved config bytes to the immutable engine ID.
    if engine == "podman":
        index = json.loads(read_small(archive / "index.json"))
        need(len(index["manifests"]) == 1)
        descriptor = index["manifests"][0]
        manifest_id = identity(descriptor["digest"])
        manifest_data = read_small(archive / "blobs" / "sha256" / manifest_id, 1024 * 1024)
        need(hashlib.sha256(manifest_data).hexdigest() == manifest_id)
        manifest = json.loads(manifest_data)
        need(identity(manifest["config"]["digest"]) == image)
        config = read_small(archive / "blobs" / "sha256" / image, 1024 * 1024)
        need(hashlib.sha256(config).hexdigest() == image)
    else:
        with tarfile.open(archive, "r:") as tar:
            members = tar.getmembers()
            need(len(members) <= 10000 and len({m.name for m in members}) == len(members))
            def contents(name):
                member = tar.getmember(name)
                need(member.isfile() and member.size <= 1024 * 1024)
                with tar.extractfile(member) as f:
                    data = f.read(1024 * 1024 + 1)
                need(len(data) == member.size)
                return data
            manifest = json.loads(contents("manifest.json"))
            need(isinstance(manifest, list) and len(manifest) == 1)
            config = manifest[0]["Config"]
            need(config in (image + ".json", "blobs/sha256/" + image))
            need(hashlib.sha256(contents(config)).hexdigest() == image)

def scan(root, prefix, engine, image):
    archive = root / ("image-oci" if engine == "podman" else "image.tar")
    need(not archive.exists())
    if engine == "podman":
        run(prefix + ["save", "--format", "oci-dir", "--output", str(archive), image])
    else:
        run(prefix + ["image", "save", "--output", str(archive), image])
    archive_identity(engine, archive, image)
    # Official pinned Trivy and existing repository's strict severity/inventory checker.
    # No raw scanner reports are printed or uploaded.
    trivy = root.parent / "bin" / "trivy"
    scanner_home = root.parent / "scanner-home"
    env = {"HOME": str(scanner_home), "PATH": "/usr/bin:/bin", "LC_ALL": "C.UTF-8"}
    scan = [str(trivy), "--config", "", "--cache-dir", str(root.parent / "trivy-cache"), "--timeout", "5m"]
    opts = ["--disable-telemetry", "--skip-version-check", "--ignorefile", "", "--no-progress"]
    report = root / "preview.scan.json"
    run(scan + ["image", "--input", str(archive), "--exit-on-eol", "1"] + opts
        + ["--scanners", "vuln,license", "--license-full", "--format", "json", "--output", str(report)], env=env)
    run(scan + ["convert", "--format", "cyclonedx", "--output", str(root / "preview.cdx.json"), str(report)], env=env)
    need((root / "preview.cdx.json").is_file() and (root / "preview.cdx.json").stat().st_size > 0)
    run(scan + ["image", "--input", str(archive)] + opts
        + ["--secret-config", "", "--image-config-scanners", "secret", "--scanners", "secret", "--format", "json", "--exit-code", "1"], env=env)
    need(len(read_small(report, 32 * 1024 * 1024)) > 0)
    run(["/usr/bin/python3", str(REPO / "tools/ci_scan_gate.py"), str(report), "ubuntu", "dotnet-core"], env=env)
    need(id_seen(prefix, image) == image)
    write_once(root / "scanned", image)
    if archive.is_dir():
        shutil.rmtree(archive)
    else:
        archive.unlink()

OBSERVER = r"""
set -eu
case "$1" in podman|docker) ;; *) exit 1 ;; esac
awk '
$1=="Uid:" || $1=="Gid:" {if(NF!=5||$2!=1654||$3!=1654||$4!=1654||$5!=1654) exit 1; seen[$1]++}
$1 ~ /^Cap(Inh|Prm|Eff|Bnd|Amb):$/ {if(NF!=2||length($2)!=16||$2!~/^0+$/) exit 1; seen[$1]++}
$1=="NoNewPrivs:" {if(NF!=2||$2!=1) exit 1; seen[$1]++}
END {if(seen["Uid:"]!=1||seen["Gid:"]!=1||seen["CapInh:"]!=1||seen["CapPrm:"]!=1||seen["CapEff:"]!=1||seen["CapBnd:"]!=1||seen["CapAmb:"]!=1||seen["NoNewPrivs:"]!=1) exit 1}
' /proc/self/status
awk -v engine="$1" '
{
 p=$5; if(++seen[p]!=1) exit 1
 for(i=7;i<=NF;i++) if($i=="-") break
 if(i+3!=NF) exit 1
 f=$(i+1)
 if(p=="/"){if($6!~/(^|,)ro(,|$)/) exit 1; next}
 if(p=="/proc"){if(f!="proc") exit 1; next}
 if(p=="/dev"){if(f!="tmpfs") exit 1; next}
 if(p=="/dev/pts"){if(f!="devpts") exit 1; next}
 if(p=="/dev/mqueue"){if(f!="mqueue") exit 1; next}
 if(p=="/dev/shm"){if(f!="tmpfs") exit 1; next}
 if(engine=="podman" && (p=="/run"||p=="/tmp"||p=="/var/tmp")){if(f!="tmpfs") exit 1; next}
 if(p=="/sys"){if(f!="sysfs"||$6!~/(^|,)ro(,|$)/) exit 1; next}
 if(p=="/sys/fs/cgroup"){if(f!="cgroup2"||$6!~/(^|,)ro(,|$)/) exit 1; next}
 if(p ~ /^\/proc\/(bus|fs|irq|sys|sysrq-trigger)$/){if(f!="proc"||$6!~/(^|,)ro(,|$)/) exit 1; next}
 if(p ~ /^\/proc\/(acpi|interrupts|kcore|keys|latency_stats|timer_list|scsi|asound)$/ || p ~ /^\/sys\/(firmware|devices\/virtual\/powercap)$/){if(f!="tmpfs") exit 1; next}
 if(p ~ /^\/etc\/(hosts|hostname|resolv.conf)$/ || p=="/run/.containerenv"){next}
 exit 1
}
END {if(!seen["/"]||!seen["/proc"]||!seen["/dev"]||!seen["/sys"]||!seen["/sys/fs/cgroup"]) exit 1}
' /proc/self/mountinfo
awk 'NR>2 {if($1!="lo:") exit 1; n++} END {if(n!=1) exit 1}' /proc/net/dev
printf '%s\n' 'QA same-image effective runtime isolation passed'
"""

def metadata(prefix, cid, image, name, label, *, ownership_only=False):
    data = run(prefix + ["inspect", "--format", '{{.Id}} {{.Name}} {{index .Config.Labels "org.craftos.lab"}} {{.Image}}', cid], capture=True)
    actual, found_name, found_label, actual_image = data.split()
    need(actual == cid and found_name.lstrip("/") == name and found_label == label.split("=", 1)[1] and identity(actual_image) == image)
    if ownership_only:
        return
    isolated = run(prefix + ["inspect", "--format", "{{.HostConfig.NetworkMode}} {{.HostConfig.ReadonlyRootfs}} {{.HostConfig.Privileged}} {{.Config.User}} {{len .Mounts}} {{len .HostConfig.PortBindings}} {{.HostConfig.PidsLimit}}", cid], capture=True)
    need(isolated == "none true false 1654:1654 0 0 64")
    host = json.loads(run(prefix + ["inspect", "--format", "{{json .HostConfig}}", cid], capture=True))
    devices = host["Devices"]
    if prefix[0].endswith("/docker"):
        need(devices in (None, []) and host["DeviceRequests"] in (None, []) and host["DeviceCgroupRules"] in (None, []))
    else:
        # Podman v4.9.3 reports spec devices by host path; normal OCI
        # runtime nodes are allowed only as the identical fixed device path.
        standard = {"/dev/null", "/dev/zero", "/dev/full", "/dev/random", "/dev/urandom", "/dev/tty", "/dev/ptmx"}
        need(isinstance(devices, list))
        seen = set()
        for device in devices:
            path = device["PathInContainer"]
            need(path in standard and path not in seen and device["PathOnHost"] == path and device["CgroupPermissions"] == "")
            seen.add(path)

def observer(root, prefix, engine, args, image):
    # Different explicitly owned QA-only instance, identical controls.
    name = args[4] + "-observer"
    label = args[6] + "-observer"
    obs = list(args[:-1])
    obs[4], obs[6] = name, label
    actual = run(prefix + obs + ["--entrypoint", "/bin/sh", args[-1], "-ec", OBSERVER, "qa-observer", engine], capture=True)
    cid = identity(actual)
    need(actual == cid)
    try:
        metadata(prefix, cid, image, name, label)
        text = run(prefix + ["start", "--attach", cid], capture=True)
        need(text == "QA same-image effective runtime isolation passed")
        need(run(prefix + ["inspect", "--format", "{{.State.Running}} {{.State.ExitCode}}", cid], capture=True) == "false 0")
    finally:
        metadata(prefix, cid, image, name, label, ownership_only=True)
        run(prefix + ["rm", "-f", cid])
        need(not run(prefix + ["ps", "-a", "--no-trunc", "--filter", "label=" + label, "--format", "{{.ID}}"], capture=True))
    write_once(root / "observer", image)

def profile_ok(prefix, engine, scratch):
    private_dir(scratch)
    need(os.environ.get("DOCKER_CONFIG") == str(scratch / "docker") and os.environ.get("REGISTRY_AUTH_FILE") == str(scratch / "auth.json"))
    need(read_small(scratch / "auth.json") == b"{}\n" and read_small(scratch / "docker/config.json") == b'{"auths":{"mcr.microsoft.com":{}}}\n')
    if engine == "podman":
        need(prefix == ["/usr/bin/podman", "--remote=false", "--default-mounts-file", str(scratch / "preview-mounts.conf")])
        need(read_small(scratch / "preview-mounts.conf") == b"" and os.environ.get("CONTAINERS_CONF_OVERRIDE") == str(scratch / "preview-containers.conf"))
        need(read_small(scratch / "preview-containers.conf") == b"[containers]\nvolumes=[{append=false}]\nmounts=[{append=false}]\ndevices=[{append=false}]\n")
    else:
        need(prefix == ["/usr/bin/docker", "--host", "unix:///var/run/docker.sock"] and "CONTAINERS_CONF_OVERRIDE" not in os.environ)


def wrap(engine, root, argv):
    private_dir(root)
    real = "/usr/bin/" + engine
    need(engine in ("podman", "docker"))
    if engine == "podman":
        need(argv[:1] == ["--remote=false"])
        prefix, args = [real, argv[0]], argv[1:]
        if args[:1] == ["--default-mounts-file"]:
            need(len(args) >= 3)
            prefix += args[:2]
            args = args[2:]
    else:
        need(argv[:2] == ["--host", "unix:///var/run/docker.sock"])
        prefix, args = [real] + argv[:2], argv[2:]
    need(bool(args))
    verb = args[0]
    if verb == "build":
        need(root.name == "positive" and not (root / "build-attempted").exists())
        need(len(args) == 9 and args[1] == ("--pull=never" if engine == "podman" else "--pull=false")
             and args[2:5] == ["--network", "none", "--iidfile"] and args[6] == "-f")
        iid, context = Path(args[5]), Path(args[8])
        scratch = iid.parent
        need(iid.name == "preview-image" and scratch.parent == Path("/tmp") and re.fullmatch(r"craftos-lab\.[A-Za-z0-9]{10}", scratch.name) is not None)
        profile_ok(prefix, engine, scratch)
        need(context == scratch / "preview-context" and Path(args[7]) == context / "infrastructure/docker/FeedbackPreview.Containerfile")
        need(not iid.exists() and not iid.is_symlink())
        write_once(root / "build-attempted", scratch.name)
        result = subprocess.run([real] + argv, stdin=subprocess.DEVNULL, timeout=900, check=False)
        if result.returncode:
            return result.returncode
        image = identity(read_small(iid).decode("ascii"))
        need(id_seen(prefix, image) == image)
        scan(root, prefix, engine, image)
        return 0
    if verb == "create":
        need(len(args) == 21 and args[:4] == ["create", "--pull", "never", "--name"]
             and NAME.fullmatch(args[4]) and args[5] == "--label"
             and args[6] == "org.craftos.lab=" + args[4].removesuffix("-feedback")
             and args[7:-1] == ["--network", "none", "--read-only", "--cap-drop", "ALL", "--security-opt", "no-new-privileges", "--pids-limit", "64", "--user", "1654:1654", "--log-driver", "none"])
        image = identity(args[-1])
        profile_ok(prefix, engine, Path("/tmp") / read_small(root / "build-attempted").decode("ascii"))
        need(read_small(root / "scanned").decode("ascii") == image and id_seen(prefix, image) == image)
        observer(root, prefix, engine, args, image)
        result = run([real] + argv, capture=True)
        cid = identity(result)
        need(cid == result)
        write_once(root / "created", json.dumps([cid, image, args[4], args[6]]))
        metadata(prefix, cid, image, args[4], args[6])
        print(result)
        return 0
    if verb == "start":
        need(len(args) == 3 and args[1] == "--attach")
        cid, image, name, label = json.loads(read_small(root / "created"))
        profile_ok(prefix, engine, Path("/tmp") / read_small(root / "build-attempted").decode("ascii"))
        need(args[2] == cid and read_small(root / "scanned").decode("ascii") == image
             and read_small(root / "observer").decode("ascii") == image and id_seen(prefix, image) == image)
        metadata(prefix, cid, image, name, label)
        write_once(root / "start-attempted", cid)
        return subprocess.run([real] + argv, stdin=subprocess.DEVNULL, timeout=60, check=False).returncode
    if verb == "rm":
        need(len(args) == 3 and args[1] == "-f")
        cid, image, name, label = json.loads(read_small(root / "created"))
        need(args[2] == cid)
        metadata(prefix, cid, image, name, label, ownership_only=True)
    else:
        need(verb in ("--version", "version", "info", "inspect", "ps") or args[:2] == ["image", "inspect"])
    return subprocess.run([real] + argv, stdin=subprocess.DEVNULL, timeout=60, check=False).returncode

def invoke(root, engine, source, home, expected_error=None):
    private_dir(root)
    wrappers = root / "wrappers"
    wrappers.mkdir(mode=0o700)
    # Fixed private path, no shell interpolation of arguments.
    target = wrappers / engine
    import shlex
    target.write_text("#!/bin/sh\nexec /usr/bin/python3 " + shlex.quote(str(Path(__file__).resolve())) + " --delegate "
                      + shlex.quote(engine) + " " + shlex.quote(str(root)) + ' "$@"\n', encoding="utf-8")
    target.chmod(0o700)
    env = {"PATH": str(wrappers) + ":/usr/bin:/bin", "HOME": str(home), "XDG_RUNTIME_DIR": "/run/user/" + str(os.getuid()), "LC_ALL": "C.UTF-8"}
    with open(root / "stdout", "xb") as out, open(root / "stderr", "xb") as err:
        process = subprocess.Popen([str(source / "test.sh"), "--feedback-preview", "--engine", engine],
                                   cwd=source, env=env, stdin=subprocess.DEVNULL, stdout=out, stderr=err, start_new_session=True)
        try:
            status = process.wait(timeout=1800)
        except subprocess.TimeoutExpired:
            process.terminate()
            try:
                process.wait(timeout=30)
            except subprocess.TimeoutExpired:
                os.killpg(process.pid, signal.SIGKILL)
                process.wait(timeout=10)
            raise Rejected()
    stdout = read_small(root / "stdout").decode("utf-8")
    stderr = read_small(root / "stderr").decode("utf-8")
    if expected_error is not None:
        need(status == 1 and stdout.splitlines() == EXPECTED[:1] and stderr.splitlines() == ["CraftOS: " + expected_error])
        need(not any((root / p).exists() for p in ("build-attempted", "scanned", "observer", "created", "start-attempted")))
    else:
        need(status == 0 and not stderr and stdout.splitlines() == EXPECTED)
        cid, image, _, label = json.loads(read_small(root / "created"))
        need(read_small(root / "start-attempted").decode("ascii") == cid
             and read_small(root / "scanned").decode("ascii") == image and read_small(root / "observer").decode("ascii") == image)
        scratch = Path("/tmp") / read_small(root / "build-attempted").decode("ascii")
        need(not scratch.exists() and not scratch.is_symlink())
        return cid, label

def inventory(prefix):
    return tuple(tuple(sorted(run(prefix + args, capture=True).splitlines())) for args in (
        ["ps", "-a", "--no-trunc", "--format", "{{.ID}}"], ["volume", "ls", "--format", "{{.Name}}"], ["network", "ls", "--no-trunc", "--format", "{{.ID}}"]))

def registry_config_no_helpers(home):
    # containers/image v5.29.2 sysregistriesv2: a per-user main file
    # replaces the system main + system drop-ins; otherwise system main,
    # system .conf drop-ins, then per-user .conf drop-ins. Fail closed even
    # on a helper in an eventually overridden file rather than invoke it.
    def present(path):
        # No symlink or ambiguous ancestor, including a broken symlink.
        for ancestor in reversed([path, *path.parents]):
            try:
                mode = ancestor.lstat().st_mode
            except FileNotFoundError:
                return False
            need(not stat.S_ISLNK(mode))
            if ancestor != path:
                need(stat.S_ISDIR(mode))
        return True
    def inspect_config(path):
        fd = os.open(path, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK)
        with os.fdopen(fd, "rb") as f:
            before = os.fstat(f.fileno())
            need(stat.S_ISREG(before.st_mode) and before.st_uid in (0, os.getuid())
                 and before.st_nlink == 1 and not (before.st_mode & 0o022) and before.st_size <= 65536)
            data = f.read(65537)
            after = os.fstat(f.fileno())
            need(len(data) == before.st_size and (before.st_dev, before.st_ino, before.st_size, before.st_mtime_ns, before.st_ctime_ns)
                 == (after.st_dev, after.st_ino, after.st_size, after.st_mtime_ns, after.st_ctime_ns))
        config = tomllib.loads(data.decode("utf-8", "strict"))
        helpers = config.get("credential-helpers", [])
        need(helpers in ([], ["containers-auth.json"]))
    system = Path("/etc/containers/registries.conf")
    user = home / ".config/containers/registries.conf"
    if present(user):
        configs, dirs = [user], [user.with_name("registries.conf.d")]
    else:
        configs, dirs = ([system] if present(system) else []), [system.with_name("registries.conf.d"), user.with_name("registries.conf.d")]
    for directory in dirs:
        if present(directory):
            need(stat.S_ISDIR(directory.lstat().st_mode))
            entries = sorted(directory.iterdir())
            need(len(entries) <= 128)
            for entry in entries:
                if entry.name.endswith(".conf"):
                    need(present(entry))
                    if not entry.is_dir():
                        configs.append(entry)
    for config in configs:
        inspect_config(config)


def main():
    root = Path(sys.argv[1])
    engine = sys.argv[2]
    private_dir(root)
    need(os.getuid() != 0 and engine in ("podman", "docker"))
    auth = root / "auth"
    auth.mkdir(mode=0o700)
    (auth / "config.json").write_text('{"auths":{"mcr.microsoft.com":{}}}\n')
    (auth / "auth.json").write_text('{"auths":{"mcr.microsoft.com":{}}}\n')
    home = Path(os.environ["HOME"])
    env = {"PATH": "/usr/bin:/bin", "HOME": str(home), "XDG_RUNTIME_DIR": "/run/user/" + str(os.getuid()),
           "DOCKER_CONFIG": str(auth), "REGISTRY_AUTH_FILE": str(auth / "auth.json")}
    # This QA intentionally never installs engines or expands privileges.
    prefix = ["/usr/bin/env", "-i"] + [k + "=" + v for k, v in env.items()] + ["/usr/bin/" + engine]
    prefix += ["--remote=false"] if engine == "podman" else ["--host", "unix:///var/run/docker.sock"]
    version = run(prefix + ["--version"], capture=True)
    if engine == "podman":
        need(version == "podman version 4.9.3" and run(prefix + ["info", "--format", "{{.Host.Security.Rootless}} {{.Host.OS}} {{.Host.Arch}} {{.Host.ServiceIsRemote}}"], capture=True) == "true linux amd64 false")
    else:
        need(re.fullmatch(r"Docker version \d+\.\d+\.\d+, build [a-f0-9]+", version) is not None)
        version = run(prefix + ["version", "--format", "{{.Server.Version}}"], capture=True)
        need(re.fullmatch(r"\d+\.\d+\.\d+(?:\+.*)?", version) and int(version.split(".")[0]) >= 28)
        need(run(prefix + ["info", "--format", "{{.OSType}} {{.Architecture}}"], capture=True) in ("linux x86_64", "linux amd64"))
    if engine == "podman":
        # Exact stock package path, no custom executable/config overrides.
        need(run(["/usr/bin/dpkg-query", "-S", "/usr/bin/podman"], capture=True) == "podman: /usr/bin/podman")
        registry_config_no_helpers(home)
        # Fail before any public pull on inherited fallback auth files; do not read them.
        for path in (home / ".docker/config.json", home / ".dockercfg", home / ".config/containers/auth.json",
                     Path(env["XDG_RUNTIME_DIR"]) / "containers/auth.json"):
            need(not path.exists() and not path.is_symlink())
    baseline = inventory(prefix)
    for base in BASES:
        if engine == "podman":
            registry_config_no_helpers(home)
        run(prefix + ["pull", base])
        if engine == "podman":
            registry_config_no_helpers(home)
        identity(run(prefix + ["image", "inspect", "--format", "{{.Id}}", base], capture=True))
        need(base in run(prefix + ["image", "inspect", "--format", "{{range .RepoDigests}}{{println .}}{{end}}", base], capture=True).splitlines())
        need(run(prefix + ["image", "inspect", "--format", "{{.Os}} {{.Architecture}}", base], capture=True) == "linux amd64")
    print("PASS existing engine and pinned public bases", flush=True)
    # Copy only the exact fixed source inventory; no .git, host data, env, or credentials.
    source = root / "negative-source"
    source.mkdir(mode=0o700)
    fixed = ["Directory.Build.props","global.json","infrastructure/docker/FeedbackPreview.Containerfile","src/Integrations/Tabular/ConnectorCheckpointV1.cs","src/Integrations/Tabular/CraftOS.Integrations.csproj","src/Integrations/Tabular/DatanormFile.cs","src/Integrations/Tabular/Edifact.cs","src/Integrations/Tabular/FeedbackCompletionCsvV1.cs","src/Integrations/Tabular/FeedbackCompletionReconciliationV1.cs","src/Integrations/Tabular/FeedbackSourceV1.cs","src/Integrations/Tabular/IdsXml.cs","src/Integrations/Tabular/SupplierCatalog.cs","src/Integrations/Tabular/TabularFile.cs","src/Integrations/Tabular/TestTradePartner.cs","src/Integrations/Tabular/TradeAdapters.cs","src/Integrations/Tabular/TradeCarts.cs","src/Integrations/Tabular/TradeDocuments.cs","src/Integrations/Tabular/TradeXml.cs","src/Integrations/Tabular/WholesalePrices.cs","src/Integrations/Tabular/Workbook.cs","src/Integrations/Tabular/packages.lock.json","test.sh","tools/probes/feedback-import/CraftOS.FeedbackPreview.csproj","tools/probes/feedback-import/Fixtures/clean.csv","tools/probes/feedback-import/Fixtures/conflict.csv","tools/probes/feedback-import/Fixtures/invalid.csv","tools/probes/feedback-import/Fixtures/prior.csv","tools/probes/feedback-import/Fixtures/repeats.csv","tools/probes/feedback-import/Program.cs","tools/probes/feedback-import/check-isolation.sh","tools/probes/feedback-import/packages.lock.json"]
    need(len(fixed) == 31)
    for relative in fixed:
        dest = source / relative
        dest.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(REPO / relative, dest)
        if relative == "test.sh":
            dest.chmod(0o700)
    def negative(name, message, home=home):
        local = root / name
        local.mkdir(mode=0o700)
        invoke(local, engine, source, home, message)
        need(inventory(prefix) == baseline)
    fixture = source / FIXTURE
    original = fixture.read_bytes()
    fixture.write_bytes(original + b"\n")
    negative("altered", "Nur die unveränderten synthetischen Beispieldateien sind zulässig.")
    fixture.unlink()
    fixture.symlink_to(REPO / FIXTURE)
    negative("symlink", "Vorschau-Quellen müssen reguläre Dateien sein.")
    fixture.unlink()
    fixture.write_bytes(original)
    lock = source / "tools/probes/feedback-import/packages.lock.json"
    lock_bytes = lock.read_bytes()
    lock.unlink()
    negative("missing-lock", "Vorschau-Quellen müssen reguläre Dateien sein.")
    lock.write_bytes(lock_bytes)
    if engine == "podman":
        isolated_home = root / "negative-home"
        isolated_home.mkdir(mode=0o700)
        conf = isolated_home / ".config/containers"
        conf.mkdir(parents=True, mode=0o700)
        # Marker is never dereferenced or mounted. Only the private HOME is altered.
        (conf / "mounts.conf").write_text("/qa-unused-source:/qa-unused-target\n")
        negative("nonempty-mounts", "Vorschau: nichtleere oder unklare Podman-Build-Standardmounts sind nicht zulässig.", isolated_home)
    print("PASS actual pre-build refusals", flush=True)
    positive = root / "positive"
    positive.mkdir(mode=0o700)
    try:
        cid, label = invoke(positive, engine, REPO, home)
    finally:
        # Recover only exact run-owned containers if a failure interrupted the launcher.
        # Never delete a cached image, volume, network, unrelated container or scratch.
        if (positive / "build-attempted").is_file() and (positive / "scanned").is_file():
            scratch = read_small(positive / "build-attempted").decode("ascii")
            need(re.fullmatch(r"craftos-lab\.[A-Za-z0-9]{10}", scratch) is not None)
            run_name = ("craftos-lab-" + scratch.split(".", 1)[1]).lower()
            image = identity(read_small(positive / "scanned").decode("ascii"))
            for suffix in ("", "-observer"):
                name = run_name + "-feedback" + suffix
                own_label = "org.craftos.lab=" + run_name + suffix
                ids = run(prefix + ["ps", "-a", "--no-trunc", "--filter", "label=" + own_label, "--format", "{{.ID}}"], capture=True)
                if ids:
                    need(identity(ids) == ids)
                    metadata(prefix, ids, image, name, own_label, ownership_only=True)
                    run(prefix + ["rm", "-f", ids])
                    need(not run(prefix + ["ps", "-a", "--no-trunc", "--filter", "label=" + own_label, "--format", "{{.ID}}"], capture=True))
    need(not run(prefix + ["ps", "-a", "--no-trunc", "--filter", "label=" + label, "--format", "{{.ID}}"], capture=True)
         and inventory(prefix) == baseline)
    print("PASS same-image pre-runtime scan and separate effective isolation observer", flush=True)
    print("PASS real unchanged launcher output, exit and scoped container cleanup", flush=True)

if __name__ == "__main__":
    os.umask(0o077)
    try:
        if len(sys.argv) >= 5 and sys.argv[1] == "--delegate":
            raise SystemExit(wrap(sys.argv[2], Path(sys.argv[3]), sys.argv[4:]))
        main()
    except (Rejected, OSError, ValueError, KeyError, TypeError, subprocess.SubprocessError, tarfile.TarError):
        print("FAIL isolated preview gate", file=sys.stderr)
        raise SystemExit(1)

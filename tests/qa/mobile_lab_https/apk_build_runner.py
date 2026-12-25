#!/usr/bin/env python3
"""One disposable local Docker build-only SDK and inert QA APK. No runtime channel."""
import hashlib
import io
import json
import os
from pathlib import Path
import re
import runpy
import stat
import subprocess
import sys
import tarfile
from uuid import uuid4

QA = Path(__file__).resolve().parent
ROOT = QA.parents[2]
SDK_SOURCES = {"infrastructure/mobile-lab/Containerfile":"f37b000eb12568eb6c0491bdda69a92a3414d70f","infrastructure/mobile-lab/sdk.lock":"a2d1ee4c3de444d5b6e6f8748634d121a86c993b","infrastructure/mobile-lab/sdk-metadata.json":"6f17682f91dce730167163774535c1e2dbf0967d","infrastructure/mobile-lab/sdk_metadata.py":"b88e7293be16e82c7ac9647bb8b11bf1a9dd13c3","infrastructure/mobile-lab/install-sdk.sh":"7ef086fb4020e9236e7c895c9f723b1d5841947c","tools/ci_install.sh":"8fa9dac9a99536844063d3e25ee3c7914a9050f6"}
SOCKET = Path("/var/run/docker.sock")
CLI = ["docker", "--host", "unix:///var/run/docker.sock"]


class QaFailure(Exception):
    pass


def require(condition, label):
    if not condition:
        raise QaFailure(label)


def passed(label):
    print("ok - " + label, flush=True)


def git_blob(data):
    return hashlib.sha1(b"blob " + str(len(data)).encode("ascii") + b"\0" + data).hexdigest()


def json_one(text):
    result = json.loads(text)
    require(isinstance(result, list) and len(result) == 1 and isinstance(result[0], dict),
            "Exact engine object inspection unavailable.")
    return result[0]


def main():
    require(len(sys.argv) == 2 and os.geteuid() != 0 and __debug__, "Invalid private build runner.")
    base = Path(sys.argv[1])
    meta = base.lstat()
    require(base.is_absolute() and base.resolve() == base and stat.S_ISDIR(meta.st_mode) and
            meta.st_uid == os.geteuid() and stat.S_IMODE(meta.st_mode) == 0o700,
            "Invalid private build workspace.")
    os.umask(0o077)
    config, context, stage, ca_parent = [base / name for name in ("docker", "sdk-context", "source-stage", "inert-ca")]
    for path in (config, context, stage, ca_parent):
        path.mkdir(mode=0o700)
    env = {key: os.environ[key] for key in ("PATH", "HOME") if key in os.environ}
    env |= {"DOCKER_CONFIG": str(config), "DOCKER_BUILDKIT": "1"}
    first = SOCKET.lstat()
    require(stat.S_ISSOCK(first.st_mode), "Expected already available local Docker socket.")
    socket_id = (first.st_dev, first.st_ino, first.st_ctime_ns)

    def invoke(args, *, check=True, timeout=30, input_file=None, output_file=None):
        now = SOCKET.lstat()
        require(stat.S_ISSOCK(now.st_mode) and
                (now.st_dev, now.st_ino, now.st_ctime_ns) == socket_id, "Local Docker socket changed.")
        if output_file is None:
            result = subprocess.run([*CLI, *map(str, args)], capture_output=True, text=True,
                                    env=env, timeout=timeout)
        else:
            with output_file.open("xb") as output:
                if input_file is None:
                    result = subprocess.run([*CLI, *map(str, args)], stdout=output, stderr=subprocess.STDOUT,
                                            env=env, timeout=timeout)
                else:
                    with input_file.open("rb") as stream:
                        result = subprocess.run([*CLI, *map(str, args)], stdin=stream, stdout=output,
                                                stderr=subprocess.STDOUT, env=env, timeout=timeout)
        if check:
            require(result.returncode == 0, "Private engine operation failed.")
        return result

    version = invoke(["version", "--format", "{{.Server.Version}}"]).stdout.strip()
    match = re.fullmatch(r"([0-9]{1,4})\.[0-9]{1,4}\.[0-9]{1,4}(?:\+[A-Za-z0-9.-]+)?", version)
    require(match and int(match[1]) >= 28 and
            invoke(["version", "--format", "{{.Server.Os}} {{.Server.Arch}}"]).stdout.strip() == "linux amd64",
            "Supported existing local engine required.")
    # Exact original reviewed SDK-only build context. It lacks any ordinary
    # app code/viewer launch input/QA credentials; only SDK stage may succeed.
    for path, digest in SDK_SOURCES.items():
        data = (ROOT / path).read_bytes()
        require(git_blob(data) == digest, "Reviewed SDK source changed.")
        target = context / path
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(data)
        # All six pinned Git objects have mode 100644. Preserve that mode
        # inside the private 0700 context, as the original successful SDK
        # build did with its Git archive. Docker COPY defaults to root
        # ownership; the final SDK USER mobile must read ci_install.sh.
        target.chmod(0o644)
        copied = target.lstat()
        require(stat.S_ISREG(copied.st_mode) and copied.st_nlink == 1 and
                stat.S_IMODE(copied.st_mode) == 0o644 and git_blob(target.read_bytes()) == digest,
                "Exact reviewed SDK context file mode or bytes changed.")
    require({p.relative_to(context).as_posix() for p in context.rglob("*") if p.is_file()} == set(SDK_SOURCES),
            "Unexpected SDK context.")
    passed("Exact existing pinned SDK-only context")

    fixture = runpy.run_path(str(QA / "test_stage_app.py"))
    ca, pin = fixture["CA"], fixture["PIN"]
    require(ca == b"-----BEGIN CERTIFICATE-----\nAQID\n-----END CERTIFICATE-----\n" and
            hashlib.sha256(ca).hexdigest() == pin, "Unexpected inert fixture.")
    run = uuid4().hex
    run_dir = ca_parent / run
    run_dir.mkdir(mode=0o700)
    pem = run_dir / "ca.pem"
    with pem.open("xb") as f:
        os.fchmod(f.fileno(), 0o600)
        f.write(ca)
    staged = subprocess.run([sys.executable, "-B", str(QA / "stage_app.py"),
                             "--private-parent", str(stage), "--ca-parent", str(ca_parent),
                             "--run", run, "--expected-ca-pin", pin], capture_output=True, timeout=30)
    require(staged.returncode == 0 and staged.stdout ==
            b"Isolated mobile QA app stage prepared; no build or connection.\n",
            "Existing exact inert stage failed.")
    app = stage / "app"
    package = "de.craftos.mobile_lab_https.r" + run
    original = fixture["stage"]
    allowed = {relative.removeprefix(original.QA) if relative.startswith(original.QA)
               else relative.removeprefix("apps/mobile/") for relative in original.LOCKED_FILES}
    allowed |= {"android/app/src/main/AndroidManifest.xml",
                "android/app/src/main/res/values/styles.xml",
                "android/app/src/main/kotlin/" + package.replace(".", "/") + "/MainActivity.kt"}
    actual = {p.relative_to(app).as_posix() for p in app.rglob("*") if p.is_file()}
    require(len(allowed) == 16 and actual == allowed and not any(p.is_symlink() for p in app.rglob("*")) and
            {p.name for p in stage.iterdir()} == {"app", "qa-defines.json"},
            "Unexpected staged source.")
    # Archive only regular allowlisted files; no normal app checkout, no key.
    archive = base / "stage.tar"
    with tarfile.open(archive, "x", format=tarfile.USTAR_FORMAT) as tar:
        inputs = [(app / name, "app/" + name) for name in sorted(allowed)]
        inputs += [(stage / "qa-defines.json", "qa-defines.json"),
                   (QA / "apk_build_only.sh", "build-only.sh"),
                   (QA / "apk_inspect.py", "inspect_apk.py")]
        for source, name in inputs:
            st = source.lstat()
            require(stat.S_ISREG(st.st_mode) and st.st_nlink == 1 and st.st_size <= 1024 * 1024,
                    "Unexpected build archive input.")
            data = source.read_bytes()
            info = tarfile.TarInfo(name)
            info.size, info.mode = len(data), 0o600
            tar.addfile(info, io.BytesIO(data))
    passed("Exact private inert stage archive (16 app files)")

    name = "craftos-qa-https-build-" + run
    tag = "craftos-qa-https-sdk-" + run + ":local"
    label_key = "craftos.qa.https-build-only"
    label = label_key + "=" + run
    require(invoke(["ps", "-a", "--filter", f"name=^/{name}$", "--format", "{{.ID}}"]).stdout.strip() == "" and
            invoke(["image", "ls", "--filter", f"reference={tag}", "--format", "{{.ID}}"]).stdout.strip() == "",
            "Disposable engine names already used.")
    image = container = None
    try:
        # Exact reviewed Containerfile target, unchanged SDK script/lock.
        # BuildKit skips app, viewer and emulator targets. No fixture in image.
        iid = base / "sdk.iid"
        build = invoke(["build", "--progress", "plain", "--target", "sdk",
                        "--build-arg", "ACCEPT_ANDROID_SDK_LICENSE=yes", "--label", label,
                        "--iidfile", iid, "-t", tag, "-f", context / "infrastructure/mobile-lab/Containerfile",
                        context], timeout=1800, output_file=base / "sdk-build.log", check=False)
        print(f"SDK build exit: {build.returncode}", flush=True)
        require(build.returncode == 0 and iid.is_file() and not iid.is_symlink(), "Exact SDK build failed.")
        image = iid.read_text().strip()
        require(re.fullmatch(r"sha256:[a-f0-9]{64}", image), "Local SDK image identity unavailable.")
        observed = json_one(invoke(["image", "inspect", tag]).stdout)
        require(observed.get("Id") == image and observed.get("RepoTags") == [tag] and
                observed.get("Config", {}).get("Labels", {}).get(label_key) == run,
                "Exact SDK image identity mismatch.")
        passed("Actual pinned SDK image (build-only target)")
        # No binds, volumes, ports, devices, host network, engine socket or ADB.
        command = "umask 077; mkdir -m 700 /workspace/input; tar -xf - --no-same-owner --no-same-permissions -C /workspace/input; exec bash /workspace/input/build-only.sh"
        created = invoke(["create", "-i", "--name", name, "--label", label, "--user", "1654:1654",
                          "--network", "bridge", "--cap-drop", "ALL",
                          "--security-opt", "no-new-privileges:true", "--workdir", "/workspace",
                          image, "bash", "-ec", command]).stdout.strip()
        require(re.fullmatch(r"[a-f0-9]{64}", created), "Disposable build container identity unavailable.")
        container = created

        def owned():
            item = json_one(invoke(["container", "inspect", container]).stdout)
            require(item.get("Id") == container and item.get("Name") == "/" + name and
                    item.get("Image") == image and item.get("Config", {}).get("Labels", {}).get(label_key) == run,
                    "Disposable build container identity mismatch.")
            return item

        item = owned()
        host = item["HostConfig"]
        require(item["Config"].get("User") == "1654:1654" and host.get("NetworkMode") == "bridge" and
                host.get("Privileged") is False and host.get("CapDrop") == ["ALL"] and
                host.get("SecurityOpt") == ["no-new-privileges:true"] and
                all(not host.get(k) for k in ("Binds", "Mounts", "Devices", "DeviceRequests", "PortBindings", "CapAdd")) and
                not item.get("Mounts") and not host.get("PublishAllPorts") and
                host.get("PidMode") != "host" and host.get("IpcMode") != "host",
                "Unexpected build container authority.")
        passed("Disposable nonprivileged SDK container, no host mounts or ports")
        output = base / "apk-build.log"
        result = invoke(["start", "-a", "-i", container], timeout=1800,
                        input_file=archive, output_file=output, check=False)
        final = owned()
        require(final["State"].get("Running") is False and final["State"].get("ExitCode") == result.returncode,
                "Actual build container exit not established.")
        print(f"APK build container exit: {result.returncode}", flush=True)
        # Raw output private; report only allowlisted fixed labels and exact
        # synthetic identity/hash. No APK, credential, toolchain paths or logs.
        require(output.stat().st_size <= 1024 * 1024, "Unexpected build output size.")
        lines = output.read_text(encoding="utf-8").splitlines()
        stages = ("java", "flutter", "pub-get", "analyzer", "apk-build", "stage-integrity")
        for line in lines:
            if re.fullmatch(r"QA_STAGE_(?:" + "|".join(stages) + r")=[0-9]{1,3}", line):
                print(line, flush=True)
            elif line in ["QA_INSPECTION_FAILED=" + s for s in
                          ("APK identity", "pinned aapt2 badging", "pinned apksigner", "merged manifest",
                           "compiled backup exclusions", "APK digest")]:
                print(line, flush=True)
            elif line in ("QA_BADGING=passed", "QA_SIGNATURE=passed", "QA_MANIFEST=passed", "QA_BACKUP=passed"):
                print(line, flush=True)
            elif re.fullmatch(r"QA_MDIAG_(?:parsed|root|no_shared_user|no_instrumentation|no_queries|requested_shape|requested_exact|signature_declaration|no_permission_groups|one_application|label|debuggable|backup_disabled|full_backup_disabled|cleartext_disabled|no_network_security_config|no_app_permission|app_class|backup_ref_named|backup_ref_numeric|backup_ref_analyzer_numeric|backup_ref_resolved|one_qa_activity|sole_launcher_filter|known_profile_receiver|known_profile_receiver_dump_guard|provider_shape)=[01]", line):
                print(line, flush=True)
            elif re.fullmatch(r"QA_MDIAG_(?:activity_alias_count|service_count|receiver_count|provider_count|unknown_receiver_count)=(?:[0-9]|[1-9][0-9]|100)", line):
                print(line, flush=True)
        require(result.returncode == 0 and
                [line for line in lines if line.startswith("QA_STAGE_")] == ["QA_STAGE_" + s + "=0" for s in stages] and
                all(lines.count("QA_" + s + "=passed") == 1 for s in ("BADGING", "SIGNATURE", "MANIFEST", "BACKUP")) and
                lines.count("QA_PACKAGE=" + package) == 1 and lines.count("QA_LAUNCHER_COUNT=1") == 1,
                "Build or strict APK verification failed.")
        hashes = [line for line in lines if re.fullmatch(r"QA_APK_SHA256=[a-f0-9]{64}", line)]
        counts = [line for line in lines if line in ("QA_PERMISSION_COUNT=1", "QA_PERMISSION_COUNT=2")]
        require(len(hashes) == len(counts) == 1, "APK verification evidence incomplete.")
        print("QA_PACKAGE=" + package, flush=True)
        print(hashes[0], flush=True)
        print(counts[0], flush=True)
        print("QA_LAUNCHER_COUNT=1", flush=True)
        passed("Actual debug APK signature, exact QA manifest and compiled backup exclusions")
    finally:
        if container is not None:
            item = owned()
            if item["State"]["Running"]:
                invoke(["stop", "--time", "10", container], timeout=30)
            invoke(["rm", container], timeout=30)
            require(invoke(["ps", "-a", "--filter", f"id={container}", "--format", "{{.ID}}"]).stdout.strip() == "",
                    "Owned disposable build container not removed.")
        else:
            require(invoke(["ps", "-a", "--filter", f"name=^/{name}$", "--format", "{{.ID}}"]).stdout.strip() == "",
                    "Unidentified build container; refused cleanup.")
        if image is not None:
            current = json_one(invoke(["image", "inspect", tag]).stdout)
            require(current.get("Id") == image and current.get("RepoTags") == [tag] and
                    current.get("Config", {}).get("Labels", {}).get(label_key) == run,
                    "SDK image cleanup identity mismatch.")
            invoke(["image", "rm", tag], timeout=120)
            require(invoke(["image", "ls", "--filter", f"reference={tag}", "--format", "{{.ID}}"]).stdout.strip() == "",
                    "Owned SDK image tag not removed.")
        else:
            require(invoke(["image", "ls", "--filter", f"reference={tag}", "--format", "{{.ID}}"]).stdout.strip() == "",
                    "Unidentified SDK image; refused cleanup.")
        passed("Disposable build container and SDK tag removed; no fixture APK/key/cache exported")


if __name__ == "__main__":
    try:
        main()
    except QaFailure as error:
        print("APK QA: " + str(error), file=sys.stderr)
        sys.exit(1)
    except Exception:
        print("APK QA: private operation failed or timed out.", file=sys.stderr)
        sys.exit(1)

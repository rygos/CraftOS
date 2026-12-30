"""Inert QA preflight. Only a separately reviewed one-shot activation may call it."""
import hashlib
import json
import os
from pathlib import Path
import platform
import pwd
import shutil
import signal
import stat
import subprocess
import sys
import tempfile

sys.path.insert(0, str(Path(__file__).resolve().parent))
import installer_release_native as native


SOURCE = "788f8a36c00bb31c2a069efa2625f4e5e56d0f76"
TREE = "dfeb192f98567910cf3d2b37fe0ab8e9095e09ab"
# Prior authenticated Podman job 162583636765. Same verifier bytes and runtime.
FILESYSTEM = "1d41ebf5e647af3282c70fb273f39a88f1cf670345ea89d7032694349f6a3a0d"
CHAIN = (
    (SOURCE, TREE),
    ("9e42c27d5ee7d04b790f563fabc3a94b14c63889", "6d93f27c08bf4fae6e584f81bb3cfa977b85bf78"),
    ("eca3784aa138ced2afff4b16e0418896d6ebddae", "4eca6b1519aa9b4c0d1cafbedee771aab2811816"),
    ("22222a07fa6d3113cb0d45a726ab3b40fbc64911", "ed413c3187c0fb7ce688a88b6d66a397d04b952b"),
    ("53e106890931c8cb0f66bbd59669f739541f5a54", "cb1fac6233dca864b3afa2a8122c69508e304ede"),
)
HOME = Path("/home/runner")
PROFILE = ("ubuntu", "24.04", "3.12")
SODIUM = "1.0.18-1ubuntu0.24.04.1"
EXPECTED = {
    "GITHUB_RUN_NUMBER": "1", "GITHUB_ACTIONS": "true", "GITHUB_EVENT_NAME": "push", "GITHUB_RUN_ATTEMPT": "1",
    "GITHUB_REPOSITORY": "rygos/CraftOS", "GITHUB_REF": "refs/heads/chore/p19-14-podman-788f8a36-411",
    "RUNNER_ENVIRONMENT": "github-hosted", "RUNNER_OS": "Linux", "RUNNER_ARCH": "X64",
    "ImageVersion": "20261129.29.1", "HOME": str(HOME), "PATH": native.PATH,
}
ADDITIONS = (
    ".github/workflows/qa-p19-14-podman-788f8a36.yml",
    "tests/integration/installer_release_hosted.py",
    "tests/integration/installer_release_podman.yml.in",
    "tests/integration/test_installer_release_hosted.py",
)


def check_context():
    native.require(len(sys.argv) == 1 and sys.flags.isolated and sys.dont_write_bytecode
                   and sys.executable == "/usr/bin/python3" and Path.cwd() == native.ROOT
                   and all(os.environ.get(k) == v for k, v in EXPECTED.items()), "Unexpected hosted context")
    system = platform.freedesktop_os_release()
    abi = f"{sys.version_info.major}.{sys.version_info.minor}"
    native.require((system["ID"], system["VERSION_ID"], abi) == PROFILE and sys.platform == "linux"
                   and platform.machine() == "x86_64", "Unexpected runner platform")


def check_checkout():
    # The activation first pins the single parent, its tree and both QA entry files.
    def git(*args):
        return native.command(["/usr/bin/git", "--no-replace-objects", "--no-optional-locks", "-C", str(native.ROOT), *args])

    native.require(not git("for-each-ref", "--format=%(refname)", "refs/replace/"), "Replacement refs")
    for (commit, tree), (parent, _) in zip(CHAIN, CHAIN[1:]):
        native.require(git("show", "-s", "--format=%H %T %P", commit) == f"{commit} {tree} {parent}",
                       "Unexpected product lineage")
    native.require(git("rev-parse", CHAIN[-1][0] + "^{tree}") == CHAIN[-1][1], "Wrong base tree")
    native.require(git("rev-parse", "HEAD~2", "HEAD~2^{tree}") == SOURCE + "\n" + TREE
                   and git("show", "-s", "--format=%P", "HEAD^") == SOURCE
                   and git("diff", "--no-renames", "--name-status", SOURCE, "HEAD") ==
                   "\n".join("A\t" + path for path in ADDITIONS)
                   and not git("status", "--porcelain", "--ignored", "--untracked-files=all"),
                   "Wrong source, extra overlay changes or dirty checkout")
    native.check_sources()


def check_identity():
    uid = os.geteuid()
    account = pwd.getpwuid(uid)
    runtime = Path(f"/run/user/{uid}")
    native.require(uid == os.getuid() != 0 and account.pw_name == "runner" and account.pw_dir == str(HOME)
                   and os.getgid() == os.getegid() == account.pw_gid != 0 and 0 not in os.getgroups()
                   and HOME.resolve(strict=True) == HOME and HOME.stat().st_uid == uid
                   and runtime.resolve(strict=True) == runtime and runtime.is_dir()
                   and runtime.stat().st_uid == uid and stat.S_IMODE(runtime.stat().st_mode) == 0o700,
                   "Dedicated unprivileged hosted account and private runtime required")


def check_account():
    check_identity()
    check_profile(HOME, Path(f"/run/user/{os.geteuid()}"), Path("/etc/containers"), Path("/usr/share/containers"))


def check_profile(home, runtime, config, defaults):
    for path in (home / ".config/containers", home / ".local/share/containers", runtime / "containers",
                 runtime / "libpod", runtime / "podman", config / "containers.conf", config / "storage.conf"):
        try:
            path.lstat()
        except FileNotFoundError:
            continue
        raise SystemExit("Pre-existing container profile")
    for root in (config, defaults):
        for directory in (root / "oci/hooks.d", root / "containers.conf.d"):
            if directory.exists() or directory.is_symlink():
                native.require(directory.resolve(strict=True) == directory and not any(directory.iterdir()),
                               "Unexpected container hooks or overrides")
        mounts = root / "mounts.conf"
        if mounts.exists() or mounts.is_symlink():
            content = native.read_file(mounts, 0, 65536)
            native.require(all(not line.strip() or line.lstrip().startswith(b"#") for line in content.splitlines()),
                           "Unexpected default mounts")


def check_tools():
    for tool in ("podman", "newuidmap", "newgidmap", "conmon", "crun"):
        path = Path("/usr/bin") / tool
        native.require(shutil.which(tool, path=native.PATH) == str(path)
                       and path.resolve(strict=True) == path and path.stat().st_uid == 0
                       and not path.stat().st_mode & 0o022, "Missing or unexpected Podman prerequisite")


def check_packages():
    for package, version in (("podman", "4.9.3+ds1-1ubuntu0.2"), ("libsodium23", SODIUM)):
        installed = native.command(["/usr/bin/dpkg-query", "-W", "-f=${db:Status-Status} ${Version}",
                                    package + ":amd64"])
        native.require(installed == "installed " + version, "Unexpected hosted package")
    native.require(native.PROFILES[PROFILE] == SODIUM, "Unexpected security floor")
    # Check the pinned suite's runtime files and security floor before any engine call.
    archive = native.archive(native.check_sources())
    native.require(hashlib.sha256(archive).hexdigest() == FILESYSTEM, "Unexpected QA filesystem")


def check_resources(host):
    native.require(host["cgroupVersion"] == "v2" and "pids" in host["cgroupControllers"],
                   "Missing pids controller")
    for kind, owner in (("uidmap", os.geteuid()), ("gidmap", os.getegid())):
        mappings = host["idMappings"][kind]
        native.require(mappings and mappings[0] == {"container_id": 0, "host_id": owner, "size": 1}
                       and any(entry["host_id"] > 0 and 0 < entry["container_id"] <= 1654
                               < entry["container_id"] + entry["size"] for entry in mappings[1:]),
                       "Missing rootless mapping for verifier user")


def check_engine():
    with tempfile.TemporaryDirectory(dir="/tmp", prefix="craftos-offline-qa-") as directory:
        cli, prefix = native.local_engine("podman", Path(directory))
        native.require(prefix == ["/usr/bin/podman", "--remote=false"], "Wrong Podman endpoint")
        check_resources(json.loads(cli("info", "--format", "json"))["host"])
        native.require(cli("--version") == "podman version 4.9.3"
                       and not cli("container", "ls", "--all", "--quiet")
                       and not cli("image", "ls", "--all", "--quiet")
                       and not cli("pod", "ls", "--quiet")
                       and not cli("volume", "ls", "--quiet"), "Expected empty local Podman 4.9.3")


def main():
    check_context()
    check_checkout()
    check_account()
    check_tools()
    check_packages()
    check_engine()
    print(f"Hosted image {EXPECTED['ImageVersion']}, empty rootless Podman 4.9.3, source {SOURCE}, tree {TREE}", flush=True)
    os.execve("/usr/bin/python3", ["/usr/bin/python3", "-I", "-B", "tests/integration/installer_release_native.py",
                                  "--engine", "podman"], {"HOME": str(HOME), "PATH": native.PATH})


if __name__ == "__main__":
    def stop(_signum, _frame):
        raise SystemExit("Hosted preflight interrupted")

    for signum in (signal.SIGHUP, signal.SIGINT, signal.SIGTERM):
        signal.signal(signum, stop)
    try:
        main()
    except (KeyError, OSError, TypeError, ValueError, subprocess.SubprocessError):
        sys.exit("Hosted prerequisites unavailable. No fallback or setup.")

#!/usr/bin/env python3
"""Read-only preflight diagnostic for the prior actual Podman preview failure."""
import os
from pathlib import Path
import subprocess
import sys
import tarfile

# Exact reviewed QA source; no product launcher or actual preview execution.
import feedback_preview_runtime_qa as original

ERRORS = (original.Rejected, OSError, ValueError, KeyError, TypeError,
          subprocess.SubprocessError, tarfile.TarError)
REGISTRY_CATEGORIES = {
    349: "registry-path-read", 352: "registry-path-shape", 354: "registry-path-shape",
    357: "registry-config-open", 359: "registry-config-read",
    360: "registry-config-shape", 361: "registry-config-shape",
    362: "registry-config-read", 363: "registry-config-read",
    364: "registry-config-stability", 365: "registry-config-stability",
    366: "registry-config-parse", 368: "registry-helper-policy",
    377: "registry-dropin-shape", 378: "registry-dropin-read",
    379: "registry-dropin-bound", 382: "registry-dropin-shape",
}
SOURCE = Path(original.__file__).resolve()

def registry_failure(exc):
    # Only map exact reviewed original source lines to fixed categories.
    # No traceback, exception text, paths, filenames, auth or config values.
    tb = exc.__traceback__
    result = "registry-preflight"
    while tb is not None:
        if Path(tb.tb_frame.f_code.co_filename).resolve() == SOURCE:
            result = REGISTRY_CATEGORIES.get(tb.tb_lineno, result)
        tb = tb.tb_next
    return result

def stage(name, callback, *, registry=False):
    try:
        value = callback()
    except ERRORS as exc:
        category = registry_failure(exc) if registry else name
        print("FAIL " + category, flush=True)
        raise SystemExit(1) from None
    print("PASS " + name, flush=True)
    return value

def main():
    root = Path(sys.argv[1])
    stage("private-root", lambda: original.private_dir(root))
    stage("nonroot", lambda: original.need(os.getuid() != 0))
    auth = root / "auth"
    def own_auth():
        auth.mkdir(mode=0o700)
        (auth / "config.json").write_text('{"auths":{"mcr.microsoft.com":{}}}\n')
        (auth / "auth.json").write_text('{"auths":{"mcr.microsoft.com":{}}}\n')
    stage("private-anonymous-auth", own_auth)
    home = Path(os.environ["HOME"])
    env = {"PATH": "/usr/bin:/bin", "HOME": str(home), "XDG_RUNTIME_DIR": "/run/user/" + str(os.getuid()),
           "DOCKER_CONFIG": str(auth), "REGISTRY_AUTH_FILE": str(auth / "auth.json")}
    prefix = ["/usr/bin/env", "-i"] + [k + "=" + v for k, v in env.items()] + ["/usr/bin/podman", "--remote=false"]
    version = stage("engine-version-command", lambda: original.run(prefix + ["--version"], capture=True))
    stage("engine-version-exact", lambda: original.need(version == "podman version 4.9.3"))
    info = stage("engine-info-command", lambda: original.run(prefix + ["info", "--format", "{{.Host.Security.Rootless}} {{.Host.OS}} {{.Host.Arch}} {{.Host.ServiceIsRemote}}"], capture=True))
    parts = info.split()
    stage("engine-info-shape", lambda: original.need(len(parts) == 4))
    for index, (name, value) in enumerate((
        ("engine-rootless", "true"), ("engine-operating-system", "linux"),
        ("engine-architecture", "amd64"), ("engine-local", "false"),
    )):
        stage(name, lambda: original.need(parts[index] == value))
    # Retain exact original aggregate string equality, not merely split.
    stage("engine-info-exact", lambda: original.need(info == "true linux amd64 false"))
    stage("engine-package-owner", lambda: original.need(original.run(["/usr/bin/dpkg-query", "-S", "/usr/bin/podman"], capture=True) == "podman: /usr/bin/podman"))
    stage("registry-preflight", lambda: original.registry_config_no_helpers(home), registry=True)
    # Exact original predicates: only presence checks; never read these files.
    for index, path in enumerate((home / ".docker/config.json", home / ".dockercfg",
                                  home / ".config/containers/auth.json", Path(env["XDG_RUNTIME_DIR"]) / "containers/auth.json"), 1):
        stage("auth-fallback-" + str(index), lambda: original.need(not path.exists() and not path.is_symlink()))
    baseline_args = (
        ("baseline-containers", ["ps", "-a", "--no-trunc", "--format", "{{.ID}}"]),
        ("baseline-volumes", ["volume", "ls", "--format", "{{.Name}}"]),
        ("baseline-networks", ["network", "ls", "--no-trunc", "--format", "{{.ID}}"]),
    )
    baseline = tuple(stage(name, lambda: tuple(sorted(original.run(prefix + args, capture=True).splitlines())))
                     for name, args in baseline_args)
    # No pull unless every prior actual predicate passed. The two exact
    # already approved public pinned bases are the only network operations.
    for kind, base in zip(("sdk", "runtime"), original.BASES, strict=True):
        stage(kind + "-registry-before", lambda: original.registry_config_no_helpers(home), registry=True)
        stage(kind + "-pinned-public-pull", lambda: original.run(prefix + ["pull", base]))
        stage(kind + "-registry-after", lambda: original.registry_config_no_helpers(home), registry=True)
        stage(kind + "-immutable-id", lambda: original.identity(original.run(prefix + ["image", "inspect", "--format", "{{.Id}}", base], capture=True)))
        stage(kind + "-repo-digest", lambda: original.need(base in original.run(prefix + ["image", "inspect", "--format", "{{range .RepoDigests}}{{println .}}{{end}}", base], capture=True).splitlines()))
        stage(kind + "-platform", lambda: original.need(original.run(prefix + ["image", "inspect", "--format", "{{.Os}} {{.Architecture}}", base], capture=True) == "linux amd64"))
    stage("inventory-unchanged", lambda: original.need(original.inventory(prefix) == baseline))
    print("PASS Podman preflight only; no preview build or runtime", flush=True)

if __name__ == "__main__":
    os.umask(0o077)
    try:
        main()
    except ERRORS:
        print("FAIL diagnostic-initialization", flush=True)
        raise SystemExit(1) from None

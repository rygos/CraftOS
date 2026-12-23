"""Local starter guards; no privileged device, engine, or networking required."""
import os
from pathlib import Path
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
HELPER = ROOT / "infrastructure/mobile-lab/host-guards.sh"


class MobileLabGuards(unittest.TestCase):
    def test_negative_assertion_really_fails(self):
        with self.assertRaises(AssertionError):
            self.shell("expect_failure true; echo unreachable")
    def shell(self, script, cwd=ROOT):
        proc = subprocess.run(
            ["bash", "-ec", 'set -o pipefail; source "$1"; expect_failure() { if "$@"; then echo "expected failure" >&2; return 1; fi; }; ' + script, "bash", str(HELPER)],
            cwd=cwd, capture_output=True, text=True,
        )
        self.assertEqual(proc.returncode, 0, proc.stderr)

    def test_podman_verified_version(self):
        self.shell("""
            supported_podman_version 'podman version 5.7.0'
            supported_podman_version 'podman version 5.7.1'
            supported_podman_version 'podman version 6.0.0'
            expect_failure supported_podman_version 'podman version 4.9.3'
            expect_failure supported_podman_version 'podman version 5.6.10'
            expect_failure supported_podman_version 'podman version 5.7.0-rc1'
            expect_failure supported_podman_version 'podman version 05.7.0'
            expect_failure supported_podman_version '5.7.0'
            expect_failure supported_podman_version ''
            """)
    def test_remote_selection(self):
        for key, value in {
            "DOCKER_CONTEXT": "remote", "DOCKER_HOST": "ssh://example.invalid",
            "BUILDX_BUILDER": "remote", "BUILDX_CONFIG": "/tmp/remote",
            "BUILDKIT_HOST": "tcp://example.invalid:1234",
        }.items():
            with self.subTest(key=key):
                env = {k: v for k, v in os.environ.items()
                       if k not in ("DOCKER_CONTEXT", "DOCKER_HOST", "BUILDX_BUILDER",
                                    "BUILDX_CONFIG", "BUILDKIT_HOST")}
                env[key] = value
                proc = subprocess.run(
                    [str(ROOT / "test-mobile.sh"), "--engine", "docker",
                     "--accept-android-sdk-license"],
                    env=env, cwd=ROOT, capture_output=True, text=True,
                )
                self.assertEqual(proc.returncode, 1)
                self.assertRegex(proc.stderr, "custom Docker context/builder|known local Docker sockets")

    def test_private_cli_profile(self):
        with tempfile.TemporaryDirectory() as tmp:
            self.shell("""
                scratch=$PWD
                export HTTP_PROXY=synthetic HTTPS_PROXY=synthetic ALL_PROXY=synthetic
                export http_proxy=synthetic https_proxy=synthetic all_proxy=synthetic
                export NO_PROXY=synthetic no_proxy=synthetic
                export DOCKER_AUTH_CONFIG=synthetic REGISTRY_AUTH_FILE=synthetic
                export CONTAINERS_CONF=synthetic
                make_profile
                [[ $(cat "$scratch/auth.json") == '{"auths":{}}' ]]
                [[ $(cat "$scratch/docker/config.json") == '{"auths":{"https://index.docker.io/v1/":{}}}' ]]
                [[ $("${profile[@]}" printenv HOME) == "$scratch/home" ]]
                if "${profile[@]}" env | grep -Eq '(^|_)PROXY=|(^|_)proxy=|DOCKER_AUTH_CONFIG=|CONTAINERS_CONF='; then exit 1; fi
                [[ $("${profile[@]}" printenv REGISTRY_AUTH_FILE) == "$scratch/auth.json" ]]
                [[ $("${profile[@]}" printenv XDG_CONFIG_HOME) == "$scratch/config" ]]
                """, Path(tmp))

    def test_system_registry_policy_preserved(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "safe.conf").write_text('credential-helpers = ["containers-auth.json"]\n')
            (root / "unsafe.conf").write_text('credential-helpers = ["secretservice"]\n')
            (root / "quoted.conf").write_text('"credential-helpers" = ["pass"]\n')
            self.shell("registry_helpers_safe safe.conf; expect_failure registry_helpers_safe unsafe.conf; "
                       "expect_failure registry_helpers_safe quoted.conf", root)

    def test_automatic_host_injection_refused(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "empty-mounts").write_text("# comment\n\n")
            (root / "implicit-mounts").write_text("/synthetic:/run/secrets\n")
            (root / "safe.conf").write_text("[containers]\nvolumes=[]\nenv_host=false\ndevices=[]\nprivileged=false\npidns=\"private\"\n")
            (root / "unsafe.conf").write_text('[containers]\nenv=["SYNTHETIC=sample"]\n')
            (root / "unsafe-device.conf").write_text('[containers]\n"devices"=["/dev/synthetic"]\n')
            (root / "unsafe-volume.conf").write_text("[containers]\nvolumes = [\n")
            (root / "hook.json").write_text("{}")
            (root / "dotted.conf").write_text('containers.volumes=["/synthetic:/run/secrets"]\n')
            (root / "dotted-engine.conf").write_text('engine.hooks_dir=["/synthetic"]\n')
            (root / "inline.conf").write_text('containers={devices=["/dev/synthetic"]}\n')
            (root / "inline-env.conf").write_text('containers={env=["SYN=sample"]}\n')
            (root / "unsafe-priv.conf").write_text("[containers]\nprivileged=true\n")
            (root / "unsafe-ns.conf").write_text('[containers]\npidns="host"\n')
            self.shell("hook_defaults_safe missing.json; expect_failure hook_defaults_safe hook.json; "
                       "mount_defaults_safe empty-mounts; expect_failure mount_defaults_safe implicit-mounts; "
                       "container_defaults_safe safe.conf; expect_failure container_defaults_safe unsafe.conf; "
                       "expect_failure container_defaults_safe unsafe-device.conf; "
                       "expect_failure container_defaults_safe unsafe-volume.conf; "
                       "expect_failure container_defaults_safe dotted.conf; "
                       "expect_failure container_defaults_safe dotted-engine.conf; "
                       "expect_failure container_defaults_safe inline.conf; "
                       "expect_failure container_defaults_safe inline-env.conf; "
                       "expect_failure container_defaults_safe unsafe-priv.conf; "
                       "expect_failure container_defaults_safe unsafe-ns.conf", root)

    def test_source_ancestor_and_final_symlinks(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "inside").mkdir()
            (root / "inside/regular").write_text("sample")
            (root / "outside").symlink_to(root / "inside", target_is_directory=True)
            (root / "inside/link").symlink_to(root / "inside/regular")
            self.shell(
                "validate_source inside/regular; "
                "expect_failure validate_source outside/regular; "
                "expect_failure validate_source inside/link; "
                "expect_failure validate_source inside/../inside/regular; "
                "expect_failure validate_source /etc/passwd; "
                "expect_failure validate_source inside/missing",
                root,
            )

    def test_container_identity_and_refused_cleanup(self):
        self.shell("""
            run=expected
            cli=(fake)
            id=$(printf '%064d' 1)
            fake() {
              case "$1 $2" in
                'container inspect')
                  [[ $5 == "$id" ]] || return 1
                  if [[ $4 == *Config.Labels* ]]; then echo "$owner"; return "$inspect_rc"; fi
                  echo "$running" ;;
                'stop --time') [[ $4 == "$id" ]] && stops=$((stops+1)) ;;
                'rm -f') [[ $3 == "$id" ]] && calls=$((calls+1)) ;;
                *) return 1 ;;
              esac
            }
            calls=0 stops=0 running=false owner=wrong inspect_rc=0
            expect_failure owned_container "$id"
            expect_failure owned_container 'mutable-name'
            expect_failure remove_owned container "$id" yes
            [[ $calls == 0 ]]
            owner=expected
            inspect_rc=1
            expect_failure owned_container "$id"
            expect_failure remove_owned container "$id" yes
            inspect_rc=0
            owned_container "$id"
            remove_owned container "$id" no
            [[ $calls == 0 ]]
            running=true
            remove_owned container "$id" yes
            [[ $calls == 1 && $stops == 1 ]]
            """)

    def test_diagnostics_refuse_unowned_or_mutable_containers(self):
        self.shell("""
            run=expected
            cli=(fake)
            id=$(printf '%064d' 1)
            fake() {
              case "$1 $2" in
                'container inspect')
                  [[ $5 == "$id" ]] || return 1
                  if [[ $4 == *Config.Labels* ]]; then echo "$owner"; return "$inspect_rc"; fi
                  echo 'state=exited exit=1' ;;
                'logs --tail') [[ $4 == "$id" ]] && calls=$((calls+1)) ;;
                *) return 1 ;;
              esac
            }
            calls=0 owner=wrong inspect_rc=0
            report_owned_failure "$id" emulator
            report_owned_failure mutable-name emulator
            owner=expected inspect_rc=1
            report_owned_failure "$id" emulator
            [[ $calls == 0 ]]
            inspect_rc=0
            report_owned_failure "$id" emulator
            [[ $calls == 1 ]]
            """)

    def test_exact_viewer_port_and_no_guest_publication(self):
        self.shell("""
            run=expected
            cli=(fake)
            viewer=$(printf '%064d' 1)
            emulator=$(printf '%064d' 2)
            fake() {
              case "$1 $2" in
                'container inspect') echo "$owner"; return "$inspect_rc" ;;
                'port '*)
                  if [[ $2 == "$emulator" ]]; then printf '%s' "$fake_guest";
                  elif [[ ${3:-} == 6080/tcp ]]; then printf '%s' "$fake_published";
                  else printf '%s' "$fake_all"; fi ;;
                *) return 1 ;;
              esac
            }
            owner=expected inspect_rc=0
            fake_published=127.0.0.1:6081 fake_all="6080/tcp -> 127.0.0.1:6081" fake_guest=
            verify_viewer_ports "$viewer" "$emulator" 6081
            fake_published=0.0.0.0:6081
            expect_failure verify_viewer_ports "$viewer" "$emulator" 6081
            fake_published=127.0.0.1:6081
            fake_all=$'6080/tcp -> 127.0.0.1:6081\n5555/tcp -> 127.0.0.1:5555'
            expect_failure verify_viewer_ports "$viewer" "$emulator" 6081
            fake_all="6080/tcp -> 127.0.0.1:6081" fake_guest="5555/tcp -> 127.0.0.1:5555"
            expect_failure verify_viewer_ports "$viewer" "$emulator" 6081
            fake_guest= owner=wrong
            expect_failure verify_viewer_ports "$viewer" "$emulator" 6081
            owner=expected inspect_rc=1
            expect_failure verify_viewer_ports "$viewer" "$emulator" 6081
            """)

    def test_volume_network_collision_and_removal_refusal(self):
        self.shell("""
            run=expected
            cli=(fake)
            fake() {
              case "$1 $2" in
                'volume inspect'|'network inspect')
                  if [[ $3 == --format ]]; then echo "$owner"; fi ;;
                'volume rm'|'network rm') calls=$((calls+1)) ;;
                *) return 1 ;;
              esac
            }
            calls=0 owner=other
            expect_failure unused volume existing
            expect_failure unused network existing
            expect_failure owned volume existing
            expect_failure owned network existing
            expect_failure remove_owned volume existing yes
            expect_failure remove_owned network existing yes
            [[ $calls == 0 ]]
            owner=expected
            remove_owned volume existing no
            remove_owned network existing no
            [[ $calls == 0 ]]
            remove_owned volume existing yes
            remove_owned network existing yes
            [[ $calls == 2 ]]
            """)


if __name__ == "__main__":
    unittest.main()

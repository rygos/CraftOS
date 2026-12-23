"""Local starter guards; no privileged device, engine, or networking required."""
import os
from pathlib import Path
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
HELPER = ROOT / "infrastructure/mobile-lab/host-guards.sh"


class MobileLabGuards(unittest.TestCase):
    def shell(self, script, cwd=ROOT):
        proc = subprocess.run(
            ["bash", "-ec", 'source "$1"; ' + script, "bash", str(HELPER)],
            cwd=cwd, capture_output=True, text=True,
        )
        self.assertEqual(proc.returncode, 0, proc.stderr)

    def test_remote_selection(self):
        for key, value in {
            "DOCKER_CONTEXT": "remote", "DOCKER_HOST": "ssh://example.invalid",
            "BUILDX_BUILDER": "remote", "BUILDX_CONFIG": "/tmp/remote",
            "BUILDKIT_HOST": "tcp://example.invalid:1234",
        }.items():
            with self.subTest(key=key):
                env = {**os.environ, key: value}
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
                ! "${profile[@]}" env | grep -Eq '(^|_)PROXY=|(^|_)proxy=|DOCKER_AUTH_CONFIG=|CONTAINERS_CONF='
                [[ $("${profile[@]}" printenv REGISTRY_AUTH_FILE) == "$scratch/auth.json" ]]
                [[ $("${profile[@]}" printenv XDG_CONFIG_HOME) == "$scratch/config" ]]
                """, Path(tmp))

    def test_system_registry_policy_preserved(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "safe.conf").write_text('credential-helpers = ["containers-auth.json"]\n')
            (root / "unsafe.conf").write_text('credential-helpers = ["secretservice"]\n')
            (root / "quoted.conf").write_text('"credential-helpers" = ["pass"]\n')
            self.shell("registry_helpers_safe safe.conf; ! registry_helpers_safe unsafe.conf; "
                       "! registry_helpers_safe quoted.conf", root)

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
            self.shell("hook_defaults_safe missing.json; ! hook_defaults_safe hook.json; "
                       "mount_defaults_safe empty-mounts; ! mount_defaults_safe implicit-mounts; "
                       "container_defaults_safe safe.conf; ! container_defaults_safe unsafe.conf; "
                       "! container_defaults_safe unsafe-device.conf; "
                       "! container_defaults_safe unsafe-volume.conf; "
                       "! container_defaults_safe dotted.conf; "
                       "! container_defaults_safe dotted-engine.conf; "
                       "! container_defaults_safe inline.conf; "
                       "! container_defaults_safe inline-env.conf; "
                       "! container_defaults_safe unsafe-priv.conf; "
                       "! container_defaults_safe unsafe-ns.conf", root)

    def test_source_ancestor_and_final_symlinks(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "inside").mkdir()
            (root / "inside/regular").write_text("sample")
            (root / "outside").symlink_to(root / "inside", target_is_directory=True)
            (root / "inside/link").symlink_to(root / "inside/regular")
            self.shell(
                "validate_source inside/regular; "
                "! validate_source outside/regular; "
                "! validate_source inside/link; "
                "! validate_source inside/../inside/regular; "
                "! validate_source /etc/passwd; "
                "! validate_source inside/missing",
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
            ! owned_container "$id"
            ! owned_container 'mutable-name'
            ! remove_owned container "$id" yes
            [[ $calls == 0 ]]
            owner=expected
            inspect_rc=1
            ! owned_container "$id"
            ! remove_owned container "$id" yes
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
            ! unused volume existing
            ! unused network existing
            ! owned volume existing
            ! owned network existing
            ! remove_owned volume existing yes
            ! remove_owned network existing yes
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

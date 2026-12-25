#!/usr/bin/env bash
# Build/scan first, then one backend-only zero-peer contained preflight.
set -euo pipefail
umask 077
cd -P -- "$(dirname -- "${BASH_SOURCE[0]}")/../.."
[[ $# == 0 && $(uname -s) == Linux && $(uname -m) == x86_64 && $EUID -ne 0 ]]
[[ ! -L infrastructure && ! -L infrastructure/mobile-lab && ! -L infrastructure/mobile-lab/host-guards.sh ]]
source infrastructure/mobile-lab/host-guards.sh
[[ ! -L infrastructure/mobile-lab/https-channel-guards.sh ]] || exit 1
source infrastructure/mobile-lab/https-channel-guards.sh
validate_source tests/qa/mobile_lab_backend_runtime.sh || exit 1
source tests/qa/mobile_lab_backend_runtime.sh
unset TAR_OPTIONS
die() { printf 'FAIL synthetic backend build: %s\n' "$1" >&2; exit 1; }
[[ -z ${CONTAINER_HOST:-} && -z ${CONTAINER_CONNECTION:-} && -z ${DOCKER_CONTEXT:-} &&
   -z ${BUILDX_BUILDER:-} && -z ${BUILDX_CONFIG:-} && -z ${BUILDKIT_HOST:-} ]] || die 'custom engine selection'
[[ $(command -v podman) == /usr/bin/podman ]] || die 'preinstalled Podman unavailable'
[[ $(dpkg-query -W -f='${db:Status-Status}:${Version}' podman) == 'installed:5.7.0+ds2-3build1' ]] || die 'exact installed engine unavailable'
verification=$(dpkg --verify podman 2>/dev/null) && [[ -z $verification ]] || die 'installed engine verification'
[[ $(env -i "PATH=$PATH" podman --version 2>/dev/null) == 'podman version 5.7.0' ]] || die 'exact engine version'
hook_defaults_safe /usr/share/containers/oci/hooks.d/*.json /etc/containers/oci/hooks.d/*.json || die 'configured OCI hooks'
mount_defaults_safe /usr/share/containers/mounts.conf /etc/containers/mounts.conf || die 'configured mounts'
container_defaults_safe /usr/share/containers/containers.conf /usr/share/containers/containers.conf.d/*.conf /etc/containers/containers.conf /etc/containers/containers.conf.d/*.conf /etc/containers/containers.rootless.conf /etc/containers/containers.rootless.d/*.conf /etc/containers/containers.rootless.d/"$EUID"/*.conf || die 'configured defaults'
registry_helpers_safe /etc/containers/registries.conf /etc/containers/registries.conf.d/*.conf || die 'configured registry helper'
[[ -n ${RUNNER_TEMP:-} && -d $RUNNER_TEMP && ! -L $RUNNER_TEMP ]] || die 'private hosted scratch'
scratch=$(mktemp -d "$RUNNER_TEMP/qa-338-backend.XXXXXXXX")
[[ -d $scratch && ! -L $scratch && $(stat -c '%u:%a' "$scratch") == "$EUID:700" ]] || die 'private scratch ownership'
stamp=$(stat -c '%d:%i:%u:%a' "$scratch")
cli=() image= run= created=no baseline=no
revision=3111fb882d1756338ae4f1092af3bd4f435d7237
netns_snapshot() {
  local dir="/run/user/$EUID/netns"
  if [[ -e $dir || -L $dir ]]; then
    [[ -d $dir && ! -L $dir && $(stat -c '%u' "$dir") == "$EUID" ]] || return 1
    find "$dir" -maxdepth 1 -name 'netns-*' -printf '%f\n' | LC_ALL=C sort
  fi
}
image_owned() {
  local actual observed label source
  [[ $image =~ ^(sha256:)?[0-9a-f]{64}$ ]] || return 1
  observed=$("${cli[@]}" image inspect --format '{{.Id}}|{{index .Labels "io.craftos.mobile-lab.run"}}|{{index .Labels "org.opencontainers.image.revision"}}' "$image" 2>/dev/null) || return 1
  IFS='|' read -r actual label source <<< "$observed" || return 1
  [[ ${actual#sha256:} == "${image#sha256:}" && $label == "$run" && $source == "$revision" && $observed != *$'\n'* ]]
}
image_absent() {
  local rc
  if "${cli[@]}" image exists "$image" >/dev/null 2>&1; then return 1; else rc=$?; fi
  [[ $rc == 1 ]]
}
cleanup() {
  local rc=$? clean=0 remaining i
  trap - EXIT
  trap '' INT TERM HUP
  set +e
  if [[ ${#cli[@]} -gt 0 ]]; then
    backend_cleanup || clean=1
    if [[ $created == yes ]]; then
      image_owned && "${cli[@]}" image rm --no-prune "$image" >"$scratch/image-cleanup.log" 2>&1 && image_absent || clean=1
    fi
    if [[ -n $run ]]; then
      remaining=$("${cli[@]}" image ls --filter "label=io.craftos.mobile-lab.run=$run" --format '{{.ID}}' 2>/dev/null) && [[ -z $remaining ]] || clean=1
      remaining=$("${cli[@]}" ps -a --filter "label=io.craftos.mobile-lab.run=$run" --format '{{.ID}}' 2>/dev/null) && [[ -z $remaining ]] || clean=1
      remaining=$("${cli[@]}" volume ls --filter "label=io.craftos.mobile-lab.run=$run" --format '{{.Name}}' 2>/dev/null) && [[ -z $remaining ]] || clean=1
    fi
    if [[ $baseline == yes ]]; then
      for i in {0..10}; do
        if netns_snapshot >"$scratch/netns-after" && cmp -s "$scratch/netns-before" "$scratch/netns-after"; then break; fi
        [[ $i == 10 ]] || sleep 1
      done
      cmp -s "$scratch/netns-before" "$scratch/netns-after" || clean=1
    fi
  fi
  if [[ -d $scratch && ! -L $scratch && $(stat -c '%d:%i:%u:%a' "$scratch") == "$stamp" ]]; then
    rm -rf -- "$scratch" >/dev/null 2>&1 || clean=1
    [[ ! -e $scratch && ! -L $scratch ]] || clean=1
  else clean=1; fi
  if [[ $clean == 0 && $baseline == yes ]]; then printf '%s\n' 'PASS owned build cleanup and namespace baseline';
  elif [[ $clean == 0 ]]; then printf '%s\n' 'Cleanup passed; namespace baseline not established';
  else printf '%s\n' 'FAIL scoped build cleanup'; rc=1; fi
  exit "$rc"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM HUP
step() {
  local stage=$1
  shift
  if "$@" >"$scratch/$stage.log" 2>&1; then printf 'PASS %s\n' "$stage"; else printf 'FAIL %s\n' "$stage"; return 1; fi
}
make_profile
cli=("${profile[@]}" podman --remote=false)
[[ $("${cli[@]}" info --format '{{.Host.Security.Rootless}}' 2>/dev/null) == true ]] || die 'rootless engine unavailable'
netns_snapshot >"$scratch/netns-before" || die 'namespace baseline unavailable'
baseline=yes
run="craftos-mobile-qa-$(od -An -N16 -tx1 /dev/urandom | tr -d ' \n')"
[[ $run =~ ^craftos-mobile-qa-[a-f0-9]{32}$ ]] || die 'run identity'
printf '%s\n' 'PASS existing rootless Podman 5.7.0/private profile'
# Standalone project, no normal Host, package references, or production artifacts.
mkdir "$scratch/project" "$scratch/dotnet-home" "$scratch/nuget" "$scratch/tmp" "$scratch/context" "$scratch/publish"
export TMPDIR="$scratch/tmp" DOTNET_CLI_HOME="$scratch/dotnet-home"
export NUGET_PACKAGES="$scratch/nuget" NUGET_HTTP_CACHE_PATH="$scratch/nuget-http"
export NUGET_PLUGINS_CACHE_PATH="$scratch/nuget-plugins" DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
project=CraftOS.MobileLab.HttpsProbe.csproj
qa=tests/qa/mobile_lab_https_backend
for file in "$qa/$project" "$qa/Program.cs" "$qa/packages.lock.json" global.json Directory.Build.props; do
  validate_source "$file" || die 'invalid standalone source path'
done
cp -- "$qa/$project" "$qa/Program.cs" "$qa/packages.lock.json" "$scratch/project/"
cp -- global.json Directory.Build.props "$scratch/"
(
  cd "$scratch/project"
  export HOME="$scratch/dotnet-home"
  [[ $(dotnet --version) == 10.0.405 ]] || exit 1
  step locked-package-free-restore dotnet restore "$project" --locked-mode -p:NuGetAudit=true -p:NuGetAuditMode=all -warnaserror:NU1900,NU1901,NU1902,NU1903,NU1904,NU1905 || exit 1
  cmp -s -- packages.lock.json "$GITHUB_WORKSPACE/$qa/packages.lock.json" || exit 1
  if ! step zero-external-packages /usr/bin/python3 -I -B - <<'PY'
import json, pathlib
lock=json.loads(pathlib.Path("packages.lock.json").read_text())
assert lock=={"version":1,"dependencies":{"net10.0":{}}}
assets=json.loads(pathlib.Path("obj/project.assets.json").read_text())
assert assets["targets"]=={"net10.0":{}} and assets["libraries"]=={}
assert "Microsoft.AspNetCore.App" in assets["project"]["frameworks"]["net10.0"]["frameworkReferences"]
assert not assets["project"]["frameworks"]["net10.0"].get("downloadDependencies")
PY
  then exit 1; fi
  audit() {
    dotnet package list --project "$project" --include-transitive --vulnerable --format json --output-version 1 --no-restore >"$scratch/nuget-audit.json" || return 1
    /usr/bin/python3 -I -B "$GITHUB_WORKSPACE/tools/nuget_audit.py" <"$scratch/nuget-audit.json"
  }
  step transitive-audit audit || exit 1
  step standalone-release-publish dotnet publish "$project" --configuration Release --no-restore --self-contained false -p:UseAppHost=false --output "$scratch/publish" || exit 1
) || die 'standalone locked publish'
validator="$GITHUB_WORKSPACE/tests/qa/mobile_lab_backend_build.py"
step producer-stage /usr/bin/python3 -I -B "$validator" stage "$scratch" || die 'exact context stage'
# Public pinned base artifact acquisition and official distro packages happen
# only in the image build, before any private identity exists. No runtime
# container is created or started before all scan gates, no inherited auth/proxy/config.
base=docker.io/library/ubuntu@sha256:2cdbdced2e493da98397988c0b9d4da21e8d4e4294a9bda51ee17d2df95e246a
runtime=mcr.microsoft.com/dotnet/aspnet@sha256:a3d371612b0bae49b72f9d625332a439fc739366ac56a0a7702fc09591a13ac2
step pinned-noble-pull "${cli[@]}" pull --quiet "$base" || die 'pinned Noble acquisition'
step pinned-aspnet-pull "${cli[@]}" pull --quiet "$runtime" || die 'pinned ASP.NET acquisition'
step prebuild-producer-digests /usr/bin/python3 -I -B "$validator" verify-stage "$scratch" || die 'context identity changed'
step inert-image-build "${cli[@]}" build --pull=never --layers=false --http-proxy=false --authfile "$scratch/auth.json" \
  --label "io.craftos.mobile-lab.run=$run" --label "org.opencontainers.image.revision=$revision" \
  --iidfile "$scratch/image-id" --file "$scratch/context/Containerfile" "$scratch/context" || die 'inert image build'
image=$(cat "$scratch/image-id")
image_owned || die 'exact image ownership'
created=yes
# The reviewed image recipe emits this exact marker only after dpkg has
# verified both installed official shadow package versions. The actual
# scanner still independently gates all Ubuntu/.NET package findings.
[[ $(grep -Fxc 'QA pinned Noble shadow packages verified' "$scratch/inert-image-build.log" || true) == 1 ]] || die 'patched shadow package evidence'
printf '%s\n' 'PASS exact fixed Noble login/passwd versions'
# Guard actual OCI image config without starting/creating any container.
metadata=$("${cli[@]}" image inspect --format '{{.Config.User}}|{{json .Config.Entrypoint}}|{{json .Config.Cmd}}|{{json .Config.ExposedPorts}}|{{json .Config.Volumes}}' "$image" 2>/dev/null) || die 'image metadata unavailable'
IFS='|' read -r user entry cmd ports volumes <<< "$metadata"
[[ $metadata != *$'\n'* && $user == 1654:1654 && $entry == '["/usr/bin/sleep","3600"]' &&
   ( $cmd == null || $cmd == '[]' ) &&
   ( $ports == null || $ports == '{}' ) && ( $volumes == null || $volumes == '{}' ) ]] || die 'inert image metadata'
printf '%s\n' 'PASS exact own nonroot inert image metadata'
step own-oci-save "${cli[@]}" save --format oci-archive --output "$scratch/backend.oci.tar" "$image" || die 'own OCI save'
step own-oci-digest-chain /usr/bin/python3 -I -B "$validator" verify-oci "$scratch" "$image" "$run" || die 'own OCI identity'
archive_digest=$(sha256sum -- "$scratch/backend.oci.tar")
step pinned-trivy bash tools/ci_install.sh trivy "$scratch/bin" || die 'pinned scan tool unavailable'
if ! step own-backend-security-scan env "PATH=$scratch/bin:$PATH" bash tools/ci_scan.sh backend "$scratch/reports" "$scratch/backend.oci.tar"; then
  # The exact scanner above is invoked once, unchanged. Only bounded
  # category/public advisory diagnostics escape the private build log.
  /usr/bin/python3 -I -B "$GITHUB_WORKSPACE/tests/qa/mobile_lab_backend_scan_diagnostic.py" "$scratch" ||
    printf '%s\n' 'DIAG scan diagnostic unavailable'
  die 'own backend security gate'
fi
[[ $(sha256sum -- "$scratch/backend.oci.tar") == "$archive_digest" ]] && image_owned || die 'archive or image identity changed'
step final-producer-digests /usr/bin/python3 -I -B "$validator" verify-stage "$scratch" || die 'context identity changed'
printf '%s\n' 'PASS synthetic backend build/scan before any runtime or CA'
backend_runtime || die 'backend-only contained runtime preflight'
printf '%s\n' 'PASS backend-only preflight; no external client, CA export or emulator channel'

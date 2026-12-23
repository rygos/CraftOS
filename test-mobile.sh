#!/usr/bin/env bash
# Disposable, offline-only Android lab. No SDK or emulator installed on host.
set -euo pipefail
cd -- "$(dirname -- "${BASH_SOURCE[0]}")"
engine= port=6080 accept=no
die() { printf 'Mobile Testlabor: %s\n' "$*" >&2; exit 1; }
usage() {
  printf '%s\n' 'Usage: ./test-mobile.sh [--engine docker|podman] [--port 6080] [--accept-android-sdk-license]' 'Linux x86_64, local container engine and accessible /dev/kvm required. Ctrl+C removes the disposable lab.'
}
while (($#)); do
  case "$1" in
    --engine) [[ $# -ge 2 && $2 =~ ^(docker|podman)$ ]] || die 'invalid engine'; engine=$2; shift 2 ;;
    --port) [[ $# -ge 2 && $2 =~ ^[1-9][0-9]{0,4}$ && $2 -ge 1024 && $2 -le 65535 ]] || die 'invalid port'; port=$2; shift 2 ;;
    --accept-android-sdk-license) accept=yes; shift ;;
    --help|-h) usage; exit 0 ;;
    *) die "unknown option: $1" ;;
  esac
done
[[ $(uname -s) == Linux && $(uname -m) == x86_64 ]] || die 'Linux x86_64 required'
[[ -c /dev/kvm && -r /dev/kvm && -w /dev/kvm ]] || die 'local KVM device must be readable and writable; enable CPU virtualization and ask your administrator for normal KVM access'
if [[ -z $engine ]]; then
  if command -v podman >/dev/null; then engine=podman; elif command -v docker >/dev/null; then engine=docker; else die 'install Docker or Podman'; fi
fi
command -v "$engine" >/dev/null || die 'container engine unavailable'
cli=("$engine")
user_args=()
device_args=(--device /dev/kvm:/dev/kvm:rw)
if [[ $engine == docker ]]; then
  endpoint=${DOCKER_HOST:-$(docker context inspect --format '{{.Endpoints.docker.Host}}')}
  [[ $endpoint == unix://* ]] || die 'local Unix-socket Docker required'
  version=$(docker version --format '{{.Server.Version}}')
  [[ ${version%%.*} =~ ^[0-9]+$ && ${version%%.*} -ge 28 ]] || die 'Docker server 28+ required for localhost publishing'
  device_args+=(--group-add "$(stat -c %g /dev/kvm)")
else
  cli+=(--remote=false)
  if [[ $( "${cli[@]}" info --format '{{.Host.Security.Rootless}}') == true ]]; then
    user_args+=(--userns=keep-id:uid=1654,gid=1654)
    device_args+=(--group-add keep-groups)
  else
    device_args+=(--group-add "$(stat -c %g /dev/kvm)")
  fi
fi
if [[ $accept != yes ]]; then
  printf '%s\n' 'Android SDK terms: https://developer.android.com/studio/terms'
  [[ -t 0 ]] || die 'review the SDK terms, then use --accept-android-sdk-license'
  read -r -p 'Accept Android SDK terms for this local image build? [yes/no] ' accept
  [[ $accept == yes ]] || die 'SDK terms not accepted'
fi
scratch=$(mktemp -d)
run="craftos-mobile-${scratch##*.}"
[[ $run =~ ^craftos-mobile-[A-Za-z0-9]+$ ]] || die 'invalid run identifier'
label="io.craftos.mobile-lab.run=$run"
emulator="$run-emulator"
viewer="$run-viewer"
volume="$run-view"
network="$run-network"
created_volume=no created_network=no
safe=(--cap-drop ALL --security-opt no-new-privileges)
cleanup() {
  rc=$?
  trap - EXIT INT TERM
  set +e
  for name in "$viewer" "$emulator"; do
    if [[ $( "${cli[@]}" container inspect --format '{{index .Config.Labels "io.craftos.mobile-lab.run"}}' "$name" 2>/dev/null) == "$run" ]]; then "${cli[@]}" rm -f "$name" >/dev/null; fi
  done
  [[ $created_network != yes ]] || "${cli[@]}" network rm "$network" >/dev/null
  [[ $created_volume != yes ]] || "${cli[@]}" volume rm "$volume" >/dev/null
  rm -rf -- "$scratch"
  exit "$rc"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
base=docker.io/library/ubuntu@sha256:2cdbdced2e493da98397988c0b9d4da21e8d4e4294a9bda51ee17d2df95e246a
"${cli[@]}" run --rm --network none "${safe[@]}" "${user_args[@]}" "${device_args[@]}" --user 1654:1654 "$base" bash -ec 'exec 9<>/dev/kvm' || die 'KVM access inside container failed; normal access and supported container runtime required'
# Strict source allowlist; never send host configuration, local.properties, keys or other project files.
context() {
  {
    printf '%s\0' infrastructure/mobile-lab/{Containerfile,sdk.lock,install-sdk.sh,run-emulator.sh} tools/ci_install.sh tests/integration/mobile_sqlcipher_bundle.py apps/mobile/{.metadata,pubspec.yaml,pubspec.lock,NOTICES,analysis_options.yaml} apps/mobile/android/{build.gradle.kts,settings.gradle.kts,gradle.properties,gradle/wrapper/gradle-wrapper.properties,app/build.gradle.kts}
    find apps/mobile/lib -type f -name '*.dart' -print0
    find apps/mobile/android/app/src -type f \( -name '*.kt' -o -name '*.xml' -o -name '*.png' -o -name '*.webp' \) -print0
  } | tar --null -T - -cf -
}
for target in viewer emulator; do
  context | "${cli[@]}" build --target "$target" --build-arg ACCEPT_ANDROID_SDK_LICENSE=yes --iidfile "$scratch/$target" -f infrastructure/mobile-lab/Containerfile -
done
viewer_image=$(cat "$scratch/viewer")
emulator_image=$(cat "$scratch/emulator")
"${cli[@]}" volume create --label "$label" "$volume" >/dev/null; created_volume=yes
"${cli[@]}" network create --internal --label "$label" "$network" >/dev/null; created_network=yes
volume_rw="$volume:/view"
if [[ $engine == podman && ${#user_args[@]} -gt 0 ]]; then
  volume_rw+=:U
else
  "${cli[@]}" run --rm --network none --cap-drop ALL --cap-add CHOWN --security-opt no-new-privileges --user 0:0 -v "$volume_rw" --entrypoint bash "$viewer_image" -ec 'chown 0:0 /view; chmod 0700 /view; chown 1654:1654 /view'
fi
"${cli[@]}" run -d --name "$emulator" --label "$label" --network none "${safe[@]}" "${user_args[@]}" "${device_args[@]}" --user 1654:1654 -v "$volume_rw" "$emulator_image" >/dev/null
"${cli[@]}" run -d --name "$viewer" --label "$label" --network "$network" "${safe[@]}" "${user_args[@]}" --user 1654:1654 -v "$volume:/view:ro" -p "127.0.0.1:$port:6080" "$viewer_image" >/dev/null
running() { [[ $( "${cli[@]}" container inspect --format '{{.State.Running}}' "$1" 2>/dev/null) == true ]]; }
for i in {1..360}; do
  running "$emulator" && running "$viewer" || { "${cli[@]}" logs --tail 50 "$emulator" >&2; die 'emulator or viewer stopped'; }
  if "${cli[@]}" exec "$emulator" test -f /home/mobile/app-ready; then break; fi
  sleep 2
done
"${cli[@]}" exec "$emulator" test -f /home/mobile/app-ready || die 'emulator boot timeout'
printf '\nBrowser: http://127.0.0.1:%s/vnc.html?autoconnect=1&resize=scale\nOne-time local VNC password: ' "$port"
"${cli[@]}" exec "$emulator" cat /home/mobile/view-password
printf 'Ctrl+C stops and removes this lab. The app is intentionally offline.\n'
while running "$emulator" && running "$viewer"; do sleep 2; done
die 'mobile lab ended unexpectedly'

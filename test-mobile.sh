#!/usr/bin/env bash
# Disposable, offline-only Android lab. No SDK or emulator installed on host.
set -euo pipefail
cd -P -- "$(dirname -- "${BASH_SOURCE[0]}")"
[[ ! -L infrastructure && ! -L infrastructure/mobile-lab && ! -L infrastructure/mobile-lab/host-guards.sh ]] || { echo "Mobile Testlabor: symlink in source path" >&2; exit 1; }
source infrastructure/mobile-lab/host-guards.sh
unset TAR_OPTIONS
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
# Reject conflicting explicit remote selections before any source is packaged.
[[ -z ${DOCKER_CONTEXT:-} && -z ${BUILDX_BUILDER:-} && -z ${BUILDX_CONFIG:-} && -z ${BUILDKIT_HOST:-} ]] || die 'unset custom Docker context/builder selection'
if [[ -n ${DOCKER_HOST:-} ]]; then
  [[ $DOCKER_HOST == "unix:///run/user/$EUID/docker.sock" || $DOCKER_HOST == unix:///var/run/docker.sock ]] || die 'only known local Docker sockets are supported'
fi
[[ -c /dev/kvm && -r /dev/kvm && -w /dev/kvm ]] || die 'local KVM device must be readable and writable; enable CPU virtualization and ask your administrator for normal KVM access'
podman_supported() {
  local version
  version=$(env -i "PATH=$PATH" podman --version 2>/dev/null) || return 1
  supported_podman_version "$version"
}
if [[ -z $engine ]]; then
  if command -v podman >/dev/null && podman_supported; then engine=podman
  elif command -v docker >/dev/null; then engine=docker
  elif command -v podman >/dev/null; then engine=podman
  else die 'install Docker or Podman'
  fi
fi
command -v "$engine" >/dev/null || die 'container engine unavailable'
if [[ $engine == podman ]] && ! podman_supported; then
  die 'rootless Podman 5.7.0 or newer required for verified namespace cleanup; use supported Docker with --engine docker if available'
fi
if [[ $accept != yes ]]; then
  printf '%s\n' 'Android SDK terms: https://developer.android.com/studio/terms'
  [[ -t 0 ]] || die 'review the SDK terms, then use --accept-android-sdk-license'
  read -r -p 'Accept Android SDK terms for this local image build? [yes/no] ' accept
  [[ $accept == yes ]] || die 'SDK terms not accepted'
fi
umask 077
scratch=$(mktemp -d /tmp/craftos-mobile.XXXXXXXXXX)
run="craftos-mobile-${scratch##*.}"
run=${run,,}
emulator="$run-emulator"
viewer="$run-viewer"
volume="$run-view"
network="$run-network"
label="io.craftos.mobile-lab.run=$run"
cli=()
created_volume=no created_network=no created_emulator=no created_viewer=no
emulator_id= viewer_id=
user_args=()
device_args=(--device /dev/kvm:/dev/kvm:rw)
safe=(--cap-drop ALL --security-opt no-new-privileges)
cleanup() {
  rc=$?
  trap - EXIT
  trap '' INT TERM HUP
  set +e
  if ((${#cli[@]})); then
    remove_owned container "$viewer_id" "$created_viewer" || rc=1
    remove_owned container "$emulator_id" "$created_emulator" || rc=1
    remove_owned network "$network" "$created_network" || rc=1
    remove_owned volume "$volume" "$created_volume" || rc=1
  fi
  rm -rf -- "${scratch:?}"
  exit "$rc"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM HUP
make_profile
build=(build)
network_args=(--driver bridge --internal)
if [[ $engine == docker ]]; then
  endpoint=
  for socket in "/run/user/$EUID/docker.sock" /var/run/docker.sock; do
    [[ -S $socket ]] || continue
    [[ -z ${DOCKER_HOST:-} || $DOCKER_HOST == "unix://$socket" ]] || continue
    endpoint="unix://$socket"; break
  done
  [[ -n $endpoint ]] || die 'local Unix-socket Docker required'
  cli=("${profile[@]}" docker --host "$endpoint")
  version=$("${cli[@]}" version --format '{{.Server.Version}}')
  [[ ${version%%.*} =~ ^[0-9]+$ && ${version%%.*} -ge 28 ]] || die 'Docker server 28+ required for localhost publishing'
  [[ $("${cli[@]}" buildx inspect default | awk '$1 == "Driver:" {print $2}') == docker ]] || die 'local Docker buildx driver required'
  build=(buildx build --builder default --load)
  # Docker does not publish ports on internal networks. Only the cap-free
  # viewer joins this dedicated bridge; the guest remains network none.
  network_args=(--driver bridge --opt com.docker.network.bridge.host_binding_ipv4=127.0.0.1
                --opt com.docker.network.bridge.gateway_mode_ipv4=nat --ipv6=false
                --opt com.docker.network.bridge.enable_icc=false
                --opt com.docker.network.bridge.enable_ip_masquerade=false)
  device_args+=(--group-add "$(stat -c %g /dev/kvm)")
else
  hook_defaults_safe /usr/share/containers/oci/hooks.d/*.json /etc/containers/oci/hooks.d/*.json || die 'configured default OCI hooks are unsupported'
  mount_defaults_safe /usr/share/containers/mounts.conf /etc/containers/mounts.conf || die 'configured automatic host mounts are unsupported'
  container_defaults_safe /usr/share/containers/containers.conf /usr/share/containers/containers.conf.d/*.conf /etc/containers/containers.conf /etc/containers/containers.conf.d/*.conf /etc/containers/containers.rootless.conf /etc/containers/containers.rootless.d/*.conf /etc/containers/containers.rootless.d/"$EUID"/*.conf || die 'configured automatic devices, mounts, environment, hooks or nonprivate namespaces are unsupported'
  registry_helpers_safe /etc/containers/registries.conf /etc/containers/registries.conf.d/*.conf || die 'external or unsupported system registry credential helper; lab refuses to continue'
  cli=("${profile[@]}" podman --remote=false)
  build+=(--http-proxy=false --authfile "$scratch/auth.json")
  safe+=(--http-proxy=false --env-host=false --privileged=false --pid=private --ipc=private --uts=private --cgroupns=private --authfile "$scratch/auth.json")
  [[ $( "${cli[@]}" info --format '{{.Host.Security.Rootless}}') == true ]] || die 'rootless Podman required'
  user_args+=(--userns=keep-id:uid=1654,gid=1654)
  device_args+=(--group-add keep-groups)
fi
base=docker.io/library/ubuntu@sha256:2cdbdced2e493da98397988c0b9d4da21e8d4e4294a9bda51ee17d2df95e246a
"${cli[@]}" run --rm --network none "${safe[@]}" "${user_args[@]}" "${device_args[@]}" --user 1654:1654 "$base" bash -ec 'exec 9<>/dev/kvm' || die 'KVM access inside container failed; normal access and supported container runtime required'
# Strict source allowlist; never send host configuration, local.properties, keys or other project files.
context() {
  {
    printf '%s\0' infrastructure/mobile-lab/{Containerfile,sdk.lock,sdk-metadata.json,sdk_metadata.py,install-sdk.sh,run-emulator.sh,viewer.py} tools/ci_install.sh tests/integration/mobile_sqlcipher_bundle.py apps/mobile/{.metadata,pubspec.yaml,pubspec.lock,NOTICES,analysis_options.yaml} apps/mobile/android/{build.gradle.kts,settings.gradle.kts,gradle.properties,gradle/wrapper/gradle-wrapper.properties,app/build.gradle.kts}
    find apps/mobile/lib -type f -name '*.dart' -print0
    find apps/mobile/android/app/src -type f \( -name '*.kt' -o -name '*.xml' -o -name '*.png' -o -name '*.webp' \) -print0
  }
}
context > "$scratch/source-list"
while IFS= read -r -d '' path; do
  validate_source "$path" || die 'source path is missing, nonregular, or contains a symlink'
done < "$scratch/source-list"
tar --no-recursion --null -T "$scratch/source-list" -cf "$scratch/context.tar"
"${cli[@]}" "${build[@]}" --target viewer --build-arg ACCEPT_ANDROID_SDK_LICENSE=yes --iidfile "$scratch/viewer" -f infrastructure/mobile-lab/Containerfile - < "$scratch/context.tar"
viewer_image=$(cat "$scratch/viewer")
# Check the actual engine/kernel before downloading or building the large SDK.
"${cli[@]}" run --rm --network none "${safe[@]}" "${user_args[@]}" --user 1654:1654 "$viewer_image" --preflight ||
  die 'viewer isolation requires Linux 6.7+ with Landlock ABI >=4 enabled and allowed by the engine; no fallback'
"${cli[@]}" "${build[@]}" --target emulator --build-arg ACCEPT_ANDROID_SDK_LICENSE=yes --iidfile "$scratch/emulator" -f infrastructure/mobile-lab/Containerfile - < "$scratch/context.tar"
emulator_image=$(cat "$scratch/emulator")
for resource in "$emulator" "$viewer"; do
  unused container "$resource" || die 'container name collision'
done
unused volume "$volume" || die 'volume name collision'
unused network "$network" || die 'network name collision'
"${cli[@]}" volume create --label "$label" "$volume" >/dev/null
owned volume "$volume" || die 'volume ownership verification failed'
created_volume=yes
"${cli[@]}" network create "${network_args[@]}" --label "$label" "$network" >/dev/null
owned network "$network" || die 'network ownership verification failed'
created_network=yes
owned volume "$volume" && owned network "$network" || die 'resource ownership changed'
volume_rw="$volume:/view"
if [[ $engine == podman && ${#user_args[@]} -gt 0 ]]; then
  volume_rw+=:U
else
  "${cli[@]}" run --rm --network none --cap-drop ALL --cap-add CHOWN --security-opt no-new-privileges --user 0:0 -v "$volume_rw" --entrypoint bash "$viewer_image" -ec 'chown 0:0 /view; chmod 0700 /view; chown 1654:1654 /view'
fi
emulator_id=$("${cli[@]}" run -d --name "$emulator" --label "$label" --network none "${safe[@]}" "${user_args[@]}" "${device_args[@]}" --user 1654:1654 -v "$volume_rw" "$emulator_image")
owned_container "$emulator_id" || die 'emulator ownership verification failed'
created_emulator=yes
owned_container "$emulator_id" && owned volume "$volume" && owned network "$network" || die 'resource ownership changed'
viewer_id=$("${cli[@]}" run -d --name "$viewer" --label "$label" --network "$network" "${safe[@]}" "${user_args[@]}" --user 1654:1654 -v "$volume:/view:ro" -p "127.0.0.1:$port:6080" "$viewer_image")
owned_container "$viewer_id" || die 'viewer ownership verification failed'
created_viewer=yes
running() {
  local state
  owned_container "$1" || return 1
  state=$("${cli[@]}" container inspect --format '{{.State.Running}}' "$1" 2>/dev/null) || return 1
  [[ $state == true ]]
}
for i in {1..360}; do
  if ! running "$emulator_id"; then report_owned_failure "$emulator_id" emulator; die 'emulator stopped, or ownership changed'; fi
  if ! running "$viewer_id"; then report_owned_failure "$viewer_id" viewer; die 'viewer stopped, or ownership changed'; fi
  if "${cli[@]}" exec "$emulator_id" test -f /home/mobile/app-ready; then break; fi
  sleep 2
done
if ! owned_container "$emulator_id" || ! "${cli[@]}" exec "$emulator_id" test -f /home/mobile/app-ready; then
  report_owned_failure "$emulator_id" emulator
  die 'emulator boot timeout'
fi
host_viewer_ready() {
  timeout 5 bash -ec '
    exec 3<>"/dev/tcp/127.0.0.1/$1"
    printf "GET /vnc.html HTTP/1.0\r\nHost: localhost\r\n\r\n" >&3
    IFS= read -r status <&3
    [[ $status == HTTP/*" 200 "* ]]
  ' bash "$port"
}
for i in {1..15}; do
  if ! running "$viewer_id"; then report_owned_failure "$viewer_id" viewer; die 'viewer stopped, or ownership changed'; fi
  if owned_container "$viewer_id" && "${cli[@]}" exec "$viewer_id" test -f /home/mobile/viewer-ready && verify_viewer_ports "$viewer_id" "$emulator_id" "$port" && host_viewer_ready; then break; fi
  sleep 1
done
owned_container "$viewer_id" && "${cli[@]}" exec "$viewer_id" test -f /home/mobile/viewer-ready &&
  verify_viewer_ports "$viewer_id" "$emulator_id" "$port" && host_viewer_ready || die 'viewer filter or exact loopback HTTP publication could not be verified'
printf '\nBrowser: http://127.0.0.1:%s/vnc.html?autoconnect=1&resize=scale\nOne-time local VNC password: ' "$port"
owned_container "$emulator_id" || die 'emulator ownership changed'
"${cli[@]}" exec "$emulator_id" cat /home/mobile/view-password
printf 'Ctrl+C stops and removes this lab. The app is intentionally offline.\n'
while running "$emulator_id" && running "$viewer_id"; do sleep 2; done
if ! running "$emulator_id"; then report_owned_failure "$emulator_id" emulator; fi
if ! running "$viewer_id"; then report_owned_failure "$viewer_id" viewer; fi
die 'mobile lab ended unexpectedly'

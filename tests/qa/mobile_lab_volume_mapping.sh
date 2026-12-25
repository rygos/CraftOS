#!/usr/bin/env bash
# Independent #338 CI-only inert volume metadata preflight. No KVM, ADB,
# sockets/listeners, app, backend, root helper, permission or trust changes.
set -euo pipefail
umask 077
cd -P -- "$(dirname -- "${BASH_SOURCE[0]}")/../.."
[[ $# == 0 && $(uname -s) == Linux && $(uname -m) == x86_64 && $EUID -ne 0 ]]
[[ ! -L infrastructure && ! -L infrastructure/mobile-lab && ! -L infrastructure/mobile-lab/host-guards.sh && ! -L infrastructure/mobile-lab/https-channel-guards.sh ]]
source infrastructure/mobile-lab/host-guards.sh
source infrastructure/mobile-lab/https-channel-guards.sh
unset TAR_OPTIONS
die() { printf 'FAIL inert volume preflight: %s\n' "$1" >&2; exit 1; }
[[ -z ${DOCKER_CONTEXT:-} && -z ${BUILDX_BUILDER:-} && -z ${BUILDX_CONFIG:-} && -z ${BUILDKIT_HOST:-} &&
   -z ${CONTAINER_HOST:-} && -z ${CONTAINER_CONNECTION:-} ]] || die 'custom engine selection'
command -v podman >/dev/null || die 'already-present supported engine required'
version=$(env -i "PATH=$PATH" podman --version 2>/dev/null) || die 'engine version unavailable'
# Exact already-present runner version proved by prior #384 hosted QA.
[[ $version == 'podman version 5.7.0' ]] && supported_podman_version "$version" || die 'Podman 5.7.0 required'
# Reuse the unchanged existing host configuration guards. Never alter them.
hook_defaults_safe /usr/share/containers/oci/hooks.d/*.json /etc/containers/oci/hooks.d/*.json || die 'configured OCI hooks'
mount_defaults_safe /usr/share/containers/mounts.conf /etc/containers/mounts.conf || die 'configured automatic host mounts'
container_defaults_safe /usr/share/containers/containers.conf /usr/share/containers/containers.conf.d/*.conf /etc/containers/containers.conf /etc/containers/containers.conf.d/*.conf /etc/containers/containers.rootless.conf /etc/containers/containers.rootless.d/*.conf /etc/containers/containers.rootless.d/"$EUID"/*.conf || die 'configured defaults'
registry_helpers_safe /etc/containers/registries.conf /etc/containers/registries.conf.d/*.conf || die 'unsupported registry helper'
[[ -n ${RUNNER_TEMP:-} && -d $RUNNER_TEMP && ! -L $RUNNER_TEMP ]] || die 'private hosted scratch unavailable'
scratch=$(mktemp -d "$RUNNER_TEMP/qa-338-volume.XXXXXXXX")
[[ -d $scratch && ! -L $scratch && $(stat -c '%u:%a' "$scratch") == "$EUID:700" ]] || die 'private scratch ownership'
scratch_stamp=$(stat -c '%d:%i:%u:%a' "$scratch")
cli=()
run= volume= image= rw_id= ro_id= qa_channel_volume_identity=
created_volume=no created_image=no baseline=
base=docker.io/library/ubuntu@sha256:2cdbdced2e493da98397988c0b9d4da21e8d4e4294a9bda51ee17d2df95e246a
netns_snapshot() {
  local dir="/run/user/$EUID/netns"
  if [[ -e $dir || -L $dir ]]; then
    [[ -d $dir && ! -L $dir && $(stat -c '%u' "$dir") == "$EUID" ]] || return 1
    find "$dir" -maxdepth 1 -name 'netns-*' -printf '%f\n' | LC_ALL=C sort
  fi
}
# Podman exists distinguishes absent (1) from engine failure (other).
absent() {
  local rc
  if "${cli[@]}" "$1" exists "$2" >/dev/null 2>&1; then return 1; else rc=$?; fi
  [[ $rc == 1 ]]
}
image_owned() {
  local observed
  [[ $image =~ ^(sha256:)?[a-f0-9]{64}$ ]] || return 1
  observed=$("${cli[@]}" image inspect --format '{{.Id}}|{{index .Labels "io.craftos.mobile-lab.run"}}' "$image" 2>/dev/null) || return 1
  local actual=${observed%|*}
  [[ ${actual#sha256:} == "${image#sha256:}" && ${observed##*|} == "$run" && $observed != *$'\n'* ]]
}
remove_container() {
  local id=$1
  [[ -n $id ]] || return 0
  owned_container "$id" || return 1
  remove_owned container "$id" yes >"$scratch/cleanup-container.log" 2>&1 || return 1
  absent container "$id"
}
cleanup() {
  local rc=$? clean=0 now remaining i
  trap - EXIT
  trap '' INT TERM HUP
  set +e
  if [[ ${#cli[@]} -gt 0 ]]; then
    remove_container "$ro_id" || clean=1
    remove_container "$rw_id" || clean=1
    if [[ $created_volume == yes ]]; then
      if [[ $(qa_volume_observation) == "$qa_channel_volume_identity" && -n $qa_channel_volume_identity ]]; then
        remove_owned volume "$volume" yes >"$scratch/cleanup-volume.log" 2>&1 && absent volume "$volume" || clean=1
      else clean=1; fi
    fi
    if [[ $created_image == yes ]]; then
      image_owned && "${cli[@]}" image rm --no-prune "$image" >"$scratch/cleanup-image.log" 2>&1 && absent image "$image" || clean=1
    fi
    if [[ -n $run ]]; then
      remaining=$("${cli[@]}" ps -a --filter "label=io.craftos.mobile-lab.run=$run" --format '{{.ID}}' 2>/dev/null) && [[ -z $remaining ]] || clean=1
      remaining=$("${cli[@]}" volume ls --filter "label=io.craftos.mobile-lab.run=$run" --format '{{.Name}}' 2>/dev/null) && [[ -z $remaining ]] || clean=1
      remaining=$("${cli[@]}" image ls --filter "label=io.craftos.mobile-lab.run=$run" --format '{{.ID}}' 2>/dev/null) && [[ -z $remaining ]] || clean=1
    fi
    if [[ $baseline == yes ]]; then
      for i in {0..10}; do
        if netns_snapshot >"$scratch/netns-after" && cmp -s "$scratch/netns-before" "$scratch/netns-after"; then
          break
        fi
        [[ $i == 10 ]] || sleep 1
      done
      cmp -s "$scratch/netns-before" "$scratch/netns-after" || clean=1
    fi
  fi
  # Only the new exact scratch path. Do not remove any unknown resource or
  # prune shared caches; the pinned public base may remain in runner cache.
  if [[ -d $scratch && ! -L $scratch && $(stat -c '%d:%i:%u:%a' "$scratch") == "$scratch_stamp" ]]; then
    rm -rf -- "$scratch" >/dev/null 2>&1 || clean=1
    [[ ! -e $scratch && ! -L $scratch ]] || clean=1
  else clean=1; fi
  if [[ $clean == 0 && $baseline == yes ]]; then printf '%s\n' 'PASS owned cleanup and namespace baseline';
  elif [[ $clean == 0 ]]; then printf '%s\n' 'Cleanup passed; namespace baseline not established';
  else printf '%s\n' 'FAIL scoped cleanup'; rc=1; fi
  exit "$rc"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM HUP
make_profile
cli=("${profile[@]}" podman --remote=false)
safe=(--cap-drop ALL --security-opt no-new-privileges --http-proxy=false --env-host=false --privileged=false
      --pid=private --ipc=private --uts=private --cgroupns=private --authfile "$scratch/auth.json")
users=(--userns=keep-id:uid=1654,gid=1654 --user 1654:1654)
[[ $("${cli[@]}" info --format '{{.Host.Security.Rootless}}' 2>/dev/null) == true ]] || die 'rootless engine unavailable'
netns_snapshot >"$scratch/netns-before" || die 'namespace baseline unavailable'
baseline=yes
# Generate a fresh 128-bit run identifier using a local standard Linux source.
qa_run_id=$(od -An -N16 -tx1 /dev/urandom | tr -d ' \n')
[[ $qa_run_id =~ ^[0-9a-f]{32}$ ]] || die 'run identity'
run="craftos-mobile-qa-$qa_run_id"
volume="$run-channel"
qa_channel_volume=$volume
label="io.craftos.mobile-lab.run=$run"
for name in "$run-mapping-rw" "$run-mapping-ro"; do absent container "$name" || die 'container collision or engine error'; done
absent volume "$volume" || die 'volume collision or engine error'
printf '%s\n' 'PASS existing rootless Podman 5.7.0 and private host profile'
# The only build context file is the fixed seed recipe; no local host
# configuration, SDK, app, certificate, source tree or credentials.
seed=infrastructure/mobile-lab/VolumeProof.Containerfile
validate_source "$seed" || die 'invalid seed context'
mkdir "$scratch/context"
cp -- "$seed" "$scratch/context/Containerfile"
# Artifact acquisition is separate from network-none build RUN and runtime.
"${cli[@]}" pull --quiet "$base" >"$scratch/base-pull.log" 2>&1 || die 'pinned base acquisition'
"${cli[@]}" build --network none --pull=never --layers=false --http-proxy=false --authfile "$scratch/auth.json" \
  --label "$label" --iidfile "$scratch/image-id" --file "$scratch/context/Containerfile" "$scratch/context" >"$scratch/build.log" 2>&1 || die 'inert seed image build'
image=$(cat "$scratch/image-id")
image_owned || die 'seed image identity'
created_image=yes
printf '%s\n' 'PASS inert UID/GID1654 private seed image'
"${cli[@]}" volume create --label "$label" "$volume" >"$scratch/volume.log" 2>&1 || die 'own volume creation'
qa_channel_volume_identity=$(qa_volume_observation) || die 'own volume identity'
created_volume=yes
volume_same() {
  local observed
  observed=$(qa_volume_observation) && [[ $observed == "$qa_channel_volume_identity" ]]
}
# Capture exact created ID directly and only then start; avoid mutable name
# operations or any unidentified resource cleanup. No supplemental groups.
create_role() {
  local role=$1 mode=$2 id
  volume_same && image_owned || return 1
  id=$("${cli[@]}" create --name "$run-mapping-$role" --label "$label" --network none --pull=never \
      "${safe[@]}" "${users[@]}" --volume "$volume:$qa_channel_path:$mode" "$image" 2>"$scratch/create-$role.log") || return 1
  valid_container_id "$id" && owned_container "$id" || return 1
  printf '%s' "$id"
}
rw_id=$(create_role rw rw) || die 'own RW container creation'
"${cli[@]}" start "$rw_id" >"$scratch/start-rw.log" 2>&1 || die 'own RW start'
ro_id=$(create_role ro ro) || die 'own RO container creation'
[[ $rw_id != "$ro_id" ]] || die 'distinct roles required'
"${cli[@]}" start "$ro_id" >"$scratch/start-ro.log" 2>&1 || die 'own RO start'
# Kernel maps observed through the host /proc entry owned by this exact
# inspected process. A numeric row must map 1654 to this caller's UID/GID.
verify_map() {
  local file=$1 outer=$2
  awk -v inner=1654 -v outer="$outer" '
    NF != 3 || $1 !~ /^[0-9]+$/ || $2 !~ /^[0-9]+$/ || $3 !~ /^[0-9]+$/ || $3+0 < 1 {bad=1;next}
    $1+0<=inner && inner<$1+$3 {count++; if ($2+inner-$1!=outer) bad=1}
    END {if (bad || count!=1) exit 1}
  ' "$file" >/dev/null 2>&1
}
verify_host_mapping() {
  local id=$1 pid before after observed expected_uid="$EUID" expected_gid
  expected_gid=$(id -g) || return 1
  owned_container "$id" || return 1
  pid=$("${cli[@]}" container inspect --format '{{.State.Pid}}' "$id" 2>/dev/null) || return 1
  [[ $pid =~ ^[1-9][0-9]*$ && $pid != 1 && -d /proc/$pid ]] || return 1
  before=$(stat -c '%d:%i:%u:%g' "/proc/$pid" 2>/dev/null) || return 1
  [[ $before == *":$expected_uid:$expected_gid" ]] || return 1
  verify_map "/proc/$pid/uid_map" "$expected_uid" && verify_map "/proc/$pid/gid_map" "$expected_gid" || return 1
  awk -v uid="$expected_uid" -v gid="$expected_gid" '
    /^Uid:/ {u++;if(NF!=5 || $2!=uid || $3!=uid || $4!=uid || $5!=uid) bad=1}
    /^Gid:/ {g++;if(NF!=5 || $2!=gid || $3!=gid || $4!=gid || $5!=gid) bad=1}
    END {if(bad || u!=1 || g!=1) exit 1}
  ' "/proc/$pid/status" >/dev/null 2>&1 || return 1
  after=$(stat -c '%d:%i:%u:%g' "/proc/$pid" 2>/dev/null) || return 1
  observed=$("${cli[@]}" container inspect --format '{{.State.Pid}}' "$id" 2>/dev/null) || return 1
  [[ $before == "$after" && $observed == "$pid" ]] && owned_container "$id"
}
observe_role() {
  local id=$1 role=$2 mode=$3 actual name observed_id actual_image user running net privileged added dropped security bounding effective mounts devices ports expected_rw stamp
  owned_container "$id" && volume_same && image_owned || { echo 'FAIL role identity before observation' >&2; return 1; }
  actual=$("${cli[@]}" container inspect --format '{{.Id}}|{{.Name}}|{{.Image}}|{{.Config.User}}|{{.State.Running}}|{{.HostConfig.NetworkMode}}|{{.HostConfig.Privileged}}|{{json .HostConfig.CapAdd}}|{{json .HostConfig.CapDrop}}|{{json .HostConfig.SecurityOpt}}|{{json .BoundingCaps}}|{{json .EffectiveCaps}}' "$id" 2>/dev/null) || { echo 'FAIL role inspect unavailable' >&2; return 1; }
  [[ ${#actual} -le 4096 && $actual != *$'\n'* ]] || return 1
  IFS='|' read -r observed_id name actual_image user running net privileged added dropped security bounding effective <<< "$actual" || return 1
  # Podman 5.7.0 reports CapDrop as the sorted difference between its
  # configured default bounding capability set and the actual OCI bounding
  # set, not the literal CLI ALL. Accept precisely the pinned upstream
  # default list; a different distro/default set fails closed.
  # Upstream: libpod/container_inspect_linux.go:130-171 and
  # vendor/go.podman.io/common/pkg/config/default.go:100-113 (v5.7.0).
  local expected_drop='["CAP_CHOWN","CAP_DAC_OVERRIDE","CAP_FOWNER","CAP_FSETID","CAP_KILL","CAP_NET_BIND_SERVICE","CAP_SETFCAP","CAP_SETGID","CAP_SETPCAP","CAP_SETUID","CAP_SYS_CHROOT"]'
  local id_ok=0 name_ok=0 image_ok=0 user_ok=0 running_ok=0 net_ok=0 privileged_ok=0
  local added_ok=0 drop_ok=0 security_ok=0 bounding_ok=0 effective_ok=0
  [[ $observed_id == "$id" ]] && id_ok=1
  [[ ${name#/} == "$run-mapping-$role" ]] && name_ok=1
  [[ ${actual_image#sha256:} == "${image#sha256:}" ]] && image_ok=1
  [[ $user == 1654:1654 ]] && user_ok=1
  [[ $running == true ]] && running_ok=1
  [[ $net == none ]] && net_ok=1
  [[ $privileged == false ]] && privileged_ok=1
  [[ $added == null || $added == '[]' ]] && added_ok=1
  [[ $dropped == "$expected_drop" ]] && drop_ok=1
  [[ $security == '["no-new-privileges"]' || $security == '["no-new-privileges=true"]' ]] && security_ok=1
  [[ $bounding == null || $bounding == '[]' ]] && bounding_ok=1
  [[ $effective == null || $effective == '[]' ]] && effective_ok=1
  if [[ "$id_ok$name_ok$image_ok$user_ok$running_ok$net_ok$privileged_ok$added_ok$drop_ok$security_ok$bounding_ok$effective_ok" != 111111111111 ]]; then
    # Fixed flags only; no observed capability names, identities or values.
    printf 'DIAG metadata id=%s name=%s image=%s user=%s running=%s net=%s nonprivileged=%s add-empty=%s drop-exact=%s nnp=%s bounding-empty=%s effective-empty=%s\n' \
      "$id_ok" "$name_ok" "$image_ok" "$user_ok" "$running_ok" "$net_ok" "$privileged_ok" "$added_ok" "$drop_ok" "$security_ok" "$bounding_ok" "$effective_ok" >&2
    echo 'FAIL role exact metadata/capability flags' >&2
    return 1
  fi
  mounts=$("${cli[@]}" container inspect --format '{{range .Mounts}}{{if eq .Type "volume"}}{{printf "%s|%s|%s|%t\n" .Type .Name .Destination .RW}}{{else}}{{printf "%s|%s|%s|%t\n" .Type .Source .Destination .RW}}{{end}}{{end}}' "$id" 2>/dev/null) || return 1
  if [[ $mode == rw ]]; then expected_rw=true; else expected_rw=false; fi
  [[ $mounts == "volume|$volume|$qa_channel_path|$expected_rw" ]] || { echo 'FAIL role exact sole volume metadata' >&2; return 1; }
  devices=$("${cli[@]}" container inspect --format '{{range .HostConfig.Devices}}{{printf "%s|%s|%s\n" .PathOnHost .PathInContainer .CgroupPermissions}}{{end}}' "$id" 2>/dev/null) || return 1
  ports=$("${cli[@]}" port "$id" 2>/dev/null) || return 1
  [[ -z $ports && -z $devices ]] || { echo 'FAIL role unexpected ports or devices' >&2; return 1; }
  verify_host_mapping "$id" || { echo 'FAIL role host kernel UID/GID mapping' >&2; return 1; }
  stamp=$("${cli[@]}" exec --user 1654:1654 "$id" /bin/bash -ec '
    shopt -s nullglob dotglob
    [[ $(id -u):$(id -g) == 1654:1654 ]] || exit 41
    d=/run/craftos-mobile-qa
    [[ -d /run && ! -L /run && -d $d && ! -L $d ]] || exit 42
    [[ $(stat -c "%u:%g:%a" -- "$d") == 1654:1654:700 ]] || exit 43
    entries=("$d"/*)
    [[ ${#entries[@]} == 0 ]] || exit 44
    awk -v mode="$1" '\''
      $5=="/run/craftos-mobile-qa" {
        count++; n=split($6,options,","); if (n<1 || options[1]!=mode) bad=1
      }
      END {if (count!=1 || bad) exit 1}
    '\'' /proc/self/mountinfo || exit 45
    interfaces=(/sys/class/net/*)
    [[ ${#interfaces[@]} == 1 && ${interfaces[0]} == /sys/class/net/lo ]] || exit 46
    for cap in CapEff CapPrm CapBnd CapInh CapAmb; do grep -Eq "^$cap:[[:space:]]+0+$" /proc/1/status || exit 47; done
    grep -Eq "^NoNewPrivs:[[:space:]]+1$" /proc/1/status || exit 47
    for table in tcp tcp6 udp udp6 unix; do
      awk '\''END {if (NR!=1) exit 1}'\'' "/proc/net/$table" || exit 48
    done
    stat -c "%d:%i" -- "$d"
  ' bash "$mode" 2>/dev/null) || {
    case $? in
      41) echo 'FAIL role actual inner UID/GID' >&2 ;;
      42) echo 'FAIL role missing or linked directory' >&2 ;;
      43) echo 'FAIL role actual directory owner/mode' >&2 ;;
      44) echo 'FAIL role initial directory not empty' >&2 ;;
      45) echo 'FAIL role actual mount flags' >&2 ;;
      46) echo 'FAIL role actual network interfaces' >&2 ;;
      47) echo 'FAIL role actual capability/NNP status' >&2 ;;
      48) echo 'FAIL role unexpected kernel socket table' >&2 ;;
      *) echo 'FAIL role bounded observation unavailable' >&2 ;;
    esac
    return 1
  }
  [[ $stamp =~ ^[0-9]+:[0-9]+$ ]] && verify_host_mapping "$id" && volume_same || return 1
  printf '%s' "$stamp"
}
rw=$(observe_role "$rw_id" rw rw) || die 'RW exact mount, owner, mode, namespace or map'
ro=$(observe_role "$ro_id" ro ro) || die 'RO exact mount, owner, mode, namespace or map'
[[ $rw == "$ro" ]] || die 'paired mount directory identity'
[[ $(observe_role "$rw_id" rw rw) == "$rw" && $(observe_role "$ro_id" ro ro) == "$ro" ]] || die 'paired identity changed'
printf '%s\n' 'PASS both actual unprivileged maps and same empty private directory; RW/RO mount flags exact'
printf '%s\n' 'PASS both network-none loopback only, no published ports/devices/socket entries or added capabilities'
printf '%s\n' 'Inert volume metadata proof only; no socket, KVM, ADB, TLS, APK or channel'

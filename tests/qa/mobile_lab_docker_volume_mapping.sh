#!/usr/bin/env bash
# Independent #338 CI-only ordinary local Docker inert volume metadata preflight. No KVM, ADB,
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
[[ $(command -v docker) == /usr/bin/docker ]] || die 'already-present Docker unavailable'
[[ -z ${DOCKER_HOST:-} || $DOCKER_HOST == unix:///var/run/docker.sock ]] || die 'custom Docker endpoint'
endpoint=/var/run/docker.sock
[[ -S $endpoint && ! -L $endpoint && -r $endpoint && -w $endpoint ]] || die 'existing local Docker socket unavailable'
[[ -n ${RUNNER_TEMP:-} && -d $RUNNER_TEMP && ! -L $RUNNER_TEMP ]] || die 'private hosted scratch unavailable'
scratch=$(mktemp -d "$RUNNER_TEMP/qa-338-docker-volume.XXXXXXXX")
[[ -d $scratch && ! -L $scratch && $(stat -c '%u:%a' "$scratch") == "$EUID:700" ]] || die 'private scratch ownership'
scratch_stamp=$(stat -c '%d:%i:%u:%a' "$scratch")
cli=() raw_cli=() daemon_id= socket_stamp=
run= volume= image= rw_id= ro_id= qa_channel_volume_identity=
created_volume=no created_image=no baseline= rw_pid= ro_pid= rw_pid_stamp= ro_pid_stamp=
base=docker.io/library/ubuntu@sha256:2cdbdced2e493da98397988c0b9d4da21e8d4e4294a9bda51ee17d2df95e246a
socket_observation() {
  [[ -S $endpoint && ! -L $endpoint && -r $endpoint && -w $endpoint ]] || return 1
  stat -c '%d:%i:%u:%g:%a' -- "$endpoint"
}
daemon_same() {
  local before after seen
  before=$(socket_observation) && [[ $before == "$socket_stamp" ]] || return 1
  seen=$("${raw_cli[@]}" info --format '{{.ID}}' 2>/dev/null) || return 1
  after=$(socket_observation) || return 1
  [[ $before == "$after" && $seen == "$daemon_id" ]]
}
docker_checked() {
  local status=0
  daemon_same || return 1
  "${raw_cli[@]}" "$@" || status=$?
  daemon_same || return 1
  return "$status"
}
network_snapshot() {
  "${cli[@]}" network ls --no-trunc --format '{{.ID}}' | LC_ALL=C sort
}
# Distinguish successful exact listing from an engine error. No namespace,
# socket permission or other service configuration is changed.
absent() {
  local kind=$1 target=$2 observed rc
  case "$kind" in
    container)
      if [[ $target =~ ^[0-9a-f]{64}$ ]]; then
        observed=$("${cli[@]}" ps -a --no-trunc --format '{{.ID}}' 2>/dev/null) || return 1
      else
        observed=$("${cli[@]}" ps -a --format '{{.Names}}' 2>/dev/null) || return 1
      fi ;;
    volume) observed=$("${cli[@]}" volume ls --format '{{.Name}}' 2>/dev/null) || return 1 ;;
    image) [[ $target =~ ^(sha256:)?[0-9a-f]{64}$ ]] || return 1
      target="sha256:${target#sha256:}"
      observed=$("${cli[@]}" image ls -a --no-trunc --format '{{.ID}}' 2>/dev/null) || return 1 ;;
    *) return 1 ;;
  esac
  if grep -Fxq -- "$target" <<< "$observed"; then return 1; else rc=$?; fi
  [[ $rc == 1 ]]
}
image_owned() {
  local observed
  [[ $image =~ ^(sha256:)?[a-f0-9]{64}$ ]] || return 1
  observed=$("${cli[@]}" image inspect --format '{{.Id}}|{{index .Config.Labels "io.craftos.mobile-lab.run"}}' "$image" 2>/dev/null) || return 1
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
pid_gone() {
  local pid=$1 expected=$2 observed
  [[ -n $pid ]] || return 0
  if [[ -e /proc/$pid ]]; then
    observed=$(stat -c '%d:%i' "/proc/$pid" 2>/dev/null) || return 1
    [[ $observed != "$expected" ]] || return 1
  fi
}
cleanup() {
  local rc=$? clean=0 now remaining i
  trap - EXIT
  trap '' INT TERM HUP
  set +e
  if [[ ${#cli[@]} -gt 0 ]]; then
    remove_container "$ro_id" || clean=1
    remove_container "$rw_id" || clean=1
    pid_gone "$ro_pid" "$ro_pid_stamp" && pid_gone "$rw_pid" "$rw_pid_stamp" || clean=1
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
      remaining=$("${cli[@]}" image ls -a --filter "label=io.craftos.mobile-lab.run=$run" --format '{{.ID}}' 2>/dev/null) && [[ -z $remaining ]] || clean=1
    fi
    if [[ $baseline == yes ]]; then
      for i in {0..10}; do
        if network_snapshot >"$scratch/networks-after" && cmp -s "$scratch/networks-before" "$scratch/networks-after"; then
          break
        fi
        [[ $i == 10 ]] || sleep 1
      done
      cmp -s "$scratch/networks-before" "$scratch/networks-after" || clean=1
    fi
  fi
  # Only the new exact scratch path. Do not remove any unknown resource or
  # prune shared caches; the pinned public base may remain in runner cache.
  if [[ -d $scratch && ! -L $scratch && $(stat -c '%d:%i:%u:%a' "$scratch") == "$scratch_stamp" ]]; then
    rm -rf -- "$scratch" >/dev/null 2>&1 || clean=1
    [[ ! -e $scratch && ! -L $scratch ]] || clean=1
  else clean=1; fi
  if [[ $clean == 0 && $baseline == yes ]]; then printf '%s\n' 'PASS owned Docker cleanup and engine network baseline';
  elif [[ $clean == 0 ]]; then printf '%s\n' 'Cleanup passed; engine network baseline not established';
  else printf '%s\n' 'FAIL scoped cleanup'; rc=1; fi
  exit "$rc"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM HUP
make_profile
raw_cli=("${profile[@]}" /usr/bin/docker --host "unix://$endpoint")
socket_stamp=$(socket_observation) || die 'existing socket identity'
[[ $socket_stamp =~ ^[0-9]+:[1-9][0-9]*:0:[0-9]+:660$ ]] || die 'ordinary socket metadata'
daemon_id=$("${raw_cli[@]}" info --format '{{.ID}}' 2>/dev/null) || die 'existing daemon identity'
[[ $daemon_id =~ ^[A-Za-z0-9:-]{8,128}$ ]] && daemon_same || die 'existing daemon identity'
cli=(docker_checked)
version=$("${cli[@]}" version --format '{{.Client.Version}}|{{.Server.Version}}' 2>/dev/null) || die 'engine version unavailable'
[[ $version == '28.0.4|28.0.4' ]] || die 'exact existing client and server 28.0.4 required'
security=$("${cli[@]}" info --format '{{json .SecurityOptions}}' 2>/dev/null) || die 'daemon security metadata'
/usr/bin/python3 -I -B - "$security" <<'PY' || die 'ordinary daemon required'
import json,sys
opts=json.loads(sys.argv[1])
assert isinstance(opts,list) and opts and all(isinstance(item,str) for item in opts)
assert not any(item.split(",")[0] in ("name=rootless","name=userns") for item in opts)
PY
[[ $("${cli[@]}" buildx inspect default 2>/dev/null | awk '$1=="Driver:" {print $2}') == docker ]] || die 'local default buildx driver'
safe=(--cap-drop ALL --security-opt no-new-privileges)
users=(--user 1654:1654)
network_snapshot >"$scratch/networks-before" || die 'network baseline unavailable'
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
printf '%s\n' 'PASS existing ordinary local Docker 28.0.4 client/server and private profile'
# The only build context file is the fixed seed recipe; no local host
# configuration, SDK, app, certificate, source tree or credentials.
seed=infrastructure/mobile-lab/VolumeProof.Containerfile
validate_source "$seed" || die 'invalid seed context'
mkdir "$scratch/context"
cp -- "$seed" "$scratch/context/Containerfile"
# Artifact acquisition is separate from network-none build RUN and runtime.
"${cli[@]}" pull --quiet "$base" >"$scratch/base-pull.log" 2>&1 || die 'pinned base acquisition'
"${cli[@]}" buildx build --builder default --load --network none --pull=false --no-cache \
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
# Kernel maps observed through the host /proc entry for this exact
# inspected process. Ordinary Docker must actually map 1654 to host1654.
# No root, userns remap assumption or alternative mapping.
verify_map() {
  local file=$1 outer=$2
  awk -v inner=1654 -v outer="$outer" '
    NF != 3 || $1 !~ /^[0-9]+$/ || $2 !~ /^[0-9]+$/ || $3 !~ /^[0-9]+$/ || $3+0 < 1 {bad=1;next}
    $1+0<=inner && inner<$1+$3 {count++; if ($2+inner-$1!=outer) bad=1}
    END {if (bad || count!=1) exit 1}
  ' "$file" >/dev/null 2>&1
}
verify_host_mapping() {
  local id=$1 pid before after observed expected_uid=1654 expected_gid=1654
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
  local id=$1 role=$2 mode=$3 actual name observed_id actual_image user running net privileged added dropped security mounts devices ports expected_rw stamp
  owned_container "$id" && volume_same && image_owned || { echo 'FAIL role identity before observation' >&2; return 1; }
  actual=$("${cli[@]}" container inspect --format '{{.Id}}|{{.Name}}|{{.Image}}|{{.Config.User}}|{{.State.Running}}|{{.HostConfig.NetworkMode}}|{{.HostConfig.Privileged}}|{{json .HostConfig.CapAdd}}|{{json .HostConfig.CapDrop}}|{{json .HostConfig.SecurityOpt}}' "$id" 2>/dev/null) || { echo 'FAIL role inspect unavailable' >&2; return 1; }
  [[ ${#actual} -le 4096 && $actual != *$'\n'* ]] || return 1
  IFS='|' read -r observed_id name actual_image user running net privileged added dropped security <<< "$actual" || return 1
  # Docker's inspect representation is separate from Podman. Runtime
  # kernel capability and NoNewPrivs checks remain mandatory below.
  [[ $observed_id == "$id" && ${name#/} == "$run-mapping-$role" &&
     ${actual_image#sha256:} == "${image#sha256:}" && $user == 1654:1654 &&
     $running == true && $net == none && $privileged == false &&
     ( $added == null || $added == '[]' ) &&
     $dropped == '["ALL"]' &&
     ( $security == '["no-new-privileges"]' || $security == '["no-new-privileges=true"]' ) ]] || { echo 'FAIL role exact metadata/capability flags' >&2; return 1; }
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
  [[ $stamp =~ ^[0-9]+:[1-9][0-9]*$ ]] && verify_host_mapping "$id" && volume_same || return 1
  printf '%s' "$stamp"
}
record_pid() {
  local id=$1 pid before after
  verify_host_mapping "$id" || return 1
  pid=$("${cli[@]}" container inspect --format '{{.State.Pid}}' "$id" 2>/dev/null) || return 1
  [[ $pid =~ ^[1-9][0-9]*$ && $pid != 1 ]] || return 1
  before=$(stat -c '%d:%i' "/proc/$pid" 2>/dev/null) || return 1
  verify_host_mapping "$id" || return 1
  after=$("${cli[@]}" container inspect --format '{{.State.Pid}}' "$id" 2>/dev/null) || return 1
  [[ $pid == "$after" && $(stat -c '%d:%i' "/proc/$pid" 2>/dev/null) == "$before" ]] || return 1
  printf '%s|%s' "$pid" "$before"
}
rw=$(observe_role "$rw_id" rw rw) || die 'RW exact mount, owner, mode, namespace or map'
ro=$(observe_role "$ro_id" ro ro) || die 'RO exact mount, owner, mode, namespace or map'
[[ $rw == "$ro" ]] || die 'paired mount directory identity'
[[ $(observe_role "$rw_id" rw rw) == "$rw" && $(observe_role "$ro_id" ro ro) == "$ro" ]] || die 'paired identity changed'
rw_process=$(record_pid "$rw_id") && ro_process=$(record_pid "$ro_id") || die 'exact owned process identity'
IFS='|' read -r rw_pid rw_pid_stamp <<< "$rw_process"
IFS='|' read -r ro_pid ro_pid_stamp <<< "$ro_process"
[[ $rw_pid != "$ro_pid" ]] || die 'distinct actual processes required'
printf '%s\n' 'PASS both actual unprivileged maps and same empty private directory; RW/RO mount flags exact'
printf '%s\n' 'PASS both network-none loopback only, no published ports/devices/socket entries or added capabilities'
printf '%s\n' 'Inert volume metadata proof only; no socket, KVM, ADB, TLS, APK or channel'

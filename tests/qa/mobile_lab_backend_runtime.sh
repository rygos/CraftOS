# Source-only QA helper; called only after same-job immutable build+scan.
# No other process/engine commands, extra socket, external client or CA export.
backend_id= backend_volume= backend_volume_identity= backend_pid= backend_pid_stamp=
backend_body= backend_digest= backend_parent_stamp= backend_channel_stamp=
backend_created=no backend_volume_created=no
backend_absent() {
  local rc
  if "${cli[@]}" "$1" exists "$2" >/dev/null 2>&1; then return 1; else rc=$?; fi
  [[ $rc == 1 ]]
}
backend_volume_same() {
  local observed
  observed=$(qa_volume_observation) && [[ $observed == "$backend_volume_identity" && -n $observed ]]
}
backend_cleanup() {
  local clean=0
  if [[ $backend_created == yes ]]; then
    owned_container "$backend_id" && remove_owned container "$backend_id" yes >"$scratch/backend-cleanup.log" 2>&1 &&
      backend_absent container "$backend_id" || clean=1
  fi
  if [[ $backend_volume_created == yes ]]; then
    backend_volume_same && remove_owned volume "$backend_volume" yes >"$scratch/backend-volume-cleanup.log" 2>&1 &&
      backend_absent volume "$backend_volume" || clean=1
  fi
  [[ $clean == 0 ]]
}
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

backend_observe() {
  local actual observed_id name actual_image user running mode privileged added dropped security bounding effective mounts ports devices pid pid_stamp
  owned_container "$backend_id" && image_owned && backend_volume_same || return 1
  actual=$("${cli[@]}" container inspect --format '{{.Id}}|{{.Name}}|{{.Image}}|{{.Config.User}}|{{.State.Running}}|{{.HostConfig.NetworkMode}}|{{.HostConfig.Privileged}}|{{json .HostConfig.CapAdd}}|{{json .HostConfig.CapDrop}}|{{json .HostConfig.SecurityOpt}}|{{json .BoundingCaps}}|{{json .EffectiveCaps}}' "$backend_id" 2>/dev/null) || return 1
  [[ ${#actual} -le 4096 && $actual != *$'\n'* ]] || return 1
  IFS='|' read -r observed_id name actual_image user running mode privileged added dropped security bounding effective <<< "$actual" || return 1
  [[ $observed_id == "$backend_id" && ${name#/} == "$run-backend" && ${actual_image#sha256:} == "${image#sha256:}" &&
     $user == 1654:1654 && $running == true && $mode == none && $privileged == false ]] || return 1
  qa_podman_capability_metadata 'podman version 5.7.0' "$added" "$dropped" "$security" "$bounding" "$effective" || return 1
  mounts=$("${cli[@]}" container inspect --format '{{range .Mounts}}{{if eq .Type "volume"}}{{printf "%s|%s|%s|%t\n" .Type .Name .Destination .RW}}{{else}}{{printf "%s|%s|%s|%t\n" .Type .Source .Destination .RW}}{{end}}{{end}}' "$backend_id" 2>/dev/null) || return 1
  qa_mount_set backend "$mounts" || return 1
  ports=$("${cli[@]}" port "$backend_id" 2>/dev/null) || return 1
  devices=$("${cli[@]}" container inspect --format '{{range .HostConfig.Devices}}{{printf "%s|%s|%s\n" .PathOnHost .PathInContainer .CgroupPermissions}}{{end}}' "$backend_id" 2>/dev/null) || return 1
  [[ -z $ports && -z $devices ]] && verify_host_mapping "$backend_id" || return 1
  pid=$("${cli[@]}" container inspect --format '{{.State.Pid}}' "$backend_id" 2>/dev/null) || return 1
  [[ $pid =~ ^[1-9][0-9]*$ && $pid != 1 ]] || return 1
  pid_stamp=$(stat -c '%d:%i' "/proc/$pid" 2>/dev/null) || return 1
  if [[ -z $backend_pid ]]; then
    backend_pid=$pid
    backend_pid_stamp=$pid_stamp
  else [[ $backend_pid == "$pid" && $backend_pid_stamp == "$pid_stamp" ]] || return 1; fi
  owned_container "$backend_id" && backend_volume_same
}
backend_exec() {
  local action=$1
  shift
  case "$action:$#" in inert:0|start:2|ready:2) ;; *) return 1 ;; esac
  timeout --kill-after=2s 10s "${cli[@]}" exec --user 1654:1654 "$backend_id" \
    /usr/bin/python3 -I -B -c "$backend_body" "$action" "$qa_run_id" "$backend_digest" "$@" 2>/dev/null
}
backend_runtime() {
  local probe=tests/qa/mobile_lab_backend_runtime_probe.py found ready= pending= candidate rc i state old
  [[ $created == yes ]] && image_owned || return 1
  # The exact QA source is reviewed, no arbitrary path/argv or file mount.
  validate_source "$probe" || return 1
  backend_body=$(cat "$probe") || return 1
  [[ -n $backend_body && ${#backend_body} -le 20000 ]] || return 1
  backend_digest=$(printf '%s' "$backend_body" | sha256sum) || return 1
  backend_digest=${backend_digest%% *}
  [[ $backend_digest =~ ^[a-f0-9]{64}$ ]] || return 1
  qa_run_id=${run#craftos-mobile-qa-}
  [[ $qa_run_id =~ ^[a-f0-9]{32}$ ]] || return 1
  backend_volume="$run-channel"
  qa_channel_volume=$backend_volume
  backend_absent container "$run-backend" && backend_absent volume "$backend_volume" || return 1
  "${cli[@]}" volume create --label "io.craftos.mobile-lab.run=$run" "$backend_volume" >"$scratch/backend-volume.log" 2>&1 || return 1
  backend_volume_identity=$(qa_volume_observation) || return 1
  backend_volume_created=yes
  backend_id=$("${cli[@]}" create --name "$run-backend" --label "io.craftos.mobile-lab.run=$run" \
    --network none --pull=never --cap-drop ALL --security-opt no-new-privileges \
    --http-proxy=false --env-host=false --privileged=false --pid=private --ipc=private --uts=private --cgroupns=private \
    --authfile "$scratch/auth.json" --userns=keep-id:uid=1654,gid=1654 --user 1654:1654 \
    --volume "$backend_volume:$qa_channel_path:rw" --stop-signal SIGTERM --entrypoint /usr/bin/python3 "$image" \
    -I -B -c "$backend_body" holder "$qa_run_id" "$backend_digest" 2>"$scratch/backend-create.log") || return 1
  valid_container_id "$backend_id" && owned_container "$backend_id" || return 1
  backend_created=yes
  "${cli[@]}" start "$backend_id" >"$scratch/backend-start.log" 2>&1 || return 1
  backend_observe || { echo 'FAIL backend inert metadata/mapping' >&2; return 1; }
  found=$(backend_exec inert) || { echo 'FAIL backend inert private directory/network' >&2; return 1; }
  [[ $found =~ ^[0-9]+:[0-9]+\|[0-9]+:[0-9]+$ ]] || return 1
  IFS='|' read -r backend_parent_stamp backend_channel_stamp <<< "$found"
  backend_observe || return 1
  printf '%s\n' 'PASS exact own backend inert mapping and empty private state'
  backend_exec start "$backend_parent_stamp" "$backend_channel_stamp" >/dev/null || { echo 'FAIL backend one-use start marker' >&2; return 1; }
  # Only readiness metadata, not client requests/log reads. Code10 is
  # absent; code11 is exactly the same bound-but-not-listening socket.
  # Neither is success; pin any observed inode and reject disappearance.
  for i in {1..30}; do
    backend_observe || return 1
    rc=0
    candidate=$(backend_exec ready "$backend_parent_stamp" "$backend_channel_stamp") || rc=$?
    if [[ $rc == 0 ]]; then
      [[ $candidate =~ ^[0-9]+:[1-9][0-9]*:[1-9][0-9]*$ &&
         ( -z $pending || $candidate == "$pending" ) ]] || return 1
      ready=$candidate
      break
    elif [[ $rc == 11 ]]; then
      [[ $candidate =~ ^[0-9]+:[1-9][0-9]*:[1-9][0-9]*$ &&
         ( -z $pending || $candidate == "$pending" ) ]] || return 1
      pending=$candidate
    else
      [[ $rc == 10 && -z $candidate && -z $pending ]] || { echo 'FAIL backend exact listener/socket readiness' >&2; return 1; }
    fi
    sleep 1
  done
  [[ -n $ready ]] && backend_observe || return 1
  candidate=$(backend_exec ready "$backend_parent_stamp" "$backend_channel_stamp") || return 1
  [[ $candidate == "$ready" ]] || return 1
  printf '%s\n' 'PASS backend sole local TLS listener and sole private Unix endpoint; no peer'
  # The owned PID1 handles TERM, requires relay count0 and observes exact
  # child/listener/socket shutdown before its own successful exit.
  owned_container "$backend_id" && backend_volume_same || return 1
  "${cli[@]}" stop --time 15 "$backend_id" >"$scratch/backend-stop.log" 2>&1 || return 1
  owned_container "$backend_id" && backend_volume_same || return 1
  state=$("${cli[@]}" container inspect --format '{{.State.Running}}|{{.State.ExitCode}}|{{.State.Pid}}' "$backend_id" 2>/dev/null) || return 1
  [[ $state == 'false|0|0' ]] || { echo 'FAIL backend exact graceful zero-peer exit' >&2; return 1; }
  if [[ -e /proc/$backend_pid ]]; then
    old=$(stat -c '%d:%i' "/proc/$backend_pid" 2>/dev/null) || return 1
    [[ $old != "$backend_pid_stamp" ]] || return 1
  fi
  printf '%s\n' 'PASS backend exact TERM, zero-peer exit and internal listener/socket cleanup'
}

# Source-only QA helpers; never sourced by the normal test-mobile.sh launcher.
# The separate reviewed runner must first use all existing host/engine/KVM
# guards. No engine creation, image build, mount changes or app launch here.
# Caller supplies captured exact run-owned IDs and image IDs only.
qa_channel_path=/run/craftos-mobile-qa
qa_channel_socket=/run/craftos-mobile-qa/channel.sock
qa_reverse_expected='(reverse) tcp:localhost:5443 localfilesystem:/run/craftos-mobile-qa/channel.sock'
readonly qa_channel_path qa_channel_socket qa_reverse_expected
qa_reverse_attempted=no
qa_reverse_used=no
qa_socket_identity=

# Capture the actual engine volume identity once immediately after the
# dedicated runner creates and labels the fresh volume. No path is opened.
qa_volume_observation() {
  [[ ${qa_run_id:-} =~ ^[a-f0-9]{32}$ && ${run:-} == "craftos-mobile-qa-$qa_run_id" &&
     ${qa_channel_volume:-} == "$run-channel" ]] && owned volume "$qa_channel_volume" || return 1
  local observed
  observed=$("${cli[@]}" volume inspect --format '{{.Name}}|{{.CreatedAt}}|{{.Mountpoint}}|{{index .Labels "io.craftos.mobile-lab.run"}}' "$qa_channel_volume" 2>/dev/null) || return 1
  [[ -n $observed && ${#observed} -le 4096 && $observed != *$'\n'* &&
     $observed == "$qa_channel_volume|"*"|$run" ]] || return 1
  printf '%s' "$observed"
}

qa_run_context() {
  [[ ${qa_run_id:-} =~ ^[a-f0-9]{32}$ && ${run:-} == "craftos-mobile-qa-$qa_run_id" &&
     ${qa_channel_volume:-} == "$run-channel" ]] || return 1
  [[ ${qa_backend_id:-} =~ ^[0-9a-f]{64}$ && ${qa_emulator_id:-} =~ ^[0-9a-f]{64}$ &&
     $qa_backend_id != "$qa_emulator_id" ]] || return 1
  [[ ${qa_backend_image:-} =~ ^(sha256:)?[0-9a-f]{64}$ &&
     ${qa_emulator_image:-} =~ ^(sha256:)?[0-9a-f]{64}$ &&
     ${qa_backend_image#sha256:} != "${qa_emulator_image#sha256:}" ]] || return 1
  [[ ${#cli[@]} -gt 0 && -n ${qa_channel_volume_identity:-} ]] || return 1
  local observed_volume
  observed_volume=$(qa_volume_observation) && [[ $observed_volume == "$qa_channel_volume_identity" ]] &&
    owned_container "$qa_backend_id" && owned_container "$qa_emulator_id"
}

# Exact named channel volume only; the headless QA emulator has no viewer.
# Some engine inspect implementations represent the existing KVM device as
# a bind; permit only that exact device path in the emulator, never a socket.
qa_mount_set() {
  local role=$1 observed=$2 expected_mode count=0 kvm_count=0 line
  [[ ${#observed} -le 4096 ]] || return 1
  case "$role" in backend) expected_mode=true ;; emulator) expected_mode=false ;; *) return 1 ;; esac
  while IFS= read -r line; do
    case "$line" in
      "volume|$qa_channel_volume|$qa_channel_path|$expected_mode")
        count=$((count+1)) ;;
      'bind|/dev/kvm|/dev/kvm|true')
        [[ $role == emulator ]] || return 1
        kvm_count=$((kvm_count+1)) ;;
      *) return 1 ;;
    esac
  done <<< "$observed"
  [[ $count == 1 && $kvm_count -le 1 ]]
}

# Engine-specific inspection representation, verified by real inert QA
# 51704730724. Podman 5.7.0 reports the sorted default-minus-bounding
# capability list (not the CLI token ALL). Do not accept another version,
# an arbitrary list, or Docker's distinct representation on this path.
qa_podman_capability_metadata() {
  [[ $# == 6 ]] || return 1
  local version=$1 added=$2 dropped=$3 security=$4 bounding=$5 effective=$6
  local expected_drop='["CAP_CHOWN","CAP_DAC_OVERRIDE","CAP_FOWNER","CAP_FSETID","CAP_KILL","CAP_NET_BIND_SERVICE","CAP_SETFCAP","CAP_SETGID","CAP_SETPCAP","CAP_SETUID","CAP_SYS_CHROOT"]'
  [[ $version == 'podman version 5.7.0' &&
     ( $added == null || $added == '[]' ) &&
     $dropped == "$expected_drop" &&
     ( $security == '["no-new-privileges"]' || $security == '["no-new-privileges=true"]' ) &&
     ( $bounding == null || $bounding == '[]' ) &&
     ( $effective == null || $effective == '[]' ) ]]
}

qa_verify_container() {
  local role=$1 id image actual name observed_id actual_image user running mode privileged added dropped security bounding effective version rootless mounts ports devices
  qa_run_context || return 1
  case "$role" in
    backend) id=$qa_backend_id; image=$qa_backend_image ;;
    emulator) id=$qa_emulator_id; image=$qa_emulator_image ;;
    *) return 1 ;;
  esac
  # Only the actually proven engine representation is accepted. A
  # separately reviewed Docker path is required before Docker activation.
  version=$("${cli[@]}" --version 2>/dev/null) || return 1
  [[ $version == 'podman version 5.7.0' ]] || return 1
  rootless=$("${cli[@]}" info --format '{{.Host.Security.Rootless}}' 2>/dev/null) || return 1
  [[ $rootless == true ]] || return 1
  actual=$("${cli[@]}" container inspect --format '{{.Id}}|{{.Name}}|{{.Image}}|{{.Config.User}}|{{.State.Running}}|{{.HostConfig.NetworkMode}}|{{.HostConfig.Privileged}}|{{json .HostConfig.CapAdd}}|{{json .HostConfig.CapDrop}}|{{json .HostConfig.SecurityOpt}}|{{json .BoundingCaps}}|{{json .EffectiveCaps}}' "$id" 2>/dev/null) || return 1
  [[ ${#actual} -le 4096 && $actual != *$'\n'* ]] || return 1
  IFS='|' read -r observed_id name actual_image user running mode privileged added dropped security bounding effective <<< "$actual" || return 1
  [[ $observed_id == "$id" && ${name#/} == "$run-$role" &&
     ${actual_image#sha256:} == "${image#sha256:}" && $user == 1654:1654 &&
     $running == true && $mode == none && $privileged == false ]] || return 1
  qa_podman_capability_metadata "$version" "$added" "$dropped" "$security" "$bounding" "$effective" || return 1
  # Only fixed volume information; suppress unrelated raw engine output.
  mounts=$("${cli[@]}" container inspect --format '{{range .Mounts}}{{if eq .Type "volume"}}{{printf "%s|%s|%s|%t\n" .Type .Name .Destination .RW}}{{else}}{{printf "%s|%s|%s|%t\n" .Type .Source .Destination .RW}}{{end}}{{end}}' "$id" 2>/dev/null) || return 1
  qa_mount_set "$role" "$mounts" || return 1
  ports=$("${cli[@]}" port "$id" 2>/dev/null) || return 1
  [[ -z $ports ]] || return 1
  devices=$("${cli[@]}" container inspect --format '{{range .HostConfig.Devices}}{{printf "%s|%s|%s\n" .PathOnHost .PathInContainer .CgroupPermissions}}{{end}}' "$id" 2>/dev/null) || return 1
  if [[ $role == backend ]]; then [[ -z $devices ]] || return 1
  else [[ $devices == "/dev/kvm|/dev/kvm|rw" ]] || return 1; fi
  # Independently observe the actual isolated namespace, no interface beyond lo.
  "${cli[@]}" exec --user 1654:1654 "$id" /bin/bash -ec '
    shopt -s nullglob
    interfaces=(/sys/class/net/*)
    [[ ${#interfaces[@]} == 1 && ${interfaces[0]} == /sys/class/net/lo ]]
    [[ $(id -u):$(id -g) == 1654:1654 ]]
    for cap in CapEff CapPrm CapBnd CapInh CapAmb; do
      grep -Eq "^$cap:[[:space:]]+0+$" /proc/1/status
    done
    grep -Eq "^NoNewPrivs:[[:space:]]+1$" /proc/1/status
  ' >/dev/null 2>&1 || return 1
  qa_run_context
}

qa_socket_observation() {
  local id=$1 expected_mode
  qa_run_context || return 1
  if [[ $id == "$qa_backend_id" ]]; then expected_mode=rw
  elif [[ $id == "$qa_emulator_id" ]]; then expected_mode=ro
  else return 1; fi
  "${cli[@]}" exec --user 1654:1654 "$id" /bin/bash -ec '
    shopt -s nullglob dotglob
    d=/run/craftos-mobile-qa
    s=/run/craftos-mobile-qa/channel.sock
    [[ -d /run && ! -L /run && -d $d && ! -L $d && -S $s && ! -L $s ]]
    [[ $(stat -c "%u:%g:%a" -- "$d") == 1654:1654:700 ]]
    [[ $(stat -c "%u:%g:%a:%h" -- "$s") == 1654:1654:600:1 ]]
    # Inspect the actual mount flags without a write probe or raw output.
    awk -v mode="$1" '\''
      $5=="/run/craftos-mobile-qa" {
        count++; n=split($6,options,","); if (n<1 || options[1]!=mode) bad=1
      }
      END {if (count!=1 || bad) exit 1}
    '\'' /proc/self/mountinfo
    entries=("$d"/*)
    [[ ${#entries[@]} == 1 && ${entries[0]} == "$s" ]]
    stat -c "%d:%i" -- "$d" "$s"
  ' bash "$expected_mode" 2>/dev/null
}

qa_verify_channel() {
  local backend_socket emulator_socket
  qa_verify_container backend && qa_verify_container emulator || return 1
  backend_socket=$(qa_socket_observation "$qa_backend_id") || return 1
  emulator_socket=$(qa_socket_observation "$qa_emulator_id") || return 1
  [[ $backend_socket =~ ^[0-9]+:[0-9]+$'\n'[0-9]+:[0-9]+$ &&
     $emulator_socket == "$backend_socket" ]] || return 1
  qa_run_context || return 1
  if [[ -n $qa_socket_identity ]]; then
    [[ $backend_socket == "$qa_socket_identity" ]] || return 1
  else
    qa_socket_identity=$backend_socket
  fi
}

# One private adb server inside the exact disposable emulator, never the
# host adb, a connected device, inherited endpoint, USB or mdns route.
# Callers choose a fixed operation, not arbitrary adb arguments.
qa_adb() {
  local action=${1:-}
  local -a args
  [[ $# == 1 ]] && qa_run_context || return 1
  case "$action" in
    version) args=(version) ;;
    devices) args=(devices) ;;
    serial) args=(get-serialno) ;;
    state) args=(get-state) ;;
    sdk) args=(shell getprop ro.build.version.sdk) ;;
    abi) args=(shell getprop ro.product.cpu.abi) ;;
    qemu) args=(shell getprop ro.kernel.qemu) ;;
    listeners) args=(shell ss -ltn) ;;
    forwards) args=(forward --list) ;;
    reverses) args=(reverse --list) ;;
    install-reverse) [[ $qa_reverse_attempted == yes ]] || return 1; args=(reverse --no-rebind tcp:localhost:5443 localfilesystem:/run/craftos-mobile-qa/channel.sock) ;;
    remove-reverse) [[ $qa_reverse_attempted == yes ]] || return 1; args=(reverse --remove tcp:localhost:5443) ;;
    *) return 1 ;;
  esac
  timeout --kill-after=2s 15s "${cli[@]}" exec --user 1654:1654 "$qa_emulator_id" \
    /usr/bin/env -i HOME=/home/mobile PATH=/opt/android/platform-tools:/usr/bin:/bin ADB_MDNS_AUTO_CONNECT=0 \
    /opt/android/platform-tools/adb -H 127.0.0.1 -P 5037 -s emulator-5554 "${args[@]}" 2>/dev/null
}

qa_verify_emulator_adb() {
  local version devices value
  qa_verify_container emulator || return 1
  version=$(qa_adb version) || return 1
  [[ ${#version} -le 4096 ]] && grep -Eq '^Version 37\.0\.3(-[0-9]+)?$' <<< "$version" || return 1
  devices=$(qa_adb devices) || return 1
  [[ $devices == $'List of devices attached\nemulator-5554\tdevice' ]] || return 1
  for value in serial state sdk abi qemu; do
    local actual
    actual=$(qa_adb "$value") || return 1
    actual=${actual%$'\r'}
    case "$value:$actual" in
      serial:emulator-5554|state:device|sdk:34|abi:x86_64|qemu:1) ;;
      *) return 1 ;;
    esac
  done
}

# Actual guest ss, not the host network namespace. The AOSP literal
# "localhost" selects IPv4 network_loopback_server. Reject unsupported ss,
# wildcard/IPv6/multiple listeners on the only approved guest port.
# Existing emulator infrastructure ports are not created by this helper.
qa_guest_listener() {
  local mode=$1 evidence=$2
  [[ $mode == absent || $mode == active ]] && [[ ${#evidence} -le 65536 ]] || return 1
  # Here-strings supply their own final LF. Accept one optional terminal
  # newline, but preserve any additional blank line as malformed evidence.
  evidence=${evidence%$'\n'}
  awk -v mode="$mode" '
    NR==1 {
      if ($1!="State" || $2!="Recv-Q" || $3!="Send-Q" || $4!="Local" || $5!="Address:Port") bad=1
      next
    }
    {
      if (NF<5 || $1!="LISTEN" || $2 !~ /^[0-9]+$/ || $3 !~ /^[0-9]+$/ || $4 !~ /:[0-9]+$/) {bad=1; next}
      if ($4 ~ /:5443$/) {count++; if ($4=="127.0.0.1:5443") exact++}
    }
    END {
      if (NR<1 || bad) exit 2
      if (mode=="absent") exit (count!=0)
      exit (count!=1 || exact!=1)
    }
  ' <<< "$evidence" >/dev/null 2>&1
}

qa_reverse_state() {
  local mode=$1 forwards reverses listeners
  qa_verify_emulator_adb || return 1
  forwards=$(qa_adb forwards) && [[ -z $forwards ]] || return 1
  reverses=$(qa_adb reverses) || return 1
  case "$mode" in
    absent) [[ -z $reverses ]] || return 1 ;;
    active) [[ $reverses == "$qa_reverse_expected" ]] || return 1 ;;
    *) return 1 ;;
  esac
  listeners=$(qa_adb listeners) || return 1
  listeners=$(sed 's/\r$//' <<< "$listeners") || return 1
  [[ $listeners != *$'\r'* ]] || return 1
  qa_guest_listener "$mode" "$listeners"
}

# Dedicated reviewed QA runner only. If any step fails it must dispose its
# exact own emulator/backend/volume; never retry bare tcp:5443.
qa_install_reverse() {
  [[ $qa_reverse_attempted == no && $qa_reverse_used == no ]] || return 1
  qa_verify_channel && qa_reverse_state absent || return 1
  qa_reverse_used=yes
  qa_reverse_attempted=yes
  qa_adb install-reverse >/dev/null || return 1
  qa_verify_channel && qa_reverse_state active
}

qa_verify_active_reverse() {
  [[ $qa_reverse_attempted == yes ]] &&
    qa_verify_channel && qa_reverse_state active
}

# Remove only the exact known mapping, never --remove-all. Refuse unknown
# mappings; the calling runner must still tear down its exact own emulator.
qa_remove_reverse() {
  [[ $qa_reverse_attempted == yes ]] || return 0
  local observed
  qa_verify_emulator_adb || return 1
  observed=$(qa_adb reverses) || return 1
  if [[ $observed == "$qa_reverse_expected" ]]; then
    qa_adb remove-reverse >/dev/null || return 1
  elif [[ -n $observed ]]; then
    return 1
  fi
  qa_reverse_state absent || return 1
  qa_reverse_attempted=no
}

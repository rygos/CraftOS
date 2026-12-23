#!/usr/bin/env bash
# Disposable hosted QA only. Probe exact launcher ownership and engine flags
# without building or starting the Android guest.
set -euo pipefail
engine=$1
source infrastructure/mobile-lab/host-guards.sh
snapshot() {
  printf 'KVM snapshot %s uid=%s groups=%s\n' "$1" "$(id -u)" "$(id -G)"
  stat -Lc 'inode=%i type=%F major=%t minor=%T mode=%a owner=%u group=%g' /dev/kvm
  getfacl -cn /dev/kvm
  local access=no
  [[ -c /dev/kvm && -r /dev/kvm && -w /dev/kvm ]] && access=yes
  printf 'KVM access=%s\n' "$access"
}
netns_snapshot() {
  local dir="/run/user/$EUID/netns"
  if [[ -d $dir ]]; then find "$dir" -maxdepth 1 -name 'netns-*' -printf '%f\n' | sort; fi
}
baseline=$(netns_snapshot)
scratch=$(mktemp -d)
run="craftos-mobile-probe-${scratch##*.}"
run=${run,,}
emulator="$run-emulator"
viewer="$run-viewer"
volume="$run-view"
network="$run-network"
label="io.craftos.mobile-lab.run=$run"
cli=()
created_volume=no created_network=no created_emulator=no created_viewer=no
emulator_id= viewer_id=
cleanup() {
  local rc=$? kind name created status
  trap - EXIT
  set +e
  for entry in "container:$viewer_id:$created_viewer" "container:$emulator_id:$created_emulator" "network:$network:$created_network" "volume:$volume:$created_volume"; do
    IFS=: read -r kind name created <<<"$entry"
    remove_owned "$kind" "$name" "$created"
    status=$?
    printf 'Scoped %s cleanup created=%s status=%s\n' "$kind" "$created" "$status"
    if ((status != 0)); then rc=1; fi
  done
  for entry in "container:$viewer_id:$created_viewer" "container:$emulator_id:$created_emulator" "network:$network:$created_network" "volume:$volume:$created_volume"; do
    IFS=: read -r kind name created <<<"$entry"
    if [[ $created == yes ]] && "${cli[@]}" "$kind" inspect "$name" >/dev/null 2>&1; then
      printf 'Owned %s still exists after cleanup\n' "$kind"; rc=1
    fi
  done
  if [[ $engine == podman ]]; then
    for i in {0..10}; do
      current=$(netns_snapshot)
      [[ $current != "$baseline" ]] || break
      sleep 1
    done
    printf 'Netns baseline equal=%s settle-seconds=%s before-count=%s after-count=%s\n' "$([[ $current == "$baseline" ]] && echo yes || echo no)" "$i" "$(grep -c . <<<"$baseline")" "$(grep -c . <<<"$current")"
    if [[ $current != "$baseline" ]]; then
      printf 'New per-container namespaces: %s\n' "$(comm -13 <(printf '%s\n' "$baseline" | sed '/^$/d') <(printf '%s\n' "$current" | sed '/^$/d'))"
      rc=1
    fi
  fi
  snapshot after-cleanup
  rm -rf -- "${scratch:?}"
  exit "$rc"
}
trap cleanup EXIT
snapshot before
[[ -c /dev/kvm && -r /dev/kvm && -w /dev/kvm ]]
make_profile
safe=(--cap-drop ALL --security-opt no-new-privileges)
user_args=()
device_args=(--device /dev/kvm:/dev/kvm:rw)
network_args=(--driver bridge --internal)
if [[ $engine == docker ]]; then
  cli=("${profile[@]}" docker --host unix:///var/run/docker.sock)
  device_args+=(--group-add "$(stat -c %g /dev/kvm)")
  network_args=(--driver bridge --opt com.docker.network.bridge.host_binding_ipv4=127.0.0.1 --opt com.docker.network.bridge.gateway_mode_ipv4=nat --ipv6=false --opt com.docker.network.bridge.enable_icc=false --opt com.docker.network.bridge.enable_ip_masquerade=false)
else
  cli=("${profile[@]}" podman --remote=false)
  safe+=(--http-proxy=false --env-host=false --privileged=false --pid=private --ipc=private --uts=private --cgroupns=private --authfile "$scratch/auth.json")
  user_args+=(--userns=keep-id:uid=1654,gid=1654)
  device_args+=(--group-add keep-groups)
fi
base=docker.io/library/ubuntu@sha256:2cdbdced2e493da98397988c0b9d4da21e8d4e4294a9bda51ee17d2df95e246a
"${cli[@]}" run --rm --network none "${safe[@]}" "${user_args[@]}" "${device_args[@]}" --user 1654:1654 "$base" bash -ec 'exec 9<>/dev/kvm'
for item in "$emulator" "$viewer"; do unused container "$item"; done
unused volume "$volume"; unused network "$network"
"${cli[@]}" volume create --label "$label" "$volume" >/dev/null
owned volume "$volume"; created_volume=yes
"${cli[@]}" network create "${network_args[@]}" --label "$label" "$network" >/dev/null
owned network "$network"; created_network=yes
volume_rw="$volume:/view"
if [[ $engine == podman ]]; then volume_rw+=:U; else
  "${cli[@]}" run --rm --network none --cap-drop ALL --cap-add CHOWN --security-opt no-new-privileges --user 0:0 -v "$volume_rw" --entrypoint bash "$base" -ec 'chown 0:0 /view; chmod 0700 /view; chown 1654:1654 /view'
fi
emulator_id=$("${cli[@]}" run -d --name "$emulator" --label "$label" --network none "${safe[@]}" "${user_args[@]}" "${device_args[@]}" --user 1654:1654 -v "$volume_rw" "$base" bash -ec 'exec 9<>/dev/kvm; exec sleep 60')
owned_container "$emulator_id"; created_emulator=yes
viewer_id=$("${cli[@]}" run -d --name "$viewer" --label "$label" --network "$network" "${safe[@]}" "${user_args[@]}" --user 1654:1654 -v "$volume:/view:ro" -p 127.0.0.1:6081:6080 "$base" sleep 60)
owned_container "$viewer_id"; created_viewer=yes
[[ $("${cli[@]}" inspect --format '{{.State.Running}}' "$emulator_id") == true ]]
[[ $("${cli[@]}" inspect --format '{{.State.Running}}' "$viewer_id") == true ]]
snapshot running

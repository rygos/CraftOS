#!/usr/bin/env bash
set -euo pipefail
engine=$1
log=$(mktemp)
chmod 600 "$log"
job=
peer_network= peer_label= peer_created=no
netns_snapshot() {
  local dir="/run/user/$EUID/netns"
  if [[ -d $dir ]]; then find "$dir" -maxdepth 1 -name 'netns-*' -printf '%f\n' | sort; fi
}
netns_before=
[[ $engine != podman ]] || netns_before=$(netns_snapshot)
cleanup() {
  rc=$?
  trap - EXIT
  if [[ -n $job ]]; then
    kill -TERM "$job" 2>/dev/null || true
    wait "$job" || true
  fi
  if [[ $peer_created == yes ]]; then
    if observed=$(docker network inspect --format '{{index .Labels "io.craftos.qa"}}' "$peer_network" 2>/dev/null) && [[ $observed == "$peer_label" ]]; then
      docker network rm "$peer_network" >/dev/null || rc=1
    else
      echo 'QA peer network ownership uncertain; cleanup refused' >&2
      rc=1
    fi
  fi
  rm -f -- "$log"
  exit "$rc"
}
trap cleanup EXIT
./test-mobile.sh --engine "$engine" --port 6081 --accept-android-sdk-license > "$log" 2>&1 &
job=$!
for i in {1..1200}; do
  if grep -q '^One-time local VNC password:' "$log"; then break; fi
  if ! kill -0 "$job" 2>/dev/null; then
    echo 'Launcher exited before local viewer readiness' >&2
    exit 1
  fi
  sleep 3
done
grep -q '^One-time local VNC password:' "$log"
# Publish only allowlisted build evidence, not the password or raw logs.
if grep -Eq 'Flutter 3\.50\.3' "$log"; then echo 'Pinned Flutter build observed'; fi
if grep -Eq 'Built build/app/outputs/flutter-apk/app-debug\.apk' "$log"; then echo 'Android APK build observed'; fi
if grep -Fq 'NOTICES.Z verified' "$log"; then echo 'License notices verified'; fi
if grep -Fq 'Packaged SQLCipher ELF:' "$log"; then echo 'SQLCipher ELF packaging observed'; fi
emulator=$("$engine" ps --format '{{.Names}}' | grep -E '^craftos-mobile-[A-Za-z0-9]+-emulator$')
viewer=$("$engine" ps --format '{{.Names}}' | grep -E '^craftos-mobile-[A-Za-z0-9]+-viewer$')
[[ $("$engine" port "$viewer" 6080/tcp) == '127.0.0.1:6081' ]]
[[ -z $("$engine" port "$emulator") ]]
apk_digest=$("$engine" exec "$emulator" sha256sum /opt/app.apk)
[[ $apk_digest =~ ^[0-9a-f]{64}[[:space:]]+/opt/app\.apk$ ]]
echo 'Actual installed APK digest observed'
[[ $("$engine" exec "$emulator" adb -s emulator-5554 shell getprop sys.boot_completed | tr -d '\r') == 1 ]]
[[ $("$engine" exec "$emulator" adb -s emulator-5554 shell getprop ro.build.version.sdk | tr -d '\r') == 34 ]]
[[ $("$engine" exec "$emulator" adb -s emulator-5554 shell getprop ro.product.cpu.abi | tr -d '\r') == x86_64 ]]
echo 'Actual API34 x86_64 boot completed, no emulator published port, viewer loopback only.'
viewer_log=$("$engine" logs "$viewer" 2>&1)
grep -Eq 'Landlock ABI [0-9]+ TCP bind/connect denied' <<< "$viewer_log"
grep -Fq 'Cap-free seccomp proof:' <<< "$viewer_log"
echo 'Viewer Landlock and cap-free seccomp proofs observed'
"$engine" exec "$viewer" bash -ec '
  for cap in CapEff CapPrm CapBnd CapInh CapAmb; do grep -Eq "^$cap:[[:space:]]+0+$" /proc/1/status; done
  grep -Eq "^NoNewPrivs:[[:space:]]+1$" /proc/1/status
  grep -Eq "^Seccomp:[[:space:]]+2$" /proc/1/status
  filters=$(grep "^Seccomp_filters:" /proc/1/status | tr -cd "0-9"); [[ $filters -ge 2 ]]
'
host_ip=$(hostname -I | awk '{print $1}')
[[ $host_ip =~ ^[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+$ && $host_ip != 127.* ]]
if curl --noproxy '*' -fsS --connect-timeout 2 --max-time 3 "http://$host_ip:6081/vnc.html" >/dev/null 2>&1; then
  echo 'Unexpected nonloopback HTTP access' >&2; exit 1
fi
echo 'Actual nonloopback HTTP denied'
if [[ $engine == docker ]]; then
  # A separate disposable QA peer tests direct-routing isolation with the
  # runner's standard Docker daemon configuration. Never joins viewer bridge.
  peer_network="craftos-qa-peer-${GITHUB_RUN_ID}-${GITHUB_RUN_ATTEMPT}"
  peer_label="$peer_network"
  if docker network inspect "$peer_network" >/dev/null 2>&1; then exit 1; fi
  docker network create --label "io.craftos.qa=$peer_label" --driver bridge "$peer_network" >/dev/null
  observed=$(docker network inspect --format '{{index .Labels "io.craftos.qa"}}' "$peer_network")
  [[ $observed == "$peer_label" ]]
  peer_created=yes
  viewer_ip=$(docker inspect --format '{{range .NetworkSettings.Networks}}{{.IPAddress}}{{end}}' "$viewer")
  [[ $viewer_ip =~ ^[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+$ ]]
  viewer_image=$(docker inspect --format '{{.Image}}' "$viewer")
  [[ $viewer_image =~ ^sha256:[0-9a-f]{64}$ ]]
  docker run --rm -i --label "io.craftos.qa=$peer_label" --network "$peer_network" --cap-drop ALL --security-opt no-new-privileges --user 1654:1654 --entrypoint python3 "$viewer_image" - "$viewer_ip" <<'PYPROBE'
import socket,sys
try:
    with socket.create_connection((sys.argv[1],6080),timeout=2):
        raise SystemExit("unexpected direct viewer access from separate peer")
except OSError:
    print("Separate Docker peer direct viewer access denied")
PYPROBE
  observed=$(docker network inspect --format '{{index .Labels "io.craftos.qa"}}' "$peer_network")
  [[ $observed == "$peer_label" ]]
  docker network rm "$peer_network" >/dev/null
  peer_created=no
fi
browser_status=0
node qa/mobile-331/browser.mjs "$engine" "$emulator" 'http://127.0.0.1:6081/vnc.html?autoconnect=1&resize=scale' "$log" || browser_status=$?
kill -TERM "$job"
launcher_status=0
wait "$job" || launcher_status=$?
job=
printf 'Launcher TERM cleanup exit=%s (expected 143)\n' "$launcher_status"
# The private launcher log contains the one-time password. Never print it,
# or raw engine/container logs, even on failure. Only neutral markers.
if grep -Fq 'resource ownership cannot be verified; cleanup refused' "$log"; then
  echo 'Launcher reported uncertain resource ownership and refused removal'
fi
if grep -Fq 'resource state cannot be verified; cleanup refused' "$log"; then
  echo 'Launcher reported uncertain resource state and refused removal'
fi
if grep -Fq 'unmounting network namespace' "$log" && grep -Fq 'device or resource busy' "$log"; then
  echo 'Engine reported EBUSY while unmounting a network namespace'
fi
cleanup_ok=yes
[[ $launcher_status == 143 ]] || cleanup_ok=no
containers=$("$engine" ps -a --format '{{.Names}}')
volumes=$("$engine" volume ls --format '{{.Name}}')
networks=$("$engine" network ls --format '{{.Name}}')
for kind in container volume network; do
  case $kind in
    container) names=$containers;;
    volume) names=$volumes;;
    network) names=$networks;;
  esac
  count=$(grep -Ec '^craftos-mobile-[A-Za-z0-9]+-' <<< "$names" || true)
  printf 'Remaining own-pattern %s count=%s\n' "$kind" "$count"
  [[ $count == 0 ]] || cleanup_ok=no
done
if [[ $engine == podman ]]; then
  for i in {0..10}; do
    netns_after=$(netns_snapshot)
    [[ $netns_after != "$netns_before" ]] || break
    [[ $i == 10 ]] || sleep 1
  done
  printf 'Podman per-container netns before-count=%s after-count=%s settle-seconds=%s\n' \
    "$(grep -c . <<< "$netns_before" || true)" "$(grep -c . <<< "$netns_after" || true)" "$i"
  if [[ $netns_after != "$netns_before" ]]; then
    echo 'Unexpected per-container netns baseline difference'
    cleanup_ok=no
  fi
fi
[[ $cleanup_ok == yes ]] || { echo 'Scoped cleanup not fully proven' >&2; exit 1; }
echo 'Scoped cleanup verified (containers, volumes, networks and Podman per-container netns baseline)'
printf 'Browser interaction exit=%s\n' "$browser_status"
[[ $browser_status == 0 ]]

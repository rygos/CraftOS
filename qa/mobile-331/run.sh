#!/usr/bin/env bash
set -euo pipefail
engine=$1
log=$(mktemp)
chmod 600 "$log"
job=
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
  rm -f -- "$log"
  exit "$rc"
}
trap cleanup EXIT
./test-mobile.sh --engine "$engine" --port 6081 --accept-android-sdk-license > "$log" 2>&1 &
job=$!
for i in {1..1200}; do
  if grep -q '^One-time local VNC password:' "$log"; then break; fi
  if ! kill -0 "$job" 2>/dev/null; then
    sed '/One-time local VNC password:/d' "$log" | tail -100 >&2
    exit 1
  fi
  sleep 3
done
grep -q '^One-time local VNC password:' "$log"
# Publish only allowlisted build evidence, not the password or raw logs.
grep -E 'Flutter 3\.50\.3|Built build/app/outputs/flutter-apk/app-debug\.apk|NOTICES\.Z verified|Packaged SQLCipher ELF:' "$log" | tail -15 || true
emulator=$("$engine" ps --format '{{.Names}}' | grep -E '^craftos-mobile-[A-Za-z0-9]+-emulator$')
viewer=$("$engine" ps --format '{{.Names}}' | grep -E '^craftos-mobile-[A-Za-z0-9]+-viewer$')
[[ $("$engine" port "$viewer" 6080/tcp) == '127.0.0.1:6081' ]]
[[ -z $("$engine" port "$emulator") ]]
"$engine" exec "$emulator" sha256sum /opt/app.apk
[[ $("$engine" exec "$emulator" adb -s emulator-5554 shell getprop sys.boot_completed | tr -d '\r') == 1 ]]
[[ $("$engine" exec "$emulator" adb -s emulator-5554 shell getprop ro.build.version.sdk | tr -d '\r') == 34 ]]
[[ $("$engine" exec "$emulator" adb -s emulator-5554 shell getprop ro.product.cpu.abi | tr -d '\r') == x86_64 ]]
echo 'Actual API34 x86_64 boot completed, no emulator published port, viewer loopback only.'
node qa/mobile-331/browser.mjs "$engine" "$emulator" 'http://127.0.0.1:6081/vnc.html?autoconnect=1&resize=scale' "$log"
kill -TERM "$job"
wait "$job" || [[ $? == 143 ]]
job=
! "$engine" ps -a --format '{{.Names}}' | grep -Eq '^craftos-mobile-[A-Za-z0-9]+-'
! "$engine" volume ls --format '{{.Name}}' | grep -Eq '^craftos-mobile-[A-Za-z0-9]+-'
! "$engine" network ls --format '{{.Name}}' | grep -Eq '^craftos-mobile-[A-Za-z0-9]+-'
if [[ $engine == podman ]]; then
  for i in {1..10}; do
    [[ $(netns_snapshot) == "$netns_before" ]] && break
    sleep 1
  done
  [[ $(netns_snapshot) == "$netns_before" ]]
fi
echo 'Scoped cleanup verified (containers, volumes, networks and Podman per-container netns baseline)'

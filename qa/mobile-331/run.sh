#!/usr/bin/env bash
set -euo pipefail
engine=$1
log=$(mktemp)
chmod 600 "$log"
job=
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
emulator=$("$engine" ps --format '{{.Names}}' | grep -E '^craftos-mobile-[A-Za-z0-9]+-emulator$')
viewer=$("$engine" ps --format '{{.Names}}' | grep -E '^craftos-mobile-[A-Za-z0-9]+-viewer$')
[[ $("$engine" port "$viewer" 6080/tcp) == '127.0.0.1:6081' ]]
[[ -z $("$engine" port "$emulator") ]]
node qa/mobile-331/browser.mjs "$engine" "$emulator" 'http://127.0.0.1:6081/vnc.html?autoconnect=1&resize=scale' "$log"
kill -TERM "$job"
wait "$job" || [[ $? == 143 ]]
job=
! "$engine" ps -a --format '{{.Names}}' | grep -Eq '^craftos-mobile-[A-Za-z0-9]+-'
! "$engine" volume ls --format '{{.Name}}' | grep -Eq '^craftos-mobile-[A-Za-z0-9]+-'
! "$engine" network ls --format '{{.Name}}' | grep -Eq '^craftos-mobile-[A-Za-z0-9]+-'
echo 'Scoped cleanup verified'

#!/usr/bin/env bash
set -euo pipefail
test "$GITHUB_ACTIONS" = true
test "$GITHUB_REPOSITORY" = rygos/CraftOS
test "$GITHUB_REF" = refs/heads/test/mobile-screenshot-gallery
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
./test-mobile.sh --engine docker --port 6081 --accept-android-sdk-license > "$log" 2>&1 &
job=$!
for i in {1..1200}; do
  if grep -q '^One-time local VNC password:' "$log"; then break; fi
  if ! kill -0 "$job" 2>/dev/null; then
    echo 'Isolated emulator launcher exited before readiness' >&2
    exit 1
  fi
  sleep 3
done
grep -q '^One-time local VNC password:' "$log"
emulator=$(docker ps --format '{{.Names}}' | grep -E '^craftos-mobile-[A-Za-z0-9]+-emulator$')
test "$(docker inspect --format '{{.HostConfig.NetworkMode}}' "$emulator")" = none
test -z "$(docker port "$emulator")"
mkdir -p "$RUNNER_TEMP/craftos-mobile-gallery"
python3 -B qa/mobile-gallery/capture.py "$emulator" "$RUNNER_TEMP/craftos-mobile-gallery" 5ce5cb2ff586e75357b412c5e4cdea5e35e03f12
kill -TERM "$job"
status=0
wait "$job" || status=$?
job=
test "$status" = 143
for cmd in 'ps -a --format {{.Names}}' 'volume ls --format {{.Name}}' 'network ls --format {{.Name}}'; do
  if docker $cmd | grep -Eq '^craftos-mobile-[A-Za-z0-9]+-'; then
    echo 'Scoped lab resource remained' >&2
    exit 1
  fi
done
echo 'Actual synthetic captures complete and scoped cleanup verified.'

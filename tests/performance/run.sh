#!/usr/bin/env bash
# Isolated PostgreSQL read benchmark. No existing database, ports or host mounts.
set -euo pipefail
cd -- "$(dirname -- "$0")"
if (( $# != 2 )); then
  printf 'Usage: bash run.sh PROFILE smoke|reference\n' >&2
  exit 2
fi
case "$2" in
  smoke) warmup=1; duration=3 ;;
  reference) warmup=60; duration=300 ;;
  *) printf 'Expected smoke or reference\n' >&2; exit 2 ;;
esac
profile=$(python3 -B reference.py profile "$1")
values=$(python3 -c 'import json, sys
p = json.load(sys.stdin)
print(p["products"], p["orders"], p["companies"], p["concurrent"], p["tps"])' <<<"$profile")
read -r products orders companies clients tps <<<"$values"
if [[ $2 == smoke ]]; then
  # Short diagnostic: keep full data volumes, reduce clients and ensure both paths run.
  clients=$((clients > 8 ? 8 : clients))
  tps=30
fi
[[ $(podman info --format '{{.Host.Security.Rootless}}') == true ]] || exit 1
image='docker.io/library/postgres@sha256:64c8b0d31e4ab6ea665e8426ea406a94bf52de3c05b3a4a8bf713704eefa9328'
printf '%s %s products=%s orders=%s clients=%s tps=%s warmup=%ss duration=%ss\n' \
  "$1" "$2" "$products" "$orders" "$clients" "$tps" "$warmup" "$duration" >&2
tar -cf - seed.sql detail.sql search.sql cluster.sh |
  podman run --rm --interactive --pull=never --network=none --read-only --user postgres \
    --label org.craftos.test=p00-17 --cap-drop=ALL --security-opt=no-new-privileges \
    --tmpfs /var/lib/postgresql:ro,noexec,nosuid,nodev,size=1m \
    --tmpfs /tmp:rw,noexec,nosuid,nodev,size=3g,mode=1777 \
    --env LC_ALL=C --entrypoint /bin/bash "$image" -ceu '
      umask 077
      cd "$(mktemp -d /tmp/craftos-load.XXXXXXXX)"
      tar -xf -
      exec bash cluster.sh "$@"
    ' runner "$products" "$orders" "$companies" "$clients" "$tps" "$warmup" "$duration" |
  python3 -B summarize.py

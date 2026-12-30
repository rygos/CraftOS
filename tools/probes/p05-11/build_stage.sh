#!/usr/bin/env bash
# Match the lab's restricted context. No map data enters the build stage.
set -euo pipefail
umask 077
cd -- "$(dirname -- "$0")/../../.."
target=${2:?missing new stage ID file}
[[ $(uname -m) == x86_64 && "$target" == /* && ! -e "$target" && ! -L "$target" ]]
git diff --quiet HEAD
case "${1:?missing local engine}" in
  podman)
    cli=(podman --remote=false)
    [[ $EUID != 0 && $("${cli[@]}" info --format '{{.Host.Security.Rootless}}') == true ]]
    ;;
  docker)
    cli=(docker --host unix:///var/run/docker.sock)
    version=$("${cli[@]}" version --format '{{.Server.Version}}')
    [[ ${version%%.*} -ge 28 ]]
    ;;
  *) exit 2 ;;
esac
log=$(mktemp)
trap 'rm -f -- "$log"' EXIT
tar -cf - infrastructure/routing/{Containerfile,sources.lock,prepare.sh,build.sh,package.sh,OSRM-LICENSE.txt,NOTICE.txt,monaco.osm.pbf} \
    infrastructure/routing/rapidjson.sh tools/probes/p05-11/{rapidjson.patch,check.cpp} \
    infrastructure/routing/region-proof/{SHA256SUMS,prove.sh,verify_table.cpp,covered.osm.pbf,clipped.osm.pbf,covered.addresses.json,clipped.addresses.json} \
    | "${cli[@]}" build --no-cache --target build --iidfile "$target" -f infrastructure/routing/Containerfile - > "$log" 2>&1 || {
        status=$? engine_status=${PIPESTATUS[1]}
        if (( engine_status != 0 )); then
            python3 -ISB tools/probes/p05-11/stage_failure.py "$log" >&2 2>/dev/null || true
        fi
        exit "$status"
    }
[[ $(<"$target") =~ ^(sha256:)?[0-9a-f]{64}$ ]]

#!/usr/bin/env bash
# Run only after independent review on a dedicated public, ephemeral GitHub runner.
set -euo pipefail
[[ $GITHUB_ACTIONS == true && $RUNNER_ENVIRONMENT == github-hosted &&
   $GITHUB_REPOSITORY == rygos/CraftOS && $GITHUB_EVENT_NAME == push &&
   $GITHUB_REF == refs/heads/qa/p05-11-ipc-reviewed-* ]]
[[ $(uname -sm) == 'Linux x86_64' && $EUID != 0 ]]
engine=$1
dest=$(mktemp -d "$RUNNER_TEMP/ipc.XXXXXXXX")
mkdir "$dest/docker" "$dest/reports"
printf '{}\n' > "$dest/auth.json"
printf '{}\n' > "$dest/docker/config.json"
profile=(env -i "PATH=$PATH" "HOME=$HOME" "XDG_RUNTIME_DIR=${XDG_RUNTIME_DIR:-/run/user/$EUID}"
    "REGISTRY_AUTH_FILE=$dest/auth.json" "DOCKER_CONFIG=$dest/docker"
    GITHUB_ACTIONS=true RUNNER_ENVIRONMENT=github-hosted)
case "$engine" in
    docker)
        [[ -S /var/run/docker.sock ]]
        cli=(docker --host unix:///var/run/docker.sock)
        version=$("${profile[@]}" "${cli[@]}" version --format '{{.Server.Version}}')
        [[ $version =~ ^([0-9]+)\.[0-9]+\.[0-9]+(\+.*)?$ ]]
        (( BASH_REMATCH[1] >= 28 ))
        security=$("${profile[@]}" "${cli[@]}" info --format '{{json .SecurityOptions}}')
        [[ $security == *seccomp* && $security != *rootless* && $security != *userns* ]]
        ;;
    podman)
        cli=(podman --remote=false)
        [[ $("${profile[@]}" "${cli[@]}" info --format '{{.Host.Security.Rootless}}') == true ]]
        version=$("${profile[@]}" "${cli[@]}" version --format '{{.Client.Version}}')
        ;;
    *) exit 2 ;;
esac
echo "$engine $version"
bash tools/ci_install.sh trivy "$dest/bin"
export PATH="$dest/bin:$PATH"
bash tools/ci_scan.sh source "$dest/reports"
bash qa/regional-engine/build.sh "$dest"
scan=(trivy --config '' --cache-dir "$dest/trivy-cache" --timeout 5m)
opts=(--disable-telemetry --skip-version-check --ignorefile '' --no-progress)
inspect() {
    local name=$1 reference=$2 id input="$dest/$1.archive"
    shift 2
    "${profile[@]}" "${cli[@]}" pull --quiet "$reference" >/dev/null
    id=$("${profile[@]}" "${cli[@]}" image inspect "$reference" | python3 -c '
import json, sys
row, = json.load(sys.stdin)
assert row.get("Os", row.get("OS")) == "linux" and row["Architecture"] == "amd64"
print(row.get("Id", row.get("ID")))')
    [[ $id =~ ^(sha256:)?[a-f0-9]{64}$ ]]
    echo "$name $reference $id"
    if [[ $engine == podman ]]; then
        "${profile[@]}" "${cli[@]}" save --format oci-dir --output "$input" "$id"
    else
        "${profile[@]}" "${cli[@]}" image save --output "$input" "$id"
    fi
    "${scan[@]}" image --input "$input" "${opts[@]}" --exit-on-eol 1 --scanners vuln,license \
        --license-full --format json --output "$dest/reports/$name.json"
    "${scan[@]}" convert --format cyclonedx --output "$dest/reports/$name.cdx.json" "$dest/reports/$name.json"
    "${scan[@]}" version --format json > "$dest/reports/trivy-version.json"
    if ! "${scan[@]}" image --input "$input" "${opts[@]}" --secret-config '' --scanners secret \
        --image-config-scanners secret --format json --exit-code 1 >/dev/null 2>/dev/null; then
        echo 'Image secret check failed. Inspect privately.' >&2
        exit 1
    fi
    python3 tools/ci_scan_gate.py "$dest/reports/$name.json" "$@"
    printf '%s\n' "$id" > "$dest/$name.id"
}

peer=$(awk '$1=="FROM" && $4=="python" {print $2}' infrastructure/docker/Lab.Containerfile)
client=$(awk '$1=="FROM" {print $2}' infrastructure/docker/Containerfile)
[[ $peer =~ ^docker.io/library/python@sha256:[0-9a-f]{64}$ ]]
[[ $client =~ ^mcr.microsoft.com/dotnet/aspnet@sha256:[0-9a-f]{64}$ ]]
inspect peer "$peer" debian
inspect client "$client" ubuntu dotnet-core
sha256sum "$dest"/reports/*
"${profile[@]}" timeout --kill-after=90 210 python3 -IBu qa/regional-engine/driver.py \
    "$engine" "$dest" "$(<"$dest/peer.id")" "$(<"$dest/client.id")"

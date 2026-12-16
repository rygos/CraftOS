#!/usr/bin/env bash
set -euo pipefail
# Job control would put an asynchronous child in a new process group before setsid.
set +m

project_dir=$(cd -- "$(dirname -- "$0")" && pwd)
# global.json configures Microsoft.Testing.Platform from the repository root.
cd -- "$project_dir/../../.."

umask 077
scratch=$(cd -- "${TMPDIR:?Set TMPDIR to a private scratch directory}" && pwd -P)
work=$(mktemp -d "$scratch/craftos-pg.XXXXXXXX")
socket="$work/podman.sock"
endpoint="unix://$socket"
label="label=org.craftos.test.postgresql-run=${work##*/}"
graphroot="$work/data/containers/storage"
# Keep engine-generated Unix socket paths short as well as podman.sock.
runroot="$work/run/s"
service_pid=
test_pid=
private_store=false

# API pulls may fall back to XDG/HOME auth files regardless of a client auth file.
# Give every Podman command the same disposable profile and explicitly scoped store.
podman_env=(env -i "PATH=$PATH" "HOME=$work/home" "TMPDIR=$work"
    "XDG_CONFIG_HOME=$work/config" "XDG_RUNTIME_DIR=$work/run" "XDG_DATA_HOME=$work/data"
    "DOCKER_CONFIG=$work" "REGISTRY_AUTH_FILE=$work/auth.json")
# Our scratch profile has no systemd user bus; use cgroupfs explicitly.
engine=("${podman_env[@]}" podman --remote=false --root "$graphroot" --runroot "$runroot"
    --tmpdir "$work/p" --cgroup-manager=cgroupfs)

session_alive() {
    # Ignore dead children that have not yet been reaped by their new parent.
    ps -o stat= --sid "$1" | awk '$1 !~ /^Z/ { alive=1 } END { exit !alive }'
}

stop_session() {
    local pid=$1 i
    [[ -n "$pid" ]] || return 0
    kill -TERM -- "-$pid" 2>/dev/null || true
    for ((i = 0; i < 20; i++)); do
        session_alive "$pid" || break
        sleep 0.1
    done
    if session_alive "$pid"; then
        kill -KILL -- "-$pid" 2>/dev/null || true
        for ((i = 0; i < 20; i++)); do
            session_alive "$pid" || break
            sleep 0.1
        done
    fi
    session_alive "$pid" && return 1
    wait "$pid" 2>/dev/null || true
}

cleanup() {
    local status=$? containers container remove=true
    trap - EXIT
    trap '' INT TERM HUP
    set +e
    stop_session "$test_pid" || remove=false
    stop_session "$service_pid" || remove=false
    if [[ "$remove" != true ]]; then
        printf 'Could not stop the PostgreSQL test or Podman API session.\n' >&2
    elif [[ "$private_store" == true ]]; then
        local -a bounded=(timeout --kill-after=5 30 "${engine[@]}")
        if containers=$("${bounded[@]}" ps -aq --filter "$label" 2>> "$work/podman.log"); then
            if [[ -n "$containers" ]]; then
                printf 'Testcontainers left test containers; removing only resources for this run.\n' >&2
                while IFS= read -r container; do
                    "${bounded[@]}" rm -fv -- "$container" >> "$work/podman.log" 2>&1
                done <<< "$containers"
                ((status != 0)) || status=1
            fi
            if ! containers=$("${bounded[@]}" ps -aq 2>> "$work/podman.log") || [[ -n "$containers" ]]; then
                printf 'Could not verify an empty PostgreSQL test container store.\n' >&2
                remove=false
            fi
        else
            printf 'Could not list PostgreSQL test containers.\n' >&2
            remove=false
        fi
        # This store was verified below and belongs only to the current run. Reset
        # releases its image layers and rootless pause process before removing it.
        if [[ "$remove" == true ]] && ! "${bounded[@]}" system reset --force >> "$work/podman.log" 2>&1; then
            printf 'Could not release the private Podman store.\n' >&2
            remove=false
        fi
    fi
    if [[ "$remove" == true ]]; then
        rm -rf -- "$work" || remove=false
    fi
    if [[ "$remove" != true ]]; then
        printf 'PostgreSQL test cleanup incomplete; private directory: %s\n' "$work" >&2
        ((status != 0)) || status=1
    fi
    exit "$status"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
trap 'exit 129' HUP

mkdir -p "$work/"{home,config,run,data}
printf '{"auths":{}}\n' > "$work/auth.json"
printf '{"auths":{}}\n' > "$work/config.json"
version=$("${podman_env[@]}" podman --version 2>/dev/null) || version='Podman version unavailable'
fail_start() {
    printf 'Temporary Podman API did not start (%s): %s\n' "$version" "$1" >&2
    exit 1
}
if ! info=$(timeout --kill-after=5 30 "${engine[@]}" info \
        --format '{{.Host.Security.Rootless}} {{.Store.GraphRoot}} {{.Store.RunRoot}}' 2> "$work/podman.log"); then
    fail_start 'private storage initialization failed'
fi
[[ "$info" == "true $graphroot $runroot" ]] || fail_start 'expected rootless Podman with a private store'
private_store=true

setsid "${engine[@]}" system service --time=0 "$endpoint" >> "$work/podman.log" 2>&1 &
service_pid=$!
for ((i = 0; i < 50; i++)); do
    kill -0 "$service_pid" 2>/dev/null || fail_start 'service exited before readiness'
    if [[ -S "$socket" ]] && curl -q --fail --silent --max-time 1 --noproxy '*' \
        --unix-socket "$socket" http://localhost/_ping >/dev/null; then
        break
    fi
    sleep 0.1
done
((i < 50)) || fail_start 'Unix socket readiness check timed out'

# Ryuk requires a socket mount and a TCP callback, and is privileged by default.
# DisposeAsync and the run-scoped trap clean up without any of those permissions.
# Keep a stuck build/test or registry operation within the cleanup budget.
setsid timeout --foreground --kill-after=5 180 env -i HOME="$work" TMPDIR="$work" PATH="$PATH" DOTNET_ROOT="${DOTNET_ROOT:-}" \
    DOTNET_CLI_HOME="$work" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 \
    NUGET_PACKAGES="${NUGET_PACKAGES:-$HOME/.nuget/packages}" \
    DOCKER_CONFIG="$work" DOCKER_HOST="$endpoint" TESTCONTAINERS_RYUK_DISABLED=true \
    dotnet test --project "$project_dir/CraftOS.PostgreSql.Tests.csproj" \
    --configuration Release --no-build --no-restore "$@" &
test_pid=$!
# Bash runs traps immediately while waiting for an asynchronous command.
wait "$test_pid"

#!/bin/bash
# Test-only graph stage. The production OSRM image receives none of these files.
set -euo pipefail
export LC_ALL=C

port=5318
router=/build/osrm-routed
car=/src/osrm-backend-26.5.0/profiles/car.lua
router_pid=''
# The two admitted synthetic address points. No external service or host port.
pair='0.0010000,0.0020000;0.0190000,0.0020000'
island='0.0010000,0.0020000;0.0100000,0.0010000'
missing='0.0010000,0.0020000;0.2000000,0.2000000'

fail() { printf 'Regional proof: %s\n' "$*" >&2; exit 1; }

request_table() {
    # Fixed local-only socket and bounded response. No curl/package addition.
    # A network=none build namespace still has its own loopback.
    timeout 3 bash -ec '
        exec 3<>/dev/tcp/127.0.0.1/"$1"
        printf "GET /table/v1/driving/%s?annotations=duration&radiuses=60;60&skip_waypoints=true&generate_hints=false HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n" "$2" >&3
        head -c 4096 <&3
    ' -- "$port" "$1"
}

# Accept only actual finite directed table costs; no fallback, stale or partial response.
matrix() {
    local response=$1 body regexp
    [[ $response == HTTP/1.[01]' 200 OK'$'\r\n'* ]] || return 1
    [[ $response == *$'\r\n\r\n'* ]] || return 1
    body=${response#*$'\r\n\r\n'}
    [[ $body == *'"code":"Ok"'* && $body != *'"fallback_speed_cells"'* ]] || return 1
    regexp='"durations":\[\[0(\.0+)?[,]([0-9]+(\.[0-9]+)?)\],[\[]([0-9]+(\.[0-9]+)?)[,]0(\.0+)?\]\]'
    [[ $body =~ $regexp ]] || return 1
    local forward=${BASH_REMATCH[2]} reverse=${BASH_REMATCH[4]}
    awk -v a="$forward" -v b="$reverse" 'BEGIN {exit !(a > 0 && b > 0 && a < 86400 && b < 86400)}' || return 1
    printf '%s %s\n' "$forward" "$reverse"
}

cleanup() {
    if [[ -n $router_pid ]]; then
        kill -TERM "$router_pid" 2>/dev/null || true
        wait "$router_pid" 2>/dev/null || true
        router_pid=''
    fi
}

stop_router() {
    kill -0 "$router_pid" || fail 'router exited unexpectedly'
    kill -TERM "$router_pid"
    wait "$router_pid" || true
    router_pid=''
    if request_table "$pair" >/dev/null 2>&1; then
        fail 'router answered after planned stop'
    fi
}

start_router() {
    local graph=$1 result=''
    "$router" --ip 127.0.0.1 --port "$port" --threads 1 --algorithm mld \
        --max-table-size 6 --verbosity NONE "${graph}.osrm" >"${graph}.router.log" 2>&1 &
    router_pid=$!
    for _ in {1..100}; do
        if ! kill -0 "$router_pid" 2>/dev/null; then
            cat "${graph}.router.log" >&2
            fail 'router did not start'
        fi
        if result=$(request_table "$pair" 2>/dev/null); then
            if ! matrix "$result"; then fail 'invalid directed table response'; fi
            return
        fi
        sleep 0.1
    done
    cat "${graph}.router.log" >&2
    fail 'router not ready'
}

main() {
    cd /build/region-proof
    trap cleanup EXIT
    trap 'exit 143' TERM HUP
    trap 'exit 130' INT
    sha256sum --strict -c SHA256SUMS
    # Compare against the same independently tested pinned native router binary.
    printf '%s  %s\n' '2c8f3cf3a6f48f6b07cf9b39d3a93e76a6c5721e0e5d61048b2a46eb149e6d6c' "$router" \
        | sha256sum --strict -c -
    for graph in covered clipped; do
        /build/osrm-extract -t 2 -p "$car" "${graph}.osm.pbf"
        /build/osrm-partition -t 2 "${graph}.osrm"
        /build/osrm-customize -t 2 "${graph}.osrm"
    done

    # Do NOT start the router in a command substitution: keep PID ownership
    # and lifecycle in this exact shell for deterministic teardown.
    local covered clipped response body
    start_router covered > covered.table
    covered=$(<covered.table)
    response=$(request_table "$missing") || fail 'missing snap request failed'
    [[ $response == HTTP/1.[01]' 400 '* && $response == *'"code":"NoSegment"'* &&
        $response != *'"durations"'* ]] || fail 'missing snap yielded usable table'
    response=$(request_table "$island") || fail 'island request failed'
    body=${response#*$'\r\n\r\n'}
    [[ $body != *'"fallback_speed_cells"'* ]] || fail 'island used guessed durations'
    local disconnected
    if [[ $response == HTTP/1.[01]' 200 OK'$'\r\n'* ]]; then
        disconnected=null
        [[ $body == *'"code":"Ok"'* && $body =~ '"durations":\[\[0(\.0+)?,null\],\[null,0(\.0+)?\]\]' ]] \
            || fail 'disconnected road yielded fabricated reachability'
    else
        disconnected=NoTable
        [[ $response == HTTP/1.[01]' 400 '* && $body == *'"code":"NoTable"'* &&
            $body != *'"durations"'* ]] || fail 'unexpected disconnected-road result'
    fi
    stop_router
    start_router clipped > clipped.table
    clipped=$(<clipped.table)
    stop_router

    # Both address points snap and both matrices have finite durations. The
    # one-way outside shortcut must improve ONLY the permitted direction.
    local cover_a cover_b clip_a clip_b
    read -r cover_a cover_b <<< "$covered"
    read -r clip_a clip_b <<< "$clipped"
    awk -v ca="$cover_a" -v cb="$cover_b" -v la="$clip_a" -v lb="$clip_b" '
      BEGIN {
        delta = cb - lb; if (delta < 0) delta = -delta
        exit !(ca < la * 0.8 && ca < cb * 0.8 && delta <= 10)
      }' || fail "expected one-way coverage impact, covered=$covered clipped=$clipped"
    # Only small synthetic test evidence goes to the runtime image, never the
    # graphs/scripts. The running lab verifies this against its exact fixtures.
    {
        printf 'schema=1\nrouter_sha256=%s\ncovered=%s\nclipped=%s\nmissing=NoSegment\ndisconnected=%s\nstopped=unavailable\n' \
            '2c8f3cf3a6f48f6b07cf9b39d3a93e76a6c5721e0e5d61048b2a46eb149e6d6c' "$covered" "$clipped" "$disconnected"
        cat SHA256SUMS
    } > proof.txt
    printf 'ok - synthetic regional graph (A->B B->A seconds): covered=%s clipped=%s; missing snap, disconnected, stopped router\n' \
        "$covered" "$clipped"
}

if [[ ${BASH_SOURCE[0]} == "$0" ]]; then
    main
fi

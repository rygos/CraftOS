#!/usr/bin/env bash
# Opt-in rootless development stack. No Grafana credentials in Podman argv or container configuration.
set -euo pipefail

here=$(cd -- "$(dirname -- "$0")" && pwd -P)
collector=docker.io/otel/opentelemetry-collector-contrib@sha256:cdae41ea60d3fda9039c190dfa63a520258087b16cfaef4aae5e4777ba739a5f
prometheus=docker.io/prom/prometheus@sha256:a6f2ddb4d32d78318cb4b13444db5bc15121785be19b74599ae1067a9a20761c
grafana=docker.io/grafana/grafana@sha256:0dcf4655bb133fe9f477dadc16c89b28d3da234b4598221ea693c391ac0d68b2
name=${CRAFTOS_MONITORING_NAME:-craftos-monitoring}
otlp=${CRAFTOS_MONITORING_OTLP_PORT:-14318}
ui=${CRAFTOS_MONITORING_GRAFANA_PORT:-13000}
label=org.craftos.monitoring=local
secret=$name-grafana-admin
engine=(podman --remote=false)

fail() { printf '%s\n' "$1" >&2; exit 1; }
[[ $name =~ ^craftos-monitoring(-[a-z0-9]{1,24})?$ ]] || fail 'Invalid CRAFTOS_MONITORING_NAME.'
for port in "$otlp" "$ui"; do
    if [[ ! $port =~ ^[1-9][0-9]{3,4}$ ]] || ((port < 1024 || port > 65535)); then
        fail 'Invalid monitoring port.'
    fi
done
[[ $otlp != "$ui" ]] || fail 'Monitoring ports must differ.'
[[ $("${engine[@]}" info --format '{{.Host.Security.Rootless}}') == true ]] || fail 'Rootless Podman is required.'

# Serialize same-name operations even when called from different checkouts.
runroot=$("${engine[@]}" info --format '{{.Store.RunRoot}}')
[[ $runroot == /* && -d $runroot && -O $runroot ]] || fail 'Expected a private Podman run root.'
lockdir=$runroot/craftos-monitoring-locks
(umask 077; mkdir -p -- "$lockdir")
[[ ! -L $lockdir && -O $lockdir && $(stat -c '%a' -- "$lockdir") == 700 ]] || fail 'Invalid monitoring lock directory.'
exec 9>"$lockdir/$name.lock"
flock -w 15 9 || fail 'Another monitoring operation is in progress.'

# Podman may spawn long-lived monitors. They must not inherit the lifecycle lock.
podman_run() { "${engine[@]}" run "$@" 9>&-; }
remove_pod() { "${engine[@]}" pod rm --force "$1" >/dev/null; }
remove_secret() { "${engine[@]}" secret rm "$1" >/dev/null; }

case ${1:-} in
  up)
    [[ $# == 2 ]] || fail 'Usage: monitoring.sh up <private Grafana password file>'
    # Validate exactly the bytes passed to Podman. Keep them out of argv and env.
    set +x
    unset password
    password=$(python3 - "$2" <<'PY'
import os
import re
import stat
import sys

try:
    with os.fdopen(os.open(sys.argv[1], os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK), 'rb') as stream:
        info = os.fstat(stream.fileno())
        if not stat.S_ISREG(info.st_mode) or info.st_uid != os.getuid() or stat.S_IMODE(info.st_mode) != 0o600:
            raise ValueError()
        value = stream.read(258).removesuffix(b'\n')
        if not re.fullmatch(rb'[!-~]{24,256}', value):
            raise ValueError()
        sys.stdout.buffer.write(value)
except (OSError, ValueError):
    sys.exit(1)
PY
    ) || fail 'Use a private regular file (0600) containing a generated 24–256 byte ASCII password without whitespace.'
    pod_id=
    secret_id=
    # Invoked by the EXIT trap.
    # shellcheck disable=SC2329
    cleanup() {
        local rc=$?
        trap - EXIT
        if ((rc != 0)); then
            if [[ -n $pod_id ]]; then remove_pod "$pod_id" || true; fi
            if [[ -n $secret_id ]]; then remove_secret "$secret_id" || true; fi
        fi
        exit "$rc"
    }
    trap cleanup EXIT
    trap 'exit 130' INT
    trap 'exit 143' TERM
    pod_id=$("${engine[@]}" pod create --name "$name" --label "$label" \
        -p "127.0.0.1:$otlp:4318" -p "127.0.0.1:$ui:3000")
    secret_id=$(printf '%s' "$password" | "${engine[@]}" secret create --label "$label" "$secret" -)
    unset password
    config=(--pod "$pod_id" --pull=never --cap-drop=ALL --security-opt no-new-privileges)
    podman_run -d "${config[@]}" --name "$name-collector" --memory=256m --read-only \
        -v "$here/collector.yaml:/etc/otelcol-contrib/config.yaml:ro,z" "$collector" >/dev/null
    podman_run -d "${config[@]}" --name "$name-prometheus" --memory=256m --read-only \
        --tmpfs /prometheus:rw,noexec,nosuid,nodev,size=96m,mode=1777 \
        -v "$here/prometheus.yaml:/etc/prometheus/prometheus.yml:ro,z" "$prometheus" \
        --config.file=/etc/prometheus/prometheus.yml --web.listen-address=127.0.0.1:9090 \
        --storage.tsdb.path=/prometheus --storage.tsdb.retention.time=1h --storage.tsdb.retention.size=64MB >/dev/null
    podman_run -d "${config[@]}" --name "$name-grafana" --memory=384m --read-only \
        --tmpfs /var/lib/grafana:rw,noexec,nosuid,nodev,size=64m,mode=1777 \
        --secret "$secret,type=mount,target=grafana-admin,uid=472,mode=0400" \
        -e GF_SECURITY_ADMIN_PASSWORD__FILE=/run/secrets/grafana-admin \
        -e GF_USERS_ALLOW_SIGN_UP=false -e GF_AUTH_ANONYMOUS_ENABLED=false \
        -e GF_INSTALL_PLUGINS= -e GF_PLUGINS_PREINSTALL= -e GF_PLUGINS_PREINSTALL_DISABLED=true \
        -e GF_PLUGINS_DISABLE_PLUGINS=jaeger \
        -e GF_ANALYTICS_REPORTING_ENABLED=false -e GF_ANALYTICS_CHECK_FOR_UPDATES=false \
        -e GF_ANALYTICS_CHECK_FOR_PLUGIN_UPDATES=false -e GF_NEWS_NEWS_FEED_ENABLED=false \
        -e GF_LOG_MODE=console \
        -v "$here/grafana:/etc/grafana/provisioning:ro,z" \
        -v "$here/dashboards:/etc/grafana/craftos-dashboards:ro,z" "$grafana" >/dev/null
    for ((attempt=0; attempt<60; attempt++)); do
        if timeout 3s "${engine[@]}" exec "$name-prometheus" /bin/sh -ec '
            wget -q -T 1 -O /dev/null http://127.0.0.1:13133/ &&
            wget -q -T 1 -O /dev/null http://127.0.0.1:9090/-/ready' >/dev/null 2>&1 &&
            curl -q --noproxy '*' -fsS --max-time 1 "http://127.0.0.1:$ui/api/health" >/dev/null 2>&1; then
            printf 'Grafana: http://127.0.0.1:%s · OTLP: http://127.0.0.1:%s\n' "$ui" "$otlp"
            exit 0
        fi
        sleep 0.25
    done
    fail 'Collector, Prometheus or Grafana did not become ready; the monitoring pod is being removed.'
    ;;
  down)
    [[ $# == 1 ]] || fail 'Usage: monitoring.sh down'
    # Existence exit 1 is normal; engine errors must fail closed.
    pod_id=
    secret_id=
    if "${engine[@]}" pod exists "$name"; then
        read -r pod_id owner <<< "$("${engine[@]}" pod inspect --format '{{.Id}} {{index .Labels "org.craftos.monitoring"}}' "$name")"
        [[ -n $pod_id && $owner == local ]] || fail 'Will not remove a pod not marked as CraftOS monitoring.'
    elif [[ $? != 1 ]]; then
        fail 'Could not verify the monitoring pod.'
    fi
    if "${engine[@]}" secret exists "$secret"; then
        read -r secret_id owner <<< "$("${engine[@]}" secret inspect --format '{{.ID}} {{index .Spec.Labels "org.craftos.monitoring"}}' "$secret")"
        [[ -n $secret_id && $owner == local ]] || fail 'Will not remove a secret not marked as CraftOS monitoring.'
    elif [[ $? != 1 ]]; then
        fail 'Could not verify the monitoring secret.'
    fi
    if [[ -n $pod_id ]]; then remove_pod "$pod_id"; fi
    if [[ -n $secret_id ]]; then remove_secret "$secret_id"; fi
    ;;
  *) fail 'Usage: monitoring.sh {up <private Grafana password file>|down}' ;;
esac

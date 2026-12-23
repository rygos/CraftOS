#!/usr/bin/env bash
set -euo pipefail
engine=$1
run="craftos-viewer-${GITHUB_RUN_ID:?}-${GITHUB_RUN_ATTEMPT:?}-$engine"
label="io.craftos.mobile-lab.run=$run"
cli=("$engine")
source infrastructure/mobile-lab/host-guards.sh
safe=(--cap-drop ALL --security-opt no-new-privileges)
user=()
network_args=(--driver bridge)
if [[ $engine == docker ]]; then
  version=$("$engine" version --format '{{.Server.Version}}')
  [[ ${version%%.*} -ge 28 ]]
  network_args+=(--opt com.docker.network.bridge.host_binding_ipv4=127.0.0.1 --opt com.docker.network.bridge.gateway_mode_ipv4=nat --ipv6=false --opt com.docker.network.bridge.enable_icc=false --opt com.docker.network.bridge.enable_ip_masquerade=false)
else
  [[ $("$engine" info --format '{{.Host.Security.Rootless}}') == true ]]
  user+=(--userns=keep-id:uid=1654,gid=1654)
  network_args+=(--disable-dns --opt isolate=true)
fi
emulator="$run-emulator"
viewer="$run-viewer"
target="$run-target"
net="$run-network"
vol="$run-view"
emulator_id= viewer_id= target_id=
created_e=no created_v=no created_t=no created_net=no created_vol=no
netns_snapshot() {
  local dir="/run/user/$EUID/netns"
  if [[ -d $dir ]]; then find "$dir" -maxdepth 1 -name 'netns-*' -printf '%f\n' | sort; fi
}
netns_before=
[[ $engine != podman ]] || netns_before=$(netns_snapshot)
cleanup() {
  local rc=$?
  trap - EXIT INT TERM
  set +e
  remove_owned container "$target_id" "$created_t" || rc=1
  remove_owned container "$viewer_id" "$created_v" || rc=1
  remove_owned container "$emulator_id" "$created_e" || rc=1
  remove_owned network "$net" "$created_net" || rc=1
  remove_owned volume "$vol" "$created_vol" || rc=1
  exit "$rc"
}
trap cleanup EXIT
trap 'exit 143' TERM
trap 'exit 130' INT
for x in "$emulator" "$viewer" "$target"; do unused container "$x"; done
unused network "$net"; unused volume "$vol"
"$engine" build -t "$run" -f qa/mobile-viewer-network/Containerfile qa/mobile-viewer-network
"$engine" volume create --label "$label" "$vol" >/dev/null
owned volume "$vol"; created_vol=yes
"$engine" network create --label "$label" "${network_args[@]}" "$net" >/dev/null
owned network "$net"; created_net=yes
rw="$vol:/view"
if [[ $engine == podman ]]; then rw+=:U; else
  "$engine" run --rm --network none --cap-drop ALL --cap-add CHOWN --security-opt no-new-privileges --user 0:0 -v "$rw" "$run" bash -ec 'chown 0:0 /view; chmod 0700 /view; chown 1654:1654 /view'
fi
emulator_id=$("$engine" run -d --name "$emulator" --label "$label" --network none "${safe[@]}" "${user[@]}" --user 1654:1654 -v "$rw" "$run" python3 /opt/echo.py)
owned_container "$emulator_id"; created_e=yes
for i in {1..20}; do
  "$engine" exec "$emulator_id" test -S /view/probe.sock && break
  sleep 1
done
"$engine" exec "$emulator_id" test -S /view/probe.sock
# Temporary synthetic peer only for this QA test: the viewer process
# attempts new connections after seccomp, which must be denied at socket().
target_id=$("$engine" run -d --name "$target" --label "$label" --network "$net" "${safe[@]}" "${user[@]}" --user 1654:1654 "$run" python3 -c 'import signal,sys,http.server; signal.signal(signal.SIGTERM,lambda *_:sys.exit(0)); http.server.HTTPServer(("0.0.0.0",6092),http.server.SimpleHTTPRequestHandler).serve_forever()')
owned_container "$target_id"; created_t=yes
target_ip=$("$engine" inspect --format '{{range .NetworkSettings.Networks}}{{.IPAddress}}{{end}}' "$target_id")
gateway=$("$engine" inspect --format '{{range .NetworkSettings.Networks}}{{.Gateway}}{{end}}' "$target_id")
[[ $target_ip =~ ^[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+$ ]]
[[ $gateway =~ ^[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+$ ]]
host_ip=$(hostname -I | awk '{print $1}')
[[ $host_ip =~ ^[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+$ && $host_ip != 127.* ]]
# No additional capabilities; filter is loaded by the nonroot process itself.
viewer_id=$("$engine" run -d --name "$viewer" --label "$label" --network "$net" "${safe[@]}" "${user[@]}" --user 1654:1654 -e "CRAFTOS_QA_PROBE_TARGET=$target_ip" -e "CRAFTOS_QA_GATEWAY=$gateway" -e "CRAFTOS_QA_HOST_IP=$host_ip" -v "$vol:/view:ro" -p 127.0.0.1:6081:6080 "$run" python3 /opt/viewer.py)
owned_container "$viewer_id"; created_v=yes
for i in {1..20}; do
  if "$engine" logs "$viewer_id" 2>&1 | grep -q 'Landlock accepted FD probe waiting'; then break; fi
  sleep 1
done
if ! "$engine" logs "$viewer_id" 2>&1 | grep -q 'Landlock accepted FD probe waiting'; then
  report_owned_failure "$viewer_id" viewer
  exit 1
fi
python3 - <<'PYPROBE'
import socket
with socket.create_connection(("127.0.0.1",6081),timeout=5) as s:
    s.settimeout(5)
    try: s.recv(1)
    except (ConnectionResetError,TimeoutError): pass
PYPROBE
for i in {1..30}; do
  if curl --noproxy '*' -fsS --max-time 2 http://127.0.0.1:6081/vnc.html >/dev/null 2>&1; then break; fi
  sleep 1
done
if ! curl --noproxy '*' -fsS --max-time 2 http://127.0.0.1:6081/vnc.html >/dev/null; then
  report_owned_failure "$viewer_id" viewer
  exit 1
fi
[[ $("$engine" port "$viewer_id" 6080/tcp) == '127.0.0.1:6081' ]]
[[ -z $("$engine" port "$emulator_id") ]]
"$engine" exec --user 1654:1654 "$viewer_id" bash -ec '
  grep -Eq "^CapEff:[[:space:]]+0+$" /proc/1/status
  grep -Eq "^CapBnd:[[:space:]]+0+$" /proc/1/status
  grep -Eq "^NoNewPrivs:[[:space:]]+1$" /proc/1/status
'
owned_container "$viewer_id"
"$engine" logs "$viewer_id" 2>&1 | grep -F 'Cap-free seccomp proof: AF_INET/INET6 TCP+UDP, NETLINK/PACKET/VSOCK and new TCP blocked; AF_UNIX allowed; io_uring and pidfd_getfd denied'
"$engine" logs "$viewer_id" 2>&1 | grep -E 'Landlock ABI|Existing listening FD|Existing accepted FD|Landlock existing FD regressions proved'
echo 'Filter marker confirmed before WebSocket interaction'
node --input-type=module <<'JS'
const ws=new WebSocket('ws://127.0.0.1:6081/websockify','binary');
ws.binaryType='arraybuffer';
let verified=false;
const timer=setTimeout(()=>{ws.close();process.exit(1)},10000);
ws.onopen=()=>ws.send(new Uint8Array([19,22,44,55]));
ws.onmessage=e=>{
  if(Buffer.compare(Buffer.from(e.data),Buffer.from([19,22,44,55]))!==0)process.exit(1);
  verified=true; clearTimeout(timer);
  console.log('Loopback WebSocket to private Unix echo verified');
  ws.close();
  setTimeout(()=>process.exit(0),1000);
};
ws.onerror=()=>{if(!verified)process.exit(1)};
ws.onclose=()=>process.exit(verified?0:1);
JS
echo 'WebSocket client acknowledged exact echoed bytes and completed'
host_ip=$(hostname -I | awk '{print $1}')
[[ $host_ip =~ ^[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+$ && $host_ip != 127.* ]]
if curl --noproxy '*' -fsS --connect-timeout 2 --max-time 3 "http://$host_ip:6081/vnc.html" >/dev/null 2>&1; then
  echo 'Unexpected nonloopback HTTP access' >&2
  exit 1
fi
echo 'Nonloopback HTTP denied'
echo 'Loopback binding, nonroot PID1, zero capabilities and irreversible socket filter verified'
remove_owned container "$target_id" yes; created_t=no
remove_owned container "$viewer_id" yes; created_v=no
remove_owned container "$emulator_id" yes; created_e=no
remove_owned network "$net" yes; created_net=no
remove_owned volume "$vol" yes; created_vol=no
unused container "$target_id"; unused container "$viewer_id"; unused container "$emulator_id"
unused network "$net"; unused volume "$vol"
if [[ $engine == podman ]]; then
  for i in {1..10}; do [[ $(netns_snapshot) == "$netns_before" ]] && break; sleep 1; done
  [[ $(netns_snapshot) == "$netns_before" ]]
fi
echo 'Scoped tiny QA resources removed'

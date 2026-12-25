#!/usr/bin/env bash
# Independent #338 exact SDK target build/scan only. No container runtime,
# KVM, ADB, APK, CA, socket/listener, normal app or host changes.
set -euo pipefail
umask 077
cd -P -- "$(dirname -- "${BASH_SOURCE[0]}")/../.."
[[ $# == 0 && $(uname -s) == Linux && $(uname -m) == x86_64 && $EUID -ne 0 ]]
[[ ! -L infrastructure && ! -L infrastructure/mobile-lab && ! -L infrastructure/mobile-lab/host-guards.sh && ! -L infrastructure/mobile-lab/https-channel-guards.sh ]]
source infrastructure/mobile-lab/host-guards.sh
unset TAR_OPTIONS
die() { printf 'FAIL synthetic SDK build: %s\n' "$1" >&2; exit 1; }
[[ -z ${DOCKER_CONTEXT:-} && -z ${BUILDX_BUILDER:-} && -z ${BUILDX_CONFIG:-} && -z ${BUILDKIT_HOST:-} &&
   -z ${CONTAINER_HOST:-} && -z ${CONTAINER_CONNECTION:-} ]] || die 'custom engine selection'
[[ $(command -v docker) == /usr/bin/docker ]] || die 'already-present Docker unavailable'
[[ -z ${DOCKER_HOST:-} || $DOCKER_HOST == unix:///var/run/docker.sock ]] || die 'custom Docker endpoint'
endpoint=/var/run/docker.sock
[[ -S $endpoint && ! -L $endpoint && -r $endpoint && -w $endpoint ]] || die 'existing local Docker socket unavailable'
[[ -n ${RUNNER_TEMP:-} && -d $RUNNER_TEMP && ! -L $RUNNER_TEMP ]] || die 'private hosted scratch unavailable'
scratch=$(mktemp -d "$RUNNER_TEMP/qa-338-sdk-scan.XXXXXXXX")
[[ -d $scratch && ! -L $scratch && $(stat -c '%u:%a' "$scratch") == "$EUID:700" ]] || die 'private scratch ownership'
scratch_stamp=$(stat -c '%d:%i:%u:%a' "$scratch")
cli=() raw_cli=() daemon_id= socket_stamp=
run= image= created_image=no baseline=
base=docker.io/library/ubuntu@sha256:2cdbdced2e493da98397988c0b9d4da21e8d4e4294a9bda51ee17d2df95e246a
socket_observation() {
  [[ -S $endpoint && ! -L $endpoint && -r $endpoint && -w $endpoint ]] || return 1
  stat -c '%d:%i:%u:%g:%a' -- "$endpoint"
}
daemon_same() {
  local before after seen
  before=$(socket_observation) && [[ $before == "$socket_stamp" ]] || return 1
  seen=$("${raw_cli[@]}" info --format '{{.ID}}' 2>/dev/null) || return 1
  after=$(socket_observation) || return 1
  [[ $before == "$after" && $seen == "$daemon_id" ]]
}
docker_checked() {
  local status=0
  daemon_same || return 1
  "${raw_cli[@]}" "$@" || status=$?
  daemon_same || return 1
  return "$status"
}
network_snapshot() {
  "${cli[@]}" network ls --no-trunc --format '{{.ID}}' | LC_ALL=C sort
}
absent_image() {
  local listed rc
  listed=$("${cli[@]}" image ls -a --no-trunc --format '{{.ID}}' 2>/dev/null) || return 1
  if grep -Fxq -- "sha256:${image#sha256:}" <<< "$listed"; then return 1; else rc=$?; fi
  [[ $rc == 1 ]]
}
image_owned() {
  local observed
  [[ $image =~ ^(sha256:)?[a-f0-9]{64}$ ]] || return 1
  observed=$("${cli[@]}" image inspect --format '{{.Id}}|{{index .Config.Labels "io.craftos.mobile-lab.run"}}' "$image" 2>/dev/null) || return 1
  local actual=${observed%|*}
  [[ ${actual#sha256:} == "${image#sha256:}" && ${observed##*|} == "$run" && $observed != *$'\n'* ]]
}
cleanup() {
  local rc=$? clean=0 now remaining i
  trap - EXIT
  trap '' INT TERM HUP
  set +e
  if [[ ${#cli[@]} -gt 0 ]]; then
    if [[ $created_image == yes ]]; then
      image_owned && "${cli[@]}" image rm --no-prune "$image" >"$scratch/cleanup-image.log" 2>&1 && absent_image || clean=1
    fi
    if [[ -n $run ]]; then
      remaining=$("${cli[@]}" ps -a --filter "label=io.craftos.mobile-lab.run=$run" --format '{{.ID}}' 2>/dev/null) && [[ -z $remaining ]] || clean=1
      remaining=$("${cli[@]}" image ls -a --filter "label=io.craftos.mobile-lab.run=$run" --format '{{.ID}}' 2>/dev/null) && [[ -z $remaining ]] || clean=1
    fi
    if [[ $baseline == yes ]]; then
      for i in {0..10}; do
        if network_snapshot >"$scratch/networks-after" && cmp -s "$scratch/networks-before" "$scratch/networks-after"; then
          break
        fi
        [[ $i == 10 ]] || sleep 1
      done
      cmp -s "$scratch/networks-before" "$scratch/networks-after" || clean=1
    fi
  fi
  # Only the new exact scratch path. Do not remove any unknown resource or
  # prune shared caches; the pinned public base may remain in runner cache.
  if [[ -d $scratch && ! -L $scratch && $(stat -c '%d:%i:%u:%a' "$scratch") == "$scratch_stamp" ]]; then
    rm -rf -- "$scratch" >/dev/null 2>&1 || clean=1
    [[ ! -e $scratch && ! -L $scratch ]] || clean=1
  else clean=1; fi
  if [[ $clean == 0 && $baseline == yes ]]; then printf '%s\n' 'PASS own SDK image cleanup and engine network baseline';
  elif [[ $clean == 0 ]]; then printf '%s\n' 'Cleanup passed; engine network baseline not established';
  else printf '%s\n' 'FAIL scoped cleanup'; rc=1; fi
  exit "$rc"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM HUP
make_profile
raw_cli=("${profile[@]}" /usr/bin/docker --host "unix://$endpoint")
socket_stamp=$(socket_observation) || die 'existing socket identity'
[[ $socket_stamp =~ ^[0-9]+:[1-9][0-9]*:0:[0-9]+:660$ ]] || die 'ordinary socket metadata'
daemon_id=$("${raw_cli[@]}" info --format '{{.ID}}' 2>/dev/null) || die 'existing daemon identity'
[[ $daemon_id =~ ^[A-Za-z0-9:-]{8,128}$ ]] && daemon_same || die 'existing daemon identity'
cli=(docker_checked)
version=$("${cli[@]}" version --format '{{.Client.Version}}|{{.Server.Version}}' 2>/dev/null) || die 'engine version unavailable'
[[ $version == '28.0.4|28.0.4' ]] || die 'exact existing client and server 28.0.4 required'
security=$("${cli[@]}" info --format '{{json .SecurityOptions}}' 2>/dev/null) || die 'daemon security metadata'
/usr/bin/python3 -I -B - "$security" <<'PY' || die 'ordinary daemon required'
import json,sys
opts=json.loads(sys.argv[1])
assert isinstance(opts,list) and opts and all(isinstance(item,str) for item in opts)
assert not any(item.split(",")[0] in ("name=rootless","name=userns") for item in opts)
PY
[[ $("${cli[@]}" buildx inspect default 2>/dev/null | awk '$1=="Driver:" {print $2}') == docker ]] || die 'local default buildx driver'
network_snapshot >"$scratch/networks-before" || die 'network baseline unavailable'
baseline=yes
run="craftos-mobile-qa-$(od -An -N16 -tx1 /dev/urandom | tr -d ' \n')"
[[ $run =~ ^craftos-mobile-qa-[a-f0-9]{32}$ ]] || die 'run identity'
label="io.craftos.mobile-lab.run=$run"
printf '%s\n' 'PASS existing ordinary local Docker 28.0.4 client/server and private profile'
mkdir "$scratch/context" "$scratch/reports" "$scratch/trivy-cache" "$scratch/tmp"
export TMPDIR="$scratch/tmp"
step() {
  local stage=$1
  shift
  if "$@" >"$scratch/$stage.log" 2>&1; then printf 'PASS %s\n' "$stage"; else printf 'FAIL %s\n' "$stage"; return 1; fi
}
sdk_context() {
  /usr/bin/python3 -I -B - "$PWD" "$scratch/context" "$1" <<'PY'
import hashlib, os, pathlib, stat, sys
root,context=map(pathlib.Path,sys.argv[1:3])
action=sys.argv[3]
pins={"infrastructure/mobile-lab/Containerfile":"f37b000eb12568eb6c0491bdda69a92a3414d70f",
      "infrastructure/mobile-lab/sdk.lock":"a2d1ee4c3de444d5b6e6f8748634d121a86c993b",
      "infrastructure/mobile-lab/sdk-metadata.json":"6f17682f91dce730167163774535c1e2dbf0967d",
      "infrastructure/mobile-lab/sdk_metadata.py":"b88e7293be16e82c7ac9647bb8b11bf1a9dd13c3",
      "infrastructure/mobile-lab/install-sdk.sh":"7ef086fb4020e9236e7c895c9f723b1d5841947c",
      "tools/ci_install.sh":"8fa9dac9a99536844063d3e25ee3c7914a9050f6"}
def read(path):
    assert path.is_absolute() and path.resolve(strict=True)==path
    fd=os.open(path,os.O_RDONLY|os.O_NOFOLLOW|os.O_NONBLOCK)
    with os.fdopen(fd,"rb") as stream:
        info=os.fstat(stream.fileno())
        assert stat.S_ISREG(info.st_mode) and info.st_nlink==1 and 0<info.st_size<=1024*1024
        value=stream.read(1024*1024+1)
        assert len(value)==info.st_size
        return value
def git_blob(value):
    return hashlib.sha1(b"blob "+str(len(value)).encode()+b"\0"+value).hexdigest()
info=context.lstat()
assert context.is_absolute() and context.resolve()==context and stat.S_ISDIR(info.st_mode)
assert info.st_uid==os.geteuid() and stat.S_IMODE(info.st_mode)==0o700
assert action in ("stage","verify")
if action=="stage":
    assert not list(context.iterdir())
for name,digest in pins.items():
    source=read(root/name)
    assert git_blob(source)==digest
    path=context/name
    if action=="stage":
        path.parent.mkdir(parents=True,exist_ok=True)
        fd=os.open(path,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o644)
        with os.fdopen(fd,"wb") as stream:
            stream.write(source)
            os.fchmod(stream.fileno(),0o644)
    assert git_blob(read(path))==digest and stat.S_IMODE(path.lstat().st_mode)==0o644
assert {p.relative_to(context).as_posix() for p in context.rglob("*") if p.is_file()}==set(pins)
assert not any(p.is_symlink() for p in context.rglob("*"))
PY
}
# Diagnostic-only QA: the original exact scanner and exit-code are unchanged.
# Capture JSON privately; publish only a bounded fixed taxonomy after validating identity.
secret_summary() {
  /usr/bin/python3 -I -B - "$@" <<'PY'
import json, os, stat, sys
LIMIT = 16 * 1024 * 1024
MAX = 99999
RULES = ("private-key", "github-app-token", "github-fine-grained-pat", "gcp-service-account")
def unique(pairs):
    out = {}
    for key, value in pairs:
        if key in out:
            raise ValueError()
        out[key] = value
    return out
def reject_constant(_):
    raise ValueError()
def summarize(raw, image):
    report = json.loads(raw, object_pairs_hook=unique, parse_constant=reject_constant)
    if not isinstance(report, dict) or report.get("ArtifactType") != "container_image":
        raise ValueError()
    meta = report.get("Metadata")
    if not isinstance(meta, dict) or meta.get("ImageID") != image:
        raise ValueError()
    results = report.get("Results")
    if results is None:
        results = []
    if not isinstance(results, list) or len(results) > MAX:
        raise ValueError()
    counts = dict.fromkeys(RULES, 0)
    counts["other"] = 0
    total = 0
    for result in results:
        if not isinstance(result, dict):
            raise ValueError()
        findings = result.get("Secrets")
        if findings is None:
            continue
        if not isinstance(findings, list):
            raise ValueError()
        for finding in findings:
            if not isinstance(finding, dict) or not isinstance(finding.get("RuleID"), str) or not finding["RuleID"]:
                raise ValueError()
            rule = finding["RuleID"]
            counts[rule if rule in RULES else "other"] += 1
            total += 1
            if total > MAX:
                raise ValueError()
    return total, counts
def read_report(path):
    fd = os.open(path, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK)
    with os.fdopen(fd, "rb") as stream:
        info = os.fstat(stream.fileno())
        if not stat.S_ISREG(info.st_mode) or info.st_nlink != 1 or info.st_uid != os.geteuid() or stat.S_IMODE(info.st_mode) != 0o600 or not 0 < info.st_size <= LIMIT:
            raise ValueError()
        raw = stream.read(LIMIT+1)
        after = os.fstat(stream.fileno())
        if len(raw) != info.st_size or (after.st_dev, after.st_ino, after.st_uid, after.st_mode, after.st_nlink, after.st_size, after.st_mtime_ns, after.st_ctime_ns) != (info.st_dev, info.st_ino, info.st_uid, info.st_mode, info.st_nlink, info.st_size, info.st_mtime_ns, info.st_ctime_ns):
            raise ValueError()
        return raw
if sys.argv[1:] == ["fixture"]:
    image = "synthetic-fixed-image"
    base = {"ArtifactType":"container_image","Metadata":{"ImageID":image}}
    report = dict(base, Results=[{"Secrets":[{"RuleID":"private-key","Match":"private-fixture"}, {"RuleID":"unknown-fixture","Target":"private-fixture"}]}])
    assert summarize(json.dumps(report), image) == (2, {"private-key":1,"github-app-token":0,"github-fine-grained-pat":0,"gcp-service-account":0,"other":1})
    assert summarize(json.dumps(base),image)[0] == 0
    for bad in (b"{", b'{"ArtifactType":"a","ArtifactType":"b"}', json.dumps(dict(base, Metadata={"ImageID":"other"})), json.dumps(dict(base, Results=[{"Secrets":[{"RuleID":1}]}]))):
        try:
            summarize(bad,image)
        except (ValueError,TypeError):
            pass
        else:
            raise AssertionError()
    print("PASS six synthetic summary fixtures; no real finding")
    sys.exit(0)
try:
    raw = read_report(sys.argv[1])
    total, counts = summarize(raw,sys.argv[2])
except (OSError,ValueError,TypeError,OverflowError,RecursionError):
    print("report=unavailable-or-invalid")
    sys.exit(1)
print("report=identity-validated total=" + str(total) + " " + " ".join(rule+"="+str(counts[rule]) for rule in (*RULES,"other")))
sys.exit(0 if total == 0 else 2)
PY
}
step sdk-secret-summary-fixtures secret_summary fixture || die 'SDK secret summary fixtures'
step exact-sdk-context sdk_context stage || die 'exact SDK context'
# Exact original SDK target already used for inert APK build. No ordinary
# app/viewer source in context and no actual container create/start.
step pinned-base-pull "${cli[@]}" pull --quiet "$base" || die 'pinned base acquisition'
step sdk-image-build "${cli[@]}" buildx build --builder default --load --pull=false --no-cache --target sdk \
  --build-arg ACCEPT_ANDROID_SDK_LICENSE=yes --label "$label" --iidfile "$scratch/image-id" \
  --file "$scratch/context/infrastructure/mobile-lab/Containerfile" "$scratch/context" || die 'exact SDK build'
image=$(cat "$scratch/image-id")
[[ $image =~ ^sha256:[a-f0-9]{64}$ ]] || die 'exact SDK image identity'
image_owned || die 'exact SDK image identity'
created_image=yes
metadata=$("${cli[@]}" image inspect --format '{{.Config.User}}|{{json .Config.Entrypoint}}|{{json .Config.Cmd}}|{{json .Config.ExposedPorts}}|{{json .Config.Volumes}}' "$image" 2>/dev/null) || die 'SDK image metadata'
IFS='|' read -r user entry cmd ports volumes <<< "$metadata"
[[ $metadata != *$'\n'* && $user == mobile && ( $entry == null || $entry == '[]' ) &&
   $cmd == '["/bin/bash"]' && ( $ports == null || $ports == '{}' ) && ( $volumes == null || $volumes == '{}' ) ]] || die 'SDK image config'
printf '%s\n' 'PASS exact own SDK image metadata; no runtime'
# Exact pinned Trivy, same report/secret flags as existing tools/ci_scan.sh.
# SDK image contains Ubuntu, Android and Flutter, not the .NET runtime.
# Require Ubuntu package inventory, high/critical findings across all
# results, license/CDX and secret scans; do not alter any normal scan gate.
step pinned-trivy env -i "PATH=$PATH" "HOME=$scratch/home" "TMPDIR=$scratch/tmp" bash tools/ci_install.sh trivy "$scratch/bin" || die 'pinned scan tool unavailable'
scanner=(env -i "PATH=$scratch/bin:$PATH" "HOME=$scratch/home" "DOCKER_CONFIG=$scratch/docker"
         "DOCKER_HOST=unix://$endpoint" "TMPDIR=$scratch/tmp" "$scratch/bin/trivy"
         --config '' --cache-dir "$scratch/trivy-cache" --timeout 5m)
options=(--disable-telemetry --skip-version-check --ignorefile '' --no-progress)
scan_image() {
  daemon_same && image_owned || return 1
  "${scanner[@]}" image --image-src docker --exit-on-eol 1 "${options[@]}" --scanners vuln,license --license-full \
    --format json --output "$scratch/reports/sdk.scan.json" "$image" || return 1
  daemon_same && image_owned
}
step sdk-vulnerability-license scan_image || die 'SDK vulnerability/license report'
report_identity() {
  /usr/bin/python3 -I -B - "$scratch/reports/sdk.scan.json" "$image" <<'PY'
import json,os,pathlib,stat,sys
path=pathlib.Path(sys.argv[1])
info=path.lstat()
assert stat.S_ISREG(info.st_mode) and info.st_nlink==1 and info.st_uid==os.geteuid()
assert 0<info.st_size<=128*1024*1024
report=json.loads(path.read_text())
assert report["ArtifactType"]=="container_image"
assert report["Metadata"]["ImageID"]==sys.argv[2]
assert report["Metadata"]["OS"]["Family"]=="ubuntu"
PY
}
step exact-sdk-scan-identity report_identity || die 'SDK scan image identity'
step sdk-cyclonedx "${scanner[@]}" convert --format cyclonedx --output "$scratch/reports/sdk.cdx.json" "$scratch/reports/sdk.scan.json" || die 'SDK CycloneDX'
step sdk-trivy-version "${scanner[@]}" version --format json || die 'SDK scanner version'
scan_secrets() {
  local rc=0 diagnostic_rc=0 category summary
  daemon_same && image_owned || return 1
  "${scanner[@]}" image --image-src docker "${options[@]}" --secret-config '' --scanners secret \
    --image-config-scanners secret --format json --exit-code 1 "$image" >"$scratch/reports/sdk.secret.json" 2>"$scratch/sdk-secret-private.log" || rc=$?
  daemon_same && image_owned || return 1
  case $rc in 0) category=zero;; 1) category=one;; *) category=other;; esac
  summary=$(secret_summary "$scratch/reports/sdk.secret.json" "$image" 2>/dev/null) || diagnostic_rc=$?
  # Only the parser's fixed literal taxonomy and bounded integers leave the private report.
  if [[ $summary == 'report=unavailable-or-invalid' || $summary =~ ^report=identity-validated\ total=[0-9]{1,5}\ private-key=[0-9]{1,5}\ github-app-token=[0-9]{1,5}\ github-fine-grained-pat=[0-9]{1,5}\ gcp-service-account=[0-9]{1,5}\ other=[0-9]{1,5}$ ]]; then
    printf 'SDK secret observation exit=%s %s\n' "$category" "$summary"
  else
    printf 'SDK secret observation exit=%s report=unavailable-or-invalid\n' "$category"
    return 1
  fi
  [[ $rc == 0 && $diagnostic_rc == 0 ]]
}
# Both original gates are mandatory; observe the inventory/severity gate
# independently even when the secret command fails, without reporting raw results.
severity_status=0
step sdk-security-gate /usr/bin/python3 tools/ci_scan_gate.py "$scratch/reports/sdk.scan.json" ubuntu || severity_status=$?
secret_status=0
if scan_secrets; then printf '%s\n' 'PASS sdk-secret-config'; else printf '%s\n' 'FAIL sdk-secret-config'; secret_status=1; fi
[[ $secret_status == 0 ]] || die 'SDK secret scan'
[[ $severity_status == 0 ]] || die 'SDK inventory/severity gate'
step final-sdk-context sdk_context verify || die 'SDK context changed'
image_owned || die 'SDK image identity changed'
printf '%s\n' 'PASS exact SDK build and full scan only; no runtime, device, APK or CA'

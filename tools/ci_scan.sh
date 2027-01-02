#!/usr/bin/env bash
# Keep secret findings out of uploaded evidence; retain vuln/license reports and SBOMs.
set -euo pipefail
cd -- "$(dirname -- "$0")/.."

cache=
pinned=()
if [[ $1 == --regular ]]; then
  cache=${2:?missing private cache}
  identity=${3:?missing database identity}
  db_hash=${4:?missing database digest}
  metadata_hash=${5:?missing metadata digest}
  shift 5
  # ci_trivy.py already downloaded and verified this job's DB. Pin it across all scans.
  pinned=(--skip-db-update)
fi

check_cache() {
  if [[ -n $cache ]]; then
    python3 -B tools/ci_trivy.py --check-cache "$cache" "$identity" "$db_hash" "$metadata_hash"
  fi
}

kind=${1:?missing scan kind}
reports=${2:?missing reports directory}
mkdir -p -- "$reports"
reports=$(realpath -- "$reports")
scan=(trivy --config '' --cache-dir "${cache:-$reports/../trivy-cache}" --timeout 5m)
options=(--disable-telemetry --skip-version-check --ignorefile '' --no-progress)

report() {
  local name=$1
  shift
  check_cache
  if [[ -n $cache ]]; then
    [[ ! -e "$reports/$name.scan.json" && ! -e "$reports/$name.cdx.json" ]]
  fi
  "${scan[@]}" "$@" "${options[@]}" "${pinned[@]}" --scanners vuln,license --license-full \
    --format json --output "$reports/$name.scan.json"
  check_cache
  "${scan[@]}" convert --format cyclonedx --output "$reports/$name.cdx.json" "$reports/$name.scan.json"
  "${scan[@]}" version --format json > "$reports/trivy-version.json"
  if [[ -n $cache && $name != routing-* ]]; then
    cp -- "$reports/trivy-version.json" "$cache/$name.version.json"
  fi
}

secrets() {
  # The JSON may contain the matched source lines. Do not write or print it.
  if ! "${scan[@]}" "$@" "${options[@]}" --secret-config '' --scanners secret \
    --format json --exit-code 1 >/dev/null 2>/dev/null; then
    printf 'Secret scan found a match or failed; inspect privately.\n' >&2
    return 1
  fi
}

case "$kind" in
  source)
    files=$(mktemp -d)
    trap 'rm -rf -- "$files"' EXIT
    git checkout-index --all --prefix="$files/"
    secrets fs "$files"
    ;;
  backend)
    archive=$(realpath -- "${3:?missing OCI archive}")
    layout=$(mktemp -d)
    trap 'rm -rf -- "$layout"' EXIT
    tar -xf "$archive" --no-same-owner -C "$layout"
    report backend image --input "$layout" --exit-on-eol 1
    (cd -- "$(dirname -- "$archive")" && sha256sum -- "${archive##*/}") > "$reports/backend-image.sha256"
    secrets image --input "$layout" --image-config-scanners secret
    python3 tools/ci_scan_gate.py "$reports/backend.scan.json" ubuntu dotnet-core
    ;;
  dev-images)
    # Inspect the exact images pulled for host_smoke.py, not registry tags or local config.
    mapfile -t images < <(awk '$1 == "image:" { print $2 }' infrastructure/docker/compose.dev.yaml)
    [[ ${#images[@]} -eq 3 ]]
    printf '%s\n' "${images[@]}" > "$reports/dev-image-references.txt"
    temp=$(mktemp -d)
    trap 'rm -rf -- "$temp"' EXIT
    for image in "${images[@]}"; do
      [[ "$image" =~ ^docker\.io/[a-z0-9/-]+@sha256:[0-9a-f]{64}$ ]]
      name=${image%@*}
      podman save --format oci-dir --output "$temp/image" "$image"
      report "dev-${name##*/}" image --input "$temp/image"
      rm -rf -- "$temp/image"
    done
    ;;
  routing-images|collect-routing)
    if [[ $kind == collect-routing ]]; then
      [[ -n $cache ]]
    else
      [[ -z $cache ]]
    fi
    engine=${3:?missing routing engine}
    record=${4:?missing tested routing image record}
    base=$(awk '$1 == "FROM" && $4 == "runtime" {print $2}' infrastructure/routing/Containerfile)
    builder=$(awk '$1 == "FROM" && $4 == "build" {print $2}' infrastructure/routing/Containerfile)
    [[ "$builder" =~ ^mcr\.microsoft\.com/dotnet/runtime-deps@sha256:[0-9a-f]{64}$ ]]
    [[ "$base" =~ ^mcr\.microsoft\.com/dotnet/runtime-deps@sha256:[0-9a-f]{64}$ ]]
    # The ordinary upload also runs on failure. Keep every raw input and report
    # in a private sibling until the verified, secret-scanned projection is ready.
    umask 077
    public="$reports/routing"
    [[ ! -e "$public" && ! -L "$public" ]]
    if [[ -n $cache ]]; then
      temp="$cache/routing"
      mkdir "$temp"
    else
      temp=$(mktemp -d "$reports/../routing-private.XXXXXXXX")
      trap 'rm -rf -- "$temp"' EXIT
    fi
    reports="$temp/reports"
    mkdir "$reports"
    date -u +%Y-%m-%dT%H:%M:%SZ > "$reports/routing-started.utc"
    cp -- "$record" "$reports/routing-tested.json"
    runtime=$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["image"])' "$reports/routing-tested.json")
    [[ "$runtime" =~ ^(sha256:)?[0-9a-f]{64}$ ]]
    case "$engine" in
      podman) cli=(podman --remote=false) ;;
      docker) cli=(docker --host unix:///var/run/docker.sock) ;;
      *) exit 2 ;;
    esac
    stage=${record%.json}.stage
    [[ -f "$stage" && ! -L "$stage" ]]
    python3 -B tools/probes/p05-11/stage.py "$engine" "$(<"$stage")" "$reports/routing-stage.json"
    # The final image is taken from the smoke test by immutable ID, never by rebuilding.
    "${cli[@]}" pull --quiet "$builder" >/dev/null
    "${cli[@]}" pull --quiet "$base" >/dev/null
    for name in builder base runtime; do
      input="$temp/$name"
      if [[ $engine == podman ]]; then
        "${cli[@]}" save --format oci-dir --output "$input" "${!name}"
      else
        "${cli[@]}" image save --output "$input" "${!name}"
      fi
      # Preserve only a digest of the exact scan input, never export the images.
      if [[ $engine == podman ]]; then
        (cd "$input" && find . -type f -print0 | LC_ALL=C sort -z | xargs -0 -r sha256sum) \
          | sha256sum | cut -d' ' -f1 > "$reports/routing-$name.archive.sha256"
      else
        sha256sum < "$input" | cut -d' ' -f1 > "$reports/routing-$name.archive.sha256"
      fi
      report "routing-$name" image --input "$input" --exit-on-eol 1
      cp "$reports/trivy-version.json" "$reports/routing-$name.version.json"
      secrets image --input "$input" --image-config-scanners secret
      echo "ok - routing-$name secret and image configuration scan"
    done
    python3 -B tools/probes/p05-11/verify_image.py "$reports" "$temp" "${record%.json}.native"
    secrets fs "$temp/headers"
    "${scan[@]}" fs "${options[@]}" --scanners license --license-full --format json \
      --output "$reports/routing-header-licenses.json" "$temp/headers"
    for name in native sources; do
      report "routing-$name" rootfs "$temp/$name" --exit-on-eol 1
      cp "$reports/trivy-version.json" "$reports/routing-$name.version.json"
      secrets rootfs "$temp/$name"
    done
    python3 tools/ci_routing.py "$reports"
    for name in builder base runtime native sources; do
      python3 tools/ci_scan_gate.py "$reports/routing-$name.scan.json" ubuntu
    done
    unexpected=$(find "$reports" ! -type d ! -type f -print -quit)
    [[ -z "$unexpected" ]]
    secrets fs "$reports"
    # Only the parent with live publication evidence may qualify the regular job.
    if [[ -n $cache ]]; then
      exit 0
    fi
    python3 -B tools/probes/p05-11/qualify.py "$temp" "$engine"
    secrets fs "$temp/public"
    mkdir "$public"
    mv -- "$temp/public/routing-proof.json" "$temp/public/routing-build.cdx.json" "$public/"
    ;;
  verify-public)
    [[ -n $cache ]]
    secrets fs "$cache/routing/public"
    check_cache
    ;;
  web)
    report web-inputs fs apps/web --include-dev-deps --skip-dirs dist
    (
      cd apps/web
      npm sbom --sbom-format cyclonedx --omit=dev > "$reports/web-runtime-inputs.cdx.json"
    )
    secrets fs apps/web/dist
    python3 tools/ci_scan_gate.py "$reports/web-inputs.scan.json" npm
    ;;
  flutter)
    bundle=apps/mobile/build/linux/x64/release/bundle
    notice="$bundle/data/flutter_assets/NOTICES.Z"
    rm -f -- "$reports/flutter-linux-NOTICES.Z"
    secrets fs "$bundle"
    unpacked=$(mktemp -d)
    trap 'rm -rf -- "$unpacked"' EXIT
    gzip -dc -- "$notice" > "$unpacked/NOTICES.txt"
    secrets fs "$unpacked"
    report flutter-inputs fs apps/mobile --skip-dirs build,.dart_tool
    (
      cd apps/mobile
      flutter --suppress-analytics pub deps --json > "$reports/flutter-pub-deps.json"
      bundle=build/linux/x64/release/bundle
      {
        ldd "$bundle/craftos_mobile"
        for binary in "$bundle"/lib/*.so; do
          printf '\n%s (ELF dynamic section)\n' "${binary##*/}"
          objdump -p "$binary"
        done
      } > "$reports/flutter-linux-native.txt"
      if grep -F 'not found' "$reports/flutter-linux-native.txt"; then
        exit 1
      fi
    )
    python3 tools/ci_scan_gate.py "$reports/flutter-inputs.scan.json" pub
    cp -- "$notice" "$reports/flutter-linux-NOTICES.Z"
    ;;
  *) printf 'unknown scan kind: %s\n' "$kind" >&2; exit 2 ;;
esac

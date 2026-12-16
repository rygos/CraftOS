#!/usr/bin/env bash
# Keep secret findings out of uploaded evidence; retain vuln/license reports and SBOMs.
set -euo pipefail
cd -- "$(dirname -- "$0")/.."

kind=${1:?missing scan kind}
reports=${2:?missing reports directory}
mkdir -p -- "$reports"
reports=$(realpath -- "$reports")
scan=(trivy --config '' --cache-dir "$reports/../trivy-cache" --timeout 5m)
options=(--disable-telemetry --skip-version-check --ignorefile '' --no-progress)

report() {
  local name=$1
  shift
  "${scan[@]}" "$@" "${options[@]}" --scanners vuln,license --license-full \
    --format json --output "$reports/$name.scan.json"
  "${scan[@]}" convert --format cyclonedx --output "$reports/$name.cdx.json" "$reports/$name.scan.json"
  "${scan[@]}" version --format json > "$reports/trivy-version.json"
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

#!/usr/bin/env bash
# Assemble a versioned, checksummed CI candidate from already-built outputs.
set -euo pipefail
cd -- "$(dirname -- "$0")/.."

kind=${1:?missing candidate kind}
output=${2:?missing output directory}

# QA-only diagnostics. Original backend commands and predicates remain
# unchanged; no diagnostic is enabled in regular bundle creation.
diag=false
if [[ "$kind" == backend-linux-amd64 && "${CRAFTOS_QA_BUNDLE_DIAGNOSTICS:-}" == 1 ]]; then
  diag=true
fi
diag_stage=initialization
diag_begin() {
  diag_stage=$1
  if $diag; then printf 'BUNDLE_DIAG %s begin\n' "$diag_stage" >&3; fi
}
diag_pass() {
  if $diag; then printf 'BUNDLE_DIAG %s pass\n' "$diag_stage" >&3; fi
}
diag_failed() {
  if $diag; then printf 'BUNDLE_DIAG %s fail exit=%d\n' "$diag_stage" "$1" >&3; fi
}
diag_err() {
  local result=$1
  diag_failed "$result"
  exit "$result"
}
diag_modes() {
  if $diag; then
    local label=$1 path=$2 entry=$3 unreadable unreachable filemode dirmode
    unreadable=$(find "$path" -type f ! -perm -004 -printf '.' | wc -c)
    unreachable=$(find "$path" -type d ! -perm -001 -printf '.' | wc -c)
    filemode=$(stat -c '%a' -- "$path/$entry")
    dirmode=$(stat -c '%a' -- "$path")
    printf 'BUNDLE_MODE %s no_other_read_files=%d no_other_traverse_dirs=%d entry_mode=%s directory_mode=%s\n' \
      "$label" "$unreadable" "$unreachable" "$filemode" "$dirmode" >&3
  fi
}
diag_startup() {
  if $diag; then
    local target=$1 result=$2 content=$3 prefix=no category=other
    if [[ "$content" == 'CraftOS '* ]]; then
      prefix=yes
      category=craftos-prefix
    elif [[ -z "$content" ]]; then
      category=empty
    elif [[ "$content" == *'Permission denied'* || "$content" == *'permission denied'* ]]; then
      category=permission-denied
    elif [[ "$content" == *'Could not execute because'* || "$content" == *'does not exist.'* ]]; then
      category=dotnet-entry-unavailable
    fi
    # Raw output is never written to the diagnostic channel.
    printf 'BUNDLE_START %s exit=%d craftos_prefix=%s category=%s\n' \
      "$target" "$result" "$prefix" "$category" >&3
  fi
}
if $diag; then trap 'diag_err "$?"' ERR; fi
diag_begin initialization
revision=$(git rev-parse --verify HEAD)
[[ "$revision" =~ ^[0-9a-f]{40}$ ]]
stamp=$(git show -s --format=%ct HEAD)
mkdir -p -- "$output"
output=$(realpath -- "$output")
base="craftos-${kind}-${revision}"
diag_pass

case "$kind" in
  backend-linux-amd64)
    diag_begin context
    context=$(mktemp -d)
    trap 'rm -rf -- "$context"' EXIT
    diag_pass
    diag_begin publish-host
    dotnet publish src/Host/Web/CraftOS.Host.csproj -c Release --no-build -p:UseAppHost=false -o "$context/host"
    diag_pass
    diag_begin publish-migrator
    dotnet publish src/Host/Migrator/CraftOS.Host.Migrator.csproj -c Release --no-build -p:UseAppHost=false -o "$context/migrator"
    diag_pass
    diag_begin source-modes
    diag_modes host "$context/host" CraftOS.Host.dll
    diag_modes migrator "$context/migrator" CraftOS.Host.Migrator.dll
    diag_pass
    diag_begin image-build
    image="localhost/craftos-host:$revision"
    podman build --platform linux/amd64 --timestamp "$stamp" --tag "$image" \
      --label "org.opencontainers.image.revision=$revision" --label "org.opencontainers.image.version=$revision" \
      --file infrastructure/docker/Containerfile "$context"
    diag_pass
    diag_begin identity-compile
    cc -std=c11 -O2 -Wall -Wextra -Werror -static tools/ci_identity.c -o "$context/ci-identity"
    diag_pass
    diag_begin identity-mode
    chmod 0755 "$context/ci-identity"
    diag_pass
    diag_begin identity-run
    podman run --rm --network none --volume "$context/ci-identity:/ci-identity:ro,Z" \
      --entrypoint /ci-identity "$image"
    diag_pass
    # Both entry programs must be present and refuse to run without their separate DB config.
    for target in host migrator; do
      diag_begin "start-$target"
      args=()
      if [[ "$target" == migrator ]]; then
        args=(/app/migrator/CraftOS.Host.Migrator.dll)
      fi
      status=0
      message=$(podman run --rm --network none "$image" "${args[@]}" 2>&1) || status=$?
      diag_startup "$target" "$status" "$message"
      if [[ "$status" != 1 || "$message" != 'CraftOS '* ]]; then
        diag_failed 1
        printf 'Container startup check failed: %s (exit %s)\n' "$target" "$status" >&2
        exit 1
      fi
      diag_pass
    done
    diag_begin oci-save
    filename="$base.oci.tar"
    podman save --format oci-archive --output "$output/$filename" "$image"
    diag_pass
    ;;
  web|flutter-linux-amd64)
    if [[ "$kind" == web ]]; then
      bundle=apps/web/dist
      test -s "$bundle/index.html"
    else
      bundle=apps/mobile/build/linux/x64/release/bundle
      test -x "$bundle/craftos_mobile"
      test -s "$bundle/lib/libflutter_linux_gtk.so"
    fi
    filename="$base.tar.gz"
    if [[ "$kind" == web ]]; then
      target="$output/$filename"
      if [[ -L "$target" || ( -e "$target" && ! -f "$target" ) ]]; then
        printf 'Web candidate destination is not a regular file\n' >&2
        exit 1
      fi
      context=$(mktemp -d "$output/.craftos-web.XXXXXXXX")
      trap 'rm -rf -- "$context"' EXIT
      tar --format=ustar --sort=name --mtime="@$stamp" --owner=0 --group=0 --numeric-owner -C "$bundle" -cf - . \
        | gzip -n > "$context/$filename"
      python3 tools/web_candidate.py "$context/$filename" "$revision"
      if [[ -L "$target" || ( -e "$target" && ! -f "$target" ) ]]; then
        printf 'Web candidate destination is not a regular file\n' >&2
        exit 1
      fi
      mv -T -- "$context/$filename" "$target"
    else
      tar --sort=name --mtime="@$stamp" --owner=0 --group=0 --numeric-owner -C "$bundle" -cf - . \
        | gzip -n > "$output/$filename"
    fi
    ;;
  *) printf 'unknown candidate kind: %s\n' "$kind" >&2; exit 2 ;;
esac

diag_begin metadata
cd -- "$output"
printf 'version=%s\ncommit=%s\nartifact=%s\n' "$revision" "$revision" "$filename" > BUILD-INFO.txt
sha256sum -- "$filename" BUILD-INFO.txt > SHA256SUMS
diag_pass
diag_begin checksums
sha256sum --check SHA256SUMS
diag_pass

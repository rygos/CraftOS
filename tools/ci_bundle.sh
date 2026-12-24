#!/usr/bin/env bash
# Assemble a versioned, checksummed CI candidate from already-built outputs.
set -euo pipefail
cd -- "$(dirname -- "$0")/.."

kind=${1:?missing candidate kind}
output=${2:?missing output directory}
revision=$(git rev-parse --verify HEAD)
[[ "$revision" =~ ^[0-9a-f]{40}$ ]]
stamp=$(git show -s --format=%ct HEAD)
mkdir -p -- "$output"
output=$(realpath -- "$output")
base="craftos-${kind}-${revision}"

case "$kind" in
  backend-linux-amd64)
    context=$(mktemp -d)
    trap 'rm -rf -- "$context"' EXIT
    dotnet publish src/Host/Web/CraftOS.Host.csproj -c Release --no-build -p:UseAppHost=false -o "$context/host"
    dotnet publish src/Host/Migrator/CraftOS.Host.Migrator.csproj -c Release --no-build -p:UseAppHost=false -o "$context/migrator"
    image="localhost/craftos-host:$revision"
    podman build --platform linux/amd64 --timestamp "$stamp" --tag "$image" \
      --label "org.opencontainers.image.revision=$revision" --label "org.opencontainers.image.version=$revision" \
      --file infrastructure/docker/Containerfile "$context"
    cc -std=c11 -O2 -Wall -Wextra -Werror -static tools/ci_identity.c -o "$context/ci-identity"
    chmod 0755 "$context/ci-identity"
    podman run --rm --network none --volume "$context/ci-identity:/ci-identity:ro,Z" \
      --entrypoint /ci-identity "$image"
    # Both entry programs must be present and refuse to run without their separate DB config.
    for target in host migrator; do
      args=()
      if [[ "$target" == migrator ]]; then
        args=(/app/migrator/CraftOS.Host.Migrator.dll)
      fi
      status=0
      message=$(podman run --rm --network none "$image" "${args[@]}" 2>&1) || status=$?
      if [[ "$status" != 1 || "$message" != 'CraftOS '* ]]; then
        printf 'Container startup check failed: %s (exit %s)\n' "$target" "$status" >&2
        exit 1
      fi
    done
    filename="$base.oci.tar"
    podman save --format oci-archive --output "$output/$filename" "$image"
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

cd -- "$output"
printf 'version=%s\ncommit=%s\nartifact=%s\n' "$revision" "$revision" "$filename" > BUILD-INFO.txt
sha256sum -- "$filename" BUILD-INFO.txt > SHA256SUMS
sha256sum --check SHA256SUMS

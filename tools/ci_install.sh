#!/usr/bin/env bash
# Install only checksum-pinned Linux/amd64 CI tools into a caller-owned directory.
set -euo pipefail

case "${1:-}" in
  actionlint)
    archive=actionlint_1.7.12_linux_amd64.tar.gz
    url="https://github.com/rhysd/actionlint/releases/download/v1.7.12/$archive"
    checksum=8aca8db96f1b94770f1b0d72b6dddcb1ebb8123cb3712530b08cc387b349a3d8
    binary=actionlint
    ;;
  trivy)
    archive=trivy_0.77.0_Linux-64bit.tar.gz
    url="https://github.com/aquasecurity/trivy/releases/download/v0.77.0/$archive"
    checksum=c9504e6ff8184b91e8e7266c84ad8538f76347f1e5488e07cb083855883cd9a6
    binary=trivy
    ;;
  flutter)
    archive=flutter_linux_3.50.3-stable.tar.xz
    url="https://storage.googleapis.com/flutter_infra_release/releases/stable/linux/$archive"
    checksum=2e33e549e2dc61593bad95296ca55da2bae072c2d84e9c010d80a982037364ce
    binary=
    ;;
  *) printf 'usage: %s actionlint|trivy|flutter directory\n' "$0" >&2; exit 2 ;;
esac

[[ $(uname -s) == Linux && $(uname -m) == x86_64 ]]
mkdir -p "${2:?missing install directory}"
cd -- "$2"
download=$(mktemp)
trap 'rm -f -- "$download"' EXIT
curl -q --proto '=https' --proto-redir '=https' --fail --silent --show-error --location \
  --retry 3 --connect-timeout 20 --max-time 300 --output "$download" "$url"
printf '%s  %s\n' "$checksum" "$download" | sha256sum --strict --check
if [[ -n "$binary" ]]; then
  tar -xzf "$download" --no-same-owner -- "$binary"
else
  tar -xJf "$download" --no-same-owner
fi

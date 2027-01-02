#!/bin/bash
set -euo pipefail
# Fixed phase-only failure diagnostic; do not emit commands, arguments or URLs.
routing_phase=prepare.setup
trap 'status=$?; if (( status != 0 )); then printf "CraftOS-Routing-Failure: %s\\n" "$routing_phase" >&2; fi; exit "$status"' EXIT
export DEBIAN_FRONTEND=noninteractive LC_ALL=C
[[ $(dpkg --print-architecture) == amd64 ]] || { echo 'OSRM currently requires linux/amd64.' >&2; exit 1; }
snapshot=https://snapshot.ubuntu.com/ubuntu/20261223T060000Z
if [[ -f /run/secrets/lab_ca ]]; then
    printf '%s\n' 'Acquire::https::CaInfo "/run/secrets/lab_ca";' > /etc/apt/apt.conf.d/99lab-ca
fi
printf '%s\n' 'Acquire::Retries "2";' 'Acquire::https::Timeout "40";' > /etc/apt/apt.conf.d/99timeout
for suite in resolute resolute-security resolute-updates; do
    printf 'deb [signed-by=/usr/share/keyrings/ubuntu-archive-keyring.gpg] %s/ %s main universe\n' "$snapshot" "$suite"
done > /etc/apt/sources.list
routing_phase=prepare.index
apt-get -o Dir::Etc::sourceparts=- update
routing_phase=prepare.install
apt-get -o Dir::Etc::sourceparts=- install -y --no-install-recommends \
    g++ cmake ninja-build patch pkgconf xz-utils flatbuffers-compiler libflatbuffers-dev \
    libboost-date-time-dev libboost-iostreams-dev libboost-program-options-dev libboost-test-dev \
    libboost-thread-dev libarchive-dev libfmt-dev liblua5.4-dev libprotozero-dev sol2-dev libtbb-dev zlib1g-dev
# Ordinals are diagnostic only. If the exact committed lock changes (including
# order or length), keep the legacy phase and do not infer a source slot.
routing_slots=(one two three four five six)
routing_slot_index=0
routing_slots_known=false
if printf '%s  %s\n' b393e7b2664d7a87623ff5bbabdcb53edf928e3ac2df755d88146a6ff93b6a1d sources.lock |
    sha256sum --status --strict -c - 2>/dev/null; then
    routing_slots_known=true
fi
while read -r hash source path; do
    routing_phase=prepare.sources
    [[ "$hash" =~ ^[0-9a-f]{64}$ && "$path" =~ ^pool/[a-zA-Z0-9_+./~-]+$ && "$path" != *..* ]]
    case "$source" in
        ubuntu) mirror=$snapshot ;;
        debian) mirror=https://snapshot.debian.org/archive/debian/20261223T060000Z ;;
        *) exit 1 ;;
    esac
    routing_phase=prepare.download
    if "$routing_slots_known" && (( routing_slot_index < ${#routing_slots[@]} )); then
        routing_phase="prepare.download.${routing_slots[routing_slot_index]}"
    fi
    routing_slot_index=$((routing_slot_index + 1))
    /usr/lib/apt/apt-helper download-file "$mirror/$path" "${path##*/}" "SHA256:$hash"
    routing_phase=prepare.verify
    printf '%s  %s\n' "$hash" "${path##*/}" | sha256sum --strict -c -
done < sources.lock
routing_phase=prepare.headers
mkdir -p headers
for library in *.deb; do
    dpkg-deb -x "$library" headers
    dpkg-deb -f "$library" Package Version Architecture
done
# Only headers and the build-system interface, no archive executable or maintainer script.
test ! -e /usr/include/rapidjson && test ! -L /usr/include/rapidjson || exit 1
test ! -e /usr/share/cmake/RapidJSON && test ! -L /usr/share/cmake/RapidJSON || exit 1
cp -R headers/usr/include/. /usr/include/
cp -R headers/usr/share/cmake/RapidJSON /usr/share/cmake/
dpkg-query -W -f='${binary:Package}\t${Version}\n' | sort > /installed.tsv

# Only the compiler copy becomes a CraftOS derivative. Keep /src/headers
# and every Debian control/notice byte intact as the original evidence.
printf '%s  %s\n' \
    72b1f6bbe3861c380a4d9843e569a6ab3eea172b27810f428b869a5bb464c818 rapidjson.patch \
    10584b601bdcab607ff6b441c35a381e6f63df76be5841228b4d6176117d580c /usr/include/rapidjson/schema.h \
    | sha256sum --strict -c -
patch --directory=/usr --batch --forward --fuzz=0 --no-backup-if-mismatch -p1 < rapidjson.patch
printf '%s  %s\n' 644f6637723e7d59327da0e557fce4d036ac795e8b234f744544a23c4a8317a7 /usr/include/rapidjson/schema.h \
    | sha256sum --strict -c -

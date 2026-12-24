#!/bin/bash
set -euo pipefail
# Fixed phase-only failure diagnostic; do not emit commands, arguments or URLs.
routing_phase=compile.extract
trap 'status=$?; if (( status != 0 )); then printf "CraftOS-Routing-Failure: %s\\n" "$routing_phase" >&2; fi; exit "$status"' EXIT
export SOURCE_DATE_EPOCH=1777939200 LC_ALL=C
tar -xf osrm-backend_26.5.0+dfsg1.orig.tar.xz
tar -xf osrm-backend_26.5.0+dfsg1-3.debian.tar.xz
cd osrm-backend-26.5.0
while read -r diff; do
    patch --batch --fuzz=0 -p1 < "../debian/patches/$diff"
done < ../debian/patches/series
# Consume only the pinned uncompressed PBF. No XML reader or external entity parser.
sed -i 's|<osmium/io/any_input.hpp>|<osmium/io/pbf_input.hpp>|' src/extractor/extractor.cpp
sed -i -e '/EXPAT/d' -e '/BZip2 REQUIRED/d' -e '/BZIP2_/d' \
    -e 's/find_package(Osmium REQUIRED COMPONENTS io)/find_package(Osmium REQUIRED COMPONENTS pbf)/' CMakeLists.txt
routing_phase=compile.configure
cmake -S . -B /build -G Ninja -DCMAKE_BUILD_TYPE=Release \
    -DBUILD_SHARED_LIBS=OFF -DENABLE_LTO=OFF -DENABLE_CCACHE=OFF -DCMAKE_SKIP_RPATH=ON \
    -DCMAKE_CXX_FLAGS_RELEASE='-O2 -g0 -fno-inline -DNDEBUG -ffunction-sections -fdata-sections -fstack-protector-strong -fstack-clash-protection -Wformat -Werror=format-security -U_FORTIFY_SOURCE -D_FORTIFY_SOURCE=3 -fno-omit-frame-pointer' \
    -DCMAKE_EXE_LINKER_FLAGS='-Wl,--gc-sections,-z,now,-z,relro,-z,noexecstack,-Map=%'
cd /build
programs=(osrm-extract osrm-partition osrm-customize osrm-routed)
routing_phase=compile.ninja
ninja -j3 "${programs[@]}"
routing_phase=compile.verify
for tool in "${programs[@]}"; do
    test -s "$tool.map"
    strip --strip-unneeded "$tool"
    sha256sum "$tool"
    readelf -dW "$tool" | grep -E 'NEEDED|RPATH|RUNPATH'
    ldd "$tool"
    if readelf -dW "$tool" | grep -Eq 'libexpat|RPATH|RUNPATH'; then exit 1;fi
done
ninja -t deps | grep -E '^    /usr/include/' | awk -F / '{print $4}' | sort -u
sha256sum /installed.tsv

#!/bin/bash
# Offline, unprivileged, before map input. No installed package version is changed.
set -euo pipefail
export LC_ALL=C SOURCE_DATE_EPOCH=1777939200
test "$(id -u)" = 1654
cd /build
evidence=/build/rapidjson
manifest() (
    cd "$1"
    test -d rapidjson
    test -z "$(find rapidjson ! -type d ! -type f -print -quit)"
    find rapidjson -type f -print0 | sort -z | xargs -0 -r sha256sum
)

case "$1" in
    check)
        mkdir "$evidence"
        cd "$evidence"
        manifest /src/headers/usr/include > original.sha256
        manifest /usr/include > patched.sha256
        printf '%s  %s\n' \
            84248930d970a86f1176bc70b39cf3206074db8641765163eabba5d7d67a7f48 original.sha256 \
            4c1257f0027972e61da67c1840a217383f91beea3dafdf0b5bc62e8742ab2f3d patched.sha256 \
            03a5b9f8ee5ceceb1ec8fc4fb2a6b27391b38ead1b55aa2e5436f15ff0bca57e /src/check.cpp \
            a9dbd55962500549dcb933d8bce44a5c20eb3aca77e4ff45870d32f0d66bf948 /usr/share/cmake/RapidJSON/RapidJSONConfig.cmake \
            c48d9a87162d1d9c011059e377b440d2b296a8999f7905405d757f01b880c73a /usr/share/cmake/RapidJSON/RapidJSONConfigVersion.cmake \
            | sha256sum --strict -c -
        # Compare the compiler actually selected in this image, including
        # the C++ frontend. These are signed Ubuntu package bytes.
        driver=/usr/bin/x86_64-linux-gnu-g++-15
        frontend=/usr/libexec/gcc/x86_64-linux-gnu/15/cc1plus
        test "$(readlink -e "$(command -v g++)")" = "$driver"
        test "$(readlink -e "$(command -v c++)")" = "$driver"
        test "$(readlink -e "$(g++ -print-prog-name=cc1plus)")" = "$frontend"
        sha256sum "$driver" "$frontend" > compiler.sha256
        test "$(g++ -dumpmachine)" = x86_64-linux-gnu
        { g++ -dumpmachine; g++ -dumpfullversion; } > compiler.txt
        g++ -std=c++20 -O2 -Wall -Wextra -Werror -DNDEBUG -MD -MF check.d /src/check.cpp -o check
        ./check
        sha256sum check > check.sha256
        ;;
    consumers)
        # strip has already changed the executable mtimes. Require current object depfiles.
        ninja -t commands osrm-extract osrm-partition osrm-customize osrm-routed > /build/commands
        if grep -qi RAPIDJSON_NO_SIZETYPEDEFINE /build/commands; then exit 1; fi
        gzip -n -c /build/commands > "$evidence/commands.gz"
        ninja -t deps | awk '
            /^[^ ]/ {valid=/\(VALID\)/; object=$1; sub(/:$/, "", object)}
            /\/rapidjson\// {if (!valid) exit 1; print object "\t" $1}' | sort > "$evidence/consumers.tsv"
        test -s "$evidence/consumers.tsv"
        ;;
    package)
        target=/out/usr/share/doc/osrm/native-build/rapidjson
        mkdir -p "$target/include"
        manifest /usr/include | cmp - "$evidence/patched.sha256"
        cp -R /usr/include/rapidjson "$target/include/"
        cp "$evidence"/{original.sha256,patched.sha256,check.sha256,compiler.txt,compiler.sha256,check.d,commands.gz,consumers.tsv} "$target/"
        cp /out/usr/share/doc/rapidjson-dev/copyright "$target/"
        cp /src/{rapidjson.patch,rapidjson.sh} "$target/"
        tar -xOf /src/rapidjson_1.1.0+dfsg2.orig.tar.gz rapidjson-1.1.0/license.txt > "$target/license.txt"
        printf '%s  %s\n' a140e5d46fe734a1c78f1a3c3ef207871dd75648be71fdda8e309b23ab8b1f32 "$target/license.txt" \
            | sha256sum --strict -c -
        ;;
    *) exit 2 ;;
esac

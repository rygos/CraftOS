#!/bin/bash
# Keep the release, graph-only inputs and compiler inventory distinguishable.
set -euo pipefail
trap 'echo "Packaging failed at line $LINENO" >&2' ERR
export LC_ALL=C
cd /build
out=/out
meta=$out/usr/share/doc/osrm/native-build
mkdir -p "$meta" "$out/usr/local/bin" "$out/var/lib/dpkg"
cp /base/var/lib/dpkg/status "$out/var/lib/dpkg/"
cp /installed.tsv /src/sources.lock /src/{build,package,prepare}.sh "$meta/"
cp -R /usr/share/common-licenses "$out/usr/share/"
cp osrm-routed "$out/usr/local/bin/"

notice() {
    local package=${1%:*}
    local path="usr/share/doc/$package/copyright"
    if [[ -f /base/$path ]]; then
        cmp "/base/$path" "/$path"
    else
        install -D -m 0644 "/$path" "$out/$path"
    fi
    printf '%s\n' "$package" >> /build/notices
}

# Preserve all compiler inputs, including system headers, before discarding the toolchain.
ninja -t deps | awk '/^    \// {print $1}' | sort -u > /build/headers
test -s /build/headers
if grep -E '/(expat(_external)?\.h|xml_input\.hpp)$' /build/headers; then exit 1; fi
xargs -r -d '\n' sha256sum < /build/headers | gzip -n > "$meta/inputs.sha256.gz"
for deb in /src/*.deb; do
    name=$(dpkg-deb -f "$deb" Package)
    dpkg-deb -f "$deb" > "$meta/$name.control"
    mkdir -p "$out/usr/share/doc/$name"
    cp -L "/src/headers/usr/share/doc/$name/copyright" "$out/usr/share/doc/$name/"
    printf '%s\n' "$name" >> /build/notices
done

# Compiler depfiles identify included headers. Link maps identify archives even on stripped ELF files.
for tool in osrm-routed osrm-extract osrm-partition osrm-customize; do
    sha256sum "$tool" >> "$meta/tools.sha256"
    grep '^LOAD ' "$tool.map" > "$meta/$tool.link"
    gzip -n -c "$tool.map" > "$meta/$tool.map.gz"
    readelf -dW "$tool" > "$meta/$tool.dynamic"
    ldd "$tool" > "/tmp/$tool.ldd"
    if grep -Eq 'not found|libexpat' "/tmp/$tool.ldd"; then exit 1; fi
    # The loader does not have the 'name => path' form.
    awk '$2 == "=>" {print $1, $3} $1 ~ /^\// {n=split($1,f,"/");print f[n],$1}' "/tmp/$tool.ldd" \
      | sort -u | while read -r name path; do
        file=$(readlink -f "$path")
        owner=$(dpkg-query -S "$file" | sed 's/: \/.*//')
        test -n "$owner"
        hash=$(sha256sum "$file" | cut -d' ' -f1)
        printf '%s\t%s\t%s\t%s\n' "$tool" "$name" "$owner" "$hash" >> "$meta/libraries.tsv"
        if [[ $tool == osrm-routed ]]; then
            target="$(dirname "$file")/$name"
            if [[ -f /base$target ]]; then
                cmp "/base$target" "$file"
            else
                install -D -m 0644 "$file" "$out$target"
                printf '%s\n' "$owner" >> /build/runtime-extra
            fi
        fi
    done
done
# Every extra ELF comes with its original Ubuntu package metadata and copyright.
sort -u /build/runtime-extra | while read -r owner; do
    # The base already ends with a complete paragraph. Keep exactly one blank separator.
    dpkg-query -s "$owner" >> "$out/var/lib/dpkg/status"
    printf '\n' >> "$out/var/lib/dpkg/status"
done

# Record all header owners, including the toolchain's system interface definitions.
awk '
    NR == FNR { if ($1 ~ /^\/usr\//) needed[$1] = 1; next }
    $1 in needed {
        owner = FILENAME
        sub(/^.*\//, "", owner)
        sub(/\.list$/, "", owner)
        print $1 "\t" owner
        delete needed[$1]
    }
    END {
        for (f in needed) {
            if (f ~ /^\/usr\/include\/osmium\//) package = "libosmium2-dev"
            else if (f ~ /^\/usr\/include\/vtzero\//) package = "libvtzero-dev"
            else if (f ~ /^\/usr\/include\/rapidjson\//) package = "rapidjson-dev"
            else {print "Unidentified header: " f > "/dev/stderr"; failed=1; continue}
            print f "\t" package
        }
        exit failed
    }' /build/headers /var/lib/dpkg/info/*.list | sort > "$meta/headers.tsv"
cut -f2 "$meta/headers.tsv" | sort -u

# Package every consulted library and header, including the linker's startup files and archives.
{
    cut -f3 "$meta/libraries.tsv"
    cut -f2 "$meta/headers.tsv"
    printf '%s\n' libgcc-15-dev libc6-dev libfmt-dev
} | cut -d: -f1 | sort -u | while read -r owner; do
    case "$owner" in
        libosmium2-dev|libvtzero-dev|rapidjson-dev) test -s "$meta/$owner.control"; continue ;;
        linux-libc-dev) dpkg-query -s "$owner" > "$meta/$owner.control" ;;
        *) dpkg-query -s "$owner" >> "$meta/native.status"; printf '\n' >> "$meta/native.status" ;;
    esac
    notice "$owner"
done
cp /etc/os-release "$meta/os-release"
head -n 1 /src/debian/changelog > "$meta/osrm-source.txt"
cp /src/debian/copyright "$meta/osrm-packaging.txt"
sort -u /build/notices | while read -r owner; do
    path="$owner/copyright"
    if [[ -f "$out/usr/share/doc/$path" ]]; then
        (cd "$out/usr/share/doc" && sha256sum "$path")
    else
        (cd /base/usr/share/doc && sha256sum "$path")
    fi
done | sort -k2 > "$meta/notices.sha256"

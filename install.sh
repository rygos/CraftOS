#!/usr/bin/env bash
# Check, plan or privately stage inert candidates. Never provisions a customer stack.
set -euo pipefail
umask 077
export LC_ALL=C

fail() { printf 'CraftOS: %s\n' "$*" >&2; exit 1; }
usage() {
    cat <<'HELP'
Aufruf: ./install.sh check --engine podman|docker --revision COMMIT
        --backend-dir ABSOLUT --web-dir ABSOLUT --state-dir ABSOLUT
        --https-port PORT --min-free-mib MIB
        [--index ABSOLUT --expected-index-sha256 SHA256]

Aufruf: ./install.sh plan --engine podman|docker --revision COMMIT
        --backend-dir ABSOLUT --web-dir ABSOLUT --state-dir ABSOLUT
        --https-port PORT --min-free-mib MIB --installation UUIDV4
        --index ABSOLUT --expected-index-sha256 SHA256

Aufruf: ./install.sh stage --engine podman|docker --revision COMMIT
        --backend-dir ABSOLUT --web-dir ABSOLUT --state-dir ABSOLUT
        --https-port PORT --min-free-mib MIB --installation UUIDV4
        --index ABSOLUT --expected-index-sha256 SHA256

Aufruf: ./install.sh verify-stage --engine podman|docker --revision COMMIT
        --state-dir ABSOLUT --https-port PORT --installation UUIDV4
        --expected-index-sha256 SHA256

Aufruf: ./install.sh verify-pair --engine podman|docker --revision COMMIT
        --state-dir ABSOLUT --https-port PORT --installation UUIDV4
        --expected-index-sha256 SHA256 --installer-revision COMMIT
        --backup ABSOLUT --snapshot-unix SEKUNDEN --media-dir ABSOLUT
        --card ABSOLUT --expected-card-sha256 SHA256
        [--next-state-dir ABSOLUT --next-revision COMMIT --expected-next-index-sha256 SHA256]

Aufruf: ./install.sh verify-release --engine podman|docker --revision COMMIT
        --state-dir ABSOLUT --https-port PORT --installation UUIDV4
        --expected-index-sha256 SHA256 --installer-revision COMMIT
        --media-dir ABSOLUT --proof-dir ABSOLUT --trust-dir ABSOLUT
        --checkpoint-dir ABSOLUT --expected-checkpoint-sha256 SHA256
        --expected-anchor-sha256 SHA256 --verifier-sha256 SHA256

check und plan lesen nur. plan zeigt die vorgesehene Zuordnung.
Nur stage schreibt die geprüfte Kandidatenkopie in einen leeren privaten
Ordner. Die Platzreserve muss auch nach dem Kopieren verfügbar bleiben.
verify-stage prüft die Kopie lokal gegen alle unabhängig vorgegebenen
Sollwerte, ohne Port- oder Engineabfrage und ohne die ursprünglichen Dateien.

verify-pair vergleicht zusätzlich ein synthetisches externes Inventar.
Mit allen drei Zusatzangaben prüft es auch die getrennte nächste Ablage
derselben Installation. Keine Signaturprüfung, kein Restore oder Wechsel.
verify-release prüft ausschließlich synthetische Signaturen in einem
separat bereitgestellten, unabhängig gepinnten lokalen Prüfcontainer.
Nie Prüfprogramm, Anker oder aktuelle Sollwerte aus dem Paket übernehmen.
Revision und Index-Digest unabhängig beziehen. Nur check erlaubt die
einfache Konsistenzprüfung ohne Index. Kein Laden, kein Dienststart,
keine Produktionsfreigabe. Linux x86_64, normaler Benutzer.
HELP
}
if [[ $# == 1 && ( $1 == -h || $1 == --help ) ]]; then usage; exit 0; fi
mode=${1:-}
case "$mode" in
    check|plan|stage) offline=false ;;
    verify-stage|verify-pair|verify-release) offline=true ;;
    *) usage >&2; exit 2 ;;
esac
shift
declare -A args=()
while (( $# )); do
    (( $# >= 2 )) || fail 'Fehlender Optionswert.'
    case "$1" in
        --engine|--revision|--state-dir|--https-port|--expected-index-sha256) ;;
        --backend-dir|--web-dir|--min-free-mib|--index)
            ! $offline || fail 'Offline-Prüfung erwartet nur den eigenen Zustand und seine Sollwerte.' ;;
        --card|--expected-card-sha256|--backup|--snapshot-unix|--next-state-dir|--next-revision|--expected-next-index-sha256)
            [[ $mode == verify-pair ]] || fail 'Nur für verify-pair zulässig.' ;;
        --installer-revision|--media-dir)
            [[ $mode == verify-pair || $mode == verify-release ]] || fail 'Unbekannte Option.' ;;
        --proof-dir|--trust-dir|--checkpoint-dir|--expected-checkpoint-sha256|--expected-anchor-sha256|--verifier-sha256)
            [[ $mode == verify-release ]] || fail 'Nur für verify-release zulässig.' ;;
        --installation) [[ $mode != check ]] || fail 'Unbekannte Option.' ;;
        *) fail 'Unbekannte Option.' ;;
    esac
    [[ -z ${args[$1]+defined} && -n $2 && $2 != --* ]] || fail 'Doppelte Option oder fehlender Wert.'
    args["$1"]=$2
    shift 2
done
required=(--engine --revision --state-dir --https-port)
if ! $offline; then required+=(--backend-dir --web-dir --min-free-mib); fi
if [[ $mode == verify-pair ]]; then
    required+=(--card --expected-card-sha256 --installer-revision --backup --snapshot-unix --media-dir)
    if [[ -v args[--next-state-dir] || -v args[--next-revision] || -v args[--expected-next-index-sha256] ]]; then
        required+=(--next-state-dir --next-revision --expected-next-index-sha256)
    fi
elif [[ $mode == verify-release ]]; then
    required+=(--installer-revision --media-dir --proof-dir --trust-dir --checkpoint-dir
               --expected-checkpoint-sha256 --expected-anchor-sha256 --verifier-sha256)
fi
for key in "${required[@]}"; do
    [[ -v args[$key] ]] || fail "Erforderliche Option fehlt: $key."
done
if [[ $mode != check ]]; then
    installation=${args[--installation]:-}
    [[ $installation =~ ^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$ ]] ||
        fail 'Kanonische UUIDv4 als Installations-ID erforderlich.'
fi
indexed=false
if [[ $mode != check || -v args[--index] || -v args[--expected-index-sha256] ]]; then
    if ! $offline && [[ ! -v args[--index] || ! -v args[--expected-index-sha256] ]]; then
        fail 'Bitte beide Indexoptionen mit unabhängig erwarteter Identität angeben.'
    fi
    indexed=true
    [[ ${args[--expected-index-sha256]:-} =~ ^[0-9a-f]{64}$ ]] ||
        fail 'Vollständiger erwarteter Index-SHA256 erforderlich.'
fi
engine_choice=${args[--engine]}
revision=${args[--revision]}
port=${args[--https-port]}
state=${args[--state-dir]}
[[ $engine_choice == podman || $engine_choice == docker ]] || fail 'Engine muss podman oder docker sein.'
[[ $revision =~ ^[0-9a-f]{40}$ ]] || fail 'Vollständige erwartete Commit-SHA (40 kleine Hex-Zeichen) erforderlich.'
if [[ ! $port =~ ^[1-9][0-9]{0,4}$ ]] || (( port < 1024 || port > 65535 )); then
    fail 'HTTPS-Port muss zwischen 1024 und 65535 liegen.'
fi
if ! $offline; then
    min_mib=${args[--min-free-mib]}
    if [[ ! $min_mib =~ ^[1-9][0-9]{0,6}$ ]] || (( min_mib > 1048576 )); then
        fail 'Mindestfreiraum muss zwischen 1 und 1048576 MiB liegen.'
    fi
fi
[[ $OSTYPE == linux* && $EUID != 0 && $(uname -m) == x86_64 ]] ||
    fail 'Linux x86_64 und ein normaler Benutzer sind erforderlich.'
# These modes enter the private directory. Never look up tools relative
# to a transferred candidate or change PATH resolution when changing cwd.
if [[ $mode == stage ]] || $offline; then
    [[ $PATH == /* && $PATH != *: && $PATH != *:[!/]* ]] ||
        fail 'Nur absolute Suchpfade für Systemwerkzeuge sind zulässig.'
fi
required_tools=(realpath stat cmp sha256sum)
if ! $offline; then required_tools+=(df awk mktemp timeout env mkdir rm); fi
if [[ $mode == stage ]] || $offline; then required_tools+=(flock); fi
if [[ $mode == stage ]]; then required_tools+=(dd sync mv); fi
if [[ $mode == verify-release ]]; then required_tools+=(dd find head mktemp timeout env mkdir rm); fi
for tool in "${required_tools[@]}"; do
    command -v "$tool" >/dev/null || fail "Benötigtes Systemwerkzeug fehlt: $tool."
done

# Reject noncanonical paths and symbolic links, including path components.
# This is an observation at check time: do not use directories controlled by
# an untrusted concurrent writer, and revalidate within any future installer.
check_dir() {
    local dir=$1 actual
    [[ $dir == /* && $dir != / && $dir != *$'\n'* && $dir != *$'\r'* && $dir != *$'\t'* &&
       -d $dir && ! -L $dir && -r $dir && -x $dir ]] || return 1
    actual=$(realpath -e -- "$dir" 2>/dev/null) || return 1
    [[ $actual == "$dir" ]]
}
check_file() {
    local file=$1
    [[ -f $file && ! -L $file && -r $file && -s $file ]] &&
        [[ $(stat -c '%h' -- "$file" 2>/dev/null) == 1 ]]
}
digest() {
    local line size
    if [[ $mode == verify-release ]]; then
        size=$(stat -c '%s' -- "$1") || return 1
        [[ $size =~ ^[1-9][0-9]{0,9}$ ]] && (( size <= 8589934592 )) || return 1
        line=$(dd if="$1" bs=1M count="$size" iflag=count_bytes,nonblock,nofollow status=none |
               sha256sum) || return 1
    else
        line=$(sha256sum < "$1") || return 1
    fi
    [[ $line =~ ^([0-9a-f]{64})[[:space:]][[:space:]]-$ ]] || return 1
    printf '%s' "${BASH_REMATCH[1]}"
}

unset GLOBIGNORE
shopt -s dotglob nullglob

# Observe the fixed inventory only. No supplied filename or path is evaluated.
stamp() { stat -c '%d:%i:%f:%u:%g:%h:%s:%y:%z' -- "$@" 2>/dev/null; }
private_dir() {
    check_dir "$1" && [[ -O $1 && $(stat -c '%a' -- "$1" 2>/dev/null) == 700 ]]
}
empty_state() {
    local -a entries
    private_dir "$state" && [[ -w $state ]] || return 1
    entries=("$state"/*)
    (( ${#entries[@]} == 0 ))
}
observe_inputs() {
    local dir file
    local -a entries
    for dir in "$backend_dir" "$web_dir" "$index"; do
        [[ ${#dir} -le 4096 && ! $dir =~ [[:cntrl:]] ]] || return 1
    done
    for dir in "$backend_dir" "$web_dir"; do
        check_dir "$dir" || return 1
        entries=("$dir"/*)
        (( ${#entries[@]} == 3 )) || return 1
        stamp "$dir" || return 1
    done
    [[ $index == /* && $(realpath -e -- "$index" 2>/dev/null) == "$index" ]] || return 1
    for file in "${members[@]}"; do
        check_file "$file" || return 1
    done
    stamp "${members[@]}"
}

# Always derive both the input and destination inventory from the requested
# revision. The eighth file in a private stage is the local binding receipt.
select_inputs() {
    backend_dir=$1
    web_dir=$2
    index=$3
    members=("$backend_dir/craftos-backend-linux-amd64-$revision.oci.tar"
             "$backend_dir/BUILD-INFO.txt" "$backend_dir/SHA256SUMS"
             "$web_dir/craftos-web-$revision.tar.gz"
             "$web_dir/BUILD-INFO.txt" "$web_dir/SHA256SUMS" "$index")
}

# Derive the exact index bytes ourselves. Never parse names or sizes from the
# supplied candidate index, nor grant authenticity from a sibling checksum.
verify_index_pin() {
    local size hash
    if [[ $index != /* || $index == *$'\n'* || $index == *$'\r'* || $index == *$'\t'* ]] ||
        ! check_file "$index" || [[ $(realpath -e -- "$index" 2>/dev/null) != "$index" ]]; then
        fail 'Index muss eine absolute kanonische reguläre Datei ohne Verknüpfungen sein.'
    fi
    size=$(stat -c '%s' -- "$index" 2>/dev/null) || fail 'Indexgröße nicht prüfbar.'
    if [[ ! $size =~ ^[1-9][0-9]{0,3}$ ]] || (( size > 4096 )); then
        fail 'Indexgröße außerhalb der Kandidatengrenze.'
    fi
    index_size=$size
    hash=$(digest "$index" 2>/dev/null) || fail 'Index konnte nicht gehasht werden.'
    [[ $hash == "${args[--expected-index-sha256]}" ]] ||
        fail 'Index stimmt nicht mit unabhängig vorgegebenem Digest überein.'
    index_lines=('format=craftos-install-index-v1' 'profile=candidate-only'
                 "revision=$revision" 'platform=linux/amd64')
}

verify_bundle() {
    local kind=$1 dir=$2 suffix=$3 folder=$4 archive file actual_hash info_hash size hashes
    local -a sizes=()
    local -a contents
    check_dir "$dir" || fail "$kind: absolutes lesbares Paketverzeichnis ohne Verknüpfungen erforderlich."
    contents=("$dir"/*)
    (( ${#contents[@]} == 3 )) || fail "$kind: genau drei Kandidatendateien erforderlich."
    archive="craftos-$kind-$revision.$suffix"
    for file in "$archive" BUILD-INFO.txt SHA256SUMS; do
        check_file "$dir/$file" || fail "$kind: erwartete reguläre Kandidatendatei fehlt oder ist ungeeignet."
        if $indexed; then
            size=$(stat -c '%s' -- "$dir/$file" 2>/dev/null) || fail "$kind: Dateigröße nicht prüfbar."
            [[ $size =~ ^[1-9][0-9]{0,9}$ ]] ||
                fail "$kind: Dateigröße außerhalb der Kandidatengrenze."
            if [[ $file == "$archive" ]]; then
                (( size <= 8589934592 )) || fail "$kind: Archiv zu groß."
            else
                (( size <= 4096 )) || fail "$kind: Metadaten zu groß."
            fi
            sizes+=("$size")
            member_sizes+=("$size")
        fi
    done
    # Compare exact expected format instead of evaluating paths from a manifest.
    cmp -s -- "$dir/BUILD-INFO.txt" <(
        printf 'version=%s\ncommit=%s\nartifact=%s\n' "$revision" "$revision" "$archive"
    ) || fail "$kind: BUILD-INFO passt nicht zur erwarteten Revision."
    actual_hash=$(digest "$dir/$archive" 2>/dev/null) || fail "$kind: Archiv konnte nicht gehasht werden."
    info_hash=$(digest "$dir/BUILD-INFO.txt" 2>/dev/null) || fail "$kind: BUILD-INFO konnte nicht gehasht werden."
    cmp -s -- "$dir/SHA256SUMS" <(
        printf '%s  %s\n%s  BUILD-INFO.txt\n' "$actual_hash" "$archive" "$info_hash"
    ) || fail "$kind: Prüfsumme oder exaktes Manifest stimmt nicht."
    if $indexed; then
        hashes=$(digest "$dir/SHA256SUMS" 2>/dev/null) || fail "$kind: Manifest konnte nicht gehasht werden."
        index_lines+=("$(printf 'member=%s/%s\t%s\t%s' "$folder" "$archive" "${sizes[0]}" "$actual_hash")"
                      "$(printf 'member=%s/BUILD-INFO.txt\t%s\t%s' "$folder" "${sizes[1]}" "$info_hash")"
                      "$(printf 'member=%s/SHA256SUMS\t%s\t%s' "$folder" "${sizes[2]}" "$hashes")")
    fi
}

verify_pair() {
    local expected
    member_sizes=()
    if $indexed; then verify_index_pin; fi
    verify_bundle backend-linux-amd64 "$backend_dir" oci.tar backend
    verify_bundle web "$web_dir" tar.gz web
    if $indexed; then
        member_sizes+=("$index_size")
        cmp -s -- "$index" <(printf '%s\n' "${index_lines[@]}") ||
            fail 'Index ist nicht der exakte kanonische Kandidatenindex.'
        expected=$(printf '%s\n' "${index_lines[@]}" | sha256sum) ||
            fail 'Erwarteter Index konnte nicht gehasht werden.'
        [[ $expected == "${args[--expected-index-sha256]}  -" ]] ||
            fail 'Kanonischer Index stimmt nicht mit unabhängig vorgegebenem Digest überein.'
    fi
}

check_space() {
    local free_kib additional_kib=$1
    free_kib=$(df -k --output=avail -- "$state" 2>/dev/null | awk '
        NR==1 { if (NF!=1 || $1!="Avail") bad=1; next }
        NR==2 { if (NF!=1 || $1 !~ /^[0-9]+$/) bad=1; else value=$1; next }
        { bad=1 }
        END { if (bad || NR!=2) exit 1; print value }
    ') || fail 'Freier Speicherplatz konnte nicht geprüft werden.'
    [[ $free_kib =~ ^(0|[1-9][0-9]{0,17})$ ]] || fail 'Unerwartete Speicherplatz-Angabe.'
    (( free_kib >= min_mib * 1024 + additional_kib )) || fail 'Vorgegebener Mindestfreiraum nicht vorhanden.'
}

# Pin the operator-owned directory as cwd. All persistent writes use fixed
# relative names below it. The lock coordinates instances of this command,
# not an untrusted administrator or other non-cooperating writers.
lock_state() {
    if [[ ${#state} -gt 4096 || $state =~ [[:cntrl:]] ]] || ! private_dir "$state"; then
        fail 'Privater kanonischer Zustandsordner (0700) erforderlich.'
    fi
    cd -P -- "$state" 2>/dev/null || fail 'Zustandsordner nicht erreichbar.'
    exec {state_fd}< .
    flock -n "$state_fd" 2>/dev/null || fail 'Zustandsordner belegt oder nicht sperrbar.'
    [[ . -ef $state && . -ef /proc/self/fd/$state_fd ]] || fail 'Zustandsordner ausgetauscht.'
}
binding() {
    printf '%s\n' 'format=craftos-install-stage-v1' 'profile=candidate-only' 'platform=linux/amd64' \
        "installation=$installation" "engine=$engine_choice" "https_port=$port" \
        "revision=$revision" "index_sha256=${args[--expected-index-sha256]}"
}
stage_snapshot() {
    local root=$1 file
    local -a entries
    [[ . -ef $state ]] && private_dir "$state" || return 1
    entries=(./*)
    (( ${#entries[@]} == 1 )) || return 1
    private_dir "$root" && private_dir "$backend_dir" && private_dir "$web_dir" || return 1
    entries=("$root"/*)
    (( ${#entries[@]} == 4 )) || return 1
    check_file "$root/installation.v1" || return 1
    for file in "${members[@]}" "$root/installation.v1"; do
        [[ -O $file && $(stat -c '%a' -- "$file" 2>/dev/null) == 600 ]] || return 1
    done
    # The enclosing folder is renamed during commit. Compare its device and
    # inode, then the full metadata of all unchanged children across the move.
    stat -c '%d:%i:%f:%u:%g' -- "$state" "$root" 2>/dev/null || return 1
    stamp "$root/installation.v1" || return 1
    observe_inputs
}
verify_stage() {
    local root="$state/$1" before
    select_inputs "$root/backend" "$root/web" "$root/candidate.index"
    before=$(stage_snapshot "$root") || fail 'Ablage fehlt, ist unvollständig, fremd oder nicht privat.'
    binding | cmp -s -- "$root/installation.v1" - || fail 'Installationszuordnung stimmt nicht mit den Sollwerten überein.'
    verify_pair
    verified_snapshot=$(stage_snapshot "$root") || fail 'Ablage während der Prüfung verändert.'
    [[ $before == "$verified_snapshot" ]] || fail 'Ablage während der Prüfung verändert.'
}
stage_candidate() {
    local pending pending_id i after
    local -a sources=("${members[@]}")
    pending=$(mktemp -d -- '.pending.XXXXXXXXXX' 2>/dev/null) || fail 'Private Zwischenablage nicht möglich.'
    pending_id=$(stat -c '%d:%i' -- "$pending") || fail 'Zwischenablage nicht prüfbar.'
    mkdir -m 700 -- "$pending/backend" "$pending/web" 2>/dev/null || fail 'Private Paketordner fehlen.'
    # Bound each read by its verified size and create each target exclusively.
    # Leave an incomplete private tree for inspection on error, never purge it.
    select_inputs "$pending/backend" "$pending/web" "$pending/candidate.index"
    for i in "${!sources[@]}"; do
        dd if="${sources[i]}" of="${members[i]}" bs=1M count="${member_sizes[i]}" \
            iflag=count_bytes,nofollow,nonblock conv=excl,fsync status=none 2>/dev/null ||
            fail 'Paketkopie fehlgeschlagen. Private Zwischenablage separat prüfen.'
    done
    select_inputs "${args[--backend-dir]}" "${args[--web-dir]}" "${args[--index]}"
    after=$(observe_inputs) || fail 'Kandidaten beim Kopieren verändert.'
    [[ $after == "$inputs_before" ]] || fail 'Kandidaten beim Kopieren verändert.'
    binding | dd of="$pending/installation.v1" conv=excl,fsync status=none 2>/dev/null ||
        fail 'Installationszuordnung konnte nicht abgelegt werden.'
    verify_stage "$pending"
    sync -- "$pending/backend" "$pending/web" "$pending" 2>/dev/null ||
        fail 'Dateisystem hat die Zwischenablage nicht bestätigt.'
    check_space 0
    # Same parent, one rename. GNU mv -n also returns success when it skips.
    if [[ ! . -ef $state ]] || ! mv -nT -- "$pending" candidate 2>/dev/null ||
        [[ -e $pending || -L $pending || -L candidate ||
           $(stat -c '%d:%i' -- candidate 2>/dev/null) != "$pending_id" ]]; then
        fail 'Ablage nicht eindeutig übernommen. Vorhandenen Zustand separat prüfen.'
    fi
    sync -- . 2>/dev/null || fail 'Ablage nicht bestätigt. Zustand separat prüfen.'
    select_inputs "$state/candidate/backend" "$state/candidate/web" "$state/candidate/candidate.index"
    if ! after=$(stage_snapshot "$state/candidate") || [[ $after != "$verified_snapshot" ]]; then
        fail 'Ablage nach Übernahme nicht eindeutig. Zustand separat prüfen.'
    fi
}

# Offline accounting of inert bytes only. The record is external to both
# copies. Never use it as a path list, source of commands or trust anchor.
pair_snapshot() {
    local dir file metadata i
    local -a entries
    for dir in "${pair_dirs[@]}"; do
        [[ ${#dir} -le 4096 && ! $dir =~ [[:cntrl:]] ]] && private_dir "$dir" || return 1
        entries=("$dir"/*)
        if [[ $dir == "$media" ]]; then
            (( ${#entries[@]} == 5 )) || return 1
        else
            (( ${#entries[@]} == 1 )) || return 1
        fi
    done
    for i in "${!pair_files[@]}"; do
        file=${pair_files[i]}
        [[ -f $file && ! -L $file && -r $file && -O $file ]] || return 1
        metadata=$(stat -c '%a:%h:%s' -- "$file" 2>/dev/null) || return 1
        [[ $metadata =~ ^600:1:([1-9][0-9]{0,9})$ ]] && (( BASH_REMATCH[1] <= pair_limits[i] )) || return 1
    done
    stamp "$state" "$state/candidate" "${pair_dirs[@]}" "${pair_files[@]}"
}

verify_inventory() {
    local backup=${args[--backup]} card=${args[--card]} media=${args[--media-dir]}
    local proof decision release installer manifest_sha backup_sha before after row i j
    local -a pair_dirs=("$media" "${card%/*}" "${backup%/*}")
    local -a pair_files=("$card" "$media/release.manifest" "$media/provenance.bundle"
                         "$media/approval.bundle" "$media/release.bundle" "$media/installer.bundle" "$backup")
    local -a pair_limits=(8192 4096 1048576 1048576 8589934592 8589934592 8589934592)
    [[ ${args[--expected-card-sha256]} =~ ^[a-f0-9]{64}$ &&
       ${args[--installer-revision]} =~ ^[a-f0-9]{40}$ &&
       ${args[--snapshot-unix]} =~ ^[1-9][0-9]{0,9}([.][0-9]{1,9})?$ ]] ||
        fail 'Unabhängige Kartensumme, Installer-Revision und genauer Aufnahmezeitpunkt erforderlich.'
    [[ $backup == /* && ${backup##*/} =~ ^[0-9]{20}-[0-9a-f]{32}\.cob$ &&
       $card == /*/pair.v1 ]] || fail 'Satzkennung und externe Bestandskarte erforderlich.'
    before=$(pair_snapshot) || fail 'Privates Inventar unvollständig, ungeeignet oder außerhalb der Größenlimits.'
    for i in "${!pair_dirs[@]}"; do
        for ((j=0; j<i; j++)); do
            [[ ! ${pair_dirs[i]} -ef ${pair_dirs[j]} ]] || fail 'Getrennte private Bestände erforderlich.'
        done
    done
    [[ $(digest "$card" 2>/dev/null) == "${args[--expected-card-sha256]}" ]] ||
        fail 'Bestandskarte weicht vom unabhängig erwarteten Digest ab.'

    # Reject absent copies and a foreign card before reading large archives.
    # Keep the stage lock until all copies have been compared.
    verify_stage candidate

    # This fixed synthetic inventory records declared per-platform manifest
    # and config IDs. Neither the images nor any verifier are loaded here.
    local -a declared expected roles=(backend cache maintenance objects postgres scanner)
    mapfile -t -n 15 declared 2>/dev/null < "$media/release.manifest" || fail 'Medienmanifest unlesbar.'
    (( ${#declared[@]} == 8 + ${#roles[@]} )) || fail 'Unvollständige Medienidentitäten.'
    release=$(digest "$media/release.bundle" 2>/dev/null) || fail 'Release-Kopie unlesbar.'
    installer=$(digest "$media/installer.bundle" 2>/dev/null) || fail 'Installer-Kopie unlesbar.'
    expected=('manifest_format=craftos-candidate-media-v1' 'repository=rygos/CraftOS'
              'platform=linux/amd64' "release_version=$revision" "installer_version=${args[--installer-revision]}"
              "index_sha256=${args[--expected-index-sha256]}" "release_sha256=$release" "installer_sha256=$installer")
    for i in "${!roles[@]}"; do
        row=${declared[i+8]}
        [[ $row =~ ^image\.([a-z]+)=sha256:[a-f0-9]{64},sha256:[a-f0-9]{64}$ &&
           ${BASH_REMATCH[1]} == "${roles[i]}" ]] || fail 'Unvollständige Medienidentitäten.'
        expected+=("$row")
    done
    printf '%s\n' "${expected[@]}" | cmp -s -- "$media/release.manifest" - ||
        fail 'Manifest, Version oder lokale Medien stimmen nicht überein.'
    manifest_sha=$(digest "$media/release.manifest" 2>/dev/null) || fail 'Manifest unlesbar.'
    proof=$(digest "$media/provenance.bundle" 2>/dev/null) || fail 'Herkunftsbeleg unlesbar.'
    decision=$(digest "$media/approval.bundle" 2>/dev/null) || fail 'Entscheidungsbeleg unlesbar.'
    backup_sha=$(digest "$backup" 2>/dev/null) || fail 'Sicherungskopie unlesbar.'
    printf '%s\n' 'format=craftos-pair-inventory-v1' 'profile=candidate-only' \
        "installation=$installation" "engine=$engine_choice" "https_port=$port" \
        "backup_id=${backup##*/}" "snapshot_unix=${args[--snapshot-unix]}" "backup_sha256=$backup_sha" \
        "provenance_sha256=$proof" "approval_sha256=$decision" "manifest_sha256=$manifest_sha" \
        "${expected[@]}" | cmp -s -- "$card" - ||
        fail 'Zuordnung von Sicherung, Version und Belegen stimmt nicht.'
    after=$(pair_snapshot) || fail 'Inventar während der Prüfung verändert.'
    [[ $after == "$before" ]] || fail 'Inventar während der Prüfung verändert.'
    after=$(stage_snapshot "$state/candidate") || fail 'Kandidatenablage während der Prüfung verändert.'
    [[ $after == "$verified_snapshot" ]] || fail 'Kandidatenablage während der Prüfung verändert.'
}

# Enclose the complete A inventory check in B's locked observation. The
# subshell isolates A's directory, expected bytes and snapshot from B's.
verify_change_copies() (
    local prior_index=${args[--expected-index-sha256]} next_index=${args[--expected-next-index-sha256]} after
    state=${args[--next-state-dir]}
    revision=${args[--next-revision]}
    [[ $revision =~ ^[0-9a-f]{40}$ && $revision != "${args[--revision]}" &&
       $next_index =~ ^[0-9a-f]{64}$ && $next_index != "$prior_index" &&
       $revision =~ [1-9a-f] && ${args[--revision]} =~ [1-9a-f] &&
       ! $state -ef ${args[--state-dir]} ]] ||
        fail 'Zwei getrennte Ablagen mit verschiedenen Revisionen und Indizes erforderlich.'
    args[--expected-index-sha256]=$next_index
    lock_state
    verify_stage candidate
    (
        state=${args[--state-dir]}
        revision=${args[--revision]}
        args[--expected-index-sha256]=$prior_index
        lock_state
        verify_inventory
    )
    after=$(stage_snapshot "$state/candidate") || fail 'Nächste Ablage während der Prüfung verändert.'
    [[ $after == "$verified_snapshot" ]] || fail 'Nächste Ablage während der Prüfung verändert.'
)

prepare_engine() {
    # Select a local engine using read-only queries and a private empty profile.
    # Never use an inherited remote endpoint or registry credentials.
    [[ -n ${HOME:-} && -d $HOME ]] || fail 'Benutzerverzeichnis fehlt.'
    scratch=$(mktemp -d /tmp/craftos-install-check.XXXXXXXXXX) || fail 'Privates Prüfverzeichnis konnte nicht erstellt werden.'
    verifier_name=
    cleanup() {
        if [[ $mode == verify-release ]] && ! remove_verifier; then
            printf '%s\n' 'Eigener Prüfcontainer nicht sicher bereinigt. Privaten Prüfstand kontrollieren.' >&2
            return 1
        fi
        rm -rf -- "$scratch"
    }
    trap cleanup EXIT
    trap 'exit 1' INT TERM HUP
    mkdir -- "$scratch/docker"
    printf '{}\n' > "$scratch/auth.json"
    profile=(env -i "PATH=$PATH" "HOME=$HOME" "XDG_RUNTIME_DIR=/run/user/$EUID"
             "DOCKER_CONFIG=$scratch/docker" "REGISTRY_AUTH_FILE=$scratch/auth.json" LC_ALL=C)
    cli() { timeout --kill-after=2s 15s "${profile[@]}" "${engine[@]}" "$@" 2>/dev/null; }

    if [[ $engine_choice == podman ]]; then
        command -v podman >/dev/null || fail 'Podman fehlt.'
        engine=(podman --remote=false)
        product=$(cli --version) || fail 'Lokales Podman nicht erreichbar.'
        [[ $product =~ ^podman\ version\ [0-9]+\.[0-9]+\.[0-9]+([+.-][a-zA-Z0-9.-]+)?$ ]] ||
            fail 'Podman-Version nicht eindeutig.'
        info=$(cli info --format '{{.Host.Security.Rootless}} {{.Host.OS}} {{.Host.Arch}} {{.Host.ServiceIsRemote}}') ||
            fail 'Lokale Podman-Informationen nicht verfügbar.'
        [[ $info == 'true linux amd64 false' ]] || fail 'Rootless-Podman auf Linux/amd64 erforderlich.'
        printf '%s\n' 'Lokales Rootless-Podman/amd64: geprüft.'
    else
        command -v docker >/dev/null || fail 'Docker fehlt.'
        selected=false
        # Same local endpoints as the lab; never use Docker contexts or DOCKER_HOST.
        for socket in "/run/user/$EUID/docker.sock" /var/run/docker.sock; do
            # Only the synthetic verifier also accepts a system-managed socket
            # under /run/<vendor> through the standard /run/docker.sock link.
            if [[ $mode == verify-release && $socket == /var/run/docker.sock && -L $socket ]]; then
                socket=$(realpath -e -- "$socket" 2>/dev/null) || continue
                [[ $socket =~ ^/run/[a-zA-Z0-9._-]+/docker[.]sock$ && ! -w /run && ! -w ${socket%/*} &&
                   $(stat -c '%u' -- "${socket%/*}") == "$(stat -c '%u' -- /run)" &&
                   $(stat -c '%u' -- "$socket") == "$(stat -c '%u' -- /run)" ]] || continue
            fi
            [[ -S $socket && ! -L $socket ]] || continue
            engine=(docker --host "unix://$socket")
            product=$(cli --version) || continue
            [[ $product == 'Docker version '* ]] || continue
            version=$(cli version --format '{{.Server.Version}}') || continue
            [[ $version =~ ^([0-9]{1,4})\.[0-9]{1,4}\.[0-9]{1,4}(\+[a-zA-Z0-9.-]+)?$ ]] || continue
            major=${BASH_REMATCH[1]}
            (( 10#$major >= 28 )) || continue
            info=$(cli version --format '{{.Server.Os}} {{.Server.Arch}}') || continue
            [[ $info == 'linux amd64' ]] || continue
            selected=true
            break
        done
        $selected || fail 'Echte lokale Docker Engine >=28 auf Linux/amd64 mit zugänglichem Unix-Socket erforderlich.'
        printf '%s\n' 'Lokale Docker Engine >=28/amd64: geprüft.'
    fi
}

# Fixed, disjoint private inputs. Bound the number of entries observed before
# the existing stage check expands a glob. Never use a package-supplied path.
release_snapshot() {
    local dir entries file meta i j
    local -a counts=(1 4 3 3 5 5 3 1)
    for i in "${!release_dirs[@]}"; do
        dir=${release_dirs[i]}
        [[ ${#dir} -le 4096 && ! $dir =~ [[:cntrl:]] ]] && private_dir "$dir" || return 1
        for ((j=0; j<i; j++)); do
            [[ ! $dir -ef ${release_dirs[j]} ]] || return 1
        done
        entries=$(find "$dir" -mindepth 1 -maxdepth 1 -printf . 2>/dev/null |
                  head -c "$((counts[i]+1))") || return 1
        (( ${#entries} == counts[i] )) || return 1
    done
    for i in "${!release_files[@]}"; do
        file=${release_files[i]}
        [[ -f $file && ! -L $file && -r $file && -O $file ]] || return 1
        meta=$(stat -c '%a:%h:%s' -- "$file" 2>/dev/null) || return 1
        [[ $meta =~ ^600:1:([1-9][0-9]{0,9})$ ]] && (( BASH_REMATCH[1] <= release_limits[i] )) || return 1
    done
    stamp "${release_dirs[@]}" "${release_files[@]}"
}

release_stream() {
    local i size
    for i in "${!release_files[@]}"; do
        size=$(stat -c '%s' -- "${release_files[i]}") || return 1
        [[ $size =~ ^[1-9][0-9]{0,9}$ ]] && (( size <= release_limits[i] )) || return 1
        printf '%s\n' "$size" || return 1
        dd if="${release_files[i]}" bs=1M count="$size" iflag=count_bytes,nonblock,nofollow status=none || return 1
    done
}

remove_verifier() {
    local id identity
    [[ -n $verifier_name ]] || return 0
    if [[ -s $scratch/cid ]]; then
        id=$(head -c 65 -- "$scratch/cid") || return 1
    else
        # A failed create may have reached the engine before the cidfile
        # was written. Reconcile by the per-call label, never by name alone.
        id=$(cli container ls --all --quiet --no-trunc --filter "label=org.craftos.verifier=${scratch##*/}" |
             head -c 66) || return 1
        [[ -n $id ]] || return 0
    fi
    [[ $id =~ ^[a-f0-9]{64}$ ]] || return 1
    identity=$(cli container inspect --format '{{.Name}} {{index .Config.Labels "org.craftos.verifier"}}' "$id") ||
        return 1
    [[ ${identity#/} == "$verifier_name ${scratch##*/}" ]] || return 1
    cli container rm --force --volumes "$id" >/dev/null || return 1
    verifier_name=
}

run_verifier() {
    local id actual image="${args[--verifier-sha256]}"
    local -a controls=()
    if [[ $engine_choice == podman ]]; then
        controls=(--http-proxy=false --image-volume=ignore --read-only-tmpfs=false)
    else
        image="sha256:$image"
    fi
    # Creating without starting lets us check the effective config ID even if
    # an engine resolves an ID-shaped string as a local tag. No host mounts.
    verifier_name="craftos-verify-${scratch##*.}"
    cli container create --pull=never --platform=linux/amd64 --network=none --read-only --cap-drop=ALL \
        --security-opt=no-new-privileges --pids-limit=64 --log-driver=none --no-healthcheck \
        --user=1654:1654 --interactive --name "$verifier_name" --label "org.craftos.verifier=${scratch##*/}" \
        --cidfile "$scratch/cid" "${controls[@]}" --entrypoint=/usr/bin/python3 "$image" \
        -I -B /opt/craftos/verify.py "${args[--verifier-sha256]}" "${args[--expected-anchor-sha256]}" \
        "${args[--expected-checkpoint-sha256]}" "$installation" "$revision" \
        "${args[--installer-revision]}" "${args[--expected-index-sha256]}" >/dev/null || return 1
    id=$(head -c 65 -- "$scratch/cid" 2>/dev/null) || return 1
    [[ $id =~ ^[a-f0-9]{64}$ ]] || return 1
    actual=$(cli container inspect --format '{{.Image}} {{index .Config.Labels "org.craftos.verifier"}} {{len .Mounts}}' "$id") ||
        return 1
    [[ ${actual#sha256:} == "${args[--verifier-sha256]} ${scratch##*/} 0" ]] || return 1
    release_stream 2>/dev/null |
        timeout --kill-after=2s 180s "${profile[@]}" "${engine[@]}" container start --attach --interactive "$id" 2>/dev/null |
        cmp -s - <(printf 'craftos-synthetic-verification-v1\n') || return 1
    [[ $(cli container inspect --format '{{.State.Status}} {{.State.ExitCode}}' "$id") == 'exited 0' ]] || return 1
    remove_verifier
}

verify_release() {
    local media=${args[--media-dir]} proof=${args[--proof-dir]} trust=${args[--trust-dir]}
    local current=${args[--checkpoint-dir]} key before after prefix
    local -a release_dirs=("$state" "$state/candidate" "$state/candidate/backend" "$state/candidate/web"
                           "$media" "$proof" "$trust" "$current")
    local -a release_files=("$current/current.v1" "$trust/anchor.pub" "$trust/status.v1" "$trust/status.sig"
                            "$proof/release.v1" "$media/release.manifest" "$media/provenance.bundle" "$media/approval.bundle"
                            "$proof/tests.evidence" "$proof/scan.evidence" "$proof/sbom.evidence" "$proof/licences.evidence"
                            "$media/release.bundle" "$media/installer.bundle")
    local -a release_limits=(4096 32 4096 64 4096 4096 64 64 1048576 1048576 1048576 1048576 8388608 8589934592)
    for key in --expected-checkpoint-sha256 --expected-anchor-sha256 --verifier-sha256; do
        [[ ${args[$key]} =~ ^[0-9a-f]{64}$ ]] || fail 'Unabhängige vollständige Prüfsummen erforderlich.'
    done
    [[ ${args[--installer-revision]} =~ ^[0-9a-f]{40}$ ]] || fail 'Vollständige Installer-Revision erforderlich.'
    before=$(release_snapshot) || fail 'Getrennte private Prüfbestände unvollständig oder ungeeignet.'
    # Verify the independent pin and the bound helper ID *before* any execution.
    printf -v prefix 'format=craftos-offline-checkpoint-v1\nverifier_sha256=%s\n' "${args[--verifier-sha256]}"
    if [[ $(digest "${release_files[0]}" 2>/dev/null) != "${args[--expected-checkpoint-sha256]}" ||
          $(digest "${release_files[1]}" 2>/dev/null) != "${args[--expected-anchor-sha256]}" ]] ||
        ! cmp -s -n "${#prefix}" -- "${release_files[0]}" <(printf '%s' "$prefix"); then
        fail 'Prüfstand, Prüfprogramm oder Vertrauensanker weicht vom unabhängigen Soll ab.'
    fi
    verify_stage candidate
    prepare_engine >/dev/null
    run_verifier || fail 'Offline-Prüfung gesperrt. Prüfcontainer, Signaturen, Prüfstand und Paket prüfen.'
    if ! after=$(release_snapshot) || [[ $before != "$after" ]]; then
        fail 'Prüfbestand während der Prüfung verändert.'
    fi
    if ! after=$(stage_snapshot "$state/candidate") || [[ $verified_snapshot != "$after" ]]; then
        fail 'Kandidatenablage während der Prüfung verändert.'
    fi
}

if $offline; then
    if [[ $mode == verify-pair && -v args[--next-state-dir] ]]; then
        verify_change_copies
        printf '%s\n' 'Synthetisches Inventar A und getrennte Kandidatenablage B stimmen mit den Vorgaben überein.' \
            'Keine Herkunftsprüfung, keine Versionsfreigabe, kein Restore und kein Wechsel.'
        exit 0
    fi
    lock_state
    if [[ $mode == verify-release ]]; then
        verify_release
        printf '%s\n' 'Synthetische Herkunfts- und Freigabesignatur sowie Paketbytes geprüft.' \
            'Keine Installation, keine Restore-, Feldtest- oder Produktionsfreigabe.'
        exit 0
    fi
    if [[ $mode == verify-pair ]]; then
        verify_inventory
        printf '%s\n' 'Synthetisches Inventar und Dateiprüfsummen stimmen überein.' \
            'Keine Herkunftsprüfung, keine Bestätigung der Image-IDs, kein Restore und keine Freigabe.'
        exit 0
    fi
    verify_stage candidate
    printf '%s\n' 'Private Kandidatenkopie und Installationszuordnung stimmen. Keine Engine- oder Portprüfung.' \
        'Keine Signatur, keine Installation, keine Restore- oder Produktionsfreigabe.'
    exit 0
fi

select_inputs "${args[--backend-dir]}" "${args[--web-dir]}" "${args[--index]:-}"
if [[ $mode == plan || $mode == stage ]]; then
    if [[ ${#state} -gt 4096 || $state =~ [[:cntrl:]] ]] || ! empty_state; then
        fail 'Nur mit leerem privatem Zustand und kanonischem Pfad möglich.'
    fi
    state_before=$(stamp "$state") || fail 'Zustandsordner nicht prüfbar.'
    inputs_before=$(observe_inputs) || fail 'Prüfung nur mit exakten kanonischen Kandidatendateien möglich.'
fi
verify_pair
if $indexed; then
    printf '%s\n' 'Kandidatenindex: sechs Dateien, Revision, Größen und unabhängiger Digest geprüft.'
else
    printf '%s\n' 'Nur lokale Kandidatenkonsistenz geprüft (kein unabhängiger Index-Digest).'
fi
printf '%s\n' 'Host/Migrator- und Web-Kandidat: erwartete Revision und Prüfsummen stimmen.'

if ! private_dir "$state" || [[ ! -w $state ]]; then
    fail 'Datenverzeichnis muss bereits existieren, absolut, ohne Verknüpfungen und privat (0700) im Besitz des Benutzers sein.'
fi
empty_state || fail 'Datenverzeichnis ist nicht leer. Nur Erstinstallation prüfen, kein Upgrade.'
copy_kib=0
if [[ $mode == stage ]]; then
    copy_kib=1  # binding receipt, plus the individually rounded seven file sizes
    for bytes in "${member_sizes[@]}"; do copy_kib=$((copy_kib + (bytes + 1023) / 1024)); done
fi
check_space "$copy_kib"
printf '%s\n' 'Leeres privates Datenverzeichnis und vorgegebener Mindestfreiraum: geprüft.'

# Inspect both address families. Do not bind, reserve, stop or probe a service.
# Any socket using the requested local port conservatively counts as busy.
port_hex=$(printf '%04X' "$port")
port_status=0
awk -v port="$port_hex" '
    FNR==1 {
        files++
        width=(files==1 ? 8 : 32)
        if ($1!="sl" || $2!="local_address" ||
            ($3!="rem_address" && $3!="remote_address") || $4!="st") bad=1
        next
    }
    {
        if (NF<4 || $1 !~ /^[0-9]+:$/ ||
            $4 !~ /^[0-9A-Fa-f][0-9A-Fa-f]$/) { bad=1; next }
        n=split($2,a,":")
        if (n!=2 || length(a[1])!=width || a[1] !~ /^[0-9A-Fa-f]+$/ ||
            a[2] !~ /^[0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f]$/) { bad=1; next }
        if (toupper(a[2])==port) busy=1
    }
    END {
        if (bad || files!=2) exit 2
        if (busy) exit 1
    }
' /proc/net/tcp /proc/net/tcp6 >/dev/null 2>&1 || port_status=$?
case $port_status in
    0) printf '%s\n' 'HTTPS-Port: derzeit kein lokaler TCP-Eintrag gefunden (nicht reserviert).' ;;
    1) fail 'HTTPS-Port bereits in Verwendung.' ;;
    *) fail 'Lokaler TCP-Portstatus (IPv4/IPv6) konnte nicht eindeutig geprüft werden.' ;;
esac

prepare_engine
if [[ $mode == stage ]]; then lock_state; fi
if [[ $mode == plan || $mode == stage ]]; then
    if ! empty_state || [[ $(stamp "$state") != "$state_before" ]] ||
        ! inputs_after=$(observe_inputs) || [[ $inputs_after != "$inputs_before" ]]; then
        fail 'Eingaben oder leerer Zustand haben sich während der Prüfung geändert.'
    fi
fi
if [[ $mode == stage ]]; then
    stage_candidate
    printf '%s\n' 'Private Kandidatenkopie abgelegt und geprüft. Keine Images geladen, kein Dienst gestartet.' \
        'Keine Produktionsfreigabe. Zur erneuten lokalen Prüfung verify-stage verwenden.'
elif [[ $mode == plan ]]; then
    resource="craftos-${installation//-/}"
    printf '\n%s\n' 'Installationsplan (Kandidat, nicht ausführbar, noch nicht installiert)'
    printf 'Installations-ID: %s\nEngine (lokal beobachtet): %s\nRevision: %s\nErwarteter Index-SHA256: %s\n' \
        "$installation" "$engine_choice" "$revision" "${args[--expected-index-sha256]}"
    printf 'Privater leerer Zustandsordner (Shell-escaped Anzeige): %q\n' "$state"
    printf 'Mindestfreiraum: %s MiB\n' "$min_mib"
    printf 'Vorgesehene Ressourcen (Namen/Labels nicht in der Engine überprüft):\n'
    printf '  Privates Netzwerk: %s-private; DB-DNS: postgres; Egress-Isolation noch zu bestätigen.\n' "$resource"
    printf '  Dienste: %s-postgres, %s-migrator, %s-host\n' "$resource" "$resource" "$resource"
    printf '  Persistente Volumes: %s-pgdata -> /var/lib/postgresql\n' "$resource"
    printf '                       %s-identity-keys -> /run/craftos/host/identity-keys\n' "$resource"
    printf '  Labels: org.craftos.installation=%s; org.craftos.profile=synthetic-candidate-only\n' "$installation"
    printf '  HTTPS: 127.0.0.1:%s -> 8443 (direkt, keine öffentliche Bindung); DB/Migrator ohne Host-Port.\n' "$port"
    cat <<'PLAN'
Vorgesehene getrennte Konfiguration (relative Pfade, noch nicht angelegt):
  PostgreSQL: config/postgres/server.crt, secrets/postgres/server.key;
              secrets/db-bootstrap/postgres-password nur bei Initialisierung.
  Migrator (1654:1654): secrets/migrator/migration.conn, eigene Lesefreigabe
                        und config/postgres/ca.crt; einmaliger Betreiberlauf.
  Host (1654:1654): secrets/host/runtime.conn, config/postgres/ca.crt,
                    config/host/https.crt, secrets/host/https.key; eigenes
                    persistentes Identitätsschlüssel-Volume.
  DB-Verbindung: postgres:5432/craftos mit VerifyFull, passendem DNS-Zertifikat
                 und expliziter CA. Keine zusätzlichen Laufzeitrechte.
Kein Zustand, keine Secrets, Container, Volumes oder Netzwerke angelegt.
Nur privates temporäres Prüfprofil für lesende Engine-Abfragen.
Die konkrete Secret-/UID-Abbildung und produktive Mount-Strategie sind
noch nicht festgelegt. Die Namen können mit vorhandenen Ressourcen
kollidieren; vor Aktivierung muss die echte Engine erneut geprüft werden.
Offen: unabhängige Herkunft/Freigabe, geprüfte Images (BL-004), sichere
Betreiber-Erstverwaltung, Web- und Dokumentbetrieb, vollständige
verschlüsselte Sicherung, Wiederherstellung, Upgrade- und Feldtestfreigabe.
PLAN
    printf '%s\n' 'Plan erstellt – nicht installiert, kein Dienst gestartet, keine Produktionsfreigabe.'
else
    printf '%s\n' 'Vorprüfung bestanden – nicht installiert, kein Dienst gestartet, keine Produktionsfreigabe.'
fi
printf '%s\n' 'Prüfsummen sind Integritätsbelege, keine Signatur. Speicher-/Portprüfung ist eine Momentaufnahme.'

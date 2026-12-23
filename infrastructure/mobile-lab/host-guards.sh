# Sourced by the launcher (and isolated source tests), not an entry point.
owned() {
  local kind=$1 name=$2 format
  if [[ $kind == container ]]; then format='{{index .Config.Labels "io.craftos.mobile-lab.run"}}'; else format='{{index .Labels "io.craftos.mobile-lab.run"}}'; fi
  local observed
  observed=$("${cli[@]}" "$kind" inspect --format "$format" "$name" 2>/dev/null) || return 1
  [[ $observed == "$run" ]]
}
unused() {
  ! "${cli[@]}" "$1" inspect "$2" >/dev/null 2>&1
}
remove_owned() {
  local kind=$1 name=$2 created=$3 state
  [[ $created == yes ]] || return 0
  owned "$kind" "$name" || { echo "Mobile Testlabor: resource ownership cannot be verified; cleanup refused" >&2; return 1; }
  if [[ $kind == container ]]; then
    state=$("${cli[@]}" container inspect --format '{{.State.Running}}' "$name" 2>/dev/null) || return 1
    if [[ $state == true ]]; then
      "${cli[@]}" stop --time 5 "$name" >/dev/null || true
    elif [[ $state != false ]]; then
      echo "Mobile Testlabor: resource state cannot be verified; cleanup refused" >&2; return 1
    fi
    owned "$kind" "$name" || return 1
    if "${cli[@]}" rm -f "$name" >/dev/null; then return 0; fi
    sleep 1
    owned "$kind" "$name" || return 1
    "${cli[@]}" rm -f "$name" >/dev/null
  else
    if "${cli[@]}" "$kind" rm "$name" >/dev/null; then return 0; fi
    sleep 1
    owned "$kind" "$name" || return 1
    "${cli[@]}" "$kind" rm "$name" >/dev/null
  fi
}
# No intermediate symlink or explicit source symlink. Relative regular files only.
validate_source() {
  local path=$1 component prefix= rest=$1
  [[ $path != /* && -n $path ]] || return 1
  while [[ $rest == */* ]]; do
    component=${rest%%/*}
    [[ -n $component && $component != . && $component != .. ]] || return 1
    prefix+="$component/"
    [[ -d ${prefix%/} && ! -L ${prefix%/} ]] || return 1
    rest=${rest#*/}
  done
  [[ -n $rest && $rest != . && $rest != .. && -f $path && ! -L $path ]]
}
# A private configuration and empty auth file, never host registry tokens,
# Docker contexts/builders, proxy values or container-client config overrides.
make_profile() {
  mkdir "$scratch/docker" "$scratch/config" "$scratch/home"
  printf '{"auths":{"https://index.docker.io/v1/":{}}}\n' > "$scratch/docker/config.json"
  printf '{"auths":{}}\n' > "$scratch/auth.json"
  profile=(env -i "PATH=$PATH" "HOME=$scratch/home" "XDG_RUNTIME_DIR=/run/user/$EUID"
           "XDG_DATA_HOME=${XDG_DATA_HOME:-$HOME/.local/share}"
           "XDG_CONFIG_HOME=$scratch/config" "DOCKER_CONFIG=$scratch/docker"
           "REGISTRY_AUTH_FILE=$scratch/auth.json")
}

valid_container_id() { [[ $1 =~ ^[0-9a-f]{64}$ ]]; }
owned_container() {
  valid_container_id "$1" && owned container "$1"
}

# Preserve system registry policy; refuse unsupported credential helper
# configuration instead of replacing that policy. Only the normal one-line
# built-in auth-file helper is supported; unfamiliar syntax fails closed.
registry_helpers_safe() {
  local file line safe_helper='^[[:space:]]*credential-helpers[[:space:]]*=[[:space:]]*\[[[:space:]]*"containers-auth.json"[[:space:]]*\][[:space:]]*(#.*)?$'
  for file in "$@"; do
    [[ -e $file ]] || continue
    [[ -f $file && -r $file ]] || return 1
    while IFS= read -r line || [[ -n $line ]]; do
      [[ $line =~ ^[[:space:]]*# ]] && continue
      if [[ $line == *credential-helpers* || $line == *additional-layer-store-auth-helper* || $line == *\\* ]]; then
        [[ $line =~ $safe_helper ]] || return 1
      fi
    done < "$file"
  done
}

# Podman can automatically inject configured host mounts and devices even
# without run --volume/--device. Preserve admin config; refuse such setups.
mount_defaults_safe() {
  local file line
  for file in "$@"; do
    [[ -e $file ]] || continue
    [[ -f $file && -r $file ]] || return 1
    while IFS= read -r line || [[ -n $line ]]; do
      [[ $line =~ ^[[:space:]]*(#.*)?$ ]] || return 1
    done < "$file"
  done
}
container_defaults_safe() {
  local file line guarded='(^|[^[:alnum:]_])(devices|volumes|env|env_host|http_proxy|hooks_dir|default_mounts_file|base_hosts_file|mounts|privileged|pidns|ipcns|utsns|cgroupns|userns|netns)([^[:alnum:]_]|$)'
  local harmless='^[[:space:]]*(devices|volumes|env|hooks_dir|mounts)[[:space:]]*=[[:space:]]*\[[[:space:]]*\][[:space:]]*(#.*)?$'
  local disabled='^[[:space:]]*(env_host|http_proxy|privileged)[[:space:]]*=[[:space:]]*false[[:space:]]*(#.*)?$'
  local private_ns='^[[:space:]]*(pidns|ipcns|utsns|cgroupns|netns)[[:space:]]*=[[:space:]]*"private"[[:space:]]*(#.*)?$'
  for file in "$@"; do
    [[ -e $file ]] || continue
    [[ -f $file && -r $file ]] || return 1
    while IFS= read -r line || [[ -n $line ]]; do
      [[ $line =~ ^[[:space:]]*# ]] && continue
      # Detect guarded names anywhere in active TOML, including dotted and
      # inline-table keys. Only the exact simple harmless assignments are
      # accepted; refuse unfamiliar syntax without printing values.
      if [[ $line =~ $guarded || $line == *\\* ]]; then
        [[ $line =~ $harmless || $line =~ $disabled || $line =~ $private_ns ]] || return 1
      fi
    done < "$file"
  done
}

hook_defaults_safe() {
  local file
  for file in "$@"; do
    [[ ! -e $file && ! -L $file ]] || return 1
  done
}

# Runtime logs are from the disposable, offline, credential-free lab only.
# Never inspect or read logs from a mutable name or unverified resource.
report_owned_failure() {
  local id=$1 role=$2
  if ! owned_container "$id"; then
    printf 'Mobile Testlabor: %s ownership could not be verified\n' "$role" >&2
    return 0
  fi
  printf 'Mobile Testlabor: %s diagnostics (own disposable container)\n' "$role" >&2
  "${cli[@]}" container inspect --format 'state={{.State.Status}} exit={{.State.ExitCode}}' "$id" >&2 || true
  owned_container "$id" || return 0
  "${cli[@]}" logs --tail 60 "$id" >&2 || true
}

# Require the one exact loopback publication and no guest port publication.
verify_viewer_ports() {
  local viewer=$1 emulator=$2 port=$3 published all guest
  owned_container "$viewer" && owned_container "$emulator" || return 1
  published=$("${cli[@]}" port "$viewer" 6080/tcp 2>/dev/null) || return 1
  all=$("${cli[@]}" port "$viewer" 2>/dev/null) || return 1
  guest=$("${cli[@]}" port "$emulator" 2>/dev/null) || return 1
  [[ $published == "127.0.0.1:$port" &&
     $all == "6080/tcp -> 127.0.0.1:$port" && -z $guest ]]
}

# Podman 4.9.3 was observed leaking a per-container network namespace after
# successful scoped removal. This is the lowest verified engine release for
# this lab; reject unknown/prerelease strings rather than guessing.
supported_podman_version() {
  local version=$1 major minor
  [[ $version =~ ^podman[[:space:]]version[[:space:]](0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,2})$ ]] || return 1
  major=${BASH_REMATCH[1]} minor=${BASH_REMATCH[2]}
  ((major > 5 || (major == 5 && minor >= 7)))
}

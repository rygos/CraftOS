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
  local kind=$1 name=$2 created=$3
  [[ $created == yes ]] || return 0
  owned "$kind" "$name" || { echo "Mobile Testlabor: resource ownership cannot be verified; cleanup refused" >&2; return 1; }
  if [[ $kind == container ]]; then "${cli[@]}" rm -f "$name" >/dev/null; else "${cli[@]}" "$kind" rm "$name" >/dev/null; fi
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

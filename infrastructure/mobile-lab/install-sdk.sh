#!/usr/bin/env bash
set -euo pipefail
[[ ${ACCEPT_ANDROID_SDK_LICENSE:-} == yes ]]
scratch=$(mktemp -d)
trap 'rm -rf -- "$scratch"' EXIT
while read -r sha size dest archive revision; do
  curl -q --proto '=https' --proto-redir '=https' -fSL --retry 3 --connect-timeout 20 --max-time 900 -o "$scratch/archive.zip" "https://dl.google.com/android/repository/$archive"
  [[ $(stat -c %s "$scratch/archive.zip") == "$size" ]]
  printf '%s  %s\n' "$sha" "$scratch/archive.zip" | sha1sum --strict --check
  mkdir "$scratch/unpacked"
  unzip -q "$scratch/archive.zip" -d "$scratch/unpacked"
  shopt -s dotglob nullglob
  roots=("$scratch/unpacked"/*)
  [[ ${#roots[@]} == 1 && -d ${roots[0]} ]]
  mkdir -p "$ANDROID_HOME/$(dirname "$dest")"
  mv "${roots[0]}" "$ANDROID_HOME/$dest"
  actual=$(sed -n 's/^Pkg.Revision[[:space:]]*=[[:space:]]*//p' "$ANDROID_HOME/$dest/source.properties" | tr -d '\r')
  [[ "$actual" == "$revision" ]] || { echo "SDK revision mismatch: $dest ($actual)" >&2; exit 1; }
  if [[ $dest == system-images/android-34/default/x86_64 ]]; then
    # Vendor repository metadata labels r04 as revision 4, while the verified
    # exact archive's embedded source.properties reports revision 2.
    properties="$ANDROID_HOME/$dest/source.properties"
    grep -Eq '^AndroidVersion.ApiLevel[[:space:]]*=[[:space:]]*34[[:space:]]*$' "$properties"
    grep -Eq '^SystemImage.Abi[[:space:]]*=[[:space:]]*x86_64[[:space:]]*$' "$properties"
    grep -Eq '^SystemImage.TagId[[:space:]]*=[[:space:]]*default[[:space:]]*$' "$properties"
  fi
  rm "$scratch/archive.zip"; rmdir "$scratch/unpacked"
done < /tmp/sdk.lock
python3 -B /tmp/sdk_metadata.py "$ANDROID_HOME" /tmp/sdk.lock /tmp/sdk-metadata.json
set +o pipefail
yes | "$ANDROID_HOME/cmdline-tools/24.0/bin/sdkmanager" --sdk_root="$ANDROID_HOME" --licenses
set -o pipefail

#!/usr/bin/env bash
# Downloads the pinned Impeller SDK archives (eng/impeller/impeller.lock.json) into artifacts/impeller/<rid>/,
# verifying each against the release's SHA256SUMS. Usage: eng/impeller/fetch-natives.sh [rid...]
# (default: the host's RID). RIDs: osx-arm64 osx-x64 linux-x64 linux-arm64 android-arm64
# android-arm android-x64 win-x64 win-arm64, and the Apple frameworks ios tvos maccatalyst.
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
lock="$root/eng/impeller/impeller.lock.json"
source_repo=$(python3 -I -c "import json,sys;print(json.load(open(sys.argv[1]))['source'])" "$lock")
tag=$(python3 -I -c "import json,sys;print(json.load(open(sys.argv[1]))['tag'])" "$lock")
header_sha=$(python3 -I -c "import json,sys;print(json.load(open(sys.argv[1]))['headerSha256'])" "$lock")

rids=("$@")
if [ ${#rids[@]} -eq 0 ]; then
  case "$(uname -s)-$(uname -m)" in
    Darwin-arm64) rids=(osx-arm64) ;;
    Darwin-x86_64) rids=(osx-x64) ;;
    Linux-x86_64) rids=(linux-x64) ;;
    Linux-aarch64) rids=(linux-arm64) ;;
    *) echo "pass a RID" >&2; exit 1 ;;
  esac
fi

dl="$root/artifacts/impeller/downloads/$tag"
mkdir -p "$dl"
[ -f "$dl/SHA256SUMS" ] || gh release download "$tag" -R "$source_repo" -p SHA256SUMS -D "$dl"

for rid in "${rids[@]}"; do
  archive="impeller-$tag-$rid.tar.gz"
  out="$root/artifacts/impeller/$rid"
  [ -f "$dl/$archive" ] || gh release download "$tag" -R "$source_repo" -p "$archive" -D "$dl"
  (cd "$dl" && grep " $archive\$" SHA256SUMS | shasum -a 256 -c -)
  rm -rf "$out" && mkdir -p "$out"
  tar -xzf "$dl/$archive" -C "$out" --strip-components 1
  if [ -f "$out/include/impeller.h" ]; then
    actual=$(shasum -a 256 "$out/include/impeller.h" | cut -d' ' -f1)
    [ "$actual" = "$header_sha" ] || { echo "impeller.h of $rid doesn't match the lock ($actual)" >&2; exit 1; }
  fi
  echo "$rid -> $out"
done

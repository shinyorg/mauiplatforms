#!/usr/bin/env bash
# Headless snapshots of SampleTv on an Apple TV simulator: boots the device without opening Simulator/DeviceHub,
# installs the app, opens one gallery demo (SAMPLETV_PAGE) and saves a screenshot, plus the app's log for that page.
#
#   tools/tv-snapshot.sh <page-key>[,<page-key>...] [out-dir]
#
# Environment:
#   TV_DEVICE   simulator UDID (default: the first available "Apple TV 4K ... (at 1080p)")
#   TV_WAIT     seconds to wait after launch before the screenshot (default 6)
#   TV_NOBUILD  set to skip the build
#   TV_FOCUS    passed to the app as SAMPLETV_FOCUS (a demo may use it to focus a named element)
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
pages="${1:?page key(s), comma separated}"
out="${2:-$root/artifacts/tv-snapshots}"
wait="${TV_WAIT:-6}"
mkdir -p "$out"

device="${TV_DEVICE:-$(xcrun simctl list devices available | grep -m1 'Apple TV 4K.*at 1080p' | grep -oE '[0-9A-F-]{36}')}"
[ -n "$device" ] || { echo "no Apple TV simulator found" >&2; exit 1; }

if [ -z "${TV_NOBUILD:-}" ]; then
  dotnet build "$root/samples/SampleTv/SampleTv.csproj" -c "${TV_CONFIG:-Debug}" -nologo -v q 2>&1 | grep -E " error |Error\(s\)" || true
fi
app="$(ls -d "$root"/samples/SampleTv/bin/${TV_CONFIG:-Debug}/net*-tvos/tvossimulator-*/SampleTv.app | sort -r | head -1)"
bundle="$(/usr/libexec/PlistBuddy -c "Print CFBundleIdentifier" "$app/Info.plist")"

xcrun simctl boot "$device" 2>/dev/null || true
xcrun simctl bootstatus "$device" -b >/dev/null
xcrun simctl install "$device" "$app"

IFS=',' read -ra keys <<< "$pages"
for key in "${keys[@]}"; do
  xcrun simctl terminate "$device" "$bundle" 2>/dev/null || true
  # a launch right after an install can be refused while the system settles: try once more, then skip the page
  launched=""
  for attempt in 1 2; do
    if SIMCTL_CHILD_SAMPLETV_PAGE="$key" SIMCTL_CHILD_SAMPLETV_FOCUS="${TV_FOCUS:-}" \
        xcrun simctl launch --terminate-running-process "$device" "$bundle" >/dev/null 2>&1; then
      launched=1
      break
    fi
    sleep 3
  done
  if [ -n "$launched" ]; then
    sleep "$wait"
    xcrun simctl io "$device" screenshot "$out/$key.png" >/dev/null 2>&1
    # the app's Console output goes to the unified log: keep this page's share of it beside the screenshot
    xcrun simctl spawn "$device" log show --last "$((wait + 4))s" --style compact \
      --predicate "process == \"$(basename "$app" .app)\"" > "$out/$key.log" 2>/dev/null || true
    echo "$out/$key.png"
  else
    echo "launch failed: $key" >&2
  fi
done

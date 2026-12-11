#!/usr/bin/env bash
# Drives SampleTv with the Siri Remote on an Apple TV simulator, headlessly (XCUITest's XCUIRemote; no Simulator
# window): launches a gallery page, runs a script of presses and screenshots.
#
#   tools/tv-remote.sh <page-key> "<script>" [out-dir]
#   tools/tv-remote.sh guide "shot:start;right;right;wait:1;shot:later;down;shot:down"
#
# Script steps (';' separated): up down left right select menu playpause home | hold-<button>:<seconds> |
# repeat:<n>:<button> | wait:<seconds> | shot:<name> | openurl:<url> | launch | terminate
# The page key may be empty ("") to act on whatever is in front (the Home screen, say).
#
# Environment: TV_DEVICE (simulator UDID), TV_NOBUILD (skip building SampleTv), TV_FOCUS (SAMPLETV_FOCUS),
# TV_BUNDLE (another app to drive).
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
page="${1-}"
script="${2:?script}"
out="${3:-$root/artifacts/tv-remote}"
mkdir -p "$out"
out="$(cd "$out" && pwd)"

device="${TV_DEVICE:-$(xcrun simctl list devices available | grep -m1 'Apple TV 4K.*at 1080p' | grep -oE '[0-9A-F-]{36}')}"
[ -n "$device" ] || { echo "no Apple TV simulator found" >&2; exit 1; }

if [ -z "${TV_NOBUILD:-}" ]; then
  dotnet build "$root/samples/SampleTv/SampleTv.csproj" -c "${TV_CONFIG:-Debug}" -nologo -v q 2>&1 | grep -E " error |Error\(s\)" || true
fi
app="$(ls -d "$root"/samples/SampleTv/bin/${TV_CONFIG:-Debug}/net*-tvos/tvossimulator-*/SampleTv.app | sort -r | head -1)"

driver="$root/tests/TvRemoteDriver"
derived="$driver/build"
if [ ! -d "$driver/TvRemoteDriver.xcodeproj" ]; then
  (cd "$driver" && xcodegen generate -q)
fi
products="$derived/Build/Products"
if [ -z "$(ls "$products"/*.xctestrun 2>/dev/null)" ] || [ "$driver/Driver/RemoteDriverTests.swift" -nt "$(ls "$products"/*.xctestrun | head -1)" ]; then
  xcodebuild build-for-testing -project "$driver/TvRemoteDriver.xcodeproj" -scheme RemoteDriver \
    -destination "id=$device" -derivedDataPath "$derived" -quiet 2>&1 | grep -E "error|BUILD" || true
fi
xctestrun="$(ls "$products"/*.xctestrun | head -1)"

xcrun simctl boot "$device" 2>/dev/null || true
xcrun simctl bootstatus "$device" -b >/dev/null
xcrun simctl install "$device" "$app"

TEST_RUNNER_TV_PAGE="$page" TEST_RUNNER_TV_SCRIPT="$script" TEST_RUNNER_TV_OUT="$out" \
TEST_RUNNER_TV_FOCUS="${TV_FOCUS:-}" TEST_RUNNER_TV_BUNDLE="${TV_BUNDLE:-}" \
  xcodebuild test-without-building -xctestrun "$xctestrun" -destination "id=$device" 2>&1 \
  | grep -E "\[driver\]|error:|failed|TEST (SUCCEEDED|FAILED)" || true
ls "$out"/*.png 2>/dev/null

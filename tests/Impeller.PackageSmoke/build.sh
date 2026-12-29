#!/usr/bin/env bash
# Builds the smoke apps against the Impeller packages of version $1 in artifacts/nuget (plus nuget.org for the rest).
# The web app is published with AOT, as apps ship it; the Linux and Windows apps are published and checked for their natives. Fails on the first app that doesn't build.
set -euo pipefail
version="${1:?usage: build.sh <impeller package version>}"
cd "$(dirname "$0")"
export NUGET_PACKAGES="${NUGET_PACKAGES:-$PWD/obj/packages}"
common=(-p:ImpellerSmokeVersion="$version" -nologo -v q)
dotnet build Smoke.iOS -c Release -r iossimulator-arm64 "${common[@]}"
dotnet build Smoke.iOS -c Release -r ios-arm64 -p:EnableCodeSigning=false "${common[@]}"
dotnet build Smoke.MacOS -c Release "${common[@]}"
dotnet build Smoke.Android -c Release "${common[@]}"
dotnet publish Smoke.Web -c Release -o obj/web "${common[@]}"
test -f obj/web/wwwroot/index.html
# Linux and Windows are published from the packages (Windows cross-built: build only), and each must carry its natives
# next to the executable: a host that can't find them only fails when the app starts.
dotnet publish Smoke.Linux -c Release -r linux-x64 --self-contained false -o obj/linux "${common[@]}"
test -f obj/linux/libimpeller.so
test -f obj/linux/libHarfBuzzSharp.so
dotnet publish Smoke.Windows -c Release -r win-x64 --self-contained false -o obj/windows "${common[@]}"
for native in impeller.dll libEGL.dll libGLESv2.dll libHarfBuzzSharp.dll; do test -f "obj/windows/$native"; done
echo "Impeller package smoke test passed for $version"

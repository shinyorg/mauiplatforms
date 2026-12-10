#!/usr/bin/env bash
# Builds the smoke apps against the Impeller packages of version $1 in artifacts/nuget (plus nuget.org for the rest).
# The web app is published with AOT, as apps ship it. Fails on the first app that doesn't build.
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
echo "Impeller package smoke test passed for $version"

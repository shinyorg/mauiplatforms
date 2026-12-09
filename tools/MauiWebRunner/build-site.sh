#!/usr/bin/env bash
# Builds the static site in dist/: the start page (site/), the HTML renderer under dom/, the Skia renderer under skia/,
# the Graphics renderer (Microsoft.Maui.Graphics) under graphics/, the Impeller renderer under impeller/ (it needs the
# pinned impeller-natives web library: ../../eng/impeller/fetch-natives.sh browser-wasm)
# and the mauiwebrunner CLI executables under cli/. CI deploys it to GitHub Pages under runner/, beside the web gallery
# (https://shinyorg.github.io/mauiplatforms/runner/). Serve dist/ from any static host (.nojekyll keeps _framework).
set -euo pipefail
cd "$(dirname "$0")"

rm -rf dist publish
for runner in Web Skia Graphics Impeller; do
    dotnet publish "Runner.$runner/Runner.$runner.csproj" -c Release -o "publish/$runner" -p:WarningLevel=0 -p:GeneratePackageOnBuild=false -clp:ErrorsOnly
done

mkdir -p dist/cli
cp -R site/. dist/
cp -R publish/Web/wwwroot dist/dom
cp -R publish/Skia/wwwroot dist/skia
cp -R publish/Graphics/wwwroot dist/graphics
cp -R publish/Impeller/wwwroot dist/impeller

# The CLI: framework-dependent single files (about 2 MB each) that need .NET 10 or later, which building a MAUI app needs anyway.
for rid in osx-arm64 osx-x64 win-x64 linux-x64; do
    dotnet publish Cli/Cli.csproj -c Release -r "$rid" -o "publish/cli/$rid" -clp:ErrorsOnly
    ext=""
    [[ "$rid" == win-* ]] && ext=".exe"
    cp "publish/cli/$rid/mauiwebrunner$ext" "dist/cli/mauiwebrunner-$rid$ext"
done
chmod +x dist/cli/mauiwebrunner-osx-* dist/cli/mauiwebrunner-linux-*

# Pages can't serve the precompressed copies.
find dist \( -name '*.br' -o -name '*.gz' \) -delete
touch dist/.nojekyll
# The CLI caches the runner per build: a new deploy gets a fresh cache.
echo "$(git rev-parse --short HEAD 2>/dev/null || echo dev)-$(date -u +%Y%m%d%H%M%S)" > dist/version.txt
rm -rf publish

du -sh dist dist/dom dist/skia dist/graphics dist/impeller dist/cli
find dist -type f -size +50M -exec ls -lh {} \;

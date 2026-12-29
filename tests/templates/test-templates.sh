#!/usr/bin/env bash
# Creates an app from each Platform.Maui.Web template and builds it, against the packages in a local feed (the ones the
# build just packed): the templates' stamped versions, the SDK and the packages they reference must all resolve and
# build together. The templates go into a private template hive, so the user's own `dotnet new` list is untouched.
#
#   tests/templates/test-templates.sh [feed]      (default: artifacts/nuget)
#
# Builds the browser target of each app (maui-browser's Android/iOS/Mac Catalyst targets are .NET MAUI's own).
set -euo pipefail

repo="$(cd "$(dirname "$0")/../.." && pwd)"
feed="$(cd "${1:-$repo/artifacts/nuget}" && pwd)"
dotnet="${DOTNET:-dotnet}"

template_pack="$(ls -t "$feed"/Platform.Maui.Web.Templates.*.nupkg | head -1)"
version="$(basename "$template_pack" .nupkg)"
version="${version#Platform.Maui.Web.Templates.}"
echo "Templates $version from $feed"

work="$(mktemp -d "${TMPDIR:-/tmp}/maui-web-templates.XXXXXX")"
trap 'rm -rf "$work"' EXIT
hive="$work/hive"

# A rebuilt local version (x.y.z-dev) keeps its number: drop the cached copies so the feed's are used.
packages="$("$dotnet" nuget locals global-packages --list | sed -E 's/^global-packages: //')"
for id in platform.maui.web platform.maui.web.essentials platform.maui.web.sdk platform.maui.web.maps platform.maui.web.skiasharp; do
  rm -rf "$packages/$id/$version"
done

cat > "$work/nuget.config" <<CONFIG
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="$feed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
CONFIG

"$dotnet" new install "$template_pack" --debug:custom-hive "$hive" > /dev/null

status=0
for template in mauiweb maui-browser; do
  echo "== dotnet new $template"
  app="$work/$template"
  "$dotnet" new "$template" -o "$app" -n TemplateApp --debug:custom-hive "$hive" > /dev/null
  cp "$work/nuget.config" "$app/nuget.config"
  if ! "$dotnet" build "$app" -c Release -f net11.0-browser -nologo -v q; then
    echo "!! $template failed to build"
    status=1
  fi
done

exit $status

# Package matrix

All ids below are the NuGet `PackageId`s in the repository's `src/*/*.csproj`. Namespaces are the ones the
registration methods live in.

## Web (DOM) family (`vX.Y.Z` tags) and tvOS family (`tvos-vX.Y.Z` tags; `vX.Y.Z` with web up to 0.9.4-beta)

| Package | TFM | What | Registration (namespace) |
|---|---|---|---|
| `Platform.Maui.Web` | `net11.0-browser` | DOM backend | `UseMauiAppWeb(_ => new App())` (`Microsoft.Maui.Platform.Web.Hosting`); app class `WebMauiApplication` (`Microsoft.Maui.Platform.Web`) |
| `Platform.Maui.Web.Essentials` (project `Platform.Maui.Essentials.Web`) | `net11.0-browser` | Browser Essentials for **every** web backend (DOM, Skia, Impeller, Maui.Graphics) | `UseWebEssentials()` (`Microsoft.Maui.Essentials.Web`) |
| `Platform.Maui.Web.Sdk` | MSBuild SDK | `net11.0-browser` inside a MAUI single project | `<Project Sdk="Platform.Maui.Web.Sdk/<version>">` |
| `Platform.Maui.Web.Templates` | templates | `dotnet new maui-browser` (single project), `dotnet new mauiweb` (browser only) | |
| `Platform.Maui.Web.SkiaSharp` | `net11.0-browser` | SkiaSharp's `SKCanvasView` on the DOM backend | `UseSkiaSharpWeb()` instead of `UseSkiaSharp()` (`Microsoft.Maui.Platform.Web.Hosting`) |
| `Platform.Maui.Web.Maps` | `net11.0-browser` | MAUI `Map` with Leaflet + OpenStreetMap | `UseMauiMapsWeb()` instead of `UseMauiMaps()` (`Microsoft.Maui.Platform.Web.Hosting`) |
| `Platform.Maui.TvOS` | `net11.0-tvos` | Apple TV backend | `UseTvOSMauiApp(_ => new App())` (`Microsoft.Maui.Platform.TvOS.Hosting`); app delegate `TvOSMauiApplication` |
| `Platform.Maui.Essentials.TvOS` | `net11.0-tvos` | tvOS Essentials | `builder.UseTvOSEssentials()` (`using Microsoft.Maui.Essentials.TvOS;`) |

## Skia family (`skia-vX.Y.Z`)

| Package | TFM | App class / entry | Registration (namespace) |
|---|---|---|---|
| `Platform.Maui.Skia` | `net11.0` | core (dependency of every host) | `OperatingSystem.IsSkia()` |
| `Platform.Maui.Skia.MacOS` | `net11.0-macos` | `MacSkiaApplication`, `MacSkiaApplication.Run<T>(args)` | `UseMauiAppSkiaMacOS` (`Microsoft.Maui.Platform.Skia.MacOS`) |
| `Platform.Maui.Skia.MacOS.Essentials` | `net11.0-macos` | | `UseSkiaMacOSEssentials()` (`Microsoft.Maui.Essentials.Skia.MacOS`) |
| `Platform.Maui.Skia.iOS` | `net11.0-ios` | `IosSkiaApplication`, `IosSkiaApplication.Run<T>(args)` | `UseMauiAppSkiaIos` (`Microsoft.Maui.Platform.Skia.iOS`) |
| `Platform.Maui.Skia.Android` | `net11.0-android` | `SkiaActivity` | `UseMauiAppSkiaAndroid` (`Microsoft.Maui.Platform.Skia.Android`) |
| `Platform.Maui.Skia.Web` | `net11.0-browser` | `WebSkiaApplication`, `RunAsync()` | `UseMauiAppSkiaWeb` (`Microsoft.Maui.Platform.Skia.Web`) |
| `Platform.Maui.Skia.Linux` | `net11.0` | `LinuxSkiaApplication`, `LinuxSkiaApplication.Run<T>(args)` | `UseMauiAppSkiaLinux` (`Microsoft.Maui.Platform.Skia.Linux`) |
| `Platform.Maui.Skia.Linux.Essentials` | `net11.0` | | `UseSkiaLinuxEssentials()` (`Microsoft.Maui.Essentials.Skia.Linux`) |
| `Platform.Maui.Skia.Windows` | `net11.0-windows` | `WindowsSkiaApplication`, `WindowsSkiaApplication.Run<T>(args)` (returns `int`) | `UseMauiAppSkiaWindows` (`Microsoft.Maui.Platform.Skia.Windows`) |
| `Platform.Maui.Skia.Windows.Essentials` | `net11.0-windows` | | `UseSkiaWindowsEssentials()` (`Microsoft.Maui.Essentials.Skia.Windows`) |
| `Platform.Maui.Skia.Maps` | `net11.0` | | `UseMauiMapsSkia()` (`Microsoft.Maui.Platform.Skia.Maps`) |
| `Platform.Maui.Skia.SkiaSharp` | `net11.0` | | `UseSkiaSharpSkia()` (`Microsoft.Maui.Platform.Skia.SkiaSharpViews`) |

## Impeller family (`impeller-vX.Y.Z`)

| Package | TFM | App class / entry | Registration (namespace) |
|---|---|---|---|
| `Platform.Maui.Impeller` | `net11.0` | core | `OperatingSystem.IsImpeller()` |
| `Platform.Maui.Impeller.Interop` | `net11.0`, `net11.0-browser` | generated binding of Impeller's C API (dependency) | |
| `Platform.Maui.Impeller.Native.macOS` / `.iOS` / `.Android` / `.Linux` / `.Windows` / `.Web` | | Impeller natives (dependencies of the hosts) | |
| `Platform.Maui.Impeller.MacOS` | `net11.0-macos` | `MacImpellerApplication`, `Run<T>(args)` | `UseMauiAppImpellerMacOS` (`Microsoft.Maui.Platform.Impeller.MacOS`) |
| `Platform.Maui.Impeller.MacOS.Essentials` | `net11.0-macos` | | `UseImpellerMacOSEssentials()` (`Microsoft.Maui.Essentials.Impeller.MacOS`) |
| `Platform.Maui.Impeller.iOS` | `net11.0-ios` | `IosImpellerApplication`, `Run<T>(args)` | `UseMauiAppImpellerIos` (`Microsoft.Maui.Platform.Impeller.iOS`) |
| `Platform.Maui.Impeller.Android` | `net11.0-android` | `ImpellerActivity` | `UseMauiAppImpellerAndroid` (`Microsoft.Maui.Platform.Impeller.Android`) |
| `Platform.Maui.Impeller.Web` | `net11.0-browser` | `WebImpellerApplication`, `RunAsync()` | `UseMauiAppImpellerWeb` (`Microsoft.Maui.Platform.Impeller.Web`) |
| `Platform.Maui.Impeller.Linux` | `net11.0` | `LinuxImpellerApplication`, `Run<T>(args)` | `UseMauiAppImpellerLinux` (`Microsoft.Maui.Platform.Impeller.Linux`) |
| `Platform.Maui.Impeller.Linux.Essentials` | `net11.0` | | `UseImpellerLinuxEssentials()` (`Microsoft.Maui.Essentials.Impeller.Linux`) |
| `Platform.Maui.Impeller.Windows` | `net11.0-windows` | `WindowsImpellerApplication`, `Run<T>(args)` (returns `int`) | `UseMauiAppImpellerWindows` (`Microsoft.Maui.Platform.Impeller.Windows`) |
| `Platform.Maui.Impeller.Windows.Essentials` | `net11.0-windows` | | `UseImpellerWindowsEssentials()` (`Microsoft.Maui.Essentials.Impeller.Windows`) |
| `Platform.Maui.Impeller.Maps` | `net11.0` | | `UseMauiMapsImpeller()` (`Microsoft.Maui.Platform.Impeller.Maps`) |

## Maui.Graphics family (`mg-vX.Y.Z`)

| Package | TFM | App class / entry | Registration (namespace) |
|---|---|---|---|
| `Platform.Maui.Graphics` | `net11.0` | core | `OperatingSystem.IsMg()` |
| `Platform.Maui.Graphics.MacOS` | `net11.0-macos` | `MacMgApplication`, `Run<T>(args)` | `UseMauiAppMgMacOS` (`Microsoft.Maui.Platform.MauiGraphics.MacOS`) |
| `Platform.Maui.Graphics.MacOS.Essentials` | `net11.0-macos` | | `UseMgMacOSEssentials()` (`Microsoft.Maui.Essentials.MauiGraphics.MacOS`) |
| `Platform.Maui.Graphics.iOS` | `net11.0-ios` | `IosMgApplication`, `Run<T>(args)` | `UseMauiAppMgIos` (`Microsoft.Maui.Platform.MauiGraphics.iOS`) |
| `Platform.Maui.Graphics.Android` | `net11.0-android` | `MgActivity` | `UseMauiAppMgAndroid` (`Microsoft.Maui.Platform.MauiGraphics.Android`) |
| `Platform.Maui.Graphics.Web` | `net11.0-browser` | `WebMgApplication`, `RunAsync()` | `UseMauiAppMgWeb` (`Microsoft.Maui.Platform.MauiGraphics.Web`) |
| `Platform.Maui.Graphics.Linux` | `net11.0` | `LinuxMgApplication`, `Run<T>(args)` | `UseMauiAppMgLinux` (`Microsoft.Maui.Platform.MauiGraphics.Linux`) |
| `Platform.Maui.Graphics.Linux.Essentials` | `net11.0` | | `UseMgLinuxEssentials()` (`Microsoft.Maui.Essentials.MauiGraphics.Linux`) |
| `Platform.Maui.Graphics.Windows` | `net11.0-windows` | `WindowsMgApplication`, `Run<T>(args)` (returns `int`) | `UseMauiAppMgWindows` (`Microsoft.Maui.Platform.MauiGraphics.Windows`) |
| `Platform.Maui.Graphics.Windows.Essentials` | `net11.0-windows` | | `UseMgWindowsEssentials()` (`Microsoft.Maui.Essentials.MauiGraphics.Windows`) |
| `Platform.Maui.Graphics.Maps` | `net11.0` | | `UseMauiMapsMg()` (`Microsoft.Maui.Platform.MauiGraphics.Maps`) |

There is no `Platform.Maui.Graphics.Web.Essentials` or `Platform.Maui.Impeller.Web.Essentials` package any more:
every web head uses `Platform.Maui.Web.Essentials` and `UseWebEssentials()`. Never emit `UseMgWebEssentials` or
`UseImpellerWebEssentials`.

## Drawn layer (`drawn-vX.Y.Z`, latest 0.1.0-beta.1)

| Package | TFM | Registration (namespace) |
|---|---|---|
| `Platform.Maui.Drawn` | `net11.0` | `UseDrawnNative()`, `AddDrawnRenderer<TView>()`, `AddDrawnDecorator<TView>()` (`Microsoft.Maui.Platform.Drawn`) |
| `Platform.Maui.Drawn.Skia` | `net11.0` | `UseDrawnSkia()` (`Microsoft.Maui.Platform.Drawn.Skia`) |
| `Platform.Maui.Drawn.Impeller` | `net11.0` | `UseDrawnImpeller()` (`Microsoft.Maui.Platform.Drawn.Impeller`) |
| `Platform.Maui.Drawn.Graphics` | `net11.0` | `UseDrawnGraphics()` (`Microsoft.Maui.Platform.Drawn.Graphics`) |
| `Platform.Maui.Drawn.DevFlow` | `net11.0` | `AddMauiDevFlowAgent()` (`Microsoft.Maui.Platform.Drawn.DevFlow`) |

## Themes (`themes-vX.Y.Z`, latest 0.1.2-beta)

| Package | TFM | Registration (namespace) |
|---|---|---|
| `Platform.Maui.Themes` | `net11.0`, `net11.0-browser` | `UseMauiThemes()`, `MauiThemes.Apply(MauiThemes.Material, app)` (`Platform.Maui.Themes`) |
| `Platform.Maui.Themes.Skia` | `net11.0` | `UseSkiaThemes()` instead of `UseMauiThemes()` (`Platform.Maui.Themes.Skia`) |
| `Platform.Maui.Themes.Impeller` | `net11.0` | `UseImpellerThemes()` (`Platform.Maui.Themes.Impeller`) |
| `Platform.Maui.Themes.Graphics` | `net11.0` | `UseGraphicsThemes()` (`Platform.Maui.Themes.Graphics`) |
| `Platform.Maui.Themes.Web` | `net11.0-browser` | `UseWebThemes()` on Platform.Maui.Web: fields in the theme's frames (`Platform.Maui.Themes.Web`) |

Themes: `Cupertino`, `Material`, `Fluent`, `Adwaita`, `MacOS`, `HighContrast` (or `null` for none); docs in `docs/themes`.

## Shiny controls for these backends (`controls-vX.Y.Z`, latest 1.0.0-beta.1)

See the `shiny-maui-platform-controls` skill: `Shiny.Maui.Controls.Web`, `.Camera.Web`, `.MediaElement.Web`,
`.Office.Web`, `.Drawn`, `.Camera.Drawn`, `.MediaElement.Drawn`, `.Office.Skia`, `.TvOS`, `.TvOS.TopShelf`. All
registration methods are in the `Shiny` namespace.

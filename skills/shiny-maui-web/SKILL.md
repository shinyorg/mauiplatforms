---
name: shiny-maui-web
description: Set up and ship a .NET MAUI app in the browser with Platform.Maui.Web - WebAssembly, every control a real DOM element, no Blazor - as a web-only project, a MAUI single project with net11.0-browser (Platform.Maui.Web.Sdk, maui-browser template) or a web head beside an existing app; index.html/main.js, Program.cs with WebMauiApplication, UseMauiAppWeb and UseWebEssentials, MAUI resources served from the site root, splash screen, CSS theming, publishing to static hosts, SkiaSharp and Maps add-ons, libraries with web assets, and known limitations
auto_invoke: true
triggers:
  - maui web
  - maui browser
  - maui webassembly
  - maui wasm
  - maui in the browser
  - maui without blazor
  - dom backend
  - Platform.Maui.Web
  - Platform.Maui.Web.Essentials
  - Platform.Maui.Web.Sdk
  - Platform.Maui.Web.Templates
  - Platform.Maui.Web.SkiaSharp
  - Platform.Maui.Web.Maps
  - maui-browser
  - mauiweb
  - dotnet new maui-browser
  - net11.0-browser
  - Microsoft.NET.Sdk.WebAssembly
  - WebMauiApplication
  - UseMauiAppWeb
  - UseWebEssentials
  - UseSkiaSharpWeb
  - UseMauiMapsWeb
  - WebSplashScreen
  - HostElementSelector
  - WebPage.SetModalPresentationStyle
  - WebModalPresentationStyle
  - WebAuthenticatorWeb
  - WebFilePickerExtensions
  - MauiWebAssets
  - WebAssets.ImportModuleAsync
  - Platforms/Browser
  - "--maui-accent"
  - maui-web.css
  - "#if BROWSER"
  - "#if WEB"
  - MAUIWEB001
  - maui web runner
  - mauiwebrunner
---

# Shiny MAUI Web (Platform.Maui.Web)

You are an expert in `Platform.Maui.Web`, a .NET MAUI backend that runs a MAUI app on WebAssembly with every control
rendered as a real DOM element (`<button>`, `<input>`, `<dialog>`, SVG for shapes, a 2D canvas for GraphicsView),
positioned by MAUI's own layout engine. No Blazor, no Razor, no canvas-drawn UI.

## When to Use This Skill

- Create a MAUI app for the browser, or add the browser to an existing MAUI app
- Configure `index.html`, `main.js`, `Program.cs`, resources, the splash screen, theming or publishing
- Use SkiaSharp's `SKCanvasView` or MAUI Maps in the browser
- Ship JavaScript/CSS from a MAUI library to web apps
- For a **drawn** web head (Skia, Impeller, Maui.Graphics in a `<canvas>`), use `shiny-maui-skia`,
  `shiny-maui-impeller` or `shiny-maui-graphics` instead; they share `Platform.Maui.Web.Essentials` with this backend.

## Library Overview

**GitHub**: https://github.com/shinyorg/mauiplatforms (docs/web/readme.md) · **Docs**: https://shinylib.net/mauiplatforms/web/
**Live sample**: https://shinyorg.github.io/mauiplatforms/

| Package | Purpose |
|---|---|
| `Platform.Maui.Web` | The backend (`net11.0-browser`); brings in `Microsoft.Maui.Controls` |
| `Platform.Maui.Web.Essentials` | AppInfo, Preferences, Geolocation, Clipboard, ... over Web APIs (optional) |
| `Platform.Maui.Web.Sdk` | MSBuild SDK: `net11.0-browser` as one more target framework of a MAUI single project |
| `Platform.Maui.Web.Templates` | `dotnet new maui-browser` (single project) and `dotnet new mauiweb` (web only) |
| `Platform.Maui.Web.SkiaSharp` | `SKCanvasView` in the browser |
| `Platform.Maui.Web.Maps` | MAUI's `Map` drawn with Leaflet |

Prerelease, released by `vX.Y.Z` tags (`v0.9.5-beta` at the time of writing; tvOS has its own `tvos-v` tags). Requires the
.NET 11 SDK and MAUI 11.0.10+. **No workload** (`wasm-tools` only for AOT, or with `Platform.Maui.Web.SkiaSharp`).

## Quick start: templates

```bash
dotnet new install Platform.Maui.Web.Templates
dotnet new maui-browser -n MyApp      # Android, iOS, Mac Catalyst and net11.0-browser in one project
cd MyApp
dotnet run -f net11.0-browser

dotnet new mauiweb -n MyWebApp        # a browser-only app
```

## Setup: a web-only app

### 1. `MyApp.csproj`

```xml
<Project Sdk="Microsoft.NET.Sdk.WebAssembly">
  <PropertyGroup>
    <TargetFramework>net11.0-browser</TargetFramework>
    <OutputType>Exe</OutputType>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <!-- Required by the [JSImport] interop the backend generates. -->
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <!-- Read at runtime by AppInfo. -->
    <ApplicationTitle>My App</ApplicationTitle>
    <ApplicationId>com.example.myapp</ApplicationId>
    <ApplicationDisplayVersion>1.0</ApplicationDisplayVersion>
    <ApplicationVersion>1</ApplicationVersion>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Platform.Maui.Web" Version="*-*" />
    <PackageReference Include="Platform.Maui.Web.Essentials" Version="*-*" />
  </ItemGroup>
</Project>
```

The SDK is `Microsoft.NET.Sdk.WebAssembly`, **not** `Microsoft.NET.Sdk.BlazorWebAssembly`. Don't set `UseMaui`.

### 2. `wwwroot/index.html` and `wwwroot/main.js`

```html
<!DOCTYPE html>
<html lang="en">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover" />
    <title>My App</title>
    <link rel="icon" href="favicon.svg" />
    <script type="module" src="./main.js"></script>
</head>
<body></body>
</html>
```

```js
import { dotnet } from './_framework/dotnet.js';

const { runMain } = await dotnet.create();
await runMain();
```

Use `runMain()`, **never** `dotnet.run()`: `run()` exits the runtime when `Main` returns and stops the app.

### 3. `Program.cs` and `MauiProgram.cs`

```csharp
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Web;

namespace MyApp;

public class MyWebApp : WebMauiApplication
{
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

    // Optional: host inside part of an existing page instead of the whole page.
    // protected override string? HostElementSelector => "#app";
}

public static class Program
{
    public static Task Main() => new MyWebApp().RunAsync();
}
```

```csharp
using Microsoft.Maui.Essentials.Web;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Web.Hosting;

namespace MyApp;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiAppWeb(_ => new App())       // instead of UseMauiApp<App>()
            .UseWebEssentials()         // optional
            .ConfigureFonts(fonts => fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular"));
        return builder.Build();
    }
}
```

`App`, pages, Shell, XAML (XamlC and SourceGen inflators verified), bindings and styles are standard MAUI.

### 4. Run and publish

```bash
dotnet run                                   # dev server; open the printed App url
dotnet publish -c Release -o publish         # upload publish/wwwroot to any static host
```

Hosting checklist:
- `.wasm` must be served as `application/wasm`. Serve the `.br`/`.gz` copies with `Content-Encoding` when possible.
- Under a subpath (`https://example.com/myapp/`) add `<base href="/myapp/" />` to `<head>`.
- Release builds are **trimmed**: string-path bindings and `[QueryProperty]` rely on reflection. Use compiled bindings
  (`x:DataType`, `SetBinding(..., static (Item i) => i.Name)`) and `IQueryAttributable`, or keep the app assembly whole
  with `<TrimmerRootAssembly Include="MyApp" />`.

## Resources

Default globs (web-only projects) are served by **name** from the site root, not by their path under `Resources/`:

| Folder | Item | Served at |
|---|---|---|
| `Resources/Images/` | `MauiImage` | `/{name}.{ext}`; SVGs stay SVG and `Source="x.png"` finds `x.svg` |
| `Resources/Fonts/` | `MauiFont` | `/{file}`; register with `ConfigureFonts` |
| `Resources/Raw/` | `MauiAsset` | `/{LogicalName}`; read with `FileSystem.OpenAppPackageFileAsync("file.txt")` |
| `Resources/AppIcon/appicon.svg` | `MauiIcon` | `/favicon.svg` (link it from `index.html`) |
| `Resources/Splash/splash.svg` | `MauiSplashScreen` | `/maui-splash.svg`, shown while .NET loads |

`<EnableDefaultMauiResourceItems>false</EnableDefaultMauiResourceItems>` to list them yourself. A MAUI single project
(`UseMaui`) lists its own items, as MAUI's template does.

**Splash screen**: `<MauiSplashScreen Include="Resources\Splash\splash.svg" Color="#512BD4" DarkColor="#1B1033" BaseSize="128,128" />`.
Give `<body>` the same background color. Control it from code (`Microsoft.Maui.Platform.Web`):

```csharp
WebSplashScreen.KeepVisibleUntil(catalog.LoadAsync());   // also wait for this task
WebSplashScreen.AutoHide = false;  // ...then WebSplashScreen.Hide() yourself
```

Turn it off with `<MauiWebSplashScreen>false</MauiWebSplashScreen>`.

## Theming the built-in chrome

Your styles style your views. The chrome the backend draws itself (navigation bar, tab bar, flyout, dialogs, native
inputs) uses CSS custom properties (`--maui-*`, listed in `src/Platform.Maui.Web/wwwroot/maui-web.css`):

```html
<style>
    html:root { --maui-accent: #0E7C66; --maui-font: "Inter", system-ui, sans-serif; }
</style>
```

Modal pages can be dialogs: `WebPage.SetModalPresentationStyle(page, WebModalPresentationStyle.Dialog)` (default
`FullWindow`).

## Add-ons

```csharp
builder
    .UseMauiAppWeb(_ => new App())
    .UseSkiaSharpWeb()   // Platform.Maui.Web.SkiaSharp, INSTEAD of UseSkiaSharp(); needs wasm-tools
    .UseMauiMapsWeb();   // Platform.Maui.Web.Maps, INSTEAD of UseMauiMaps(); no API key (OpenStreetMap / Esri)
```

`UseMauiMapsWeb(o => o.StreetTiles = new WebMapTileLayer("https://tiles.example.com/{z}/{x}/{y}.png", "&copy; ...") { MaxZoom = 20 })`
points a busy app at its own tile server. Shiny controls in the browser: `shiny-maui-platform-controls`.

## Lifecycle

```csharp
builder.ConfigureLifecycleEvents(events => events.AddWeb(web => web
    .OnMauiApplicationCreated(app => { })
    .OnWindowCreated(window => { /* WebWindow */ })
    .OnVisibilityChanged(visible => { })));   // tab shown / hidden
```

`Window.Activated/Resumed` fire when the tab is shown, `Deactivated/Stopped` when it is hidden.

## Code Generation Rules

1. Web-only head: `Microsoft.NET.Sdk.WebAssembly`, `net11.0-browser`, `AllowUnsafeBlocks`, `UseMauiAppWeb(_ => new App())`.
2. Single project: `Platform.Maui.Web.Sdk`, `<TargetFrameworks>` **plural** (singular stops with `MAUIWEB001`), the
   browser entry point in `Platforms/Browser/`, and `#if BROWSER` around `UseMauiAppWeb(_ => new App()).UseWebEssentials()`.
   Details: `reference/single-project-and-libraries.md`.
3. Use `#if BROWSER` (from the TFM) or `#if WEB` (from the package); `#if ANDROID`/`IOS` are undefined on the web.
4. Read Essentials facades (`Preferences.Default`, ...) only after `Build()`; while configuring services take them
   from DI.
5. Do size-dependent work in `SizeChanged`, not `Loaded`: `Loaded` fires before the first layout pass on `net11.0`.
6. Never use `SecureStorage` on the web: it throws `PlatformNotSupportedException`.
7. `Permissions.*` and `FilePickerFileType` throw on `net11.0`; pick files with an accept string:
   `FilePicker.Default.PickAsync("image/*")` (`WebFilePickerExtensions`, namespace `Microsoft.Maui.Essentials.Web.Storage`).
8. Pickers, clipboard reads, sharing, motion sensors and `WebAuthenticator` popups need a user gesture (call from a
   click handler). WebAuthenticator's callback is `WebAuthenticatorWeb.CallbackUrl` (see the reference).
9. Never add a `<script>` for the backend's own JS: `maui-web.js`/`.css` load as static web assets.

## Known limitations

- Not yet: BlazorWebView.
- Pinch, drag and drop (files from the desktop arrive in `e.Data.Properties["Files"]` as `WebDroppedFile`s, read with
  `OpenReadAsync()`), pull-to-refresh and SwipeView's `SwipeTransitionMode` (from the `ios:`/`android:`
  platform-specific) work; see the web guide's Gestures section.
- ListView and TableView (obsolete) render placeholders: use CollectionView.
- CollectionView/CarouselView virtualize, so find-in-page doesn't see off-screen rows.
- WebView script evaluation and history only for same-origin content.
- Single-threaded WebAssembly runtime only.
- GraphicsView images draw, but `PlatformImage` Width/Height are wrong on `net11.0`.
- Windows opened with `Application.OpenWindow` float inside the page.
- Browser-reserved shortcuts (new tab, close tab...) never reach the app.

## Reference Files

- `reference/single-project-and-libraries.md` - single project with `Platform.Maui.Web.Sdk`, a web head beside an
  existing app, libraries shipping web assets, WebAuthenticator
- `reference/essentials.md` - which Essentials work in the browser

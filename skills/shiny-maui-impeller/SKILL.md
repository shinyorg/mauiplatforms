---
name: shiny-maui-impeller
description: Set up a .NET MAUI app on the Impeller-drawn backend (Platform.Maui.Impeller) - Flutter's Impeller renderer through its C API, no SkiaSharp in the app - on macOS and iOS (Metal), Android (OpenGL ES 3), the web (WebGL2), Linux (GTK 4, EGL) and Windows (Win32 on ANGLE) - shared project plus one head per host, UseMauiAppImpeller..., Essentials, resources, ImpellerTheme colors, Maps, WebView/HybridWebView over the canvas, pinned natives, and known differences from the Skia backend
auto_invoke: true
triggers:
  - impeller backend
  - maui impeller
  - flutter impeller maui
  - Platform.Maui.Impeller
  - Platform.Maui.Impeller.Essentials
  - Platform.Maui.Drawn.Essentials
  - Platform.Maui.Drawn.Linux.Essentials
  - Platform.Maui.Impeller.MacOS
  - Platform.Maui.Impeller.iOS
  - Platform.Maui.Impeller.Android
  - Platform.Maui.Impeller.Web
  - Platform.Maui.Impeller.Linux
  - Platform.Maui.Impeller.Windows
  - Platform.Maui.Impeller.Maps
  - Platform.Maui.Impeller.Native
  - Platform.Maui.Impeller.Interop
  - UseMauiAppImpellerMacOS
  - UseMauiAppImpellerIos
  - UseMauiAppImpellerAndroid
  - UseMauiAppImpellerWeb
  - UseMauiAppImpellerLinux
  - UseMauiAppImpellerWindows
  - UseImpellerMacOSEssentials
  - UseImpellerLinuxEssentials
  - UseImpellerWindowsEssentials
  - UseDrawnEssentials
  - UseMauiMapsImpeller
  - MacImpellerApplication
  - IosImpellerApplication
  - ImpellerActivity
  - WebImpellerApplication
  - LinuxImpellerApplication
  - WindowsImpellerApplication
  - ImpellerTheme
  - ImpellerPortablePackage
  - ImpellerMapTileLayer
  - OperatingSystem.IsImpeller
  - "#if IMPELLER"
---

# Shiny MAUI Impeller backend (Platform.Maui.Impeller)

You are an expert in `Platform.Maui.Impeller`, a .NET MAUI backend whose windows are drawn by Flutter's Impeller
renderer through its C interop API. It shares the Skia backend's design (scene tree, layout, input, focus,
accessibility, HarfBuzz text, handlers) but has its own drawing layer and **ships no SkiaSharp**.

## When to Use This Skill

- Create or extend a MAUI app drawn by Impeller on macOS, iOS, Android, the web, Linux or Windows
- The user wants a drawn UI without SkiaSharp, or Impeller's lower iOS memory
- Restyle the drawn controls (`ImpellerTheme`), add Maps, or use WebView/HybridWebView on this backend
- For the identical setup on Skia see `shiny-maui-skia`; for backend-neutral custom controls see `shiny-maui-drawn`

## Library Overview

**GitHub**: https://github.com/shinyorg/mauiplatforms (docs/impeller/readme.md) · **Docs**: https://shinylib.net/mauiplatforms/impeller/
**Live**: https://shinyorg.github.io/mauiplatforms/impeller/

`Platform.Maui.Impeller` is one multitargeted package: NuGet picks the host from the head's target framework. Only
Linux (which has no target framework of its own) has a separate host package.

| Host | Package | Draws with | Essentials |
|---|---|---|---|
| macOS (AppKit) | `Platform.Maui.Impeller` (net11.0-macos) | Metal (`MTKView`) | `Platform.Maui.Drawn.Essentials` |
| iOS (UIKit) | `Platform.Maui.Impeller` (net11.0-ios) | Metal | MAUI's own |
| Android | `Platform.Maui.Impeller` (net11.0-android) | OpenGL ES 3 (EGL) | MAUI's own |
| Web (WebAssembly) | `Platform.Maui.Impeller` (net11.0-browser) | WebGL2 (Impeller linked into `dotnet.native.wasm`) | `Platform.Maui.Web.Essentials` |
| Linux (GTK 4) | `Platform.Maui.Impeller.Linux` | OpenGL ES on EGL, Wayland and X11 | `Platform.Maui.Drawn.Linux.Essentials` |
| Windows (Win32) | `Platform.Maui.Impeller` (net11.0-windows) | OpenGL ES on ANGLE (Direct3D 11, WARP without a GPU) | `Platform.Maui.Drawn.Essentials` |

Add-on: `Platform.Maui.Impeller.Maps`. `Platform.Maui.Impeller` depends on the binding (`Platform.Maui.Impeller.Interop`)
and, per target framework, the matching native package (`Platform.Maui.Impeller.Native.*`); `Platform.Maui.Impeller.Linux`
brings the core and the Linux natives. Apps reference only those (+ Essentials). `Platform.Maui.Drawn.Essentials` and
`Platform.Maui.Drawn.Linux.Essentials` are shared by every drawn backend (drawn family, `drawn-v` tags) and registered
with `UseDrawnEssentials()` (`using Microsoft.Maui.Essentials.Drawn;`).

**Migrating:** before the next release each platform had its own host package (`Platform.Maui.Impeller.MacOS`, `.iOS`,
`.Android`, `.Windows`, `.Web`), and they're no longer published. Replace them with `Platform.Maui.Impeller`. The
host namespaces and `UseMauiAppImpeller...` calls don't change. Web static assets moved from
`_content/Platform.Maui.Impeller.Web/` to `_content/Platform.Maui.Impeller/`. The Essentials are now shared by every
drawn backend: replace `Platform.Maui.Impeller.Essentials` (earlier `.MacOS.Essentials` / `.Windows.Essentials`) with
`Platform.Maui.Drawn.Essentials` and `Platform.Maui.Impeller.Linux.Essentials` with
`Platform.Maui.Drawn.Linux.Essentials`, `using Microsoft.Maui.Essentials.Impeller.MacOS;` (or `.Windows`, `.Linux`)
with `using Microsoft.Maui.Essentials.Drawn;`, and `UseImpellerMacOSEssentials()` / `UseImpellerWindowsEssentials()` /
`UseImpellerLinuxEssentials()` with `UseDrawnEssentials()`.

Version: own release family, `impeller-vX.Y.Z` tags (`impeller-v0.3.15-beta` at the time of writing). Beta. Symbols:
`IMPELLER`, `DRAWN`; runtime check `OperatingSystem.IsImpeller()`.

Requirements: .NET 11 SDK; workloads `macos`, `ios`, `android`, `wasm-tools` (the web host turns on `WasmBuildNative`
itself to link Impeller and HarfBuzz) for the heads you build. Linux: GTK 4 and EGL/OpenGL ES drivers (Mesa works).
**No MAUI workload; don't set `UseMaui` in heads.**

## Setup

The layout is the same as the Skia backend's: a `net11.0` shared project with `App`, pages and a
`ConfigureApp(this MauiAppBuilder)` extension, and one head per host. macOS head:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0-macos</TargetFramework>
    <OutputType>Exe</OutputType>
    <SupportedOSPlatformVersion>14.0</SupportedOSPlatformVersion>
    <ApplicationTitle>My App</ApplicationTitle>
    <ApplicationId>com.example.myapp</ApplicationId>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Platform.Maui.Impeller" Version="*-*" />
    <PackageReference Include="Platform.Maui.Drawn.Essentials" Version="*-*" />
    <ProjectReference Include="..\MyApp.Shared\MyApp.Shared.csproj" />
    <MauiImage Include="Resources\Images\*" />
    <MauiFont Include="Resources\Fonts\*" />
  </ItemGroup>
</Project>
```

```csharp
using Microsoft.Maui.Essentials.Drawn;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.MacOS;

namespace MyApp;

public class MyMacApp : MacImpellerApplication
{
    protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiAppImpellerMacOS(_ => new App())
        .UseDrawnEssentials()
        .ConfigureApp()
        .Build();

    public static void Main(string[] args) => MacImpellerApplication.Run<MyMacApp>(args);
}
```

Other heads: `reference/hosts.md`.

### Add-ons

```csharp
using Microsoft.Maui.Platform.Impeller.Maps;

builder
    .UseMauiAppImpellerAndroid(_ => new App())
    .UseMauiMapsImpeller(o => o.StreetTiles = ImpellerMapTileLayer.OpenStreetMap);  // INSTEAD of UseMauiMaps()
```

Maps: OpenStreetMap streets, Esri imagery/labels, pins, clustering, info windows, shapes, pan/pinch/wheel zoom, its own
accessibility. Not yet: `IsShowingUser`, traffic.

## Colors

`ImpellerTheme` (namespace `Microsoft.Maui.Platform.Impeller`) has the same tokens as `SkiaTheme`, with `RenderColor`
values. Replace them before `MauiApp.CreateBuilder()`:

```csharp
using Microsoft.Maui.Platform.Impeller;

ImpellerTheme.Light = ImpellerTheme.Light with
{
    Primary = RenderColor.Parse("#512BD4"),
    PrimaryContainer = RenderColor.Parse("#DFD8F7"),
};
ImpellerTheme.Dark = ImpellerTheme.Dark with { Primary = RenderColor.Parse("#AC99EA") };
```

## Code Generation Rules

1. Reference `Platform.Maui.Impeller` per head (`Platform.Maui.Impeller.Linux` on Linux, never the old per-host IDs);
   never the `.Native.*` or `.Interop` packages directly.
2. `UseMauiAppImpeller...(_ => new App())` first, then Essentials (`UseDrawnEssentials()`), then the shared configuration. Factory
   registrations only (no reflection in the backend; trim and AOT friendly).
3. No SkiaSharp: don't call `UseSkiaSharp()`; `SKCanvasView`, Shiny Office and FloorPlan (SkiaSharp-drawn) don't run.
   Draw custom things with `GraphicsView` or a `DrawnView` (`shiny-maui-drawn`).
4. Control libraries whose iOS/Android/macOS builds use native handlers: list them as `ImpellerPortablePackage` items
   (same mechanism as `SkiaPortablePackage`; `ImpellerUsePortablePackageAssets=false` turns the swap off).
5. Resources as on Skia: `MauiImage`/`MauiFont`/`MauiAsset` on macOS, web, Linux, Windows; `BundleResource` on iOS;
   `AndroidAsset` on Android.
6. `#if IMPELLER` in Impeller-only projects; `OperatingSystem.IsImpeller()` in shared libraries.

## WebView and HybridWebView

Web content can't be drawn by Impeller, so `WebView` and `HybridWebView` (not BlazorWebView) are real platform views
floated over the canvas: `WKWebView` on macOS/iOS, Android `WebView`, an `<iframe>` on the web. **Linux and Windows show
a placeholder.** In the browser, cross-origin pages keep history to themselves (`GoBack`/`GoForward` do nothing) and
sites refusing framing don't show. HybridWebView pages load from the app package (`HybridRoot`/`DefaultFile`).

## Status and differences

- Gallery tour passes on macOS, Android, the iOS simulator, Chrome (WebGL2), Linux (Wayland and X11) and Windows 11
  ARM64; Linux/Windows input and desktop behaviour aren't fully verified yet.
- Lines holding emoji are slightly shorter than on Skia (CoreText metrics, like native apps).
- PingFang (CJK on Apple) draws as images through CoreText.
- Impeller's C API has no ABI stability: the natives are pinned to one build per release and checked at startup
  (`ImpellerGraphics.EnsureCompatibleLibrary()`). Never mix Impeller package versions.

## Reference Files

- `reference/hosts.md` - iOS, Android, web, Linux and Windows heads

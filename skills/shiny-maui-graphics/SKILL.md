---
name: shiny-maui-graphics
description: Set up a .NET MAUI app on the Maui.Graphics-drawn backend (Platform.Maui.Graphics) - the whole UI drawn through Microsoft.Maui.Graphics ICanvas on each OS's own 2D API (Canvas 2D on the web, CoreGraphics on macOS/iOS, Android Canvas, Cairo on Linux, GDI+ on Windows) with HarfBuzz as the only native dependency - shared project plus heads, UseMauiAppMg..., Essentials, resources, MgTheme colors, Maps, AOT on the web, and what ICanvas approximates
auto_invoke: true
triggers:
  - maui graphics backend
  - maui.graphics backend
  - mg backend
  - canvas2d maui
  - cairo maui
  - gdi+ maui
  - Platform.Maui.Graphics
  - Platform.Maui.Graphics.Essentials
  - Platform.Maui.Drawn.Essentials
  - Platform.Maui.Drawn.Linux.Essentials
  - Platform.Maui.Graphics.MacOS
  - Platform.Maui.Graphics.iOS
  - Platform.Maui.Graphics.Android
  - Platform.Maui.Graphics.Web
  - Platform.Maui.Graphics.Linux
  - Platform.Maui.Graphics.Windows
  - Platform.Maui.Graphics.Maps
  - UseMauiAppMgMacOS
  - UseMauiAppMgIos
  - UseMauiAppMgAndroid
  - UseMauiAppMgWeb
  - UseMauiAppMgLinux
  - UseMauiAppMgWindows
  - UseMgMacOSEssentials
  - UseMgLinuxEssentials
  - UseMgWindowsEssentials
  - UseDrawnEssentials
  - UseMauiMapsMg
  - MacMgApplication
  - IosMgApplication
  - MgActivity
  - WebMgApplication
  - LinuxMgApplication
  - WindowsMgApplication
  - MgTheme
  - MgPortablePackage
  - OperatingSystem.IsMg
  - "#if MAUIGRAPHICS"
  - Microsoft.Maui.Platform.MauiGraphics
---

# Shiny MAUI Graphics backend (Platform.Maui.Graphics)

You are an expert in `Platform.Maui.Graphics`, a .NET MAUI backend that draws every control through
Microsoft.Maui.Graphics' `ICanvas`, on each platform's own 2D API. No GPU library: HarfBuzz (text shaping) is the only
native dependency. Same design as the Skia and Impeller backends; type names use the `Mg` prefix and namespaces are
`Microsoft.Maui.Platform.MauiGraphics.*`.

## When to Use This Skill

- Create or extend a MAUI app drawn by Maui.Graphics on macOS, iOS, Android, the web, Linux or Windows
- The user wants a drawn UI with the smallest native footprint and cheapest frames, and accepts `ICanvas`
  approximations (no blur)
- For Skia or Impeller see `shiny-maui-skia` / `shiny-maui-impeller`; for backend-neutral controls `shiny-maui-drawn`

## Library Overview

**GitHub**: https://github.com/shinyorg/mauiplatforms (docs/mauigraphics/readme.md) · **Docs**: https://shinylib.net/mauiplatforms/graphics/
**Live**: https://shinyorg.github.io/mauiplatforms/graphics/

`Platform.Maui.Graphics` is one multitargeted package: NuGet picks the host from the head's target framework. Only
Linux (which has no target framework of its own) has a separate host package.

| Host | Package | Draws with | Essentials |
|---|---|---|---|
| Web (WebAssembly) | `Platform.Maui.Graphics` (net11.0-browser) | HTML Canvas 2D (frame commands replayed by JS onto one `<canvas>`) | `Platform.Maui.Web.Essentials` |
| macOS (AppKit) | `Platform.Maui.Graphics` (net11.0-macos) | CoreGraphics in an `NSView` | `Platform.Maui.Drawn.Essentials` |
| iOS (UIKit) | `Platform.Maui.Graphics` (net11.0-ios) | CoreGraphics in a `UIView` | MAUI's own |
| Android | `Platform.Maui.Graphics` (net11.0-android) | Android `Canvas` over `Surface.lockHardwareCanvas` | MAUI's own |
| Linux (GTK 4) | `Platform.Maui.Graphics.Linux` | Cairo in a `DrawingArea` | `Platform.Maui.Drawn.Linux.Essentials` |
| Windows (Win32) | `Platform.Maui.Graphics` (net11.0-windows) | GDI+ in a plain HWND | `Platform.Maui.Drawn.Essentials` |

**Migrating:** before the next release each platform had its own host package (`Platform.Maui.Graphics.MacOS`, `.iOS`,
`.Android`, `.Windows`, `.Web`), and they're no longer published. Replace them with `Platform.Maui.Graphics`. The
host namespaces and `UseMauiAppMg...` calls don't change. Web static assets moved from
`_content/Platform.Maui.Graphics.Web/` to `_content/Platform.Maui.Graphics/`. The Essentials are now shared by every
drawn backend (drawn family, `drawn-v` tags): replace `Platform.Maui.Graphics.Essentials` (earlier
`.MacOS.Essentials` / `.Windows.Essentials`) with `Platform.Maui.Drawn.Essentials` and
`Platform.Maui.Graphics.Linux.Essentials` with `Platform.Maui.Drawn.Linux.Essentials`,
`using Microsoft.Maui.Essentials.MauiGraphics.MacOS;` (or `.Windows`, `.Linux`) with
`using Microsoft.Maui.Essentials.Drawn;`, and `UseMgMacOSEssentials()` / `UseMgWindowsEssentials()` /
`UseMgLinuxEssentials()` with `UseDrawnEssentials()`.

Add-on: `Platform.Maui.Graphics.Maps`. Version: own family, `mg-vX.Y.Z` tags (`mg-v0.2.12-beta` at the time of
writing). Beta. Symbols `MAUIGRAPHICS`, `DRAWN`; runtime check `OperatingSystem.IsMg()`.

Requirements: .NET 11 SDK; workloads `macos`, `ios`, `android`, `wasm-tools` (web: HarfBuzz links into
`dotnet.native.wasm`, so set `WasmBuildNative`); GTK 4 on Linux. **No MAUI workload; don't set `UseMaui`.**

## Setup

Shared `net11.0` project with `App`, pages and `ConfigureApp(this MauiAppBuilder)`, then one head per host. Web head:

```xml
<Project Sdk="Microsoft.NET.Sdk.WebAssembly">
  <PropertyGroup>
    <TargetFramework>net11.0-browser</TargetFramework>
    <OutputType>Exe</OutputType>
    <ApplicationTitle>My App</ApplicationTitle>
    <ApplicationId>com.example.myapp</ApplicationId>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <!-- HarfBuzz's native code links into dotnet.native.wasm (wasm-tools workload). -->
    <WasmBuildNative>true</WasmBuildNative>
    <OverrideHtmlAssetPlaceholders>true</OverrideHtmlAssetPlaceholders>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Platform.Maui.Graphics" Version="*-*" />
    <PackageReference Include="Platform.Maui.Web.Essentials" Version="*-*" />
    <ProjectReference Include="..\MyApp.Shared\MyApp.Shared.csproj" />
    <MauiImage Include="Resources\Images\*" />
    <MauiFont Include="Resources\Fonts\*" />
  </ItemGroup>
</Project>
```

```csharp
using Microsoft.Maui.Essentials.Web;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.MauiGraphics.Web;

namespace MyApp;

public class MyWebApp : WebMgApplication
{
    protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiAppMgWeb(_ => new App())
        .UseWebEssentials()
        .ConfigureApp()
        .Build();
}

public static class Program
{
    public static Task Main() => new MyWebApp().RunAsync();
}
```

`wwwroot/index.html` is the import-map page (`<script type="importmap"></script>` plus an inline module running
`dotnet.create()` then `runMain()`). Publish with `dotnet publish -c Release`. `RunAOTCompilation=true` works
(HarfBuzzSharp.dll stays interpreted); an AOT `dotnet.native.wasm` is large, so serve the precompressed `.br` files.

Other heads (macOS, iOS, Android, Linux, Windows): `reference/hosts.md`.

### Add-ons and colors

```csharp
using Microsoft.Maui.Platform.MauiGraphics;
using Microsoft.Maui.Platform.MauiGraphics.Maps;

MgTheme.Light = MgTheme.Light with { Primary = RenderColor.Parse("#512BD4") };   // before CreateBuilder()

builder
    .UseMauiAppMgMacOS(_ => new App())
    .UseMauiMapsMg();   // INSTEAD of UseMauiMaps()
```

`MgTheme` has the same tokens as `SkiaTheme` (`Primary`, `OnPrimary`, `PrimaryContainer`, `Surface`, ...).

## What `ICanvas` can't draw

- **CPU fallbacks:** color filters, dashes, difference clips, shadow-only and elevation shadows.
- **Approximated:** blur and backdrop filters draw nothing extra (so FrostedGlassView isn't frosted); sweep gradients
  become a solid color; conical gradients become radial; gradient strokes use one color. Cairo and GDI+ shadows are
  unblurred, half-transparent copies; GDI+ has no layers, so group opacity and shadows apply per draw.
- **Text:** HarfBuzz shapes everywhere; web, Linux and Windows fill glyph outlines (not hinted yet).
- **Repaint:** web and Windows repaint only what changed; Apple and Android redraw whole frames.
- **No SkiaSharp:** Shiny Office, FloorPlan and `SKCanvasView` don't run.
- **Windows host builds but has never been run on Windows.** The gallery tour passes on the web, macOS, iOS
  simulator, Android emulator and Linux.

## Code Generation Rules

1. Reference `Platform.Maui.Graphics` per head (`Platform.Maui.Graphics.Linux` on Linux, never the old per-host IDs); `UseMauiAppMg...(_ => new App())` first, then Essentials (`UseDrawnEssentials()`), then shared config.
2. Namespaces are `Microsoft.Maui.Platform.MauiGraphics.*` (not `.Graphics`); the Essentials are
   `Microsoft.Maui.Essentials.Drawn`, shared by every drawn backend; the runtime check is `OperatingSystem.IsMg()`; the symbol is `MAUIGRAPHICS`.
3. Factory registrations only; the backend uses no reflection.
4. Libraries with native handler builds on iOS/Android/macOS: `MgPortablePackage` items
   (`MgUsePortablePackageAssets=false` turns the swap off).
5. Don't promise blur, glass or exact gradient fidelity on this backend; check `OperatingSystem.IsMg()` and fall back to
   solid colors where it matters.

## Reference Files

- `reference/hosts.md` - macOS, iOS, Android, Linux and Windows heads

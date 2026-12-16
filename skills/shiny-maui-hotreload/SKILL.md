---
name: shiny-maui-hotreload
description: .NET Hot Reload (dotnet watch, IDE hot reload) for apps on the MAUI Platforms backends - Skia, Impeller, Maui.Graphics and the DOM web backend - on every host; what updates by itself (XAML through MAUI's incremental XAML hot reload, code that runs again, Draw methods), how C#-built pages re-create themselves through the backend's Applied event or RestartOnUpdate, the Debug-only build settings the macOS and iOS hosts apply, and troubleshooting. Coming in the next release of each backend
auto_invoke: true
triggers:
  - hot reload maui skia
  - hot reload maui web
  - hot reload impeller
  - hot reload drawn backend
  - dotnet watch maui
  - dotnet watch skia
  - dotnet watch browser maui
  - xaml hot reload drawn
  - SkiaHotReload
  - ImpellerHotReload
  - MgHotReload
  - WebHotReload
  - RestartOnUpdate
  - MAUI_HOTRELOAD_RESTART
  - MetadataUpdateHandler maui
  - trimmable-static registrar hot reload
  - partial-static registrar
  - MauiHotReload
---

# Hot reload on MAUI Platforms backends

You are an expert in .NET Hot Reload for apps on shinyorg/mauiplatforms backends.

> **Status: coming in the next release.** Hot reload support is built into `Platform.Maui.Skia`, `.Impeller`,
> `.Graphics` and `.Web` in the next release of each family (after `skia-v0.3.1-beta`, `impeller-v0.3.1-beta`,
> `mg-v0.2.0-beta`, `v0.9.0-beta`). The packages on nuget.org at the time of writing don't have it. With them, plain
> .NET Hot Reload still patches code, but nothing redraws or re-measures, and the macOS hosts' default registrar
> refuses hot reload. Check the installed package version before promising this behavior. Apple TV
> (`Platform.Maui.TvOS`) isn't covered.

## When to Use This Skill

- The user runs `dotnet watch` (or IDE hot reload) on a web, Skia, Impeller or Maui.Graphics head
- An edit "applies" but the screen doesn't change
- macOS reports "Can't use Hot Reload or 'dotnet watch' with the 'trimmable-static' registrar"

## Running it

There is nothing to set up: each backend carries a `MetadataUpdateHandler`, on in Debug, gone from Release.

```bash
dotnet watch --project MyApp.Web                     # browser (prints the URL to open)
dotnet watch --project MyApp.MacOS                   # macOS
dotnet watch --project MyApp.Android                 # Android emulator or device
dotnet watch --project MyApp.iOS                     # iOS simulator
dotnet watch --project MyApp.iOS --device <udid>     # iOS device
dotnet watch --project MyApp.Linux                   # Linux
dotnet watch --project MyApp.Windows                 # Windows
```

## What happens on an edit

The backend's handler (`SkiaHotReload` in `Microsoft.Maui.Platform.Skia`, `ImpellerHotReload` in
`Microsoft.Maui.Platform.Impeller`, `MgHotReload` in `Microsoft.Maui.Platform.MauiGraphics`, `WebHotReload` in
`Microsoft.Maui.Platform.Web`) runs on the UI thread after MAUI's XAML hot reload and:

1. re-measures every view of every window;
2. drops every recorded drawing and redraws each window (drawn backends), so a changed `Draw`/`OnDraw`, drawable or
   drawn control shows at once;
3. logs `[<backend> hot reload] applied N updated type(s)` and raises `Applied`.

Updates by themselves: **XAML** (MAUI 11 incremental XAML hot reload, Debug default) and **code that runs again**
(event handlers, commands, converters, `Draw` methods, layout code).

Doesn't update by itself: constructors and code that already ran, so **pages built in C#** keep their old content.

## Re-creating C#-built pages

```csharp
#if DEBUG
using BackendHotReload = Microsoft.Maui.Platform.Skia.SkiaHotReload;   // or ImpellerHotReload, MgHotReload, WebHotReload
#endif

public partial class MainShell : FlyoutPage
{
    public MainShell()
    {
        // ...
#if DEBUG
        BackendHotReload.Applied += OnHotReloadApplied;
#endif
    }

#if DEBUG
    // CreateCurrentPage: the app's own factory for the page that is showing
    void OnHotReloadApplied(Type[]? updatedTypes) => Detail = new NavigationPage(CreateCurrentPage());
#endif
}
```

Or rebuild every window's page from the app's `CreateWindow` after each update (navigation state is lost):

```csharp
#if DEBUG
Microsoft.Maui.Platform.Skia.SkiaHotReload.RestartOnUpdate = true;   // or env MAUI_HOTRELOAD_RESTART=1
#endif
```

## Code Generation Rules

1. Keep every reference to the hot reload classes inside `#if DEBUG`; a Release reference stops the trimmer from
   removing them.
2. Don't add hot reload packages or `MetadataUpdateHandler` attributes to the app: the backend already has one.
3. Don't set `<Registrar>` in a macOS head (or set `partial-static` for Debug only): the host package switches Debug
   builds to `partial-static`, because .NET 11's default `trimmable-static` refuses hot reload.
4. iOS devices: under `dotnet watch` (or `-p:MauiHotReload=true` from an IDE) the host uses `partial-static` and
   `MtouchLink=None`; the simulator, Android, Windows, Linux and the browser need nothing.
5. The `Applied` signature is `Action<Type[]?>`; handlers run on the UI thread.

## Troubleshooting

- **Log line appears but nothing changed:** the edit was in code that doesn't run again (a constructor). Re-create the
  page from `Applied`, or set `RestartOnUpdate`.
- **Rude edit** (adding a struct field, changing a generic type): .NET Hot Reload can't apply it; `dotnet watch`
  offers to restart.
- **macOS trimmable-static error:** remove the project's `Registrar` setting.
- **Web head serves linked files empty under `dotnet run`/`dotnet watch`:** the repository's own samples fix this
  for `wwwroot` items linked from other folders in their build files; in an app, keep static files physically under
  `wwwroot` or use `MauiImage`/`MauiFont`/`MauiAsset` items.

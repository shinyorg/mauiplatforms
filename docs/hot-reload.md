# Hot reload

.NET Hot Reload works on every backend in this repository. Edit C# or XAML while the app runs under `dotnet watch` (or
an IDE's hot reload in a Debug session), and the change applies without restarting the app. There is nothing to set up:
the support is part of each backend, it's on in Debug, and it's gone from Release.

## Running it

Run `dotnet watch` on the app's project, with `-f` picking the host (the gallery samples are one project with a target
framework per host):

```bash
dotnet watch --project samples/SampleSkia/SampleSkia -f net11.0-browser   # browser
dotnet watch --project samples/SampleSkia/SampleSkia -f net11.0-macos     # macOS (AppKit)
dotnet watch --project samples/SampleSkia/SampleSkia -f net11.0-android   # Android emulator or device
dotnet watch --project samples/SampleSkia/SampleSkia -f net11.0-ios       # iOS simulator
dotnet watch --project samples/SampleSkia/SampleSkia -f net11.0-ios --device <udid>   # iOS device
dotnet watch --project samples/SampleSkia/SampleSkia -f net11.0-windows   # Windows
dotnet watch --project samples/SampleSkia/SampleSkia -f net11.0           # Linux (add -p:DrawnTargetFrameworks=net11.0 without wasm-tools)
```

The same goes for the Impeller and Maui.Graphics samples (`samples/SampleImpeller/SampleImpeller`,
`samples/SampleGraphics/SampleGraphics`), and for the DOM backend (`samples/SampleWeb`). .NET 11 runs
every head on CoreCLR (the browser on the WebAssembly runtime), and all of them accept hot reload updates.

## What happens on an edit

The runtime applies the change to the running code, then calls the backend's handler: `SkiaHotReload`,
`ImpellerHotReload`, `MgHotReload` (Maui.Graphics) or `WebHotReload` (DOM). On the UI thread, after MAUI's own XAML hot
reload has updated its pages, the handler:

1. re-measures every view of every window, since code that sizes or arranges them may have changed;
2. drops every recorded drawing and redraws each window (on the drawn backends), so a changed `Draw` method, drawable or
   drawn control shows at once;
3. raises `Applied`.

What updates by itself:

- **XAML**: MAUI 11's XAML incremental hot reload updates the live pages, on Debug builds by default.
- **Code that runs again**: event handlers, commands, converters, bindings' code, `Draw` methods, layout code.

What doesn't, by design of .NET Hot Reload: constructors and other code that already ran. A page built in C# shows its
change when it's built again. Either re-create what's showing from `Applied`, or turn on `RestartOnUpdate`:

```csharp
#if DEBUG
SkiaHotReload.Applied += updatedTypes => /* re-create the page showing */;
// or: rebuild every window's page from the app's CreateWindow after each update (navigation state is lost)
SkiaHotReload.RestartOnUpdate = true;   // also: environment variable MAUI_HOTRELOAD_RESTART=1
#endif
```

Keep that code in `#if DEBUG`: anything that refers to the handler in Release keeps it from being trimmed away.

The galleries do the first: `MainShell` re-creates the page that's open after each update.

## Debug only

- **Nothing runs in Release.** The runtime only calls the handler when it applies an update, which only happens in a
  Debug session under `dotnet watch` or an IDE.
- **Trimmed Release builds don't contain it.** With hot reload switched off (the Release default), the trimmer removes
  every `MetadataUpdateHandler` attribute, and the handler classes go with it. A trimmed Release build of the Skia web
  gallery has no trace of `SkiaHotReload`.
- **Build settings for hot reload apply to Debug builds only:**
  - macOS (AppKit): Debug builds use the `partial-static` registrar. .NET 11's default, `trimmable-static`, refuses hot
    reload, and `partial-static` was the default before it. Release builds keep the default.
  - iOS devices: under `dotnet watch` (or with `-p:MauiHotReload=true` for an IDE), builds use `partial-static` and no
    trimming (`MtouchLink=None`). Other device builds keep their defaults, since an untrimmed device build is larger and
    slower to deploy. The simulator needs nothing.
  - Android, Windows, Linux and the browser need nothing.

These settings come with the backend packages' macOS and iOS builds (`Platform.Maui.Skia`, `.Impeller` and `.Graphics`
for `net11.0-macos` and `net11.0-ios`), so an app gets them from its package references.

## The browser

`dotnet watch` on a web head serves the app (the console prints its URL), and the page connects to it for updates. Files
a web head links into `wwwroot` from another folder (the galleries share their fonts, images and pages this way) are
served from where they are, and the dev server only reads the app's own static asset manifests. Before this,
`dotnet run` and `dotnet watch` served those files empty or not at all.

## Troubleshooting

- **The console shows `[<backend> hot reload] applied N updated type(s)` but nothing changed**: the edit was in code
  that doesn't run again (a constructor). Re-create the page from `Applied`, or set `RestartOnUpdate`.
- **`dotnet watch` reports a rude edit** (adding a field to a struct, changing a generic type, and so on): .NET Hot
  Reload can't apply it, and `dotnet watch` offers to restart the app.
- **macOS: "Can't use Hot Reload or 'dotnet watch' with the 'trimmable-static' registrar"**: the project sets
  `Registrar` itself; remove that, or set it to `partial-static` for Debug.

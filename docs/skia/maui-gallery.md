# The .NET MAUI Gallery on the Skia backend

[jfversluis/maui-gallery](https://github.com/jfversluis/maui-gallery) (gallery.dotnetmaui.com) runs on Platform.Maui.Skia
with two new heads, a browser head (WebGPU, `net11.0-browser`) and a macOS AppKit head (Metal), next to its existing
iOS, Android, Mac Catalyst, Windows, browser (DOM, Platform.Maui.Web), macOS (AppKit controls) and Linux heads. The
gallery's shared pages are unchanged: what broke was fixed in this backend, and what needs a handler or a larger feature
is listed under [Open issues](#open-issues).

Status (2026-12-07): all 104 gallery pages open on both heads without an error; the notes per page are in the
[table](#page-by-page-status).

## How the heads are set up

Branch `skia` of the gallery (local worktree `~/Desktop/dev/maui-gallery-skia`, from `upstream/main` 133b0fc, not pushed):

| Path | What it is |
|---|---|
| `src/MauiGallery.Skia` | A library (`net11.0;net11.0-browser`) that links the app's XAML and C# from `src/MauiGallery` (as the Linux and macOS heads do) and holds what each platform implements for itself, in `Platforms/Skia`. Both Skia heads reference it. |
| `src/MauiGallery.Skia.Web` | The browser head: `Microsoft.NET.Sdk.WebAssembly`, `UseMauiAppSkiaWeb` + `UseWebEssentials`, `wwwroot/index.html`, and test hooks (`GalleryTour.cs`). |
| `src/MauiGallery.Skia.MacOS` | The AppKit head: `net11.0-macos`, `UseMauiAppSkiaMacOS` + `UseDrawnEssentials`, `Info.plist`, and the `SKIA_*` test hooks (`Program.cs`). |
| `Directory.Packages.props` | `MauiSkiaVersion` and the six `Platform.Maui.Skia*` package versions (label "Skia"). |

Why a shared library rather than linking the pages into each head (as `MauiGallery.MacOS` does): compiled into a
`net11.0-macos` project, the shared code takes its `#if MACOS` branches, which are written for the maui-labs AppKit
backend. A plain `net11.0` library has no platform symbol, like the backend's own core. Its `net11.0-browser` build exists
for one page (the File picker, see below).

`src/MauiGallery.Skia` replaces only what has a per-platform implementation in the gallery:

- `Platforms/Skia/NativePower/PlatformViewHost.cs`: `PlatformView` = `SkiaView`, the handler derives from `SkiaViewHandler`.
- `Platforms/Skia/NativePower/NativeCalendarHandler.Skia.cs`: the "native calendar" is the backend's new `SkiaCalendarView`.
- `Platforms/Skia/NativePower/NativeViewsPage.xaml.cs`: the page's code with a Skia branch; the platform-only view is a
  `SkiaView` subclass the page draws with SkiaSharp (color swatches).
- `Platforms/Skia/NativePower/NativeOsInfo.cs`: OS build from `DeviceInfo`.
- `Platforms/Skia/Media/MediaSamples.Skia.cs` and `BlazorWebViewPage.xaml(.cs)`: no BlazorWebView (no handler yet), as the
  DOM browser head does.
- `Platforms/Skia/BorderlessEntry.Skia.cs`: the Skia part of the gallery's `BorderlessEntry` (the search box): it sets
  `SkiaTextBoxView.ShowFrame = false` through the backend's `EntryHandler.Mapper`, as `BorderlessEntry.cs` does per platform.
- `MauiProgram.Skia.cs`: the app's `MauiProgram` minus the host (`ConfigureGallery`, `CreateApp`); `SkiaPlatformNotes.cs`
  (shared notes) plus `SkiaWebPlatformNotes.cs` / `SkiaMacPlatformNotes.cs` in the heads.
- The browser build of the library takes the DOM browser head's File picker page (`Platforms/Browser/PlatformApis`):
  .NET MAUI's platform-neutral `FilePickerFileType` throws from its type initializer, and on WebAssembly (Mono) that runs
  as soon as the page is built. On the Mac (CoreCLR) it runs only for the Images and PDF filters, so the real page stays.

Resources are declared as in a MAUI single project (`MauiImage`, `MauiFont`, `MauiAsset` with `LogicalName`, `MauiIcon`
on the web); the hosts' build targets now serve or bundle them (see Fixes). The IconFont.Maui.FluentIcons package adds its
fonts as `MauiFont` items, so they arrive the same way.

The Skia projects are not in `MauiGallery.slnx`: restoring the solution would fail for anyone without the local feed.

## Build, run and test with a local feed

The packages aren't on nuget.org. Pack this repo's Skia projects into a folder with a local version, and point the gallery
at it with `RestoreAdditionalProjectSources` (nothing is added to the gallery's NuGet.config):

```bash
V=0.9.0-gallery.4
FEED=~/skia-feed   # any folder
# In this repo: Release builds pack (GeneratePackageOnBuild) into artifacts/nuget, dependencies included.
for p in Platform.Maui.Essentials.Web Platform.Maui.Drawn.Essentials Platform.Maui.Skia.Maps; do
  dotnet build src/$p -c Release -p:ReleaseVersion=$V
done
mkdir -p $FEED && cp artifacts/nuget/Platform.Maui.Skia*.$V.nupkg artifacts/nuget/Platform.Maui.Drawn.Essentials.$V.nupkg artifacts/nuget/Platform.Maui.Web.Essentials.$V.nupkg $FEED/
# Rebuilding the same version? Forget the cached copy first: rm -rf ~/.nuget/packages/platform.maui.skia*/$V
```

`dotnet build -c Release` is used rather than `dotnet pack`, which dropped the static web assets before. Check that
`Platform.Maui.Skia.nupkg` and `Platform.Maui.Web.Essentials.nupkg` contain `staticwebassets/*.js`,
`build/Microsoft.AspNetCore.StaticWebAssets.targets` and `build(Transitive)/<id>.targets`.

Browser head (needs the `wasm-tools` workload; serve the published folder, `dotnet run`'s dev server served empty files):

```bash
cd ~/Desktop/dev/maui-gallery-skia
dotnet publish src/MauiGallery.Skia.Web -c Debug -p:PublishTrimmed=false -o /tmp/gallery-web \
  -p:MauiSkiaVersion=$V -p:RestoreAdditionalProjectSources=$FEED
# Any static server; 5363 was free here (5280, 5320, 5330, 5391 are taken on this machine).
node serve.mjs /tmp/gallery-web/wwwroot 5363     # or: cd /tmp/gallery-web/wwwroot && python3 -m http.server 5363
```

In the console, `await galleryTour.open("button")` opens a page (resolves with "" or the error) and `galleryTour.ids()`
lists every page; `[maui-skia] Drawing with WebGpu.` says which backend draws.

macOS head:

```bash
dotnet build src/MauiGallery.Skia.MacOS -p:MauiSkiaVersion=$V -p:RestoreAdditionalProjectSources=$FEED
APP="src/MauiGallery.Skia.MacOS/bin/Debug/net11.0-macos/osx-arm64/MAUI Gallery Skia.app/Contents/MacOS/MauiGallery.Skia.MacOS"
SKIA_TOUR=/tmp/tour "$APP"                      # every page to /tmp/tour/NNN-id.png (as Skia drew it), errors on stderr
SKIA_TOUR=/tmp/tour SKIA_TOUR_IDS=map,web-view "$APP"
SKIA_PAGE=web-view SKIA_WINDOW_SHOT=/tmp/w.png "$APP"   # the app's window only, WKWebViews included
```

How this was verified (scripts in the session scratchpad, `gallery/`: `pack.sh`, `web.sh`, `mac.sh`, `serve.mjs`,
`tour.mjs`, `interact.mjs`, `sheet.mjs`, `widths.mjs`):

- Web: headless Chromium (playwright-core with `chromium_headless_shell-1248`, `--enable-unsafe-webgpu`; it draws with
  WebGPU) opened all 104 pages through `galleryTour.open`, screenshotted each, and logged errors, console errors and
  failed requests: none in the final run. `interact.mjs` clicked through the ARIA mirror (`#maui-skia-semantics`) with real
  pointer events: alert, action sheet, prompt (typing), Picker popup and keyboard pick, DatePicker calendar, context menu
  (right click), search box typing and Enter, Entry typing, modal page, TabbedPage / FlyoutPage / NavigationPage modals,
  a second window (framed), the native calendar's AnimateTo, SwipeView swipe, Settings > Dark theme, the Map.
- macOS: `SKIA_TOUR` over all 104 pages (no errors logged), contact sheets reviewed; `SKIA_WINDOW_SHOT` for the WebView and
  HybridWebView pages (their WKWebViews aren't in Skia's snapshot). No input automation on the Mac: interactive behavior
  there is the shared core's, checked on the web.

## Page-by-page status

Legend: OK = renders and behaves as on the native heads; Note = works, with a gallery platform note or a known limit;
N/A = replaced by a page that explains why. "Badge" means every sample's native-view badge reads `Object System` (see
Open issues); it isn't repeated per row.

| Page | Web (WebGPU) | macOS (Metal) | Notes |
|---|---|---|---|
| Home, All controls, Search, Settings | OK | OK | Sidebar + menu bar on the web; on the 1024×720 Mac window the gallery picks its Medium layout (flyout). Search typing and results checked on the web. |
| Color, Typography, Iconography, Spacing, Shape and elevation, Responsive design | OK | OK | Fluent icon glyphs, Inter and Cascadia Code from MauiFont items. |
| Button, ImageButton, CheckBox, RadioButton, Switch, Slider, Stepper | OK | OK | |
| Label, Entry, Editor, SearchBar | OK | OK | Typing checked (web). |
| Picker, DatePicker, TimePicker | OK | OK | Drawn popups; Picker keyboard selection and the calendar checked (web). |
| CollectionView, IndicatorView, BindableLayout, SwipeView, RefreshView | OK | OK | Swipe checked (web). |
| CarouselView | Note | Note | With PeekAreaInsets the first item sits at the leading edge; only the next item peeks. |
| Grid, StackLayout, FlexLayout, AbsoluteLayout, ScrollView, Border, ContentView, Custom layout | OK | OK | |
| TwoPaneView | OK | OK | Was missing the browser Essentials script (fixed). |
| ActivityIndicator, ProgressBar, ToolTip | OK | OK | |
| Alerts, Action sheets, Prompts | OK | OK | Drawn dialogs, checked (web). |
| Modal pages | OK | OK | Modal pages were drawn transparent over the page below (fixed). |
| Menu bar, Keyboard accelerators | OK | OK | Web: drawn menu bar; Mac: the system menu bar. The drawn menu bar isn't in the ARIA mirror yet. |
| Toolbar items, Context menu | OK | OK | Context menu checked (web). |
| Map | OK | OK | OpenStreetMap tiles (`UseMauiMapsSkia`), no key. |
| Image | OK | OK | SVG MauiImages requested as SVG directly (fixed a 404 per image). |
| WebView | Note | OK | Web: an iframe over the canvas (other sites limited by the browser). Mac: the bundled `web/index.html` didn't load (fixed). |
| HybridWebView | OK | OK | JS ↔ .NET bridge. |
| BlazorWebView | N/A | N/A | No BlazorWebView handler yet. |
| Shapes, Paths and geometries, Brushes, Clipping, Transforms and animation, GraphicsView | OK | OK | |
| Shadows | Note | OK | At some window widths (1280 on the web) the platform chips squeeze into one row and their text wraps and clips: .NET MAUI's Flex engine bug, see Open issues. |
| Animations, Gestures, Accessibility, Fonts, Flow direction | OK | OK | |
| Drag and drop | Note | OK | Same chip-row Flex issue at some widths. |
| Data binding, Value converters, Relative bindings, MVVM and commands, Styles and resources, Light and dark themes, Visual states, Triggers, Behaviors | OK | OK | Dark theme checked (web). |
| Shell, Tabbed page, Flyout page, Navigation page | OK | OK | The sample pages open as modals (fixed transparency). |
| Multiple windows | OK | OK | Web: framed windows inside the page (checked); Mac: real NSWindows. |
| Title bar | Note | Note | The gallery turns the sample off: Window.TitleBar isn't supported by either host. |
| Deep links | Note | Note | The `mauigallery:` scheme isn't registered by these heads; links work inside the app. |
| App and device info, Battery, Connectivity, Clipboard | OK | OK | The web ones were missing the Essentials script (fixed). |
| Share, Launcher/browser/maps, Email and SMS, Preferences and secure storage, Version tracking | OK | OK | Web: no SecureStorage (note). |
| Text-to-speech | OK | OK | Web: was missing the Essentials script (fixed). |
| Screenshot | Note | OK | Browsers can't capture the screen (note). |
| File picker | N/A | Note | Web: the browser head's explanation page. Mac: "Any file" and "Text" work; Images and PDF hit .NET MAUI's platform-neutral `FilePickerFileType` initializer. |
| Media picker | OK | OK | |
| Permissions | Note | Note | .NET MAUI's platform-neutral Permissions: every status reads Unknown (note). |
| Geolocation, Geocoding, Sensors, Haptics and vibration, Flashlight | OK | OK | Device support varies (no flashlight; no motion sensors on a Mac); the pages say so. |
| Handler customization | Note | Note | The AppendToMapping steps now run (fixed), but the samples' code has no Skia branch, so nothing visible changes; the haptic slider's ModifyMapping of `Value` (a framework key) doesn't run (note). |
| Platform-specifics | Note | Note | iOS/Android/Windows-only properties (note). |
| Native views | OK | OK | `SkiaCalendarView` and a drawn `SkiaView`; AnimateTo checked (web). |
| Platform code | OK | OK | |
| Native view inspector | Note | Note | Shows `ButtonHandler`, `SkiaButtonView → SkiaView → Object`; note explains the badge. |

## Fixes made in the backend

| Fix | Files |
|---|---|
| Customizations apps add to .NET MAUI's own handler mappers (`Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping`, ...) now run on the drawn handlers, as on the DOM backend: `MauiMapperChain` (ported) chains MAUI's Entry, Editor, SearchBar, Label, Slider, Switch, CheckBox, Picker, DatePicker and TimePicker mappers after the Skia ones, exposing only keys added after `ConfigureSkiaBackend`; those handlers implement MAUI's `I*Handler` interfaces so the mappings' casts work. | `Platform.Maui.Skia/Handlers/MauiMapperChain.cs` (new), `ControlHandlers.cs`, `PickerHandlers.cs`, `Hosting/SkiaAppHostBuilderExtensions.cs` |
| `SkiaCalendarView`: the backend's inline month calendar (for calendar handlers); the DatePicker popup now draws the same `SkiaMonthGrid` (which also mirrors the day columns in right-to-left layouts). | `Platform.Maui.Skia/Controls/SkiaCalendarView.cs` (new), `Controls/SkiaPickers.cs` |
| Shell: `TabBarIsVisible` changed on the page on screen now shows or hides the bottom tabs (the gallery switches between tabs and its sidebar on resize; the tabs stayed under the sidebar). | `Platform.Maui.Skia/Handlers/ShellHandler.cs` |
| FontImageSource pictures (tab icons, image buttons) wait for a font the browser is still fetching instead of drawing missing-glyph boxes. | `Platform.Maui.Skia/Text/SkiaFonts.cs`, `Controls/SkiaImageView.cs` |
| Full-window modal pages get a theme-colored backdrop layer of their own; the one-time `Background` assignment was lost when the page's Background mapping ran again, leaving modals transparent. | `Platform.Maui.Skia/Handlers/ApplicationHandlers.cs` |
| SVG MauiImages: the web host's build lists them (`Platform.Maui.Skia.VectorImages` in the runtime config) so `name.png` fetches `name.svg` at once instead of after a 404. | `Platform.Maui.Skia/Controls/SkiaImageView.cs`, `Platform.Maui.Skia.Web/buildTransitive/Platform.Maui.Skia.Web.targets` |
| Package consumers: the web host's targets import the package's static web assets manifest (its own `build/<id>.targets` replaces the SDK-generated one), and `Platform.Maui.Skia.Web.Essentials` now ships a targets file that does the same; without it `maui-skia-web-essentials.js` was a 404 and Battery, Connectivity, Clipboard, Flashlight, Text-to-speech and TwoPaneView failed. | `Platform.Maui.Skia.Web/buildTransitive/Platform.Maui.Skia.Web.targets`, `Platform.Maui.Skia.Web.Essentials/buildTransitive/Platform.Maui.Skia.Web.Essentials.targets` (new), `Platform.Maui.Skia.Web.Essentials.csproj` |
| MAUI resource items: an app's `MauiImage`, `MauiFont`, `MauiAsset` (and `MauiIcon` as the favicon) are served from the site root on the web and copied into the bundle's Resources on macOS, where the hosts load them by name, so an app lists them as in a MAUI single project. Projects that link files themselves (SampleSkia) are unaffected. | both hosts' `buildTransitive/*.targets` |
| macOS WebView: a relative URL (`web/index.html`, a MauiAsset) loads from the bundle's Resources with read access to it, as .NET MAUI does on iOS and Mac Catalyst. | `Platform.Maui.Skia.MacOS/MacWebViews.cs` |

All changes are additive to the public surface, use no reflection (the NoReflection analyzers pass) and keep
`samples/SampleSkia` building on both heads.

## Open issues

| Issue | Pages | Cause | Plan |
|---|---|---|---|
| No BlazorWebView | BlazorWebView | No handler. | macOS: a handler on the same `WKWebView` overlay as HybridWebView, with a `WebViewManager` subclass serving the app's `wwwroot` from the bundle through a custom URL scheme handler (as MAUI's iOS BlazorWebView does). Web: not useful (the app already runs on WebAssembly); keep the explanation page. |
| Native-view badge reads `Object System` | every sample | The gallery's `NativeViewBadge.PlatformTypeOf` skips types in `Microsoft.Maui*` namespaces to find the platform's control; the drawn views live in `Microsoft.Maui.Platform.Skia`. | Gallery change (upstream PR, not done here): stop at `Microsoft.Maui.Platform.Skia.SkiaView` subclasses, e.g. a `SKIA` constant defined by the Skia heads and a branch in the badge. |
| Samples with a branch per platform have none for Skia | Handler customization (PlainEntry, NativeTint, HapticSlider), BorderlessEntry | The gallery has no symbol for this backend; the mappings run but do nothing. | Gallery change: a `SKIA` constant in `MauiGallery.Skia` and `#elif SKIA` branches (`((SkiaTextBoxView)handler.PlatformView).ShowFrame = false`, a caret color, ...). BorderlessEntry is handled in the head meanwhile. |
| FlexLayout squeezes a wrapping row instead of wrapping | Shadows, Drag and drop (at some widths) | .NET MAUI's `Flex.Item` layout decides to wrap with `flex_dim < size` (the item without its margin) but subtracts `size + margin` from `flex_dim`: an item that only fits without its margins stays on the line, `flex_dim` goes negative and every item shrinks, so the chips' text wraps inside one-line chips. Platform-independent. | Report to dotnet/maui (compare `size + margin` in the wrap test). Nothing to do in the backend. |
| Platform-neutral Essentials gaps | File picker (Images/PDF), Permissions | `FilePickerFileType`'s static types and `Permissions` throw/aren't implemented in .NET MAUI's `net11.0` build; no backend can replace a type initializer. | Upstream (dotnet/maui), as for the DOM backend. |
| CarouselView peek | CarouselView | `PeekAreaInsets` leaves the first item at the leading edge with only the next item peeking. | Center the current item between both insets in `CarouselViewHandler` (check against iOS with Loop on and off). |
| Drawn menu bar not in the ARIA mirror | Menu bar (web) | `SkiaMenuBar` contributes no semantics nodes. | Add `menubar`/`menuitem` virtual semantics so screen readers (and tests) reach the menus. |
| No app icon on the Mac | (app) | `MauiIcon` isn't processed by the macOS host (the web favicon is served; `MauiSplashScreen` now works on the web, iOS and Android). | Generate an `.icns` (or asset catalog) from the MauiIcon in the host's targets. |
| Title bar, deep links | Title bar, Deep links | Window.TitleBar isn't mapped by either host; the heads register no URL scheme. | Map `Window.TitleBar` on macOS (full-size content view + titlebar accessory) later; deep links need an `Info.plist` scheme and an Apple Event handler in the macOS host. |
| Web publish is interpreted | (all) | .NET 11's Mono AOT compiler crashes on SkiaSharp 4.159; Platform.Maui.Skia's browser build now keeps only SkiaSharp.dll interpreted ([web-aot.md](web-aot.md)). | Drop the head's `RunAOTCompilation=false` once a package with the fix ships. |

The local feed used here lives in the session scratchpad (`gallery/feed`, versions `0.9.0-gallery.1` to `.4`), which isn't
durable: rebuild it with the commands above.

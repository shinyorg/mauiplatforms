# Platform.Maui.Skia: a MAUI backend drawn by Skia

Every MAUI window is **one GPU surface**; Skia draws the whole UI into it. Same pixels on every platform, one
token-driven theme (`SkiaTheme`), MAUI's own cross-platform layout.

| Project | What it is |
|---|---|
| `src/Platform.Maui.Skia` (`net11.0`) | The core: scene tree (`SkiaView`, `SkiaRoot`), input routing and focus, text layout, drawn controls, handlers, dialogs |
| `src/Platform.Maui.Skia.MacOS` (`net11.0-macos`) | AppKit host: `NSWindow` + `MTKView`, Skia Ganesh on Metal, `NSTextInputClient` for the input method |
| `src/Platform.Maui.Skia.Web` (`net11.0-browser`) | Browser host: one `<canvas>`, Skia **Graphite on WebGPU** (Dawn's emdawnwebgpu), falling back to WebGL2, then the CPU |
| `src/Platform.Maui.Skia.iOS` (`net11.0-ios`) | UIKit host: a `UIWindowScene` per window, `MTKView` with Ganesh Metal, touch, `UIKeyInput` and the edit menu, MAUI's own iOS Essentials ([ios-android.md](ios-android.md)) |
| `src/Platform.Maui.Skia.Android` (`net11.0-android`) | Android host: `SkiaActivity`, a `SurfaceView` with Ganesh GL (EGL), touch, `InputConnection`, `MediaPlayer` video and Camera2 cameras as GL textures, MAUI's own Android Essentials ([ios-android.md](ios-android.md)) |
| `samples/SampleSkia` | One shared gallery (`SampleSkia.Shared`) with macOS, web, iOS and Android heads |

## Zero reflection (an absolute rule)

No project of this backend uses reflection, and the build enforces it: every Skia project (core, hosts, samples)
imports `src/Platform.Maui.Skia/build/NoReflection.props`, which turns these into errors (BannedApiAnalyzers RS0030,
plus the trim and AOT analyzers):

- `System.Reflection` types (`MethodInfo`, `Assembly`, `DispatchProxy`, `BindingFlags`, ...), `Activator`,
  `object.GetType()` and the reflective members of `System.Type`
- type-activated registrations: `AddSingleton<TService, TImpl>()` and friends, `AddHandler<TView, THandler>()`,
  `UseMauiApp<TApp>()`, `DependencyService.Register/Get`

So: services and handlers are registered with factories (`AddHandler<Label>(_ => new LabelHandler())`), apps start
with `UseMauiAppSkia...(_ => new App())`, gestures call MAUI 11's public `Send*` methods, dialogs use MAUI's public
keyed-delegate convention (`Microsoft.Maui.Controls.DisplayAlert` / `DisplayActionSheet` / `DisplayPrompt`), fonts are
files rather than assembly resources, and app identity comes from the bundle (macOS) or runtimeconfig (web).

## How it fits together

- **Handlers** (`Handlers/`) are ordinary MAUI handlers whose platform view is a `SkiaView` node instead of a native
  widget. `SkiaViewHandler<TVirtualView, TPlatformView>` maps the shared `IView` properties (background, opacity,
  transforms, shadow, clip, ...) and caches measurements.
- **`SkiaRoot`** (one per window) runs layout when asked, draws frames on demand, hit-tests, routes pointer, wheel,
  key and text input, tracks hover, capture and focus (Tab navigation), and holds the modal and overlay layers.
- **Hosts** implement `ISkiaWindowHost`: surface size and scale, `RequestFrame`, cursor, title, clipboard, and
  `UpdateTextInput` (where the platform's keyboard and input method attach). A host subclasses `SkiaMauiApplication`
  and provides a dispatcher, ticker and `IAppInfo`.
- **Text** (`Text/`): per-grapheme font fallback, HarfBuzz shaping (ligatures, kerning, Arabic joining, Indic and Thai
  clusters, emoji sequences), the Unicode bidirectional algorithm, word/character wrapping, MaxLines, head/middle/tail
  truncation, alignment, line height, and caret, selection and hit testing on grapheme clusters in mixed-direction
  text. Design and status: [text.md](text.md).
- `OperatingSystem.IsSkia()` tells shared code it runs on this backend (true once a host's `UseMauiAppSkia...` has
  run); combine it with `IsBrowser()`, `IsMacOS()` and so on for a particular host.
- `SkiaRoot.Snapshot()` renders any window to a CPU bitmap: the scene doesn't depend on its host's GPU surface.
- **Dirty-region repaint**: a frame repaints only what changed (nodes that invalidated, moved, appeared or
  disappeared) into an offscreen surface each host keeps, then copies it to the screen. Design, the host contract,
  debug switches (`SKIA_DEBUG_DAMAGE=1|verify`, `SKIA_FRAME_STATS=1`) and numbers: [rendering.md](rendering.md).

## Running the samples

macOS:

```bash
dotnet build samples/SampleSkia/SampleSkia.MacOS
open "samples/SampleSkia/SampleSkia.MacOS/bin/Debug/net11.0-macos/osx-arm64/MAUI Skia.app"
# SKIA_SNAPSHOT=/tmp/shot.png on the executable writes the first window to a PNG.
```

Verification hooks on the macOS head (environment variables on the executable):

- `SKIA_SNAPSHOT=/tmp/shot.png`: the first window, as Skia drew it, to a PNG.
- `SKIA_PAGE="Page title"`: opens that gallery page at launch.
- `SKIA_WINDOW_SHOT=/tmp/window.png`: captures the app's own window (native web views included, nothing else on
  screen) a few seconds in.
- `SKIA_TOUR=/tmp/tour`: opens every gallery page in turn, writes each to a PNG there and logs backend errors to
  stderr after a `[tour] page` marker, then quits.

Web (needs the `wasm-tools` workload; Skia's native code links into `dotnet.native.wasm`):

```bash
dotnet publish samples/SampleSkia/SampleSkia.Web -c Debug -p:PublishTrimmed=false -o /tmp/skia-web
cd /tmp/skia-web/wwwroot && python3 -m http.server 5319
```

The browser console logs which backend draws (`[maui-skia] Drawing with WebGpu.`). Add
`?maui-skia-backend=webgl` (or `raster`, `webgpu`) to the page URL to force a renderer. (`dotnet run`'s WebAssembly
dev server served empty responses with this SDK build, hence publishing.)

Caching across deploys: static hosts let browsers keep a script under the same URL for a while (GitHub Pages:
10 minutes), and a cached old module beside a new build breaks things. So every script URL changes with its content:

- The libraries' modules (`maui-skia-web.js`, `maui-skia-media.js`, the HybridWebView bridge, the Essentials and
  Shiny controls modules) are imported with `?v=<hash of the library's wwwroot/*.js>`, generated at build time by
  `src/Platform.Maui.Skia.Web/SkiaWebModuleVersion.targets` (`WebModuleVersion.Query`). This works in any app.
- An app's own page should map the .NET runtime scripts to their hashed names and keep its bootstrap inline, as
  `SampleSkia.Web` does: `<OverrideHtmlAssetPlaceholders>true</OverrideHtmlAssetPlaceholders>`, an empty
  `<script type="importmap"></script>` in index.html (filled at build time), and an inline module that imports
  `./_framework/dotnet.js` instead of a separate main.js.

## What works

- **MAUI**: Application, Window (title, menu bar and keyboard accelerators, modals in full-window or dialog style,
  several windows: real windows on macOS, framed windows inside the page on the web), every page type (ContentPage,
  NavigationPage, TabbedPage, FlyoutPage, Shell with flyout, tabs, badges and query navigation), every Layout,
  Border/Frame, ScrollView, CollectionView (virtualized; linear and grid, grouping, selection, headers/footers,
  RemainingItemsThreshold), CarouselView and IndicatorView, RefreshView, SwipeView, Label (spans), Button,
  ImageButton, Entry/Editor/SearchBar (IME, clipboard, undo), Picker/DatePicker/TimePicker (drawn popups), CheckBox,
  RadioButton, Switch, Slider, Stepper, ProgressBar, ActivityIndicator, Image (file, URI, stream, font glyph, SVG),
  BoxView and all Shapes, GraphicsView, WebView and HybridWebView (iframes over the canvas on the web), context menus
  and tooltips, drawn alert/action sheet/prompt dialogs, light/dark theme.
- **Shell flyout items** follow `SkiaTheme.FlyoutItem` (`SkiaFlyoutItemStyle`). On Android and iOS the built-in
  themes use native MAUI's default item template (`BaseShellItem.CreateDefaultFlyoutItemCell`): Android rows are 50
  tall with a 54 icon column (24 icon) and the title 20 after it in medium weight, black at 87% / white; iOS rows are
  44 tall with a 50 icon column (22 icon) and a bold title; both select with a full-width square bar (black / white at
  10%), keep the title column when a row has no icon, and draw icons untinted. The default pane width is native too:
  the shorter side less 56, at most 336, on Android (`ShellFlyoutRenderer`); 80% of the shorter side, 320 on an iPad,
  on iOS (`SlideFlyoutTransition`). Desktop and web keep the drawn look (an inset, rounded accent pill, tinted icons,
  300 wide): MAUI's Windows flyout is a native `NavigationView` with no template analogue. `Shell.ItemTemplate` /
  `MenuItemTemplate` (on the Shell or an item, selectors too) make the rows real views with Normal / Selected visual
  states, and app styles with `Class="FlyoutItemLabelStyle"`, `FlyoutItemImageStyle`, `FlyoutItemLayoutStyle` (or an
  item's own `StyleClass`) switch the default rows to a Grid / Image / Label built like MAUI's default template so
  those styles apply. Titles are drawn in their color, not tinted, so emoji keep their colors.
- **Gestures**: tap, pan, swipe, pinch (two touches, or Ctrl+wheel for trackpads), drag and drop between views
  (with a snapshot preview), pointer. Nested recognizers arbitrate as on UIKit: a press on a view that only taps is
  taken over by its nearest panning or swiping ancestor once it moves past the slop (the tap is canceled), ahead of
  scroll views outside that ancestor (rules in [shiny-controls-handlers-plan.md](shiny-controls-handlers-plan.md)). On touch: momentum scrolling, nested scroll views (the inner one keeps the drag
  until its edge), edge swipe to open and swipe to close the FlyoutPage and Shell flyouts, and the focused field is
  scrolled above the on-screen keyboard.
- **Accessibility**: every window's scene is read as a semantics tree (`SkiaAccessibility`); the web host mirrors it
  as transparent ARIA elements over the canvas, and a screen reader's activation taps the control. VoiceOver on macOS
  (NSAccessibility) and iOS (UIAccessibility, also what XCUITest reads) works over the same tree: roles, labels,
  values, frames, press / increment / scroll actions, text editing and change notifications ([accessibility.md](accessibility.md)).
- **macOS host**: Metal-backed windows, the page's MenuBarItems in the system menu bar (accelerators as key
  equivalents), WebView and HybridWebView as WKWebViews placed and clipped over the canvas (with .NET MAUI's
  window.HybridWebView bridge), Essentials (`Platform.Maui.Skia.MacOS.Essentials`, adapted from dotnet/maui-labs'
  AppKit Essentials: preferences, keychain secure storage, device info, connectivity, clipboard, pickers, geolocation,
  text to speech and more), and portable assets for libraries whose macOS builds target a native AppKit backend
  (`SkiaPortablePackage`, see the host's buildTransitive props).
- **Integrations**: Maps (`Platform.Maui.Skia.Maps`, OpenStreetMap/Esri tiles), SkiaSharp's SKCanvasView
  (`Platform.Maui.Skia.SkiaSharp`), web Essentials (`Platform.Maui.Skia.Web.Essentials`).
- **Shiny controls** (local to this repo, used by the gallery, none packed to NuGet): `Shiny.Maui.Controls.Skia` (the
  keyboard shortcut key source, borderless fields), `Shiny.Maui.Controls.Office.Skia` (registration order),
  `Shiny.Maui.Controls.Skia.Web` (browser file drop and the Office File menu) and `Shiny.Maui.Controls.Skia.Handlers`
  (`UseShinyControlsSkiaHandlers()`, portable `net11.0` for every head): StaggeredGrid, VirtualizedGrid and
  CarouselGallery drawn with MAUI views, the Document/Slide/Notebook editors' keyboard, the Spreadsheet grid's keyboard,
  FrostedGlassView's backdrop blur, the chat composer's frameless editor and Gantt bar dragging. DataGrid column drag-and-drop works
  (backend gesture arbitration). What is left (touch drags inside scrollers) is in [shiny-controls-handlers-plan.md](shiny-controls-handlers-plan.md).
- **Video and camera in the scene** (web, macOS, iOS, Android): `SkiaVideoView` draws video frames as GPU textures
  inside the frame (WebGPU/Graphite, WebGL2/Ganesh, zero-copy `CVMetalTextureCache` textures on Apple's Metal hosts, an
  Android `SurfaceTexture` as a GL external texture, or CPU pixels), so drawn content sits on top of them; on the web,
  sources the page can't read (cross-origin without CORS) fall back to the `<video>` placed over the canvas. macOS and
  iOS share one AVFoundation implementation (`src/Platform.Maui.Skia.Apple`: AVPlayer, AVCaptureSession); Android uses
  the platform `MediaPlayer` and Camera2. MediaElement and VideoText work on all four (picture-in-picture on the web
  and macOS; fullscreen also makes the window fullscreen on macOS, iOS and the web through the hosts' optional
  `ISkiaFullScreenWindowHost`); CameraView works on the web, macOS and Android (iOS built, untested: the simulator
  has no camera). Frame analyzers run on every host: the camera adapter reads each analysed frame back as a
  downscaled luminance plane (web canvas, Apple BGRA buffer, Android YUV `ImageReader`) and runs the view's
  `IFrameAnalyzer`, so Shiny's `BarcodeAnalyzer` (ZXing) reads codes unchanged. Apps need `NSCameraUsageDescription` /
  `NSMicrophoneUsageDescription` in Info.plist on Apple, `CAMERA` / `RECORD_AUDIO` in the Android manifest. The Shiny
  MediaElement, VideoText (`Shiny.Maui.Controls.MediaElement.Skia`) and CameraView (`Shiny.Maui.Controls.Camera.Skia`)
  use it through the host's `ISkiaMediaPlatform`. Status and remaining work: [media-camera-plan.md](media-camera-plan.md).

- **The .NET MAUI Gallery** (jfversluis/maui-gallery) runs unchanged on a browser head and a macOS head: setup, the
  local-feed recipe, a page-by-page status and open issues are in [maui-gallery.md](maui-gallery.md). Apps list their
  `MauiImage`, `MauiFont` and `MauiAsset` items as in a MAUI single project; both hosts' build targets serve or bundle them.
- **Splash screen**: an app's `MauiSplashScreen` (`Color`, `DarkColor`, `BaseSize`) shows while it starts, as in MAUI.
  On the web it's Platform.Maui.Web's: shown from the runtime config before .NET downloads, faded out after the first
  frame, `WebSplashScreen.KeepVisibleUntil(task)` / `AutoHide` / `Hide()` (namespace `Microsoft.Maui.Platform.Skia.Web`),
  restyled with `#maui-splash` CSS, `<MauiWebSplashScreen>false</MauiWebSplashScreen>` to leave it out. On iOS it's the
  launch screen and on Android `Maui.SplashTheme` ([ios-android.md](ios-android.md)). The desktop hosts show none, as
  MAUI shows none on Mac Catalyst and unpackaged Windows.

Package internals the backend needs (Shiny's keyboard and borderless hooks, its collection controls' item and event
members, the chat composer's grid, MAUI's position-carrying drag event args) are reached with `UnsafeAccessor`, which
binds at compile time: no reflection, trim and AOT safe. On the web's mono runtime `[UnsafeAccessorType]` works for a
static member's declaring type, but a field accessor whose field type was named that way (an internal type) failed
and took the whole page down with it, blank and with no console error, so field accessors use public field types.

## Next

1. **iOS / Android**: done as a first pass (the asset swap, both hosts, both heads; iOS input exercised with
   XCUITest; see [ios-android.md](ios-android.md)). Next there: `UITextInput`, multiple windows.
2. **Linux** and **Windows**: hosts done ([linux.md](linux.md): GTK 4 + Ganesh GL, run in an Ubuntu container;
   [windows.md](windows.md): Win32 + Direct3D 12, cross-built and unit tested, **not yet run on Windows**). Next there:
   a Windows smoke test (checklist in windows.md), TSF instead of IMM32, WebView/media on Linux, Wayland and a real GPU.
3. **Accessibility**: bridges done for macOS, iOS ([accessibility.md](accessibility.md)) and Android
   ([accessibility-android.md](accessibility-android.md)); web slider adjustment, focus sync and menu bar semantics
   done. Next: AT-SPI (Linux) and UI Automation (Windows), nesting/lists, character-level text on iOS; roadmap in
   [accessibility-plan.md](accessibility-plan.md).
4. **Media**: picture-in-picture on an iOS device (done on macOS), iOS camera on a device, a real-camera barcode
   pass on hardware ([plan](media-camera-plan.md)); the rest of the Shiny controls work in
   [shiny-controls-handlers-plan.md](shiny-controls-handlers-plan.md) (touch drags inside scrollers); ListView and TableView (MAUI's, still
   unsupported); cross-origin images without CORS headers on the web (an `<img>` overlay fallback or a proxy).
5. **Text**: HarfBuzz shaping and UAX #9 bidi done ([text.md](text.md)). Next: caret affinity at direction
   boundaries, an LRU for the web's fallback glyph cache, optional bundled emoji/CJK fallback fonts.
6. **Rendering**: dirty-region repaint done on macOS, iOS, Android and the web ([rendering.md](rendering.md)); web AOT
   done (SkiaSharp.dll stays interpreted, everything else AOT-compiled: [web-aot.md](web-aot.md)). Next: retained
   repaint on the Linux and Windows hosts, Graphite Metal on Apple, tests built on `Snapshot()`.

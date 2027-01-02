# Platform.Maui.Skia: a MAUI backend drawn by Skia

Every MAUI window is **one GPU surface**; Skia draws the whole UI into it. Same pixels on every platform, one
token-driven theme (`SkiaTheme`), MAUI's own cross-platform layout.

`Platform.Maui.Skia` is one multitargeted package: the core is its `net11.0` build, and each host is the build for that
platform's target framework, from `src/Platform.Maui.Skia/Platforms/<Host>`. Linux, which has no target framework of
its own, keeps a separate `net11.0` package ([linux.md](linux.md)).

| Project | What it is |
|---|---|
| `src/Platform.Maui.Skia` (`net11.0`) | The core: scene tree (`SkiaView`, `SkiaRoot`), input routing and focus, text layout, drawn controls, handlers, dialogs |
| `src/Platform.Maui.Skia/Platforms/MacOS` (`net11.0-macos`) | AppKit host: `NSWindow` + `MTKView`, Skia Ganesh on Metal, `NSTextInputClient` for the input method |
| `src/Platform.Maui.Skia/Platforms/Browser` (`net11.0-browser`) | Browser host: one `<canvas>`, Skia **Graphite on WebGPU** (Dawn's emdawnwebgpu), falling back to WebGL2, then the CPU |
| `src/Platform.Maui.Skia/Platforms/iOS` (`net11.0-ios`) | UIKit host: a `UIWindowScene` per window, `MTKView` with Ganesh Metal, touch, `UIKeyInput` and the edit menu, MAUI's own iOS Essentials ([ios-android.md](ios-android.md)) |
| `src/Platform.Maui.Skia/Platforms/TvOS` (`net11.0-tvos`, preview) | The iOS host built for Apple TV, navigated by focus with the Siri Remote ([tvos.md](tvos.md)) |
| `src/Platform.Maui.Skia/Platforms/Android` (`net11.0-android`) | Android host: `SkiaActivity`, a `SurfaceView` with Ganesh GL (EGL), touch, `InputConnection`, `MediaPlayer` video and Camera2 cameras as GL textures, MAUI's own Android Essentials ([ios-android.md](ios-android.md)) |
| `src/Platform.Maui.Skia/Platforms/Windows` (`net11.0-windows`) | Win32 host: Direct3D 12, falling back to OpenGL and then the CPU ([windows.md](windows.md)) |
| `src/Platform.Maui.Drawn.Essentials` (`net11.0-macos`, `net11.0-windows`) | Essentials for the macOS and Windows hosts (`Platforms/MacOS`, `Platforms/Windows`), shared by every drawn backend (`UseDrawnEssentials()`) |
| `samples/SampleSkia/SampleSkia` | The gallery as one app with a target framework per host (Android, iOS, tvOS, macOS, Windows, the browser and Linux) |

## Zero reflection (an absolute rule)

No project of this backend uses reflection, and the build enforces it: every Skia project (core, hosts, samples)
imports `eng/NoReflection.props`, which turns these into errors (BannedApiAnalyzers RS0030,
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

The backend's target frameworks come from `DrawnTargetFrameworks` in `Directory.Build.props`: all six on macOS, and
`net11.0`, `net11.0-windows` and `net11.0-browser` elsewhere (restoring the Android, iOS and macOS targets needs their
workloads). Override it with `-p:DrawnTargetFrameworks=...`.

macOS:

```bash
dotnet build samples/SampleSkia/SampleSkia -f net11.0-macos
open "samples/SampleSkia/SampleSkia/bin/Debug/net11.0-macos/osx-arm64/MAUI Skia.app"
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
dotnet publish samples/SampleSkia/SampleSkia -f net11.0-browser -c Debug -p:PublishTrimmed=false -o /tmp/skia-web
cd /tmp/skia-web/wwwroot && python3 -m http.server 5319
```

The browser console logs which backend draws (`[maui-skia] Drawing with WebGpu.`). Add
`?maui-skia-backend=webgl` (or `raster`, `webgpu`) to the page URL to force a renderer. (`dotnet run`'s WebAssembly
dev server served empty responses with this SDK build, hence publishing.)

Caching across deploys: static hosts let browsers keep a script under the same URL for a while (GitHub Pages:
10 minutes), and a cached old module beside a new build breaks things. So every script URL changes with its content:

- The libraries' modules (`maui-skia-web.js`, `maui-skia-media.js`, the HybridWebView bridge, the Essentials and
  Shiny controls modules) are imported with `?v=<hash of the library's wwwroot/*.js>`, generated at build time by
  `src/Platform.Maui.Skia/SkiaWebModuleVersion.targets` (`WebModuleVersion.Query`). This works in any app.
- An app's own page should map the .NET runtime scripts to their hashed names and keep its bootstrap inline, as
  `SampleSkia`'s browser target does: `<OverrideHtmlAssetPlaceholders>true</OverrideHtmlAssetPlaceholders>`, an empty
  `<script type="importmap"></script>` in index.html (filled at build time), and an inline module that imports
  `./_framework/dotnet.js` instead of a separate main.js.

## What works

- **MAUI**: Application, Window (title, menu bar and keyboard accelerators, modals in full-window or dialog style,
  several windows: real windows on macOS, framed windows inside the page on the web), every page type (ContentPage,
  NavigationPage, TabbedPage, FlyoutPage, Shell with flyout, tabs, badges and query navigation), every Layout,
  Border/Frame, ScrollView, CollectionView (virtualized; linear and grid, grouping, selection, headers/footers,
  RemainingItemsThreshold), CarouselView and IndicatorView, RefreshView, SwipeView (Reveal and Drag transitions, from the iOS/Android platform-specifics), Label (spans), Button,
  ImageButton, Entry/Editor/SearchBar (IME, clipboard, undo), Picker/DatePicker/TimePicker (drawn popups), CheckBox,
  RadioButton, Switch, Slider, Stepper, ProgressBar, ActivityIndicator, Image (file, URI, stream, font glyph, SVG),
  BoxView and all Shapes, GraphicsView, WebView and HybridWebView (iframes over the canvas on the web, WebView2 on Windows), context menus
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
  (with a snapshot preview), pointer. In the browser head, files from the desktop and text or links from other apps
  dropped on the canvas reach the `DropGestureRecognizer` of the view under them (the window under them when framed
  windows are open), as on MAUI Web: `dragover` asks the view which operation it accepts and shows it
  (`dropEffect`), and is always canceled, so a drop nothing takes is refused rather than opened by the browser in
  place of the app. The files are `SkiaDroppedFile`s with no `FullPath` (the page keeps each File and copies its
  bytes when `OpenReadAsync` runs). The Impeller and Maui.Graphics web heads share the code (`src/Shared/Web/DrawnWebDrop.cs`). Nested recognizers arbitrate as on UIKit: a press on a view that only taps is
  taken over by its nearest panning or swiping ancestor once it moves past the slop (the tap is canceled), ahead of
  scroll views outside that ancestor (rules in [shiny-controls-handlers-plan.md](shiny-controls-handlers-plan.md)). On touch: momentum scrolling, nested scroll views (the inner one keeps the drag
  until its edge), edge swipe to open and swipe to close the FlyoutPage and Shell flyouts, and the focused field is
  scrolled above the on-screen keyboard.
- **Hover** (mouse, trackpad, the iPad pointer, Android mice): buttons, image buttons, check boxes, switches, radio
  buttons, the stepper's halves, the slider's thumb, tabs, toolbar buttons, menu bar titles, Shell flyout rows and
  selectable list items draw a hover state layer (their content color at 8%, 6% for the iOS look, 5% on macOS), text
  fields and pickers darken their outline, and the pointer turns to a hand over clickable things. Only the control
  the pointer enters or leaves repaints. `SkiaControlStyle.HoverHighlight = false` (in the theme's `Controls`) turns
  the highlights off; `HoverOpacity` / `PressedOpacity` tune them. MAUI's PointerOver visual state
  (`VisualElement.IsPointerOver`) and `PointerGestureRecognizer`'s entered / moved / exited follow the pointer on every
  host, through MAUI's own recognizer, as on the native backends. The same holds for the Impeller and Maui.Graphics
  backends (`ImpellerControlStyle`, `MgControlStyle`).
- **Accessibility**: every window's scene is read as a semantics tree (`SkiaAccessibility`); the web host mirrors it
  as transparent ARIA elements over the canvas, and a screen reader's activation taps the control. VoiceOver on macOS
  (NSAccessibility) and iOS (UIAccessibility, also what XCUITest reads) works over the same tree: roles, labels,
  values, frames, press / increment / scroll actions, text editing and change notifications ([accessibility.md](accessibility.md)).
- **macOS host**: Metal-backed windows, the page's MenuBarItems in the system menu bar (accelerators as key
  equivalents), WebView and HybridWebView as WKWebViews placed and clipped over the canvas (with .NET MAUI's
  window.HybridWebView bridge), Essentials (`Platform.Maui.Drawn.Essentials`, adapted from dotnet/maui-labs'
  AppKit Essentials: preferences, keychain secure storage, device info, connectivity, clipboard, pickers, geolocation,
  text to speech, WebAuthenticator through `ASWebAuthenticationSession` (copied from .NET MAUI's unbuilt
  `WebAuthenticator.macos.cs`) and more), and portable assets for libraries whose macOS builds target a native AppKit backend
  (`SkiaPortablePackage`, see the package's buildTransitive props).
- **Integrations**: Maps (`Platform.Maui.Skia.Maps`, OpenStreetMap/Esri tiles), SkiaSharp's SKCanvasView
  (`Platform.Maui.Skia.SkiaSharp`), web Essentials (`Platform.Maui.Web.Essentials`, shared with the DOM, Impeller and Maui.Graphics web backends).
- **Shiny controls**: `Shiny.Maui.Controls.Drawn` (`UseDrawnSkia().UseShinyControlsDrawn()`, the Shiny controls
  written once for every drawn backend: StaggeredGrid, VirtualizedGrid and CarouselGallery drawn with MAUI views,
  FrostedGlassView's backdrop blur, the keyboard shortcut key source, borderless fields, the chat composer's frameless
  editor, Gantt bar dragging and browser file drop; see [../drawn/readme.md](../drawn/readme.md)) and, local to this
  repo, `Shiny.Maui.Controls.Office.Skia` (`UseShinyOfficeSkia()`: registration order, the Document/Slide/Notebook
  editors' and the Spreadsheet grid's keyboard, and the browser's Office File menu). DataGrid column drag-and-drop works
  (backend gesture arbitration). What is left (touch drags inside scrollers) is in [shiny-controls-handlers-plan.md](shiny-controls-handlers-plan.md).
- **Video and camera in the scene** (web, macOS, iOS, Android, Windows): `SkiaVideoView` draws video frames as GPU textures
  inside the frame (WebGPU/Graphite, WebGL2/Ganesh, zero-copy `CVMetalTextureCache` textures on Apple's Metal hosts, an
  Android `SurfaceTexture` as a GL external texture, or CPU pixels), so drawn content sits on top of them; on the web,
  sources the page can't read (cross-origin without CORS) fall back to the `<video>` placed over the canvas. macOS and
  iOS share one AVFoundation implementation (`src/Platform.Maui.Skia/Platforms/Apple`: AVPlayer, AVCaptureSession); Android uses
  the platform `MediaPlayer` and Camera2; Windows Media Foundation's media engine and a source reader (frames read back
  from the GPU as CPU images, [windows.md](windows.md#web-views-and-media)). MediaElement and VideoText work on all five (picture-in-picture on the web
  and macOS; fullscreen also makes the window fullscreen on macOS, iOS and the web through the hosts' optional
  `ISkiaFullScreenWindowHost`); CameraView works on the web, macOS, Android and Windows (iOS built, untested: the simulator
  has no camera). Frame analyzers run on every host: the camera adapter reads each analysed frame back as a
  downscaled luminance plane (web canvas, Apple BGRA buffer, Android YUV `ImageReader`) and runs the view's
  `IFrameAnalyzer`, so Shiny's `BarcodeAnalyzer` (ZXing) reads codes unchanged. Apps need `NSCameraUsageDescription` /
  `NSMicrophoneUsageDescription` in Info.plist on Apple, `CAMERA` / `RECORD_AUDIO` in the Android manifest. The Shiny
  MediaElement, VideoText (`Shiny.Maui.Controls.MediaElement.Drawn`) and CameraView (`Shiny.Maui.Controls.Camera.Drawn`),
  written once for every drawn backend, use it through the drawn adapter's `IDrawnPlatform.Media`, which wraps the
  host's `ISkiaMediaPlatform`. Status and remaining work: [media-camera-plan.md](media-camera-plan.md).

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

## Drops from outside the app

A view with a `DropGestureRecognizer` also takes files, text and links dragged in from outside the app (Finder, the
Files app, another app in split view, the desktop), as on MAUI Web. `DragOver` and `DragLeave` go to the nearest view
under the pointer whose recognizer has `AllowDrop`, and its `AcceptedOperation` is what the platform shows (the
cursor's badge, or the iOS drag preview's). `None` refuses the drop. Text is in `e.Data.GetTextAsync()`. Files are in
`e.Data.Properties["Files"]` (`SkiaDroppedFile.PropertyKey`), as a list of `SkiaDroppedFile`, which has the same
members as MAUI Web's `WebDroppedFile`: `FileName`, `ContentType` (MIME, when the platform knows it), `Size`,
`FullPath` (when the file is on disk) and `OpenReadAsync()`. Some platforms hand over the data only on release, so
`DragOver` may see no files or text yet.

```csharp
var status = new Label { Text = "Drop files here" };
var drop = new DropGestureRecognizer { AllowDrop = true };
drop.DragOver += (_, e) => e.AcceptedOperation = DataPackageOperation.Copy;
drop.Drop += async (_, e) =>
{
    if (e.Data.Properties.TryGetValue(SkiaDroppedFile.PropertyKey, out var value) && value is IReadOnlyList<SkiaDroppedFile> files)
    {
        foreach (var file in files)
        {
            await using var stream = await file.OpenReadAsync();
            // file.FileName, file.ContentType, file.Size, file.FullPath
        }
        status.Text = $"Dropped {string.Join(", ", files.Select(f => f.FileName))}";
    }
    else
        status.Text = $"Dropped text: {await e.Data.GetTextAsync()}";
};
var box = new Border { HeightRequest = 120, Content = status };
box.GestureRecognizers.Add(drop);
```

A window host drives the drag with `SkiaExternalDrag`: it creates one when the platform's drag enters the window, calls
`Over(point)` as it moves (the operation to show the platform), `Leave()` when it leaves or is canceled, and
`Drop(point, text, files)` on release. Points are in window coordinates, the same as pointer input to the root. The
Impeller and Maui.Graphics backends have the same API (`ImpellerExternalDrag` / `ImpellerDroppedFile`,
`MgExternalDrag` / `MgDroppedFile`).

On the Apple hosts (macOS and iOS, the same code for the three drawn backends, in `src/Shared/Apple`):

- **macOS**: the window's content view is an `NSDraggingDestination` for file URLs, URLs, plain text and file
  promises (`MacExternalDrop.cs`). Files from Finder come as they are, with their `FullPath`, and are known when the
  drag enters. Files promised by apps like Mail (attachments) and Photos are written by their source into a new folder
  under the temporary folder on release, and the drop gets them once they are written. A link (a URL that isn't a
  file) comes as text. The operation is mapped to AppKit's, within what the source allows: Copy, or Move when the
  view accepts Move and the source allows it.
- **iOS and iPadOS**: a `UIDropInteraction` on the window's view (`IosExternalDrop.cs`) takes drags from the Files
  app and other apps (iPad split view and Slide Over, and the iPhone's drags between apps). iOS hands an item's data
  over only on release, so `DragOver` sees no files or text. On release each item loads: a link or a plain-text
  selection as text (several are joined by new lines), anything else as a file in its source's first type.
  `LoadFileRepresentation` copies it into a new folder under the app's temporary folder before its callback returns
  (iOS deletes its own copy then), named as the source suggests. Move is offered only when the session allows it,
  otherwise Copy.

Copied and promised files stay in the temporary folder until the system clears it: move what the app keeps.

## Give the backend your colors

What an app doesn't style itself, the drawn controls take from `SkiaTheme` tokens: a text field's focus ring, a
picker's selected row, a switch's track, the tab and navigation bars, menus, dialogs. The built-in tokens are a purple
Material palette, so an app with its own colors still shows purple in those places until it replaces them. Do it once,
before `MauiApp.CreateBuilder()` (a theme replaced later is used from the next theme change on), with `with` so the
tokens you don't set (the platform's flyout row style among them) stay as they are:

```csharp
using Microsoft.Maui.Platform.Skia;
using SkiaSharp;

SkiaTheme.Light = SkiaTheme.Light with
{
    Primary = SKColor.Parse("#512BD4"),
    OnPrimary = SKColors.White,
    PrimaryContainer = SKColor.Parse("#DFD8F7"),
};
SkiaTheme.Dark = SkiaTheme.Dark with
{
    Primary = SKColor.Parse("#AC99EA"),
    OnPrimary = SKColor.Parse("#242424"),
    PrimaryContainer = SKColor.Parse("#2B0B98"),
};
var builder = MauiApp.CreateBuilder();
```

`Colors.Red.ToSK()` (`SkiaPaints`) turns a MAUI `Color` into an `SKColor`, so the colors can come from the app's
resources. `SkiaTheme.HighContrastLight` and `HighContrastDark` are used instead while the system's increased contrast
setting is on; replace them too to keep your accent there.

The token names are Material's, not the names in the .NET MAUI template's `Colors.xaml`. A starting point, from how the
template's `Styles.xaml` uses its colors (light / dark):

| `SkiaTheme` token | What the backend draws with it | MAUI template color (light / dark) |
|---|---|---|
| `Primary` | Accent: a button's fill, focus ring, text selection, checked check box, radio button and switch, slider, progress, active tab, selected date | `Primary` / `PrimaryDark` |
| `OnPrimary` | Text and marks on `Primary` (a button's text, a check mark) | `White` / `PrimaryDarkText` |
| `PrimaryContainer` | Selection background (picker and menu rows, a list's selected item, the drawn flyout row) and hover | `Secondary` / `Tertiary` |
| `Background` | Window, navigation bar, top tabs | `White` / `OffBlack` |
| `Surface` | Raised surfaces: text fields, menus, dialogs, pickers, the bottom tab bar | `White` / `Gray900` |
| `SurfaceVariant` | Tracks (an unchecked switch, a slider's rail) | `Gray100` / `Gray600` |
| `OnSurface` | Text and icons | `Black` / `White` |
| `OnSurfaceMuted` | Placeholders, captions, disabled text | `Gray500` / `Gray400` |
| `Outline` | Borders of fields and menus, dividers | `Gray200` / `Gray500` |
| `Error` | A tab badge's default color | none: keep the default or use your own |
| `Scrim` | Shade behind dialogs and an open flyout | none: keep the default |

A control's own MAUI properties (`TextColor`, `BackgroundColor`, `Color`, `OnColor`, styles) still win over the tokens.
`CornerRadius`, `ControlHeight`, `FocusRingWidth`, `FontFamily`, `FontSize` and `DisabledOpacity` are tokens too, and
`FlyoutItem` (`SkiaFlyoutItemStyle`) styles the Shell flyout rows.

### Field frames

Text and picker fields draw their platform's native frame, from the theme's `Controls` (`SkiaControlStyle.EntryFrame`,
`EditorFrame`, `SearchBarFrame`, `PickerFrame`, each a `SkiaFieldFrameStyle`):

| Field | iOS / Mac Catalyst | Android | Desktop and web |
|---|---|---|---|
| Entry | UITextField's RoundedRect box (`RoundedRect`) | EditText underline (`Underline`) | Outlined box (`Outline`) |
| Editor | None: a UITextView has no border | EditText underline | Outlined box |
| SearchBar | UISearchBar: a 70 tall bar with a capsule field and a magnifying glass (`Filled`; a rounded grey field before iOS 26) | SearchView: magnifying glass, then an underline | Outlined box |
| Picker, DatePicker, TimePicker | RoundedRect box | EditText underline | Outlined box |

A frame style sets the frame (`Kind`: `None`, `Outline`, `RoundedRect`, `Underline`, `Filled`), its `Color`, `Width`,
`CornerRadius`, `Fill` and `Inset`, and where the text sits (`Padding`, `MinHeight`, the search glass's `IconCenter`).
To theme the frames away for the whole app, replace the themes' control styles with `WithoutFieldFrames()` (every
field keeps its text placement), or change one kind of field with `with`:

```csharp
SkiaTheme.Light = SkiaTheme.Light with { Controls = SkiaTheme.Light.Controls.WithoutFieldFrames() };
SkiaTheme.Dark = SkiaTheme.Dark with { Controls = SkiaTheme.Dark.Controls.WithoutFieldFrames() };
// HighContrastLight / HighContrastDark too, to keep it under the system's increased contrast setting.

// Or only the Entry, everywhere:
SkiaTheme.Light = SkiaTheme.Light with
{
    Controls = SkiaTheme.Light.Controls with { EntryFrame = SkiaFieldFrameStyle.None },
};
```

`SkiaViewProperties.ShowFrame="False"` (or `SkiaViewProperties.SetShowFrame(view, false)`) still bares a single field,
for one inside a container that draws its own border: no frame, no search glass and the field's own 12 x 8 padding.
The Impeller and Maui.Graphics backends have the same tokens (`ImpellerControlStyle` / `ImpellerFieldFrameStyle` /
`ImpellerViewProperties`, `MgControlStyle` / `MgFieldFrameStyle` / `MgViewProperties`).

## Control libraries with platform code: portable packages and stubs

A control library ships an assembly per platform (`lib/net11.0-ios`, `-android`, `-maccatalyst`...) written for MAUI's
native handlers, and usually a portable one (`lib/net11.0`) for unit tests and the like. The drawn backend can't use the
native one: its handlers create `UIView`s and Android views. The package's buildTransitive props hold a
`SkiaPortablePackage` list, and after restore a target swaps every listed package's platform assembly for the same
package's portable one (an assembly with no portable counterpart is dropped). MAUI itself and the Shiny libraries are
on the list; add other libraries in the app's project file:

```xml
<ItemGroup>
  <SkiaPortablePackage Include="Syncfusion.Maui.Toolkit" />
</ItemGroup>
```

The portable assembly builds and runs, but the parts the library meant to write per platform are often **stubs**
there: a method that throws `NotImplementedException`, or one that does nothing. The app starts and shows most of the
control, so the gap is found late. Typical stubs, with what they look like on screen:

| Stub | Result |
|---|---|
| The library's handlers (their constructor or `CreatePlatformView` throws) | The page fails to build. Register a handler of your own for those views (below). |
| Text measuring or drawing through the library's own helpers (throws) | No text, or the drawing stops at the first text it meets: no outline, no hint. It throws on every frame. |
| Native touch hooks (empty) | The control draws but doesn't react to touch: your handler has to feed it input. |
| Redraw requests sent to the native handler | The control doesn't redraw after a change: your handler has to call `Invalidate()`. |

How to find them:

- **Console**: what the backend catches it writes to stderr as `[maui-skia] <what> failed: <exception>`, e.g.
  `[maui-skia] IDrawable.Draw failed: System.NotImplementedException` for a drawable drawn by `SkiaDrawableView`
  (GraphicsView, or a handler of yours built on it). A stub that throws on every frame fills the log.
- **`SkiaDiagnostics.UnhandledException`**: the same exceptions as an event, to log or break on:
  `SkiaDiagnostics.UnhandledException += (_, e) => Debug.WriteLine(e.ExceptionObject);`
- An exception in a node's own `OnDraw` override is not caught by the backend: catch it there.
- Search the portable assembly (ILSpy, `dotnet-ildasm`) for `NotImplementedException` and for empty methods with
  `Native`, `Platform` or `Handler` in their name.

Adapters for particular libraries are not part of the backend; an app registers handlers for the views it uses.
A plan for integration packages shared by the drawn backends (asset swap audit, neutering a library's handler
registrations, placeholders, SkiaSharp canvases) is in [../plans/third-party-libraries.md](../plans/third-party-libraries.md).

## Writing a handler for a control that draws itself

A handler maps a MAUI view to a `SkiaView` node. For a control that draws through `IDrawable` (as many control
libraries' do), derive from `SkiaViewHandler<TView, SkiaDrawableView>`, set the node's `Drawable`, and register it
with a factory (no reflection: `AddHandler<T, THandler>()` doesn't build on this backend). Registered after the
library's own registration, it replaces the library's handler.

```csharp
builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<MyChart>(_ => new MyChartHandler()));
```

**Redraw**: `SkiaView.Invalidate()` asks for a frame and repaints the node (and its descendants) in it; there is no
need for a timer. Call it every time the control asks to be drawn again (its `InvalidateDrawable()`, a property change,
an animation step), on the UI thread. For an animation the control doesn't drive itself,
`SkiaView.RequestAnimationFrame(callback)` calls back once before the next frame with the frame time; call it again
from the callback to keep going. A node that isn't in a window yet ignores `Invalidate()`: it is painted when it's added.

**Input**: the rules the scene's input routing follows (`SkiaRoot`):

- **Hit testing**: a press goes to the deepest node under the pointer that takes input. A node with no background is
  passed through unless it sets `SkiaView.HandlesInput = true`, so a press on a control that draws itself on a
  transparent node goes to whatever is behind it (a scroll view). Set `HandlesInput` on the node.
- **Pressed bubbles up, then the pointer is captured**: `PointerPressed` is raised on the hit node, then on each
  ancestor in turn until a handler sets `e.Handled = true`. That node captures the pointer: it alone gets the
  `PointerMoved`, `PointerReleased` and `PointerCanceled` that follow. When no node sets `Handled`, the hit node itself
  captures it. So the hit node gets the release either way, but a node that handles input for its descendants (a
  container that hit-tests its own children) must set `Handled` on the press to get the release.
- **Ancestors don't see a handled press**: after `Handled`, the nodes above don't get `PointerPressed`. They see it
  first through `PreviewPointerPressed` (outermost first, before delivery), and a node that only watches can call
  `SkiaRoot.WatchPointerRelease(pointerId, node, callback)` to hear the release of a press it doesn't own. Controls
  nested in controls (a library's effect view in a segment in a segmented control) that each expect to see the touch,
  as their native recognizers would, need the handler to pass the events on to the controls above by itself.
- **Scroll views take drags**: on touch, a scroll view (and SwipeView, RefreshView, the flyout edge swipes) above the
  captured node takes the press over once it moves past the slop along an axis the scroll view can scroll: the captured node gets
  `PointerCanceled` and the scroll view the rest. No flag is needed for that.
- **`YieldsDragToAncestors`**: set it on a node that only taps, so an ancestor with a pan or swipe gesture recognizer
  (`TakesOverDescendantDrags`) can take a drag that starts on it, as a parent's pan recognizer does on UIKit. With it
  set, that nearest panning ancestor decides, and scroll views outside it are not asked; leave it off on a node that
  drags something itself.
- **Keep the nodes that stay**: removing a node from the tree, even to add it again at once or to move it to another
  index (`Insert` removes it first), clears the focus and the pointer capture it holds. When the control's children
  change, add and remove only the nodes that changed; don't rebuild the list, or a text field in the control loses its
  focus as soon as it gets it.

## Next

1. **iOS / Android**: done as a first pass (the asset swap, both hosts, both heads; iOS input exercised with
   XCUITest; see [ios-android.md](ios-android.md)). iOS text input is `UITextInput` (autocorrection, capitalization,
   dictation, marked text for CJK input methods). Multiple windows: iPad scenes and Android activities, one per MAUI window. Next there: the system selection UI
   (`UITextInteraction`).
2. **Linux** and **Windows**: hosts done ([linux.md](linux.md): GTK 4 + Ganesh GL, run in an Ubuntu container;
   [windows.md](windows.md): Win32 + Direct3D 12, cross-built and unit tested, **not yet run on Windows**). Next there:
   a Windows smoke test (checklist in windows.md), TSF instead of IMM32, WebView/media on Linux, Wayland and a real GPU.
3. **Accessibility**: bridges done for macOS, iOS ([accessibility.md](accessibility.md)), Android
   ([accessibility-android.md](accessibility-android.md)), Linux AT-SPI ([accessibility-linux.md](accessibility-linux.md))
   and the web; UI Automation on Windows built and unit tested ([windows.md](windows.md#accessibility-ui-automation));
   nesting and lists (containers, list/list item, position in set, CollectionView rows) on every bridge. Next: run UIA
   on Windows (Inspect, Narrator, FlaUI), custom actions, text on labels, character-level text on iOS; roadmap in
   [accessibility-plan.md](accessibility-plan.md).
4. **Media**: picture-in-picture on an iOS device (done on macOS), iOS camera on a device, a real-camera barcode
   pass on hardware ([plan](media-camera-plan.md)); the rest of the Shiny controls work in
   [shiny-controls-handlers-plan.md](shiny-controls-handlers-plan.md) (touch drags inside scrollers); ListView and TableView (MAUI's, still
   unsupported); cross-origin images without CORS headers on the web (an `<img>` overlay fallback or a proxy).
5. **Text**: HarfBuzz shaping and UAX #9 bidi done ([text.md](text.md)). Next: caret affinity at direction
   boundaries, an LRU for the web's fallback glyph cache, optional bundled emoji/CJK fallback fonts.
6. **Rendering**: dirty-region repaint done on macOS, iOS, Android, the web and Linux, and written for Windows
   (cross-built, not yet run there) ([rendering.md](rendering.md)); web AOT done (SkiaSharp.dll stays interpreted,
   everything else AOT-compiled: [web-aot.md](web-aot.md)). Next: run the Windows renderers' repaint on Windows with
   `SKIA_DEBUG_DAMAGE=verify`, upload only the damage on the Linux CPU path (GTK 4.16's `GdkMemoryTextureBuilder`),
   Graphite Metal on Apple, tests built on `Snapshot()`.

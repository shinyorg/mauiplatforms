# Platform.Maui.Skia: a MAUI backend drawn by Skia

Every MAUI window is **one GPU surface**; Skia draws the whole UI into it. Same pixels on every platform, one
token-driven theme (`SkiaTheme`), MAUI's own cross-platform layout.

| Project | What it is |
|---|---|
| `src/Platform.Maui.Skia` (`net11.0`) | The core: scene tree (`SkiaView`, `SkiaRoot`), input routing and focus, text layout, drawn controls, handlers, dialogs |
| `src/Platform.Maui.Skia.MacOS` (`net11.0-macos`) | AppKit host: `NSWindow` + `MTKView`, Skia Ganesh on Metal, `NSTextInputClient` for the input method |
| `src/Platform.Maui.Skia.Web` (`net11.0-browser`) | Browser host: one `<canvas>`, Skia **Graphite on WebGPU** (Dawn's emdawnwebgpu), falling back to WebGL2, then the CPU |
| `samples/SampleSkia` | One shared gallery (`SampleSkia.Shared`) with a macOS head and a web head |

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
- **Text** (`Text/TextLayout.cs`): per-character font fallback, word/character wrapping, MaxLines, head/middle/tail
  truncation, alignment, line height, caret and hit testing. No shaping yet (HarfBuzz is the next step for ligatures
  and complex scripts; bidi text draws in logical order).
- `SkiaRoot.Snapshot()` renders any window to a CPU bitmap: the scene doesn't depend on its host's GPU surface.

## Running the samples

macOS:

```bash
dotnet build samples/SampleSkia/SampleSkia.MacOS
open "samples/SampleSkia/SampleSkia.MacOS/bin/Debug/net11.0-macos/osx-arm64/MAUI Skia.app"
# SKIA_SNAPSHOT=/tmp/shot.png on the executable writes the first window to a PNG.
```

Web (needs the `wasm-tools` workload; Skia's native code links into `dotnet.native.wasm`):

```bash
dotnet publish samples/SampleSkia/SampleSkia.Web -c Debug -p:PublishTrimmed=false -o /tmp/skia-web
cd /tmp/skia-web/wwwroot && python3 -m http.server 5319
```

The browser console logs which backend draws (`[maui-skia] Drawing with WebGpu.`). (`dotnet run`'s WebAssembly
dev server served empty responses with this SDK build, hence publishing.)

## Milestone 1: done

Application, Window (title, modals), ContentPage, Page, ContentView/TemplatedView, every Layout, Border/Frame,
ScrollView (wheel, touch drag with momentum, draggable overlay bars, ScrollTo), Label (spans, decorations, HTML
stripped to text), Button (image, stroke, corner radius), Entry/Editor/SearchBar (selection, word/line navigation,
clipboard, undo/redo, IME composition, password, max length), Image (file, URI, stream, font glyph), CheckBox,
Switch, Slider, ProgressBar, ActivityIndicator, BoxView and all Shapes, GraphicsView (with interactions),
NavigationPage (drawn bar, back, slide-in), gesture recognizers (tap, pan, swipe, pointer), DisplayAlert /
ActionSheet / Prompt as drawn dialogs, light/dark theme following the system and `UserAppTheme`, focus rings for
keyboard navigation.

## Next

1. **iOS / Android spike**: MAUI ships native `net11.0-ios`/`-android` assemblies; the drawn backend needs its
   platform-agnostic `net11.0` Core and Controls instead (swap the reference assets after restore). This decides the
   shape of those hosts, so it comes first. Then iOS (`CAMetalLayer`, `UITextInput`) and Android (Vulkan/GL
   `SurfaceView`, `InputConnection`).
2. **Linux** (GTK4 or SDL window, Vulkan/GL) and **Windows** (Win32 + D3D/ANGLE, TSF for the input method).
3. **Accessibility bridges**: `SkiaSemantics` is populated by the handlers; each host needs to project the tree
   (NSAccessibility, UIAccessibility, AccessibilityNodeProvider, AT-SPI, UIA, an ARIA DOM layer on the web).
4. **Controls still placeholders**: CollectionView (virtualized), Picker/DatePicker/TimePicker (drawn popups),
   RadioButton, Stepper, ImageButton, Shell, TabbedPage, FlyoutPage, RefreshView, SwipeView, CarouselView; WebView
   needs a native overlay.
5. **Text**: HarfBuzz shaping and bidi; bundled emoji/CJK fallback fonts for the browser (it has no system fonts, so
   those currently draw as boxes there).
6. **Rendering**: dirty-region repaint (today every frame redraws the window), Graphite Metal on Apple, tests built
   on `Snapshot()`.

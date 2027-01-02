# Platform.Maui.Drawn: controls written once for every drawn backend

A layer for controls the drawn backends (Skia, Impeller, Maui.Graphics) don't support out of the box. The code is
written once and runs on all three, and also on stock .NET MAUI. It is **not** part of the backends: each backend gets
a small adapter project, and the backends themselves are unchanged.

| Project | What it is |
|---|---|
| `src/Platform.Maui.Drawn` | The contract, portable `net11.0`, depends only on MAUI: `DrawnView`, `DrawnRenderer`, `DrawnDecorator`, input and semantics types, `IDrawnHost`, `IDrawnPlatform`, registration. |
| `src/Platform.Maui.Drawn.Skia` / `.Impeller` / `.Graphics` | The adapters: one handler that hosts any renderer in a node of the backend's tree, one decorated content view handler, the backend's `IDrawnPlatform`, and `UseDrawnSkia()` / `UseDrawnImpeller()` / `UseDrawnGraphics()`. These are the only files in the layer that name backend types. |
| `src/Shiny.Maui.Controls.Drawn` | The Shiny controls the backends lacked, written once on the layer (see below). |

`Platform.Maui.Drawn` and the three adapters are NuGet packages with their own version (`DrawnNextVersion`), published
by a `drawn-vX.Y.Z` tag (the `drawn-release` job, `drawn.slnf`). Each adapter depends on its backend's newest released
version, so tag the backends first. `Shiny.Maui.Controls.Drawn`, `.Camera.Drawn` and `.MediaElement.Drawn` are released
with the repo's other `Shiny.Maui.Controls.*` packages by a `controls-vX.Y.Z` tag (`controls.slnf`), after the drawn
release they depend on. `Shiny.Maui.Controls.Drawn` reaches into
Shiny.Maui.Controls with UnsafeAccessors: it is built against `ShinyControlsVersion`, so check it when that moves.
Every project imports `NoReflection.props`.

## Writing a control

Three kinds, depending on whether you own the view type:

| You have | Use | Registered with |
|---|---|---|
| A new control | Subclass `DrawnView`. Override `OnDraw(ICanvas, RectF)` and whatever input you need. | `UseDrawnSkia()` (or another backend's adapter) is enough. |
| Someone else's view type with no handler on the drawn backends | A `DrawnRenderer`: layout, drawing, input, focus and semantics, and optionally MAUI views as content (`SetContent`). | `builder.AddDrawnRenderer<TView>(() => new MyRenderer())` |
| Someone else's content view that the backend already draws, but which needs extra drawing (a backdrop blur, an overlay) | A `DrawnDecorator`: `DrawBackdrop`, `Draw` (over the background, under the content), `DrawOverlay`. | `builder.AddDrawnDecorator<TView>(() => new MyDecorator())` |

All drawing goes through Microsoft.Maui.Graphics' `ICanvas`, which all three backends already implement for
`GraphicsView`. For what `ICanvas` can't express, a decorator or renderer sets `ReadsBackdrop` and draws through
`IDrawnBackdrop` (currently a rounded, clipped Gaussian blur of what lies beneath).

```csharp
public class Knob : DrawnView
{
    public Knob() { IsFocusable = true; Cursor = DrawnCursor.Hand; SemanticRole = DrawnSemanticRole.Slider; }

    protected override void OnDraw(ICanvas canvas, RectF bounds) { /* Maui.Graphics drawing */ }
    protected override void OnPointerMoved(DrawnPointerEventArgs e) { /* e.Position is in the control's coordinates */ }
    protected override void OnKeyDown(DrawnKeyEventArgs e) { /* while the control has the focus */ }
    protected override bool OnSemanticAction(DrawnSemanticAction action) { /* screen reader increment / decrement */ }
}

builder.UseMauiAppSkia<App>().UseDrawnSkia();   // or UseDrawnImpeller(), UseDrawnGraphics(), UseDrawnNative()
```

The gallery's **Graphics → Drawn Control** page (`samples/SampleGallery/Pages/Gallery/DrawnControlPage.cs`, `DrawnKnob`)
is a complete example: drag, wheel, arrow keys, Home and End, focus glow animated with `RequestAnimationFrame`, a cursor,
and screen reader value and actions.

### What a control gets

- **Every drawn backend**: drawing, measure and arrange, pointer press, move, release, cancel, enter, exit and wheel
  (with device, buttons, modifiers and click count), keys, text input, focus, cursor, semantic role, value, checked
  state and actions, animation frames, and the window's pixel density. The backend's own view mapper still applies the
  view's common properties to the node: background, opacity, transforms, clip, shadow, visibility, gesture recognizers
  and the semantic description.
- **Stock .NET MAUI** (`UseDrawnNative()`, `DrawnView` only): the control is hosted in the platform's GraphicsView, so
  it gets drawing, press, drag, release and hover from `IGraphicsView`'s interactions, and animation frames from a
  dispatcher timer. Keyboard, focus and semantics are left to the platform's GraphicsView. Renderers and decorators for
  other view types aren't used there, because those views keep their native handlers.

### Backend-wide hooks: `IDrawnPlatform`

`DrawnPlatform.Current` is the app's backend: its name, `IsApple`, `PreviewKey` (every window's keys before the focused
control sees them), `SetFieldFrame` (shows or hides the backend's frame around an Entry or Editor), and
`SetScrollMouseDrag` (lets a mouse drag a ScrollView).

### Rules

- A view gets the last registration whose type it is. Register a base type before its subclasses. Lookups use type
  tests, never reflection.
- An exception a control throws while drawing, measuring or handling input is reported to `DrawnDiagnostics.Unhandled`
  (and traced). It does not fail the frame.
- Property changes reach `OnPropertyChanged(name)` after the backend has applied its own mapping. Its default repaints.

## Shiny controls on the layer

`Shiny.Maui.Controls.Drawn` (`UseShinyControlsDrawn()`) replaced three copies of the same code, one each in
`Shiny.Maui.Controls.{Skia,Impeller,Graphics}[.Handlers]`:

| Control | Kind |
|---|---|
| StaggeredGrid, VirtualizedGrid, CarouselGallery | `ProxyRenderer<TView>`: a `DrawnRenderer` whose content is MAUI views the backends already draw (the old `*ProxyViewHandler`) |
| FrostedGlassView | `FrostedGlassDecorator`: backdrop blur under the ContentView |
| Gantt bar drags | Appended to .NET MAUI's own `ViewHandler.ViewMapper`, which every backend chains |
| Chat composer's borderless editor | Appended to MAUI's `EditorHandler.Mapper`, which every backend chains, plus `SetFieldFrame` |
| Borderless text fields | `BorderlessEntryPolish` hook, plus `SetFieldFrame` |
| Keyboard shortcuts key source | `IDrawnPlatform.PreviewKey` |

An app calls its backend's adapter and `UseShinyControlsDrawn()` (`UseDrawnSkia().UseShinyControlsDrawn()`); there are
no per-backend Shiny controls libraries. `Shiny.Maui.Controls.Drawn` also targets `net11.0-browser`, where
`UseShinyControlsDrawn()` adds the window file drop (`Browser/`, `wwwroot/shiny-controls-web.js`). The Skia-only Office
and Spreadsheet keyboard handlers and the browser's Office File menu are in `Shiny.Maui.Controls.Office.Skia`
(`UseShinyOfficeSkia()`), because those controls are drawn with SkiaSharp itself.

### CameraView, MediaElement and VideoText

`Shiny.Maui.Controls.Camera.Drawn` (`UseShinyCameraDrawn()`) and `Shiny.Maui.Controls.MediaElement.Drawn`
(`UseShinyMediaElementDrawn()`) are also written once for every drawn backend, on these pieces of the drawn layer:

| Piece | What it is |
|---|---|
| `IDrawnPlatform.Media` (`IDrawnMediaPlatform`) | The host's players and cameras, wrapped by each adapter over its backend's `I<Backend>MediaPlatform`; `ApplyColorMatrix` bakes a colour matrix into a JPEG with the backend's codec |
| `DrawnVideoView` | A view drawing an `IDrawnVideoSource` (a player's or camera session's frames): aspect, mirror, colour matrix, and a mask (`Inside`: the video only where `DrawMask` draws, `KnockOut`: a `MaskColor` sheet with the mask cut out of it), which is how VideoText puts video inside its letters |
| `DrawnViewHandler<TView>` | A handler of the app's own whose node the adapter builds (`IDrawnHandlerFactory.CreateHandlerBridge`), drawing a `DrawnRenderer`. For views that look for an interface on their handler: CameraView finds its `ICameraViewController` there, so a renderer registered for it would be replaced |
| `IDrawnHost.FullScreenWindow` | The window's fullscreen, where the host has one (macOS, iOS, the browser): MediaElement's fullscreen page makes the window fullscreen too |

The backends find a child's node from its handler's `PlatformView` as well as from their own handler type, and
`<Backend>ViewHandler.ConnectNode(view, node)` gives a node made outside a backend handler its view, focus and
gestures; that's what the bridges use.

## Browser Back on the web heads

On Skia, Impeller and Maui.Graphics in the browser, the browser's Back button (and the back gesture of mobile
browsers) steps back through the app the way Android's Back button does on the drawn Android hosts. Escape goes to the
window first, which closes an open popup, picker or flyout. Otherwise `Window.BackButtonClicked` runs: the top modal pops,
NavigationPage and Shell pop, and a page's `OnBackButtonPressed` override gets it first. On the root page, Back leaves
the site as usual.

The page keeps one history entry for each step Back can take: pushed pages, modals and an open popover flyout. The
host checks that count after every frame (`src/Shared/Web/DrawnBrowserHistory.cs`, compiled into each web head, and the
`history*` functions of its module). In-app back, such as the navigation bar's back button or `PopAsync`, removes the
matching entries. **Forward is ignored.** It lands on an entry deeper than the app, and the page steps straight back.
To leave browser history to the app, override `HandlesBrowserBack` to return false on `WebSkiaApplication`,
`WebImpellerApplication` or `WebMgApplication`.

Entries are added as the app navigates, normally right after a tap. Chrome skips entries that a page adds without user
activation. So if an app pushes pages on its own, without a tap, Back may skip over them.

## Verifying

```bash
dotnet publish samples/SampleSkia/SampleSkia -f net11.0-browser -c Release -p:RunAOTCompilation=false -o artifacts/skia-web
node tests/browser/drawn-controls.mjs artifacts/skia-web/wwwroot /tmp/drawn-shots
node tests/browser/drawn-back.mjs artifacts/skia-web/wwwroot
```

`drawn-back.mjs` pushes pages on the gallery's Navigation page with real clicks. It then uses the browser's own Back and
Forward (`Page.navigateToHistoryEntry`) and checks the page shown and the history entry after each step: Back pops,
Forward is ignored, an in-app pop removes the entry, and two quick Backs pop two pages. Without Google Chrome installed,
point `CHROME` at Playwright's `chrome-headless-shell`.

The test runs in headless Chrome. It drags the knob, scrolls over it, and sends Home, ArrowUp and End. It checks the
values the page logs and that the knob holds the focus, then opens the Frosted Glass, Staggered Grid, Carousel Gallery,
Virtualized Grid and Gantt pages and saves screenshots of each. On the Skia and Maui.Graphics web heads it finds the
knob through the semantic DOM. The Impeller web head has no semantic DOM, so pass `KNOB_X` and `KNOB_Y` (the gallery
layout is the same on every head).

## DevFlow

`Platform.Maui.Drawn.DevFlow` lets [MAUI DevFlow](https://github.com/dotnet/maui-labs) drive apps on every drawn
backend: the tree, screenshots, taps, gestures and scrolling, all sent into the drawn scene. The galleries' Debug
builds include it. See [devflow.md](devflow.md).

## Next

- More `IDrawnBackdrop` effects as controls need them (saturation, a generic image filter), and raster images drawn by
  the control (`ICanvas.DrawImage` works today through each backend's `IImage`).
- Hosting several MAUI views in one renderer (today it hosts one content view; compose with a layout).
- The rest of the triplicated Shiny integrations: `Shiny.Maui.Controls.Camera.*` and `.MediaElement.*` still come in
  three copies, because their video and camera frames are backend textures. They need an `IDrawnVideoSurface`-style
  contract first.
- The third-party library integrations in [../plans/third-party-libraries.md](../plans/third-party-libraries.md) can
  be built on this contract (their section 1.2).

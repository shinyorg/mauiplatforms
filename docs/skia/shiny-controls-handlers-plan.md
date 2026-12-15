# Shiny controls on the Skia backend: handlers, and what is left

The Shiny Controls tab of the Skia gallery runs on the published `net11.0` Shiny packages. Almost every Shiny control is
composed from MAUI views (layouts, Border, Label, GraphicsView, SKCanvasView, gestures), which the backend already
draws. What the backend adds:

| Piece | Where | How |
|---|---|---|
| Keyboard shortcuts (`KeyboardShortcuts.Shortcuts`, the Keyboard Shortcuts page, Ribbon/editor accelerators) | `Shiny.Maui.Controls.Drawn/DrawnKeyboardShortcuts.cs` | Feeds every window's keys from `SkiaRoot.PreviewKeyDown/Up` to `KeyboardShortcutManager.Process` (`UnsafeAccessor`). |
| Borderless text fields (TextEntry, TagEntry, AutoComplete, TableView EntryCell, quick-entry box) | `Shiny.Maui.Controls.Drawn/BorderlessFields.cs` | Sets the package's `BorderlessEntryPolish.Handler` hook (`UnsafeAccessor`) and turns the drawn field frame off. |
| Window file drop (File Drop page) | `Shiny.Maui.Controls.Drawn/Browser/BrowserFileDropService.cs` | `IFileDropService` over the document's drag events. |
| Office File menu (open, save, export, print, recent files) | `Shiny.Maui.Controls.Office.Skia/Browser/BrowserOfficeDocumentStore.cs` | `IOfficeDocumentStore` over the browser's file dialogs and downloads. |
| Pinch, drag and drop (Zoom & Pan, Image Viewer, Kanban, TableView drag sort) | `Platform.Maui.Skia/Platform/SkiaGestureManager.cs`, `SkiaDragDrop.cs` | Backend support for MAUI's `PinchGestureRecognizer`, `DragGestureRecognizer` and `DropGestureRecognizer`. |
| The handlers below | `Shiny.Maui.Controls.Drawn`; the Office and Spreadsheet keyboard in `Shiny.Maui.Controls.Office.Skia` | `UseShinyControlsDrawn()` and `UseShinyOfficeSkia()`. |

> **2026-12-14:** everything below except the Office and Spreadsheet keyboard moved to `Shiny.Maui.Controls.Drawn`,
> written once on the drawn controls layer for Skia, Impeller and Maui.Graphics. See [../drawn/readme.md](../drawn/readme.md).
> The file names below are the old Skia ones.

## Done: `Shiny.Maui.Controls.Skia.Handlers`

A portable `net11.0` project (not packed), referenced by `SampleSkia.Shared`, so the web, macOS, iOS and Android heads
all use it. The iOS, Android and macOS hosts swap Shiny's packages to their portable `net11.0` builds
(`SkiaPortablePackage`), which are the assemblies its `UnsafeAccessor`s bind to; it adds no package to those lists.

| Control | Files | What it does |
|---|---|---|
| StaggeredGrid, VirtualizedGrid, CarouselGallery | `Collections/SkiaProxyViewHandler.cs`, `Skia{StaggeredGrid,VirtualizedGrid,CarouselGallery}Handler.cs`, `CollectionAccess.cs` | Ports of the DOM web backend's proxy handlers: a waterfall layout in a ScrollView (tap selects, scrolling past 80% raises LoadMoreRequested), the backend's virtualizing CollectionView with a grid layout (groups and headers, cell padding, load-more button or threshold), a horizontal ScrollView that scales items by distance from the centre and snaps (mouse drag, wheel and touch). The proxy is a *logical* child of the control, so a grid that starts hidden (the Virtualized Grid page's Grouped and Load More modes) shows its items once visible. |
| Document, Slide and Notebook editors | `Office/OfficeKeyRouter.cs`, `OfficeKeyTarget.cs`, `OfficeKey.cs`, `SkiaOfficeTextInputHandler.cs` | The hidden `OfficeTextInput`'s node `KeyDown` (before the field's own handling) routes Backspace/Delete in the empty field, arrows, Home/End, Tab, Escape, Ctrl/⌘ shortcuts, Word's and PowerPoint's shortcut tables to the editor view. Enter stays with the field (Completed, a new paragraph), so does Ctrl/⌘+V. |
| Spreadsheet grid | `Office/SkiaOfficeCanvasViewHandler.cs` | An SKCanvasView inside a `SpreadsheetView` is focusable (a press focuses it, and so does the sheet's own `canvas.Focus()` after an edit) and sends its keys to `SpreadsheetView.HandleKey` with `SheetKeyModifiers`; Ctrl+Alt without ⌘ (AltGr) is a character. |
| FrostedGlassView | `SkiaFrostedGlassHandler.cs` | Its node blurs what the window has drawn beneath it (`SaveLayer` with a blur `Backdrop`, clamped edges, clipped to the corner radius) before the control's tint and content. The layer uses the canvas's current matrix and clip, so it follows scrolling, transforms and every ancestor clip; the radius converts as Android's RenderEffect does. |
| Chat composer (`BorderlessEditor`) | `SkiaBorderlessEditors.cs` | An `EditorHandler` mapper append: the Editor sitting directly in a `ChatEntryView`'s private `composerGrid` (`UnsafeAccessor`, typed `Grid`) draws without the field frame. |
| Gantt bar drags | `SkiaGanttTimeline.cs` | The Gantt's timeline is a GraphicsView whose parent grid carries the PointerGesture/Pan recognizers. The backend's GraphicsView took every press for its interaction events, so no bar moved; a `GraphicsViewHandler` mapper append makes a GraphicsView inside a `GanttView` (whose parent has recognizers) input-transparent. |

Verified on the web head (trimmed Release, WebGPU, real pointer and keyboard events in Chromium) and on the macOS head
(`SKIA_TOUR`, window shots). With a mouse, Kanban cards, Gantt bars and Scheduler agenda events drag.

Known limits of the ports (as on the DOM backend): StaggeredGrid realizes every item (no virtualization);
CarouselGallery's `IsInfinite` is not supported (the row ends at the last item).

## Left to do

### 1. Touch drags inside scrollers: Kanban, Gantt, Scheduler agenda (needs a Shiny.Maui.Controls change)

DataGrid headers are no longer on this list: a drag that starts on a header's title is taken over by the header's pan
ahead of the horizontal scroller (section 2). A drag that starts on the header's bare padding (the pan view itself) still
goes to the scroller on touch, like the controls below.

With touch (iOS and Android heads, touch screens on the web) a Kanban card, a Gantt bar or an agenda event drag is taken
over by the enclosing ScrollView once the finger passes the scroll slop: the backend's scroll views intercept touch drags
(mouse drags never scroll, which is why the mouse works). The controls already know when to hold the scroller off:
they call `DragTouchHook.LockScroller(true/false)`, but in the `net11.0` build that and the hook's touch-down are empty
partial methods, so nothing reaches the backend. A backend-side workaround would have to guess, per control, which
presses lock (Kanban locks on touch-down, Gantt when its pan starts, the agenda once a drag arms), and the only way to
lock a scroll view today is to change its orientation, which resets its offset: not robust, so not done.

**Upstream patch (Shiny.Maui.Controls)**: a new file `src/Shiny.Maui.Controls/Infrastructure/DragTouchHook.Portable.cs`
implementing the partial methods for the plain `net11.0` build, with a backend hook in the style of
`BorderlessEntryPolish.Handler` and `KeyboardShortcutManager.PlatformAttach`:

```csharp
#if !ANDROID && !IOS && !MACCATALYST && !WINDOWS
using Microsoft.Maui.Controls;

namespace Shiny.Maui.Controls.Infrastructure;

// The plain net11.0 build, which drawn and DOM backends (Platform.Maui.Skia, Platform.Maui.Web) run. The touch-down
// comes from a PointerGestureRecognizer, which every backend raises; the scroller lock goes to the backend through
// ScrollLock (the native builds lock their own scrollers in DragTouchHook.Android.cs / DragTouchHook.iOS.cs).
sealed partial class DragTouchHook
{
    /// <summary>
    /// Set by a backend that can hold its scroll views off a gesture in flight: called with the hook's view and
    /// whether to lock. Null on hosts whose scrollers don't fight the child for the gesture.
    /// </summary>
    internal static Action<View, bool>? ScrollLock { get; set; }

    PointerGestureRecognizer? pointer;
    bool locked;

    partial void AttachPlatform()
    {
        if (this.pointer is not null)
            return;

        this.pointer = new PointerGestureRecognizer();
        this.pointer.PointerPressed += (_, _) => this.Pressed?.Invoke();
        this.pointer.PointerReleased += (_, _) => this.Released?.Invoke();
        this.view.GestureRecognizers.Add(this.pointer);
    }

    partial void SetPlatformScrollLock(bool locked)
    {
        if (this.locked == locked)
            return;

        this.locked = locked;
        ScrollLock?.Invoke(this.view, locked);
    }
}
#endif
```

**Then, in this repo**:

- `SkiaScrollView` (core): a per-press hold, cleared when the next press starts, so a lock that never sees its release
  can't leave a scroller stuck:

  ```csharp
  bool _dragHeld;

  /// <summary>Keeps the press in flight from turning into a scroll (a child is dragging something).</summary>
  public void HoldDrag(bool held) => _dragHeld = held;

  // OnPreviewPointerPressed: _dragHeld = false;   OnInterceptPointerMoved: if (_dragHeld) return false;
  ```

- `Shiny.Maui.Controls.Skia.Handlers`: fill the hook from `UseShinyControlsSkiaHandlers()`:

  ```csharp
  const string HookType = "Shiny.Maui.Controls.Infrastructure.DragTouchHook, Shiny.Maui.Controls";

  SetScrollLock(null, static (view, locked) =>
  {
      var node = view.Handler?.PlatformView as SkiaView;
      foreach (var scroll in Ancestors(node).OfType<SkiaScrollView>())
          scroll.HoldDrag(locked);
  });

  [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "set_ScrollLock")]
  static extern void SetScrollLock([UnsafeAccessorType(HookType)] object? hook, Action<View, bool>? value);
  ```

The same hook serves the DOM web backend (its scroll containers can stop a touch-action pan the same way).

### 2. DataGrid drag-and-drop column reordering: done (backend gesture arbitration)

The header cell is a Grid carrying the reorder PanGestureRecognizer; inside it the header content carries the sort
TapGestureRecognizer. The innermost claimant used to own the press, so the tap's view captured it and the parent's pan
never saw the movement. The backend now arbitrates as UIKit and WinUI do: a view whose only press recognizers are taps
yields its press to the nearest ancestor that pans or swipes once the pointer moves past the pan slop (6 units).

How it works (`SkiaRoot.FindInterceptor`, `SkiaGestureManager`, public hooks on `SkiaView`):

- `SkiaGestureManager` marks its node `YieldsDragToAncestors` (tap recognizers, and no pan, swipe, pinch or drag) and
  `TakesOverDescendantDrags` (a pan or swipe recognizer).
- An ancestor's manager notes every press below it from `SkiaView.PreviewPointerPressed`. While a yielding capture
  holds a press, the root raises `SkiaView.InterceptPointerMoved` on the arbiter; past the slop the manager sets
  Handled, the descendant gets PointerCanceled (its tap doesn't fire), and the pan starts from the original press
  position (TotalX/TotalY include the slop), or the swipe fires on release.

Precedence, on each move of a held press that no one has intercepted yet:

1. If the capture yields, its nearest enabled `TakesOverDescendantDrags` ancestor is the press's arbiter.
2. Built-in interceptors (scroll views, SwipeView, RefreshView, CarouselView, the Shell/FlyoutPage edge swipes) between
   the press and the arbiter are asked first, outermost first: a scroller or SwipeView nearer the press keeps its drag
   (a touch drag on a tappable row in a list inside a pan view still scrolls the list).
3. Then the arbiter: its own built-in interception, then its gesture manager.
4. Interceptors outside the arbiter are not asked: a pan nearer the press wins over an outer scroll view (the DataGrid
   header inside its horizontal ScrollView reorders by touch; UIKit's nearest-recognizer behaviour).
5. With no arbiter (the capture isn't tap-only: a Button, a Slider, a drag source, a view that pans itself) nothing
   changed: every ancestor is asked, outermost first, as before. In particular a view with its own pan inside a scroll
   view is still taken over by the scroller on touch (section 1).

Drag sources (DragGestureRecognizer) never yield, so Kanban cards and TableView drag sort keep their own press; pinch
views don't either. Effects elsewhere, matching UIKit: a drag that starts on a tappable child of a panning view now pans
it (Cover Flow covers, Tree View expanders, a FloatingPanel's tappable content with the mouse).

Verified: macOS head with real mouse events (CGEvent) on the DataGrid (reorder by dragging a header's title, sort by
tapping it), and the Android emulator by touch (`adb shell input swipe` reorders a header across the horizontal
scroller; a tap sorts; a horizontal swipe on tappable rows still scrolls). Gesture pages passed on macOS: Refresh &
Swipe (SwipeView, swipe-in-pan, swipe gesture), Collection View row taps, Carousel drag, Kanban, Gantt bar drag and row
collapse, TableView drag sort, Tree View, Cover Flow, Floating Panel; `SKIA_TOUR` clean.

### 3. Later (optional): drawn virtualizing handlers

Handlers that reuse the backend's `ItemsEngine` (template pools, recycling) with a waterfall arrangement, for very long
StaggeredGrids. 3–4 days.

## Not handler work (for the record)

- **Cross-origin images without CORS headers** (the Avatar page's pravatar.cc pictures): a drawn backend has to read
  the pixels, which browsers forbid for such images; the DOM backend shows them through `<img>`. Options: an `<img>`
  overlay fallback through the backend's native-view mechanism, or a CORS proxy. Tracked in the readme.
- **Font Picker** draws every face in the same font: browsers expose no system fonts to Skia. Expected on the web.
- **Chat bubble text contrast** in dark mode and **Mermaid edge routing** (a skip edge drawn as a triangle) look the
  same on the DOM backend: they come from the sample's colours and the Mermaid control, not the Skia backend.
- The DOM backend's `ProxyViewHandler` (Shiny.Maui.Controls.Web) still only sets the proxy's `Parent`, so a
  VirtualizedGrid that starts hidden stays empty there; the Skia port adds the proxy as a logical child instead.

### Backend fixes made during the first pass

- GraphicsView transforms: Microsoft.Maui.Graphics' `SkiaCanvas.ConcatenateTransform` uses an `SKMatrix` API that
  SkiaSharp 4 rejects, so every rotated/scaled drawable failed (gauge needles, Shiny's SVG renderer); the backend's
  `SkiaGraphicsCanvas` concatenates the matrix itself.
- `IImageLoadingService` registered (Skia-decoded `IImage`s), so the Image Editor shows its picture.
- Keyboard shortcuts: physical key codes (`KeyboardEvent.code`) now travel with key events; the shortcut hook returns a
  real attachment.
- Borderless entries: the package hands over the platform view itself, which the hook now accepts.
- Pinch and drag recognizers no longer swallow a press on nodes that handle the pointer themselves (the Office document
  canvas has a pinch recognizer; clicks to place the caret were lost).
- Triple-click selects the field's line (pointer jitter after a click no longer collapses a word or line selection).
- Shell: choosing a flyout item that leaves the Shell no longer throws after the handler disconnects.
- `SkiaRoot.AddUnderlay` / `RemoveUnderlay`: an app-wide backdrop beneath the content (the Animated Backgrounds page's
  app background), mirroring the DOM backend's `WebWindow.AddUnderlay`.

## Out of scope here

CameraView, MediaElement and VideoText: see [media-camera-plan.md](media-camera-plan.md).

# Shiny controls on the Skia backend: the parts that need handlers

The Shiny Controls tab of the Skia gallery runs on the published `net11.0` Shiny packages with **no custom handlers**:
almost every Shiny control is composed from MAUI views (layouts, Border, Label, GraphicsView, SKCanvasView, gestures),
which the backend already draws. What the backend adds without handlers:

| Piece | Where | How |
|---|---|---|
| Keyboard shortcuts (`KeyboardShortcuts.Shortcuts`, the Keyboard Shortcuts page, Ribbon/editor accelerators) | `Shiny.Maui.Controls.Skia/SkiaKeyboardShortcuts.cs` | Feeds every window's keys from `SkiaRoot.PreviewKeyDown/Up` to `KeyboardShortcutManager.Process` (`UnsafeAccessor`). |
| Borderless text fields (TextEntry, TagEntry, AutoComplete, TableView EntryCell, chat and quick-entry boxes) | `Shiny.Maui.Controls.Skia/SkiaBorderlessFields.cs` | Sets the package's `BorderlessEntryPolish.Handler` hook (`UnsafeAccessor`) and turns the drawn field frame off. |
| Window file drop (File Drop page) | `Shiny.Maui.Controls.Skia.Web/SkiaWebFileDropService.cs` | `IFileDropService` over the document's drag events. |
| Office File menu (open, save, export, print, recent files) | `Shiny.Maui.Controls.Skia.Web/SkiaWebOfficeDocumentStore.cs` | `IOfficeDocumentStore` over the browser's file dialogs and downloads. |
| Pinch, drag and drop (Zoom & Pan, Image Viewer, Kanban, TableView drag sort) | `Platform.Maui.Skia/Platform/SkiaGestureManager.cs`, `SkiaDragDrop.cs` | Backend support for MAUI's `PinchGestureRecognizer`, `DragGestureRecognizer` and `DropGestureRecognizer`. |

Everything below needs a handler (a new one, or a subclass of a backend handler) and is planned, not built.

## 1. StaggeredGrid, VirtualizedGrid, CarouselGallery

**Today:** the package only ships native handlers (RecyclerView, UICollectionView, ItemsRepeater). `UseShinyControlsSkia()`
maps the three to the backend's "not supported yet" placeholder so their pages open instead of failing to resolve a
handler.

**Plan (recommended): proxy handlers, as the DOM web backend does.** `Shiny.Maui.Controls.Web` already draws them with a
tree of ordinary MAUI views (`ProxyViewHandler<TView>`: a ScrollView over a waterfall layout, a CollectionView with
group headers and load-more, a paging CarouselView). The logic is platform-independent; only the base class changes.

- `SkiaProxyViewHandler<TView> : SkiaViewHandler<TView, SkiaView>`: creates the proxy view, parents it to the control
  (so it inherits resources and styles), inserts its node, measures/arranges it as the control's content.
- `SkiaStaggeredGridHandler`, `SkiaVirtualizedGridHandler`, `SkiaCarouselGalleryHandler`: the web handlers with
  `WebElementHandler.ViewMapper` → `SkiaViewHandler.ViewMapper` and `WebElement` → `SkiaView` (a mechanical port; it
  was prototyped and compiled during this work, then removed to keep the tab handler-free).
- `CollectionAccess`: the package's internal item/selection/event members (`CreateItemView`, `GetItemsList`,
  `RaiseItemSelected`, `RaiseLoadMoreRequested`, ...) through `UnsafeAccessor`, exactly as the web version.

Effort: about a day including testing on the three pages. Risk: StaggeredGrid realizes every item (no virtualization),
as on the web.

**Later (optional): drawn virtualizing handlers** that reuse the backend's `ItemsEngine` (template pools, recycling)
with a waterfall arrangement, for very long lists. 3–4 days.

## 2. Office editors' keyboard (Document, Slide and Notebook editors)

**Today:** the editors draw, select with the pointer and take typed text through their hidden `OfficeTextInput`. Keys a
text field can't turn into text don't reach them: Backspace/Delete in the (always empty) hidden field, arrows,
Home/End, Tab, Escape, and the Ctrl/⌘ shortcuts (bold, undo, select all, Word's and PowerPoint's shortcut tables).
So text can be typed but not deleted or navigated from the keyboard.

**Plan:** a handler for `OfficeTextInput` (subclass of the backend's `EntryHandler`) that subscribes to its node's
`KeyDown` (which fires before the field's own key handling) and, while the field is empty, routes keys to the editor:
the port of `Shiny.Maui.Controls.Office.Web`'s `OfficeKeyRouter` / `OfficeKeyTarget` with `WebKeyEvent` replaced by
`SkiaKeyEventArgs` (the backend's hosts already use DOM key names on every platform). Enter stays with the field (it
raises Completed, a new paragraph); Ctrl/⌘+V stays with the field's paste.

Alternative without a new handler class: `EntryHandler.Mapper.AppendToMapping` hooking the same `KeyDown` for
`OfficeTextInput` views only. Same code, no subclass; decide which style the repo prefers.

Effort: half a day plus testing the three editors.

## 3. Spreadsheet grid keys

**Today:** the Spreadsheet's grid is an SKCanvasView, which never takes the keyboard, so typing on a selected cell,
the arrows, F2 and Delete do nothing (double-click still opens the cell editor).

**Plan:** an `SKCanvasView` handler subclass (or a mapper append on `SKCanvasViewHandler`) that, for a canvas inside a
`SpreadsheetView`, makes the node focusable, focuses it on press unless a text field has focus (the second press of a
double-click opens the cell editor), and sends its keys to `SpreadsheetView.HandleKey` with `SheetKeyModifiers`
(AltGr, i.e. Ctrl+Alt without ⌘, is a character, not a shortcut). Port of `WebOfficeCanvasViewHandler`.

Effort: a few hours.

## 4. Found while verifying the ported pages

Every page of the tab was opened in Chrome on WebGPU. Backend bugs found on the way were fixed (see the end of this
section); these remain, and each needs a handler or a change in the Shiny package rather than backend work.

### 4.1 Card and bar dragging: Kanban, Gantt, DataGrid, Scheduler agenda (package hook)

`KanbanView`, `GanttView`, `DataGrid` and the Scheduler's `AgendaTimelinePanel` start their drags from the package's
internal `DragTouchHook`, whose `Pressed`/`Released` callbacks are only raised by the native builds. In the `net11.0`
build its constructor subscribes `HandlerChanged` with an empty lambda, so on any `net11.0` backend (this one and the DOM
web backend alike) a Kanban card, a Gantt bar or an agenda event can't be dragged. (`ResizableHandle` also creates one
but drags through a pan gesture, so the Resizable page works.)

**Recommended: fix it in Shiny.Maui.Controls.** In the `net11.0` build, have `DragTouchHook` attach a
`PointerGestureRecognizer` (PointerPressed → `Pressed`, PointerReleased → `Released`), which every backend raises. One
change upstream fixes the Skia and DOM backends together. A backend-side workaround would mean reaching each control's
private hook instance, which is brittle; not recommended.

### 4.2 Multi-line borderless editors (package hook)

`BorderlessEntry` hands its platform view to `BorderlessEntryPolish` in `OnHandlerChanged` (which the Skia backend now
uses to drop the field frame), but `BorderlessEditor` has no such override in the `net11.0` build. Multi-line Shiny
fields (the Markdown editor, multi-line chat input) keep the backend's drawn frame inside the control's own border.

**Recommended:** add the same `OnHandlerChanged` → `BorderlessEntryPolish.Apply` to `BorderlessEditor` upstream. The
Skia hook already accepts any `SkiaTextBoxView`, so nothing else changes here. (Alternative: an `EditorHandler` mapper
append that recognizes the type, which needs a type check the zero-reflection rule rules out.)

### 4.3 FrostedGlassView: a real backdrop blur (new handler)

On `net11.0` `FrostedGlassView` falls back to a translucent fill, so the Frosted Glass page shows tinted, unblurred
cards (as on the DOM backend). A drawn backend can do better than the DOM here: a handler whose node draws what lies
beneath it blurred (`SKCanvas.SaveLayer` with a backdrop `SKImageFilter.CreateBlur`, which Skia supports natively on the
GPU), then the tint. Effort: a day, mostly getting the backdrop bounds and clipping right in nested scroll views.

### Not handler work (for the record)

- **Cross-origin images without CORS headers** (the Avatar page's pravatar.cc pictures): a drawn backend has to read
  the pixels, which browsers forbid for such images; the DOM backend shows them through `<img>`. Options: an `<img>`
  overlay fallback through the backend's native-view mechanism, or a CORS proxy. Tracked in the readme.
- **Font Picker** draws every face in the same font: browsers expose no system fonts to Skia. Expected on the web.
- **Chat bubble text contrast** in dark mode and **Mermaid edge routing** (a skip edge drawn as a triangle) look the
  same on the DOM backend: they come from the sample's colours and the Mermaid control, not the Skia backend.

### Backend fixes made during the pass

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

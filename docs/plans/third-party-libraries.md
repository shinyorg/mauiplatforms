# Third-party MAUI libraries on the drawn backends: plan

Status: **parked (2026-12-10), plan only.** Update 2026-12-14: a first `Platform.Maui.Drawn` exists (see
[../drawn/readme.md](../drawn/readme.md)). Unlike point 2 below, the backends don't implement it. Adapter projects
(`Platform.Maui.Drawn.Skia/.Impeller/.Graphics`) do, so the backends stay unchanged. The Shiny collection handlers now
exist once, in `Shiny.Maui.Controls.Drawn`. The library integrations themselves are still not implemented. Decisions D1–D9 are still open; the recommendations
below are proposals until they're settled. Pick up from the decisions section. Scope: apps on `Platform.Maui.Skia*` and `Platform.Maui.Impeller*`, with notes
on `Platform.Maui.Graphics*`, using third-party .NET MAUI libraries (CommunityToolkit.Maui, Syncfusion, Telerik and
DevExpress controls, SkiaSharp.Views.Maui, Lottie, Mapsui, LiveCharts, ZXing camera, MediaElement, Shiny controls)
**without running any of those libraries' MAUI handlers**.

Constraints for everything below: zero reflection (factory registrations only, `build/NoReflection.props` in every new
project), nothing from Avalonia, no patches to upstream Shiny.Maui.Controls (or any other library). `UnsafeAccessor` is
allowed: it binds at compile time, and the Shiny integrations already use it.

Claims marked **(verified)** were checked against this repo or real package contents (the NuGet cache, or packages
downloaded from nuget.org and decompiled with `ilspycmd` on 2026-12-10). Claims marked **(assumption)** were not checked.

Background: [Shiny controls handlers](../skia/shiny-controls-handlers-plan.md),
[media and camera](../skia/media-camera-plan.md), the "Control libraries with platform code" section of the
[Skia readme](../skia/readme.md), and the [Impeller readme](../impeller/readme.md).

---

## 1. Recommendation in short

1. **Never run a library's handler. Run its portable assembly.** On every host the app gets the library's plain
   `net1x.0` build: the hosts swap the platform build out after restore (the `*PortablePackage` mechanism, section 3.2).
   Each of the library's views then gets one of three things: a **drawn handler** from an integration package, a
   **fallback to a MAUI base handler** once the library's own registration is removed, or a **diagnostic placeholder**.
   Native builds can't be reused, not even behind a native overlay. They are compiled against MAUI's *platform*
   assemblies, and those are swapped for the portable ones too (section 2.4).
2. **One backend-neutral contract, `Platform.Maui.Drawn`** (new, `net11.0`, depends only on MAUI). It holds the handler
   building blocks integrations need: proxy view, `IDrawable` view, drawable layout, raster canvas, native overlay,
   placeholder, and the pointer and keyboard plumbing. The Skia, Impeller and Maui.Graphics cores each implement it.
   Integration code is then written **once for all three backends**, not copied and renamed. Today it is copied: the
   five Shiny collection handler files are line-for-line identical between `Shiny.Maui.Controls.Skia.Handlers` and
   `.Impeller.Handlers` apart from the backend's names (verified: `diff` with the name swapped is empty, about 700 lines).
3. **One integration package per library, `Platform.Maui.Drawn.<Library>`**, portable `net11.0`, written against the
   contract. Its buildTransitive props add the library to the asset swap on every host. Its single builder extension
   calls the library's own `UseXxx()` inside a bracket that strips the type-activated handlers that call registered,
   then registers drawn handlers and services with factories.
4. **Developer experience: one package reference and one builder call per library**, or one call for all of them
   (`UseDrawnLibraries(l => l.CommunityToolkit().Mapsui())`). Build warnings name libraries that reference MAUI but
   aren't swapped or integrated, and runtime placeholders name views nothing draws.
5. **First targets**: the backend-side infrastructure (diagnostics, neutering, audit), then SkiaSharp.Views.Maui
   (`SKCanvasView`, plus `SKGLView`), CommunityToolkit.Maui, Mapsui and LiveCharts. Syncfusion.Maui.Toolkit follows: it
   proves the drawable-layout block. Media and camera libraries come after that, on the media engines the Shiny adapters
   already use. Commercial suites are evaluated one by one, and DevExpress is likely out.

---

## 2. The problem

### 2.1 What a MAUI library looks like on disk

Each library ships one assembly per platform, written for MAUI's native handlers, and usually a portable one as well.
Latest stable versions on nuget.org (dependency-group TFMs, which match the `lib/` folders of the packages opened here):

| Package | TFMs | Notes |
|---|---|---|
| CommunityToolkit.Maui 17.0.0 (+ .Core) | net11.0, -android, -ios, -maccatalyst, -windows | **(verified)** portable `lib/net11.0` present |
| CommunityToolkit.Maui.MediaElement 12.0.0, .Camera 8.0.0 | same | native handlers (assumption for their internals) |
| Syncfusion.Maui.Toolkit 1.0.11 | net9.0/net10.0 + platform TFMs | **(verified)** in the NuGet cache |
| Syncfusion.Maui.Core / .Charts 35.2.17 | net10.0, net11.0 + platform TFMs | |
| Telerik.UI.for.Maui 16.1.0 | net10.0 + platform TFMs | portable contents not checked (assumption: stubs) |
| DevExpress.Maui.Editors 26.1.7 | net10.0, -android, -ios only | **(verified)** a `lib/net10.0` exists and declares `DXViewHandler`s; whether they are anything but stubs is an assumption |
| SkiaSharp.Views.Maui.Controls 4.159.0 | net9.0/net10.0 + platform TFMs | **(verified)** |
| SkiaSharp.Extended.UI.Maui 3.0.0 (Lottie) | net9.0 + platform TFMs | |
| Mapsui.Maui 5.2.0 | net9.0, net9.0-android only | **(verified)** depends on SkiaSharp **3.119.4** |
| LiveChartsCore.SkiaSharpView.Maui 2.2.0 | net9.0/net10.0 + platform TFMs | **(verified)** |
| ZXing.Net.Maui.Controls 0.10.4 | net10.0 + platform TFMs | |
| UraniumUI.Material 3.0.0 | net10.0 + platform TFMs | |
| Microcharts.Maui 2.0.0.3 | net10.0, -android, -ios, -maccatalyst | |
| Shiny.Maui.Controls 3.1.4 | net11.0 + -android, -ios, -windows | **(verified)** already integrated (section 3.5) |

Two things follow. Most libraries target **net9.0/net10.0**, not net11.0. A net11.0 app consumes them, and the swap's
regex keeps the library's own version (`lib/net10.0-ios26.0` becomes `lib/net10.0`, verified in the targets). But they
were compiled against MAUI 9 or 10 and run on MAUI 11, so binary compatibility is up to MAUI (assumption: it holds for
the public handler and Controls APIs these libraries use). Second, the SkiaSharp-based libraries pull in **SkiaSharp
3.x** while the Skia backend uses **4.159.0** (`SkiaBackendSkiaSharpVersion`). NuGet resolves 4.159, so a library that
calls an API SkiaSharp 4 removed or changed fails at run time. That has already happened once: Microsoft.Maui.Graphics.Skia's
`ConcatenateTransform` (Skia readme, "Backend fixes made during the first pass").

### 2.2 How a library's handlers reach the app

- **A `UseXxx()` builder extension** that calls `ConfigureMauiHandlers`, usually with **type-activated**
  registrations (verified):
  - `CommunityToolkit.Maui.UseMauiCommunityToolkit()` registers `AddHandler<DrawingView, DrawingViewHandler>`,
    `<SemanticOrderView, SemanticOrderViewHandler>` and `<Expander.ExpanderLayout, ExpanderLayoutHandler>`, plus
    `AddSingleton<IPopupService, PopupService>`. `ExpanderLayoutHandler` is `internal sealed`.
  - `Syncfusion.Maui.Toolkit.Hosting.ConfigureSyncfusionToolkit()` uses `AddHandler(Type, Type)` for `IDrawableView`,
    `IDrawableLayout` (interfaces), `ICarousel`, `SfInteractiveScrollView`, `WindowOverlayContainer` and `SfPickerView`,
    and adds a font.
  - `LiveChartsCore...UseLiveCharts()` registers `AddHandler<ChartView, ChartViewHandler>` and
    `<EmptyContentView, EmptyViewHandler>`, guarded by a static `AreHandlersRegistered`.
  - DevExpress registers through its own `DevExpressHandlers.TryAddHandler<TView, THandler>()`.
- **`[ElementHandler]`** (MAUI 11): when no registration matches, `MauiHandlersFactory.GetHandler` reads the view type's
  `ElementHandlerAttribute` and calls its `CreateHandler()` (verified in `Microsoft.Maui.dll` 11.0.10).
- **Mapper appends**: `EntryHandler.Mapper.AppendToMapping("Key", ...)` and the like. The drawn backends deliberately
  run the keys apps add to MAUI's own mappers (`MauiMapperChain`, verified), so a library's appends run too. In
  portable builds they are usually empty `#if` bodies (assumption, per library).
- **Static platform services**: `FileSaver.Default`, `FolderPicker.Default`, `SpeechToText.Default`, `Snackbar`,
  `Toast`, `StatusBarBehavior`. In CommunityToolkit's portable build `FileSaverImplementation.InternalSaveAsync` throws
  `NotImplementedException`. `FileSaver.Default` is a private static `Lazy<IFileSaver>` with no setter. `Snackbar`'s
  `ShowPlatform` is a private method that only raises `Shown` (all verified).
- **Effects** (`ConfigureEffects`, `PlatformEffect`): there is no platform control to attach to on a drawn backend.

### 2.3 What the portable build's handlers do

They are **stubs** (verified):

| Library | Handler | Portable behaviour |
|---|---|---|
| Syncfusion.Maui.Toolkit | `SfViewHandler : LayoutHandler` | `CreatePlatformView`, `Invalidate()`, `SetDrawingOrder`, `UpdateClipToBounds` all `throw new NotImplementedException()` |
| Syncfusion.Maui.Toolkit | `SfDrawableViewHandler : ViewHandler<IDrawableView, object>` | `CreatePlatformView` throws; `Invalidate()` empty |
| CommunityToolkit.Maui.Core | `DrawingViewHandler : ViewHandler<IDrawingView, object>` | `CreatePlatformView` throws `NotSupportedException` |
| CommunityToolkit.Maui.Core | `SemanticOrderViewHandler : ContentViewHandler` | `CreatePlatformView` throws `NotSupportedException` |
| LiveChartsCore Maui | `ChartViewHandler : ContentViewHandler` | MAUI's portable `ContentViewHandler` (throws); the handler also owns a `PointerController` |

Controls are wired to their own handler class. Syncfusion's `SfView` reaches its handler through
`Handler as SfViewHandler` for **redraws** (`InvalidateDrawable()` → `LayoutHandler?.Invalidate()`) and for **child
changes** (`Add`, `Insert`, `Remove`, `Clear` go straight to the handler, not through the command mapper). Give it any
other handler and both go silent: no exception, but no redraw and no child sync either (verified in `SfView`).

### 2.4 Why a library's native handler can't be used at all, even behind an overlay

On iOS and Android the hosts swap **MAUI itself** to its portable build (`Microsoft.Maui.Core`,
`Microsoft.Maui.Controls.Core` and the others head the `SkiaPortablePackage` list, verified). A library's
`net10.0-ios` assembly is compiled against MAUI's iOS assembly: `ViewHandler<TView, UIView>`, `Microsoft.Maui.Platform`
UIKit extensions, `MauiContext` with a `UIWindow`. None of those exist in the portable `Microsoft.Maui.dll` the app
runs, so the native assembly fails with type-load and missing-method errors before it ever makes a view. On macOS, web,
Linux and Windows no native MAUI exists to run it on in the first place. So **"use the native control" always means
native code written by us** inside an integration package or host. That is how the WebView and the video overlays
already work.

### 2.5 What the backends do today (verified)

- **Host TFMs**: the core and the Linux host are `net11.0`, the web host `net11.0-browser`, plus `-macos`, `-ios`,
  `-android` and `-windows` (no Windows SDK version, so a library's `net10.0-windows10.0.19041` assets don't apply and
  NuGet picks the portable build; assumption based on NuGet's compatibility rules). So only iOS, Android and macOS
  need the swap.
- **Handler resolution** (`RegisteredHandlerServiceTypeSet`): the exact type first, then the most derived
  *registered base class*, then the most specific *registered interface*; an ambiguous interface match throws. The
  **last registration for a type wins** (`MauiServiceCollection` keys a dictionary by service type), and
  `ConfigureMauiHandlers` delegates run in call order (`HandlerServiceBuilder` iterates the `HandlerRegistration`s).
- **Fallbacks**: the cores register `UnsupportedViewHandler` (a labelled `SkiaLabelView`/`ImpellerLabelView`/`MgLabelView`) only for `ListView`
  and `TableView`, and on Impeller also for `WebView`/`HybridWebView`. A view with no registration throws
  `HandlerNotFoundException`. A library stub throws from `CreatePlatformView`. Either way `SkiaViewHandler.ToPlatform`
  doesn't catch it, and **the page fails to build**.
- **Native views**: `ISkiaNativeViews` offers only `CreateWebView()`/`CreateHybridWebView()`. `SkiaNativeViewHost`
  places an `ISkiaNativeView` after each frame (bounds, ancestor clip, hidden when covered by a modal or overlay).
  Impeller has `ImpellerNativeViewHost`/`IImpellerNativeView` but no factory interface. Video overlays duplicate the
  placement logic (`SkiaVideoView`).
- **SkiaSharp**: `Platform.Maui.Skia.SkiaSharp` (`UseSkiaSharpSkia()`) draws `SKCanvasView` straight into the scene: an
  offscreen `SKSurface` at the window's density, snapshotted into the frame, touch mapped to `SKTouchEventArgs`.
  `SKGLView` has no handler. Impeller ships **no libSkiaSharp** (a design decision), and its gallery leaves out the
  SkiaSharp-drawn Shiny controls. `RenderImage.FromPixels(w, h, premulRgba)` exists there. Maui.Graphics has no
  SkiaSharp either.
- **Diagnostics**: `SkiaDiagnostics.ReportUnhandled` and `UnhandledException` (stderr `[maui-skia] <what> failed`) cover
  drawables, frames and animation callbacks. They don't cover handler creation.

---

## 3. Precedents in this repo

### 3.1 The integration libraries for Shiny

`Shiny.Maui.Controls.{Skia,Impeller,Graphics}`, `.Handlers`, `.Web`, `.Camera.*` and `.MediaElement.*` (all
`IsPackable=false`) show the four techniques this plan generalizes:

- **Proxy handlers** (`SkiaProxyViewHandler<TView>`): the handler's node hosts a tree of ordinary MAUI views (a
  ScrollView, a CollectionView), added as a *logical* child of the control so visibility and resources flow, measured
  and arranged as the content. StaggeredGrid, VirtualizedGrid and CarouselGallery work this way.
- **Re-registration after the library**: `UseShinyControlsSkiaHandlers()` must come after `UseShinyControlsSkia()` and
  `UseShinyOfficeSkia()` because the last registration wins. `UseShinyOfficeSkia()` calls `UseShinyOffice()` and then
  `UseSkiaSharpSkia()` in the order they need.
- **Mapper appends** (`SkiaBorderlessEditors`, `SkiaGanttTimeline`): small behavioural fixes without a handler.
- **Engine seams**: `MediaPlayerBackends.Factory = () => new SkiaMediaPlayerBackend()` routes the library's own
  abstraction to the host's media engine (`ISkiaMediaPlatform`).
- **`UnsafeAccessor`** into package internals (`KeyboardShortcutManager.Process`, `BorderlessEntryPolish.Handler`). On
  the web's Mono runtime, a field accessor whose field type is named via `[UnsafeAccessorType]` failed silently, so
  field accessors use public field types (Skia readme).

The developer cost today is visible in `samples/SampleSkia/SampleSkia/MauiProgram.cs`: seven Shiny calls whose order matters.

### 3.2 The portable-asset swap (`SkiaPortablePackage`, `ImpellerPortablePackage`, `MgPortablePackage`)

NuGet resolves the asset folder closest to the project's TFM, so an iOS app gets MAUI and libraries in their
`net11.0-ios` form. Each iOS, Android and macOS host package ships:

- **`buildTransitive/<Host>.props`**: `SkiaUsePortablePackageAssets` (default `true`) and a default
  `<SkiaPortablePackage Include="..."/>` list. On iOS and Android that list is MAUI (`Microsoft.Maui.Core`,
  `.Controls.Core`, `.Controls.Xaml`, `.Maps`, `Microsoft.Maui.Graphics.Skia`), `SkiaSharp.Views.Maui.*` and the Shiny
  packages. On macOS only the libraries that ship a `net11.0-macos` build for a native AppKit backend are listed (Shiny
  Desktop, Office, FloorPlan, Diagram, Gamepad, Camera, MediaElement, Analysis); MAUI has no macOS assets to swap. Kept
  native on purpose: Microsoft.Maui.Essentials and Microsoft.Maui.Graphics (they don't depend on handlers), SkiaSharp
  and HarfBuzzSharp (their natives). Apps edit the list in their project file (`Include`/`Remove`).
- **`buildTransitive/<Host>.targets`**: `_SkiaUsePortablePackageAssets` runs `AfterTargets="ResolvePackageAssets"`. It
  matches `ResolvedCompileFileDefinitions`, `RuntimeCopyLocalItems` and `ResourceCopyLocalItems` by `NuGetPackageId`
  and the regex `lib[/\\]net(\d+\.\d+)-ios[^/\\]*`. It rewrites each path to `lib/net$1` with an item transform, which
  keeps metadata such as `DestinationSubPath`, re-adds the item only if the portable file exists, and drops
  platform-only assemblies. `_SkiaInvalidatePortablePackageCopies` writes the swapped set to
  `obj/skia-portable-assets.txt`. When the set changes it deletes the SDK's `postprocessed-assemblies` and `codesign`
  folders (and on iOS the bundle copies), because a swapped assembly is usually *older* than the copy already there and
  incremental builds would keep the wrong one.
- The host libraries import their own props first, so they compile against the portable MAUI the app will run with.
- Limitation: **dependency groups aren't swapped.** A library's iOS or Android group still brings its native
  dependencies, or omits what the portable build needs. `Shiny.Maui.Controls.Camera.Skia` adds `ZXing.Net` itself
  because `Analysis.Barcode`'s platform groups list ML Kit or nothing.

Impeller and Maui.Graphics copied the mechanism under their own item names (`ImpellerPortablePackage`,
`MgPortablePackage`), with the same default lists. That's three copies of the same targets in nine host packages.

### 3.3 Native view overlays

`SkiaNativeViewHost` / `ImpellerNativeViewHost` (above), the web's iframes and `<video>` fallback, the macOS WKWebView.
It's the last resort here, because content in an overlay can't be drawn over, clipped by rounded corners, transformed,
faded or captured by `Snapshot()`.

### 3.4 First-party reimplementations

`Platform.Maui.Skia.Maps` (`UseMauiMapsSkia()`: Microsoft.Maui.Controls.Maps drawn from tiles) and
`Platform.Maui.Skia.SkiaSharp`: a library's whole surface reimplemented under its own public types.

### 3.5 Shiny controls

Already handled, and they stay where they are (`Shiny.Maui.Controls.<Backend>*`). Phase 1 rebases their duplicated
code on the contract (section 11).

---

## 4. Categories of libraries

| Cat. | What | Examples | Default outcome once swapped |
|---|---|---|---|
| **A** | **Pure MAUI**: behaviors, converters, layouts and controls composed from MAUI views (`ContentView`, `TemplatedView`, `Layout`), popups built on pages | CommunityToolkit.Maui behaviors, converters, `Expander`, `AvatarView`, `Popup` (v2 is page-based, `PopupPage`, verified); UraniumUI (assumption); most of Shiny | Works, *if* the library registered no stub for it. `Expander`'s inner `ExpanderLayout` has a stub registration, which **breaks** it until neutered (section 5.2). |
| **B** | **Handler-based native controls**: the platform build wraps a native widget | CT `DrawingView`, CT MediaElement and Camera, ZXing.Net.Maui `CameraBarcodeReaderView`, Syncfusion `SfCarousel`/`SfPickerView`, DevExpress editors and grids, Telerik (assumption) | Page fails (the stub throws) |
| **C** | **Drawn through Microsoft.Maui.Graphics** (`IDrawable`, `ICanvas`), often as a layout that draws behind or over its children | Syncfusion.Maui.Toolkit `SfView`/`SfDrawableView` (charts, gauges, chips, segmented control, verified); likely Syncfusion's commercial controls (assumption) | Page fails (stub), or blank and frozen with a non-library handler (section 2.3) |
| **D** | **Drawn through SkiaSharp** (`SKCanvasView`, `SKGLView`, `SKSurfaceView`) | SkiaSharp.Views.Maui; Mapsui (`MapControl : ContentView` whose content is a `SKCanvasView` or GPU view chosen by `MapControl.UseGPU`, verified); LiveCharts (`ChartView`, `ContentViewHandler` subclass, verified); Microcharts; SkiaSharp.Extended Lottie (assumption: `SKLottieView` builds on SkiaSharp's surface views); Shiny Office and FloorPlan | Skia: works with `UseSkiaSharpSkia()` (no `SKGLView`); Impeller and Maui.Graphics: nothing |
| **E** | **Platform services** (no view) | CT `FileSaver`, `FolderPicker`, `SpeechToText`, `Snackbar`, `Toast`, `StatusBarBehavior`, `Badge` | Throws `NotImplementedException` or silently does nothing |
| **F** | **Native-only** (no portable build, or a portable build that's a reference stub) | DevExpress MAUI (assumption: its portable handlers are stubs, its controls native); any library with only platform TFMs | Doesn't compile once swapped (no portable assembly) or page fails |
| **G** | **Effects and mapper appends** | `PlatformEffect`s, `AppendToMapping` tweaks | Ignored, or (rarely) throws inside a drawn handler's mapper |

---

## 5. Strategies

### 5.1 Asset swapping, generalized (build time, all categories)

**Do:**

- Introduce one backend-neutral item, **`DrawnPortablePackage`**, and one shared targets file
  (`build/DrawnPortableAssets.targets`) that every iOS, Android and macOS host imports in place of its own copy. Keep
  `SkiaPortablePackage`, `ImpellerPortablePackage` and `MgPortablePackage` as aliases: the shared target unions them, so
  apps' existing items keep working. The host-specific defaults stay in each host's props, since the macOS list
  differs from iOS and Android.
- Integration packages ship buildTransitive props adding their library to `DrawnPortablePackage`. **Referencing the
  integration package configures the swap.**
- Integration packages state the dependencies the portable build needs and its platform dependency group omits (the
  `ZXing.Net` precedent).

**Build-time audit** (`_DrawnAuditPackages`, after the swap, warnings only):

- `DRAWN001`: a package that depends (directly or transitively, from `project.assets.json` / `PackageDependencies`) on
  `Microsoft.Maui.Controls.Core` or `Microsoft.Maui.Core`, has platform assets for this TFM, and isn't in the swap list
  nor marked kept-native: "X ships a native MAUI build; add `<DrawnPortablePackage Include="X"/>` or reference its
  integration package". Kept native, a library built against MAUI's iOS assembly fails at run time (section 2.4), so the
  audit is worth more than any list.
- `DRAWN002`: a listed package has no portable `lib/netX` assembly: "X has no portable build; its views will show
  placeholders" (category F).
- `DRAWN003`: a package depends on SkiaSharp below the backend's major version (Skia hosts), with the version.
- Suppress per package with `<DrawnPortablePackage Include="X" Audit="false"/>` or `<DrawnKeepNative Include="X"/>`.

**Decision (D3)**: automatic swapping, i.e. treating every package that depends on MAUI as portable unless it's marked
kept-native, would remove the list entirely. The risk is service libraries that depend on MAUI and need their native
build for lifecycle hooks (push and other Shiny services, for instance). Recommended: **warn by default, automatic
swapping opt-in** (`DrawnAutoPortablePackages=true`).

### 5.2 Neutering a library's registrations (runtime, categories A–C)

Calling a library's `UseXxx()` is still useful for its services, fonts and options. Its handler registrations are the
problem. **Bracket the call:**

```csharp
public static MauiAppBuilder UseLibraryDrawn(this MauiAppBuilder builder, Func<MauiAppBuilder, MauiAppBuilder> useLibrary)
{
    var bracket = new RegistrationBracket();
    builder.ConfigureMauiHandlers(bracket.Open);   // records the collection's count
    useLibrary(builder);                           // e.g. b => b.UseMauiCommunityToolkit()
    builder.ConfigureMauiHandlers(bracket.Close);  // neuters what was added in between
    return builder;
}
```

`Close` walks the descriptors added since `Open` and, for each **type-activated** one (`ImplementationType` set,
`ImplementationFactory` null), replaces it. If an earlier factory descriptor exists for the same service type (the
backend's own), a copy of that one goes back on top. Otherwise the descriptor is removed, so resolution falls through
to the base class or interface (CT's internal `ExpanderLayout` → `Layout` → the drawn `LayoutHandler`; LiveCharts'
`ChartView` → `IContentView` → the drawn `ContentViewHandler`). Factory registrations a library makes itself are left
alone and reported. Notes:

- It needs no reflection: it reads `ServiceDescriptor` properties and compares `Type` objects. It also handles
  **internal** view types, which an integration can't name in `AddHandler<T>`.
- **`MauiServiceCollection.RemoveAt` drops the dictionary entry even when an earlier descriptor exists for that type,
  and `Add` ignores a descriptor already in the list** (verified). So "restore the earlier one" means adding a new
  `ServiceDescriptor` that reuses the earlier `ImplementationFactory`. Never re-add the old instance.
- Descriptors are counted inside the `HandlerRegistration` delegates because `ConfigureMauiHandlers` is deferred; the
  delegates run in call order (verified).
- The drawn handlers the integration then registers (factories) come after the bracket, so they win.
- **Libraries that register outside `ConfigureMauiHandlers`** (DevExpress's `DevExpressHandlers.TryAddHandler`, a static
  registrar; assumption on where it lands) need a per-library look.
- **Alternative (decision D4):** skip the library's `UseXxx()` and copy its non-handler setup. CT's is one
  `AddSingleton<IPopupService, PopupService>` (type-activated, so the copy becomes a factory) plus options. This also
  stops the trimmer keeping the library's handler types, but the copy breaks whenever the library adds setup.
  Recommended: bracket by default, copy where the setup is trivial and stable.

**A late pass (spike S4)**: the app may call a library's `UseXxx()` *after* the integration's call, which re-registers
the stub on top. An `IMauiInitializeService` registered by the core could, before anything resolves
`IMauiHandlersFactory`, re-apply the drawn registrations last and neuter type-activated registrations that override a
drawn one. Whether MAUI resolves the factory before initialize services run, and so caches
`RegisteredHandlerServiceTypeSet` early, needs checking. If the spike fails: document "call it last", and have the
startup audit (section 7) report overridden drawn handlers.

### 5.3 Drawn reimplementations in integration packages (categories B, C)

The library's public view types stay. The handler behind them is ours. Building blocks, in order of preference:

1. **Proxy view** (from `SkiaProxyViewHandler`): compose the control from MAUI views the backend already draws. This
   suits most category B controls with a simple surface: CT `DrawingView` as a `GraphicsView` with a drawable that
   records strokes; Syncfusion `SfCarousel` and `SfPickerView` as a ScrollView or CollectionView proxy (assumption on
   fit); ZXing's reader view as a camera node plus overlay.
2. **`IDrawable` view**: a node that draws a `Microsoft.Maui.Graphics.IDrawable` through the backend's `ICanvas` (each
   core already has one for `GraphicsView`), with pointer events, `HandlesInput`, invalidation and optional focus and
   keys. Suits `SfDrawableView`.
3. **Drawable layout**: a layout node that also draws an `IDrawable` behind or over its children
   (`DrawingOrder`: none, below, above), clip to bounds, semantics. Children are **reconciled** on measure (the view's
   `ILayout` children against the node's), because controls like `SfView` never tell a foreign handler about child
   changes. Suits Syncfusion's `SfView` family and any "layout that paints" control.
4. **Raster canvas** (section 5.4).
5. **Native overlay** (section 5.5).
6. **Placeholder** (section 7).

**Redraw without the library's help.** Controls that call `Handler as TheirHandler` to invalidate (Syncfusion) go
silent under ours. The building blocks invalidate on:

- `PropertyChanged` of the view, and of descendants for a drawable layout
- measure invalidation
- pointer and key events after dispatch
- **every tick while MAUI animations run**, for nodes flagged `RedrawOnAnimationTick`. The hosts own the `ITicker`, so
  the core knows when an animation is in flight.

Library-specific `UnsafeAccessor` hooks fill the remaining gaps (Syncfusion's internal touch detector, for example).
**Spike S2** (Syncfusion.Maui.Toolkit, in the NuGet cache) proves this.

**Input**: the blocks map backend pointer events to a neutral `DrawnPointerEvent` (position in view units, device,
buttons, pointer id, wheel), with the existing rules (`HandlesInput`, capture, `YieldsDragToAncestors`, scroll views
taking touch drags). Integrations translate it into the library's own input type: Syncfusion's touch listener, LiveCharts'
`PointerController`, `SKTouchEventArgs`.

### 5.4 SkiaSharp canvases: one adapter per backend (category D)

- **Skia**: keep `Platform.Maui.Skia.SkiaSharp`'s direct path and add **`SKGLView`** and the surface-view base
  (`ISKGLView` → the same node; the scene is already GPU-drawn, so there's nothing for a GL view to do). Mapsui then
  works with either `MapControl.UseGPU` value (assumption: Mapsui's GPU view is SkiaSharp's `SKGLView`; verify on
  `GpuMapDrawingView`). The integration also handles SkiaSharp version skew: a per-library smoke page (section 8) catches
  missing APIs.
- **Impeller and Maui.Graphics (decision D2)**: the only way to run a library's `OnPaintSurface` is a **CPU raster
  SkiaSharp surface**, with its pixels uploaded each time it's invalidated (`RenderImage.FromPixels` on Impeller; a
  platform `IImage` from pixels on Maui.Graphics). That puts libSkiaSharp (with its native assets per host, about 7–10 MB)
  into apps that opt in, against the "Impeller only, no libSkiaSharp" decision. It costs a CPU raster plus a copy per
  redraw, fine for charts and maps, poor for 60 fps animation. Options:
  - **(a)** an opt-in package `Platform.Maui.Drawn.SkiaSharp.Raster`, never referenced by the backends themselves.
    The backend stays Skia-free and only apps that want SkiaSharp libraries pay. **Recommended.**
  - **(b)** no SkiaSharp on Impeller and Maui.Graphics: those views get placeholders, and libraries with a
    Microsoft.Maui.Graphics renderer are preferred (LiveCharts has none, assumption).
  - Out: translating `SKCanvas` calls into Impeller calls. `SKCanvas` is native, so there's nothing managed to
    intercept.
- On the web, the raster route already exists for the DOM backend (`Platform.Maui.Web.SkiaSharp`: a raster surface
  copied onto a `<canvas>` in one interop call), which proves the cost model.

### 5.5 Native-view overlay, last resort (inherently native content)

For content that can't be drawn: a platform map SDK, DRM video, a native ad view, a payment sheet. Generalize the
existing hosts:

- Contract: `IDrawnNativeViews.TryCreate(INativeViewFactory factory, out IDrawnNativeView view)`, with
  `INativeViewFactory` implemented **per host** by the integration's platform-specific assembly (UIView on iOS, NSView
  on macOS, Android View, DOM element on the web). The neutral part places it. Move the placement logic out of
  `SkiaNativeViewHost`, `ImpellerNativeViewHost` and `SkiaVideoView` into one helper per core (deviation 1 of the media
  plan asked for this).
- Integrations with overlays become multi-targeted (`net11.0;net11.0-ios;net11.0-android;net11.0-macos;net11.0-browser`)
  and still never use the library's handler (section 2.4). They call the platform SDK themselves.
- Documented limits: nothing drawn over it (menus and dialogs hide it; `IsCovered` already does this), no
  transforms, opacity, rounded clipping or snapshots, and input goes to the native view.

### 5.6 Platform services (category E)

- **DI first**: register the library's service interfaces (`IFileSaver`, `IFolderPicker`, `ISpeechToText`) with
  factories over the hosts' Essentials (pickers, file system, speech on macOS and web). Apps that inject them get
  working services.
- **Static defaults**: set them through public setters where they exist. Where they don't (`FileSaver.Default` is a
  private static `Lazy<IFileSaver>`), use an `UnsafeAccessor` static field accessor with a **public field type**
  (`Lazy<IFileSaver>`), which follows the Mono field-type rule in 3.1. Pin the tested version range.
- **Not interceptable**: CT `Snackbar`/`Toast` (`ShowPlatform` is private and non-virtual). Document it, point to a drawn
  equivalent (the Shiny toast/snackbar works on every drawn backend), and log the first call through a mapper hook if
  one exists. Otherwise list it in the integration's readme.
- `StatusBarBehavior`: map to the host's status bar on iOS and Android, a no-op elsewhere (assumption: a public hook
  exists).

### 5.7 Effects and mapper appends (category G)

Effects: ignored. Integrations may register a drawn behaviour for popular ones. Mapper appends: the core catches and
reports exceptions from app-added mapper keys (`MauiMapperChain`) instead of failing the page. An integration can
suppress a known-bad key with a `ModifyMapping` that does nothing on the drawn backend.

---

## 6. The shared abstraction: `Platform.Maui.Drawn`

### 6.1 Where it lives

`src/Platform.Maui.Drawn` (`net11.0`, references only `Microsoft.Maui.Controls`, imports `NoReflection.props`, trimmable
and AOT-compatible). Each core implements it in a few files:

- `Platform.Maui.Skia/Drawn/SkiaDrawnBackend.cs`
- `Platform.Maui.Impeller/Drawn/ImpellerDrawnBackend.cs`
- `Platform.Maui.Graphics/Drawn/MgDrawnBackend.cs`

`Configure{Skia,Impeller,Mg}Backend()` sets `DrawnBackend.Current`, as it sets `SkiaRuntime.IsActive` today. The DOM
backend (`Platform.Maui.Web`) could implement it later: proxy and drawable both apply there.

**Decision (D1)**: the cores taking a dependency on a new package means a change to the released Skia and Maui.Graphics
packages (Impeller only references `NoReflection.props` from Skia, by design). The alternative is bridge packages
(`Platform.Maui.Skia.Drawn`) that implement the contract outside the cores, at the cost of reaching into
`SkiaViewHandler` and `SkiaView` from outside (public types, so possible). Recommended: **in the cores**, because the
safe `ToPlatform` and the placeholder (section 7) have to live there anyway.

### 6.2 Shape (sketch, not final)

```csharp
namespace Microsoft.Maui.Platform.Drawn;

public static class DrawnBackend
{
    /// <summary>Set by the backend's Configure...Backend(); null on native MAUI.</summary>
    public static IDrawnBackend? Current { get; internal set; }   // the core sets it through an internal setter (InternalsVisibleTo) or a public Register method
}

public interface IDrawnBackend
{
    string Name { get; }                                            // "Skia", "Impeller", "Maui.Graphics"
    IViewHandler CreateProxyHandler(DrawnProxySpec spec);
    IViewHandler CreateDrawableHandler(DrawnDrawableSpec spec);
    IViewHandler CreateDrawableLayoutHandler(DrawnDrawableSpec spec);
    IViewHandler CreateRasterHandler(DrawnRasterSpec spec);         // pixels in, drawn as an image
    IViewHandler CreatePlaceholderHandler(string reason);
    IDrawnNativeViews? NativeViews { get; }                         // null where the host can't overlay
}

/// <summary>What a building block's handler exposes to integration code (mappers, events).</summary>
public interface IDrawnHandler : IViewHandler
{
    void Invalidate();
    void InvalidateMeasure();
    bool HandlesInput { get; set; }
    bool RedrawOnAnimationTick { get; set; }
    View? Proxy { get; }
    double PixelScale { get; }
}
```

Typed sugar keeps registration short and reflection-free:

```csharp
handlers.AddDrawnHandler<DrawingView>(static view => new DrawnDrawableSpec
{
    Drawable = new DrawingViewDrawable(view),
    Mapper = DrawingViewDrawn.Mapper,                    // PropertyMapper<DrawingView, IDrawnHandler>
    Pointer = DrawingViewDrawn.OnPointer,
});
// expands to: handlers.AddHandler<DrawingView>(_ => DrawnBackend.Current!.CreateDrawableHandler(spec(view)))
```

Design rules:

- **No generic virtual methods** on `IDrawnBackend`. The specs carry the typed delegates, and the handlers work on
  `IView`. That keeps clear of Mono AOT's generic-virtual limits on the web (assumption that they'd bite; cheap to
  avoid).
- The backends' node types never leak into integration code. When an integration needs backend-specific drawing (a
  backdrop blur, a GPU texture), it goes in a backend-specific add-on (section 6.3).
- `ICanvas` (Microsoft.Maui.Graphics) is the shared drawing API. All three backends already implement it for
  `GraphicsView`, so integration drawing code is written once.

### 6.2.1 Field evidence: Telepathic's Syncfusion handlers (2026-12-11)

David Ortinau's Telepathic benchmark ([drawn-backends-benchmark-report.md](https://github.com/davidortinau/telepathy/blob/davidortinau-net11-skia-migration/docs/drawn-backends-benchmark-report.md),
note 8) runs Syncfusion.Maui.Toolkit's portable build on all three backends. Its heads supply the handlers itself
(`SyncfusionDrawnHandlers.cs`), written once against the three backends' type names through a `Backend.cs` of aliases
(`SkiaView` / `ImpellerView` / `MgView`...), as this repo's own SampleGallery does. What those handlers needed is the
minimum this contract has to hold:

| Need | In the sketch above |
|---|---|
| A drawable view (draw, invalidate, measure) | `CreateDrawableHandler`, `IDrawnHandler.Invalidate` / `InvalidateMeasure` |
| A drawable layout (draws and hosts children) | `CreateDrawableLayoutHandler` |
| Pointer events (press, move, release, cancel) | `DrawnDrawableSpec.Pointer`, `HandlesInput` |
| Text measured and drawn with the backend's text engine (HarfBuzz shaping, fallback, the platform's fonts), without SkiaSharp | **Missing.** `ICanvas.DrawString` draws, but `ICanvas` has no measure that matches what the backend draws. Add a text service to `IDrawnBackend` (for example `IDrawnText Text { get; }` with measure, line layout and draw into the `ICanvas`), backed by each core's `TextLayout`. |

Telepathic's own workaround for the gap (Impeller and Maui.Graphics heads measure and draw through each backend's text
layout by name) is the duplication this contract removes. The one Telepathic view that is a SkiaSharp canvas (its
animated "thinking" header) falls back to a label on Impeller and Maui.Graphics: category D (section 5.4).

### 6.3 Backend-specific add-ons

Some things are inherently per backend: media textures (`ISkiaMediaPlatform` and the Impeller and Maui.Graphics
equivalents), Skia's `SaveLayer` backdrop, `SKCanvasView`'s direct path. Those stay in
`Platform.Maui.{Skia,Impeller,Graphics}.<Library>`, referenced by the neutral integration only through an optional seam
that the backend's add-on fills (`MediaPlayerBackends.Factory`-style), or picked by the app.

---

## 7. Diagnostics for unsupported views

1. **The page never fails because of one view.** Each core's `ToPlatform` (`SkiaViewHandler.ToPlatform` and the
   `ToPlatform` calls in `LayoutHandlers`) catches `HandlerNotFoundException`, `NotImplementedException`,
   `NotSupportedException` and `InvalidCastException` (a handler whose platform view isn't a node) while making a
   child's handler. It then disconnects the broken handler, attaches a `PlaceholderHandler` to the view (set
   `MauiContext`, set `view.Handler`, then `SetVirtualView`) and returns its node.
2. **The placeholder names the view without `GetType()`** (banned). The text comes from the exception
   (`HandlerNotFoundException`'s message names the type), the view's `ToString()`, `AutomationId` or `StyleId`. Debug
   builds draw it as today's `UnsupportedViewHandler` does, with the reason. Release builds draw it empty by default
   (decision D9).
3. **Events and logs**: `DrawnDiagnostics.UnsupportedView` (view, reason, exception), plus one stderr line per view type
   (`[maui-skia] unsupported view: <name> (<reason>)`). `SkiaDiagnostics.UnhandledException` gets the exception too.
4. **Startup audit** (Debug only, opt-out): after the handler collection is built, list every type-activated
   registration still live and every drawn registration a later type-activated one overrides. It uses `Type.FullName`
   and `ServiceDescriptor` reads; `Type.FullName` isn't on the banned list, but it's close to the line (decision D6).
5. **Build-time audit**: `DRAWN001`–`DRAWN003` (section 5.1).
6. Tours (`SKIA_TOUR`, `IMPELLER_TOUR`, `MG_TOUR`) report placeholders per page, so a gallery regression shows up in CI.

---

## 8. Packaging, naming, developer experience

### 8.1 Packages

| Package | TFMs | Contents |
|---|---|---|
| `Platform.Maui.Drawn` | net11.0 | Contract, specs, `DrawnPointerEvent`, the bracket, diagnostics surface, `UseDrawnLibraries` |
| `Platform.Maui.Drawn.SkiaSharp` | net11.0 | `SKCanvasView`/`SKGLView` registration for every backend: Skia's direct path through its add-on, otherwise the raster path from `.SkiaSharp.Raster` if referenced, otherwise placeholders |
| `Platform.Maui.Drawn.SkiaSharp.Raster` | net11.0 | Opt-in CPU raster SkiaSharp for Impeller and Maui.Graphics (D2) |
| `Platform.Maui.Drawn.CommunityToolkit` | net11.0 | CT: neutering, `DrawingView`, services, swap props for `CommunityToolkit.Maui` and `.Core` |
| `Platform.Maui.Drawn.CommunityToolkit.Media` | net11.0 (+ backend add-ons) | CT MediaElement and Camera on the hosts' media engines |
| `Platform.Maui.Drawn.Mapsui`, `.LiveCharts`, `.SyncfusionToolkit`, `.ZXing` | net11.0 | One per library |

- **Naming**: always `Platform.Maui.Drawn.<Library>`, never `<Library>.Skia`. Third parties' NuGet prefixes
  (`CommunityToolkit.*`, `Syncfusion.*`, `Telerik.*`, `DevExpress.*`, `SkiaSharp.*`) are reserved on nuget.org, and the
  name must not suggest the vendor publishes it.
- The integrations are **portable `net11.0`**, like `Shiny.Maui.Controls.Skia.Handlers`, so their `UnsafeAccessor`s
  bind to the portable assemblies the hosts swap in. Overlay integrations multi-target (5.5).
- **Version ranges**: each integration depends on the library with a tested range (`[17.0.0, 18.0.0)`), since internals
  reached via `UnsafeAccessor` and stub layouts change between majors.
- **Publishing (decision D5)**: custom renderer libraries stay off NuGet unless decided otherwise. Skia and Maui.Graphics
  release by tag, Impeller packability is still open. Default: `IsPackable=false`, used by the galleries, until
  publishing is decided. Then either ride each backend's tag (`skia-v`, `mg-v`, `impeller-v`) or get a `drawn-v` train
  of their own.

### 8.2 One builder call

```csharp
var builder = MauiApp.CreateBuilder();
builder
    .UseMauiAppSkiaMacOS(static _ => new App())           // or any Skia / Impeller / Maui.Graphics host
    .UseDrawnLibraries(static libs => libs
        .CommunityToolkit()                               // calls UseMauiCommunityToolkit() inside the bracket
        .SkiaSharp()
        .Mapsui()
        .LiveCharts(static settings => { }));             // the library's own options pass through
```

- Each `libs.X()` is an extension in its integration package, so referencing the package is what makes it available.
  Per-library forms exist too (`builder.UseCommunityToolkitDrawn()`).
- `UseDrawnLibraries` throws a clear `InvalidOperationException` when no drawn backend is configured yet (it must come
  after the host's `UseMauiApp...`). It also makes the app's own later `UseXxx()` calls harmless if spike S4 works.
- Plus one package reference per library. The swap configures itself through the integration's buildTransitive props.
- Shiny: later, `libs.ShinyControls()` replaces the seven ordered calls in `samples/SampleSkia/SampleSkia/MauiProgram.cs`. The
  Shiny packages keep their names.

---

## 9. AOT, zero reflection, trimming

- Every new project imports `NoReflection.props` (RS0030 and the IL warnings as errors). Registrations are factories
  only, including services copied from a library's setup (`AddSingleton<IPopupService>(sp => new PopupService(...))`).
- The bracket reads `ServiceDescriptor` properties. It doesn't activate types, call `MakeGenericType` or walk members.
- `UnsafeAccessor` is allowed, with these rules learned on Mono wasm: static members may name an internal declaring
  type via `[UnsafeAccessorType]`; **field accessors use public field types**. Every accessor is covered by the trimmed
  Release smoke run, because an accessor that fails to bind takes the page down silently on the web.
- Trimming: factories root only the drawn handlers in use. Calling a library's `UseXxx()` keeps its stub handler types
  (they're `DynamicallyAccessedMembers`-annotated) even once neutered. That's size, not correctness; D4 decides where
  copying the setup is worth it.
- Third-party trim warnings (IL2104 and the like) stay warnings in samples (`SkiaNoReflectionSample=true` precedent).
  Integration packages themselves are `IsTrimmable` and `IsAotCompatible` with zero warnings.
- The web AOT build interprets SkiaSharp.dll and HarfBuzzSharp.dll ([web-aot.md](../skia/web-aot.md)). The raster
  package on Impeller web inherits that.

---

## 10. Testing

- **Unit** (`tests/Platform.Maui.Skia.Tests`, plus Impeller and Maui.Graphics equivalents as they appear):
  - bracket semantics: type-activated stripped, factory kept, earlier factory restored, internal types handled, the
    `MauiServiceCollection` restore quirk
  - safe `ToPlatform`: each exception kind turns into a placeholder with a reason
  - drawable-layout child reconciliation
  - `PropertyChanged`-driven invalidation
- **MSBuild**: a fixture project restoring small local test packages, with platform and portable libs, a native-only
  package and a SkiaSharp 3 dependency. It asserts the resolved assets after the swap, the `DRAWN00x` warnings and
  incremental behaviour (the marker file).
- **Galleries**: a "Libraries" tab in SampleSkia, SampleImpeller and SampleGraphics with one page per integrated library,
  using the library's own samples where licensing allows. Tours fail on placeholders or `[maui-*] failed` lines on
  those pages. That's the existing tour harness plus a placeholder count.
- **Package smoke** (like `tests/Impeller.PackageSmoke`): apps built **from packages only**, for iOS (simulator and
  device), Android, macOS and AOT web, referencing each integration. Runs in the release job before publishing, if the
  integrations are published.
- **Version matrix**: a scheduled CI job builds the Libraries pages against the latest stable versions of each library,
  outside the pinned ranges, so breakage is seen before users see it.
- **Real input**: macOS (CGEvent) and the Android emulator (`adb shell input`) for the pointer-heavy pages (DrawingView,
  charts, maps), as done for the Shiny DataGrid.

---

## 11. Phased rollout

**Phase 0: backend infrastructure (all three backends, no library code)**

1. Safe `ToPlatform`, `PlaceholderHandler` and `DrawnDiagnostics` in each core (section 7).
2. `DrawnPortablePackage` with the shared swap targets, keeping the three per-backend item names as aliases, and the
   `DRAWN001`–`003` audit.
3. The registration bracket, plus spike **S4** (the late pass).
4. Exit: a page holding a library view with a stub handler renders with a placeholder on every host; the audit flags
   an unlisted MAUI library.

**Phase 1: contract and SkiaSharp**

1. `Platform.Maui.Drawn` with the proxy, drawable, drawable-layout and placeholder blocks implemented in each core.
2. Rebase `Shiny.Maui.Controls.*.Handlers`' collection proxies on it, deleting two of the three copies. That proves the
   contract on code already verified by tours.
3. `Platform.Maui.Drawn.SkiaSharp`: `SKGLView` on Skia; raster on Impeller and Maui.Graphics if D2 is (a).
4. Exit: the Shiny gallery tabs unchanged on all backends (tours clean); a `SKCanvasView` page on all three.

**Phase 2: first libraries**

1. **CommunityToolkit.Maui**: bracket (`Expander` falls back to `Layout`, `SemanticOrderView` to `IContentView`), drawn
   `DrawingView` (GraphicsView-based proxy: strokes, `LineColor`, `LineWidth`, multi-line, `DrawAction`,
   `GetImageStream` through the backend's snapshot), `IFileSaver` and `IFolderPicker` over the hosts' pickers, Popup
   verified on pages, Snackbar and Toast documented.
2. **Mapsui**: swap props, `SKGLView` alias, pointer gestures (pan, pinch, wheel) checked against `MapControl`'s own
   handling; the SkiaSharp 3→4 skew checked on a real map.
3. **LiveCharts**: bracket (`ChartView` falls back to `IContentView`), pointer forwarding into its
   `PointerController` (tooltips, zoom, pan), version skew.
4. Exit: Libraries pages for the three pass tours on Skia web and macOS, and Impeller macOS (raster).

**Phase 3: Syncfusion.Maui.Toolkit (proves blocks 2 and 3)**

1. Spike **S2**: `SfView` under the drawable-layout block. Redraw coverage (property changes, animation ticks), child
   reconciliation, touch through Syncfusion's touch listener (`UnsafeAccessor`). Go or no-go per control family.
2. `SfCarousel` and `SfPickerView` as proxies, `WindowOverlayContainer` mapped onto the backends' overlay layer.
3. Exit: charts, segmented control, chips, tab view, navigation drawer and pull-to-refresh pages on all backends.

**Phase 4: media and camera**

CT MediaElement and Camera, and ZXing.Net.Maui's reader, onto the engines the Shiny adapters already drive
(`ISkiaMediaPlatform` and the Impeller and Maui.Graphics counterparts; frame analysis already feeds ZXing). Backend
add-ons per section 6.3.

**Phase 5: overlays and commercial suites**

1. Generic `IDrawnNativeViews`, with placement extracted from the three host classes.
2. Evaluate Syncfusion commercial (assumption: same `SfView` base, so Phase 3 carries over) and Telerik (inspect the
   portable build first). DevExpress: expect category F; confirm the portable build is a stub and document it as
   unsupported, unless DevExpress ships a portable renderer.

Spikes, in order: **S1** SkiaSharp 3→4 binary skew on Mapsui and LiveCharts (Phase 1/2, cheapest, could block D);
**S2** Syncfusion `SfView` redraw and touch (Phase 3); **S3** raster `SKCanvasView` cost on Impeller web (Phase 1, if
D2=a); **S4** the late registration pass (Phase 0).

---

## 12. Decisions for you

| # | Decision | Recommendation |
|---|---|---|
| D1 | Contract implemented **in the cores** (Skia and Maui.Graphics released packages gain a dependency on `Platform.Maui.Drawn`) or in separate bridge packages | In the cores |
| D2 | SkiaSharp-drawn libraries on **Impeller and Maui.Graphics**: an opt-in CPU raster package (brings libSkiaSharp into apps that choose it) or not supported | Opt-in raster package; the backends stay Skia-free |
| D3 | Portable swap: explicit list plus `DRAWN001` warnings, or automatic for every package that depends on MAUI | Warnings by default, automatic opt-in |
| D4 | Integration calls the library's own `UseXxx()` inside the bracket, or copies its non-handler setup | Bracket by default; copy only trivial, stable setup |
| D5 | Publish integration packages to NuGet? If so, on the backends' tags or their own `drawn-v` train | Not packable until you decide |
| D6 | Allowed tools: `UnsafeAccessor` into **third-party** internals (accepted for Shiny), and `Type.FullName` in the Debug startup audit | Allow both, with pinned version ranges and smoke coverage |
| D7 | Naming `Platform.Maui.Drawn.<Library>` | Yes |
| D8 | First targets: SkiaSharp, CommunityToolkit.Maui, Mapsui, LiveCharts, then Syncfusion.Maui.Toolkit | Yes |
| D9 | Placeholders in **Release**: visible label, or empty with a log only | Empty with a log in Release, labelled in Debug |

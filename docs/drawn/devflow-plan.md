# Plan: MAUI DevFlow on the drawn backends

Status (2026-12-15): phases 0 and 1 built and verified on the iOS simulator for all three backends; phases 2 to 5 open.
Using it: [devflow.md](devflow.md).

Goal: `maui devflow` (dotnet/maui-labs) drives an app running on Skia, Impeller or Maui.Graphics the way it drives a
stock MAUI app: the visual tree with real bounds, screenshots of the window or one element, taps, drags, long presses,
swipes, scrolling, text entry and keys, the app's menus, and the drawn popups that have no MAUI element. Written once on
Platform.Maui.Drawn, like the Shiny controls, so all three backends get it on every host.

## How DevFlow is built (maui-labs main, 4f188c6)

- `Microsoft.Maui.DevFlow.Agent.Abstractions` + `Agent.Core` (both `net10.0;net11.0`, on nuget.org as
  `0.1.0-preview.17`): the HTTP/WebSocket server inside the app, broker registration (port 19223, `adb reverse` for
  Android), the MAUI visual tree walker, CSS selectors, and the commands. `MauiDevFlowAgentService` does everything it
  can through MAUI itself and leaves the platform to `protected virtual` hooks: `CreateTreeWalker`,
  `CaptureScreenshotAsync` / `CaptureElementScreenshotAsync` / `CaptureFullScreenAsync`, `TryNativeTap`,
  `TryNativePointTapAsync`, `TryNativePointDragAsync`, `TryNativeLongPress`, `TryNativeSwipe`, `TryNativePan`,
  `TryNativePinch`, `TryNativeScroll`, `GetWindowDisplayDensity`, `GetNativeWindowSize`, the native-element calls
  (`WalkNativeTree`, `HitTestNativeElements`, `GetNativeElementById`, `TryNativeElementTap`, ...), and menus
  (`IsNativeMenusSupported`, `GetNativeMenusAsync`, `InvokeNativeMenuAsync`). The walker's hook is
  `ResolveWindowBounds(VisualElement)`.
- `Microsoft.Maui.DevFlow.Agent`: the stock agent for net11.0-android/ios/maccatalyst/macos/tvos/windows. It reads
  UIKit/Android/AppKit/WinUI views from `Handler.PlatformView`.
- `Microsoft.Maui.DevFlow.Agent.Gtk` / `.WPF`: agents for the other backends: about 950 lines over `Agent.Core`
  (service, tree walker, `AddMauiDevFlowAgent()`), the model to follow here.
- Browser: not upstream yet. The broker tunnel for WebAssembly apps is maui-labs PR #887 (ours, open).

## Why the stock agent can't work on a drawn head

A drawn head swaps MAUI for its portable `net11.0` build, so `Handler.PlatformView` is a `SkiaView` / `ImpellerView` /
`MgView` node, not a UIView or Android View. With the stock agent, taps, bounds and screenshots all go through the
native view and find nothing. MAUI's own `VisualDiagnostics.CaptureAsPngAsync` has no portable implementation.
Phase 0 confirms what actually happens; this is expected, not yet observed.

What the backends already have, in each root (`SkiaRoot`, `ImpellerRoot`, `MgRoot`): `Snapshot()`, `HitTestWindow`,
`OnPointerPressed/Moved/Released/Canceled`, `OnPointerWheel`, `OnKeyDown/Up`, `OnTextInput`, `Focus`, and the
semantics monitor (`HitTest`, the accessible nodes of drawn-only UI). That is everything an agent needs, and input
sent there goes through the real gesture pipeline.

## Design

### 1. `IDrawnAutomation` in Platform.Maui.Drawn (backend-neutral)

A small interface that `IDrawnPlatform` exposes (`IDrawnPlatform.Automation`). Each adapter implements it over its
root, so the agent never names a backend type:

| Member | Backend side |
|---|---|
| `Windows` → `IDrawnAutomationWindow` (one per root) | the host's roots |
| `WindowFor(IView)` | the view's node → its root |
| `BoundsInWindow(IView)` | the node's absolute frame |
| `Density`, `Size` | the root's scale and logical size |
| `SnapshotPng(Rect? crop)` | `Snapshot()` encoded with the backend's codec |
| `Pointer(kind, id, point, device, buttons)` | `OnPointerPressed/Moved/Released/Canceled` |
| `Wheel(point, delta)` | `OnPointerWheel` |
| `Key(down/up, key, modifiers)`, `Text(text)` | `OnKeyDown/Up`, `OnTextInput` |
| `Focus(IView)` | `Focus(node)` |
| `Semantics()` / `SemanticHitTest(point)` / `SemanticAction(id, action)` | the semantics monitor |

Input is dispatched on the UI thread with a frame between steps, so gestures see real timing.

### 2. `Platform.Maui.Drawn.DevFlow` (new package, in this repo)

References `Microsoft.Maui.DevFlow.Agent.Core` from nuget.org and `Platform.Maui.Drawn`:

- `DrawnAgentService : MauiDevFlowAgentService` with the hooks above:
  - Screenshots: the window snapshot; for an element, the crop to its bounds. `SupportsScreenshotResolutionHints`
    false at first (see the SkiaSharp risk).
  - Taps: a press and release at the element's centre.
  - Point taps, drags, long presses, double taps, swipes and pans: pointer sequences.
  - Pinch and rotate: two touch pointers.
  - Scrolling: wheel deltas at the element.
  - Text entry: focus, then `Text`.
  - Density and window size: from the automation window.
  - `PlatformName`: the host (iOS, Android, macOS, Windows, Linux). The info says which backend draws.
- `DrawnVisualTreeWalker`:
  - `ResolveWindowBounds` from `BoundsInWindow`.
  - `PopulateNativeInfo` adds the node type, for example `SkiaLabel`.
- Native elements: the semantics nodes that have no MAUI element (drawn popups, context menus, picker sheets, menu
  bar items, toast rows). This goes through the public virtual native-element calls. The internal
  `RegisteredNativeElementRegistry` that the Gtk/WPF agents use is `InternalsVisibleTo` only.
- Menus: the drawn menu bar (`MenuBarItem`s) through `GetNativeMenusAsync` / `InvokeNativeMenuAsync`.
- `builder.AddMauiDevFlowAgent()`: the same name and broker registration as the Gtk agent. It starts when the first
  drawn window exists.

Why in this repo and not maui-labs: maui-labs would have to depend on Platform.Maui.Drawn (not on the dnceng feeds, so
its samples stay out of CI, as with tvOS). Here it ships with the drawn layer (`drawn-v` tags) and moves with the
backends. If a hook we need is internal, the fix is a small upstream PR that makes it public, not a fork.

### 3. Hosts

| Host | Notes |
|---|---|
| macOS | First target: fastest loop, broker on localhost. |
| iOS simulator | Localhost is shared with the Mac. Use the Bench sim (PosterBoard off). |
| Android emulator | The CLI's `adb reverse` for the broker port. Check the host's network security config allows cleartext to localhost in Debug. |
| Windows, Linux (Skia) | Plain localhost. Preferences keys from each host's store. |
| Browser (all three) | After #887 merges: the same `DrawnAgentService` over the tunnel transport. |

## Constraints and risks

- **Headless by construction.** Input goes into the roots, never through the OS, so a DevFlow tap on a drawn head
  never moves the real pointer.
- **Reflection.** Agent.Core uses reflection, about 95 call sites. That is fine for a Debug-only tool, but it must
  not leak into the backends. `Platform.Maui.Drawn.DevFlow` itself stays reflection-free (`NoReflection.props`), and
  apps reference it in Debug only (`Condition="'$(Configuration)' == 'Debug'"`).
- **SkiaSharp.** Agent.Core references SkiaSharp 3.119.2 to scale screenshots. Skia heads unify it to 4.159; check
  that `SKBitmap`/`SKImage` resizing still binds. Impeller and Maui.Graphics heads would carry SkiaSharp natives in
  Debug only for that. Turn resolution hints off if they cause trouble.
- **Preview API.** Agent.Core is `0.1.0-preview.N` and its protected surface moves. Pin the version and keep the
  subclass thin.
- **Version alignment.** Agent.Core builds against MAUI `$(DevFlowMauiMinVersion)` (11.0.10, same as ours today).

## Phases

0. **Spike (macOS, Skia).** SampleSkia.MacOS plus `Agent.Core` plus a minimal `DrawnAgentService`: tree, window
   screenshot, element tap. Confirm `maui devflow` sees the app, `tree` has bounds, `screenshot` and `tap` work. Note
   what the stock agent does on the same head.
1. **`IDrawnAutomation` in all three adapters, and the full service:** bounds, window and element screenshots, every
   gesture, scroll, text and keys, density.
2. **Drawn-only UI:** semantics-backed native elements, the menu bar.
3. **Every host:** iOS simulator, Android emulator, Windows, Linux. Each needs the agent to start and the broker to
   be reachable.
4. **Browser:** once maui-labs #887 merges.
5. **Verification and release:**
   - A scripted CLI tour of the gallery on each backend: tree, screenshot and tap on every page, headless.
   - DevFlow's own integration tests (`Microsoft.Maui.DevFlow.Agent.IntegrationTests`) against a drawn head where
     they apply.
   - Docs here and on shinylib.net; released with the drawn layer.

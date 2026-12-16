---
name: shiny-maui-devflow
description: Drive and inspect apps on the MAUI Platforms backends with MAUI DevFlow (dotnet/maui-labs) - Platform.Maui.Drawn.DevFlow adds a DevFlow agent to apps on the Skia, Impeller and Maui.Graphics backends (visual tree with window bounds, element screenshots, taps, gestures, scrolling and text entry injected straight into the drawn scene, headless-friendly) via AddMauiDevFlowAgent; Debug-only setup, identity and ports, CLI commands, host status, and what is not covered yet (DOM web backend, browser heads, Apple TV). Coming in the next release of the drawn layer
auto_invoke: true
triggers:
  - devflow
  - maui devflow
  - maui-devflow
  - devflow skia
  - devflow impeller
  - devflow drawn
  - inspect drawn maui app
  - automate skia maui app
  - ui tree drawn backend
  - Platform.Maui.Drawn.DevFlow
  - AddMauiDevFlowAgent
  - StartDevFlowAgent
  - Microsoft.Maui.DevFlow.Agent.Core
  - IDrawnAutomation
  - .mauidevflow
  - MauiDevFlowPort
  - MauiDevFlowSessionId
---

# MAUI DevFlow on MAUI Platforms backends

You are an expert in using [MAUI DevFlow](https://github.com/dotnet/maui-labs) (the `maui devflow` CLI and its MCP
server) with apps on shinyorg/mauiplatforms backends.

> **Status: coming in the next release.** `Platform.Maui.Drawn.DevFlow` ships with the drawn layer (`drawn-vX.Y.Z`
> tags), which has **no release on nuget.org yet**. Until it does, reference `src/Platform.Maui.Drawn.DevFlow` from a
> clone that contains it. It depends on DevFlow's preview `Microsoft.Maui.DevFlow.Agent.Core` (0.1.0-preview at the
> time of writing), so expect changes.

## When to Use This Skill

- An AI agent or developer needs the visual tree, screenshots or input on an app drawn by Skia, Impeller or
  Maui.Graphics
- The stock DevFlow agent finds nothing on a drawn head (it looks for UIKit/Android/AppKit views; a drawn app has one
  canvas)
- For stock .NET MAUI apps (native handlers), use the stock DevFlow agent and the `maui-ai-debugging` skill instead

## Setup (drawn backends)

```xml
<!-- Debug only: DevFlow's agent core uses reflection and is for development -->
<ItemGroup Condition="'$(Configuration)' == 'Debug'">
  <PackageReference Include="Platform.Maui.Drawn.DevFlow" Version="*-*" />
</ItemGroup>
```

```csharp
#if DEBUG
using Microsoft.Maui.Platform.Drawn.DevFlow;
#endif

builder
    .UseMauiAppSkiaMacOS(_ => new App())
    .UseDrawnSkia();             // the backend's drawn adapter first (UseDrawnImpeller(), UseDrawnGraphics())
#if DEBUG
builder.AddMauiDevFlowAgent();   // optional: AddMauiDevFlowAgent(options => { ... }) with DevFlow's AgentOptions
#endif
```

The agent registers with DevFlow's broker and starts when the first window appears (`app.StartDevFlowAgent()` starts
it earlier). Identity (project, TFM, session id, port) comes from the package's build targets: a `.mauidevflow` file in
the project directory, `-p:MauiDevFlowPort=<port>`, `-p:MauiDevFlowSessionId=<id>` (or the `MAUI_DEVFLOW_SESSION_ID`
environment variable); default port 9223. Values are written into a generated module initializer (no reflection) and
the session id into the Android manifest / iOS Info.plist.

## Using it

```bash
maui devflow list
maui devflow ui tree
maui devflow ui screenshot --output home.png
maui devflow ui screenshot --id <elementId> --output button.png   # cropped to the element
maui devflow ui tap FlyoutToggle
maui devflow ui fill MenuFilter "slider"
maui devflow ui scroll --element <id> --dy 300
maui devflow ui gesture swipe --element <id> --direction up
```

For the rest of the DevFlow workflow (installing the CLI, the broker, `wait`, build-deploy-inspect loops, simulators
and emulators) follow the `maui-ai-debugging` skill.

How input works:
- Input is injected into the drawn scene, never through the OS: no real pointer moves, the window needn't be in front,
  and headless simulators/emulators work. Prefer this over screen automation.
- **Taps** land at the element's centre only if input there reaches it (no tapping through overlays); otherwise DevFlow
  falls back to MAUI-level actions (`Button.SendClicked`). Touch on iOS/Android, mouse elsewhere.
- **Gestures** (drag, swipe, pan, pinch, rotate, long press, double tap) are timed touch sequences; views with MAUI
  gesture recognizers are driven by DevFlow directly.
- **Scrolling:** `ScrollView` via `ScrollToAsync`; other scrollables get a mouse wheel at their centre. Positive `--dy`
  moves toward the end.
- **Text:** `fill`/`clear` set the entry's MAUI `Text`.
- **Screenshots** render the window's scene (no status bar or system UI).

## Host status

| Host | State |
|---|---|
| iOS simulator | Verified on Skia, Impeller and Maui.Graphics |
| macOS, Android, Windows, Linux | Built; same agent code. Android: forward the agent port as for any DevFlow app |
| Browser (drawn web heads) | Off: needs DevFlow's broker tunnel (dotnet/maui-labs#887) |

Not yet: drawn-only UI without a MAUI element (menus, popups, picker drop-downs), the menu bar (`ui menu`), key presses
beyond text entry.

## Other backends

- **DOM web backend (`Platform.Maui.Web`):** no DevFlow agent yet; only a plan exists
  (`docs/web/plans/devflow.md`). Inspect it with the browser's own dev tools / headless Chrome instead.
- **Apple TV (`Platform.Maui.TvOS`):** DevFlow's stock agent (`Microsoft.Maui.DevFlow.Agent`) has a `net11.0-tvos`
  build, but it hasn't been verified against this backend. Say so if you suggest it.

## Code Generation Rules

1. Reference the package conditioned on Debug and wrap `AddMauiDevFlowAgent()` (and its `using`) in `#if DEBUG`.
2. Call it after the drawn adapter (`UseDrawnSkia/Impeller/Graphics`), which it needs.
3. Don't add the stock `Microsoft.Maui.DevFlow.Agent` (or the older `Redth.MauiDevFlow.Agent`) to a drawn head; it
   can't see drawn views.
4. Never automate a drawn app by moving the real mouse or posting OS input; DevFlow's injected input is headless.

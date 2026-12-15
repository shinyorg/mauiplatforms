# MAUI DevFlow on the drawn backends

`Platform.Maui.Drawn.DevFlow` lets [MAUI DevFlow](https://github.com/dotnet/maui-labs) (`maui devflow`, and its MCP
server) drive an app running on Skia, Impeller or Maui.Graphics. It provides the visual tree with window bounds,
screenshots of the window or of one element, taps, drags, long presses, swipes, pans, pinches, rotations, scrolling and
text entry. It is written once on Platform.Maui.Drawn, so one agent serves every drawn backend on every host.

DevFlow's stock agents can't do this on a drawn head. They look for UIKit, Android or AppKit views behind each MAUI
element, and a drawn app has one canvas. This agent is DevFlow's portable `Microsoft.Maui.DevFlow.Agent.Core` with
the platform parts answered by the drawn scene, through `IDrawnPlatform.Automation`.

## Setup

Reference the package in Debug builds only. It brings DevFlow's agent core, which uses reflection and is meant for
development.

```xml
<ItemGroup Condition="'$(Configuration)' == 'Debug'">
    <PackageReference Include="Platform.Maui.Drawn.DevFlow" Version="..." />
</ItemGroup>
```

```csharp
// after the backend and its drawn adapter (UseDrawnSkia(), UseDrawnImpeller() or UseDrawnGraphics())
#if DEBUG
builder.AddMauiDevFlowAgent();
#endif
```

The agent registers with DevFlow's broker, takes the port it is given, and starts when the app's first window appears.
After that, `maui devflow list` shows the app, and the `ui` commands work against it:

```
maui devflow ui tree
maui devflow ui screenshot --output home.png
maui devflow ui tap FlyoutToggle
maui devflow ui fill MenuFilter "slider"
maui devflow ui scroll --element <id> --dy 300
maui devflow ui gesture swipe --element <id> --direction up
```

The package's build targets give the app its DevFlow identity: the project, target framework, session id and port,
the same values the stock agent's targets produce. They come from `.mauidevflow`, `-p:MauiDevFlowPort`, or
`-p:MauiDevFlowSessionId`. The targets write these values into a generated module initializer instead of assembly
metadata, so reading them needs no reflection. They also add the session id to the Android manifest and the iOS
Info.plist, as DevFlow's targets do.

## How input works

Input goes straight into the drawn scene (`IDrawnAutomationWindow`), never through the operating system. A tap from
DevFlow doesn't move the real pointer or need the window in front, and it works on a headless simulator or emulator.

- **Taps** press and release at the element's centre, but only if input there would reach the element. A view hidden
  under another one isn't tapped through it. If the press can't reach the element, DevFlow falls back to its own
  MAUI-level actions (such as `Button.SendClicked`). Taps use touch on iOS and Android, and the mouse elsewhere.
- **Gestures** (drag, swipe, pan, pinch, rotate, long press, double tap) are touch pointer sequences in timed steps, so
  the scene's gesture recognizers see real movement and time. A fast swipe flings a scroll view, as a finger does. When
  a MAUI gesture recognizer is attached, DevFlow drives it directly as it does everywhere, and this agent isn't
  involved.
- **Scrolling**: a `ScrollView` scrolls through `ScrollToAsync`. Other views (CollectionView, ListView, and anything
  that scrolls on its own) get a mouse wheel at their centre. Positive `--dy` moves toward the end of the content.
- **Text**: `fill` and `clear` set the entry's MAUI `Text`, which the drawn editor shows.

## Screenshots

`ui screenshot` renders the window's scene at its own scale and returns a PNG. With `--id` or `--selector`, the PNG is
cropped to the element's window bounds. The agent doesn't capture the screen, so system UI such as the status bar
isn't included.

## Hosts

| Host | State |
|---|---|
| iOS simulator | Verified on Skia, Impeller and Maui.Graphics: tree, screenshots, tap, fill, scroll, swipe, drag |
| macOS, Android, Windows, Linux | Built. The agent code is the same on every host |
| Browser | Not yet: the agent is turned off in the browser. It needs DevFlow's broker tunnel (dotnet/maui-labs#887) |

On Android, forward the agent's port as for any DevFlow app (`maui devflow` does this when it knows the device).

## Not yet

- Drawn-only UI with no MAUI element, such as menus, popups and pickers' drop-downs (the plan's phase 2: the semantics
  tree as DevFlow "native elements").
- The app's menu bar (`ui menu`).
- Key presses beyond text entry. `IDrawnAutomationWindow` has `KeyDown`, `KeyUp` and `TextInput`, but DevFlow's core
  doesn't ask for keys yet.

The full design and phases are in [devflow-plan.md](devflow-plan.md).

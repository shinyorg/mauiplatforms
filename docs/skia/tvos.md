# tvOS (preview)

`Platform.Maui.Skia` has a `net11.0-tvos` target: the iOS host built for Apple TV, drawing the whole app with Skia
on Metal, and navigated with the Siri Remote. It is in the same package as the other hosts and builds on a Mac with the
`tvos` workload (set `SkiaTvOS=false` to leave it out). Skia is the only drawn backend with a tvOS host so far:
Impeller's native build has no tvOS archives yet, and Microsoft.Maui.Graphics ships no tvOS build (no CoreGraphics
canvas) for Platform.Maui.Graphics to draw with.

## An app

```xml
<TargetFrameworks>net11.0-tvos</TargetFrameworks>
...
<PackageReference Include="Platform.Maui.Skia" Version="..." />
<!-- MAUI's Essentials has no tvOS build: these are the tvOS ones (device info, preferences, secure storage, ...). -->
<PackageReference Include="Platform.Maui.Essentials.TvOS" Version="..." />
```

```csharp
public class App : IosSkiaApplication
{
	protected override MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiAppSkiaIos(_ => new MyApp())
			.UseTvOSEssentials();
		return builder.Build();
	}
}

public static class Program
{
	public static void Main(string[] args) => IosSkiaApplication.Run<App>(args);
}
```

The Info.plist needs `UIDeviceFamily` 3 (Apple TV); the package merges in the scene manifest, as on iOS. The
gallery's tvOS head is `samples/SampleSkia/SampleSkia` on `net11.0-tvos`
(`Platforms/TvOS`):

```bash
dotnet build samples/SampleSkia/SampleSkia -f net11.0-tvos -r tvossimulator-arm64
xcrun simctl install <apple-tv-simulator> samples/SampleSkia/SampleSkia/bin/Debug/net11.0-tvos/tvossimulator-arm64/SampleSkia.app
SIMCTL_CHILD_SKIA_FOCUS=down,down,left SIMCTL_CHILD_SKIA_SNAPSHOT=/tmp/tv.png xcrun simctl launch <apple-tv-simulator> org.shiny.skia.sample
```

(`SKIA_FOCUS` moves focus as the remote would, one step every half second, and logs each `[focus]` step.)

## The Siri Remote

tvOS has no pointer: the drawn scene is navigated by focus (`Platforms/TvOS/TvRemote.cs`).

- **Arrows** (clicks on the clickpad's edges, the d-pad on newer remotes and game controllers) and **swipes** on the
  touch surface go to the focused view first, as arrow keys: a slider or stepper changes its value, a list moves between
  its items. When nothing takes one, focus moves to the nearest view that way (`SkiaRoot.MoveFocus(direction)`): views
  in line with the focused one first, else by distance weighted towards the direction, as Android's focus finder. The
  focused view is scrolled into view. A text field doesn't take the arrows (its caret would keep focus in it).
- **Select** presses the focused view (Enter: a button clicks, a tap gesture fires). On a text field it opens tvOS's
  full-screen keyboard; focus moving onto a field doesn't.
- **Menu** closes the top dialog, menu or popup (what Escape closes), else MAUI's window goes back (pops a page). With
  nothing to go back from, tvOS shows the home screen.

`SkiaRoot.MoveFocus` is public, for any host driven by a remote or pad; nothing else calls it, so the arrow keys keep
their meaning on the other hosts.

## What Apple TV doesn't have

| | On tvOS |
|---|---|
| WebView, HybridWebView | Nothing shown (no WebKit) |
| CameraView | No camera (no AVCaptureSession) |
| Clipboard | In the app only (no system pasteboard) |
| Drops from other apps, the edit menu, hover | None |
| Status bar, home indicator, keyboard avoidance | None (the keyboard is full screen) |
| Touch | The remote's touch surface moves focus; there are no touches on the screen |

MediaElement and VideoText play with AVPlayer, as on iOS. VoiceOver reads the drawn scene through the iOS host's
accessibility bridge.

## Not done yet

- tvOS-style focus visuals (the lift and parallax of a focused item): focus shows the drawn controls' standard focus
  ring, which is thin from across a room.
- Text entry with the full-screen keyboard is untested, as are the remote's presses themselves (the simulator can't
  send them from the command line; `SKIA_FOCUS` drives `SkiaRoot.MoveFocus` directly).
- A Top Shelf extension, and tvOS layouts in the gallery (it shows its desktop layout at 1920×1080).

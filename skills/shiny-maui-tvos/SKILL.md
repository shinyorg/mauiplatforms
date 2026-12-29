---
name: shiny-maui-tvos
description: Set up a .NET MAUI app on Apple TV with Platform.Maui.TvOS - native UIKit views driven by the Siri Remote focus engine - net11.0-tvos project, Main.cs and the TvOSMauiApplication delegate, UseTvOSMauiApp and tvOS Essentials, running on simulators and devices, focus model (TapGestureRecognizer, CollectionView, Menu), supported controls, lifecycle events, and the Shiny.Maui.Controls.TvOS controls with Top Shelf, Now Playing and game controllers
auto_invoke: true
triggers:
  - maui tvos
  - maui apple tv
  - apple tv maui
  - tvos app .net
  - siri remote maui
  - Platform.Maui.TvOS
  - Platform.Maui.Essentials.TvOS
  - net11.0-tvos
  - TvOSMauiApplication
  - UseTvOSMauiApp
  - UseTvOSEssentials
  - AddTvOS
  - Shiny.Maui.Controls.TvOS
  - Shiny.Maui.Controls.TvOS.TopShelf
  - UseShinyTvControls
  - TvControlsOptions
  - ShinyTopShelfProvider
  - ITopShelfStore
  - TopShelfLinks
  - top shelf
  - TvFocus
  - FocusGuide
  - RemoteCatcher
  - PosterCard
  - LockupCard
  - ShelfView
  - HeroBanner
  - ProgramGuide
  - TransportBar
  - TvSidebar
  - INowPlayingService
  - ITvGamepad
  - CollectionViewHandler.FocusInset
---

# Shiny MAUI Apple TV (Platform.Maui.TvOS)

You are an expert in `Platform.Maui.TvOS`, a .NET MAUI backend for Apple TV: every control is a native UIKit view, and
the Siri Remote moves the tvOS focus engine between them.

## When to Use This Skill

- Create a MAUI app for Apple TV or add tvOS to an app
- Design pages for focus and the remote
- Use the Apple TV controls (cards, shelves, program guide, player chrome), Top Shelf, Now Playing or game controllers

## Library Overview

**GitHub**: https://github.com/shinyorg/mauiplatforms (readme, docs/tvos-controls) · **Docs**: https://shinylib.net/mauiplatforms/

| Package | Purpose |
|---|---|
| `Platform.Maui.TvOS` | The backend (`net11.0-tvos`) |
| `Platform.Maui.Essentials.TvOS` | AppInfo, DeviceInfo, Connectivity, DeviceDisplay, FileSystem, Preferences (NSUserDefaults), SecureStorage, TextToSpeech, Clipboard (in-process) |
| `Shiny.Maui.Controls.TvOS` | Remote-first controls and Shiny.Maui.Controls adapted for tvOS (controls-v family, latest 1.0.0-beta.1) |
| `Shiny.Maui.Controls.TvOS.TopShelf` | Library for the Top Shelf app extension |

Backend version: its own `tvos-vX.Y.Z` tags (up to `v0.9.4-beta` it was released by the web packages' `vX.Y.Z` tags). Prerelease.

Requirements: a Mac with the .NET 11 SDK, Xcode (tvOS SDK and Apple TV simulator), `dotnet workload install tvos`.
No MAUI workload. **Build and run from the command line**: Rider and Visual Studio don't build `net11.0-tvos`.

## Setup

### 1. `MyTvApp.csproj`

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0-tvos</TargetFramework>
    <OutputType>Exe</OutputType>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <SupportedOSPlatformVersion>16.0</SupportedOSPlatformVersion>
    <!-- Become the generated Info.plist's name, bundle id and versions. -->
    <ApplicationTitle>My TV App</ApplicationTitle>
    <ApplicationId>com.example.mytvapp</ApplicationId>
    <ApplicationDisplayVersion>1.0</ApplicationDisplayVersion>
    <ApplicationVersion>1</ApplicationVersion>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Platform.Maui.TvOS" Version="*-*" />
    <PackageReference Include="Platform.Maui.Essentials.TvOS" Version="*-*" />
    <!-- Only when the app has *.xaml files: -->
    <!-- <PackageReference Include="Microsoft.Maui.Controls" Version="11.0.10" /> -->
  </ItemGroup>
</Project>
```

Don't set `UseMaui`. The SDK generates `Info.plist` (Apple TV, tvOS 16+), so none is needed until you add keys.

### 2. `Main.cs`, the app delegate and `MauiProgram.cs`

```csharp
using UIKit;

namespace MyTvApp;

public static class Program
{
    static void Main(string[] args) => UIApplication.Main(args, null, typeof(MyTvOSApp));
}
```

```csharp
using Foundation;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.TvOS.Hosting;

namespace MyTvApp;

[Register(nameof(MyTvOSApp))]
public class MyTvOSApp : TvOSMauiApplication
{
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
```

```csharp
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.TvOS.Hosting;

namespace MyTvApp;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseTvOSMauiApp(_ => new App());   // instead of UseMauiApp<App>()
        // Optional Essentials (0.9.3+): registers the implementations; MAUI fills AppInfo.Current, Preferences.Default... at Build().
        builder.UseTvOSEssentials();
        return builder.Build();
    }
}
```

`TvOSMauiApplication` hosts the window in a UIScene (required by the tvOS 27 SDK) set up in code: no scene manifest.

### 3. Run

```bash
dotnet run --list-devices            # Apple TV simulators and paired devices
dotnet run --device <identifier>     # builds, installs and launches
```

With one simulator, `dotnet run` alone works. Don't use `dotnet build -t:Run` (it launches the last build, possibly
stale). Devices need pairing in Xcode and a provisioning profile.

## Designing for the remote

- Buttons, switches, pickers, sliders and entries are focusable and lift when focused.
- **Any view with a `TapGestureRecognizer`** (a `Border` card, a layout) becomes focusable; Select raises `Tapped` /
  `Command`. A focused `Border` shows a ring along its shape.
- CollectionView items are focusable cells; Select picks the item and raises taps on the template root. Templates get
  `Selected` and `Focused` visual states. `CollectionViewHandler.FocusInset` leaves room so focused items aren't clipped.
- `view.Focus()` moves focus. **Menu** pops the current `NavigationPage` page (leaves the app from the root).
  Tabs switch as focus moves along the tab bar.
- Dialogs (`DisplayAlertAsync`, `DisplayActionSheetAsync`, `DisplayPromptAsync`) are `UIAlertController`s.

Supported: ContentPage, NavigationPage, TabbedPage, modal pages; Label, Button, Entry, Picker, Slider, Switch,
SearchBar, ActivityIndicator, ProgressBar, Image, Map (display only); CollectionView (virtualized), CarouselView;
all layouts; GraphicsView (CoreGraphics), Shapes, shadows, linear/radial gradients; Tap gestures.
**Not available**: Shell, FlyoutPage, ImageButton, Editor, Stepper, CheckBox, RadioButton, DatePicker, TimePicker,
WebView, ListView, TableView, IndicatorView, RefreshView, SwipeView, pan/swipe/pinch/pointer gestures. Don't generate
them for tvOS.

## Lifecycle

```csharp
builder.ConfigureLifecycleEvents(events => events.AddTvOS(tvOS => tvOS
    .FinishedLaunching(app => { })
    .OnActivated(app => { })
    .DidEnterBackground(app => { })
    .OpenUrl((app, url) => { /* NSUrl: deep links, e.g. from Top Shelf */ })));
```

Also `OnResignActivation`, `WillEnterForeground`, `WillTerminate`.

`Window.Activated/Deactivated/Stopped/Resumed` follow the app's activation and background state.

## Shiny controls for Apple TV

```csharp
builder.UseTvOSMauiApp(_ => new App());
builder.UseShinyTvControls();   // namespace Shiny; calls UseShinyControls() too
// or: builder.UseShinyTvControls(configureShiny: null, configure: o => o.TopShelfAppGroup = "group.com.example.mytvapp");
```

Controls and Top Shelf/Now Playing/game controller setup: `reference/tv-controls.md`.

## Code Generation Rules

1. `net11.0-tvos`, `OutputType Exe`, `SupportedOSPlatformVersion` 16.0, both packages; never `UseMaui`.
2. `builder.UseTvOSMauiApp(_ => new App())`, then `builder.UseTvOSEssentials()` (`using Microsoft.Maui.Essentials.TvOS;`;
   a builder extension since 0.9.3); read the Essentials facades only after `Build()`.
3. The app delegate is `[Register(nameof(X))]` and derives from `TvOSMauiApplication`; `Main` passes its type to
   `UIApplication.Main`.
4. Every interactive element must be focusable: use Buttons or add a `TapGestureRecognizer`; leave spacing for focus
   growth.
5. Use NavigationPage/TabbedPage, not Shell. Use CollectionView, not ListView/TableView.

## Reference Files

- `reference/tv-controls.md` - Shiny.Maui.Controls.TvOS controls, Top Shelf extension project, Now Playing, game controllers

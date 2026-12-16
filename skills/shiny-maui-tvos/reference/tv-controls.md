# Shiny.Maui.Controls.TvOS

Remote-first controls for `Platform.Maui.TvOS`. Package `Shiny.Maui.Controls.TvOS` (`net11.0-tvos`), released with the
repo's other `Shiny.Maui.Controls.*` packages by `controls-vX.Y.Z` tags; the first release (1.0.0-beta.1) is pending,
so until it's on nuget.org reference `src/Shiny.Maui.Controls.TvOS/Shiny.Maui.Controls.TvOS.csproj` from a clone.
Controls live in `Shiny.Maui.Controls.TvOS`; the registration is in `Shiny`.

```csharp
var builder = MauiApp.CreateBuilder();
builder.UseTvOSMauiApp<App>();
builder.UseShinyTvControls();   // calls UseShinyControls() too, then the tvOS controls and handlers
```

`UseShinyTvControls(Action<ShinyControlConfiguration>? configureShiny = null, Action<TvControlsOptions>? configure = null)`;
`TvControlsOptions`: `Theme` (`TvTheme`), `ImageLoader` (`ITvImageLoader`), `TopShelfAppGroup`.

| Area | Controls | Repo doc |
|---|---|---|
| Focus and the remote | `TvFocus` (effects, preferred focus: `TvFocus.SetIsPreferred(view, true)`), `FocusGuide`, `RemoteCatcher`, `TvRemote` | `docs/tvos-controls/focus.md` |
| Cards, shelves, hero | `PosterCard`, `LockupCard`, `MonogramView`, `CaptionButton` (TVUIKit), `ITvDigitEntry`, `ShelfView`, `ShelfStack`, `HeroBanner`, `ArtworkView`; items as `TvMediaItem` | `docs/tvos-controls/cards-shelves.md` |
| Program guide | `ProgramGuide`, `MiniGuide` | `docs/tvos-controls/guide.md` |
| Player and navigation | `TransportBar`, `PlayerInfoOverlay`, `TvGlassView`, `MultiviewGrid`, `TvSidebar`, `TvTabStrip` | `docs/tvos-controls/player-navigation.md` |
| Adapted Shiny controls | dialogs, toasts, overlays, chips, avatars, table view, wizard, carousel/staggered/virtualized grids, `TvGlass`, `TvMarquee`, `TvFocusTrap` | `docs/tvos-controls/adapted.md` |
| System | Top Shelf, `INowPlayingService`, `ITvGamepad` / `TvGamepad.Map` | `docs/tvos-controls/system.md` |

Read the repo doc for a control's properties before generating it; don't guess property names.

```csharp
var card = new PosterCard
{
    Image = show.PosterUrl,
    Title = show.Title,
    Subtitle = show.Genre,
    Badge = "4K",
    Progress = 0.4,
};
card.Clicked += (_, _) => Open(show);
TvFocus.SetIsPreferred(card, true);
```

## Now Playing (`INowPlayingService`, from DI)

```csharp
nowPlaying.SkipInterval = TimeSpan.FromSeconds(15);
await nowPlaying.SetAsync(new NowPlayingInfo
{
    Title = e.Title, Artist = e.ShowTitle, ArtworkUrl = e.StillUrl,
    Duration = e.Duration, Elapsed = TimeSpan.Zero, Rate = 1,
});
nowPlaying.Handle(NowPlayingCommand.Seek, args => player.Seek(args.Position!.Value));
nowPlaying.UpdatePlayback(player.Position, player.IsPlaying ? 1 : 0);   // on play/pause/seek only
nowPlaying.Clear();
```

The Control Center tile shows for audio only; the simulator never shows it (test on a device).

## Game controllers (`ITvGamepad`, from DI)

Controllers already drive focus (D-pad/stick move, A selects, B goes back). For the rest:
`gamepad.ButtonChanged += (s, e) => { if (e.Button == TvGamepadButton.RightTrigger && e.IsPressed) ... }`
(unsubscribe in `OnDisappearing`), `Controllers`, `ControllerConnected/Disconnected`, `IsPressed(button)`.
Shortcuts: `TvGamepad.Map(page, TvGamepadButton.LeftShoulder, viewModel.PreviousTabCommand)`.

## Top Shelf

The app publishes through `ITopShelfStore` (namespace `Shiny.Maui.Controls.TvOS`) into an App Group; a Top Shelf
extension built on `Shiny.Maui.Controls.TvOS.TopShelf` reads it.

```csharp
public class HomeViewModel(ITopShelfStore topShelf)
{
    public Task PublishAsync(IEnumerable<Show> continueWatching) => topShelf.SetSectionsAsync(
    [
        new TopShelfSection
        {
            Title = "Continue Watching",
            Shape = TopShelfImageShape.Landscape,
            Items = continueWatching.Select(s => new TopShelfItem
            {
                Id = s.Id,
                Title = s.Title,
                ImageUrl = s.StillUrl,
                PlaybackProgress = s.Progress,
                PlayUrl = TopShelfLinks.Play("myapp", s.Id),
                DisplayUrl = TopShelfLinks.Display("myapp", s.Id),
            }).ToList(),
        },
    ]);
}
```

Store members: `SetCarouselAsync`, `SetSectionsAsync`, `ClearAsync`, `GetCurrentAsync`, `AppGroup`, `IsAvailable`,
`FilePath`, `LinkOpened`, `LastLink` (cold start). Model types (`TopShelfSection`, `TopShelfItem`, `TopShelfCarousel`,
`TopShelfLinks`, ...) are in `Shiny.Maui.Controls.TvOS.TopShelf`.

App Group: `UseShinyTvControls(configure: o => o.TopShelfAppGroup = "group.com.mycompany.myapp")`, or the
`ShinyTopShelfAppGroup` key in the app's Info.plist. Deep links: register a scheme under `CFBundleURLTypes`; handle
`topShelf.LinkOpened` (`link.Action == TopShelfLinkAction.Play`, `link.Id`) or parse in
`events.AddTvOS(tv => tv.OpenUrl((app, url) => { if (TopShelfLinks.Parse(url, "myapp") is { } link) { ... } }))`.

### The extension project

```xml
<!-- MyApp.TopShelf.csproj -->
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0-tvos</TargetFramework>
    <OutputType>Library</OutputType>
    <IsAppExtension>true</IsAppExtension>
    <SupportedOSPlatformVersion>16.0</SupportedOSPlatformVersion>
    <ApplicationId>com.mycompany.myapp.topshelf</ApplicationId>   <!-- app id + suffix -->
    <MtouchLink Condition="'$(Configuration)' == 'Release'">Full</MtouchLink>
  </PropertyGroup>
  <ItemGroup>
    <CustomEntitlements Include="com.apple.security.application-groups" Type="StringArray" Value="group.com.mycompany.myapp" />
    <PackageReference Include="Shiny.Maui.Controls.TvOS.TopShelf" Version="*-*" />
  </ItemGroup>
</Project>
```

```xml
<!-- in MyApp.csproj -->
<ItemGroup>
  <ProjectReference Include="..\MyApp.TopShelf\MyApp.TopShelf.csproj" IsAppExtension="true" />
  <CustomEntitlements Include="com.apple.security.application-groups" Type="StringArray" Value="group.com.mycompany.myapp" />
</ItemGroup>
```

Extension `Info.plist`:

```xml
<key>CFBundlePackageType</key>
<string>XPC!</string>
<key>NSExtension</key>
<dict>
    <key>NSExtensionPointIdentifier</key>
    <string>com.apple.tv-top-shelf</string>
    <key>NSExtensionPrincipalClass</key>
    <string>TopShelfProvider</string>
</dict>
<key>ShinyTopShelfAppGroup</key>
<string>group.com.mycompany.myapp</string>
```

```csharp
using Foundation;
using ObjCRuntime;
using Shiny.Maui.Controls.TvOS.TopShelf;

[Register("TopShelfProvider")]
public class TopShelfProvider : ShinyTopShelfProvider
{
    public TopShelfProvider() { }
    protected TopShelfProvider(NativeHandle handle) : base(handle) { }
}
```

Signing: on devices the App Group must be in both provisioning profiles. On the simulator there is no profile, so
both projects turn the requirement off in a target (the runtime identifier isn't known in the project body):

```xml
<Target Name="_TopShelfSimulatorSigning" BeforeTargets="_DetectSigningIdentity"
        Condition="$(RuntimeIdentifier.StartsWith('tvossimulator'))">
  <PropertyGroup>
    <CodesignRequireProvisioningProfile>false</CodesignRequireProvisioningProfile>
  </PropertyGroup>
</Target>
```

Complete example: `samples/SampleTv` and `samples/SampleTv.TopShelf`.

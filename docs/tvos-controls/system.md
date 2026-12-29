# System integration: Top Shelf, Now Playing, game controllers

Three services that connect a MAUI app to the rest of Apple TV: the Top Shelf above the app on the Home screen, the
system Now Playing view (Control Center, Siri), and game controllers. `UseShinyTvControls()` registers all three.

| Service | Code | Demo (SAMPLETV_PAGE) |
|---|---|---|
| `ITopShelfStore` | `src/Shiny.Maui.Controls.TvOS/TopShelf/`, `src/Shiny.Maui.Controls.TvOS.TopShelf/` | `top-shelf` |
| `INowPlayingService` | `src/Shiny.Maui.Controls.TvOS/NowPlaying/` | `now-playing` |
| `ITvGamepad`, `TvGamepad` | `src/Shiny.Maui.Controls.TvOS/Gamepad/` | `gamepad` |

## Top Shelf

When people put the app in the top row of the Home screen, tvOS fills the screen above it with the app's Top Shelf
content. That content comes from a separate process, a Top Shelf app extension (`TVTopShelfContentProvider`), so
the app and the extension share it through an App Group container:

```
app ── ITopShelfStore ──> <App Group>/Library/Application Support/Shiny/topshelf.json ──> ShinyTopShelfProvider (extension) ──> Home screen
```

The model, the JSON (System.Text.Json source generation, no reflection) and the provider are in
`Shiny.Maui.Controls.TvOS.TopShelf`, a small library with no MAUI dependency, so the extension stays small and quick
to load. The controls package references it, so apps get the same types.

### The model

| Type | |
|---|---|
| `TopShelfDocument` | What the store writes: `Kind` (`None`, `Carousel`, `Sectioned`), `Carousel` or `Sections`, `UpdatedAt`. |
| `TopShelfCarousel` | The cinematic full-screen carousel: `Style` (`Actions`: title and buttons, `Details`: summary, genre, duration, attributes) and `Items`. |
| `TopShelfCarouselItem` | `Id`, `Title`, `ContextTitle` ("Continue Watching"), `Summary`, `Genre`, `Duration`, `CreationDate`, `ImageUrl` / `ImageUrl2x` (1920 x 1080 / 3840 x 2160), `PreviewVideoUrl` (plays muted behind the item), `PlayUrl`, `DisplayUrl`, `MediaOptions` (4K, HDR, Dolby Vision, Atmos, CC, SDH, AD badges), `Attributes` ("Starring" = [...]). |
| `TopShelfSection` | A row: `Title`, `Shape` (`Poster` 404 x 608, `Square` 308 x 308, `Landscape` 548 x 308, at 1x) and `Items`. |
| `TopShelfItem` | `Id`, `Title`, `ImageUrl` / `ImageUrl2x`, `PlayUrl`, `DisplayUrl`, `PlaybackProgress` (0..1, draws a progress bar). |
| `TopShelfJson` | The document's JSON (`Serialize`, `Deserialize`), written and read without reflection. |
| `TopShelfStorage` | Reads and writes the document in the App Group container (`GetFilePath`, `Read`, `ReadJson`, `Write`, `Delete`). |
| `TopShelfContentBuilder` | Turns a document into `TVTopShelfCarouselContent` or `TVTopShelfSectionedContent`. |
| `ShinyTopShelfProvider` | The extension's content provider: reads the document and builds the content. Override `AppGroup` or `CreateContent` to change either. |
| `TopShelfLinks` | Builds and parses the deep links items open: `Play(scheme, id)`, `Display(scheme, id)`, `Parse(url, scheme?)` returns a `TopShelfLink(Action, Id, Url)` or null. |

### Publishing from the app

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

`ITopShelfStore`:

| Member | |
|---|---|
| `SetCarouselAsync(carousel)` | Publishes the cinematic carousel. |
| `SetSectionsAsync(sections)` | Publishes rows of artwork. |
| `ClearAsync()` | Removes the dynamic content; tvOS shows the app's static Top Shelf image again. |
| `GetCurrentAsync()` | Reads back what is published (what the extension will read). |
| `AppGroup`, `IsAvailable`, `FilePath` | The App Group, whether its container can be reached, and the document's path. |
| `LinkOpened`, `LastLink` | A Top Shelf item opened the app. `LastLink` keeps the newest one for a cold start, when no page is listening yet. |

Each publish writes the document atomically and calls `TVTopShelfContentProvider.DidChange()`, so tvOS asks the
extension again.

The App Group comes from `TvControlsOptions.TopShelfAppGroup`, or else from `ShinyTopShelfAppGroup` in the app's
Info.plist (the extension reads the same key from its own Info.plist):

```csharp
builder.UseShinyTvControls(configure: o => o.TopShelfAppGroup = "group.com.mycompany.myapp");
```

### Deep links

Top Shelf items open urls. Register a scheme under `CFBundleURLTypes` in the app's Info.plist; the urls come back
through the tvOS `OpenUrl` lifecycle event (warm and cold starts), which the store already listens to:

```csharp
topShelf.LinkOpened += (_, link) =>
{
    if (link.Action == TopShelfLinkAction.Play)
        player.Play(link.Id);
    else
        navigation.ShowDetails(link.Id);
};
if (topShelf.LastLink is { } coldStart) { /* the app was launched by an item */ }
```

Or parse urls yourself from the lifecycle event:

```csharp
events.AddTvOS(tvOS => tvOS.OpenUrl((app, url) =>
{
    if (TopShelfLinks.Parse(url, "myapp") is { } link) { ... }
}));
```

### The extension project

Trim the extension fully in Release (`<MtouchLink>Full</MtouchLink>`): a CoreCLR simulator build doesn't trim by
default, and SampleTv's appex carried the whole BCL and an untrimmed `Microsoft.tvOS.dll`, 43 MB. Trimmed it is
9.3 MB, 5 MB of that the runtime (`libcoreclr.dylib`), and the Home screen still loads its carousel. The model and
`ShinyTopShelfProvider` are trim-safe (source-generated JSON, no reflection).

A .NET app extension is a class library with `IsAppExtension`, referenced from the app with `IsAppExtension="true"`;
the build embeds it as `MyApp.app/PlugIns/<name>.appex`. `samples/SampleTv.TopShelf` is a complete one:

```xml
<!-- MyApp.TopShelf.csproj -->
<PropertyGroup>
    <TargetFramework>net11.0-tvos</TargetFramework>
    <OutputType>Library</OutputType>
    <IsAppExtension>true</IsAppExtension>
    <!-- the app's bundle id plus a suffix -->
    <ApplicationId>com.mycompany.myapp.topshelf</ApplicationId>
</PropertyGroup>
<ItemGroup>
    <CustomEntitlements Include="com.apple.security.application-groups" Type="StringArray" Value="group.com.mycompany.myapp" />
    <ProjectReference Include="..\..\src\Shiny.Maui.Controls.TvOS.TopShelf\Shiny.Maui.Controls.TvOS.TopShelf.csproj" />
</ItemGroup>

<!-- MyApp.csproj -->
<ItemGroup>
    <ProjectReference Include="..\MyApp.TopShelf\MyApp.TopShelf.csproj" IsAppExtension="true" />
    <CustomEntitlements Include="com.apple.security.application-groups" Type="StringArray" Value="group.com.mycompany.myapp" />
</ItemGroup>
```

The extension's Info.plist names the extension point and the principal class, and carries the App Group:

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

And one class:

```csharp
[Register("TopShelfProvider")]
public class TopShelfProvider : ShinyTopShelfProvider
{
    public TopShelfProvider() { }
    protected TopShelfProvider(NativeHandle handle) : base(handle) { }
}
```

### Signing and the simulator

- On a device, the App Group must be registered for the team and be in both provisioning profiles (app and extension).
- On the simulator there's no profile. The App Group entitlement alone makes the build look for one, so both
  SampleTv projects set `CodesignRequireProvisioningProfile=false` for simulator builds (in a target, because
  `RuntimeIdentifier` isn't known yet when the project body is evaluated). The simulator then takes the entitlements
  as they are, and `NSFileManager.GetContainerUrl` returns the shared container
  (`.../data/Containers/Shared/AppGroup/<uuid>`) to both processes. No fallback was needed.

### What was verified, and what wasn't

On the tvOS 27.2 simulator, headless:

- the extension builds and is embedded (`SampleTv.app/PlugIns/SampleTv.TopShelf.appex`) and the system registers it
  (`xcrun simctl spawn <udid> pluginkit -m -p com.apple.tv-top-shelf` lists `com.shinysoft.mauitvos.topshelf`);
- the app writes the document to the App Group, reads it back, and the JSON round-trips byte for byte;
- `ShinyTopShelfProvider` run inside the app builds the same native content the extension does;
- after `DidChange()`, the Home screen process (HeadBoard) launched the .NET extension and got its content back: the
  simulator log shows `loadTopShelfContentAndDelegateFlags call completed. content=<TVTopShelfCarouselContent ...; style: Details; itemsCount: 6>`.

With the real-remote driver (`tools/tv-remote.sh`), on the Home screen itself (SampleTv is in the top row on a fresh
simulator):

- focusing SampleTv shows the carousel the system draws from the extension's content, the first item's preview video
  playing behind the top row;
- Up opens it full screen, Left/Right page through the six items, Select shows an item's details (title, summary,
  genre, year, duration, HD and CC badges, "Rated TV-MA", Play and More Info);
- Play there opens the app with `shinytv://play/nightmarket` (PineBoard logs the open request with that URL), and the
  `top-shelf` demo shows `Last deep link: Play · nightmarket`. `openurl:shinytv://play/orbital` from the driver lands
  the same way.

## Now Playing

`INowPlayingService` publishes what's playing to `MPNowPlayingInfoCenter` (the TV's Control Center, Siri, the iPhone
remote) and routes `MPRemoteCommandCenter` commands back to the app.

```csharp
public class PlayerViewModel(INowPlayingService nowPlaying)
{
    public async Task StartAsync(Episode e)
    {
        nowPlaying.SkipInterval = TimeSpan.FromSeconds(15);
        await nowPlaying.SetAsync(new NowPlayingInfo
        {
            Title = e.Title,
            Artist = e.ShowTitle,
            Series = $"Season {e.Season}",
            ArtworkUrl = e.StillUrl,
            Duration = e.Duration,
            Elapsed = TimeSpan.Zero,
            Rate = 1,
        });

        nowPlaying.Handle(NowPlayingCommand.Seek, args => player.Seek(args.Position!.Value));
        nowPlaying.CommandReceived += (_, args) => { /* every command, after the handlers */ };
    }

    // on play, pause and seek (not every frame: the system extrapolates from the rate)
    void OnPlayerStateChanged() => nowPlaying.UpdatePlayback(player.Position, player.IsPlaying ? 1 : 0);
}
```

| Member | |
|---|---|
| `SetAsync(NowPlayingInfo)` | Publishes the info (the artwork follows once `ITvImageLoader` has it) and turns the remote commands on. |
| `UpdatePlayback(elapsed, rate)` | Position and rate only. |
| `Clear()` | Removes the info and turns the commands off. |
| `Current` | What was published last. |
| `EnabledCommands` | The commands offered to the system; the rest are greyed out. Default: all. |
| `SkipInterval` | The skip forward / back step offered to the system (default 10 s). |
| `Handle(command, handler)` | A handler for one command; dispose the result to remove it. |
| `CommandReceived` | Every command, after the handlers. |
| `KeepsAudioSessionActive`, `IsAudioSessionActive` | Keep the app the Now Playing app without a player of its own (below). |

`NowPlayingInfo`: `Title`, `Artist`, `Series`, `ArtworkUrl`, `Duration`, `Elapsed`, `Rate`, `IsLiveStream`,
`MediaType` (`Video`, `Audio`).

`NowPlayingCommand`: `Play`, `Pause`, `TogglePlayPause`, `Stop`, `SkipForward`, `SkipBackward` (with `Interval`),
`Seek` (with `Position`), `NextTrack`, `PreviousTrack`. Set `NowPlayingCommandEventArgs.Handled = false` when a
command can't be carried out; the system is told it failed. With no handler and no listener a command reports "no
actionable item".

### Being the Now Playing app without a player

tvOS lists an app as Now Playing only while it plays media through an active audio session. An app with its own
`AVPlayer` has that already. One without (a demo, video drawn some other way) can turn on `KeepsAudioSessionActive`:
while info is published the service keeps a playback `AVAudioSession` active and plays a silent, looping `AVPlayer`
item (paused and resumed with `Rate`) in an active `MPNowPlayingSession`; the info and the remote commands then go
through that session's own centers (`NowPlayingService.InfoCenter` is where the info went). `IsAudioSessionActive`
says whether it's running.

```csharp
nowPlaying.KeepsAudioSessionActive = true;
await nowPlaying.SetAsync(info with { MediaType = NowPlayingMediaType.Audio });
```

Notes:

- tvOS draws the Control Center Now Playing tile for audio only. For a video, TVSystemUIService logs "Now playing
  item has been confirmed as *not* 'audio-only'. Will reset now playing state": a video is expected to be on screen.
  The demo switches between the two (Media: audio / video).
- On the tvOS 27.2 simulator the tile doesn't appear even for audio, and Play/Pause from Control Center doesn't come
  back as a command. With the demo's info published (MediaRemote holds title, artist, album, artwork and rate 1, and
  TVSystemUIService picks the item up as audio-only) and the silent player verifiably playing (`rate=1`,
  `timeControlStatus=Playing`, session active, route Speaker), TVSystemUIService still reports `playbackState:
  Paused` and an empty Now Playing menu item, while mediaremoted times out loading the local output endpoint
  (`loadLocalEndpointConnection ... Code=26 "The operation timed out"`). The same happens without the
  `MPNowPlayingSession`, and with `AutomaticallyPublishesNowPlayingInfo`. So the simulator's MediaRemote never sees
  the app as playing; a device is needed to see the tile and the system remote commands.
- While the app is in front, the Siri Remote's Play/Pause reaches the app as a press (see `TvRemote`), not as a
  remote command. The demo handles both (its log shows "Siri Remote · TogglePlayPause").

## Game controllers

tvOS already lets MFi, Xbox and PlayStation controllers drive the focus engine: the D-pad and left stick move the
focus, A selects, B goes back. `ITvGamepad` (GameController framework) gives the app the rest.

```csharp
public class GamePage(ITvGamepad gamepad) : ContentPage
{
    protected override void OnAppearing()
    {
        base.OnAppearing();
        gamepad.ButtonChanged += OnButton;
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        gamepad.ButtonChanged -= OnButton;
    }

    void OnButton(object? sender, TvGamepadButtonEventArgs e)
    {
        if (e.Button == TvGamepadButton.RightTrigger && e.IsPressed)
            Fire(e.Value);
    }
}
```

| Member | |
|---|---|
| `Controllers` | The connected controllers (`TvGamepadController`: `Name`, `Category`, `IsExtended`, `PlayerIndex`, `BatteryLevel`, `Native`). |
| `ControllerConnected`, `ControllerDisconnected` | Controllers coming and going. |
| `ButtonChanged` | A button went down or up (`Controller`, `Button`, `IsPressed`, `Value`). |
| `IsPressed(button)` | Whether a button is held on any controller. |

`TvGamepadButton`: `X`, `Y`, `LeftShoulder`, `RightShoulder`, `LeftTrigger`, `RightTrigger`, `LeftThumbstick`,
`RightThumbstick`, `Options`, `Menu`, and `PlayPause` (the Siri Remote, a micro gamepad). GameController is only
touched once something asks for a controller or subscribes, and events arrive on the main thread.
`TvGamepadService.Current` is the app's service for code without DI.

### Shortcuts

`TvGamepad` maps buttons to commands on a page or a view. A page's shortcuts are live between `Appearing` and
`Disappearing`, a view's while it's loaded (and visible); they let go of the service when the element goes away.

```csharp
TvGamepad.Map(this, TvGamepadButton.LeftShoulder, viewModel.PreviousTabCommand);
TvGamepad.Map(this, TvGamepadButton.RightShoulder, viewModel.NextTabCommand);
TvGamepad.Map(this, TvGamepadButton.Y, () => Shell.Current.GoToAsync("search"));

// or in full
TvGamepad.GetShortcuts(shelf).Add(new TvGamepadShortcut
{
    Button = TvGamepadButton.X,
    Command = viewModel.AddToListCommand,
    CommandParameter = show,
    OnRelease = true,
});
```

| Type | |
|---|---|
| `TvGamepad` | The attached `Shortcuts` collection (`GetShortcuts`) and `Map(element, button, command / action)`. |
| `TvGamepadShortcut` | `Button`, `Command`, `CommandParameter`, `OnRelease` (fire on the way up). |
| `TvGamepadShortcutCollection` | The element's shortcuts; listens only while the element is on screen. |

### Testing without a controller

`TvGamepadService.AddController(GCController)` adds a controller the system didn't connect, and
`RemoveController` takes it away. With GameController's software controller a test drives every button through the
same `PressedChangedHandler` path a paired controller takes:

```csharp
var native = GCController.GetExtendedGamepadController();
var controller = ((TvGamepadService)gamepad).AddController(native);
native.ExtendedGamepad!.RightShoulder.Value = 1;   // ButtonChanged: RightShoulder down
native.ExtendedGamepad!.RightShoulder.Value = 0;   // and up
((TvGamepadService)gamepad).RemoveController(native);
```

XCUIRemote can't press gamepad buttons, `simctl` has no game controller input, and the simulator's virtual
controller is driven from its window, so the `gamepad` demo's Self-test button (or `SAMPLETV_FOCUS=selftest`) does
the above: every button down and up with `IsPressed` true while held, the Y shortcut opening search, R1 R1 L1 landing
on shelf page 2, and no events after removal. It passes 14 of 14 on the tvOS 27.2 simulator.

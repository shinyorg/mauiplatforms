# Shiny controls for Apple TV

`Shiny.Maui.Controls.TvOS` is a set of .NET MAUI controls built for the Siri Remote, running on the
`Platform.Maui.TvOS` backend. It is on NuGet as `Shiny.Maui.Controls.TvOS` (with `Shiny.Maui.Controls.TvOS.TopShelf`
for the Top Shelf extension), released with the repo's other `Shiny.Maui.Controls.*` packages by `controls-vX.Y.Z` tags.

```csharp
var builder = MauiApp.CreateBuilder();
builder.UseTvOSMauiApp(_ => new App());
builder.UseShinyTvControls();   // calls UseShinyControls() too, then adds the tvOS controls and handlers
```

| Area | Controls | Doc |
|------|----------|-----|
| Focus and the remote | `TvFocus` (effects, preferred focus, helpers), `FocusGuide`, `RemoteCatcher`, `TvRemote` | [focus.md](focus.md) |
| Cards, shelves and hero | `PosterCard`, `LockupCard`, `MonogramView`, `CaptionButton` (TVUIKit), `ITvDigitEntry`, `ShelfView`, `ShelfStack`, `HeroBanner`, `ArtworkView` | [cards-shelves.md](cards-shelves.md) |
| Program guide | `ProgramGuide` (the ShinyTV guide), `MiniGuide` | [guide.md](guide.md) |
| Player, multiview and navigation | `TransportBar`, `PlayerInfoOverlay`, `TvGlassView`, `MultiviewGrid`, `TvSidebar`, `TvTabStrip` | [player-navigation.md](player-navigation.md) |
| Shiny controls on Apple TV | Shiny.Maui.Controls adapted for the remote: dialogs, toasts, overlays, chips, avatars, table view, wizard, native carousel/staggered/virtualized grids, `TvGlass`, `TvMarquee`, `TvFocusTrap` | [adapted.md](adapted.md) |
| Graphics and animation | The tvOS backend's GraphicsView (a CoreGraphics `ICanvas`) and its CADisplayLink animation ticker, which make Shiny's drawn controls work | [graphics.md](graphics.md) |
| System integration | Top Shelf (with the `Shiny.Maui.Controls.TvOS.TopShelf` extension library), Now Playing, game controllers | [system.md](system.md) |

`UseShinyTvControls(configureShiny, configure)` takes Shiny's own configuration and `TvControlsOptions`: `Theme` (a
`TvTheme`), `ImageLoader` (an `ITvImageLoader`) and `TopShelfAppGroup`.

## The sample

SampleTv's **Shiny TV** tab opens every demo. `SAMPLETV_PAGE=<key>` opens one demo full screen.
`tools/tv-snapshot.sh <key>[,<key>...]` builds the sample and screenshots each demo on an Apple TV simulator without
opening the Simulator window.

```bash
tools/tv-snapshot.sh tv-home,guide,player-overlay        # PNGs in artifacts/tv-snapshots
TV_FOCUS=shelf tools/tv-snapshot.sh tv-home              # a demo may use SAMPLETV_FOCUS to pick what to focus
```

Demo keys:
- **Focus and the remote:** `focus-effects`, `remote-catcher`
- **Cards:** `poster-card`, `lockup-card`, `monogram`, `caption-button`, `digit-entry`
- **Shelves and hero:** `shelf`, `shelf-stack`, `hero`, `tv-home`
- **Guide:** `guide`, `mini-guide`
- **Player:** `transport-bar`, `player-overlay`
- **Multiview and navigation:** `multiview`, `sidebar`, `tab-strip`
- **Adapted Shiny controls:** `adapted-feedback`, `adapted-display`, `adapted-layout`, `adapted-collections`, `adapted-glass`
- **Graphics:** `graphics-canvas`, `graphics-animation`, `shiny-drawn`
- **System:** `top-shelf`, `now-playing`, `gamepad`

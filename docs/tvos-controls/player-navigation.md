# Player, multiview and navigation

Part of `Shiny.Maui.Controls.TvOS`. Register everything with `UseShinyTvControls()` after `UseTvOSMauiApp(_ => new App())`.
The demos are in the SampleTv gallery: `transport-bar`, `player-overlay`, `multiview`, `sidebar`, `sidebar-header`
(a sidebar under a top bar of the page's own), `tab-strip` (`SAMPLETV_PAGE=<key>` opens one directly).

All of these controls are native UIKit views (or MAUI layouts with a native container), so the motion runs on
UIKit's animators: focus changes animate alongside the focus engine, panels slide on springs, and with Reduce
Motion on the slides become fades.

## TransportBar

The player's scrub bar: the track with what's played and buffered, chapter notches, elapsed and remaining time,
or a LIVE pill over a seekable window. It never seeks anything itself: bind `Position` to your player and seek on
`SeekRequested`.

While it has the focus:
- Left/Right step back and forward by `SkipInterval` (10 seconds).
- A sideways swipe on the touch surface scrubs, with a floating bubble showing the time, the jump and the chapter,
  and a thumbnail when you give it a `ThumbnailProvider`.
- Select (or Play/Pause) commits the scrub: `SeekRequested` and `SeekCommand`.
- Menu puts the scrub back. Moving the focus away does too.

| Property | Type | |
|---|---|---|
| `Position` | `TimeSpan` | Where playback is (within the window, when live) |
| `Duration` | `TimeSpan` | The video's length; when live, the seekable window behind live |
| `BufferedPosition` | `TimeSpan` | How far the player has loaded |
| `Chapters` | `IReadOnlyList<TransportChapter>` | `new TransportChapter(start, title)`: notches, and the title over the time |
| `IsLive` | `bool` | LIVE pill instead of the remaining time; red at the live edge, how far behind otherwise |
| `SkipInterval` | `TimeSpan` | Left/Right step (10 s) |
| `TintColor` | `Color` | The played part and the playhead (white) |
| `ShowsTimeLabels` | `bool` | The labels under the track (true) |
| `ThumbnailProvider` | `Func<TimeSpan, Task<ImageSource?>>` | A still for a scrub position (asked one at a time) |
| `SeekCommand` | `ICommand` | Run with the target `TimeSpan` on commit |
| `IsScrubbing` | `bool` (read-only) | A scrub is open |

Events: `SeekRequested` (`TransportSeekEventArgs.Position`), `ScrubChanged` (`TransportScrubEventArgs`: `State` is
Began, Changed, Committed or Cancelled, and `Position`). Methods: `Scrub(TimeSpan)` opens a scrub from code,
`CommitScrub()`, `CancelScrub()`.

```csharp
var bar = new TransportBar
{
    Duration = player.Duration,
    Chapters = [new(TimeSpan.Zero, "Cold Open"), new(TimeSpan.FromMinutes(11), "The Signal")],
    ThumbnailProvider = at => Task.FromResult<ImageSource?>(ImageSource.FromUri(new Uri($"https://cdn.example/thumbs/{(int)at.TotalSeconds / 10}.jpg"))),
};
bar.SetBinding(TransportBar.PositionProperty, nameof(PlayerViewModel.Position));
bar.SeekRequested += (_, e) => player.Seek(e.Position);
```

## PlayerInfoOverlay

The info panel that slides up over video, in the Apple TV player's style: a glass panel with the subtitle, title,
metadata pills, a `TransportBar`, and a tab row (Info / Subtitles / Audio / your own). Lay it over the whole player.

- While it's hidden the overlay holds the focus itself: Select, Up/Down or a swipe bring the panel up, Left/Right
  skip by the bar's `SkipInterval` (raising the bar's `SeekRequested`).
- Play/Pause raises `PlayPausePressed`, with the panel up or hidden (during a scrub it commits the scrub instead).
- While it shows the focus starts on the transport bar. Down goes to the tabs (focusing a tab selects it) and
  further down to the tab's body: Left/Right move between choices and Select picks one.
- Menu puts the panel away (Menu during a scrub puts the scrub back first). After `AutoHideDelay` without a press
  or swipe it hides itself, never while scrubbing.

| Property | Type | |
|---|---|---|
| `Title`, `Subtitle`, `Description` | `string` | The heading, the line over it (series and episode), the Info tab's text |
| `Pills` | `IReadOnlyList<string>` | "TV-14", "4K", "Dolby Vision", "CC"... |
| `Tabs` | `IReadOnlyList<PlayerOverlayTab>` | The tab row; none means a single Info tab without a row |
| `SelectedTabIndex` | `int` | Two-way |
| `IsShown` | `bool` | Two-way; setting it slides the panel |
| `AutoHideDelay` | `TimeSpan` | 6 s; zero keeps it up |
| `Transport` | `TransportBar` | The panel's scrub bar: bind and handle it like any other |

Tabs: `PlayerOverlayTab.Info()`, `PlayerOverlayTab.Choices(title, options, selected)` (its `SelectedOption` is
two-way, and it raises `OptionSelected`), `PlayerOverlayTab.Custom(title, view)`. Methods: `Show()`, `Hide()`.
Events: `OptionSelected` (`PlayerOverlayOptionEventArgs`: `Tab`, `Index`, `Option`), `PlayPausePressed`.

```csharp
var overlay = new PlayerInfoOverlay
{
    Subtitle = "Season 1, Episode 3 · Dead Reckoning",
    Title = "Orbital",
    Description = episode.Synopsis,
    Pills = ["TV-14", "4K", "Dolby Vision", "Dolby Atmos", "CC"],
    Tabs =
    [
        PlayerOverlayTab.Info(),
        PlayerOverlayTab.Choices("Subtitles", ["Off", "English", "Français"], 1),
        PlayerOverlayTab.Choices("Audio", ["English · Dolby Atmos", "English · Stereo"]),
    ],
};
overlay.Transport.Duration = player.Duration;
overlay.Transport.SeekRequested += (_, e) => player.Seek(e.Position);
overlay.OptionSelected += (_, e) => player.SelectTrack(e.Tab.Title, e.Index);
overlay.PlayPausePressed += (_, _) => player.TogglePause();

Content = new Grid { Children = { videoView, overlay } };
```

## TvGlassView

A frosted-glass panel (a native `UIVisualEffectView`) to put behind content over video or artwork; the overlay's
panel is one. `GlassStyle` (Regular, Dark, ExtraDark, Light), `CornerRadius`, `Tint` (a translucent wash) and
`BorderColor` (a hairline).

```csharp
new Grid
{
    Children =
    {
        new TvGlassView { GlassStyle = TvGlassStyle.Dark, CornerRadius = 40 },
        new VerticalStackLayout { Padding = 40, Children = { ... } },
    },
};
```

## MultiviewGrid

Apple TV's multiview as a MAUI layout: up to nine tiles, any views, in the system's arrangements, every tile 16:9:
one, two side by side, one large with two small, two by two, and three by three (a short last row is centred).
`MultiviewArrangement.Compute(count, area, spacing, expanded)` gives the rectangles if you want them elsewhere.

- One tile has the sound (`FocusedIndex`): it carries the accent outline and a speaker badge. The focused tile
  grows with a white outline; the others are dimmed a little.
- Select on a tile gives it the sound; with `ExpandOnSelect` it also comes forward, large over the others in a row
  (Select again, or Menu, puts it back). `AudioFollowsFocus` moves the sound with the focus instead.
- New tiles fade and grow in where they land while the others make room; `RemoveTileAsync` fades a tile out
  before the rest close the gap. Plain `Children.Add/Remove` animate the arrangement too.

| Member | |
|---|---|
| `FocusedIndex` | The sound tile (two-way) |
| `ExpandOnSelect`, `ExpandedIndex` | Bring the selected tile forward; -1 for the plain arrangement |
| `AudioFollowsFocus` | The sound follows the focus |
| `Spacing`, `TileCornerRadius`, `AccentColor`, `Padding` | Look |
| `AddTile(view)`, `RemoveTileAsync(view)`, `FocusTile(index)` | |
| `TileSelected`, `TileAdded`, `TileRemoved` | Events |

```csharp
var grid = new MultiviewGrid { ExpandOnSelect = true, Padding = new Thickness(80, 60) };
foreach (var channel in channels)
    grid.AddTile(new ChannelTile(channel));
grid.TileSelected += (_, index) => audio.Route(channels[index]);
```

## TvSidebar

The tvOS 18 sidebar. Folded it's a slim glass column of icons beside the content; when the focus moves in it
widens over the dimmed content to show the titles, and folds back when the focus leaves. Focusing an item selects
it and swaps the content (built on first use from the item's `ContentTemplate`, then kept). Moving Left from
anywhere in the content lands on the selected item, and Right from any item goes back to the content, where the
focus was. A new page starts with the focus in the content; a move into the sidebar from a view outside it (a top
bar above it) stays in the sidebar.

| Member | |
|---|---|
| `Items` | `ObservableCollection<TvSidebarItem>`: the destinations |
| `Header` | `TvSidebarItem` at the top: give it a `Monogram` for a profile |
| `FooterItems` | Items at the bottom (Settings) |
| `SelectedItem` | Two-way; the first item by default |
| `CollapsedWidth`, `ExpandedWidth` | 150 and 460 |
| `ContentUnderSidebar` | The content runs edge to edge under the folded sidebar (keep `CollapsedWidth` clear on its left) |
| `IsExpanded` | Read-only |
| `FocusSidebar()`, `FocusContent()` | Move the focus |
| `SelectionChanged`, `ItemInvoked` | Events |

`TvSidebarItem`: `Title`, `Symbol` (an SF Symbol name), `Monogram`, `Content` or `ContentTemplate`. An item without
content isn't selected by focus; Select on it raises `ItemInvoked`.

```csharp
var sidebar = new TvSidebar { ContentUnderSidebar = true };
sidebar.Header = new TvSidebarItem { Title = "Allie", Monogram = "AL", ContentTemplate = () => new ProfileView() };
sidebar.Items.Add(new TvSidebarItem("Home", "house", () => new HomeView()));
sidebar.Items.Add(new TvSidebarItem("Search", "magnifyingglass", () => new SearchView()));
sidebar.Items.Add(new TvSidebarItem("Movies", "film", () => new MoviesView()));
sidebar.FooterItems.Add(new TvSidebarItem("Settings", "gearshape", () => new SettingsView()));
Content = sidebar;
```

## TvTabStrip

A row of tabs with a pill that slides between them, like the system tab bar but a view you can put anywhere: the
top of a page, a segment above a shelf, the player's tab row. Focusing a tab selects it; entering the strip
always lands on the selected tab. With `SelectionFollowsFocus = false` the focus moves freely and Select picks,
with a checkmark on the pick: an option row.

| Member | |
|---|---|
| `Items` | Strings, `TvTab(title, symbol)`s, or any objects (their `ToString()`); an observable collection updates the strip |
| `SelectedIndex` | Two-way |
| `SelectedItem` | Read-only |
| `SelectionFollowsFocus` | True by default |
| `FontSize` | 29 |
| `Alignment` | Start or Center |
| `SelectionChanged` | `TvTabSelectionChangedEventArgs` (`OldIndex`, `NewIndex`) |
| `ItemInvoked` | Select on a tab (its index) |

```csharp
var tabs = new TvTabStrip { Items = new[] { "For You", "Movies", "TV Shows", "Sports" }, Alignment = TvTabAlignment.Center };
tabs.SelectionChanged += (_, e) => shelf.Content = BuildShelf(e.NewIndex);

var quality = new TvTabStrip { Items = new[] { "Automatic", "4K HDR", "1080p" }, SelectionFollowsFocus = false };
```

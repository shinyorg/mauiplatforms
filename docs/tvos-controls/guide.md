# Program guide

`ProgramGuide` is a TV guide (EPG) built for the Siri Remote, taken from ShinyTV. `MiniGuide` is a single row of
now/next cards to lay over video. Both are tvOS only and native: a UICollectionView with a custom layout.

## ProgramGuide

Channels run down the side and time across the top.

- **Left / Right** move the guide exactly one slot (`SlotMinutes`, 30 by default), whatever the programmes' lengths.
  The focus goes to whatever airs at the left edge then, so a long film keeps it.
- **Up / Down** keep to the same time: they land on what airs at that moment in the next row, so the focus never
  drifts along the timeline, and swipes keep their momentum.
- **Pinned while scrolling:** the channel column, the time ruler, the day in the corner and the "now" line.
- **Long titles:** a programme that started off screen is clipped at the channel column, so its title stays readable.
- **Following now:** while the guide shows the current slot and the remote hasn't moved it, the guide moves on as each
  slot starts (`FollowNow`).
- **Rows load on demand:** `ChannelsNeeded` asks for the rows in view, from 5 above to 20 below, one request per
  unbroken run. Rows that are loading or already loaded aren't asked for again.
- **Select and hold:** Select raises `ProgramSelected` (and runs `ProgramSelectedCommand`). Holding Select for 0.6 s
  raises `ProgramLongPressed`, for a record / remind / favourite menu.

```csharp
var guide = new ProgramGuide();
var start = ProgramGuide.SlotStart(DateTimeOffset.Now.AddHours(-3));   // a slot boundary on the local clock
guide.SetChannels(channels, start, start.AddDays(2));                   // List<GuideChannel>

guide.ChannelsNeeded += async (_, e) =>
{
    var indexes = Enumerable.Range(e.First, e.Last - e.First + 1).ToList();
    foreach (var i in indexes)
        guide.Channels[i].Programs = await store.GetPrograms(guide.Channels[i], guide.WindowStart, guide.WindowEnd);
    guide.ChannelsUpdated(indexes);       // or guide.ChannelsFailed(indexes) to have them asked for again
};
guide.FocusChanged += (_, focus) => preview.Show(focus.Channel, focus.Program);
guide.ProgramSelected += (_, focus) => Play(focus.Channel);
```

### Data

| Type | What it is |
|------|------------|
| `GuideChannel` | A row: `Name`, `Number`, `Logo` (URL, file or bundle image), `FillLogo` (fill and crop, for a picture such as a channel still, rather than fit), `IsFavorite`, `Tag`, and `Programs` (null until loaded). |
| `IGuideProgram` / `GuideProgram` | `Start`, `End`, `Title`, `Subtitle`. The record adds `Description`, `Category` and `Tag`. |
| `GuideFocus` | The `Channel`, `ChannelIndex`, `Program` (null on a "no information" gap), `Start` and `End`. |
| `GuideSegments.Build` | Turns a row's programmes into cells: clipped to the window, overlaps resolved, gaps filled with clock-aligned "no information" fillers so every part of a row can take focus. |

### Methods

`SetChannels`, `ChannelsUpdated`, `ChannelsFailed`, `ScrollToChannel`, `FocusFirstProgram`, `ShowNowOn(index)`,
`RefreshNow`, and `ProgramGuide.SlotStart(now)`. `VisibleStart` is the time at the left edge of what's shown.

### Appearance

| Property | Default |
|----------|---------|
| `ChannelColumnWidth`, `RowHeight`, `RulerHeight` | 240, 96, 56 |
| `PointsPerMinute`, `SlotMinutes` | 9, 30 |
| `ShowChannelNumbers`, `ShowChannelNames` | true, false (a channel with no logo always shows its name) |
| `AccentColor` (now-line, progress) | `TvTheme.Current.Accent` |
| `CellColor`, `AiringCellColor`, `FillerCellColor` | dark greys |
| `FocusedCellColor`, `FocusedTextColor` | `TvTheme.Current.Focused` / `OnFocused` |
| `TextColor`, `SecondaryTextColor`, `ChannelColor`, `RulerColor` | the theme's colours, then dark greys |
| `NoInformationText` | "No information" |
| `Time` | `TimeProvider.System` (set a fake clock for tests and demos) |

Logos load through `ITvImageLoader` (see `UseShinyTvControls(configure: o => o.ImageLoader = ...)`).

Coming into the guide from a view outside it (a button above, say) lands on the programme airing at the left edge of
the time shown, as Up and Down inside the guide do, never on the sliver of one that started earlier. Up off the
first row and Down off the last leave the guide when there's something to go to; put a `FocusGuide` in the gap when
that view isn't straight above or below (the `guide` demo's Back to Now button is reached that way).

## MiniGuide

One row of channel cards, each showing the channel's number and logo, what's on now with a progress bar and
minutes left, and what's next. The `CurrentIndex` channel is marked WATCHING. The cards are translucent by default so
they sit over video.

```csharp
var mini = new MiniGuide { Channels = channels, CurrentIndex = 3, VerticalOptions = LayoutOptions.End };
mini.ChannelSelected += (_, focus) => Tune(focus.ChannelIndex);
mini.FocusCurrent();   // once shown
```

- **Properties:** `Channels`, `CurrentIndex`, `ChannelSelectedCommand`, `AccentColor`, `CardColor`, `CardWidth` and
  `Time`.
- **Events:** `ChannelsNeeded`, `FocusChanged` and `ChannelSelected`.
- **Methods:** `ChannelsUpdated(indexes)`, `FocusCurrent()`, and `MiniGuide.NowAndNext(channel, now)`.

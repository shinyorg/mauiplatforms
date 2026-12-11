# Cards, shelves and the hero

The Apple TV app's home screen for MAUI on tvOS: TVUIKit cards, native shelves and a hero that follows the focus.
They're in `Shiny.Maui.Controls.TvOS` and registered by `UseShinyTvControls()`. Demos: the SampleTv gallery's
`poster-card`, `lockup-card`, `monogram`, `caption-button`, `digit-entry`, `shelf`, `shelf-stack`, `hero` and
`tv-home` pages.

All artwork is loaded through `ITvImageLoader` (URLs, file paths or bundle image names), sized to the card and
cached, so recycled cells show their artwork at once.

## Media items

Cards, shelves and the hero show `ITvMediaItem`s. Implement the interface on your model, use the `TvMediaItem`
record, or give the control an `ItemMapper` (`Func<object, ITvMediaItem>`) that turns your items into one. Nothing
reads your items by reflection.

| Member | What it's for |
| --- | --- |
| `Title`, `Subtitle` | The card's title lines (shown under the artwork) |
| `Image` | The card artwork |
| `BackdropImage` | The hero's wide artwork (falls back to `Image`) |
| `LogoImage` | A title-treatment image the hero shows instead of the title text |
| `Progress` | 0..1; above 0 the card shows a continue-watching bar |
| `Badge` | "4K", "NEW"... ("LIVE" shows in the theme's live colour) |
| `Eyebrow`, `Metadata`, `Description` | The hero's lines |

```csharp
var item = new TvMediaItem("Orbital", "Sci-Fi", posterUrl, Progress: 0.6, Badge: "4K")
{
    BackdropImage = backdropUrl,
    Metadata = "TV-14 · 2025 · 8 episodes",
    Description = "A crew of six keeps a failing space station alive.",
    Source = show, // your model, handed back in selection and focus events
};
```

## PosterCard

A movie or show card on `TVPosterView`: Apple's parallax and specular highlight, and the title and subtitle that
reveal (and marquee) under the artwork on focus. Select raises `Clicked` and runs `Command`.

| Property | Default | |
| --- | --- | --- |
| `Image` | | `ImageSource` (URI or file) |
| `Title`, `Subtitle` | | |
| `Shape` | `Poster` | `CardShape`: Poster, Landscape, Square, Circle, Wide. The size comes from `TvTheme.Current.CardSize(Shape)` |
| `WidthRequest`, `HeightRequest` | | Set the artwork's size instead (one of them keeps the shape's aspect) |
| `Badge` | | Drawn on the artwork's overlay, so it moves with the parallax |
| `Progress` | 0 | The continue-watching bar along the artwork's bottom |
| `TitlesOnlyWhenFocused` | true | False shows the titles all the time |
| `Command`, `CommandParameter`, `Clicked` | | Select |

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

## LockupCard

`TVCardView` around any MAUI `Content`: the system platter, lift and motion on focus. The card is in the "Focused"
visual state while the remote is on it.

| Property | Default | |
| --- | --- | --- |
| `Content` | | Any view (the content property) |
| `Padding` | 28 | Between the platter's edge and the content |
| `CardColor` | theme `SurfaceRaised` | The platter colour |
| `Command`, `CommandParameter`, `Clicked` | | Select |

```csharp
var plan = new LockupCard
{
    WidthRequest = 520,
    Content = new VerticalStackLayout { Children = { new Label { Text = "Shiny+" }, new Label { Text = "$9.99 / month" } } },
};
```

## MonogramView

Profiles and cast: the person's photo, or their initials on a white disc, with their name and a subtitle beneath. Under
the focus the disc lifts and casts a shadow, tilts as the thumb moves on the remote (off with Reduce Motion), and the
text steps down out of its way. It is drawn natively rather than with TVUIKit: on tvOS 27 a focused `TVMonogramView`
(and `TVMonogramContentConfiguration`) draws a grey platter with the circle shifted out of it, in a plain UIKit app too.

| Property | |
| --- | --- |
| `Name` | "First Last": the initials (via `NSPersonNameComponents`), and the title when `Title` isn't set |
| `Image` | Their photo |
| `Title`, `Subtitle` | Shown under the circle |
| `WidthRequest` | The disc's diameter (250 by default) |
| `Command`, `CommandParameter`, `Clicked` | Select |

```csharp
var person = new MonogramView { Name = "Maya Okafor", Subtitle = "Commander Vale" };
```

## CaptionButton

`TVCaptionButtonView`: the TV app's Play / Trailer / + Up Next row. A platter with a symbol and a caption under it,
tilting as the finger moves on the remote.
Play/Pause on a focused CaptionButton goes on up to the app (`TvRemote`, a player's handler) rather than to TVUIKit,
whose own Play/Pause handling in `TVCaptionButtonView` jumps to a null pointer when the press ends.

| Property | Default | |
| --- | --- | --- |
| `Symbol` | | An SF Symbol ("play.fill", "film", "plus") |
| `Image` | | An image instead (drawn as a template) |
| `Text` | | Short text instead ("4K") |
| `Title`, `Subtitle` | | The caption |
| `Motion` | All | None, Horizontal, Vertical, All |
| `WidthRequest`, `HeightRequest` | 156 × 94 | The platter's size (`CaptionButtonHandler.DefaultContentSize`) |
| `Command`, `CommandParameter`, `Clicked` | | Select |

```csharp
var play = new CaptionButton { Symbol = "play.fill", Title = "Play", Subtitle = "S1, E3" };
```

## Digit entry

`ITvDigitEntry` (registered in DI, or `TvDigitEntry.Default`) presents the system `TVDigitEntryViewController` over
the current page, for PINs, parental locks and sign-in codes. It returns the digits, or null when the user leaves
with Menu.

```csharp
var pin = await digitEntry.RequestAsync("Enter PIN", "Enter the 4-digit PIN for Maya's profile.", numberOfDigits: 4, isSecure: true);
if (pin != null)
    Unlock(pin);
```

## ShelfView

One native horizontal shelf on a `UICollectionView`: a title over a row of poster cards (or your own template on
TVUIKit cards). The first card lines up with the page gutter, so lay the shelf out full width. Each cell holds the
focus with no effect of its own, and the TVUIKit card in it renders Apple's focus (parallax, specular highlight,
title reveal): that's how TVUIKit lockups work inside collection views (they won't take the focus themselves
there). The row comes back to the card last focused.

| Property | Default | |
| --- | --- | --- |
| `Title` | | |
| `ItemsSource` | | An `INotifyCollectionChanged` source updates the row; appends keep the focus where it is |
| `ItemMapper` | | `Func<object, ITvMediaItem>` for items that aren't `ITvMediaItem` |
| `Shape` | `Poster` | The cards' shape and size |
| `ItemTemplate` | | Your own card content (a MAUI `DataTemplate`, bound to the item), on a `TVCardView` |
| `TitlesOnlyWhenFocused` | by shape | Posters, squares and circles reveal titles on focus; landscape cards always show them |
| `FocusedItem` | | Two-way: the focused item; set it to scroll to an item |
| `FocusedMediaItem` | | What the focused card shows (bind a hero to it) |
| `SelectedCommand`, `ItemSelected` | | Select on a card (the command gets your item) |
| `ItemFocused` | | A card took the focus |
| `RemainingItemsThreshold`, `RemainingItemsThresholdReachedCommand`, `RemainingItemsThresholdReached` | -1 | Lazy paging |
| `ItemSpacing` | 48 | `ShelfMetrics.ItemSpacing` |
| `Gutter` | 80 | `TvTheme.Current.Gutter` |
| `FocusItem(index)` | | Moves the focus to a card |

```csharp
var shelf = new ShelfView
{
    Title = "Top Picks for You",
    ItemsSource = picks,                 // ObservableCollection<Show>
    ItemMapper = item => ToMedia((Show)item),
    RemainingItemsThreshold = 3,
};
shelf.RemainingItemsThresholdReached += (_, _) => LoadNextPage(picks);
shelf.ItemSelected += (_, e) => Open((Show)e.Item!);
```

## ShelfStack

Apple's TV app layout: many shelves in one `UICollectionView` with a compositional layout. Every `Shelf` is a
horizontally scrolling section under its title, in its own card shape, and remembers its last focused card (moving
up or down into a row lands there, not on the card geometrically nearest, also when the row had scrolled far off
screen). An optional `Header` sits above the first shelf and scrolls with them. The header is either all on screen
or all gone, never cut in half; moving up into it scrolls it fully back in, and with a `HeroBanner` header the focus
lands on the action last used (Play at first).

`Shelf` (a `BindableObject`): `Title`, `ItemsSource`, `Shape`, `ItemMapper` (the stack's when null),
`TitlesOnlyWhenFocused`, `RemainingItemsThreshold`, `RemainingItemsThresholdReachedCommand`,
`RemainingItemsThresholdReached`.

| ShelfStack | |
| --- | --- |
| `Shelves` | The rows (the content property); changes update the stack |
| `Header` | A view above the shelves, e.g. a `HeroBanner` |
| `ItemMapper` | For shelves without their own |
| `FocusedItem`, `FocusedMediaItem`, `FocusedShelf` | Where the focus is (the last card once it leaves the shelves) |
| `SelectedCommand`, `ItemSelected`, `ItemFocused` | `TvItemEventArgs` carries `Item`, `Media`, `Index` and `Shelf` |
| `ItemSpacing`, `ShelfSpacing`, `Gutter` | Spacing |
| `FocusItem(shelf, index)` | Moves the focus to a card |

```csharp
var stack = new ShelfStack
{
    ItemMapper = item => ToMedia((Show)item),
    Shelves =
    {
        new Shelf("Up Next", continueWatching, CardShape.Landscape),
        new Shelf("Top Picks for You", topPicks),
        new Shelf("Cast & Crew", cast, CardShape.Circle),
    },
};
```

## HeroBanner

Full-bleed artwork under the theme's scrims, with an eyebrow, the title (or its logo), a metadata line, a
description and an action row. Changing `Item` cross-fades the artwork and the text.

| Property | Default | |
| --- | --- | --- |
| `Item` | | The title to show: bind it to `ShelfStack.FocusedMediaItem` and the hero follows the focus |
| `Items`, `ItemMapper` | | Titles to page through |
| `AutoAdvance`, `AdvanceInterval` | off, 8 s | Pages through `Items` while `Item` is null (never under Reduce Motion) |
| `KenBurns` | on | A slow zoom across the artwork (never under Reduce Motion) |
| `ShowsArtwork` | on | Off when the page draws the artwork full screen and the hero only carries text and actions |
| `Eyebrow`, `Title`, `LogoImage`, `Metadata`, `Description`, `Image` | | Override the item's |
| `EyebrowColor` | theme accent | |
| `ContentPadding` | theme gutters | Space around the text |
| `Actions` | | The views in the action row (`CaptionButton`s, Buttons...). Coming back to the row lands on the action last used |
| `Advance()` | | Shows the next of `Items` |

`ArtworkView` is the hero's artwork on its own: `Source`, `Aspect`, `KenBurns`, `CrossFadeDuration`.

```csharp
var hero = new HeroBanner
{
    Items = featured,
    ItemMapper = item => ToMedia((Show)item),
    Actions = { new CaptionButton { Symbol = "play.fill", Title = "Play" }, new CaptionButton { Symbol = "plus", Title = "Up Next" } },
};
hero.SetBinding(HeroBanner.ItemProperty, new Binding(nameof(ShelfStack.FocusedMediaItem), source: stack));
```

The `tv-home` demo puts it together: an `ArtworkView` fills the screen behind everything and changes with the
focus, the hero (`ShowsArtwork = false`) is the stack's `Header`, so its text and actions slide away as you go down
the shelves, as in the TV app.

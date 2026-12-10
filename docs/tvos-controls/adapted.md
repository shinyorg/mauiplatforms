# Shiny controls on Apple TV

On tvOS the app gets the plain `net11.0` build of `Shiny.Maui.Controls` (3.1.1): pure MAUI views, with Shiny's UIKit
handlers compiled out. `UseShinyTvControls()` makes that build feel native on the TV, without changing Shiny itself:

- It ports Shiny's native iOS handlers to the tvOS backend: FrostedGlassView, CarouselGallery, StaggeredGrid and
  VirtualizedGrid.
- It sets a TV theme for Shiny's own tokens and gives the dialog service the tvOS alert card.
- It wraps the toaster, and gives Shiny's composed controls focus looks, focus trapping and Menu handling.

Everything below is on by default; nothing to call beyond `UseShinyTvControls()`.

## What it changes, and why

| Change | Why |
|--------|-----|
| `TvShinyTheme` replaces Shiny's default theme (only when the app is still on it). | Shiny's controls read their colours, type sizes, spacing and corner radii from theme tokens. Phone sizes (14 pt body) are unreadable from a sofa. The TV theme uses the `TvTheme` palette, roughly doubles the type ramp, and makes the inverse surface a dark panel with white text (snackbars, the loading overlay's message). |
| `DialogOptions.ContentTemplate` is set to `TvDialogCard.Template` (unless the app set its own template). | It replaces the phone card with the tvOS alert style: a frosted panel, 10-foot type, and full-width system buttons stacked under the message that turn white under the focus. It traps the focus in the dialog, puts the focus on the default button and makes Menu cancel. The defaults also turn off `DismissOnBackdrop`, so the backdrop can't take the focus, and turn off haptics. |
| `IToaster` becomes `TvToaster` (wrapping Shiny's `Toaster`). | Toasts move into the title-safe area (80/60 pt) with rounder shapes, and hover pause is off. A snackbar with an action is the one toast the remote can reach: its action becomes a system button, takes the focus while it is up, gives the focus back when it closes, and Menu dismisses it. |
| Overlay and LoadingOverlay keep the focus while `IsShown`. | Without this the focus wanders under the scrim. With nothing focusable inside (a loading overlay), an invisible stand-in holds the focus. Menu closes the overlay when `CloseOnBackdropTap` is set. |
| Focus looks for composed controls. | The backend only lifts a tappable view, which barely shows on small or outlined parts. Avatars grow and glow white. Chips, ShinyButtons (and ButtonGroup segments), TableView rows and Expander headers turn white with dark text, like tvOS's own controls. ShinyTabBar tabs grow and their titles turn white. The colours are visual states, so Shiny's own selection colours come back afterwards. |
| TableView at 10-foot sizes. | Shiny's cells default to phone type: the table gets TV title, value and description sizes and roomier padding (only for the properties the app didn't set). In a SwitchCell the row is the focus stop and toggles; its switch is only the indicator. |
| TextPickerCell opens the TV dialog. | Shiny opens a hidden Picker, which a TV can't show. Select now offers the items in an action sheet and sets `SelectedIndex`. |

## Ported handlers

These are registered for Shiny's types. In each, every item is a focusable `UICollectionViewCell` (`TvAdaptedCell`)
that lifts, presses down with Select and reads its labels to VoiceOver.

- **`TvFrostedGlassViewHandler`** (FrostedGlassView): a `UIVisualEffectView` behind the content, with Liquid Glass
  (`UIGlassEffect`) on tvOS 26 and later and a system blur before that. The content stays ordinary MAUI views, and
  Shiny's tint box becomes a 40% wash over the material, as on iOS. `CornerRadius` shapes the glass. `BlurRadius`
  has no effect, because system materials have fixed strengths: pick a material with `TvGlass.Style` instead.
- **`TvCarouselGalleryHandler`** (CarouselGallery): the focused item glides to the centre and grows by the theme's focus
  scale. The others scale by their distance between `FocusedItemScale` and `UnfocusedItemScale`. `CurrentPosition`
  follows the focus, and coming back into the carousel lands on the current item.
- **`TvStaggeredGridHandler`** (StaggeredGrid): the iOS waterfall layout, which puts each item in the shortest column
  using the item view's `HeightRequest` or measured height, with room for the focus lift.
- **`TvVirtualizedGridHandler`** (VirtualizedGrid): a compositional layout with self-sizing rows and `CellPadding`,
  grouped sections with sticky headers (`IGrouping` or nested lists), and a Load More footer the remote can reach.
  It takes `LandscapeColumnCount ?? ColumnCount`, because a TV is always landscape.

One difference from the phone: Shiny raises `ItemSelected`, `ItemAppearing`, `ItemDisappearing`, `LoadMoreRequested`,
`ItemVisible`, `ItemHidden` and `PositionChanged` from internal code, so the ports can't raise them. Bind the commands
instead: `ItemSelectedCommand`, `LoadMoreCommand`, `ItemVisibleCommand`, `ItemHiddenCommand` and
`PositionChangedCommand` all fire.

```csharp
var carousel = new CarouselGallery
{
    ItemsSource = shows,
    ItemWidth = 640, ItemHeight = 300, ItemSpacing = 40,
    UnfocusedItemScale = 0.82,
    ItemTemplate = new DataTemplate(() => new BackdropCard()),
    ItemSelectedCommand = new Command<Show>(Play),
};
```

## TvGlass

Liquid Glass or a system blur behind any Border, layout or ContentView, and the material for FrostedGlassView. Give
the view a transparent background, or its fill covers the glass.

| Member | What it does |
|--------|--------------|
| `TvGlass.Style` | `Automatic` (Liquid Glass on tvOS 26+, dark blur before), `Glass`, `ClearGlass`, `Regular`, `Prominent`, `Dark`, `ExtraDark`, `Light`. |
| `TvGlass.CornerRadius` | The corner radius of an attached surface. |
| `TvGlass.Tint` | A colour washed over an attached surface. |
| `TvGlass.IsLiquidGlassSupported` | True on tvOS 26 and later. |
| `TvGlass.CreateEffect(style, tint)` | The `UIVisualEffect` for a style, for your own native views. |

```csharp
TvGlass.SetStyle(infoBar, TvGlassStyle.ClearGlass);
TvGlass.SetCornerRadius(infoBar, 28);
```

## TvFocusTrap

Keeps the remote's focus inside one view while it is up: a dialog, an overlay, a sheet. Views beside it stop taking
focus. The focus moves in when the trap starts and goes back where it was when it ends. Menu runs `MenuCommand`
instead of leaving the screen. Traps nest, and the newest takes Menu.

```xml
<Grid tv:TvFocusTrap.IsActive="{Binding IsSheetOpen}" tv:TvFocusTrap.MenuCommand="{Binding CloseSheetCommand}">
```

```csharp
using var trap = TvFocusTrap.Activate(panel, onMenu: () => { Close(); return true; });
```

`TvFocusTrap.IsAnyActive` tells you whether a trap is up.

## Marquee on focus

Apple TV only moves text while its card has the focus.

- **`TvMarquee.ScrollOnFocusOf`** on a Shiny `Marquee` runs it only while that view, or anything inside it, has the
  focus. It never runs with Reduce Motion on.
- **`TvMarqueeLabel`** is a card title the tvOS way: one line, truncated with an ellipsis while idle, and scrolling
  from the start only while the card has the focus and the text doesn't fit. `FocusSource` defaults to the nearest
  tappable ancestor.

```xml
<shiny:Marquee tv:TvMarquee.ScrollOnFocusOf="{x:Reference card}" ItemsSource="{Binding Headlines}" />
<tv:TvMarqueeLabel Text="{Binding Title}" FontSize="24" FontAttributes="Bold" />
```

`TvMarqueeLabel` members: `Text`, `FontSize`, `FontAttributes`, `TextColor`, `FocusSource`, `Speed` (points per
second) and `IsScrolling`.

## Other public types

- **`TvShinyTheme`**: the TV theme for Shiny's tokens. Use `ShinyThemeManager.SetTheme(new TvShinyTheme(myTvTheme))`.
- **`TvDialogCard`**: the dialog card. `TvDialogCard.Template` is the `DataTemplate` handed to Shiny.
- **`TvToaster`**: the toaster wrapper. Construct it with any `IToaster`.
- **`TvAdaptedCell`** and **`TvAdaptedSupplementaryView`**: the cells and headers of the ported grids.
- **`TvFrostedGlassPlatformView`**: the native view behind FrostedGlassView.

## Every Shiny control on Apple TV

Statuses:
- **Works**: renders and behaves with no TV changes beyond the theme.
- **Adapted**: changed as described above.
- **Needs GraphicsView**: the control (or a part of it) draws with `GraphicsView`, which the tvOS backend is getting
  separately. Without it the page fails to build its native views.
- **Not on TV**: the control has no use on Apple TV.
- **Not checked**: not tried on tvOS.

| Control | tvOS status | Notes |
|---------|-------------|-------|
| Toast / Snackbar (`IToaster`) | Adapted | `TvToaster`: title-safe placement; snackbar action takes the focus; Menu dismisses. Needs the backend's animation ticker. |
| Dialogs (`IDialogService`) | Adapted | `TvDialogCard`: alert, confirm, prompt (the text field opens the TV keyboard) and action sheet. Focus is trapped; Menu cancels. Needs the animation ticker. |
| LoadingOverlay / Overlay | Adapted | Focus is held while shown. Menu closes it with `CloseOnBackdropTap`. Lives in an `OverlayHost` or `ShinyContentPage`. |
| FrostedGlassView | Adapted | Native handler: blur or Liquid Glass. |
| CarouselGallery, StaggeredGrid, VirtualizedGrid | Adapted | Ported handlers; bind the commands, not the events. |
| ShinyButton, ButtonGroup | Adapted | White focused state. Segments with motion icons need GraphicsView. |
| ChipGroup | Adapted, needs GraphicsView | White focused chip. The chips' check and remove icons are GraphicsViews. |
| Avatar, AvatarGroup | Adapted, needs GraphicsView | Glow focus on a tappable avatar. The image is a ShinyImage, whose loading ring is a GraphicsView. |
| ShinyTabBar | Adapted, needs GraphicsView | Tabs grow and turn white under the focus. Tab icons are motion icons (GraphicsView); text tabs work best on TV. |
| TableView + cells | Adapted | Bigger type and white focused rows. SwitchCell toggles on the row. TextPickerCell opens an action sheet (items show their `ToString()`; `DisplayMember` isn't read). PickerCell pushes its page (put the page in a NavigationPage). NumberPickerCell uses the TV prompt. EntryCell opens the TV keyboard. TimePickerCell and DatePickerCell: the backend has no Time or DatePicker. |
| Expander, Accordion | Adapted | The header turns white under the focus; Select expands. |
| Marquee | Adapted (opt-in) | Works as is. `TvMarquee.ScrollOnFocusOf` and `TvMarqueeLabel` give the focus-only behaviour. |
| BadgeView, PillView | Works | |
| StateView | Works | |
| SkeletonView | Works | Checked with `ShimmerEnabled = false`. The shimmer is a MAUI animation, so it needs the ticker. |
| TimelineView | Works | Set `IsScrollable = false` inside a page ScrollView, or the inner ScrollView measures to nothing. |
| Wizard | Works | Back, Next and Finish buttons get the ShinyButton focus state. |
| ProgressBar, Slider, RangeSlider, ShinyFlexLayout, Notch, Tooltip | Not checked | Not drawn with GraphicsView, except Tooltip. Slider needs a swipe or arrow mode that Shiny doesn't have. |
| AnimatedBackgrounds, Gauge, Confetti, BorderBeam, ShineBorder, AnimatedBorder | Needs GraphicsView | Drawn controls. |
| ShinyImage, MotionIconView, SignaturePad, ColorPicker, ImageEditor, ScratchCard, Gantt, Kanban, Ribbon, TagEntry, Walkthrough, DataGrid | Needs GraphicsView | Drawn, or have drawn parts. Several (SignaturePad, ScratchCard, ImageEditor, Kanban drag) are also touch-first. |
| FloatingPanel / OverlayHost, Flyout, FloatingToolbar, ShinyNavBar / ShinyNavigationPage, ShinyTabbedPage | Not checked | Panels and flyouts are gesture-driven. On TV, prefer the backend's TabbedPage and NavigationPage. |
| DurationPicker, DateRangePicker, TimeRangePicker, Scheduler / calendars | Not checked | Calendar grids are touch-sized and need date pickers the backend doesn't have. |
| TextEntry, AutoCompleteEntry, AddressEntry, SecurityPin, PasswordStrength | Not checked | Entry-based. Typing on a TV goes through the system keyboard; for a PIN prefer `TVDigitEntryViewController`. |
| ChatView, QuickEntry, KeyboardShortcuts, KeyboardAccessory | Not on TV | Built around a hardware or on-screen keyboard and touch. |
| MediaPicker, Fab / FabMenu, ZoomPan, Resizable panels, ParallaxCollectionView, CoverFlow, TreeView | Not checked | Touch-first; CoverFlow is a candidate for a later TV port. |
| Haptic feedback (`IFeedbackService`) | Not on TV | No haptics on Apple TV: `UseShinyTvControls()` registers a no-op. |

## Demos

The Shiny TV gallery tab ("Adapted Shiny controls") has these demos. `SAMPLETV_PAGE=<key>` opens one directly.

- `adapted-feedback`: toasts, a snackbar, dialogs and the loading overlay. `SAMPLETV_FOCUS` picks what opens on load:
  dialog, sheet, prompt, snackbar, overlay, toasts or loading.
- `adapted-display`: badges, pills, avatars, chips, a button group, a state view, a skeleton and a timeline.
- `adapted-layout`: an accordion, a TableView settings screen, an onboarding wizard and a ShinyTabBar.
- `adapted-collections`: CarouselGallery, StaggeredGrid and a grouped VirtualizedGrid with catalog artwork.
- `adapted-glass`: FrostedGlassView and TvGlass over artwork, and titles that scroll only on focus
  (`SAMPLETV_FOCUS=blur` shows the pre-tvOS 26 blur).

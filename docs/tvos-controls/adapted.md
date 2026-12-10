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
| `IToaster` becomes `TvToaster` (wrapping Shiny's `Toaster`). | Toasts move into the title-safe area (80/60 pt) with rounder shapes, and hover pause and tap-to-dismiss are off (there is no pointer, and a tappable toast would be a stray focus stop). A snackbar with an action is the one toast the remote can reach: its action becomes a system button, takes the focus while it is up, gives the focus back when it closes, and Menu dismisses it. |
| Toasts, dialogs, confetti and the progress line show over modal pages. | Shiny 3.1.1's services (`ToastManager`, `DialogManager`, `ConfettiHost`, `ProgressLineService`) take `Windows[0].Page` and walk it down to a leaf page; none reads the modal stack, and none takes a host. With a modal up they drew on the page underneath, which the backend shows below the modal with input off. While a modal is up, the native views of Shiny's service layers on that page are drawn in the modal's container, above the modal page, and go back when it closes. Shiny's own bookkeeping is untouched. |
| Shiny's page layers stop hiding the page from the focus engine. | Toasts, dialogs, confetti, the progress line and tooltips live in full-page layers above the content. The backend keeps an input-transparent layout hit-testable (so its children get input), and the focus engine treats a hit-testable view on top as covering everything under it: with a confetti layer on the page (any `Confetti.Trigger` prepares one) or a toast up, the remote couldn't move the focus. A layer now takes input only while something in it does (a dialog's buttons, a snackbar's action). |
| Overlay and LoadingOverlay keep the focus while `IsShown`. | Without this the focus wanders under the scrim. With nothing focusable inside (a loading overlay), an invisible stand-in holds the focus. Menu closes the overlay when `CloseOnBackdropTap` is set. |
| Focus looks for composed controls. | The backend only lifts a tappable view, which barely shows on small or outlined parts. Avatars grow and glow white. Chips, ShinyButtons (and ButtonGroup segments), TableView rows and Expander headers turn white with dark text, like tvOS's own controls. ShinyTabBar tabs grow and their titles turn white. The colours are visual states, so Shiny's own selection colours come back afterwards. |
| TableView at 10-foot sizes. | Shiny's cells default to phone type: the table gets TV title, value and description sizes and roomier padding (only for the properties the app didn't set). In a SwitchCell the row is the focus stop and toggles; its switch is only the indicator. |
| TextPickerCell opens the TV dialog. | Shiny opens a hidden Picker, which a TV can't show. Select now offers the items in an action sheet and sets `SelectedIndex`, then puts the focus back on the row. Items are labelled with `DisplayMember` (read through a MAUI binding, no reflection of ours), else `ToString()`. |
| TimelineView rows get a soft focus platter. | Shiny gives each row the tap that raises `NodeTapped`, so each row is a focus stop. A lift would be clipped by the timeline's own scroller; the row gets a translucent platter instead. |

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

Shiny's events fire as on iOS, each with its command: `ItemSelected`, `ItemAppearing`, `ItemDisappearing` and
`LoadMoreRequested` on all three, `PositionChanged` on CarouselGallery, and `ItemVisible` / `ItemHidden` on
VirtualizedGrid. Shiny raises them only from `internal` methods (`CollectionControlBase.RaiseItemSelected` and the rest)
and has no public or protected path to them in 3.1.1, so the ports call those methods through `UnsafeAccessor`, which
is bound at compile time and is trim- and AOT-safe (no System.Reflection).

An `ObservableCollection` (or any `INotifyCollectionChanged`) ItemsSource updates the grid in place: an append inserts
the new items and keeps the focus where it is. Shiny's own subscription calls Essentials' `MainThread.IsMainThread`,
which has no tvOS implementation and threw on the first change, so the ports replace it with one that runs on the
control's dispatcher. Load more is raised after the collection view's display pass, and only once per page.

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
- **Drawn**: drawn with `GraphicsView`, which the backend renders through its CoreGraphics canvas
  (see [graphics](graphics.md)).
- **Touch only**: the control's whole job is a touch gesture the Siri Remote doesn't have. This is the one thing on
  Apple TV that can't work.
- **Not in the demos**: not exercised by the adapted demos; nothing known to be wrong.

| Control | tvOS status | Notes |
|---------|-------------|-------|
| Toast / Snackbar (`IToaster`) | Adapted | `TvToaster`: title-safe placement; snackbar action takes the focus, Select runs it, Menu dismisses. Shows over modal pages. |
| Dialogs (`IDialogService`) | Adapted | `TvDialogCard`: alert, confirm, prompt (the text field opens the TV keyboard) and action sheet. Focus is trapped; Menu cancels, over a modal page too. |
| LoadingOverlay / Overlay | Adapted | Focus is held while shown. Menu closes it with `CloseOnBackdropTap`. Lives in an `OverlayHost` or `ShinyContentPage`. |
| Confetti (`IConfettiService`, `Confetti.Trigger`) | Adapted | `FireAsync` shows over modal pages; `Trigger="Tap"` on a button fires from Select. Its layer no longer blocks the focus. |
| ProgressLine (`IProgressLineService`) | Adapted | Shows over modal pages. |
| FrostedGlassView | Adapted | Native handler: blur or Liquid Glass. |
| CarouselGallery, StaggeredGrid, VirtualizedGrid | Adapted | Ported handlers. Events and commands fire; observable sources update in place. |
| ShinyButton, ButtonGroup | Adapted | White focused state; Select picks a segment. |
| ChipGroup | Adapted | White focused chip; Select toggles. The check and remove icons are drawn. |
| Avatar, AvatarGroup | Adapted | Glow focus on a tappable avatar. |
| ShinyTabBar | Adapted | Tabs grow and turn white under the focus; Select switches. Text tabs read best on TV. |
| TableView + cells | Adapted | Bigger type and white focused rows. SwitchCell toggles on the row (one focus stop). TextPickerCell opens an action sheet labelled by `DisplayMember`. PickerCell pushes its page (put the page in a NavigationPage). NumberPickerCell uses the TV prompt. EntryCell opens the TV keyboard. |
| Expander, Accordion | Adapted | The header turns white under the focus; Select expands and collapses. |
| Marquee | Adapted (opt-in) | Works as is. `TvMarquee.ScrollOnFocusOf` and `TvMarqueeLabel` give the focus-only behaviour. |
| TimelineView | Adapted | Works inside a page ScrollView with `IsScrollable` left on. Rows take the focus with a platter. |
| Wizard | Works | Back, Next and Finish get the ShinyButton focus state; Select steps both ways. |
| BadgeView, PillView, StateView | Works | |
| SkeletonView | Works | The shimmer runs on the backend's animation ticker. |
| AnimatedBackgrounds, Gauge, BorderBeam, ShineBorder | Drawn | Verified in the `shiny-drawn` demo. |
| SignaturePad, ScratchCard, ImageEditor gestures, ColorPicker spectrum, Kanban drag, ZoomPan, Resizable panels | Touch only | They draw, but drawing a signature, scratching, pinching, dragging a card or a splitter needs a touch screen or a pointer. |
| ChatView, QuickEntry, KeyboardShortcuts, KeyboardAccessory | Touch only | Built around a hardware or on-screen keyboard and touch. |
| Haptic feedback (`IFeedbackService`) | Touch only | No haptics on Apple TV: `UseShinyTvControls()` registers a no-op. |
| ProgressBar, Slider, RangeSlider, ShinyFlexLayout, Notch, Tooltip, ShinyImage, MotionIconView, Gantt, Ribbon, TagEntry, Walkthrough, DataGrid, TextEntry, AutoCompleteEntry, AddressEntry, SecurityPin, PasswordStrength, DurationPicker, DateRangePicker, TimeRangePicker, Scheduler, FloatingPanel, Flyout, FloatingToolbar, ShinyNavBar, ShinyTabbedPage, MediaPicker, Fab, FabMenu, ParallaxCollectionView, CoverFlow, TreeView | Not in the demos | On TV prefer the backend's TabbedPage and NavigationPage to Shiny's page chrome, and `TVDigitEntryViewController` (`ITvDigitEntry`) to a PIN field. |

## Demos

The Shiny TV gallery tab ("Adapted Shiny controls") has these demos. `SAMPLETV_PAGE=<key>` opens one directly.

- `adapted-feedback`: toasts, a snackbar, dialogs, the loading overlay, confetti (the service and `Trigger="Tap"`)
  and the progress line. `SAMPLETV_FOCUS` picks what opens on load: dialog (the default), sheet, prompt, snackbar,
  overlay, toasts, loading, confetti, progress or none. Opened from the gallery it is a modal page, which is how the
  services are shown working over modals.
- `adapted-display`: badges, pills, avatars, chips, a button group, a state view, a skeleton and a timeline, in a page
  ScrollView.
- `adapted-layout`: an accordion, a TableView settings screen (with a `DisplayMember` picker), an onboarding wizard and
  a ShinyTabBar.
- `adapted-collections`: CarouselGallery, StaggeredGrid (an ObservableCollection that loads more pages) and a grouped
  VirtualizedGrid with catalog artwork, and a log of Shiny's events.
- `adapted-glass`: FrostedGlassView and TvGlass over artwork, and titles that scroll only on focus
  (`SAMPLETV_FOCUS=blur` shows the pre-tvOS 26 blur).

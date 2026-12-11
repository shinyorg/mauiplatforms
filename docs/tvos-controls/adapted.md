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

## The rest of Shiny's controls

Each group has its own adapter in `Adapted/` (`TvAdaptedInputs`, `TvAdaptedPickers`, `TvAdaptedPanels`, `TvAdaptedData`,
`TvAdaptedSchedule`, `TvAdaptedChrome`, `TvAdaptedMedia`, `TvAdaptedTabs`), run as each view gets its native view. They
share a few rules:

- **Arrows that adjust.** A control that takes Left / Right (a slider, a cover flow, a tree row) takes them only while it
  has the focus; it keeps the focus for those arrows and lets the others move on.
- **Hover becomes focus.** Tooltips, ribbon tips and hover-triggered motion icons show while their target has the focus.
- **Anything that opens keeps the focus.** Pickers, sheets, flyouts, the walkthrough callout, FabMenu, FloatingToolbar,
  the filter menu and the image viewer trap the focus while they are up. Menu closes them (even straight after they
  open) and the focus goes back to what opened them.
- **10-foot sizes.** Shiny's phone sizes are raised only where the app didn't set its own.
- **No reflection.** Shiny's internals are reached with `UnsafeAccessor` only.

Fixes under all of them:

- Shiny wraps a page's content in its overlay root through MAUI's own page mapper, which the tvOS backend doesn't use, so
  the first tooltip or suggestion list rebuilt the page under the focus and crashed the focus engine. The root is now
  installed as each ContentPage gets its native view.
- Shiny's page layers and its OverlayHost take input only while something in them does, so they no longer hide the page
  from the focus engine.
- Essentials' `MainThread` has no tvOS implementation (it throws). Where Shiny calls it on a change (MediaPickerButton's
  photos and its carousel), the subscription is taken over and runs on the control's dispatcher.

`TvMediaPicker` (public) is MAUI's `IMediaPicker` for Apple TV over the Photos library, installed as
`MediaPicker.Default`: a grid of focusable thumbnails, Select picks (several: Select ticks, Add finishes), Menu cancels.
There is no camera (`CapturePhotoAsync` throws `FeatureNotSupportedException`). The app needs
`NSPhotoLibraryUsageDescription`.

Backend fixes these needed (`src/Platform.Maui.TvOS`):

- `TvOSContainerView`: `PressFilter` (a composed control takes a press before the focus engine) and `HoldsFocus` (the
  focus stays for the arrows it takes).
- `CollectionViewHandler`: `Header` / `Footer` (as supplementary views), grouped sources (`IsGrouped`,
  `GroupHeaderTemplate`) and `ItemsUpdatingScrollMode.KeepItemsInView`.
- `ImageHandler`: `ImageSource.FromStream`, and an SF Symbol for a file name that isn't in the bundle.
- `EntryHandler`: Focused / Unfocused while the TV keyboard is up; "next" moves the keyboard to the next field.
- `LabelHandler`: a label with a tap is a focus stop and Select raises it.
- `ScrollViewHandler`: `ScrollToAsync` and `ScrollX` / `ScrollY`.
- `PickerHandler`: maps `Font`. `TvOSViewHandler`: `MaximumWidth` / `MaximumHeight` clamp the measure.

## Every Shiny control on Apple TV

Statuses:
- **Works**: renders and behaves with no TV changes beyond the theme.
- **Adapted**: changed as described above.
- **Drawn**: drawn with `GraphicsView`, which the backend renders through its CoreGraphics canvas
  (see [graphics](graphics.md)).
- **Touch only**: the control's whole job is a touch gesture the Siri Remote doesn't have. This is the one thing on
  Apple TV that can't work.

| Control | tvOS status | Notes |
|---------|-------------|-------|
| Toast / Snackbar (`IToaster`) | Adapted | `TvToaster`: title-safe placement; snackbar action takes the focus, Select runs it, Menu dismisses. Shows over modal pages. |
| Dialogs (`IDialogService`) | Adapted | `TvDialogCard`: alert, confirm, prompt (the text field opens the TV keyboard) and action sheet, all centred on screen (Shiny docks action sheets at the bottom, phone style). Focus is trapped; Menu cancels, over a modal page too. |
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
| Slider, RangeSlider | Adapted | While focused, Left / Right (Up / Down when vertical) move one step: `Step`, else the next mark when it snaps to marks, else a twentieth of the range. A RangeSlider moves one thumb at a time; Select switches thumbs. Shiny's tap path runs, so the changed and drag-completed events and commands fire. The moving thumb grows and glows; 10-foot thumb, track and value sizes. |
| ProgressBar | Works | Display only; the indeterminate bar animates on the backend ticker. |
| TextEntry | Works | Select opens the TV keyboard; the floating label and focus border follow editing. Its tools (Show, clear, stepper) are focus stops that turn white. The keyboard's return key commits; its Menu throws the typing away. |
| PasswordStrength | Adapted | The field and the Show/Hide tool are separate focus stops; rules (22 pt) and meter (8 pt) at 10-foot sizes. |
| TagEntry | Adapted | The keyboard's return key commits a tag. A chip's remove button is a focus stop: the chip turns white and grows; Select removes it and the focus moves to the next chip. |
| SecurityPin | Adapted | The cells are the focus stop. Select opens the system digit entry (`TVDigitEntryViewController`, titled by the pin's `SemanticProperties.Description`); the digits go through Shiny's field, so `Value` and `Completed` fire. Menu cancels. |
| AutoCompleteEntry | Adapted | The suggestions come back when the full-screen keyboard closes (or the focus returns to the field). Down / Up move between the field and the list, rows turn white, Select picks, Menu closes. List 420 tall. |
| AddressEntry | Adapted | As AutoCompleteEntry; Shiny's 13 pt rows become 26 pt and its list 420 tall. |
| DurationPicker | Adapted | Its sheet gets 10-foot type, tall rows and a fixed TV height. Select on hours or minutes opens the tvOS list; Done commits; Menu cancels and returns the focus. Needs a ShinyContentPage or OverlayHost. |
| DateRangePicker | Adapted | The popup traps the focus; a bigger, wider calendar; a focused day turns white; after both days the focus moves to Apply; the month arrows keep the focus; Menu cancels. |
| TimeRangePicker | Adapted | The popup traps the focus; a wider card and bigger rows; picking a start moves to the end column, picking an end moves to Apply; Menu cancels. |
| FloatingPanel | Adapted | The focus is trapped while it is open and returns on close; Menu closes it, locked or not. |
| FlyoutView / FlyoutPanel | Adapted | An expanded overlay panel traps the focus; Menu returns it to `CollapsedState` and the focus returns. A docked (push, no scrim) panel stays part of the page. |
| Walkthrough | Adapted | The focus is trapped in the callout and lands on Next at each step; Select advances, Left / Right reach Back and Skip, Menu skips the tour. Links turn white under the focus; the callout is up to 760 wide with TV type. |
| DataGrid | Adapted | Rows and sortable headers are focus stops with a platter; Select selects a row or sorts (the focus stays on the sorted header). Play/Pause on a header opens its filter menu (focus held, Menu closes). |
| TreeView | Adapted | One focus stop per row: Select selects and opens or closes a folder; Right opens, Left closes or goes to the parent. The focus survives Shiny's rebuild. |
| SchedulerCalendarView | Adapted | Two-digit dates fit (Shiny's 24 pt label cut them); the day cell takes the focus. Select picks the day and lists its events in the TV action sheet (`OnEventSelected`); Menu cancels. |
| SchedulerAgendaView | Adapted | A wider time column; each event is a focus stop (Select raises `OnEventSelected`); the date strip works. Free half hours the provider allows (`CanSelectAgendaTime`) are focus stops too ("+ 10:30 AM"); Select raises Shiny's time-slot tap (`OnAgendaTimeSelected`). |
| SchedulerCalendarListView | Adapted | Day headers and events through the backend's grouped CollectionView; events are focus stops (Select raises `OnEventSelected`); pages backwards without jumping. |
| GanttView | Adapted | TV sizes; task rows are focus stops (Select raises `TaskTapped`, Right / Left expand and collapse, the timeline follows the focus); Left / Right scroll the focused timeline. Its drawn header and bar labels are drawn larger (about 1.8x and 1.6x) through a wrapping canvas. |
| ShinyNavBar | Adapted | A 150 pt bar padded to the title-safe area, 40 pt icons and title, focus platters on its buttons; Select runs them. |
| Ribbon | Adapted | Tabs, the application button and commands are focus stops with a platter; their hover tips show on focus. Icons (52 / 30 pt) and labels (26 pt) at 10-foot sizes. |
| Tooltip, TooltipProperties | Adapted | Hover and long press show the bubble while the target has the focus. A Tap tooltip toggles with Select and closes on Menu or when the focus leaves. Play/Pause on the target runs the open bubble's tap (`Tapped`, `Command`, `DismissOnTap`); the focus never moves into the bubble. 10-foot bubble sizes. |
| FloatingToolbar | Adapted | Opens with Select on its target, whatever the trigger. While it is open the focus is held on its items (platter, 72 pt); Menu closes it and the focus returns to the target. |
| NotchView | Works | Select toggles it (raises `Tapped` / `Command`). |
| Fab | Adapted | An 80 pt button, 36 pt icon, 28 pt text; Select runs it. Icon names that aren't images fall back to SF Symbols. |
| FabMenu | Adapted | Select opens it; the focus is held in the items and main button (the backdrop is not a stop). Menu or an item closes it and the focus returns to the button. The button sits inside the title-safe margins. |
| CoverFlowView | Adapted | One focus stop: Left / Right go to the previous / next cover (`Previous()` / `Next()`, so `PositionChanged` fires), Select picks the centre cover (`ItemSelected`). The centre cover grows under the focus instead of the whole stage lifting. |
| ShinyImage | Works | Needed the backend to show `ImageSource.FromStream` (Shiny's image cache hands its bytes over as a stream). |
| MotionIconView | Adapted | `Loop` and `Appear` work as is. The default Hover trigger plays while the icon (or the card or button it sits in) has the focus and finishes its cycle when the focus leaves; Press makes the icon a focus stop that plays on Select. A focused bare icon grows and turns white. |
| ShinyFlexLayout | Works | Pure layout: wrap, grow, shrink, basis and order lay out as elsewhere, and the focus moves through focusable children row by row. |
| MediaPickerButton (MediaPicker) | Adapted | MAUI has no media picker on tvOS and the system pickers (`PHPickerViewController`, `UIImagePickerController`) don't exist there: `TvMediaPicker` picks from the Photos library instead. The button goes straight to the library (no camera); picked photos show in its strip; Select on a photo opens the viewer, which keeps the focus and closes with Menu. |
| ImageViewer | Adapted | The full-screen overlay keeps the focus (its close, previous / next and edit buttons) and Menu closes it; a bigger close button. |
| ShinyTabbedPage | Adapted | The bar moves to the top; moving the focus along it shows each tab (Select still works); Down goes into the tab; Menu in a tab goes back to its tab. Shiny's full-page centre-menu layer no longer hides the content. 10-foot bar, icon and label sizes. |
| ParallaxCollectionView | Works | Needed the backend to show a CollectionView's `Header` (its spacer); the hero then shrinks as the focus scrolls the list. |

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
- `adapted-inputs`: TextEntry, PasswordStrength, TagEntry, SecurityPin (the system digit entry), AutoCompleteEntry and
  AddressEntry, then Slider, RangeSlider and ProgressBar.
- `adapted-pickers`: DurationPicker, DateRangePicker and TimeRangePicker on a ShinyContentPage.
- `adapted-panels`: a FloatingPanel sheet, a start-side FlyoutPanel and a three-step Walkthrough. `SAMPLETV_FOCUS` =
  sheet, flyout or tour opens one on load.
- `adapted-data`: a DataGrid of the catalog (Play/Pause on a header filters) and a TreeView of a library.
- `adapted-schedule`: SchedulerCalendarView, SchedulerAgendaView with its date strip, GanttView and
  SchedulerCalendarListView.
- `adapted-chrome`: ShinyNavBar, Ribbon, Tooltips (focus, long press and tap), FloatingToolbar, NotchView, Fab and
  FabMenu. `SAMPLETV_FOCUS=fabmenu` opens the menu on load.
- `adapted-media`: CoverFlowView, ShinyImage, MotionIconView, MediaPickerButton (with its viewer) and ShinyFlexLayout.
  `SAMPLETV_FOCUS=picker` starts on the photo strip.
- `adapted-tabs`: a ShinyTabbedPage whose Home tab is a ParallaxCollectionView.

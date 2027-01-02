# Accessibility: VoiceOver on macOS and iOS (and what the core gives every bridge)

The Skia backend draws each window into one GPU surface, so to the platform the whole UI is a single view. Every host
bridges the same semantics tree to its platform's accessibility API:

| Host | Bridge | Doc |
|---|---|---|
| Web | Transparent ARIA elements over the canvas (`WebSemantics`, `maui-skia-web.js`) | this page, "Web" |
| macOS | NSAccessibility: virtual `NSAccessibilityElement` children of the Metal view (`MacAccessibility.cs`) | this page |
| iOS | UIAccessibility: the Metal view is an accessibility container of `UIAccessibilityElement`s (`IosAccessibility.cs`) | this page |
| Android | `AccessibilityNodeProvider` (TalkBack) | [accessibility-android.md](accessibility-android.md) |
| Linux | GTK 4 accessibility: an invisible proxy widget per item over the GL area, exported by GTK's AT-SPI backend (Orca) | [accessibility-linux.md](accessibility-linux.md) |

## The core (shared by every bridge)

All in `src/Platform.Maui.Skia/Platform/SkiaAccessibility.cs` and `SkiaSemanticActions.cs`, additive over the tree the
web host already used.

- **`SkiaAccessibility.Collect(root, includeScrollContainers, includeOffscreen)`**: the tree, in reading order. Each
  `SkiaSemanticNode` has role, label, hint, value, checked/selected, heading level, enabled, placeholder and bounds,
  plus optional extras: `ParentId`, `Range` (min, max, value, step) and the derived `RangeFraction`, `TextSelection`,
  `TextLength`, `IsEditable`, `IsPassword`, `IsMultiline`, `IsReadOnly`, `IsFocusable`, `IsFocused`, `AutomationId`,
  `Scroll` (scroll containers), and `Capabilities` (flags: Activate, Focus, Increment, Decrement, SetText, Scroll,
  ShowMenu) so a bridge knows which platform actions to offer.
- **Offscreen items** (`includeOffscreen: true`, used by both Apple bridges): content of a scroll view that is scrolled
  out of view is read too, with its full bounds and `IsOffscreen = true`. A screen reader can then move to it (VoiceOver
  swipes on iOS, VO-arrows on the Mac) and the bridge scrolls it in (`SkiaSemanticAction.ShowOnScreen`). Without this,
  everything below the fold was unreachable except by scrolling blind.
- **Acting by id**: `SkiaAccessibility.Perform(root, id, SkiaSemanticAction)` with Activate (a synthesized tap at the
  middle of the item's *visible* part; text fields take focus with the caret at the end instead, as native fields do),
  Focus, Increment / Decrement (one range step through `SemanticSetValue`, else the arrow keys the view handles),
  ShowMenu (a secondary click: the context menu), ScrollForward / Backward / Left / Right (a page of the nearest scroll
  view that can move that way) and ShowOnScreen. Acting on an offscreen item scrolls it into view first.
  `SetText` / `SetSelection` edit a field as the user would (undo, MaxLength, `TextChanged`); `Text(root, id)` gives a
  field's `ISkiaSemanticText` (bounds of a text range, line of an index, range of a line) for VoiceOver's text cursor;
  `ScrollPosition(root, id)` gives "page 2 of 5". `SkiaSemanticActions` (from the Android work) does the same by node.
- **`SkiaSemanticsMonitor`**: keeps one window's tree for a bridge. `Nodes` is collected lazily after the scene changed
  (frames, layout), and once the bridge sets `IsActive` (assistive technology asked for the tree), it diffs the tree a
  moment (150 ms) after frames settle and raises `Changed` with: structure changed (items came, went, reordered or
  changed role), bounds only, value changed (value, label, checked, selected, enabled), text selection changed, focus
  changed (and the focused node), removed ids, and screen changed (the modal page or dialog assistive technology is
  confined to opened or closed).
- **New roles**: `Stepper` (Stepper now reads, with its value and range), `MenuBar` and `MenuItem` (the drawn menu
  bar's titles, and the entries of every drawn menu: context menus, menu bar menus, the navigation bar's overflow).
- **View hooks**: `SkiaView.OnSemanticAction` (a view can take an action itself), `SkiaSemantics.HasContextMenu`
  (set from `FlyoutBase.ContextFlyout`), `SkiaVirtualSemantic.Enabled` (disabled menu entries), and the hooks the
  Android work added (`SemanticRange`, `SemanticSetValue`, `SemanticSetText`, `SemanticScrollPage`, ...).
- Fixed on the way: `SkiaTextBoxView.CursorPosition` returns the selection's start (it returned the moving end, so a
  selection set from outside cascaded through the handler's echo to the end of the text).

## Core contract (for the bridge waves)

Phases 0 and 1 of [accessibility-plan.md](accessibility-plan.md) put everything a bridge needs into the core. A bridge
(web, Android, macOS, iOS today; Linux AT-SPI and Windows UIA next) only maps; it never walks views or compares trees.

### One monitor per window

```csharp
var monitor = new SkiaSemanticsMonitor(root, new SkiaSemanticsOptions(
    IncludeScrollContainers: true,   // scroll views are nodes (TalkBack, UIA, AT-SPI scroll them)
    IncludeOffscreen: true,          // content scrolled out of view is read (IsOffscreen, real bounds)
    Delay: TimeSpan.FromMilliseconds(150)));   // SkiaSemanticsOptions.Flat = what the Apple bridges use
monitor.IsActive = true;             // assistive technology is listening: Changed is raised
monitor.Changed += (_, changes) => ...;
monitor.Requested += (_, request) => ...;
```

- `Nodes` is an immutable snapshot in reading order (read again lazily after frames or layout). `this[id]`,
  `ChildrenOf(parentId)` (null: the top level), `HitTest(windowPoint)`, `Focused`, `Invalidate()` (after a bridge
  acted), `Flush()` (diff now; tests and bridges that need the result at once).
- **Ids** are stable for a view's lifetime (`SkiaAccessibility.IdOf(view)`); a virtual part is `"<view id>.<index>"`.
- `SkiaSemanticsMonitor.Diff(previous, current)` and `TextChange(before, after)` are public, for bridges with their own
  snapshots (an off-thread UIA cache).

### Change records (`SkiaSemanticChanges`)

| Member | Map to |
|---|---|
| `Added`, `Removed` | element created / destroyed (AXUIElementDestroyed, UIA StructureChanged, AT-SPI children-changed) |
| `ChildrenChanged` (parent ids, null = top) | per-parent structure events (aria-owns patch, UIA ChildrenInvalidated, AT-SPI children-changed) |
| `Nodes`: `SkiaSemanticNodeChange(Node, Kind, Text)` with `Kind` flags `Name`, `Value`, `State`, `Range`, `TextSelection`, `Bounds`, `LiveRegion`, `Role`, `Collection`, `Actions`, `Offscreen` | one platform event per flag (AXTitleChanged for Name, AXValueChanged for Value/State/Range, UIA property changed, AT-SPI property/state-changed) |
| `Nodes[i].Text`: `SkiaTextChange(Start, Removed, Added, Before)` | text-changed events (Android TYPE_VIEW_TEXT_CHANGED, UIA TextChanged, AT-SPI text-changed:insert/delete) |
| `FocusMoved`, `FocusMovedTo` | focus events |
| `Screen`: `SkiaScreenChange(Opened, RootId, Title)` | a dialog or modal page opened / closed (iOS ScreenChanged, Android window state + pane title, UIA Window_WindowOpened, AT-SPI window events) |
| `BoundsOnly` | nothing for bridges that compute frames live |
| `StructureChanged`, `BoundsChanged`, `ValueChanged`, `SelectionChanged`, `FocusChanged`, `Focused`, `ScreenChanged` | the first bridges' summary, derived from the above |

`LiveRegion` is set when a node with `LiveSetting` Polite/Assertive changes its name or value: platforms with live
regions (Android `setLiveRegion`, ARIA `aria-live`, UIA LiveRegionChanged, AT-SPI live) use them; VoiceOver has none, so
the Apple bridges announce the node's text.

### Requests (`Requested`)

| `SkiaSemanticRequest.Kind` | From | Bridges |
|---|---|---|
| `Announce` (`Text`, `Politeness`) | `SemanticScreenReader.Announce` (every host registers `SkiaSemanticScreenReader`, which tries the active window's bridge first and falls back to the Essentials' implementation), `SkiaRoot.Announce`, `view.Announce(...)` | macOS AXAnnouncementRequested (priority by politeness), iOS UIAccessibility Announcement, Android announceForAccessibility (to become a live-region event), web aria-live regions; Linux/Windows: set `Handled` once they speak it (UIA NotificationEvent, `gtk_accessible_announce`) |
| `MoveAccessibilityFocus` (`NodeId`, `Node`: the view's node or its nearest ancestor in the tree) | `view.SetSkiaSemanticFocus()` (MAUI's own `SetSemanticFocus` throws for drawn views on iOS/Android and does nothing elsewhere), `SkiaRoot.RequestSemanticFocus`, the `SetSemanticFocus` handler command | iOS LayoutChanged(element), macOS AXLayoutChanged with AXUIElementsKey, Android ACTION_ACCESSIBILITY_FOCUS, web DOM focus on the mirror element |

Set `Handled = true` when done; an unhandled announcement falls back to the host's Essentials implementation.

### The node (`SkiaSemanticNode`)

Besides role, label, hint, value, checked, selected, heading level, enabled, placeholder, bounds, `ParentId`, `Range`,
`TextSelection`, `Scroll`, `IsEditable`/`IsPassword`/`IsMultiline`/`IsReadOnly`/`TextLength`, `IsFocusable`/`IsFocused`,
`AutomationId`, `IsOffscreen` and `Capabilities`:

| Member | Meaning |
|---|---|
| Roles `Dialog`, `Alert`, `ListItem`, `Grid`, `Cell`, `ComboBox`, `Menu`, `TabList`, `Toolbar`, `RadioGroup` | `SkiaAccessibility.IsContainer(role)` says which hold children; `IsStructural(node)` marks unnamed containers a flat bridge can skip |
| `Collection` (`ItemCount`, `RowCount`, `ColumnCount`, `SelectionMode`, `IsHierarchical`) | on List/Grid, counted from the items source (virtualized items included) |
| `CollectionItem` (`Index`, `SetSize`, `Row`, `Column`, spans, `PositionInSet`) | list items, grid cells, calendar days, and radio buttons/tabs/menu items (place among their siblings) |
| `Expanded` | pickers (popup open), the flyout menu button, menu bar titles, `SkiaSemanticProperties.IsExpanded` |
| `IsBusy`, `IsRequired`, `ErrorText`/`IsInvalid`, `IsModal` | running activity indicator; required/invalid fields; dialogs |
| `LiveSetting`, `Landmark` | live regions; landmarks (tab bar and Shell flyout: Navigation; app-set Search/Main/...) |
| `CustomActions` (`Id`, `Label`) | SwipeView items, context menu entries (and those of merged descendants); run with `SkiaAccessibility.PerformCustomAction(root, id, actionId)` |
| `LabeledById`, `IsRightToLeft`, `Language` | relations (aria-labelledby, AXTitleUIElement, LABELLED_BY, UIA LabeledBy); text direction; language (null: the app's) |
| `Capabilities` adds `ExpandCollapse`, `Dismiss`, `ScrollToIndex` | `Perform(Expand/Collapse/Dismiss)`; `SkiaAccessibility.ScrollToIndex(root, listId, index)` realizes an unrealized item |

**Merging.** A view that merges (a list item, a SwipeView row, a view whose only meaning is a primary single tap) is one
node whose label is its descendants' texts joined by ", " (Description wins), unless something inside it is
interactive: then it stays a container (a tap view becomes a `Group` that activates). Tap-only views read as `Button`,
take keyboard focus and tap on Enter/Space or a screen reader's press (`SkiaSemantics.Tap`); a view covering most of the
window doesn't qualify. Opt out with `AutomationProperties.IsInAccessibleTree=false`, or pick a role with
`SkiaSemanticProperties.Role`.

### Text

`SkiaAccessibility.Text(root, id)` returns `ISkiaSemanticText` for fields **and labels**: `SemanticTextValue`,
`GetBoundary(offset, Character | Word | Sentence | Line | Paragraph | Document)` (graphemes from the shaper's cluster
data, lines from the laid-out text), `GetRangeRects(start, length)` (one per line, window coordinates),
`GetOffsetAtPoint(windowPoint)`, `VisibleRange`, `SemanticLineCount`, plus the older `GetSemanticRangeBounds`,
`GetSemanticLine`, `GetSemanticLineRange`. `SkiaTextNavigation.Next/Previous(text, offset, unit)` step by unit (UIA
`Move`, Android `ACTION_NEXT_AT_MOVEMENT_GRANULARITY`, AT-SPI `get_string_at_offset`).

### Keyboard (in the core, every host gets it)

Tab / Shift+Tab walk the active layer's focusable views by `SkiaSemanticProperties.TabIndex` then reading order,
skipping `IsTabStop=false` (.NET MAUI 11 has no TabIndex/IsTabStop of its own); a radio group or a list's items are one
stop (the checked/selected one), and the arrow keys, Home and End move inside it (radio buttons are checked as focus
moves, lists realize the next item). Enter/Space tap a tap-only view or select a list item. Escape closes the top
overlay, else the top modal page (as Android's back does). Focus goes back to where it was when a dialog, menu or modal
page closes; Tab stays inside a modal layer. Every focusable view gets the standard focus ring after keyboard use
unless it draws its own (`SkiaView.DrawsDefaultFocusRing`). Return in an Entry whose `ReturnType` is Next focuses the
next text field in Tab order ([text.md](text.md#on-screen-keyboard-return-keys-and-autofill)).

### System preferences

`SkiaAccessibilitySettings` (`ReduceMotion`, `IncreaseContrast`, `ReduceTransparency`, `BoldText`, `TextScale`,
`IsScreenReaderRunning`, `Update(...)`, `Changed`), filled by the hosts: macOS NSWorkspace display options, iOS
UIAccessibility and Dynamic Type, Android animator scale / font scale / font weight adjustment / contrast / TalkBack,
the web's media queries, Linux's GtkSettings and GNOME GSettings (animations, contrast, text-scaling-factor or
gtk-xft-dpi, Orca's switch) and Windows' system parameters and registry (animation effects, contrast themes,
transparency, text size, screen reader). The core
honors them: hosts' tickers derive from `SkiaTicker` (MAUI animations finish at once under reduce motion), page pushes,
flyouts, SwipeView and animated scrolls jump, `SkiaTheme.Current` returns `HighContrastLight/Dark` (wider focus ring)
and an opaque scrim, and text with `TextStyle.AutoScale` (MAUI's `FontAutoScalingEnabled`, on by default) is scaled by
`TextScale` and made heavier under bold text.

### Testing hooks

- `SkiaAccessibility.DumpTree(root)`: the normalized tree as JSON (role, name, automationId, value, states, actions,
  collection, position, range, live, landmark, customActions, children). `SKIA_A11Y_DUMP=path` writes it on every
  change on any head.
- The conformance page (`samples/SampleGallery/Pages/AccessibilityConformancePage.cs`, `conf-*` ids): open it alone with
  `SKIA_START_PAGE=conformance` (Android: an intent extra; web: `?maui-skia-start-page=conformance`), or from the
  gallery. `tests/a11y/conformance.expected.json` is its golden tree; `tests/Platform.Maui.Skia.Tests` hosts MAUI
  headless and compares (`UPDATE_A11Y_GOLDEN=1` rewrites it).

## macOS (VoiceOver)

`MacAccessibility` per window, created in `MacSkiaWindowHost.Attach`. The Metal view stays an ignored container, so
the items appear directly in the window (no "interact with group" step): its `accessibilityChildren` are the top-level
`MacAccessibilityElement`s (one per node, kept by id, so VoiceOver's place survives updates), followed by the native
views placed over the canvas (web views). Elements nest as the tree does (`SkiaAccessibility.Nest`): a list's rows,
a tab bar's tabs, a radio group's buttons and a dialog's controls are the children of their container; containers that
only structure the tree (an unlabeled group or scroll view) stay out. Lists report AXRowCount / AXColumnCount from the
items source and their rows AXIndex; AXExpanded and AXModal follow the node. `accessibilityHitTest:` returns the topmost on-screen item (or a native view over
the canvas); `accessibilityFocusedUIElement` the item holding the scene's keyboard focus.

| Node | NSAccessibility |
|---|---|
| Role | Button → AXButton; TextField → AXTextField, or AXTextArea for an Editor, AXSecureTextField subrole for passwords; CheckBox → AXCheckBox; Switch → AXCheckBox / AXSwitch; RadioButton → AXRadioButton; Tab → AXRadioButton / AXTabButton; Slider → AXSlider; Stepper → AXIncrementor; ProgressBar → AXProgressIndicator; Image → AXImage; Header → AXHeading (value = level); Link → AXLink; List → AXList; Grid → AXGrid; TabList → AXTabGroup; RadioGroup → AXRadioGroup; Toolbar → AXToolbar; Menu → AXMenu; Group, dialog → AXGroup (AXDialog subrole); MenuBar / MenuItem → AXMenuBar / AXMenuItem; text → AXStaticText (the text is its value). |
| Text | Label → AXDescription (and AXTitle for buttons, menu items, toggles, tabs, links); Hint → AXHelp; placeholder → AXPlaceholderValue; AutomationId → AXIdentifier. |
| Value / state | Field text (bullets for passwords); 0/1 for toggles and radio buttons; selected for tabs; sliders and progress bars as a percentage of their range (AXMinValue 0, AXMaxValue 100) with the control's own text as AXValueDescription; steppers their value. AXEnabled, AXSelected, AXFocused (settable: moves the scene's focus). |
| Frame | Computed when asked (scene rect → window → screen), so it follows window moves and scrolling without notifications. Offscreen items report their real (offscreen) frame. |
| Actions | AXPress, AXIncrement, AXDecrement, AXShowMenu (only where the node supports them, via `isAccessibilitySelectorAllowed:`), AXScrollToVisible (AppKit routes it to the legacy `accessibilityPerformAction:`, which the element exports). |
| Text editing | Settable AXValue (replaces the text) and AXSelectedTextRange (moves the caret / selection); AXNumberOfCharacters, AXSelectedText, AXVisibleCharacterRange, AXInsertionPointLineNumber; AXStringForRange, AXAttributedStringForRange, AXBoundsForRange (VoiceOver's cursor), AXLineForIndex, AXRangeForLine, AXRangeForIndex. |
| Notifications | AXLayoutChanged (structure or screen changed), AXValueChanged + AXTitleChanged (value/label changes), AXSelectedTextChanged, AXFocusedUIElementChanged (on the item, or the window when focus left the scene), AXUIElementDestroyed (items that went away). |

Announcements (`SemanticScreenReader.Announce`) already went through `AXAnnouncementRequested` in the macOS
Essentials. The menu bar is the system one on macOS (MenuBarItems become NSMenus), so it is native already.

### Verified (2026-12-07, the gallery's macOS head)

With a small Swift AX client (`tests/skia-macos-ax/axtool.swift`: `swiftc -O axtool.swift -o axtool`, then
`axtool <pid> dump|press|increment|decrement|setvalue|setrange|focus|text|scrolltovisible|observe ...`; the calling
terminal needs the Accessibility permission). Excerpt of `axtool <pid> dump 2` on the Accessibility page:

```
AXWindow (AXStandardWindow) title="MAUI Skia Gallery" FOCUSED @388,115 1024x752 [AXRaise]
  AXHeading desc="A level 2 heading" value="2" id=a11y-heading @760,571 580x25
  AXButton title="Toggle heading" desc="Toggle heading" @760,608 580x39 [AXPress]
  AXButton title="Close" desc="Close" help="Closes the current panel" id=a11y-close @760,856 44x11 [AXPress]
  AXStaticText value="4 dollars 99 per month" id=a11y-price @820,864 70x2
  AXImage desc="Sea green" id=a11y-swatch @906,852 44x15
  AXCheckBox (AXSwitch) desc="Wi-Fi" value="0" id=a11y-wifi @966,858 52x9 [AXPress]
  AXImage desc="The .NET bot waving" id=a11y-bot @760,910 110x64            <- offscreen (below the window)
  AXTextField desc="Full name" help="As it appears on your card" id=a11y-name placeholder="Jane Doe" @760,988 580x36 [AXPress]
  AXTextField desc="Email address" id=a11y-email placeholder="you@example.com" @760,1362 580x36 [AXPress]
  ...
```

and on the Controls page `AXSlider value="50" [AXIncrement,AXDecrement]`, `AXIncrementor value="0"`,
`AXRadioButton title="Option A" value="1"`, `AXProgressIndicator`, `AXTextArea` for the Editor.

- AXPress on "Toggle heading" turned the heading into static text and back; on the Wi-Fi switch, value 0 → 1; on
  "Click me!" the click counter went to 1; on the offscreen "Option B" the page scrolled it in and selected it; on the
  offscreen "Include the hidden row" the row (a label and "Hidden button") appeared and the button read "Exclude the row
  again".
- Setting AXValue on the menu's filter field filtered the demos ("2 of 40 demos"); on the Email entry, then
  AXSelectedTextRange {1,3}: AXSelectedText "ell", AXBoundsForRange a rect over the text.
- AXIncrement on the slider: 50 → 55 (and the page's "Slider: 55" label followed); on the stepper (interval 5): 0 → 5.
- AXScrollToVisible on an offscreen entry scrolled it into the window.
- `observe` saw AXFocusedUIElementChanged on the focused field, AXValueChanged / AXTitleChanged after edits and slider
  steps (also on the label bound to the slider), AXSelectedTextChanged after selection changes.

## iOS (VoiceOver, Voice Control, XCUITest)

`IosAccessibility` per window, created in `IosSkiaWindowHost.Attach`. The Metal view (`SkiaMetalUIView`) is not an
element; its `accessibilityElements` are the top-level items (one `IosAccessibilityElement` per node, kept by id), then
the native views placed over the scene (web views). Lists, grids, dialogs, tab bars, radio groups, menus, toolbars and
labeled groups are `IosAccessibilityContainer`s holding their items (`SkiaAccessibility.Nest`):
`accessibilityContainerType` list, landmark or semantic group (VoiceOver says "list start" / "list end" and the
containers rotor moves between them), `accessibilityViewIsModal` for dialogs. A container that also acts or reads
(a tappable card) is its own first element inside. The text input responder (`SkiaKeyInputView`) is untouched.

| Node | UIAccessibility |
|---|---|
| Traits | Button (buttons, menu items, toggles, radio buttons, tabs; plus Selected when checked / selected), Link, Image, Header, Adjustable (sliders, steppers), UpdatesFrequently (progress), StaticText (text), NotEnabled, Selected. Check boxes and switches add iOS 17's ToggleButton trait (XCUITest sees a Switch, value "0"/"1"). Text fields borrow a UITextField's traits (UIKit's text entry trait isn't public; a never-shown UITextField gives it, also for secure fields), so VoiceOver says "text field" and XCUITest sees a TextField; while the scene edits the field, UIKit's private "is editing" trait (1 << 21, as WebKit and Flutter set it) is added, which is what tells VoiceOver and XCUITest the field has keyboard focus. |
| Text | Label, Hint, Value (field text, bullets for passwords; "1"/"0" for toggles; a slider's, stepper's or progress bar's own text), AutomationId → accessibilityIdentifier. |
| Frame | Computed when asked (`UIAccessibility.ConvertFrameToScreenCoordinates` of the scene rect plus the safe-area inset). |
| Actions | `accessibilityActivate` (double tap), `accessibilityIncrement` / `Decrement` (swipe up/down on an adjustable), `accessibilityScroll` (three-finger swipes: a page of the scroll view around the item, then a PageScrolled "Page 2 of 5" announcement), `accessibilityPerformEscape` (two-finger scrub: Escape to the scene, which closes dialogs, menus and popups), `accessibilityScrollToVisible` (+ the container's `accessibilityScrollToVisibleWithChild:`; UIKit's informal selectors, which XCUITest and Voice Control use before acting on an element out of view, as Flutter's embedding answers them). |
| Focus | When VoiceOver lands on an item: an offscreen item is scrolled in (and LayoutChanged posted with it), and a focusable control other than a text field takes the scene's keyboard focus (hardware keys then act on it), unless a field is being edited (its keyboard stays). |
| Notifications | ScreenChanged when a dialog or modal page opens or closes (with the focused field or the first item), LayoutChanged with the field when keyboard focus moves to a text field, LayoutChanged when the structure changes. |

Announcements already used MAUI's iOS `SemanticScreenReader` (UIAccessibility's Announcement).

### Verified (2026-12-07, a dedicated iPhone 18 Pro simulator, iOS 27.2)

`tests/skia-ios-uitests` is an XCUITest bundle (made with xcodegen; it drives the installed gallery,
`org.shiny.skia.sample`, through `XCUIApplication(bundleIdentifier:)`, so every query goes through the accessibility
tree):

```bash
dotnet build samples/SampleSkia/SampleSkia -f net11.0-ios -r iossimulator-arm64
xcrun simctl install <udid> samples/SampleSkia/SampleSkia/bin/Debug/net11.0-ios/iossimulator-arm64/SampleSkia.app
cd tests/skia-ios-uitests && xcodegen generate
xcodebuild test -project SkiaA11y.xcodeproj -scheme A11yUITests -destination "id=<udid>" -derivedDataPath dd
```

All 7 pass:

| Test | What it shows |
|---|---|
| `testReadsLabelsAndRoles` | `staticTexts["a11y-price"].label` is the Description ("4 dollars 99 per month"), `buttons["a11y-close"]` is "Close", `images["a11y-bot"]` has its alt text, the LabeledBy entry is labeled "Email address", hidden and excluded views are absent, frames are real sizes. |
| `testTapsButtonFoundByLabel` | `buttons["Toggle heading"].tap()` runs the button (the heading becomes static text). |
| `testTogglesSwitch` | `switches["a11y-wifi"]` (scrolled in by XCUITest's scroll-to-visible) goes "0" → "1". |
| `testTypesIntoEntry` | `textFields["a11y-name"].tap()` then `typeText("Jane Doe")`: the field's value reads "Jane Doe". |
| `testOffscreenButtonScrollsIntoViewAndActs` | An offscreen button is in the tree; tapping it scrolls it in and acts ("Hidden button" appears). |
| `testRadioSelectionMovesWithTap` | Radio buttons report Selected; tapping "Option B" moves it. |
| `testTypesIntoMultilineEditor` | `typeText` into the Editor. |

The XCUITest tree of the Accessibility page (excerpt):

```
Button, {{44.0, 640.0}, {314.0, 39.0}}, label: 'Toggle heading'
Button, {{44.0, 937.0}, {44.0, 36.0}}, identifier: 'a11y-close', label: 'Close'
StaticText, {{104.0, 945.5}, {70.0, 19.0}}, identifier: 'a11y-price', label: '4 dollars 99 per month'
Image, {{190.0, 933.0}, {44.0, 44.0}}, identifier: 'a11y-swatch', label: 'Sea green'
Switch, {{250.0, 939.0}, {52.0, 32.0}}, identifier: 'a11y-wifi', label: 'Wi-Fi', value: 0
TextField, {{44.0, 1069.0}, {314.0, 36.0}}, identifier: 'a11y-name', label: 'Full name'
Button, {{4.0, 66.0}, {48.0, 48.0}}, label: 'Menu'
```

Not verifiable headless: VoiceOver's own gestures (increment on a slider, three-finger scroll, escape). XCUITest can't
send increment to a custom adjustable element (sliders show as "Other" with a value; borrowing UISlider's traits
didn't change that), so the slider and stepper actions were verified on macOS, where both bridges share the core path.

## Web

- Slider and stepper (`spinbutton`) elements carry `aria-valuenow/min/max` (percent of the range) beside
  `aria-valuetext`; arrow keys on them step the control (`onSemanticAction(id, 'increment' | 'decrement')`).
- Focus sync: when a screen reader moves DOM focus onto an actionable element, the scene's keyboard focus follows
  (`onSemanticAction(id, 'focus')`), so keys (a slider's arrows) reach the drawn control.
- `menubar` / `menuitem` elements for the drawn menu bar (titles; selected while open) and for the entries of every
  drawn menu; `aria-haspopup="menu"` on items with a context menu.
- Nested (2026-12-22, `SkiaAccessibility.Nest`): a list (`listbox` when it selects) holds its `listitem` / `option`
  elements with `aria-posinset` / `aria-setsize` counted over the whole items source; dialogs carry `aria-modal`;
  tablist, radiogroup, toolbar and menu hold their items; landmark groups become navigation / main / search / banner /
  complementary / contentinfo / region; `aria-expanded` and `aria-busy`. Each element is placed inside its parent's box.
  Checked in headless Chromium on the conformance page (the Inbox list, "1 of 200", activating an item selects the row).
- Not yet exercised with a screen reader (NVDA, VoiceOver for the web).

## What's left

- **Hierarchy on Apple**: done (2026-12-22, see above); not yet walked with axtool / VoiceOver. Grids report rows and
  columns but not AXCell / table semantics.
- **Virtualized lists**: CollectionView only realizes nearby items, so offscreen reading stops where realization stops;
  VoiceOver reaching the last realized item should scroll the list to realize more (three-finger scroll works).
- **Text on iOS**: no `UITextInput` on the element, so VoiceOver's rotor can't move the caret by character/word inside
  a drawn field; editing works through the keyboard. The Mac bridge has the full text attribute set.
- **Rotor and custom actions**: headings work through traits; links, form controls and custom actions
  (`UIAccessibilityCustomAction` / AXCustomActions for swipe items and context menus) aren't added.
- **Views with only a tap gesture** (layouts with a TapGestureRecognizer, e.g. the gallery's side menu rows) read as
  their text, not as buttons, and have no press action; the core could give them a Button role when a tap recognizer
  is attached.
- **Live regions** other than `SemanticScreenReader.Announce`, `accessibilityLanguage`, large content viewer, Switch
  Control navigation order beyond reading order, and Smart Invert / reduce motion hints.
- Notification pacing is a 150 ms debounce after frames; long animations post at most a few times a second.

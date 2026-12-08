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

## macOS (VoiceOver)

`MacAccessibility` per window, created in `MacSkiaWindowHost.Attach`. The Metal view stays an ignored container, so
the items appear directly in the window (no "interact with group" step): its `accessibilityChildren` are one
`MacAccessibilityElement` per node (kept by id, so VoiceOver's place survives updates), followed by the native views
placed over the canvas (web views). `accessibilityHitTest:` returns the topmost on-screen item (or a native view over
the canvas); `accessibilityFocusedUIElement` the item holding the scene's keyboard focus.

| Node | NSAccessibility |
|---|---|
| Role | Button → AXButton; TextField → AXTextField, or AXTextArea for an Editor, AXSecureTextField subrole for passwords; CheckBox → AXCheckBox; Switch → AXCheckBox / AXSwitch; RadioButton → AXRadioButton; Tab → AXRadioButton / AXTabButton; Slider → AXSlider; Stepper → AXIncrementor; ProgressBar → AXProgressIndicator; Image → AXImage; Header → AXHeading (value = level); Link → AXLink; List → AXList; Group → AXGroup; MenuBar / MenuItem → AXMenuBar / AXMenuItem; text → AXStaticText (the text is its value). |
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
element; its `accessibilityElements` are one `IosAccessibilityElement` per node (kept by id), then the native views
placed over the scene (web views). The text input responder (`SkiaKeyInputView`) is untouched.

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
dotnet build samples/SampleSkia/SampleSkia.iOS -r iossimulator-arm64
xcrun simctl install <udid> samples/SampleSkia/SampleSkia.iOS/bin/Debug/net11.0-ios/iossimulator-arm64/SampleSkia.iOS.app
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
- Built, not yet exercised in a browser with a screen reader in this pass.

## What's left

- **Hierarchy on Apple**: both Apple bridges expose a flat list (with offscreen items). Groups (a described Border,
  `ParentId`) could become AXGroup / accessibility containers with children, and lists could report
  `UIAccessibilityContainerType.list` / AXList with rows; the core already gives `ParentId`.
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

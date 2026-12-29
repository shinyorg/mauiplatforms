# Plan: accessibility on the Impeller backend, at the Skia backend's level

Status: **done for the core and every host**: macOS, iOS, Android and web (2026-12-10, branch `impeller-a11y`), Linux
and Windows (2026-12-29, branch `impeller-win-linux`); see "Progress" at the end.

The reference is the Skia backend: [../../skia/accessibility.md](../../skia/accessibility.md) (core, bridges, testing
hooks), [../../skia/accessibility-plan.md](../../skia/accessibility-plan.md) ("Progress" lists what its phases 0 and 1
delivered) and [../../skia/accessibility-android.md](../../skia/accessibility-android.md). Everything those documents
say about the Skia core and bridges applies to Impeller with `Skia` read as `Impeller` (`SKIA_A11Y_DUMP` is
`IMPELLER_A11Y_DUMP`, `SkiaSemanticProperties` is `ImpellerSemanticProperties`, and so on), because of what the audit
below found.

## 1. Audit

Method: every `.cs` and `.js` file of `src/Platform.Maui.Impeller{,.MacOS,.iOS,.Android,.Web,.Apple}` and of the
Impeller Shiny Controls integrations was compared with its Skia counterpart after renaming `Skia` to `Impeller`, and
each difference that touched semantics, focus, keyboard, announcements or `AutomationId` was read. The rendering
differences (SkiaSharp types against `Render*` / `ImpellerCanvas`) were ignored.

### 1.1 Core

| File | Against Skia |
|---|---|
| `ImpellerAccessibility.cs` (node model, `Collect`, `Perform`, `DumpTree`, roles from views, merging, labels) | Identical (only the log prefix differs). |
| `ImpellerSemanticTree.cs` (normalized dump, `IMPELLER_A11Y_DUMP`) | Identical. |
| `ImpellerSemanticsMonitor.cs` (change records, `Requested`, `ChildrenOf`, `HitTest`) | Identical. |
| `ImpellerSemanticProperties.cs` (role, live region, landmark, expanded, required, error, tab order) | Identical. |
| `ImpellerSemanticActions.cs`, `ImpellerTextNavigation.cs` | Identical. |
| `ImpellerAccessibilitySettings.cs` (text scale, bold, contrast, reduce motion/transparency, `ImpellerTicker`) | Identical. |
| `ImpellerRoot` keyboard (Tab order, roving, Escape, modal trap, focus restore), `ImpellerView` focus ring | No semantic difference. |
| `ImpellerTheme` high-contrast themes (wider ring, opaque scrim) | Same tokens. Skia's `SkiaControlStyle` (per-platform CheckBox / Switch look, with high-contrast variants) has no Impeller port yet; that is a look difference, not a semantic one (see 3). |

### 1.2 Controls

Every control registered by `ConfigureImpellerBackend` (the same list as the Skia backend's) was checked: role, name,
value, states, actions, keyboard and focus ring.

| Control (handler / drawn view) | Role | Name / value / states / actions | Keyboard, focus ring | Against Skia |
|---|---|---|---|---|
| Label | Text (Header with `SemanticProperties.HeadingLevel`) | Text or Description; `IImpellerSemanticText` lines, words, ranges | not focusable | same |
| Button, ImageButton | Button | Text / Description / Hint, disabled; Activate | Enter/Space, own ring (corner radius) | same |
| Entry, Editor, SearchBar (`ImpellerTextBoxView`) | TextField (multiline, password, read-only) | value (none for passwords), placeholder, selection; SetText, SetSelection | caret, ring in the frame | same |
| CheckBox, Switch | CheckBox, Switch | checked; Activate | Space, ring around the box / track | same semantics; the ring follows each backend's own drawn geometry (Impeller's fixed 18 px box and 52x32 track, Skia's `SkiaControlStyle` sizes) |
| RadioButton | RadioButton | checked, position in its group (`CollectionItem`) | one Tab stop per group, arrows rove | same |
| Slider, Stepper | Slider, Stepper | range and value; Increment, Decrement, SetValue | arrows | same |
| ProgressBar, ActivityIndicator | ProgressBar | range / busy ("In progress") | not focusable | same |
| Picker, DatePicker, TimePicker | ComboBox | Title as name, selected text as value, Expanded; popup list / day grid with positions | Enter/Space opens, arrows in the popup | same |
| Image | Image (decorative when unnamed) | Description | | same |
| CollectionView, CarouselView, ListView | List / Grid with counts from the items source | items merged as ListItem / Cell with positions and selection; ScrollToIndex | one Tab stop, arrows/Home/End rove, Enter selects | same |
| SwipeView, ContextFlyout | | swipe items and menu entries as custom actions, ShowMenu | | same |
| RefreshView, ScrollView | | Scroll capability, page scrolling | | same |
| TabbedPage / Shell tab bar | TabList landmark with Tab items | selected | arrows | same |
| NavigationPage bar | Toolbar with Header title and Button items (Expanded on the flyout button) | | | same |
| Shell / FlyoutPage flyout | navigation List of ListItems; flyout blocks what's below | selected | Escape closes | same |
| MenuBar, menus | MenuBar / Menu with MenuItems | expanded | arrows, Escape | same |
| Calendar (date popup) | Grid of day Cells, previous/next month buttons | | arrows | same |
| Tap-gesture views | Button (tap only) or Group with Activate | merged texts as the name | Enter/Space, standard ring | same |
| Dialogs (alerts, action sheets, prompts) | Dialog / Alert, modal | | Tab trapped, Escape cancels, focus restored | same |
| Border, Frame, ContentView, layouts, shapes, BoxView, GraphicsView, IndicatorView | structural / Description when set | | | same (IndicatorView has no role on either backend) |
| WebView, HybridWebView | `UnsupportedViewHandler` today | | | Skia exposes the native web view placed over the canvas (`accessibilityChildren` after the drawn nodes, AX hit test into it). Being added to Impeller in another branch: that work should keep the native view in the host bridges' children and hit test, as the Skia hosts do (the hooks are already there in `MacImpellerWindowHost`, `IosImpellerWindowHost`). |

### 1.3 Host bridges

| Host | Bridge | Against Skia |
|---|---|---|
| macOS | `MacAccessibility.cs` (NSAccessibility elements per node, text ranges, AX actions), `MacAccessibilitySettings.cs`, hooks in `MacImpellerWindowHost` | Identical. |
| iOS | `IosAccessibility.cs` (UIAccessibility elements, custom actions, scroll, announcements), `IosAccessibilitySettings.cs`, hooks in `IosImpellerWindowHost` | Identical. |
| Android | `AndroidAccessibility.cs` (`AccessibilityNodeProvider` for TalkBack), `AndroidAccessibilitySettings.cs`, hooks in `AndroidImpellerWindowHost` | Identical. |
| Web | `WebSemantics.cs` (the DOM mirror `#maui-impeller-semantics`, ARIA, live region), the semantics part of `maui-impeller-web.js`, `OnSemanticActivate` / `OnSemanticAction` in `WebImpellerApplication` | Identical (the JS differs only in Skia's iframes for WebView, not part of accessibility). `?maui-impeller-start-page=conformance` is read. |

### 1.4 Gaps found

The control semantics and the bridges were ported with the backend and have stayed in step, so the gaps were all in
the harness around them:

| # | Gap | Skia has |
|---|---|---|
| G1 | No tests at all for the Impeller core: the golden tree, monitor records, keyboard, text navigation and preferences were never checked on Impeller, so a later divergence would go unnoticed. | `tests/Platform.Maui.Skia.Tests/Accessibility` (golden, monitor, keyboard, settings, text navigation, damage). |
| G2 | No check that focus rings and the high-contrast switch repaint correctly with dirty-region rendering. Skia's `DamageTests` compares a retained frame with a whole one pixel for pixel, which needs a GPU on Impeller; `ImpellerRenderDebug.VerifyDamage` (`IMPELLER_DEBUG_DAMAGE=verify`) is declared but no verifier was ported. | `DamageTests`, `SkiaDamageVerifier`. |
| G3 | The Android gallery head ignored `IMPELLER_START_PAGE` and `IMPELLER_A11Y_DUMP` intent extras (an intent extra can't set an environment variable), so the conformance page and the dump couldn't be reached on Android. | `SampleSkia.Android` copies `SKIA_START_PAGE` / `SKIA_A11Y_DUMP` extras into the environment. |
| G4 | No XCUITest bundle for the Impeller iOS head. | `tests/skia-ios-uitests` (bridge, controls and conformance tests against `org.shiny.skia.sample`). |
| G5 | The Impeller docs didn't describe accessibility or its testing hooks. | `docs/skia/accessibility.md`. |

## 2. Work

| # | Change |
|---|---|
| G1 | `tests/Platform.Maui.Impeller.Tests`: MAUI hosted headless on `ImpellerMauiApplication` with a surface-less window host, a pumped dispatcher and a test ticker; nothing is drawn, so Impeller's native library is never loaded (GPU-free). The core has no system fonts without a host, so the tests register Open Sans as an app font and the fallback. The conformance page is compiled in from `SampleImpeller.Shared` and compared with the shared golden `tests/a11y/conformance.expected.json` (`UPDATE_A11Y_GOLDEN=1` rewrites it). Ported: `ConformanceTreeTests`, `MonitorTests`, `KeyboardTests`, `SettingsTests`, `TextNavigationTests`. Zero reflection (imports `NoReflection.props`). In `impeller.slnf` and the solution. |
| G2 | `ImpellerRoot.CollectDamage` splits the paint pass (what the next frame repaints) out of `Paint`, which now calls it, so damage can be read without a canvas. `DamageTests` Tabs through the conformance page to the tap card and into the list, arrows down, switches high contrast on and off and clicks the rings away, and checks after each step that the view that lost the ring and the view that gained it are inside the damage (and that the check saw partial frames, so it proves something). A pixel comparison like Skia's still needs a GPU: see 3. |
| G3 | `SampleImpeller.Android/MainActivity` copies the `IMPELLER_START_PAGE` and `IMPELLER_A11Y_DUMP` extras into the environment before MAUI starts; a relative dump path goes in the app's files folder. |
| G4 | `tests/impeller-ios-uitests`: the Skia XCUITest bundle pointed at `org.shiny.impeller.sample` with `IMPELLER_*` hooks (xcodegen; `.xcodeproj` not committed). |
| G5 | An accessibility section in [../readme.md](../readme.md) pointing here and listing the hooks. |

## 3. Not done

- **Pixel-exact damage check (GPU).** A port of `SkiaDamageVerifier` (`IMPELLER_DEBUG_DAMAGE=verify`: render the
  window whole offscreen after each retained frame and compare) needs Impeller's offscreen render and readback
  (`ImpellerRoot.Snapshot`), on a host with a GPU. Worth doing with the macOS head.
- **`SkiaControlStyle` port** (the iOS round check box and UISwitch look, Android placement, their high-contrast
  colors). A look difference; the semantics and the focus ring are unaffected.
- **Beyond Skia's level** (both backends): Label span links (`FormattedText` spans with taps as Link parts), text
  attributes for UIA / AT-SPI, IndicatorView semantics, and the open Skia waves 2.x (nested web mirror, Android
  collection info, macOS / iOS hierarchy instead of a flat list). Doing them in the shared core shape keeps the two
  backends in step; the golden is shared, so a change to it updates both.
- **Nesting on the macOS, iOS, Android and web bridges.** Skia's "nesting and lists on every bridge" wave (lists,
  grids, tab bars, dialogs as containers of their items) is in the Impeller core (`ImpellerAccessibility.Nest`) and the
  Linux and Windows bridges; the other four Impeller bridges still expose the flat list they had.

## Progress

See the commit history of `impeller-a11y` and the "Verified" list below.

### Verified (2026-12-10)

- **Core:** the 38 tests in `tests/Platform.Maui.Impeller.Tests` pass (`dotnet test`, no GPU). The golden tree passed
  as soon as the test ran: the Impeller core reads the conformance page exactly as Skia's does.
- **macOS:** `SampleImpeller.MacOS` built and ran with `IMPELLER_START_PAGE=conformance IMPELLER_A11Y_DUMP=...`. Its dump
  is byte-identical to the golden. `axtool` (tests/skia-macos-ax) walked the AX tree: headings with levels, buttons
  with help, the switch as AXSwitch, radio values, slider / incrementor values, pop-up buttons with values, the
  secure text field, the list and grid with their items, and the window's own controls. Actions worked through AX:
  AXPress on the tap card changed the live status to "Card tapped 1", AXIncrement moved the slider from 50 to 55,
  AXPress toggled the check box, focusing and setting the value of the Greeting entry worked, and AXExpanded read
  0 on the picker and the expander.
- **iOS** (iPhone 18 Pro simulator, iOS 27.2, driven by `xcrun simctl` and `xcodebuild` only): the dump with
  `SIMCTL_CHILD_IMPELLER_A11Y_DUMP` is byte-identical to the golden. All 11 XCUITests in `tests/impeller-ios-uitests`
  pass (labels and roles, tapping by label, switch, typing into an entry and the multiline editor, an offscreen button
  scrolled into view, radio selection, the conformance page's roles and states, the tap card as one button, merged
  list items that select, the alert as its own screen).
- **Android** (emulator with `-no-window`, API 37 arm64): with the new intent extras the head's dump is byte-identical
  to the golden. `uiautomator dump` shows the classes and resource ids TalkBack gets (TextView headings, Button,
  CheckBox, Switch, RadioButton, SeekBar, NumberPicker for the stepper, ProgressBar, Spinner "Pro" for the picker,
  ScrollView).
- **Web** (published AOT Release build, headless Chromium with WebGL2 via Playwright, `?maui-impeller-start-page=conformance`):
  the ARIA snapshot of `#maui-impeller-semantics` lists the page's headings with levels, buttons (the disabled one
  disabled), the checked check box, the switch, radios with the checked one, slider, spinbutton, progress bars,
  pickers as "Plan: Pro" etc. and the text boxes. 28 on-screen elements carry `data-automation-id`, as on Skia.
  Clicking the tap card's mirror element (after scrolling it into view) set the live status to "Card tapped 1".
- **Builds:** the macOS, iOS (simulator), Android and web heads of `impeller.slnf` build.

### Linux and Windows (2026-12-29)

- **Linux:** the AT-SPI bridge is the Skia one again (it had fallen behind Skia's nesting wave): lists, grids, tab
  lists, toolbars, radio groups, dialogs, combo boxes, menus and landmarks with their roles; positions in set, row and
  column counts, expanded / busy / required / modal. The core gained `ImpellerAccessibility.Nest` (with Skia's
  nesting test). Checked in `tests/impeller-linux-input` on X11 and headless Wayland: the tree read through pyatspi
  (the Inbox list holds its list items), Toggle heading changes the heading's role, `scroll-into-view` and the text
  interfaces work.
- **Windows:** the UI Automation bridge, ported from Skia (`Accessibility/Uia*.cs`, source-generated COM, made on the
  first WM_GETOBJECT), with the mapping unit-tested in `tests/Platform.Maui.Impeller.Windows.Tests` (148 tests, CI's
  `skia-windows` job). Announcements become UIA notification events.
- **Settings on both:** reduce motion, contrast, transparency (Windows), text size and a running screen reader, read at
  start and when the desktop changes them (WM_SETTINGCHANGE; GtkSettings notify and GNOME GSettings). On Linux the
  text-size, animation and high-contrast changes were checked live through GSettings (the label grows 20 to 30 px at
  1.5).

### Left to verify

- With a person at the device: VoiceOver on macOS and iOS, TalkBack on Android and NVDA / VoiceOver in a browser by ear (rotor, gestures,
  announcements, live region), Voice Control, Full Keyboard Access, and the focus ring drawn on screen during Tab.
- Pixel-exact focus-ring damage on a GPU (see 3).
- On Windows: Narrator, NVDA, Inspect and FlaUI against the UIA bridge (built and unit-tested, not yet run on Windows).
- On Linux: Orca by ear on GNOME (Wayland and X11).

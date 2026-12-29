# Accessibility plan: complete support on all six hosts

Status: **phases 0 and 1 done** (2026-12-07, see "Progress" below); the Linux bridge, the Windows UI Automation bridge
(built and unit tested, not yet run on Windows) and nesting/lists on every bridge done (2026-12-22); the rest of phases
2 to 5 (custom actions, text on labels, patches on the web, CI) is open. Written 2026-12-07 against `skia-backend` at `2203957`. It builds on
[accessibility.md](accessibility.md) (core, macOS, iOS, web, and the **core contract** the bridge waves build on) and
[accessibility-android.md](accessibility-android.md), and on the code they describe. The gap audit below (sections 1
and 2) describes the code *before* phases 0 and 1; file:line references are to `2203957`. Anything not checked in code
or on a device is marked **(assumption)**.

## Progress

### Phase 0 (harness and quick fixes): done

| Item | State |
|---|---|
| 0.1 Conformance page, golden, dump, core snapshot test | Done. `AccessibilityConformancePage` (`conf-*` ids; `SKIA_START_PAGE=conformance`, Android intent extra, web `?maui-skia-start-page=conformance`, and in the gallery). `SkiaAccessibility.DumpTree` / `SKIA_A11Y_DUMP`. `tests/a11y/conformance.expected.json`, compared by `tests/Platform.Maui.Skia.Tests` (MAUI hosted headless, `UPDATE_A11Y_GOLDEN=1`). The macOS and Android heads' `SKIA_A11Y_DUMP` of the page is byte-identical to the golden. |
| 0.2 / 0.3 GTK and UIA spikes | Not part of this wave (Linux / Windows waves). |
| 0.4 `SetSemanticFocus` per TFM | Checked in MAUI 11.0.10: `Microsoft.Maui.SemanticExtensions.SetSemanticFocus` casts the handler's `PlatformView` to `UIView` on iOS (throws `NullReferenceException` for a drawn view), and does nothing on `net11.0` (web, Linux, Windows, and macOS, which uses the `net11.0` Core). Backend API: `view.SetSkiaSemanticFocus()`, plus a `SetSemanticFocus` handler command for an upstream handler path. GTK minimum 4.14 was settled in linux.md before this wave. |
| 0.5 Quick fixes | Android: steppers get adjust actions, menu items (and anything with Activate) are clickable. Web: `data-automation-id`. ImageButton without a name: logged under `SKIA_A11Y_DEBUG=1`, never guessed. Calendar: a Grid of day cells. Web `canvas role="application"` **left for the web wave**: removing it puts NVDA/JAWS in browse mode while the canvas has focus, so typed keys stop reaching the app; the fix needs the mirror to take keyboard focus (2.W). |

### Phase 1 (the shared core): done

| Item | State |
|---|---|
| 1.1 Monitor contract | Done as in 4.1: `SkiaSemanticsOptions`, per-node `SkiaSemanticNodeChange` kinds, `SkiaTextChange`, `Added`/`Removed`/`ChildrenChanged`, `SkiaScreenChange` with title, `Requested` (announce, move AT focus), `ChildrenOf`, `HitTest`, `Flush`. Android's signature diff and the web's JSON comparison are gone: both read the monitor (web: one per window). macOS and iOS use per-kind notifications. Unit tests: `MonitorTests`. |
| 1.2 Node model | Done: roles Dialog, Alert, ListItem, Grid, Cell, ComboBox, Menu, TabList, Toolbar, RadioGroup; Collection, CollectionItem, Expanded, IsBusy, IsRequired, ErrorText, IsModal, LiveSetting, CustomActions, Landmark, Language, IsRightToLeft, LabeledById. MAUI has no API for live regions, landmarks, roles, expanded, required, errors or (in MAUI 11) tab order: `SkiaSemanticProperties` attached properties. |
| 1.3 Text granularity | Done: `ISkiaSemanticText.GetBoundary` (grapheme, word, sentence, line from the layout, paragraph, document), `GetRangeRects`, `GetOffsetAtPoint`, `VisibleRange`, on fields and labels; `SkiaTextNavigation.Next/Previous`. Not done: `GetAttributes` (font runs) for UIA/AT-SPI text attributes. |
| 1.4 Control semantics | Done: CollectionView/CarouselView as List/Grid with counts from the items source and `ScrollToIndex`, items merged as ListItem/Cell with positions and selection; SwipeView items and ContextFlyout entries as custom actions; pickers as ComboBox with Expanded and their popup lists as lists; the date popup and `SkiaCalendarView` as day grids; tap-only views as buttons (4.2); dialogs; tab bar as a TabList landmark; Shell flyout items (they had no semantics at all) as a navigation list; navigation bar as a Toolbar; menu bar titles expanded; busy activity indicator. Not done: Label span links (`FormattedText` spans with taps as Link parts). |
| 1.5 Keyboard | Done: TabIndex/IsTabStop order, one Tab stop per radio group or list with arrow/Home/End roving, Enter/Space on tap views and list items, Escape closes the top overlay or modal page, focus restored on dismissal, Tab trapped in modals, the standard focus ring on every focusable drawn view (pickers, calendar, tap views, list items included), `SetSemanticFocus` and `Announce` through the monitor. Unit tests: `KeyboardTests`; damage: `DamageTests` (retained frames equal whole frames through focus rings and high contrast). |
| 4 (pulled forward) Preferences | Core and four hosts done: `SkiaAccessibilitySettings`, `SkiaTicker`, high-contrast theme tokens, opaque scrim, text scale and bold text on `AutoScale` text, transitions that jump; readers on macOS, iOS, Android, the web, Linux (GtkSettings, GNOME GSettings) and Windows (system parameters, registry). |

### Verified (2026-12-07)

- Core: 61 tests in `tests/Platform.Maui.Skia.Tests` pass (golden tree, monitor records, Tab order, roving, Escape and
  focus restore, list positions, text boundaries, preferences, retained-frame damage).
- iOS (iPhone 18 Pro simulator, iOS 27.2): the 7 existing XCUITests still pass, plus 4 conformance tests (roles,
  names and states; the tap-only card as one button that taps; merged list items that select; the alert as its own
  screen).
- Android (emulator): `uiautomator dump` of the conformance page shows the expected classes, names, resource ids
  (Spinner "Pro" / "Plan, Pro" for the picker, NumberPicker for the stepper, clickable buttons and toggles), and the
  head's `SKIA_A11Y_DUMP` equals the golden.
- Web (headed Chrome for Testing, WebGPU): Playwright's ARIA snapshot of `#maui-skia-semantics` lists the page's
  headings, controls and states; 28 elements carry `data-automation-id`; clicking the tap card's mirror element taps
  it; Announce reaches the polite live region; SetSemanticFocus moves DOM focus to the target; `prefers-contrast:
  more` and `prefers-reduced-motion` reach the app.
- macOS: the head builds and runs the page; its `SKIA_A11Y_DUMP` equals the golden and a session with
  `SKIA_DEBUG_DAMAGE=verify` reported nothing. The AX tree couldn't be walked in this pass: the screen was locked, and
  AppKit then answers AXWindows with the application element (axtool sees no window). Re-run axtool on an unlocked
  session.
- All six heads build (Windows with `-p:EnableWindowsTargeting=true`).

### Windows UI Automation (3.W) and nesting/lists (2.x): done (2026-12-22), Windows not yet run

| Item | State |
|---|---|
| 3.W UIA bridge | Done as designed in 3.2, option 1 (source-generated COM: `[GeneratedComInterface]` / `[GeneratedComClass]` and a `StrategyBasedComWrappers`; no runtime `[ComImport]`, no reflection, AOT clean). `src/Platform.Maui.Skia.Windows/Accessibility`: `WM_GETOBJECT` (UiaRootObjectId) → `UiaRoot` (fragment root over the HWND's host provider) and one `UiaElement` per node (kept by id): Name, ControlType (and localized type for switch, toggle button, heading, radio group, dialog, alert, grid), AutomationId, HelpText, FullDescription (error text), HeadingLevel, LandmarkType, PositionInSet/SizeOfSet, IsDialog, LiveSetting, IsRequiredForForm, IsPassword, IsOffscreen, IsContent/ControlElement, LabeledBy, Culture, bounds, runtime ids. Patterns: Invoke, Toggle, Value, RangeValue, Selection / SelectionItem, ExpandCollapse, Scroll / ScrollItem, Text (+ TextRange over `ISkiaSemanticText`: character/format/word/line/paragraph/page/document units, bounding rectangles, selection, FindText). Events: focus, property changes per change kind, StructureChanged (ChildrenInvalidated), TextChanged, TextSelectionChanged, LiveRegionChanged, WindowOpened for dialogs; `Announce` → `UiaRaiseNotificationEvent`; providers disconnected when their node goes. Calls from other threads are marshalled to the UI thread. The mapping (`Accessibility/Portable`) is platform-neutral and unit-tested in `tests/Platform.Maui.Skia.Windows.Tests` (`UiaMappingTests`). `MAUI_SKIA_A11Y=0` turns it off. **Not yet run on Windows** (Inspect, Accessibility Insights, Narrator, FlaUI). |
| Nesting (core) | `SkiaAccessibility.Nest(nodes)`: each node with the parent it nests under. Lists, grids, tab lists, radio groups, menus, toolbars and dialogs are kept even unlabeled (their items need them); containers that only structure the tree (unlabeled Group / ScrollView) drop out and their items move up. Test: `ConformanceTreeTests.NestingKeepsListsAndTheirItems`. |
| 2.W Web | Mirror nested: list (listbox when the list selects) with listitem / option children carrying `aria-posinset` / `aria-setsize` (of the whole items source), dialog / alertdialog with `aria-modal`, tablist, radiogroup, toolbar, menu, landmarks (navigation, main, search, banner, complementary, contentinfo, region), `aria-expanded`, `aria-busy`. Children are placed inside their parent's box; elements are kept by id and move when their parent changes. Still open from 2.W: patches instead of the whole list, offscreen items, the canvas role, IME textarea, custom actions. |
| 2.M macOS | Hierarchy from `Nest`: `accessibilityParent` / `accessibilityChildren` per element; AXList rows, AXTabGroup, AXRadioGroup, AXToolbar, AXMenu; AXRowCount / AXColumnCount (items source counts), AXIndex, AXExpanded, AXModal. |
| 2.I iOS | `IosAccessibilityContainer` per kept container: `accessibilityContainerType` list (lists and grids), landmark, or semantic group; `accessibilityViewIsModal` for dialogs; a container that also acts (a tappable card) is its own first element. VoiceOver gets "list start/end" and the containers rotor. |
| 2.A Android | `CollectionInfo` (list: items × 1, grid: rows × columns, hierarchical, selection mode) and `CollectionItemInfo` (row/column, spans, selected): TalkBack's "in list, 200 items" and "item 3 of 200". |
| Linux | Roles list item, grid / grid cell, dialog / alert dialog, combo box, menu, tab list, toolbar, radio group, landmarks; relations PosInSet / SetSize, RowCount / ColCount, RowIndex / ColIndex; Expanded, Busy, Required, Modal. GTK 4.14 (the container's) doesn't export the position relations over AT-SPI (Orca counts siblings instead); newer GTKs do. |

Verified (2026-12-22): `tests/Platform.Maui.Skia.Tests` 237 pass; `tests/Platform.Maui.Skia.Windows.Tests` 148 pass;
the Windows library and SampleSkia.Windows (Release) cross-build with no warnings; the Linux AT-SPI tree of the
conformance page in the Docker harness (`[list] 'Inbox'` holding `[list item]` rows, radio buttons, no GTK criticals);
the web mirror in headless Chromium (`listbox 'Inbox'` > `option` "1 of 200", items inside the list's box, clicking the
mirror's item 2 selects the drawn row); macOS, iOS and Android build. Not run this time: the macOS AX harness (it needs
the app's window in front), VoiceOver on iOS, TalkBack.

### What the next waves start from

- **Web (2.W)**: nest the mirror from `ParentId` / `ChildrenOf` (list/listitem with `aria-setsize`/`posinset` from
  `CollectionItem`, grid/row/gridcell, dialog with `aria-modal`, landmarks), switch to `IncludeOffscreen` and
  `IncludeScrollContainers`, send patches from `Added`/`Removed`/`Nodes` instead of the whole list, map
  `Expanded`/`IsReadOnly`/`IsRequired`/`ErrorText`/`IsMultiline`, real range values, live regions from `LiveSetting`,
  custom actions (aria-haspopup menu of them), the editable field as the IME textarea, scene-to-DOM focus, and the
  canvas role.
- **Android (2.A)**: `CollectionInfo`/`CollectionItemInfo`, custom actions from `CustomActions`, `StateDescription`
  for expanded, pane titles from `Screen.Title`, text granularity actions from `ISkiaSemanticText`, offscreen items +
  `ACTION_SHOW_ON_SCREEN` and `ScrollToIndex`, announcements without the deprecated API.
- **macOS (2.M)** and **iOS (2.I)**: hierarchy from `ChildrenOf` (both still skip `IsStructural` containers),
  AXCustomActions / `UIAccessibilityCustomAction`, AXExpanded, container types and landmarks, text ranges on labels
  through `ISkiaSemanticText`, grapheme-aware ranges, AXTitleUIElement from `LabeledById`, iOS UITextInput.
- **Linux (3.L)** and **Windows (3.W)**: consume the same monitor (`SkiaSemanticsOptions()` defaults), handle
  `Requested` (Announce today falls back to GTK's announce / a debug stub), and fill `SkiaAccessibilitySettings` at the
  TODO hooks.

## The plan

Short version (as written before phases 0 and 1):

- The core semantics tree (`SkiaAccessibility`) is sound and already shared. Four bridges exist. **macOS is the most
  complete**, followed by iOS and Android. **The web mirror is the weakest**: it is flat, it never includes content
  scrolled out of view, and drawn text fields can't be read or edited with a screen reader's text commands.
  **Windows has no bridge at all; Linux has one since (GTK 4's accessibility through proxy widgets, see
  [accessibility-linux.md](accessibility-linux.md)).**
- Every host has the same gaps, and they all come from the core: no list/collection semantics, no custom actions
  (SwipeView), no live regions, no landmarks, no expanded/collapsed state, views that only have a tap gesture read as
  plain text, `TabIndex`/`IsTabStop`/`SetSemanticFocus` are ignored, and nothing reads the system's reduce motion,
  contrast or text size settings.
- Recommended order: a conformance page and tree snapshots first. Then the final core contract (one monitor and one
  change model for every bridge). Then two parallel tracks: finish the four existing bridges, and build Windows UIA
  and Linux AT-SPI (via GTK 4's `GtkAccessible`). Roughly 5 to 7 months for one person, or about 3 months with the
  host tracks run in parallel (section 6).

Path abbreviations used in the tables:

| Abbrev | File |
|---|---|
| `SA` | `src/Platform.Maui.Skia/Platform/SkiaAccessibility.cs` |
| `SSA` | `src/Platform.Maui.Skia/Platform/SkiaSemanticActions.cs` |
| `SV` | `src/Platform.Maui.Skia/Platform/SkiaView.cs` |
| `SR` | `src/Platform.Maui.Skia/Platform/SkiaRoot.cs` |
| `SVH` | `src/Platform.Maui.Skia/Handlers/SkiaViewHandler.cs` |
| `WS` | `src/Platform.Maui.Skia.Web/WebSemantics.cs` |
| `JS` | `src/Platform.Maui.Skia.Web/wwwroot/maui-skia-web.js` |
| `AA` | `src/Platform.Maui.Skia.Android/AndroidAccessibility.cs` |
| `MA` | `src/Platform.Maui.Skia.MacOS/MacAccessibility.cs` |
| `IA` | `src/Platform.Maui.Skia.iOS/IosAccessibility.cs` |
| `LA` | `src/Platform.Maui.Skia.Linux/Accessibility/LinuxAccessibility.cs` (added after this audit, see [accessibility-linux.md](accessibility-linux.md)) |

---

## 1. Gap audit

### 1.1 Capability matrix

"Core" is what `SkiaAccessibility` / `SkiaSemanticsMonitor` / the drawn controls provide. A host can't do better
than the core except by working around it. Linux and Windows have **no accessibility code** in
`src/Platform.Maui.Skia.Linux` or `src/Platform.Maui.Skia.Windows` (no `Accessib`/`Semantic` symbol in either), so
every cell in those columns is missing unless noted.

| Capability | Core | Web (ARIA) | Android | macOS | iOS | Linux | Windows |
|---|---|---|---|---|---|---|---|
| **Roles** | partial: 19 roles (`SV:667-693`). `List` and `Link` are never assigned by any control. No Dialog, ListItem, ComboBox, Menu, Grid/Cell, Toolbar. `SkiaCalendarView` has no role, so it is invisible (`SkiaCalendarView.cs:16-21`). Pickers read as Button (`SkiaPickers.cs:28`) | partial: `WS:89-109`. A textbox is a plain `div` with `role` (`JS:542-546`) | partial: class names `AA:362-377`. Stepper, MenuItem and MenuBar fall back to TextView | done for the core's roles (`MA:183-228`) | partial: traits `IA:177-190`. No container types | done for the core's roles: GtkAccessibleRole per proxy widget (`LA` `LinuxA11yRoles`), exported by GTK as AT-SPI roles | missing |
| **Names / hints** | done: Description, then LabeledBy, then the view's own text, then the placeholder (`SA:275-279`, `SVH:106-128`) | done (`JS:590-593`) | done (`AA:243-277`) | done (`MA:231-247`) | done (`IA:143-154`) | done: LABEL / DESCRIPTION properties | missing |
| **AutomationId to test tools** | done (`SA:305`, `SVH:130-133`) | missing: not serialized (`WS:56-81`) | done: resource id (`AA:234-235`) | done: AXIdentifier (`MA:245`) | done (`IA:141`) | partial: AccessibleId on GTK 4.22+ only (`get_accessible_id` vfunc); 4.14 always reports "" | missing |
| **Values / ranges** | done: `SkiaSemanticRange` (`SA:127`) on slider, progress bar and stepper (`SkiaToggleViews.cs:277,403`, `SmallControlHandlers.cs:299`) | partial: `aria-valuenow` is always 0 to 100 percent, and the real value only appears in `aria-valuetext` (`JS:596-600`) | partial: RangeInfo (`AA:293-294`), but only Slider gets adjust actions (`AA:327`). Stepper can't be adjusted | done: percent plus AXValueDescription (`MA:263-304`) | done (`IA:156-169`, Adjustable) | done: VALUE_MIN/MAX/NOW/TEXT, settable through GtkAccessibleRange (AT-SPI Value) | missing |
| **States** (checked, selected, disabled, focused, read-only, expanded, busy, required) | partial: no Expanded, Busy, Required or Invalid. `IsReadOnly` is set (`SA:307`) | partial: no `aria-readonly`, `aria-multiline`, `aria-expanded` or `aria-current` (`JS:582-603`) | partial (`AA:279-310`): no expanded state | partial (`MA:249-261`): no AXExpanded | partial (`IA:191-204`) | done for what the core has (checked, pressed, selected, disabled, focused, focusable, read-only, multi-line, has-popup); expanded/busy/required/invalid wait for the core | missing |
| **Actions** | done: Activate, Focus, Increment/Decrement, ShowMenu, Scroll*, ShowOnScreen, SetText, SetSelection (`SA:346-381`, `SSA:17-75`) | partial: activation taps the item's center by coordinates (`JS:547-552`). Arrow keys do increment/decrement (`JS:554-563`). No show-menu, no scroll-into-view | partial (`AA:315-354`): MenuItem isn't clickable (`AA:312-313`). No ShowOnScreen. ShowMenu only works through long-click | done (`MA:310-361`) | partial (`IA:223-267`): no ShowMenu or custom actions | done: widget actions click, increment, decrement, showmenu, focus, scroll-into-view (AT-SPI Action, doAction verified) | missing |
| **Focus sync** (scene keyboard focus and AT focus) | done: `IsFocused`, `FocusChanged` (`SA:652-654`) | partial: AT focus moves scene focus (`JS:565-569`), but scene focus never moves DOM focus | done (`AA:158-160`, `390-397`, `445-448`) | done (`MA:124-129`, `253-261`) | partial: VO focus moves scene focus (`IA:273-283`), but scene focus only moves VO for text fields (`IA:99-104`) | done both ways: the focused item's proxy holds GTK focus (AT-SPI focus events); the "focus" action moves scene focus | missing |
| **Text by character / word / line** | partial: `ISkiaSemanticText` gives line and range bounds only (`SA:114-124`), on fields only (not labels). No word or sentence boundaries, even though the text engine has grapheme and bidi data ([text.md](text.md)) | missing: the mirror is `textContent` (`JS:587-589`), and the real input textarea is `aria-hidden` (`JS:40`) | missing: no `ACTION_NEXT_AT_MOVEMENT_GRANULARITY` (`AA:315-354`) | partial: fields done (`MA:363-427`), but `AXRangeForIndex` is one UTF-16 unit, not a grapheme (`MA:426-427`). Static text has no ranges | missing: `SkiaKeyInputView` is UIKeyInput only (`IosSkiaWindowHost.cs:686-687`) | done for fields: GtkAccessibleText (4.14) contents and boundaries; lines from `ISkiaSemanticText`; range extents on 4.16+ | missing |
| **Text selection** (get/set) | done (`SA:375-381`) | missing | done (`AA:453-458`, events `593-604`) | done (`MA:367-387`) | missing (needs UITextInput) | partial: get on 4.14; set needs GTK 4.22 (`set_selection` vfunc, wired) | missing |
| **Item selection** (tabs, radio groups, list selection) | partial: `Selected` only on tab-bar parts (`SkiaTabBar.cs:50`) and menus. No selection container. CollectionView selection isn't exposed | partial (`aria-selected`, `JS:595`) | partial (`AA:288-289`, `153-154`) | partial (`MA:251`) | partial (`IA:181,191`) | partial: SELECTED / CHECKED states (no Selection interface) | missing |
| **Announcements** (`SemanticScreenReader.Announce`) | n/a (Essentials, per host) | done: aria-live region (`SkiaWebSemanticScreenReader.cs:14-20`) | partial: MAUI's native implementation (`AndroidEssentials.cs:63`). Not verified on the drawn host. `View.announceForAccessibility` is deprecated in API 36 | done: AXAnnouncementRequested (`SemanticScreenReaderImplementation.cs:12-24`) | done: MAUI's native implementation (`IosEssentials.cs:65`) | done: `Gtk.Window.Announce` (Essentials), verified as `object:announcement` on GTK 4.14 | missing: `Debug.WriteLine` only (`DeviceImplementations.cs:198-203`) |
| **Live regions** (a view whose updates are spoken) | missing: no LiveSetting in the node. MAUI has no public API for it | missing | missing | missing (AXValueChanged is posted, `MA:117-121`, but VoiceOver only speaks it for the focused item) | missing | missing | missing |
| **Headings** | done (`SA:263-264`) | done (`JS:591`) | done (`AA:290-291`) | done (`MA:195,272`) | done (trait, `IA:184`) | done: HEADING role + LEVEL (GTK exports the level attribute from 4.16; 4.14 drops it) | missing |
| **Landmarks** | missing (no concept in the core) | missing | n/a (pane titles instead, also missing) | missing | missing | missing | missing |
| **Lists / tables: item counts and positions** | missing: `SkiaItemsView` has no semantics (`ItemsViewHandlers.cs:12`), and the List role is never emitted | missing | missing (`AA:296` explains why) | missing | missing | missing | missing |
| **Grouping / nesting** | done: `ParentId` (`SA:24-25,221`) | missing: flat list of elements (`JS:607-629`). Group elements have no children | done (`AA:72-74,217-220`) | partial: flat, every parent is the view (`MA:179`) | partial: flat (`IA:39-45`) | done: proxies nest as `ParentId` does | missing |
| **Modal / dialog containment** | done: only the active layer is read (`SR:170-179`), and `SemanticBlocksBelow` hides what's under a flyout (`SA:224-226`) | partial: only the active layer is mirrored, but there's no `role=dialog` or `aria-modal`, and focus isn't moved | partial: a "most of the screen changed" heuristic sends WindowStateChanged (`AA:170-173`). No pane title | partial: AXLayoutChanged only (`MA:115-116`). No AXDialog subrole, focus isn't moved | done: ScreenChanged with the first item (`IA:93-97`) | missing | missing |
| **Scroll and paging** | done: page scroll (`SA:478-494`), page position (`SA:384-385`), offscreen items (`SA:233-240`). Virtualized lists only partly (only realized items exist) | missing: no scroll containers and no offscreen items (`WS:36` calls `Collect(root)`), so a screen reader's virtual cursor stops at the bottom of the viewport | partial: scroll actions (`AA:335-348`). No offscreen items (`AA:69`), no ShowOnScreen | done: offscreen items (`MA:34`), AXScrollToVisible (`MA:324-331`) | done: three-finger scroll plus "page x of y" (`IA:231-258`) | partial: offscreen items with a scroll-into-view action; no scroll-container nodes | missing |
| **Custom actions** (SwipeView items, context menu entries) | partial: only a ShowMenu flag (`SA:93`, `SVH:181-188`). SwipeView items aren't in the tree (`RefreshSwipeHandlers.cs:206`) | partial: `aria-haspopup` (`JS:601`) but nothing can invoke it | partial: long-click (`AA:443-444`) | partial: AXShowMenu (`MA:316`) | missing | partial: showmenu action | missing |
| **Images / alt text** | done: images without a description are decorative and skipped (`SA:267-269`). Gap: an ImageButton with no Description gets an empty label (`SmallControlHandlers.cs:450-457`) | done | done | done | done | done (IMG role, name) | missing |
| **Reduce motion** | missing (no setting read anywhere, no core flag) | missing | missing | missing | missing | missing | missing |
| **High / increased contrast** | missing | missing | missing | missing | missing | missing | missing |
| **Text scaling** (Dynamic Type, Android font scale, browser text size) | missing: no font scale applied, `FontAutoScalingEnabled` isn't read | partial: browser zoom changes `devicePixelRatio`, so the whole UI scales (`JS:102-120`). The browser's text-size-only setting has no effect | missing | missing | missing | missing | missing |
| **Keyboard-only navigation** | partial: Tab / Shift+Tab in tree order (`SR:455-465,772-776`), Escape closes overlays (`SR:778`). No `TabIndex`/`IsTabStop`. Tap-gesture views can't take focus. No arrow-key movement inside groups | partial (inherits the core) | partial | partial | partial | partial (Tab arrives: `LinuxSkiaWindowHost.cs`, key controller on the overlay) | partial (`WindowsKeys.cs:16`) |
| **Focus visuals** | partial: focus rings on buttons, toggles, tab bar, nav bar, stepper/radio, only after keyboard use (`SR:54-55`). None on pickers, calendar or tap-gesture views | done: the AT draws its cursor from the mirror element's bounds | done (TalkBack draws from bounds) | done (VoiceOver cursor) | done | done (Orca reads bounds from the proxies) | missing |
| **Multiple windows** | done (one tree per `SkiaRoot`) | done: all windows merged into one mirror (`WS:36`) | partial: one window per activity | done (one bridge per window) | done | done (one bridge per window) | missing |

Menus: on macOS (NSMenu) and Windows (HMENU, `WindowsMenuBar.cs`) the menu bar is native and already accessible. On
web, Linux, Android and iOS it is drawn, and the core exposes it as MenuBar/MenuItem.

### 1.2 Bugs and inconsistencies found while auditing

1. **Android and web don't use `SkiaSemanticsMonitor`.** Android diffs on its own with a signature string
   (`AA:96-174`). Web compares JSON (`WS:36-40`). So three diff implementations exist, and the "what changed" rules
   differ between hosts.
2. **The web mirror only reads the visible viewport** (`WS:36`: no `includeOffscreen`, no scroll containers). In
   browse mode, NVDA, JAWS and VoiceOver can't reach anything below the fold.
3. **Web text fields have no accessible editing.** The element in the mirror is a `div role=textbox` with no
   `contenteditable`, and the real input `textarea` is `aria-hidden` (`JS:40`). While the user types, the screen
   reader's focus sits on a hidden element. **(assumption: this needs confirming with NVDA and VoiceOver, but it
   follows from the markup)**.
4. **`canvas role="application"`** (`JS:67`) puts screen readers into focus mode whenever the canvas has focus, which
   hides browse-mode navigation. The canvas should be `role="presentation"` or unlabeled, with the mirror as the only
   accessible content.
5. **The Android stepper** has a Range but gets no actions (`AA:327` checks only Slider). **MenuItem** isn't
   clickable (`AA:312-313`).
6. **The calendar is invisible** (no role). An undescribed **ImageButton** reads as an unlabeled button.
7. **Linux docs say GTK 4.12+** (`docs/skia/linux.md:47`), but the Linux Essentials call
   `Gtk.Window.Announce` (`LinuxSemanticScreenReader.cs:31`), which is GTK 4.14 API. The AT-SPI bridge will need
   4.10 at minimum and 4.14 for text (section 3.1), so the documented minimum should be settled now.
8. `SemanticExtensions.SetSemanticFocus` is never handled. **(assumption)** On the `-ios`, `-android` and `-macos`
   TFMs, MAUI Core's extension expects the native view type and will throw or do nothing when the handler's
   `PlatformView` is a `SkiaView`. On `net11.0` (web, Linux, Windows) it does nothing. This needs a quick check on
   each TFM.

---

## 2. MAUI API coverage

Mapping happens once, in `SkiaViewHandler` (`SVH:39-62`, `106-133`, `154-157`, `181-188`), so the "Core" column
decides most rows. Host columns show whether the bridge passes the value on to the platform.

| MAUI API | Core | Web | Android | macOS | iOS | Linux | Windows |
|---|---|---|---|---|---|---|---|
| `SemanticProperties.Description` | done (`SVH:111`) | done | done | done | done | done | missing |
| `SemanticProperties.Hint` | done (`SVH:112`) | done (`aria-description`) | done (appended to content-desc / HintText) | done (AXHelp) | done | done (DESCRIPTION) | missing |
| `SemanticProperties.HeadingLevel` | done (`SVH:113`) | done (level kept) | done (heading, level dropped: Android has no levels) | done (level as AXValue) | done (trait, iOS has no levels) | done (LEVEL; attribute exported from GTK 4.16) | missing |
| `AutomationProperties.Name` / `HelpText` | done (`SVH:120-121`) | done | done | done | done | done | missing |
| `AutomationProperties.LabeledBy` | done: text resolved at read time (`SVH:122-125`, `SA:278`) | partial (no `aria-labelledby` relation) | partial (no `setLabeledBy`) | partial (no AXTitleUIElement) | done (iOS has no relation) | partial (text resolved; no LABELLED_BY relation) | missing |
| `AutomationProperties.IsInAccessibleTree=false` | done (`SVH:126`, `SA:260-261`) | done | done | done | done | done | missing |
| `AutomationProperties.ExcludedWithChildren` | done (`SVH:127`, `SA:183`) | done | done | done | done | done | missing |
| `AutomationId` | done | **missing** (not serialized) | done | done | done | partial (GTK 4.22+) | missing |
| `SemanticScreenReader.Announce` | per-host Essentials | done | partial (not verified) | done | done | done (verified on GTK 4.14) | missing |
| `SemanticExtensions.SetSemanticFocus` | **missing** (see 1.2.8) | missing | missing | missing | missing | missing | missing |
| `IsTabStop` / `TabIndex` | **missing** (not mapped; `MoveFocus` walks tree order, `SR:441-465`) | missing | missing | missing | missing | missing | missing |
| `FlowDirection` | partial: layout only (`SVH:154-157`, `SV:128-136`). Not passed to bridges (UIA text attributes, AT-SPI text attributes and `dir` on the web don't get it) | partial | partial | partial | partial | missing | missing |
| `FlyoutBase.ContextFlyout` | partial: ShowMenu flag (`SVH:186-188`) | partial | partial | done (AXShowMenu) | missing | partial (showmenu action, has-popup) | missing |
| `Label.FormattedText` spans with tap gestures (links) | missing: the Link role is never produced | missing | missing | missing | missing | missing | missing |
| `IFontElement.FontAutoScalingEnabled` | missing | n/a | missing | missing | missing | missing | missing |

---

## 3. New bridges

### 3.1 Linux: AT-SPI2

> **Status (2026-12-07): spike done, bridge built and verified on GTK 4.14** — see
> [accessibility-linux.md](accessibility-linux.md). The spike changed the design below in one important way: GTK 4.14
> exports custom non-widget `GtkAccessible` objects, but sends no focus events for them and gives them no Action
> interface, so each item is an invisible **proxy widget** (a `GtkFixed` subclass registered by hand, re-implementing
> `GtkAccessible`, plus `GtkAccessibleRange`, `GtkAccessibleText` and `GtkEditable`), and the focused item's proxy
> holds GTK focus. GirCore 0.8.1 can't implement interfaces, so the fallback below (manual GType registration with
> `[UnmanagedCallersOnly]` vtables) is what shipped. Option B (raw D-Bus) wasn't needed. The text below is the
> original plan, kept for the record.

The host is a `Gtk.Window` holding a `Gtk.GLArea` (or a `Gtk.Picture` fallback), built with GirCore 0.8.1
(`LinuxSkiaWindowHost.cs:7-20,44-51`). GTK 4 already registers the application on the AT-SPI bus and exposes the
window. The bridge needs to hang the drawn items under the GLArea.

**Option A: GTK 4's `GtkAccessible` on non-widget objects (recommended).**

- Since GTK 4.10, apps can implement the `GtkAccessible` interface on their own `GObject`s, not just widgets. The
  interface's vfuncs are `get_at_context`, `get_platform_state`, `get_accessible_parent`, `get_first_accessible_child`,
  `get_next_accessible_sibling` and `get_bounds`. `gtk_accessible_set_accessible_parent` and
  `gtk_accessible_update_next_accessible_sibling` attach such objects under a widget, and `gtk_at_context_create`
  gives each one its AT context. GTK's AT-SPI backend then exports them as ordinary AT-SPI objects.
  **(assumption: from the GTK 4.10 API; a spike must confirm)**
- Roles, names, descriptions, states and properties go through `gtk_accessible_update_role`/`_property`/`_state`/
  `_relation`, which cover: GTK_ACCESSIBLE_ROLE_BUTTON, CHECKBOX, SWITCH, RADIO, SLIDER, SPIN_BUTTON, PROGRESS_BAR,
  IMG, HEADING (with LEVEL), LINK, LIST/LIST_ITEM, GRID/GRID_CELL, TAB/TAB_LIST, MENU/MENU_BAR/MENU_ITEM, DIALOG,
  GROUP, TEXT_BOX; VALUE_MIN/MAX/NOW/TEXT; CHECKED, SELECTED, EXPANDED, DISABLED, BUSY, INVALID; POS_IN_SET,
  SET_SIZE, ROW_COUNT, COL_COUNT, ROW_INDEX, COL_INDEX; LABELLED_BY.
- `GtkAccessibleRange` (4.10) is for setting a value from the AT (Orca, Value interface).
- `GtkAccessibleText` (**4.14**) is for character, word, sentence and line navigation, caret, selection and
  attributes: `get_contents`, `get_contents_at(offset, granularity)`, `get_caret_position`, `get_selection`,
  `get_attributes`, plus `gtk_accessible_text_update_caret_position`/`update_contents`/`update_selection_bound` for
  events. Extents and offset-at-point came later (4.16?). **(assumption on the exact versions)**
- `gtk_accessible_announce` (4.14) is already used for announcements.
- **Implementation through GirCore:** the bridge needs a managed GObject subclass that implements a GInterface.
  GirCore 0.7+ supports subclassing. **Whether 0.8 supports implementing a C interface's vfuncs from C# is
  (assumption) to verify in the spike.** Fallback, also reflection-free: register the GType by hand
  (`g_type_register_static_simple`, `g_type_add_interface_static`) with `[LibraryImport]`, and fill the
  `GtkAccessibleInterface` struct with `[UnmanagedCallersOnly]` function pointers. The Windows host already does
  the same kind of raw vtable work for D3D12.
- **Risks:**
  - **Actions:** GTK 4's AT-SPI Action interface is generated for widget types it knows (buttons). Whether a custom
    accessible with role BUTTON gets an "activate" action Orca can call is unclear. **(assumption, top spike
    item)** If it doesn't, Orca users still activate with Enter or Space, because the scene's keyboard focus
    follows (focus sync), and Orca's mouse routing can click at the bounds.
  - **Coordinates:** on Wayland, extents are relative to the window, and GTK handles that.
  - **Old GTK:** distros with GTK below 4.10 (Debian 12 ships 4.8) get no bridge. Check `gtk_get_minor_version()`
    at runtime and skip the bridge on older versions (text only from 4.14).
- Effort: **L** (3-4 weeks: about 1 week spike and plumbing, 1 week roles/states/actions/events, 1 week
  `GtkAccessibleText`, 0.5-1 week tests in the container).

**Option B: speak AT-SPI over D-Bus directly (Tmds.DBus.Protocol, AOT friendly).**

- This means implementing `org.a11y.atspi.Accessible`, `Component`, `Action`, `Text`, `EditableText`, `Value`,
  `Selection`, `Table` and `Collection`, and emitting events, with full control (actions, tables, counts all
  possible on any GTK version).
- The catch: GTK already owns this process's AT-SPI registration and its root object. GTK 4 dropped
  `GtkSocket`/`AtkPlug`, so a second exporter can't put its subtree under GTK's GLArea. It would appear as a separate
  application, and Orca's focus tracking would break. The only clean variant is to turn off GTK's accessibility
  (`GTK_A11Y=none`) and export everything ourselves: the window, its frame, focus and activation events, and dialogs
  GTK shows (file chooser, which then becomes inaccessible).
- Effort: **XL** (6-8 weeks), plus the cost of keeping up with Orca behaviour alone.

**Recommendation: A**, gated on a 3-day spike that shows Orca reading a custom accessible child of the GLArea and
(ideally) activating it. Fall back to B only if the spike fails on GTK 4.14+.

### 3.2 Windows: UI Automation

The host handles messages in `WindowsSkiaWindowHost.cs:296-370`. There is no `WM_GETOBJECT` case yet. Its interop
policy is zero reflection, with COM done as raw vtable calls (`docs/skia/windows.md:80-82`, `Interop/D3D12.cs`).

**Plumbing:**

- `WM_GETOBJECT` with `(int)lParam == UiaRootObjectId (-25)` returns
  `UiaReturnRawElementProvider(hwnd, wParam, lParam, root)` (uiautomationcore.dll via `[LibraryImport]`).
  `WM_DESTROY` calls `UiaReturnRawElementProvider(hwnd, 0, 0, null)` and `UiaDisconnectProvider`.
- **Root provider** (one per window): `IRawElementProviderSimple` + `IRawElementProviderFragment` +
  `IRawElementProviderFragmentRoot`. `HostRawElementProvider` = `UiaHostProviderFromHwnd(hwnd)`, so the HWND's
  frame, title and Window pattern come from the system. `ProviderOptions` = `ServerSideProvider | UseComThreading`.
  `ElementProviderFromPoint` uses `SkiaSemanticActions.HitTest`. `GetFocus` returns the focused node.
- **Item providers**: `IRawElementProviderSimple` + `IRawElementProviderFragment`, cached by node id like the Apple
  bridges' elements.
  - `Navigate` (parent, next/previous sibling, first/last child) follows `ParentId`.
  - `GetRuntimeId` = `[UiaAppendRuntimeId, semanticId, part]`.
  - `BoundingRectangle` is in screen pixels (scene rect to client via DPI scale, then `ClientToScreen`).
  - `SetFocus` maps to `SkiaSemanticAction.Focus`.
- **Properties** (`GetPropertyValue`, returning VARIANTs): ControlType, LocalizedControlType, Name, HelpText,
  FullDescription, AutomationId, IsEnabled, IsKeyboardFocusable, HasKeyboardFocus, IsOffscreen, IsPassword,
  IsControlElement/IsContentElement, HeadingLevel (1903+), PositionInSet/SizeOfSet/Level, LabeledBy, IsDialog
  (1809+), LiveSetting, ClassName (`"MauiSkia.<Role>"`).
- **Events**:
  - `UiaRaiseAutomationEvent(UIA_AutomationFocusChangedEventId)` when focus changes.
  - `UiaRaiseAutomationPropertyChangedEvent` for Name, Value, ToggleState, RangeValue.Value, IsSelected and
    ExpandCollapseState changes.
  - `UiaRaiseStructureChangedEvent(ChildrenInvalidated)` when the structure changes.
  - `Text_TextChanged` and `Text_TextSelectionChanged` for fields.
  - `UiaRaiseNotificationEvent` (1709+) for `SemanticScreenReader.Announce` (it replaces the `Debug.WriteLine` stub)
    and `LiveRegionChanged` for live regions.
  - `Window_WindowOpened` and focus moves when a dialog layer opens.
  All of these come from the shared monitor's change events (section 4).

**Control patterns, by role:**

| Pattern | Used by |
|---|---|
| Invoke | Button, Link, MenuItem, ImageButton, tap-gesture views |
| Toggle | CheckBox, Switch |
| Value | TextField (settable via `SetText` unless read-only), and read-only Value for pickers and labels with values |
| RangeValue | Slider, Stepper (settable), ProgressBar (read-only) |
| Text / TextRange (`ITextProvider`, `ITextProvider2`, `ITextRangeProvider`) | TextField and Editor (and later Label). Needs `Move`/`MoveEndpointByUnit` by Character, Format, Word, Line, Paragraph, Page, Document; `ExpandToEnclosingUnit`, `GetBoundingRectangles`, `GetText`, `Select`, `ScrollIntoView`, `Compare`/`CompareEndpoints`, `GetEnclosingElement`, `RangeFromPoint`, `GetCaretRange` |
| Selection / SelectionItem | Tab bar (tabs), RadioButton groups, CollectionView with selection, Picker items, menus |
| ExpandCollapse | Picker, DatePicker, TimePicker, menu bar titles, Expander/flyout toggles, items with context menus |
| Scroll / ScrollItem | Scroll containers (`SemanticScroll`, `SemanticScrollPage`); ScrollItem maps to ShowOnScreen |
| Grid / GridItem, Table / TableItem | CollectionView grid layouts, calendar month grid |
| (no pattern) | Header, Text, Image, Group: properties only |

**COM without reflection.** There are two options:

1. **`[GeneratedComInterface]` + `[GeneratedComClass]` + `StrategyBasedComWrappers`** (.NET 8+ COM source
   generator). The generated code is reflection-free and trim/AOT safe, and `BannedSymbols.txt` doesn't ban it.
   `windows.md` says "no COM interop wrappers (`ComWrappers`)", but that was written about *calling* DXGI/D3D12.
   UIA needs *implemented* (callable) COM objects across about 15 interfaces, which is a lot of hand-rolled vtables.
   VARIANT has to be marshalled by hand (`ComVariant` from `System.Runtime.InteropServices.Marshalling`).
   SAFEARRAYs (runtime ids, bounding rectangles, selections) come from `SafeArrayCreateVector` via
   `[LibraryImport]` from oleaut32.
2. Hand-written vtables (`[UnmanagedCallersOnly]` slots, a `GCHandle` per object, manual AddRef/Release), the way
   D3D12 is done. This is consistent with the host, but it is about 3 times the code and lifetime bugs are likely.

**Recommendation: option 1**, with a one-paragraph update to the policy in `windows.md` (generated COM is allowed;
runtime `[ComImport]` stays banned). Spike: one root and a button, read by Inspect and Narrator.

**Threading:** with `UseComThreading` and an STA UI thread, UIA calls arrive on the UI thread. Without it, they
arrive on RPC threads and must read an immutable snapshot (the monitor's `Nodes` list is already immutable). Check
whether the host calls `OleInitialize`/`CoInitializeEx(STA)`: **(assumption: not checked)**.

**Effort:** **L/XL** (5-7 weeks):

- spike and plumbing: 1 week
- fragment tree, properties, events: 1.5 weeks
- Invoke/Toggle/Value/RangeValue/Selection/ExpandCollapse/Scroll: 1 week
- Text pattern: 1.5-2 weeks
- Grid/Table: 0.5 week
- FlaUI tests and Narrator checks on real Windows: 1 week

The Windows host itself has **never been run** (`windows.md` "What's left"). Get it running first: the UIA work
depends on the window, DPI and focus paths working.

---

## 4. Core changes: one model for every bridge

### 4.1 The final contract

Goal: every bridge (six of them) consumes the **same** `SkiaSemanticsMonitor`, and no bridge diffs trees on its own.

```csharp
// One per window, created by the host bridge.
public sealed class SkiaSemanticsMonitor : IDisposable
{
    public SkiaSemanticsMonitor(SkiaRoot root, SkiaSemanticsOptions options);   // replaces (delay, includeOffscreen)
    public bool IsActive { get; set; }                       // AT is listening (as today)
    public IReadOnlyList<SkiaSemanticNode> Nodes { get; }    // immutable snapshot, reading order
    public SkiaSemanticNode? this[string id] { get; }
    public IReadOnlyList<SkiaSemanticNode> ChildrenOf(string? parentId);   // index built once per snapshot
    public SkiaSemanticNode? HitTest(Point windowPoint);
    public event EventHandler<SkiaSemanticChanges>? Changed;
    public event EventHandler<SkiaSemanticRequest>? Requested;   // announce, move AT focus (see 4.3)
}

public sealed record SkiaSemanticsOptions(
    bool IncludeScrollContainers = true,   // Android, UIA, AT-SPI, web want them; Apple bridges can skip them
    bool IncludeOffscreen = true,          // every bridge, now that web and Android need it too
    TimeSpan? Delay = null);               // default 150 ms after frames settle
```

`SkiaSemanticChanges` becomes **per node and per property**. Bridges map each kind to one platform event; none of
them compares old and new nodes themselves.

```csharp
public sealed class SkiaSemanticChanges
{
    public IReadOnlyList<string> Added { get; init; }
    public IReadOnlyList<string> Removed { get; init; }
    public IReadOnlyList<string?> ChildrenChanged { get; init; }   // parents whose child list changed (null = top)
    public IReadOnlyList<SkiaSemanticNodeChange> Nodes { get; init; }
    public SkiaSemanticNode? FocusMovedTo { get; init; }  public bool FocusMoved { get; init; }
    public SkiaScreenChange? Screen { get; init; }        // dialog/modal opened or closed: new layer root + title
    public bool BoundsOnly { get; init; }
}
public readonly record struct SkiaSemanticNodeChange(SkiaSemanticNode Node, SkiaSemanticChangeKind Kind, SkiaTextChange? Text);
[Flags] public enum SkiaSemanticChangeKind { Name = 1, Value = 2, State = 4, Range = 8, TextSelection = 16, Bounds = 32, LiveRegion = 64, Role = 128 }
public readonly record struct SkiaTextChange(int Start, int Removed, int Added, string Before);  // what AA:573-591 computes today
```

**Node additions** (all init-only and optional, so the change is additive like the earlier ones):

| Member | For |
|---|---|
| Roles `Dialog`, `Alert`, `ListItem`, `Grid`, `Cell`, `ComboBox` (pickers), `Menu`, `TabList`, `Toolbar`, `TreeItem`, `Busy` (activity indicator), `Landmark` | richer platform mapping |
| `Collection` (`RowCount`, `ColumnCount`, `IsHierarchical`, `SelectionMode`) on List/Grid | Android CollectionInfo, UIA Grid/Selection, AT-SPI Table, `aria-rowcount`, VoiceOver "list, 200 items" |
| `CollectionItem` (`Index`, `Row`, `Column`, `RowSpan`, `ColumnSpan`, `IsSelected`) | position in set, "row 5 of 200" |
| `Expanded` (bool?), `IsBusy`, `IsRequired`, `IsInvalid` + `ErrorText` | ExpandCollapse, aria-expanded, AT-SPI EXPANDED |
| `LiveSetting` (Off / Polite / Assertive) | live regions everywhere |
| `CustomActions` (`IReadOnlyList<SkiaSemanticCustomAction(int Id, string Label)>`) + `SkiaSemanticAction.Custom` with an id | SwipeView items, context menu entries, UIAccessibilityCustomAction, AXCustomActions, Android custom actions, AT-SPI actions, UIA (via an Invoke child or a menu) |
| `LandmarkKind` (Navigation, Main, Search, Banner) | Shell flyout, tab bar and nav bar as navigation landmarks; web `role=navigation/main` |
| `Language` (BCP-47, from `CultureInfo` or a future property) | `accessibilityLanguage`, `lang`, AT-SPI locale |
| `FlowDirection` | text attributes, `dir` |
| `LabeledById` | relations (aria-labelledby, AXTitleUIElement, LABELLED_BY, UIA LabeledBy) |
| `ScreenTitle` on the layer root | pane title / dialog name |

**Text** (`ISkiaSemanticText`, implemented by `SkiaTextBoxView` and also `SkiaLabelView`):

```csharp
(int Start, int End) GetBoundary(int offset, SkiaTextGranularity unit);  // Character = grapheme cluster, Word, Sentence, Line, Paragraph
Rect[] GetRangeRects(int start, int length);                            // per-line rects (UIA GetBoundingRectangles)
int GetOffsetAtPoint(Point windowPoint);
(int Start, int Length) VisibleRange { get; }
SkiaTextRunAttributes GetAttributes(int offset, out int runStart, out int runEnd);   // optional: font, weight, style
```

This is built on the HarfBuzz shaping, bidi and grapheme code ([text.md](text.md)), so caret movement and screen
reader movement agree.

**Collections** (`ISkiaSemanticCollection`, implemented by `SkiaItemsView`): item count, the index of each realized
item container, and `ScrollToIndex(int)`. A bridge asking for an unrealized item (UIA ScrollItem, VoiceOver reaching
the last realized row, a TalkBack swipe past the end) can then realize it. Today offscreen reading stops where
realization stops (accessibility.md, "What's left").

**Migration:**

- Android: replace `AA:57-174` with the monitor. Its signature diff becomes `Changed`, and `SendTextChanged` uses
  `SkiaTextChange`.
- Web: `WebSemantics` subscribes to the monitor and sends *patches* (added, removed, changed nodes) instead of the
  whole JSON every time (`WS:36-40`).
- macOS and iOS: switch to per-node kinds (macOS stops posting TitleChanged on every value change, `MA:117-121`).

### 4.2 Views that only have a tap gesture

Today a layout with a `TapGestureRecognizer` and no Description has role `None`, so it isn't emitted and its labels
read as separate static texts with no action (`SA:270`, `SkiaGestureManager.cs:96`). Examples: the gallery's side
menu rows, and most card UIs in real MAUI apps.

Options:

1. **Require `SemanticProperties`.** This matches MAUI on iOS, where such a Grid is also inaccessible without
   properties. It's correct but leaves most real apps broken, and there is no MAUI "role" property to set anyway.
2. **Heuristic (recommended), matching what Android does natively** for a clickable ViewGroup:
   - A view with an enabled `TapGestureRecognizer` (one tap, primary button) and no role of its own becomes
     `Button`, with capability Activate (a synthesized tap, as today).
   - If none of its descendants is interactive (has a role with Activate, Focus or SetText), its descendants'
     texts are **merged** into its label, in reading order joined by ", ". Description still wins. The children
     leave the tree.
   - If it contains interactive descendants, it becomes a `Group` that has Activate, and its children stay.
   - `NumberOfTapsRequired > 1` or secondary-button-only taps don't qualify. A secondary-button tap adds ShowMenu.
   - The view becomes keyboard focusable (`IsFocusable`, so Enter/Space tap it) and draws the standard focus ring.
   - Opt out: `AutomationProperties.IsInAccessibleTree=false` (keeps the children) or `ExcludedWithChildren`. For a
     different role, a backend attached property `SkiaSemantic.Role` (in the Skia hosting package, documented as
     backend-specific).
   - Same for `Label` spans with a `TapGestureRecognizer`: each span becomes a virtual `Link` part via
     `AddVirtualSemantics`.
   - Risk: false positives (a tap to dismiss the keyboard on a whole page). Mitigation: skip views that cover the
     whole layer (page-sized) or that hold more than N interactive descendants. Log the decision under
     `SKIA_A11Y_DEBUG`.

### 4.3 Other core work

- **`TabIndex` / `IsTabStop`**: map both in `SkiaViewHandler`. `SkiaRoot.MoveFocus` sorts by TabIndex (ties in tree
  order) and skips `IsTabStop=false`.
- **Arrow-key roving focus inside a TabList, RadioButton group and menu:** the tab bar does this already, generalize
  it.
- **`SetSemanticFocus`**: core API `SkiaRoot.RequestSemanticFocus(SkiaView)` raises
  `Monitor.Requested(MoveAccessibilityFocus, id)`. Each bridge then:
  - iOS: `LayoutChanged` with the element.
  - macOS: AXFocusedUIElementChanged if focusable, else `NSAccessibilityLayoutChangedNotification` with
    `AXUIElementsKey`.
  - Android: performs ACCESSIBILITY_FOCUS and sends an event.
  - Web: DOM `focus()` on the mirror element.
  - UIA: focus event.
  - AT-SPI: `gtk_accessible_update_state(FOCUSED)` or announce.

  Hooking into MAUI: register a handler command (`SetSemanticFocus`) on `SkiaViewHandler`'s command mapper. If MAUI
  Core's extension never reaches handlers on these TFMs (1.2.8), document a backend extension
  `view.SetSkiaSemanticFocus()` and ask upstream for a handler-based path.
- **Announcements through the bridge**: `SkiaRoot.Announce(text, polite|assertive)` raises
  `Monitor.Requested(Announce)`. Essentials on Windows and Android call it, so the bridge owns the platform call (UIA
  NotificationEvent; on Android a live-region-style event, since `announceForAccessibility` is deprecated from
  API 36).
- **SwipeView**: expose the left and right items as `CustomActions` on the SwipeView's content node, with Perform
  invoking the item. `ContextFlyout` items become custom actions as well, and ShowMenu stays.
- **CollectionView/ListView**: `SkiaItemsView` gets role List (or Grid for grid layouts) with `Collection`. Item
  containers (`SkiaItemContainer`, `ItemsViewHandlers.cs:39`) get role ListItem with `CollectionItem` and merge their
  texts like the tap heuristic when not interactive. Selection maps to `Selected` and SelectionItem.
- **Missing roles on existing controls**:
  - Calendar: Grid with day cells as virtual parts.
  - Pickers: ComboBox with Expanded.
  - ImageButton: don't guess a label (for example from the image file name). Flag an empty label in debug output.
  - ActivityIndicator: Busy.
  - Expander: Expanded.
  - Shell flyout, nav bar and tab bar: landmarks.
- **Accessibility preferences** (`SkiaAccessibilitySettings` on `SkiaRoot`, set by each host, raising
  `SettingsChanged`):

  | Setting | macOS | iOS | Android | Web | Linux | Windows |
  |---|---|---|---|---|---|---|
  | ReduceMotion | `NSWorkspace.AccessibilityDisplayShouldReduceMotion` | `UIAccessibility.IsReduceMotionEnabled` | `Settings.Global.ANIMATOR_DURATION_SCALE == 0` / `ValueAnimator.areAnimatorsEnabled()` | `prefers-reduced-motion` | `gtk-enable-animations` | `SPI_GETCLIENTAREAANIMATION` |
  | IncreaseContrast | `AccessibilityDisplayShouldIncreaseContrast` | `DarkerSystemColorsEnabled` | `UiModeManager.getContrast()` (API 34) | `prefers-contrast: more` / `forced-colors` | high-contrast theme name / `org.gnome.desktop.a11y.interface high-contrast` | `SPI_GETHIGHCONTRAST` |
  | ReduceTransparency | `...ShouldReduceTransparency` | `IsReduceTransparencyEnabled` | n/a | `prefers-reduced-transparency` | n/a | n/a |
  | BoldText | n/a | `IsBoldTextEnabled` | `Configuration.fontWeightAdjustment` (API 31) | n/a | n/a | n/a |
  | TextScale | n/a (macOS has no global scale) | `PreferredContentSizeCategory` mapped to a factor | `Configuration.fontScale` | CSS root font-size vs 16px **(assumption: only some browsers expose a text-size setting this way)** | `org.gnome.desktop.interface text-scaling-factor` | `HKCU\Software\Microsoft\Accessibility\TextScaleFactor` (WinRT `UISettings.TextScaleFactor` isn't available unpackaged) |

  Core consumers:
  - Page and modal transitions, scroll animations, ripple and caret blink honor ReduceMotion (cut or crossfade).
  - `SkiaTheme` gets a high-contrast variant (stronger borders, focus ring width, no translucent surfaces).
  - `Label`, `Button`, `Entry` and the other text views multiply the font size by TextScale when
    `FontAutoScalingEnabled` is true, as MAUI does natively.
- **Debugging**: `SKIA_A11Y_DUMP=path` writes the core tree as JSON on each change (like `SKIA_SNAPSHOT`). Every host
  test compares against it.

---

## 5. Testing strategy

### 5.1 A shared conformance page

Add `samples/SampleSkia/SampleSkia.Shared/Pages/AccessibilityConformancePage.cs`. It goes next to the existing
`AccessibilityPage.cs`, which is a demo, not a fixture. The page has fixed `AutomationId`s (`conf-*`), one specimen
per matrix row, no animations, and sections reachable by a query string or an env var (`SKIA_START_PAGE`) so tests
open it directly:

- Roles: every role, including Stepper, ProgressBar, Calendar, Picker, ImageButton with and without a Description.
- Names and hints: Description, Hint, LabeledBy, Name/HelpText, placeholder-only Entry.
- States: disabled, read-only, checked, selected, an Expander for expanded.
- Values: Slider (range 1 to 6, step 0.5), Stepper (interval 5), ProgressBar 0.4.
- Text: a single-line Entry with "Hello brave new world", a password, an Editor with three lines (one RTL, one with
  an emoji ZWJ sequence), and a long wrapping Label.
- Lists: a CollectionView of 200 items with selection, a grid layout of 3 columns.
- Grouping: a described Border holding two labels, and a tap-gesture card (the heuristic).
- A SwipeView with two items, a ContextFlyout.
- A modal page and a DisplayAlert (buttons that open them).
- Live region: a label updated every 2 seconds with LiveSetting Polite, and an Announce button.
- Headings 1 to 3, a TabIndex-ordered row, an IsTabStop=false button, a `SetSemanticFocus` button.
- A long scroll section with an offscreen target.

**Golden file**: `tests/a11y/conformance.expected.json`. This is the normalized tree
(`{automationId, role, name, value, states[], actions[], children[]}`) the page must produce. Each host test dumps
its platform tree, normalizes it through a per-host role table (for example `AXCheckBox+AXSwitch` and
`android.widget.Switch` and `UIA ToggleButton` and `ROLE_SWITCH` all map to `switch`), and diffs it against the
golden. Allowed per-host differences (heading levels on Android and iOS, for example) are listed in the file, so a
gap shows up as a test failure, not as a silent mismatch.

**Core test**: `tests/Platform.Maui.Skia.Tests` builds the page into a `SkiaRoot`, snapshots
`SkiaAccessibility.Collect` against the golden, and unit tests the monitor's diff (structure, per-property changes,
text change computation, screen changes). **(assumption: the test project can host MAUI handlers headless; it only
has text tests today. If not, test against hand-built `SkiaView` trees.)**

### 5.2 Per host

| Host | Automated | Manual pass (per release) | CI |
|---|---|---|---|
| Web | Playwright against the **Skia** web head (the existing `tests/playwright` targets the DOM backend: its `accessibility.spec.ts` expects `toolbar`/`dialog` from Platform.Maui.Web). Uses `expect(locator).toMatchAriaSnapshot()` on `#maui-skia-semantics` against the golden, `@axe-core/playwright` (`AxeBuilder().include('#maui-skia-semantics')`) for ARIA rule violations, `getByRole(...).click()`, keyboard and `focus()` for actions and focus sync, and checks for the live region | NVDA + Firefox/Chrome, VoiceOver + Safari, browse mode down a long page, typing into a field | New `skia-web-a11y` job on `ubuntu-latest`. The Playwright block in `build.yml:101-121` is commented out today; enable it for the Skia project only |
| Android | An instrumentation APK (`tests/skia-android-a11y`, Gradle, androidx.test) using `UiAutomation`: walks `AccessibilityNodeInfo`, calls `performAction` (what the out-of-repo UiAutomator 1 jar did, see accessibility-android.md), records events with `setOnAccessibilityEventListener`, and runs Google's Accessibility Test Framework checks (labels, touch target size, duplicate descriptions). `uiautomator dump` stays as a quick smoke test | TalkBack: explore by touch, swipe navigation, reading controls (granularity), custom actions menu | `ubuntu-latest` with KVM and an emulator action **(assumption: emulator boot time is acceptable)** |
| iOS | `tests/skia-ios-uitests` (7 tests today). Extend to the conformance page and add `XCUIApplication.performAccessibilityAudit()` (Xcode 15+) for contrast, labels, hit regions and Dynamic Type clipping | VoiceOver rotor (headings, actions, characters/words in a field), three-finger scroll, escape, Voice Control "show names", Full Keyboard Access | Existing `xcode-27` runner, simulator |
| macOS | `tests/skia-macos-ax/axtool.swift`: add `dump --json` and run it through the normalizer. For CI, a **macOS XCUITest** target, because UI test runners get automation permission without TCC edits, while `axtool` needs the Accessibility permission for the terminal, which hosted runners can't grant | VoiceOver: VO-arrows, interact with groups, the text cursor, custom actions (VO-Cmd-Space) | `xcode-27` runner with XCUITest. `axtool` stays a local tool |
| Linux | In the Docker image from linux.md (it already installs `at-spi2-core` and `dbus-x11`), add `python3-pyatspi`. A pyatspi script (`tests/skia-linux-a11y/dump.py`) walks `Registry.getDesktop(0)` down to the app, queries `Action`, `Value`, `Text` and `Selection`, calls `doAction`, and subscribes to `object:state-changed`, `object:text-changed` and `focus:` events. Optionally run Orca headless with `--debug-file` and a dummy speech-dispatcher module to assert what Orca *would speak* **(assumption: works under Xvfb)** | Orca on GNOME (Wayland and X11), Accerciser for tree inspection | `ubuntu-latest` job running the container (x64 build) |
| Windows | FlaUI (`FlaUI.UIA3`) xUnit tests in a new `tests/skia-windows-uia`: launch `SampleSkia.Windows`, find the window, walk the tree against the golden, use patterns (Invoke, Toggle, RangeValue.SetValue, Text ranges by word and line), and listen for focus, property, structure and notification events. `Axe.Windows` (the engine behind Accessibility Insights for Windows) runs rule scans in the same tests | Narrator (scan mode, character/word reading in a field), NVDA, Inspect / Accessibility Insights | The existing `skia-windows` job on `windows-latest` (`build.yml:188-206`). Hosted Windows runners have an interactive desktop. If D3D12 isn't available there, the host's CPU fallback draws **(assumption)** |

---

## 6. Phased roadmap

Sizes: **S** = up to 3 days, **M** = 1-2 weeks, **L** = 3-5 weeks, **XL** = 6+ weeks (one person).

| # | Milestone | Size | Depends on | Parallel with |
|---|---|---|---|---|
| **0.1** | Conformance page, golden schema, `SKIA_A11Y_DUMP`, core tree snapshot tests | M | none | 0.2-0.5 |
| 0.2 | Spike: GtkAccessible via GirCore (custom child of the GLArea read by Orca; activation) | S | none | all of phase 0 |
| 0.3 | Spike: UIA root + one button via `[GeneratedComClass]`, seen in Inspect and Narrator | S | the Windows host running (smoke test in windows.md) | all of phase 0 |
| 0.4 | Check `SetSemanticFocus` per TFM, check Android `Announce` on the drawn host, settle the GTK minimum (4.14) in linux.md | S | none | all of phase 0 |
| 0.5 | Quick wins: Android Stepper actions and MenuItem click, web `AutomationId` (`data-automation-id`) and `role=presentation` on the canvas, ImageButton empty-label warning, Calendar role | S | none | all of phase 0 |
| **1.1** | Final monitor contract (4.1): options, per-node change kinds, `SkiaTextChange`, `Requested` events; migrate Android, web, macOS, iOS onto it | M | 0.1 (tests guard the migration) | 1.3, 1.5 |
| 1.2 | Node model additions: roles, Collection/CollectionItem, Expanded/Busy/Required, LiveSetting, CustomActions, landmarks, LabeledById, Language | M | 1.1 | 1.3, 1.5 |
| 1.3 | Text granularity API (`GetBoundary`, rects, offset at point, labels too) on the text engine | M | none (core text) | 1.1, 1.2 |
| 1.4 | Semantics for controls: CollectionView/CarouselView lists and `ISkiaSemanticCollection`, SwipeView and ContextFlyout custom actions, pickers as ComboBox, tap-gesture heuristic (4.2), Label span links | L | 1.2 | 1.5 |
| 1.5 | Keyboard: TabIndex/IsTabStop, roving focus in groups, focus rings on pickers, calendar and tap-gesture views; `SetSemanticFocus` and `Announce` through the monitor | M | 1.1 (for requests) | 1.3, 1.4 |
| **2.W** | **Web**: nested DOM from `ParentId` (list/listitem with `aria-setsize`/`posinset`, group), scroll containers as `overflow:auto` divs synced both ways with `SkiaScrollView`, offscreen items, focused text field as a real `<textarea>`/`<input>` at the field's bounds in the mirror (the IME textarea becomes the mirror element: not aria-hidden, labeled, value and selection synced, as Flutter web does), scene-to-DOM focus, `role=dialog aria-modal`, `aria-expanded/readonly/multiline`, real range values, live regions, landmarks, patches instead of full JSON | L | 1.1, 1.2 (and 1.4 for lists) | 2.A, 2.M, 2.I, 3.L, 3.W |
| **2.A** | **Android**: text granularity (`ACTION_NEXT/PREVIOUS_AT_MOVEMENT_GRANULARITY`, `ACTION_COPY/CUT/PASTE`), `CollectionInfo`/`CollectionItemInfo`, offscreen items + `ACTION_SHOW_ON_SCREEN`, custom actions (`AccessibilityAction(id, label)`), pane titles for screens, `StateDescription` for toggles and expanded, live regions (`setLiveRegion` on virtual nodes), announcements without the deprecated API | M | 1.1-1.4 | 2.W, 2.M, 2.I, 3.* |
| **2.M** | **macOS**: hierarchy (AXGroup/AXList/AXRow children instead of a flat list, `accessibilityParent` per `ParentId`), AXCustomActions, AXExpanded, AXDialog subrole and focus move on screens, text ranges on static text, grapheme-aware `AXRangeForIndex`/`AXStyleRangeForIndex`, AXTitleUIElement, landmarks (AXLandmark* subroles) | M | 1.1-1.3 | others |
| **2.I** | **iOS**: (a) `SkiaKeyInputView` adopts **UITextInput**, which also fixes autocorrect and marked text (`IosSkiaWindowHost.cs:836`). While a field is edited, the input view stands in for the field's element at its frame, so VoiceOver's character/word/line movement and selection work and the private bit-21 trait is no longer needed. (b) `accessibilityContainerType` (list, semanticGroup, landmark) with nested containers. (c) `UIAccessibilityCustomAction` for swipe and context items. (d) `UIAccessibilityReadingContent` for long labels. (e) `accessibilityLanguage`. (f) Dynamic Type via TextScale. (g) Scene focus to VO for all focusable items | L | 1.1-1.4 | others |
| **3.L** | **Linux AT-SPI** via GtkAccessible (3.1): tree, roles/states/relations, actions (per spike), `GtkAccessibleRange`, `GtkAccessibleText` (4.14+), events from the monitor, announcements through the bridge | L | 0.2, 1.1 (can start on today's API and move to 1.1 later) | 3.W, phase 2 |
| **3.W** | **Windows UIA** (3.2): fragment tree, properties, events, all patterns including Text/TextRange and Grid/Table, NotificationEvent for Announce | L/XL | 0.3, Windows host running, 1.1 | 3.L, phase 2 |
| **4** | Accessibility preferences (reduce motion, contrast, reduce transparency, bold text, text scale) on all six hosts plus the core consumers | M | none (independent) | anything after 0 |
| **5** | CI: all six conformance jobs green and required. Docs: per-host status tables updated, `accessibility.md` "What's left" closed out | M | phases 2-4 | none |

**Critical path:** 0.1, then 1.1, then 1.2, then 1.4, then the slowest host track (2.W or 3.W). Phase 3 can start
right after the spikes against today's API, with a small rework once 1.1 lands, which saves about 4 weeks of
calendar time if a second person is available.

**Rough totals:**

| | Effort |
|---|---|
| Phase 0 | about 3 weeks |
| Phase 1 | about 8-10 weeks |
| Phase 2 | about 3 + 2 + 2 + 4 weeks (parallelizable) |
| Phase 3 | about 4 + 6 weeks (parallelizable) |
| Phase 4 | about 2 weeks |
| Phase 5 | about 2 weeks |
| **Serial total** | **about 30-36 weeks** |
| **With three people on the host tracks after phase 1** | **about 14-16 weeks** |

### 6.1 Risks

| Risk | Impact | Mitigation |
|---|---|---|
| **iOS: private "is editing" trait (1 << 21)** (`IA:213-214`) and text-field traits borrowed from a hidden `UITextField` (`IA:216-218`) | Behaviour can change in any iOS release. It's a numeric constant rather than a private selector, so App Review is unlikely to flag it **(assumption)**, but it isn't guaranteed. WebKit and Flutter rely on the same bit | Phase 2.I(a) (UITextInput on the input view) removes the need for bit 21. Keep a fallback guarded by an OS-version check, and an XCUITest that fails if the field stops reading as "editing" |
| Android: `announceForAccessibility` deprecated (API 36), and TalkBack may ignore it on newer versions | Announce goes silent | Route Announce through the bridge as a live-region or pane-title change (1.5, 2.A) |
| GTK below 4.10 / 4.14 on supported distros (Debian 12: 4.8) | No bridge, or no text navigation | Detect at runtime and degrade. Document 4.14 as the accessible minimum |
| GirCore can't implement GInterfaces from C# | Linux bridge blocked | **Confirmed by the spike.** Manual GType registration with `[UnmanagedCallersOnly]` vtables (reflection-free) is what the bridge uses |
| GTK custom accessibles may get no AT-SPI Action interface | Orca can't "activate" | **Confirmed for plain GObjects on 4.14** (and no focus events either). Solved with proxy *widgets*, which get GTK's widget Action interface (installed widget actions) and real focus events |
| Windows host never run; UIA on top of untested window, DPI and focus paths | Slips 3.W | Run the host smoke test first (0.3 depends on it) |
| COM policy: the Windows host doc forbids ComWrappers | Review friction | Generated COM is reflection-free and AOT safe. Amend the policy explicitly (3.2) |
| Performance: `Collect` walks the whole scene. UIA and AT-SPI clients query hundreds of properties per second | Jank on big pages | Clients read immutable snapshots. Collect at most once per settled frame (as today). Later, dirty-subtree collection keyed on layout invalidation |
| Virtualized lists: counts and positions need the data source, not the realized views | Wrong "x of y", unreachable items | `ISkiaSemanticCollection` uses the items source count. Bridges call `ScrollToIndex` before returning unrealized items |
| Tap-gesture heuristic false positives | Noisy trees, wrong roles | Exclusions (page-sized views, many interactive children), opt-outs, debug logging, golden tests covering both cases |
| Web: a real `<textarea>` in the mirror and the hidden IME textarea could both take input | Double typing, focus loops | One element: the focused field's mirror *is* the IME textarea. Tested with Playwright and manually with NVDA and VoiceOver |
| Web: `overflow:auto` scroll mirrors fighting the drawn scroll position | Scroll jitter | One-way ownership per gesture (DOM scroll events only while AT-driven), throttled |
| CI: macOS AX permission, Android emulator time, Windows GPU | Flaky or missing jobs | XCUITest on macOS, KVM emulator with a cached AVD, CPU fallback on Windows. Manual passes per release regardless |
| MAUI API gaps (no Role, LiveSetting or reduce-motion API in MAUI) | Backend-only attached properties diverge from upstream | Keep them in one `SkiaSemantic` static class. Propose them upstream. Prefer heuristics that need no API |

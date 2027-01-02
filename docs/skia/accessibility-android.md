# Android accessibility (TalkBack)

The Android host draws each window into one `SurfaceView`, so to Android the whole UI is a single view. TalkBack,
Switch Access, Voice Access and UI test tools (UiAutomator, Appium, Espresso's accessibility checks) see the drawn
controls through an `AccessibilityNodeProvider` on that view, built over the same accessibility tree the web host
mirrors as ARIA (`SkiaAccessibility` in the core).

Code: `src/Platform.Maui.Skia/Platforms/Android/AndroidAccessibility.cs` (`SkiaAccessibilityProvider`), wired up in
`SkiaSurfaceView` (`AndroidSkiaWindowHost.cs`). No AndroidX dependency: the provider is written against the platform
API directly (what `ExploreByTouchHelper` does, without the library).

## What TalkBack sees

Each node of `SkiaAccessibility.Collect(root, includeScrollContainers: true)` is a virtual view of the surface view.
Virtual ids are small integers handed out per node id (`"42"`, or `"42.3"` for a part of a drawn view such as a tab)
and kept for the life of the window, so TalkBack's focus survives a re-read.

| Node | AccessibilityNodeInfo |
|---|---|
| Hierarchy | The host node's children are the top-level nodes; a group (a described Border or layout) or a scroll container parents what's inside it (`SkiaSemanticNode.ParentId`). `SetParent`, `AddChild`, `SetSource` with virtual ids. |
| Bounds | `BoundsInScreen` (window units → pixels, plus the view's screen location and the system-bar inset the scene is laid out in) and `BoundsInParent`, clipped to what's on screen. |
| Class | Button / Link → `android.widget.Button`, TextField → `EditText`, CheckBox, Switch, RadioButton, Slider → `SeekBar`, ProgressBar, Image → `ImageView`, Tab → `android.app.ActionBar$Tab`, Group → `android.view.ViewGroup`, scroll container → `ScrollView` / `HorizontalScrollView`, text and headers → `TextView`. |
| Text | Text for labels and buttons; `ContentDescription` for images, groups and sliders, and for anything with a Hint ("Close, Closes the current panel", as MAUI's Android backend reads Description + Hint); an Entry's text is `Text`, its placeholder and Hint are `HintText`, a name of its own (Description, LabeledBy) is `ContentDescription`. |
| State | `Checkable`/`Checked` (check boxes, switches, radio buttons), `Selected` (tabs), `Heading` (SemanticProperties.HeadingLevel), `Enabled`, `Focusable`/`Focused` (keyboard focus in the scene), `AccessibilityFocused`, `Editable`, `Password`, `InputType`, `TextSelection`, `RangeInfo` (sliders as float, progress bars as percent), `Scrollable`. |
| Resource id | The view's `AutomationId` as `ViewIdResourceName`, as MAUI's Android backend exposes it to UI tests. |

No `CollectionInfo`: the tree only holds what's on screen (lists virtualize), so a row count would be wrong.

## Actions

`performAction` goes to `SkiaSemanticActions` in the core:

| Action | Effect |
|---|---|
| `ACTION_CLICK` | A synthesized tap at the node's center (`SkiaRoot.ActivateAt`), so every control reacts exactly as to a finger. Offered on buttons, check boxes, switches, radio buttons, links, tabs and fields. |
| `ACTION_LONG_CLICK` | A press held 700 ms at the center, then released: long-press gestures and context menus fire. |
| `ACTION_FOCUS` / `ACTION_CLEAR_FOCUS` | Keyboard focus in the scene (a field then takes the on-screen keyboard). |
| `ACTION_ACCESSIBILITY_FOCUS` / `CLEAR_` | Kept by the provider; TalkBack draws its own focus rectangle from the bounds, nothing is drawn by the scene. |
| `ACTION_SCROLL_FORWARD` / `BACKWARD` | On a slider: one step (a twentieth of the range); on a scroll container: 80% of a viewport (also `ACTION_SCROLL_DOWN/UP/LEFT/RIGHT`). |
| `ACTION_SET_PROGRESS` | Sets a slider's value; it goes through `ValueChanged`, so MAUI's `Slider.Value` and bindings follow. |
| `ACTION_SET_TEXT` | Replaces a field's text as an edit by the user (undo, `TextChanged`, MaxLength). |
| `ACTION_SET_SELECTION` | Selects text in a field (or places the caret). |

## Explore by touch and events

- With touch exploration on, TalkBack turns a finger on the screen into hover events: `dispatchHoverEvent` hit-tests
  the tree (the topmost item under the finger, before the containers around it) and sends `TYPE_VIEW_HOVER_ENTER` /
  `EXIT`, and TalkBack moves its focus there. A mouse's hover still reaches the scene too.
- After a frame (100 ms later, and only while an accessibility service is on) the tree is re-read and compared with
  the last one sent: `TYPE_WINDOW_CONTENT_CHANGED` with `CONTENT_CHANGE_TYPE_SUBTREE` on the host for any change,
  `TYPE_VIEW_TEXT_CHANGED` (from index, added / removed counts, before text) for a field's text,
  `TYPE_VIEW_TEXT_SELECTION_CHANGED` for the focused field's selection, `TYPE_VIEW_SELECTED` for a newly selected tab,
  `CONTENT_CHANGE_TYPE_STATE_DESCRIPTION` for checked state and range values, `TYPE_VIEW_FOCUSED` when keyboard focus
  moves, `TYPE_VIEW_ACCESSIBILITY_FOCUS_CLEARED` when the node TalkBack is on goes away, and `TYPE_WINDOW_STATE_CHANGED`
  when most of the screen is new (a page pushed, a flyout or modal opened), so TalkBack reads it as a new window.
- Lookups between frames reuse the last read; a frame marks it stale, and it's re-read at most once per frame
  interval, so walking the nodes of an animating page doesn't re-collect the tree for every node.

## Core additions (shared with the other bridges)

All additive; the web mirror is unchanged (it calls `Collect(root)` and doesn't read the new members).

- `SkiaSemanticNode` gained init-only extras: `Source` (internal: the view to act on), `ParentId`, `VirtualIndex`,
  `Range` (`SkiaSemanticRange`: minimum, maximum, current, step), `TextSelection` (`SkiaTextSelection`), `Scroll`
  (`SkiaSemanticScroll` flags: container, forward, backward, horizontal), `IsEditable`, `IsPassword`, `IsFocusable`,
  `IsFocused`.
- `SkiaAccessibility.Collect(root, includeScrollContainers)`: scroll views become nodes (role `ScrollView`, a new
  enum member) that parent their content.
- `SkiaView` semantic hooks (all `protected internal virtual`, default "not supported"): `SemanticRange`,
  `SemanticSetValue`, `SemanticTextSelection`, `SemanticSetText`, `SemanticSetTextSelection`, `SemanticIsPassword`,
  `SemanticScroll`, `SemanticScrollPage`, and `SemanticBlocksBelow` (a view that covers what's beneath it: its earlier
  siblings leave the tree). Implemented by the slider and progress bar (range), the text box (text, selection,
  password), the scroll view (scroll), and the flyout scrim (an open Shell or FlyoutPage flyout hides the page behind
  it, which also fixes the web mirror reading the page under an open flyout).
- `SkiaSemanticActions`: `Activate`, `LongPress`, `Focus`, `ClearFocus`, `SetValue`, `Adjust`, `SetText`,
  `SetTextSelection`, `ScrollPage`, `HitTest`, for every host bridge.
- `SkiaTextBoxView.CursorPosition` now returns the selection start (it returned the moving end), and writing back the
  current CursorPosition or SelectionLength is a no-op: the Entry handler echoing a selection back collapsed any
  forward selection (found through `ACTION_SET_SELECTION`, but it affected shift-selection too).

## Verified (2026-12-07, arm64 Android 17 / API 37 emulator, `SampleSkia`, `net11.0-android`)

- **`adb shell uiautomator dump`** lists the drawn controls under the `SurfaceView` with the right classes, text, hints
  and bounds (checked against a screenshot). From the Accessibility page:

  ```
  class="android.widget.ScrollView" scrollable="true" bounds="[0,279][1080,2337]"
    text="Close" resource-id="a11y-close" class="android.widget.Button" content-desc="Close, Closes the current panel" clickable="true" bounds="[116,776][231,884]"
    text="4 dollars 99 per month" resource-id="a11y-price" class="android.widget.TextView" bounds="[273,805][457,855]"
    resource-id="a11y-swatch" class="android.widget.ImageView" content-desc="Sea green" bounds="[499,772][614,887]"
    text="Wi-Fi" resource-id="a11y-wifi" class="android.widget.Switch" checkable="true" checked="false" clickable="true" bounds="[656,788][793,872]"
    resource-id="a11y-name" class="android.widget.EditText" content-desc="Full name" hint="Jane Doe, As it appears on your card" bounds="[116,1129][961,1223]"
    text="Plan" resource-id="a11y-plan" class="android.widget.Button" clickable="true" bounds="[116,1260][961,1355]"
    resource-id="a11y-card" class="android.view.ViewGroup" content-desc="Pro plan card" bounds="[116,1391][961,1567]"
      text="Pro plan" class="android.widget.TextView" bounds="[150,1426][927,1475]"
    resource-id="a11y-email" class="android.widget.EditText" content-desc="Email address" hint="you@example.com"
  ```

  and from the Overview page the sliders (`android.widget.SeekBar`) and the switch.
- **Actions through the framework**: a UiAutomator 1.0 test jar (outside the repo, run with `adb shell uiautomator
  runtest a11y.jar /system/framework/android.test.base.jar -c a11y.A11yTest -e ...`) finds a node and calls
  `AccessibilityNodeInfo.performAction`, which goes app-side through `AccessibilityInteractionController` to the
  provider, exactly as TalkBack's actions do:

  ```
  Switch     click        checked=true  -> checked=false
  ScrollView forward      actions 64,4096 -> 64,4096,8192 (scrolled, backward now offered)
  EditText   settext Ada  text= sel=0-0 -> text=Ada sel=3-3
  EditText   select 0,2   sel=3-3 -> sel=0-2
  EditText   focus        focused=false -> focused=true
  EditText   a11yfocus    a11yFocused=false -> true
  SeekBar    forward      range=1.0..6.0 cur=2.5 -> cur=2.75
  SeekBar    progress 4.5 cur=2.75 -> cur=4.5   (the page's binding shows "Slider.Value 4.5")
  Button     click "Toggle heading"   heading=true -> heading=false on "A level 2 heading"
  ```
- **Events** (`adb shell uiautomator events`): toggling the switch gives `TYPE_WINDOW_CONTENT_CHANGED` with
  `CONTENT_CHANGE_TYPE_STATE_DESCRIPTION` on the `android.widget.Switch` node and `CONTENT_CHANGE_TYPE_SUBTREE` on the
  host; typing "hi" into the email field gives `TYPE_VIEW_FOCUSED` (EditText), `TYPE_VIEW_TEXT_CHANGED` (Text [hi],
  FromIndex 0, AddedCount 2) and `TYPE_VIEW_TEXT_SELECTION_CHANGED` (FromIndex 2).
- **TalkBack itself** (enabled with `settings put secure enabled_accessibility_services
  com.google.android.marvin.talkback/com.google.android.marvin.talkback.TalkBackService` and `accessibility_enabled 1`;
  `adb shell input` taps bypass touch exploration, real touches came from the emulator console's `adb emu event mouse
  x y 0 1|0`): touching "Frequency" put TalkBack's green rectangle on it; touching the switch then double tapping
  elsewhere toggled it; a swipe right moved to the next item; double tapping the hamburger opened the Shell flyout,
  and the page behind it left the tree.

## Not done yet

- Text navigation by granularity (character / word / line, `ACTION_NEXT_AT_MOVEMENT_GRANULARITY`) in fields and
  labels, and `ACTION_COPY` / `PASTE` / `CUT`.
- `CollectionInfo` / `CollectionItemInfo` for CollectionView and ListView (needs item counts from the core).
- Steppers and other controls without a semantic role in the core (a Stepper has no value to report).
- `ACTION_SHOW_ON_SCREEN` / scrolling a focused off-screen item into view.
- SemanticScreenReader.Announce goes through MAUI's native Android Essentials; whether TalkBack speaks it from the
  drawn host wasn't checked.
- Multiple windows (one window per activity today).

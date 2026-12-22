# Accessibility on Linux: Orca and AT-SPI through GTK 4

The Linux host draws each window into one GtkGLArea (or a GtkPicture on the CPU path), so to GTK and to Orca the
whole UI starts out as a single empty widget. The bridge (`src/Platform.Maui.Skia.Linux/Accessibility/`) exposes the
core's semantics tree ([accessibility.md](accessibility.md), "The core") through **GTK 4's own accessibility
implementation**. GTK's AT-SPI backend then puts it on the accessibility bus like any GTK widget tree, so the app
keeps a single AT-SPI registration and Orca's focus tracking, the window and dialogs behave as they do in any GTK
app.

Status (2026-12-07): the spike is done. The bridge is built and verified on GTK 4.14 (Ubuntu 24.04) with pyatspi and
Orca 46 under Xvfb (see "Verified"). It has zero reflection: the build's NoReflection.props applies, and all native
calls are `[LibraryImport]` plus `[UnmanagedCallersOnly]` function pointers.

## Spike findings

The plan ([accessibility-plan.md](accessibility-plan.md) 3.1) recommended `GtkAccessible` on custom (non-widget)
objects and left two unknowns. What the spike found, from the GTK 4.14 sources and runs in the container:

1. **GirCore 0.8.1 can't implement a GInterface from C#.** Its source generator (`GObject-2.0.Integration`,
   `[Subclass<T>]`) registers a subclass and nothing else: no vfunc overrides and no interfaces. The interface
   structs it exposes (`Gtk.Internal.AccessibleInterfaceData` and the others) are marshalled copies whose fields are
   managed delegates, not a vtable you can fill in. So the **fallback** from the plan is what shipped. The types are
   registered with `g_type_register_static_simple` and `g_type_add_interface_static` (`LinuxA11yTypes.cs`), and each
   vtable slot gets an `[UnmanagedCallersOnly]` function pointer at its C offset. Interface init runs on a copy of
   the parent's vtable (GObject copies it when a subclass re-implements an interface), so only the overridden slots
   are written. Slots added in later GTK versions are written only when `gtk_get_minor_version()` says the running
   GTK's struct has them.
2. **GTK 4.14 exports custom non-widget `GtkAccessible` objects, but only half way.** It exports their role, name,
   states, bounds, Value and Text. But:
   - `gtk_at_spi_context_platform_change` returns early for anything that isn't a `GtkWidget`, so **no focus events**
     are sent for them.
   - `gtk_accessible_update_platform_state` (the public way to report a focus change) only exists from **4.18**.
     4.14's `gtk_accessible_platform_changed` is private and not exported.
   - `gtk_atspi_get_action_vtable` gives an Action interface only to `GtkButton`, `GtkEntry`, `GtkSwitch`, … and to
     `GtkWidget` (the widget's installed actions). A plain GObject gets **no Action interface**, so `doAction`, the
     second unknown, can't work on it.

   With no focus events, Orca can't follow focus, which rules plain GObjects out on 4.14.
3. **Proxy *widgets* work on 4.14.** Each item is an invisible widget of a hand-registered `GtkFixed` subclass. It
   is a real widget that GTK realizes and maps, but it draws nothing and can't be targeted by the pointer. It
   re-implements `GtkAccessible`, and GTK gives it everything:
   - Roles, names, states, Value and Text, from the properties the bridge sets.
   - An Action interface listing its installed widget actions. `doAction` works.
   - Focus events when it holds GTK focus.
   - Children-changed events when proxies come and go (`gtk_widget_set_parent` / unparent).
4. Raw AT-SPI over D-Bus (option B) wasn't needed. GTK owns the process's AT-SPI registration and root, and a second
   exporter couldn't have put its subtree under GTK's window anyway.

## Design

```
GtkApplicationWindow                      [frame]
└─ GtkOverlay                             [panel]     ← key + focus controllers (moved here from the surface)
   ├─ GtkGLArea / GtkPicture (surface)    [panel]     ← drawing, pointer input; focused when nothing in the scene is
   └─ MauiSkiaA11yNode (layer, GENERIC)   [panel]     ← overlay child, can-target=false
      ├─ MauiSkiaA11yNode  [label] "Accessibility"
      ├─ MauiSkiaA11yNode  [push button] "Toggle heading"   actions=click,focus
      ├─ MauiSkiaA11yText  [text] "Full name"               Text + EditableText
      ├─ MauiSkiaA11yRange [slider]                          Value (settable)
      └─ MauiSkiaA11yNode  [panel] "Pro plan card"           ← a Group: its items are its children
         └─ …
```

- **Types** (`LinuxA11yTypes.cs`):
  - `MauiSkiaA11yNode` (a `GtkFixed` subclass) re-implements `GtkAccessible.get_platform_state` (focusable =
    `node.IsFocusable`, focused = the proxy has GTK focus) and `get_bounds` (the node's rectangle relative to its
    accessible parent; the layer falls back to GtkWidget's own). It installs widget actions: `click`, `increment`,
    `decrement`, `showmenu`, `focus`, `scroll-into-view`, each enabled per item from `SkiaSemanticCapabilities`.
    The actions are enabled per item, and GTK only lists the enabled ones.
  - `MauiSkiaA11yRange` adds `GtkAccessibleRange` (`set_current_value` calls `SkiaSemanticActions.SetValue`).
  - `MauiSkiaA11yText` adds:
    - `GtkAccessibleText`: contents, contents-at (character / word / sentence / line / paragraph), caret and
      selection; extents on 4.16+; set caret / selection on 4.22+.
    - `GtkEditable`, which is what GTK 4.14 needs to offer AT-SPI EditableText. That means `get_text`,
      `do_insert_text`, `do_delete_text`, the selection bounds, and the properties from
      `gtk_editable_install_properties` (`text`, `cursor-position`, `editable`, …) through the class's
      `get_property` / `set_property` slots.
  - The role is construct-only in GTK, so a proxy is created with `g_object_new_with_properties(type,
    "accessible-role")` and is replaced when an item's role changes.
- **Bridge** (`LinuxAccessibility.cs`): one per window, created in `LinuxSkiaWindowHost.Attach`. It uses
  `SkiaSemanticsMonitor(includeOffscreen: true)`, active from the start, because GTK registers every widget on the
  bus whether or not a screen reader runs, so the tree has to be ready when one connects. On each `Changed` it
  reconciles the proxies by id. Each node's proxy goes under its `ParentId`'s proxy (or the layer), in reading
  order, using `gtk_widget_insert_after`. Proxies whose ids are gone are destroyed. Then every proxy pushes only the
  attributes that changed (`LinuxAccessibleNode.Update`):
  - properties: `LABEL`, `DESCRIPTION` (the hint), `PLACEHOLDER`, `LEVEL`, `VALUE_MIN/MAX/NOW/TEXT`, `READ_ONLY`,
    `MULTI_LINE`, `HAS_POPUP`
  - states: `DISABLED`, `CHECKED` (check box, switch, radio), `PRESSED` (toggle buttons), `SELECTED` (tabs, menu
    items)
  - which actions are enabled
  - text changes, as `gtk_accessible_text_update_contents`: the removal before the text changes and the insertion
    after, as GTK requires (a common-prefix/suffix diff), plus caret and selection moves
- **Focus** (`SyncFocus`): **GTK focus mirrors the scene's keyboard focus.** The focused item's proxy really takes
  GTK focus (`gtk_widget_grab_focus`), and the surface takes it back when nothing in the scene is focused. That is
  the only way GTK 4.14 emits `object:state-changed:focused` and `Focus` events. The bridge only moves focus that is
  already inside the scene (or nowhere), so it never takes focus from another widget.

  For keys to keep reaching the scene, the host's key and focus controllers moved from the surface to the
  **overlay**, the common ancestor, so key events bubble to it from the surface or from a proxy. The input method's
  focus in/out now follows the overlay. A proxy that holds focus hands it back to the surface before it is
  destroyed, because otherwise GTK would leave the window with no focus widget and keys would stop reaching the
  scene.
- **Actions** go to `SkiaAccessibility.Perform` by id: Activate, Increment / Decrement, ShowMenu, Focus,
  ShowOnScreen. Acting on an offscreen item scrolls it in first. Text edits call `SkiaAccessibility.SetText` /
  `SetSelection` and announce the change right away. The tree is then read again after the next frame.
- **Action order.** GTK 4.14 lists a widget's actions as the keys of a GHashTable (`gtk_action_muxer_list_actions`),
  so the AT-SPI order, and with it what `doAction(0)` runs, is GLib's hash order. To make `click` index 0,
  `LinuxA11yTypes.InstallOrder` runs GLib's own `g_str_hash` table over every install order (720) and picks the
  best one, so the result follows whatever GLib is loaded. With these names, `click` is always first, and
  `increment` comes before `decrement`. `focus` and `scroll-into-view` fall in between, so test tools should find
  actions by name, not by index, except `doAction(0)` = click.
- **Announcements** already went through `Gtk.Window.Announce` in the Linux Essentials. They are verified below as
  `object:announcement` (GTK 4.14).
- **Turning it off**: `GTK_A11Y=none` (GTK's own switch) or `MAUI_SKIA_A11Y=0`. GTK below 4.14 gets no bridge,
  because GtkAccessibleText and the announce API need 4.14, which is the documented minimum for the Linux host.

### Role mapping

| Core | GtkAccessibleRole → AT-SPI |
|---|---|
| Text | LABEL → label |
| Button | BUTTON → push button (TOGGLE_BUTTON when it has a checked state) |
| TextField | TEXT_BOX → text (editable; password text is reported as bullets) |
| CheckBox / Switch / RadioButton | CHECKBOX / SWITCH / RADIO, with CHECKED |
| Slider / Stepper / ProgressBar | SLIDER / SPIN_BUTTON (read-only: the value steps) / PROGRESS_BAR, with the value range |
| Image | IMG → image |
| Header | HEADING with LEVEL (GTK 4.16+ exports it as the `level` attribute) |
| Link, List, Tab, Group | LINK, LIST, TAB (SELECTED), GROUP → panel with a name |
| ListItem, Grid / Cell | LIST_ITEM with POS_IN_SET / SET_SIZE (of the whole items source); GRID with ROW_COUNT / COL_COUNT, GRID_CELL with ROW_INDEX / COL_INDEX (GTK 4.14 doesn't export these relations over AT-SPI; Orca counts the siblings there) |
| Dialog, Alert, ComboBox, Menu, TabList, Toolbar, RadioGroup | DIALOG / ALERT_DIALOG (MODAL), COMBO_BOX (EXPANDED), MENU, TAB_LIST, TOOLBAR, RADIO_GROUP; BUSY, REQUIRED |
| Landmarks | NAVIGATION, MAIN, SEARCH, BANNER, REGION (GTK has no complementary / contentinfo roles: those stay groups) |
| MenuBar / MenuItem | MENU_BAR / MENU_ITEM |

## Verified (2026-12-07, Ubuntu 24.04 arm64 container, GTK 4.14.5, at-spi2-core, Orca 46, Xvfb + Mesa llvmpipe)

The scripts are in `tests/skia-linux-a11y` (Dockerfile, `run.sh` / `inner.sh`, the `at.py` pyatspi client and
scenarios):

```bash
docker build -t skia-linux-a11y tests/skia-linux-a11y
dotnet publish samples/SampleSkia/SampleSkia.Linux -c Debug -r linux-arm64 --self-contained -o publish
docker run --rm -v $PWD/publish:/app -v $PWD/tests/skia-linux-a11y:/a11y -v $PWD/out:/out skia-linux-a11y \
  bash /a11y/run.sh /a11y/scenarios/a11y-page.sh SKIA_PAGE=Accessibility
```

**Tree** (`at.py dump`, Accessibility page; bounds in window coordinates, which match the screenshot: "Toggle
heading" is drawn at 372,461 575×39 in the 1024×720 window):

```
[application] name='SampleSkia.Linux'
  [frame] name='MAUI Skia Gallery' @0,0 1024x720 {active}
    [panel] @0,0 1024x720                                   ← overlay
      [panel] @0,0 1024x720 {focusable focused}             ← the GL area
      [panel] @0,0 1024x720                                 ← the proxy layer
        [label] name='Accessibility' @348,100 623x44
        [heading] name='A level 2 heading' @372,424 575x25
        [push button] name='Toggle heading' @372,461 575x39 actions=click,focus {focusable}
        [push button] name='Close' desc='Closes the current panel' @372,708 44x12 actions=click,focus {focusable}
        [label] name='4 dollars 99 per month' @432,718 68x2
        [image] name='Sea green' @516,705 44x15
        [check box] name='Wi-Fi' @576,711 52x9 actions=click,focus {focusable checkable}
        [image] name='The .NET bot waving' @372,763 111x64 actions=scroll-into-view          ← offscreen
        [text] name='Full name' desc='As it appears on your card' @372,841 575x36 text='' caret=0
               actions=click,scroll-into-view,focus {editable focusable} placeholder-text:Jane Doe
        [push button] name='Plan' @372,891 575x36 actions=click,scroll-into-view,focus {focusable}
        [panel] name='Pro plan card' @372,941 575x67 actions=scroll-into-view
          [label] name='Pro plan' @385,954 549x19
          [label] name='Everything in Free, plus sync' @385,973 549x22
        [text] name='Filter the demos in this tab' @18,147 264x36 … placeholder-text:Filter demos
```

and on the Controls page `[slider] value=50 [0..100] actions=increment,focus,decrement`, `[spin button] value=0
[0..50] {read only}`, `[progress bar] value=0 [0..1]`, `[radio button] name='Option A' {checked checkable}`.

**Actions, values, text** (pyatspi):

- `doAction(0)` (`click`) on "Toggle heading": True. The heading turned into a label, and focus moved to the button.
- `doAction(0)` on the Wi-Fi switch: `object:state-changed:checked` 1, and the dump shows `{checked focused}`.
- `doAction(0)` on the offscreen "Include the hidden row": the page scrolled it in and acted. "Never read:" and
  "Hidden button" appeared, the button became "Exclude the row again", and children-changed events were sent.
- `doAction(0)` on "Option B": Option A unchecked, Option B checked and focused.
- Slider: `Value.currentValue = 80` gave 80 (the page's "Slider: 80" label followed). The `increment` action then
  gave 85. Stepper: `increment` 0 → 5. Setting 20 moved it one interval (5 → 10), because the core's stepper steps
  rather than jumps.
- Text field: `EditableText.setTextContents("Jane Doe")` gave "Jane Doe", then `insertText(4, " Q.")` gave
  "Jane Q. Doe". `getStringAtOffset` returned word `('Jane ', 0, 5)`, line `('Jane Doe', 0, 8)` and char `('e', 3, 4)`.
  `setSelection` fails on 4.14, because GTK 4.14's AccessibleText has no setter (wired for 4.22+).
- Typing with xdotool into the filter field while its proxy holds GTK focus still reaches the scene, through the
  overlay's key controller and the input method, with both the GL and the software renderer. The events were
  `text-changed:insert 'pick'`, then `'s'`, then `delete 's'`, with caret moves.
- "Announce": `object:announcement` on the frame, `'Saved. Your changes are live.'`.

**Events** (`at.py listen`) while tabbing through the page and acting:

```
object:state-changed:focused [push button] 'Toggle heading' 1
object:state-changed:checked [check box] 'Wi-Fi' 1
object:text-changed:insert [text] 'Full name' 0/8 'Jane Doe'
object:text-caret-moved [text] 'Full name' 8
object:state-changed:focused [push button] 'Close' 1
object:property-change:accessible-value [slider]
object:property-change:accessible-name [label] 'Slider: 85'
object:announcement [frame] 'MAUI Skia Gallery' 'Saved. Your changes are live.'
```

**Orca** (`scenarios/orca.sh`: `orca --disable=speech --disable=braille --debug-file=…`. Speech is disabled because
speech-dispatcher blocks with no audio device, but Orca still logs what it would say). Tab, Tab, Tab, Space on the
Accessibility page:

```
SPEECH OUTPUT: 'MAUI Skia Gallery frame.'
SPEECH OUTPUT: 'panel.'
SPEECH OUTPUT: 'Toggle heading push button.'
SPEECH OUTPUT: 'Close push button.'
SPEECH OUTPUT: 'Closes the current panel.'
SPEECH OUTPUT: 'Wi-Fi check box not checked.'
SPEECH OUTPUT: 'checked'
```

## What's left

- **The GL area reads as an unnamed "panel"** when the scene has no focused item. Its role (WIDGET) can't be changed
  after construction, and GTK prohibits names for it. A GLArea subclass with a role could fix that.
- **AutomationId** reaches AT-SPI's AccessibleId only on GTK 4.22+ (`get_accessible_id`, wired). On 4.14 it would
  need an object attribute, and GTK 4.14 has no API for custom attributes.
- **Text**: no attributes (font runs), no offset-at-point (the core has no text hit test for bridges), and setting
  the caret or selection from an AT needs GTK 4.22. Labels expose their text as the name only, not through Text.
- **Collections, list positions, expanded / required / invalid, live regions, custom actions**: wait for the core
  contract (plan 4.1, being extended in parallel). They map directly to GTK: `POS_IN_SET` / `SET_SIZE` /
  `ROW_COUNT` …, `EXPANDED`, `REQUIRED`, `INVALID`, more widget actions, and `gtk_accessible_announce` on the proxy.
  `LabeledBy` could become a `LABELLED_BY` relation.
- **Selection interface** for tab bars and radio groups (GTK only provides it for its own list widgets), and
  **scroll containers** as nodes.
- **Action order** beyond `click` first is GLib's hash order (see Design). On GTK 4.18+, the focus path could use
  `gtk_accessible_update_platform_state` instead of moving GTK focus, but moving GTK focus works on every version.
- **Cost**: GTK registers every widget on the bus anyway. The proxies are cheap widgets (no drawing, no CSS
  rendering), and the bridge pushes only changed attributes. Detecting whether a screen reader is running
  (`org.a11y.Status.ScreenReaderEnabled`) could skip the work when none is.
- **Not verified**: Orca with real speech, Wayland (focus and extents are window-relative there, which GTK handles),
  GNOME Shell's magnifier following focus, and Accerciser by hand.

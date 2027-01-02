# Text: shaping, bidi and editing

Everything lives in `src/Platform.Maui.Skia/Text/`; the drawn controls only call `TextLayout` (labels, buttons, menus,
pickers, tab bars) and the text box (`Controls/SkiaTextBoxView.cs`) adds caret movement and editing on top of it.

| File | What it does |
|---|---|
| `TextLayout.cs` | The pipeline below, line breaking, truncation, drawing, caret, hit testing, visual caret movement, selection rectangles |
| `TextShaper.cs` | HarfBuzz shaping (HarfBuzzSharp) with a word cache |
| `Bidi.cs`, `Bidi.Data.cs` | The Unicode Bidirectional Algorithm (UAX #9) in C#, with Bidi_Class and bracket tables generated from the UCD (`gen-bidi-data.py`) |
| `TextBoundaries.cs` | Grapheme cluster boundaries (UAX #29 through `StringInfo`): caret steps and deletion |
| `SkiaFonts.cs` | Typeface resolution, per-character fallback, the emoji typeface, host rasterizing of graphemes no font covers |

## Pipeline

A `TextLayout` is built from styled spans and options (width, MaxLines, line break mode, alignment, line height,
`IsRightToLeft`):

1. **Fonts, per grapheme.** Each grapheme takes the style's font if it covers every code point of it (joiners and
   variation selectors aside), else a fallback for the first missing code point. Emoji presentation sequences (an
   emoji variation selector, ZWJ, skin tone, keycap, flag or tag sequence) go to the emoji typeface when it covers
   them, even if the text font has the first character as a plain symbol, so `❤️‍🔥` becomes one picture. A grapheme
   nothing can draw is drawn by the host (`SkiaFonts.GlyphRasterizer`; the browser).
2. **Bidi, per paragraph** (paragraphs end at a line or paragraph separator). The base level is right to left when
   `IsRightToLeft` (FlowDirection.RightToLeft) is set, else the first strong character decides (P2/P3, left to right
   when there is none). Text without any right-to-left character skips the algorithm (all levels 0).
3. **Shaping items.** The text is cut where the font, the bidi level or the script changes, and after every space
   (so items are words). Each item is shaped by HarfBuzz (direction from the level, script from the item), giving
   glyphs in visual order with their clusters. Each cluster's advance is spread evenly over the graphemes inside it,
   which gives every UTF-16 unit a *logical advance*: the caret can stop inside a ligature, and wrapping, truncation and
   measuring all work on these advances, so measurement and drawing agree by construction. Character spacing is added
   per grapheme. Clusters (a ligature, an emoji sequence, a letter and its marks, a conjunct) are never split by line
   breaking, truncation or a style change.
4. **Lines.** Wrapping breaks at word or character boundaries (CJK between characters, spaces hang). How word
   wrapping picks its breaks is `TextLayoutOptions.BreakStrategy`: `Simple` fills each line (UIKit, AppKit, the
   browser), `HighQuality` chooses the breaks over the whole paragraph as Android's TextView does (minikin's optimal
   breaker without hyphenation: the least total of the space left on each line but the last, squared, plus font size ×
   line width per line), so paragraphs wrap where they do in a native Android app. The Android host sets
   `TextLayoutOptions.DefaultBreakStrategy = HighQuality`; text boxes always break simply (Android's EditText does too,
   so typing never reflows earlier lines), and a word wider than the line falls back to the simple breaker. Then each line's
   logical segments (one style and one level each, possibly several words) are reordered visually (L2) and become
   `GlyphRun`s laid out left to right. A run holds its glyphs and positions (in visual order) and `Offsets`: the caret
   x before each character in logical order, falling across a right-to-left run.
5. **Drawing.** Each run is one positioned `SKTextBlob` (`SKTextBlobBuilder.AllocatePositionedRun`), built on first
   draw and kept on the run, so a frame that redraws a cached layout does no shaping and no blob building.

Truncation keeps whole clusters and places the ellipsis by the paragraph's direction (a right-to-left tail truncation
puts it on the left). Start alignment is the right edge only with `IsRightToLeft` (as before: alignment follows
FlowDirection, not the text).

## Platform metrics (matching the native text stack)

Text measures and sits where the platform's own text would, so a page lays out as in MAUI's native backend:

- **Optical size.** A variable font with an `opsz` axis is drawn and shaped at the axis value of its size
  (`SkiaFonts.ForSize`, clamped to the axis range), as CoreText and browsers do automatically. HarfBuzz shapes at the
  typeface's own instance (its design position: optical size, weight), not the font's default instance. Without this,
  San Francisco (`opsz` 17-96, default 28) shaped at its Display cut and drew Text-cut outlines at those advances: body
  text was ~8% narrower than UIKit's and looked cramped.
- **Tracking ('trak').** CoreText adds a font's size-specific tracking to every glyph (San Francisco: +0.06 pt per glyph
  at 11 pt, -0.15 at 14, -0.43 at 17, +0.38 at 28). HarfBuzz doesn't for OpenType fonts, so the layout does it under
  `SkiaFonts.ApplyTrackingTables` (the normal track, linear between the listed sizes; `TrackingTable`), which the iOS
  and macOS hosts set. With both, San Francisco measures the same as `NSString.GetSizeUsingAttributes` to 0.01 pt at
  11 to 34 pt.
- **LineHeight.** UIKit's `lineHeightMultiple` (what a MAUI Label's LineHeight is on iOS) puts a taller line's extra
  space above the text, so the text sits at the bottom of the line box. Under `SkiaFonts.ExtraLineHeightAbove` (iOS and
  macOS hosts) the layout does the same; elsewhere the extra is split above and below, as in CSS. Apps compensate for
  the iOS behavior with padding (e.g. `Padding="{OnPlatform '12,0,12,8', Android='12,0,12,0'}"` on a pill with a
  LineHeight label), which only looks right when the drawn text sits where UIKit puts it.
- **Dynamic Type.** MAUI scales each font with `UIFontMetrics.DefaultMetrics.GetScaledFont`, which isn't one factor
  for every size (at XXL body text grows 17 to 20 pt but 14 to 17 pt) and rounds to whole points, app fonts included.
  The iOS host gives the same function to `SkiaAccessibilitySettings.FontSizeScaler`; other hosts scale by
  `TextScale`.
- **TextTransform.** Labels (and their spans: a span's own transform, else the label's) and buttons apply it, through
  MAUI's `TextTransformUtilities`.

Still different: measured sizes are rounded up to whole points (`TextLayout.Size`), where UIKit rounds to device pixels,
so a label can be up to 2/3 pt taller than native and a stack of them drifts by that much per label.

## Bidi (UAX #9)

`Bidi.GetLevels` implements the whole algorithm for one paragraph: explicit embeddings, overrides and isolates with
the directional status stack (X1-X8, depth 125), X9 removal, isolating run sequences (X10), weak types W1-W7, paired
brackets N0 (with the canonical equivalents of U+2329/U+232A and the NSM rule), neutrals N1-N2, implicit levels I1-I2
and L1 (separators and trailing whitespace back to the paragraph level). `Bidi.VisualOrder` is L2.

Conformance: `BidiTests.ConformsToBidiCharacterTest` runs Unicode's `BidiCharacterTest.txt` (UCD 18.0, 91,707 cases;
not checked in, ~7 MB: point `BIDI_CHARACTER_TEST` at it) and passes all of them (paragraph level and every resolved
level). Mirroring of brackets in right-to-left runs is done by HarfBuzz while shaping.

## Caret, selection and hit testing

- **Grapheme clusters everywhere.** The caret stops only on grapheme boundaries (`TextLayout.IsGraphemeBoundary`),
  Backspace and Delete remove one grapheme (`TextBoundaries.PreviousGrapheme`/`NextGrapheme`): a ZWJ family, a flag,
  `é` written as e + combining acute, or a Devanagari conjunct go as one. (AppKit deletes Indic text one code point at a
  time on Backspace; we delete the cluster.)
- **Caret placement.** Where runs of different direction meet, one logical position has two places on screen. The caret
  goes after the character before it when that character runs in the paragraph's direction, else before the character
  after it (the paragraph-direction "primary caret"). Each index has exactly one x (`CaretXInLine`).
- **Arrow keys move visually**, as AppKit's `moveLeft:`/`moveRight:` and browsers do: each line's caret stops are sorted
  by x and Left/Right step through them, so the caret walks across a right-to-left run in the direction of the arrow
  (`TextLayout.MoveVisually`). Past a line's edge it continues on the previous or next line by the paragraph's
  direction. Word movement (Option/Ctrl+arrow), ⌘+arrow (line start/end) and collapsing a selection follow the
  line's direction (in a right-to-left line, Left is forward).
- **Hit testing** picks the caret stop whose drawn x is nearest to the point, so a click lands where the caret will be
  drawn.
- **Selection** (`TextLayout.SelectionRects`): one rectangle per run piece, merged where they touch, so a selection
  across a direction change shows as separate pieces; a selected line break adds a small block at the line's end.
- IME composition is unchanged: the composition is laid out (and shaped) in place at the caret and underlined using the
  same selection rectangles.

## Hosts and packages

- `HarfBuzzSharp` 15.0.0.100 (the version SkiaSharp.HarfBuzz 4.159.0 pairs with, `SkiaBackendHarfBuzzSharpVersion`)
  in the core; each host references its native assets: `HarfBuzzSharp.NativeAssets.macOS`, `.iOS`, `.Android` and
  `.WebAssembly`.
- **Web:** `libHarfBuzzSharp.a` (the emscripten 6.0.2 build for net11) links into `dotnet.native.wasm` through the
  package's own `NativeFileReference` targets, exactly like `libSkiaSharp.a` (`WasmBuildNative`). Checked: the published
  sample's pinvoke table has the hb_ entries, and the gallery's Text shaping page renders with ligatures in the browser.
- **macOS:** the macOS SDK re-identifies every bundled dylib (`install_name_tool -id @executable_path/../../...`) and
  `libHarfBuzzSharp.dylib` 15.0.0.100 has too little header padding for that name, so the macOS host's
  `buildTransitive/Platform.Maui.Skia.MacOS.targets` (in `src/Platform.Maui.Skia`) leaves it out of re-identification
  (it keeps `@rpath/...`; .NET loads it by path).
- The HarfBuzz face reads tables from the `SKTypeface` on demand (`hb_face_create_for_tables` through a table callback),
  so only the tables shaping needs are copied, not whole system fonts (Apple Color Emoji is ~180 MB).

## On-screen keyboard, return keys and AutoFill

The same in the Skia, Impeller and Maui.Graphics backends (each host gets it from the field's text input state):

- **Keyboard kind:** Email, Url, Telephone and Numeric become the platform's keyboard on iOS (`UIKeyboardType`),
  Android (`InputType`) and the web (`inputmode`).
- **Capitalization and corrections:** `SkiaTextInputTraits` decides them once for every host, as MAUI does natively:
  the word keyboards (Default, Chat, Text) capitalize sentences and suggest, the others neither; a custom keyboard
  (`Keyboard.Create(KeyboardFlags...)`) capitalizes characters, words or sentences and suggests or spell checks only as
  its flags say; `IsTextPredictionEnabled` / `IsSpellCheckEnabled` turn suggestions and spell checking off, and a
  password gets none. iOS maps them to `UITextAutocapitalizationType` and friends, Android to the `InputType` cap
  flags and `TextFlagNoSuggestions`, the web to the textarea's `autocapitalize`, `autocorrect` and `spellcheck`. On
  the web the textarea also holds the text before the caret (up to 200 characters), so the keyboard can see where a
  sentence starts and offer corrections; its edits (a replaced word, a deleted one) reach the field as Backspaces and
  typed text.
- **Return key:** Entry's `ReturnType` (Go, Next, Search, Send, Done) becomes iOS's `UIReturnKeyType`, Android's
  `ImeAction` and the web's `enterKeyHint`; a SearchBar's is Search unless set. Return in a single-line field raises
  `Completed` (and so runs `ReturnCommand`); on a Next field it then focuses the next text field in Tab order, as MAUI's
  Entry does on the native platforms. After the last one focus stays, and touch keyboards close as for Done.
- **Password AutoFill:** the root tells a login form's fields apart by the fields around them (`SkiaTextContentKind`:
  the single-line field just before a password field is its username, two password fields in a row are a new password
  and its confirmation). On the web the focused field types into a hidden `<input autocomplete=username>` or
  `<input type=password autocomplete=current-password|new-password>` in a `<form>` (other fields keep the hidden
  `<textarea>`), so the browser's AutoFill and password managers offer saved logins; filling the form fills both
  fields (`SkiaRoot.OnAutofill`). On iOS UIKit offers AutoFill only to its own text fields, so a login form's focused
  field takes the keyboard with two hidden `UITextField`s (`IosLoginFields`: username and password, `textContentType`
  set, clear text, touches pass through) instead of the key input view: their typing, Backspace, Return and hardware
  keys go to the drawn field, and a whole value put in one of them is a fill. Ordinary fields keep the key input view
  (marked text, selection, the edit menu). Checked on the simulator for all three backends:
  `tests/skia-ios-uitests/UITests/AutofillTests.swift` (`TEST_RUNNER_AUTOFILL_APP=org.shiny.impeller.sample` or
  `org.shiny.mauigraphics.sample` runs it against the other galleries).
- **Keyboard over the field (web):** the on-screen keyboard shrinks the visual viewport, not the page. While a field is
  edited the page reports how much of the canvas it covers, the scene lays out above it and the field scrolls into
  view (as on iOS); a pan the browser makes anyway is undone by moving the page back under the visual viewport.

Browser checks: `tests/browser/login-keyboard.mjs` (AutoFill inputs, fills, keyboard avoidance with a stand-in visual
viewport) and `tests/browser/return-keys.mjs` (the Controls page's sign-in form, also on the DOM backend).

## Fallback fonts on the web (emoji, CJK, other scripts)

The browser host has no system fonts in Skia: only the bundled Open Sans (Latin, Greek, Cyrillic). Everything else is
drawn by the browser on a 2D canvas (`rasterizeText` in `maui-skia-web.js`) and placed as an image. Two changes:

- Host-drawn graphemes next to each other in one word are now drawn as **one picture**, so the browser shapes them
  together: Arabic letters join (they were drawn as isolated forms before), Indic clusters form. Such a word is one
  cluster; caret positions inside it are spread evenly. Mixed-direction ordering still comes from our bidi.
- These pictures are cached by text and style in `SkiaFonts` (unbounded today, per word: fine for UI text, worth an
  LRU for large documents).

Bundling fonts instead would give real glyphs (selectable colors, crisp at any zoom, exact metrics), at a size cost:
Noto Sans Arabic ~ 200 KB, Noto Sans Hebrew ~ 40 KB, Noto Sans Devanagari ~ 250 KB, Noto Sans Thai ~ 40 KB, Noto Sans CJK
(one language) ~ 16 MB (subset ~ 4-8 MB), Noto Color Emoji ~ 10 MB (COLRv1 ~ 4 MB). Recommendation: keep the browser
fallback as the default; let apps opt into script fonts with `MauiFont` (they register as fallbacks, and the emoji or
script typeface is then picked up by the same per-grapheme fallback), and never bundle CJK or emoji in the package.
Nothing was added to the package.

## Performance

Measured on an M-series Mac (CoreCLR, Debug, tests project):

- A 13,000-character wrapped paragraph with Hebrew and Arabic words (214 lines): about 14 ms per layout with a warm
  shaping cache, against 10 ms for the previous unshaped layout; first layout (cold cache) about 60-90 ms.
- A short label ("Button label 3"): about 15 µs per layout (10 µs before).
- Drawing a laid-out layout reuses each run's text blob (CPU raster of the 214 lines: ~1.3 ms).
- The shaping cache is keyed by typeface, direction, script and word text (alternate lookup on spans: no string is
  allocated on a hit), up to 4,096 words per key; results are unhinted and in ems, so every size shares them.
- Bidi on the 13k paragraph: ~1.5 ms. Plain left-to-right text skips it.

Labels and buttons already cache layouts per width (`TextLayoutCache`), so shaping runs when text, style or width
changes, not per frame.

## Tests

`tests/Platform.Maui.Skia.Tests` (xunit, `net11.0`, runs on the host with the desktop native assets; `Text/`):

- Shaping: the fi ligature in Open Sans is one glyph (and "office" has fewer glyphs than letters), caret stops inside a
  ligature, kerning narrows "AV" in a system font that kerns, Arabic beh-beh-beh shapes to three joined forms that differ
  from the isolated letter, an Arabic word is one right-to-left run, a Devanagari conjunct isn't broken by wrapping,
  shaping is cached.
- Bidi: reordering of "abc אבג def", first-strong right-to-left paragraphs, numbers in Hebrew, bracket pairs (N0),
  FlowDirection right to left, layout runs in visual order, caret positions across a direction boundary, visual arrow
  movement and hit testing, discontiguous selection, and the full UCD conformance file when present.
- Editing: grapheme boundaries of a ZWJ family, Backspace and Delete remove the whole emoji sequence through the text
  box, e + combining acute deletes together, arrows walk visually through Hebrew in the text box.
- Platform metrics (`PlatformMetricsTests`): 'trak' parsing and interpolation, tracking added per glyph, optical size
  following the font size (with a system variable font, where the host has one), LineHeight space split or above,
  `FontSizeScaler`, and TextTransform on labels, spans and buttons.
- A snapshot sheet (`TextSnapshotTests`, set `TEXT_SNAPSHOT_DIR` to keep the PNG): Latin ligatures, Arabic, Hebrew mixed
  with English, Devanagari, Thai, emoji and CJK, a right-to-left paragraph, a two-piece selection and every caret stop.

The gallery has a **Text shaping** page (`samples/SampleGallery/Pages/Gallery/TextShapingPage.cs`):
`SKIA_PAGE="Text shaping"` on the macOS head.

## Not done / next

- Explicit embeddings work, but isolates across spans and per-span direction overrides aren't exposed (MAUI has no API).
- Start alignment follows FlowDirection, not the resolved paragraph direction (a Hebrew label in a left-to-right app is
  left aligned, as with MAUI's explicit alignment on the platforms).
- A word broken across lines keeps its shaping (glyphs are sliced at cluster boundaries, not reshaped); Arabic joining
  across a mid-word break is therefore kept rather than cut.
- No font features API (`font-feature-settings`), no variable-font axes beyond the automatic optical size, no vertical
  text, no justification.
- Caret affinity: at a direction boundary the caret has one place per index (no upstream/downstream affinity), so after
  some arrow steps the caret can sit at the visually other end of a run boundary than where it arrived from.
- The browser fallback pictures: an LRU for the raster cache, and optional script fonts as described above.

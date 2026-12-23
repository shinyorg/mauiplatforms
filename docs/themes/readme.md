# Platform.Maui.Themes (preview)

Full themes for any .NET MAUI app, switched while the app runs: colors for light and dark, a type ramp and fonts,
shapes, and implicit styles for every stock control. They are ordinary MAUI styles, so they work on every backend:
native .NET MAUI, Platform.Maui.Web, and the drawn backends (Skia, Impeller, Microsoft.Maui.Graphics), where a bridge
also redraws the controls themselves in the theme's shapes.

| Theme | Id | What it looks like |
|---|---|---|
| Cupertino | `cupertino` | Apple's iOS: system blue, grouped backgrounds, the Dynamic Type ramp, a green UISwitch, San Francisco |
| Material 3 | `material` | Google's Material You baseline (#6750A4): tonal surfaces, pill buttons, filled text fields, Roboto |
| Fluent 2 | `fluent` | Microsoft's Windows 11 (WinUI 3): the Windows accent, 4 px corners, 32 px controls, Segoe UI Variable |
| Adwaita | `adwaita` | GNOME's libadwaita: GNOME blue, flat rounded controls on tinted fills, cards with hairlines, Adwaita Sans |
| macOS | `macos` | AppKit: the desktop Apple look, a 13 pt body, small push buttons, an accent-blue NSSwitch |
| High Contrast | `high-contrast` | Black on white with a deep blue accent, white on black with yellow; 2 px edges, larger text, 44 px targets |

Released with `themes-vX.Y.Z` tags (first: 0.1.0-beta). A bridge needs its backend's package at the version it was
released with or later.

| Package | What it is |
|---|---|
| `Platform.Maui.Themes` | The themes, styles and fonts: `UseMauiThemes()`, `MauiThemes.Apply(...)` |
| `Platform.Maui.Themes.Skia` | The Skia backend's bridge: `UseSkiaThemes()` |
| `Platform.Maui.Themes.Impeller` | The Impeller backend's bridge: `UseImpellerThemes()` |
| `Platform.Maui.Themes.Graphics` | The Microsoft.Maui.Graphics backend's bridge: `UseGraphicsThemes()` |
| `Platform.Maui.Themes.Web` | Platform.Maui.Web's bridge: `UseWebThemes()`, for fields in the theme's frames |

## Getting started

Register the fonts, then apply a theme where the app is created:

```csharp
// MauiProgram: native MAUI and Platform.Maui.Web
builder.UseMauiApp<App>().UseMauiThemes();
// a drawn backend: its bridge instead (it loads the fonts into the backend)
builder.UseMauiAppSkiaMacOS(_ => new App()).UseSkiaThemes();

// App
public App()
{
    MauiThemes.Apply(MauiThemes.Material, this);
}
```

Switch at any time, from any page: `MauiThemes.Apply(MauiThemes.Fluent)`. `MauiThemes.Apply(null)` takes the theme away.
Light and dark follow `Application.UserAppTheme` (or the system) by themselves. `MauiThemes.All` lists the themes for a
picker, `MauiThemes.Find(id)` finds a saved choice, and `MauiThemes.Changed` says when the theme (or light/dark) changed.

## What a theme styles

Implicit styles cover ContentPage, NavigationPage, TabbedPage, Shell, Label, Button, Entry, Editor, SearchBar, Picker,
DatePicker, TimePicker, RadioButton, CheckBox, Switch, Slider, ProgressBar, ActivityIndicator, RefreshView and
IndicatorView. Style classes pick the common variants:

| Control | StyleClass |
|---|---|
| Label | `Display`, `Headline`, `Title`, `Subtitle`, `Body`, `Caption` (the type ramp); `Secondary`, `Accent`, `Error`, `Success`, `Warning` (colors) |
| Button | `Filled` (the default), `Tonal`, `Outlined`, `Text`, `Destructive` |
| Border | `Card`, `Outlined` |
| BoxView | `Divider` |

```xml
<Border StyleClass="Card">
    <VerticalStackLayout Spacing="8">
        <Label Text="Sign in" StyleClass="Title" />
        <Entry Placeholder="Email" />
        <Button Text="Continue" />
        <Button Text="Create an account" StyleClass="Text" />
    </VerticalStackLayout>
</Border>
```

The colors are dynamic resources an app can use too (they follow light/dark and theme changes), each with a brush:
`{DynamicResource Theme.Primary}`, `Theme.OnSurface`, `Theme.SurfaceContainer`, `Theme.Outline`, ...
(`ThemeKeys` lists them; `Theme.Primary.Brush` is the brush). So are the fonts and sizes: `Theme.FontFamily`,
`Theme.FontSize.Title`, `Theme.Radius.Card`, ...

Styles an app sets itself (on a view, a page, or directly in `Application.Resources`) win over the theme's: the theme
sits in the application's merged dictionaries.

## On each backend

- **Native .NET MAUI**: colors, fonts, sizes, corner radii and padding. The controls keep the platform's shapes (a
  UISwitch stays a UISwitch on iOS, an Android switch on Android).
- **Platform.Maui.Web**: the same, and the theme writes the backend's CSS variables (`--maui-bg`, `--maui-accent`,
  ...), so the navigation bar, flyout, tab bar and dialogs it draws itself follow it. With `UseWebThemes()`
  (Platform.Maui.Themes.Web) in place of `UseMauiThemes()`, each Entry, Editor, SearchBar, Picker, DatePicker and
  TimePicker also takes the theme's field frame: Cupertino's rounded rect and gray search capsule, Material's outlined
  fields, Fluent's text boxes, Adwaita's filled entries, with the theme's hover and focus edges. A Picker draws its
  chevron in the theme's colors, and the browser's own pop-ups (a select's list, the date and time pickers) follow
  the theme's light or dark scheme and accent.
- **Skia, Impeller and Microsoft.Maui.Graphics**: all of the above, and the drawn controls take the theme's shapes
  everywhere: Cupertino draws UIKit's round check box, UISwitch and rounded-rect fields; Material 3 its filled text
  fields and capsule search bar; Fluent WinUI's 40 x 20 toggle and 4 px text boxes; Adwaita GTK's pill switch and
  filled entries; macOS NSSwitch, 14 px check boxes and pop-up buttons; High Contrast 2 px edges. Under the system's
  increased-contrast setting a theme's edges and secondary text turn to the text color.

Text and picker fields carry their theme in their style (`ThemeField.Theme`, set by the theme's implicit Entry,
Editor, SearchBar, Picker, DatePicker and TimePicker styles), so the bridges draw them in that theme wherever its
styles apply: across the app with `MauiThemes.Apply`, or in one part of it, with `ThemeStyles.Create(theme, dark)`
merged into a view's resources. On the drawn backends a picker's drop-down list, calendar and clock open in its theme
too.

## Fonts

San Francisco and Segoe UI can't be redistributed, so the Apple themes use the platform's font on Apple platforms and
the Fluent theme on Windows; elsewhere they use Inter. Material uses Roboto everywhere and Adwaita uses Inter (Adwaita
Sans is based on it). Both are embedded (SIL OFL 1.1, subset to Latin, Greek and Cyrillic) and registered by
`UseMauiThemes()` (or a drawn backend's bridge) under `ThemeFonts.Inter`, `ThemeFonts.InterSemiBold`,
`ThemeFonts.Roboto` and `ThemeFonts.RobotoMedium`.

The OFL asks every copy of the fonts to carry their copyright notice and license, so the package ships the texts with
your app: `licenses/Inter-OFL.txt` and `licenses/Roboto-OFL.txt` land in the build and publish output, and a browser
app (Platform.Maui.Web, or a drawn backend's web head) serves them from its site, next to `index.html`. They are also
embedded next to the fonts in `Platform.Maui.Themes.dll`. Set `MauiThemesFontLicenses` to `false` in the project if you
ship the texts some other way.

## Your own theme

Pick a built-in theme to start from and say what changes; light, dark and increased-contrast colors follow.

```csharp
public static MauiTheme Contoso { get; } = MauiThemes.Register(MauiThemes.Create(new ThemeOptions
{
    Id = "contoso",
    Name = "Contoso",
    BasedOn = MauiThemes.Fluent,          // shapes, type ramp, neutral colors, control look (default Material)
    Primary = Color.FromArgb("#006A6A"),  // the brand color
    SurfaceTint = 0.06,                   // a little of it in the backgrounds
    FontFamily = "Inter",                 // an alias registered with ConfigureFonts
    CornerRadius = 10,
}));

MauiThemes.Apply(Contoso);
```

| Option | What it changes |
|---|---|
| `Id`, `Name`, `Description` | How the theme is saved (`MauiThemes.Find(id)`) and shown |
| `BasedOn` | The theme it starts from: shapes, type ramp, neutrals, the drawn backends' control look |
| `Primary` | Buttons, links, switches, focus edges, the selected tab; dark mode gets a lighter tone, both get tonal containers and readable text |
| `Secondary`, `Error` | The other accents, derived the same way |
| `SurfaceTint` | 0 to 1 of the brand color in backgrounds and surfaces (0.04 to 0.1 is a tint) |
| `FontFamily`, `EmphasisFontFamily`, `FontScale` | The font, a heavier one for titles and buttons, the size of the whole ramp |
| `CornerRadius` | Buttons, fields, menus and dialogs; cards get 1.5 times it; a capsule search field stays one |
| `Look` | The drawn backends' controls: `ThemeLook.Drawn`, `Material` or `Cupertino` |
| `Palette` | `(palette, dark) => palette with { ... }`: the last word on any color role |

The brand color is kept as given where it can be, and moved only as far as needed to stay legible: 3:1 against the
background, 4.5:1 for the text on it. Wherever the base used its own accent (the selected tab, the switch, the check
box) the new one takes over; colors the base chose apart from it (Cupertino's green UISwitch) stay.

`MauiThemes.Register` lists the theme in `MauiThemes.All` and `Find`, so theme pickers offer it.

### Checking contrast

```csharp
[Fact]
public void ContosoIsLegible() => Assert.Empty(ThemeContrast.Check(Contoso, comparedTo: MauiThemes.Fluent));
```

`ThemeContrast.Check` lists each pair of colors below WCAG 2.2 (4.5:1 for text, 3:1 for accents and control edges),
such as `light: OnPrimary on Primary is 4.02:1, needs 4.5:1`. Material 3, Fluent 2 and High Contrast meet all of them.
Cupertino, macOS and Adwaita keep their platforms' own colors, some of which don't (white on Apple's systemBlue is
4.02:1, their hairline edges are faint by design), so check a theme built on one of them against it: `comparedTo`
reports only what your theme made worse. `ThemeColors` (`Contrast`, `Mix`, `OnColor`, `EnsureContrast`) helps with
palettes of your own.

### Everything else

A theme is a record, so after `Create` (or from any built-in) change anything with `with`, or build one from scratch
with `new MauiTheme { ... }`. `ThemePalette` holds the color roles, `ThemeTypography` the fonts and ramp, `ThemeShape`
the radii and sizes, and `ThemeControls` the drawn backends' control look (a built-in look, `ThemeLook.Drawn`,
`Material` or `Cupertino`, and what the theme changes on it, field frames included).

The agent skill's `skills/shiny-maui-platforms/reference/themes.md` has the same recipe for coding agents.

## In the samples

The gallery (`samples/SampleGallery`, in every head: web, Skia, Impeller, Maui.Graphics) has a Themes page and a theme
picker in the menu's footer; the choice is kept in Preferences. `?maui-gallery-theme=<id>` picks one from the URL on the
web heads. `samples/SampleSingle` (native Mac Catalyst and the browser) starts in Cupertino and switches from a picker
on its page.

# Platform.Maui.Themes (preview)

Full themes for any .NET MAUI app, switched while the app runs: colors for light and dark, a type ramp and fonts,
shapes, and implicit styles for every stock control. They are ordinary MAUI styles, so they work on every backend:
native .NET MAUI, Platform.Maui.Web, and the drawn backends (Skia, Impeller, Microsoft.Maui.Graphics), where a bridge
also redraws the controls themselves in the theme's shapes.

| Theme | Id | What it looks like |
|---|---|---|
| Cupertino | `cupertino` | Apple's iOS: system blue, grouped backgrounds, the Dynamic Type ramp, a green UISwitch, San Francisco |
| Material 3 | `material` | Google's Material You baseline (#6750A4): tonal surfaces, pill buttons, outlined fields, Roboto |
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

- **Native .NET MAUI and Platform.Maui.Web**: colors, fonts, sizes, corner radii and padding. The controls keep the
  platform's shapes (a UISwitch stays a UISwitch on iOS, an Android switch on Android). On the web, the theme also
  writes Platform.Maui.Web's CSS variables (`--maui-bg`, `--maui-accent`, ...), so the navigation bar, flyout, tab
  bar and dialogs the backend draws itself follow it.
- **Skia, Impeller and Microsoft.Maui.Graphics**: all of the above, and the drawn controls take the theme's shapes
  everywhere: Cupertino draws UIKit's round check box, UISwitch and rounded-rect fields; Material 3 its outlined text
  fields and capsule search bar; Fluent WinUI's 40 x 20 toggle and 4 px text boxes; Adwaita GTK's pill switch and
  filled entries; macOS NSSwitch, 14 px check boxes and pop-up buttons; High Contrast 2 px edges. Under the system's
  increased-contrast setting a theme's edges and secondary text turn to the text color.

## Fonts

San Francisco and Segoe UI can't be redistributed, so the Apple themes use the platform's font on Apple platforms and
the Fluent theme on Windows; elsewhere they use Inter. Material uses Roboto everywhere and Adwaita uses Inter (Adwaita
Sans is based on it). Both are embedded (SIL OFL 1.1, subset to Latin, Greek and Cyrillic) and registered by
`UseMauiThemes()` (or a drawn backend's bridge) under `ThemeFonts.Inter`, `ThemeFonts.InterSemiBold`,
`ThemeFonts.Roboto` and `ThemeFonts.RobotoMedium`.

## Your own theme

A theme is a record: change a built-in one with `with`, or build one from scratch.

```csharp
var brand = MauiThemes.Material with
{
    Id = "brand",
    Name = "Brand",
    Light = MauiThemes.Material.Light with
    {
        Palette = MauiThemes.Material.Light.Palette with { Primary = Color.FromArgb("#006A6A"), PrimaryContainer = Color.FromArgb("#9CF1F0") },
    },
};
MauiThemes.Apply(brand);
```

`ThemePalette` holds the color roles, `ThemeTypography` the fonts and ramp, `ThemeShape` the radii and sizes, and
`ThemeControls` the drawn backends' control look (a built-in look, `ThemeLook.Drawn`, `Material` or `Cupertino`, and
what the theme changes on it).

## In the samples

The gallery (`samples/SampleGallery`, in every head: web, Skia, Impeller, Maui.Graphics) has a Themes page and a theme
picker in the menu's footer; the choice is kept in Preferences. `?maui-gallery-theme=<id>` picks one from the URL on the
web heads. `samples/SampleSingle` (native Mac Catalyst and the browser) starts in Cupertino and switches from a picker
on its page.

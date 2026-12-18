# Platform.Maui.Themes: using and making themes

Full themes for any .NET MAUI app (native, Platform.Maui.Web, Skia, Impeller, Maui.Graphics): light and dark colors, a
type ramp and fonts, shapes, implicit styles for every stock control and style classes, switched at runtime.
Docs: `docs/themes/readme.md`.

## Set up

| Head | Package | Registration (instead of `UseMauiThemes()`) |
|---|---|---|
| Native MAUI (iOS, Android, Mac Catalyst, Windows) | `Platform.Maui.Themes` | `builder.UseMauiThemes()` |
| Platform.Maui.Web (DOM) | `Platform.Maui.Themes.Web` | `builder.UseWebThemes()` (fields in the theme's frames) |
| Skia | `Platform.Maui.Themes.Skia` | `builder.UseSkiaThemes()` |
| Impeller | `Platform.Maui.Themes.Impeller` | `builder.UseImpellerThemes()` |
| Maui.Graphics | `Platform.Maui.Themes.Graphics` | `builder.UseGraphicsThemes()` |

```csharp
// App constructor (on the UI thread): the starting theme. Later, from a picker: MauiThemes.Apply(theme).
MauiThemes.Apply(MauiThemes.Material, this);
MauiThemes.Apply(null);                       // back to the app's own styles
```

Built-in: `MauiThemes.Cupertino`, `Material`, `Fluent`, `Adwaita`, `MacOS`, `HighContrast`. `MauiThemes.All` lists them
(and registered ones) for a picker; `MauiThemes.Find(id)` restores a saved choice.

One part of the app only: `view.Resources.MergedDictionaries.Add(ThemeStyles.Create(theme, dark))` (clear the old one
first; re-create on `Application.RequestedThemeChanged`).

## Make a theme: `MauiThemes.Create`

Start here. Give a base theme and only what changes; light, dark and increased-contrast variants are derived.

```csharp
public static class ContosoTheme
{
    public static MauiTheme Instance { get; } = MauiThemes.Register(MauiThemes.Create(new ThemeOptions
    {
        Id = "contoso",                         // stable, lower case: saved choices find it
        Name = "Contoso",                       // what a picker shows
        Description = "Contoso's teal, rounded controls, Inter.",
        BasedOn = MauiThemes.Fluent,            // shapes, type ramp, neutrals, control look (default Material)
        Primary = Color.FromArgb("#006A6A"),    // brand color: buttons, links, switches, focus, selected tab
        Secondary = Color.FromArgb("#4A6363"),  // optional
        Error = Color.FromArgb("#BA1A1A"),      // optional
        SurfaceTint = 0.06,                     // optional: 0 to 1 of the brand mixed into backgrounds (0.04 to 0.1)
        FontFamily = "Inter",                   // optional: an alias registered with ConfigureFonts ("" = platform font)
        EmphasisFontFamily = "InterSemiBold",   // optional: titles and buttons
        FontScale = 1.0,                        // optional: scales the whole type ramp
        CornerRadius = 10,                      // optional: buttons, fields, menus; cards get 1.5x; capsules stay
        Look = ThemeLook.Drawn,                 // optional: drawn backends' controls (Drawn, Material, Cupertino)
        Palette = (p, dark) => p with { Warning = dark ? Colors.Gold : Colors.DarkOrange }, // optional: any other role
    }));
}
```

What it derives:
- `Primary` is kept as given in light mode, a lighter tone in dark mode, and nudged only as far as needed to reach 3:1
  on the background with 4.5:1 text on it (`OnPrimary`, white or near-black). Same for `Secondary` and `Error`.
- `PrimaryContainer`/`OnPrimaryContainer` (tonal buttons, selections) for both variants.
- Wherever the base used its own accent (selected tab, switch, slider thumb, spinner, check box) the new one; colors the
  base chose apart from its accent stay (Cupertino's green UISwitch).
- After `SurfaceTint`, text and edges keep the contrast they had.
- Increased-contrast variants are re-derived from the new colors.

Choosing `BasedOn`: `Material` (Android look, Roboto, M3 filled text fields), `Fluent` (Windows look, compact, Segoe UI),
`Cupertino` (iOS controls, SF), `MacOS` (desktop Apple, small controls), `Adwaita` (GNOME, filled entries),
`HighContrast` (accessibility). Material, Fluent and High Contrast meet WCAG contrast everywhere; the Apple and GNOME
themes keep their platforms' colors, some of which don't.

## Check it

```csharp
[Fact]
public void ContosoIsLegible()
    => Assert.Empty(ThemeContrast.Check(ContosoTheme.Instance, comparedTo: MauiThemes.Fluent));
```

`ThemeContrast.Check(theme)` lists every pair below WCAG 2.2 (4.5:1 text, 3:1 accents and edges) as
`ThemeContrastIssue` ("light: OnPrimary on Primary is 4.02:1, needs 4.5:1"). With `comparedTo` it leaves out what the
base theme already falls short on, so a theme built on Cupertino, MacOS or Adwaita can be held to "no worse".
`ThemeColors.Contrast`, `Mix`, `OnColor`, `EnsureContrast` and `Luminance` are there for palettes of your own.

## Full control

A theme is a record (`MauiTheme` = `Light`/`Dark` `ThemeVariant(ThemePalette, ThemeControls)` + `ThemeTypography` +
`ThemeShape`); after `Create`, change anything with `with`, or write `new MauiTheme { ... }` from scratch (every
`ThemePalette` role is required then). Roles: `Background`, `Surface`, `SurfaceContainer` (cards), `SurfaceVariant`
(tracks, tonal fills), `OnSurface`, `OnSurfaceVariant` (secondary text), `Outline` (field and control edges),
`OutlineVariant` (dividers), `Primary`/`OnPrimary`, `PrimaryContainer`/`OnPrimaryContainer`, `Secondary`/`OnSecondary`,
`Error`/`OnError`, `Success`, `Warning`, `Scrim`; optional `NavigationBar`, `OnNavigationBar`, `TabBar`,
`TabBarSelected`, `TabBarUnselected`, `SwitchOn`, `SwitchThumb`, `SliderThumb`, `ActivityIndicator` (null = derived).
`ThemeControls` holds the drawn backends' control look (`BaseLook`, check box, switch and field frame shapes:
`EntryFrame`, `EditorFrame`, `SearchBarFrame`, `PickerFrame` as `ThemeFieldFrame` with `Kind` Outline, RoundedRect,
Underline, Filled or None).

## Rules

- Don't put implicit styles for the stock controls in the app's own resources as well: they win over the theme's.
- Register custom fonts with `ConfigureFonts` before using their alias in a theme.
- Call `MauiThemes.Apply` on the UI thread; it swaps the old theme out before the new one goes in.
- No reflection: the drawn backends forbid it, and themes are plain records and styles.

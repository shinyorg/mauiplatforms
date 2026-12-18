using Microsoft.Maui.Graphics;
using static Platform.Maui.Themes.ThemeColors;

namespace Platform.Maui.Themes;

/// <summary>Builds a theme from <see cref="ThemeOptions"/> (<see cref="MauiThemes.Create"/>).</summary>
static class ThemeBuilder
{
	public static MauiTheme Create(ThemeOptions options)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(options.Id);
		ArgumentException.ThrowIfNullOrWhiteSpace(options.Name);
		var source = options.BasedOn ?? MauiThemes.Material;
		return source with
		{
			Id = options.Id,
			Name = options.Name,
			Description = options.Description,
			Light = Variant(source.Light, options, dark: false),
			Dark = Variant(source.Dark, options, dark: true),
			// The base's own increased-contrast variants hold its old accent: derive them from the new colors instead.
			HighContrastLight = null,
			HighContrastDark = null,
			Typography = Typography(source.Typography, options),
			Shape = Shape(source.Shape, options.CornerRadius),
		};
	}

	static ThemeVariant Variant(ThemeVariant source, ThemeOptions options, bool dark)
	{
		var old = source.Palette;
		var palette = old;
		// The tint first, so the accents are checked against the backgrounds they end up on.
		if (options.SurfaceTint > 0)
			palette = Tinted(palette, options.Primary is { } tint ? Tone(tint, dark) : palette.Primary, options.SurfaceTint);
		if (options.Primary is { } primary)
			palette = WithPrimary(palette, Legible(Tone(primary, dark), palette.Background, dark), dark);
		if (options.Secondary is { } secondary)
		{
			var tone = Legible(Tone(secondary, dark), palette.Background, dark);
			palette = palette with { Secondary = tone, OnSecondary = OnColor(tone) };
		}
		if (options.Error is { } error)
		{
			var tone = Legible(Tone(error, dark), palette.Background, dark);
			palette = palette with { Error = tone, OnError = OnColor(tone) };
		}
		if (options.Palette is { } custom)
			palette = custom(palette, dark);

		return new ThemeVariant(palette, Controls(source.Controls, old, palette, options));
	}

	// The color as given in light mode, a lighter tone of it in dark mode.
	static Color Tone(Color color, bool dark)
		=> dark && Luminance(color) < 0.35 ? Mix(color, Colors.White, 0.35) : color;

	// An accent moved only as far as it must be: 3:1 against the background (an accent, a focus edge), and a text color
	// (white or near-black) that reads on it at 4.5:1. Darker in light mode, lighter in dark mode.
	static Color Legible(Color color, Color background, bool dark)
	{
		var toward = dark ? Colors.White : Colors.Black;
		var result = color;
		for (var step = 1; step <= 40 && !IsLegible(result, background); step++)
			result = Mix(color, toward, step / 40.0);
		return result;
	}

	static bool IsLegible(Color accent, Color background)
		=> Contrast(accent, background) >= 3 && Contrast(OnColor(accent), accent) >= 4.5;

	static ThemePalette WithPrimary(ThemePalette p, Color primary, bool dark)
	{
		var container = dark ? Mix(primary, Colors.Black, 0.6) : Mix(primary, Colors.White, 0.82);
		var onContainer = EnsureContrast(dark ? Mix(primary, Colors.White, 0.75) : Mix(primary, Colors.Black, 0.6), container, 4.5);
		var old = p.Primary;
		return p with
		{
			Primary = primary,
			OnPrimary = OnColor(primary),
			PrimaryContainer = container,
			OnPrimaryContainer = onContainer,
			// Roles the base set to its own accent follow the new one; those it chose apart from it (Cupertino's
			// green switch, its gray spinner) stay.
			TabBarSelected = Follow(p.TabBarSelected, old),
			SwitchOn = Follow(p.SwitchOn, old),
			SliderThumb = Follow(p.SliderThumb, old),
			ActivityIndicator = Follow(p.ActivityIndicator, old),
			NavigationBar = SameAs(p.NavigationBar, old) ? primary : p.NavigationBar,
			OnNavigationBar = SameAs(p.NavigationBar, old) ? OnColor(primary) : p.OnNavigationBar,
		};
	}

	static Color? Follow(Color? role, Color oldAccent) => SameAs(role, oldAccent) ? null : role;

	static bool SameAs(Color? a, Color b) => a is not null && a.ToArgbHex(true) == b.ToArgbHex(true);

	static ThemePalette Tinted(ThemePalette p, Color tint, double amount)
	{
		var t = Math.Clamp(amount, 0, 1);
		var tinted = p with
		{
			Background = Mix(p.Background, tint, t),
			Surface = Mix(p.Surface, tint, t),
			SurfaceContainer = Mix(p.SurfaceContainer, tint, t * 1.5),
			SurfaceVariant = Mix(p.SurfaceVariant, tint, t * 2),
			NavigationBar = p.NavigationBar is { } bar ? Mix(bar, tint, t) : null,
			TabBar = p.TabBar is { } tabs ? Mix(tabs, tint, t) : null,
		};
		// Text and edges keep the contrast they had on the untinted surfaces.
		return tinted with
		{
			OnSurface = Keep(p.OnSurface, p.Background, tinted.Background, tinted.SurfaceContainer),
			OnSurfaceVariant = Keep(p.OnSurfaceVariant, p.Surface, tinted.Surface, tinted.Surface),
			Outline = Keep(p.Outline, p.Surface, tinted.Surface, tinted.Surface),
			OutlineVariant = Keep(p.OutlineVariant, p.Surface, tinted.Surface, tinted.Surface),
		};
	}

	// A color as legible on the tinted surfaces (the lighter or darker of two) as it was on the old one.
	static Color Keep(Color color, Color oldSurface, Color surface, Color otherSurface)
	{
		var ratio = Contrast(color, oldSurface);
		var worst = Contrast(color, surface) <= Contrast(color, otherSurface) ? surface : otherSurface;
		return EnsureContrast(color, worst, ratio);
	}

	static ThemeControls Controls(ThemeControls c, ThemePalette old, ThemePalette palette, ThemeOptions options)
	{
		var radius = options.CornerRadius;
		return c with
		{
			BaseLook = options.Look ?? c.BaseLook,
			CheckBoxColor = Follow(c.CheckBoxColor, old.Primary),
			SwitchOnColor = Follow(c.SwitchOnColor, old.Primary),
			EntryFrame = Frame(c.EntryFrame, radius),
			EditorFrame = Frame(c.EditorFrame, radius),
			SearchBarFrame = Frame(c.SearchBarFrame, radius),
			PickerFrame = Frame(c.PickerFrame, radius),
		};
	}

	// A field takes the new radius; a capsule (a radius past half its height) stays one, an underline has none.
	static ThemeFieldFrame? Frame(ThemeFieldFrame? frame, float? radius)
		=> frame is null || radius is not { } r || frame.Kind == ThemeFieldFrameKind.Underline || frame.CornerRadius >= 16
			? frame
			: frame with { CornerRadius = r };

	static ThemeTypography Typography(ThemeTypography type, ThemeOptions options)
	{
		var scale = options.FontScale > 0 ? options.FontScale : 1;
		ThemeFont Scaled(ThemeFont font) => font with { Size = Math.Round(font.Size * scale, 1) };
		var family = options.FontFamily ?? type.FontFamily;
		var emphasis = options.EmphasisFontFamily ?? (options.FontFamily is null ? type.EmphasisFontFamily : family);
		return type with
		{
			FontFamily = family,
			EmphasisFontFamily = emphasis,
			Display = Scaled(type.Display),
			Headline = Scaled(type.Headline),
			Title = Scaled(type.Title),
			Subtitle = Scaled(type.Subtitle),
			Body = Scaled(type.Body),
			Caption = Scaled(type.Caption),
			Button = Scaled(type.Button),
		};
	}

	static ThemeShape Shape(ThemeShape shape, float? radius)
		=> radius is not { } r
			? shape
			: shape with { ButtonRadius = (int)Math.Round(r), CardRadius = r * 1.5, ControlRadius = r };
}

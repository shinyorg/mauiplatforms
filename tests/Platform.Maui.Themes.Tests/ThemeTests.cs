using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Platform.Maui.Themes;
using Platform.Maui.Themes.Drawn;

namespace Platform.Maui.Themes.Tests;

public class ThemeTests
{
	public static TheoryData<string> ThemeIds => [.. MauiThemes.All.Select(t => t.Id)];

	[Fact]
	public void EveryThemeHasItsOwnId()
	{
		var ids = MauiThemes.All.Select(t => t.Id).ToList();
		Assert.Equal(6, ids.Count);
		Assert.Equal(ids.Count, ids.Distinct().Count());
	}

	[Theory]
	[MemberData(nameof(ThemeIds))]
	public void FindIgnoresCase(string id)
		=> Assert.Same(MauiThemes.Find(id), MauiThemes.Find(id.ToUpperInvariant()));

	[Fact]
	public void FindOfNothingIsNull()
	{
		Assert.Null(MauiThemes.Find(null));
		Assert.Null(MauiThemes.Find(""));
		Assert.Null(MauiThemes.Find("gallery"));
	}

	// Body text on the page and on cards must read (WCAG AA 4.5:1); button text, set large or bold, at least 3:1, as
	// must secondary text (Apple's secondaryLabel and GNOME's dim labels sit just above it). High Contrast: AAA (7:1).
	[Theory]
	[MemberData(nameof(ThemeIds))]
	public void TextReadsOnItsBackground(string id)
	{
		var theme = MauiThemes.Find(id)!;
		var strict = theme == MauiThemes.HighContrast;
		foreach (var dark in new[] { false, true })
		{
			var p = theme.Variant(dark).Palette;
			var where = $"{id} {(dark ? "dark" : "light")}";
			AssertContrast(p.OnSurface, p.Background, strict ? 7 : 4.5, where + " OnSurface/Background");
			AssertContrast(p.OnSurface, p.SurfaceContainer, strict ? 7 : 4.5, where + " OnSurface/SurfaceContainer");
			AssertContrast(p.OnSurfaceVariant, p.Background, strict ? 7 : 3, where + " OnSurfaceVariant/Background");
			AssertContrast(p.OnPrimary, p.Primary, strict ? 7 : 3, where + " OnPrimary/Primary");
			AssertContrast(p.OnPrimaryContainer, p.PrimaryContainer, strict ? 7 : 3, where + " OnPrimaryContainer/PrimaryContainer");
			AssertContrast(p.OnError, p.Error, 3, where + " OnError/Error");
		}
	}

	[Fact]
	public void StylesCoverTheStockControlsAndClasses()
	{
		var resources = ThemeStyles.Create(MauiThemes.Material, dark: false);
		// An implicit style's key is its target type's full name.
		foreach (var type in new[] { "ContentPage", "Label", "Button", "Entry", "Editor", "SearchBar", "Picker", "DatePicker", "TimePicker",
			"CheckBox", "Switch", "Slider", "Shell" })
			Assert.True(resources.ContainsKey("Microsoft.Maui.Controls." + type), $"no implicit style for {type}");

		Assert.Equal(MauiThemes.Material.Light.Palette.Primary, resources[ThemeKeys.Primary]);
		Assert.IsType<SolidColorBrush>(resources[ThemeKeys.Brush(ThemeKeys.Primary)]);
		Assert.Equal(ThemeFonts.Roboto, resources[ThemeKeys.FontFamily]);
	}

	[Fact]
	public void WritingAVariantSwapsTheColors()
	{
		var resources = ThemeStyles.Create(MauiThemes.Fluent, dark: false);
		ThemeStyles.WriteColors(resources, MauiThemes.Fluent.Dark.Palette);
		Assert.Equal(MauiThemes.Fluent.Dark.Palette.Background, resources[ThemeKeys.Background]);
	}

	[Fact]
	public void ARemovedThemeLeavesTheAppsOwnStylesElseEmptyOnes()
	{
		var removed = ThemeStyles.Create(MauiThemes.Cupertino, dark: false);
		var appButton = new Style(typeof(Button));
		var app = new ResourceDictionary { appButton };

		var reset = ThemeStyles.CreateReset(removed, app);

		Assert.Same(appButton, reset["Microsoft.Maui.Controls.Button"]);
		var label = Assert.IsType<Style>(reset["Microsoft.Maui.Controls.Label"]);
		Assert.Empty(label.Setters);
		// Class styles too, so StyleClass="Outlined" stops drawing the theme's outlined button.
		Assert.Contains(reset, pair => pair.Value is List<Style> styles && styles.Any(style => style is { Class: "Outlined", Setters.Count: 0 }));
		Assert.DoesNotContain(reset, pair => pair.Value is List<Style> styles && styles.Any(style => style.Setters.Count > 0));
		// Colors aren't styles: they stay out.
		Assert.False(reset.ContainsKey(ThemeKeys.Primary));
	}

	[Fact]
	public void TheEmbeddedFontsOpenAndSkiaReadsThem()
	{
		foreach (var (file, _) in ThemeFonts.All)
		{
			using var stream = ThemeFonts.Open(file);
			Assert.NotNull(stream);
			using var typeface = SkiaFonts.Load(stream!);
			Assert.NotNull(typeface);
		}
	}

	[Fact]
	public void CupertinoDrawsUIKitControls()
	{
		var theme = MauiThemes.Cupertino;
		var skia = DrawnThemeBridge.Build(theme, theme.Light, dark: false, highContrast: false);
		Assert.Equal(SkiaControlLook.iOS, skia.Controls.Look);
		Assert.Equal(SkiaCheckBoxShape.Circle, skia.Controls.CheckBoxShape);
		Assert.Equal(SkiaSwitchShape.Cupertino, skia.Controls.SwitchShape);
		Assert.Equal(SkiaFieldFrame.RoundedRect, skia.Controls.EntryFrame.Kind);
		Assert.Equal(17f, skia.FontSize);
	}

	[Fact]
	public void MaterialDrawsM3FilledFieldsAndACapsuleSearchBar()
	{
		var theme = MauiThemes.Material;
		var skia = DrawnThemeBridge.Build(theme, theme.Dark, dark: true, highContrast: false);
		Assert.Equal(SkiaFieldFrame.FilledUnderline, skia.Controls.EntryFrame.Kind);
		Assert.Equal(4f, skia.Controls.EntryFrame.CornerRadius);
		Assert.Equal(56, skia.Controls.EntryFrame.MinHeight);
		Assert.Equal(SkiaFieldFrame.Filled, skia.Controls.SearchBarFrame.Kind);
		Assert.Equal(SkiaSwitchShape.Material, skia.Controls.SwitchShape);
		Assert.Equal(ThemeFonts.Roboto, skia.FontFamily);
		Assert.Equal(Hex("#D0BCFF"), skia.Primary);
	}

	[Fact]
	public void FluentDrawsTheWinUIToggle()
	{
		var theme = MauiThemes.Fluent;
		var skia = DrawnThemeBridge.Build(theme, theme.Light, dark: false, highContrast: false);
		Assert.Equal(40f, skia.Controls.SwitchWidth);
		Assert.Equal(20f, skia.Controls.SwitchHeight);
		Assert.Equal(20f, skia.Controls.CheckBoxSize);
		Assert.False(skia.Controls.CheckBoxHalo);
	}

	[Fact]
	public void AdwaitaAndMacOSDrawAccentPillSwitches()
	{
		foreach (var theme in new[] { MauiThemes.Adwaita, MauiThemes.MacOS })
		{
			var skia = DrawnThemeBridge.Build(theme, theme.Light, dark: false, highContrast: false);
			Assert.Equal(SkiaSwitchShape.Cupertino, skia.Controls.SwitchShape);
			Assert.Equal(skia.Primary, skia.Controls.SwitchOnColor);
		}
	}

	[Fact]
	public void IncreasedContrastDrawsEdgesInTheTextColor()
	{
		var theme = MauiThemes.Material;
		var variant = theme.HighContrastVariant(dark: false);
		Assert.Equal(variant.Palette.OnSurface, variant.Palette.Outline);
		var skia = DrawnThemeBridge.Build(theme, variant, dark: false, highContrast: true);
		Assert.Equal(skia.OnSurface, skia.Outline);
	}

	static SkiaSharp.SKColor Hex(string hex) => SkiaSharp.SKColor.Parse(hex);

	static void AssertContrast(Color foreground, Color background, double minimum, string what)
	{
		var ratio = Contrast(foreground, background);
		Assert.True(ratio >= minimum, $"{what}: {ratio:0.00} < {minimum}");
	}

	// WCAG 2 contrast ratio; a translucent foreground is composited over the background first.
	static double Contrast(Color foreground, Color background)
	{
		var a = foreground.Alpha;
		var fg = new Color(
			foreground.Red * a + background.Red * (1 - a),
			foreground.Green * a + background.Green * (1 - a),
			foreground.Blue * a + background.Blue * (1 - a));
		var l1 = Luminance(fg);
		var l2 = Luminance(background);
		return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
	}

	static double Luminance(Color c)
	{
		static double Channel(float v) => v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
		return 0.2126 * Channel(c.Red) + 0.7152 * Channel(c.Green) + 0.0722 * Channel(c.Blue);
	}
}

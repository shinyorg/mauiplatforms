using Microsoft.Maui.Graphics;
using Platform.Maui.Themes;

namespace Platform.Maui.Themes.Tests;

/// <summary>Themes of your own: <see cref="MauiThemes.Create"/>, <see cref="MauiThemes.Register"/> and <see cref="ThemeContrast"/>.</summary>
public class CustomThemeTests
{
	// Brand colors from pale to deep, warm to cool: the derived colors must stay legible on every base.
	public static TheoryData<string, string> BrandsOnBases()
	{
		var data = new TheoryData<string, string>();
		foreach (var brand in new[] { "#006A6A", "#FFC107", "#E91E63", "#1B1B1B", "#7CB342", "#0057B8", "#FF6F00" })
		{
			foreach (var theme in MauiThemes.All.Take(6))
				data.Add(brand, theme.Id);
		}
		return data;
	}

	[Theory]
	[MemberData(nameof(BrandsOnBases))]
	public void ABrandColorGivesALegibleTheme(string brand, string baseId)
	{
		var theme = MauiThemes.Create(new ThemeOptions
		{
			Id = "brand",
			Name = "Brand",
			BasedOn = MauiThemes.Find(baseId),
			Primary = Color.FromArgb(brand),
			SurfaceTint = 0.06,
		});

		var issues = ThemeContrast.Check(theme).Where(i => i.Foreground is "OnPrimary" or "OnPrimaryContainer" or "Primary");
		Assert.Empty(issues);
	}

	[Fact]
	public void TheAccentReplacesTheBasesEverywhereItWasUsed()
	{
		var teal = Color.FromArgb("#006A6A");
		var theme = MauiThemes.Create(new ThemeOptions { Id = "teal", Name = "Teal", BasedOn = MauiThemes.Adwaita, Primary = teal });

		Assert.Equal(teal, theme.Light.Palette.Primary);
		Assert.Equal(teal, theme.Light.Palette.SwitchOn ?? theme.Light.Palette.Primary);
		Assert.Null(theme.Light.Controls.SwitchOnColor);
		Assert.Equal(teal, theme.Light.Palette.TabBarSelected ?? theme.Light.Palette.Primary);
		Assert.True(ThemeColors.Luminance(theme.Dark.Palette.Primary) > ThemeColors.Luminance(teal), "dark mode takes a lighter tone");
		Assert.Equal(teal, theme.HighContrastVariant(dark: false).Palette.Primary);
	}

	[Fact]
	public void TheBasesTintedNeutralsTakeTheNewHue()
	{
		var theme = MauiThemes.Create(new ThemeOptions { Id = "teal", Name = "Teal", BasedOn = MauiThemes.Material, Primary = Color.FromArgb("#00696D") });

		// Material's lavender field fill and surfaces turn teal-gray: more green than red now.
		var fill = theme.Light.Controls.EntryFrame!.Fill!;
		Assert.True(fill.Green > fill.Red, fill.ToArgbHex());
		Assert.True(theme.Light.Palette.SurfaceContainer.Green > theme.Light.Palette.SurfaceContainer.Red);
		// About as light as before.
		Assert.Equal(ThemeColors.Luminance(MauiThemes.Material.Light.Controls.EntryFrame!.Fill!), ThemeColors.Luminance(fill), 1);
		// Plain grays stay gray.
		var fluent = MauiThemes.Create(new ThemeOptions { Id = "f", Name = "F", BasedOn = MauiThemes.Fluent, Primary = Color.FromArgb("#00696D") });
		Assert.Equal(MauiThemes.Fluent.Light.Palette.Surface, fluent.Light.Palette.Surface);
	}

	[Fact]
	public void ColorsTheBaseChoseApartFromItsAccentStay()
	{
		var theme = MauiThemes.Create(new ThemeOptions { Id = "pink", Name = "Pink", BasedOn = MauiThemes.Cupertino, Primary = Color.FromArgb("#E91E63") });

		// Cupertino's UISwitch is green whatever the accent.
		Assert.Equal(MauiThemes.Cupertino.Light.Palette.SwitchOn, theme.Light.Palette.SwitchOn);
	}

	[Fact]
	public void UnsetChoicesKeepTheBaseTheme()
	{
		var theme = MauiThemes.Create(new ThemeOptions { Id = "plain", Name = "Plain", BasedOn = MauiThemes.Fluent });

		Assert.Equal(MauiThemes.Fluent.Light, theme.Light);
		Assert.Equal(MauiThemes.Fluent.Dark, theme.Dark);
		Assert.Equal(MauiThemes.Fluent.Shape, theme.Shape);
		Assert.Equal(MauiThemes.Fluent.Typography, theme.Typography);
	}

	[Fact]
	public void RadiusFontAndLookApplyThroughout()
	{
		var theme = MauiThemes.Create(new ThemeOptions
		{
			Id = "round",
			Name = "Round",
			BasedOn = MauiThemes.Material,
			CornerRadius = 12,
			FontFamily = "Brand",
			FontScale = 1.1,
			Look = ThemeLook.Cupertino,
		});

		Assert.Equal(12, theme.Shape.ButtonRadius);
		Assert.Equal(18, theme.Shape.CardRadius);
		Assert.Equal(12f, theme.Light.Controls.EntryFrame!.CornerRadius);
		Assert.Equal(28f, theme.Light.Controls.SearchBarFrame!.CornerRadius); // Material's capsule stays one
		Assert.Equal("Brand", theme.Typography.FontFamily);
		Assert.Equal("Brand", theme.Typography.EmphasisFontFamily);
		Assert.Equal(Math.Round(MauiThemes.Material.Typography.Body.Size * 1.1, 1), theme.Typography.Body.Size);
		Assert.Equal(ThemeLook.Cupertino, theme.Dark.Controls.BaseLook);
	}

	[Fact]
	public void ThePaletteHookHasTheLastWord()
	{
		var theme = MauiThemes.Create(new ThemeOptions
		{
			Id = "hook",
			Name = "Hook",
			Primary = Colors.Teal,
			Palette = (p, dark) => p with { Warning = dark ? Colors.Gold : Colors.DarkOrange },
		});

		Assert.Equal(Colors.DarkOrange, theme.Light.Palette.Warning);
		Assert.Equal(Colors.Gold, theme.Dark.Palette.Warning);
	}

	[Fact]
	public void ARegisteredThemeIsListedAndFound()
	{
		var theme = MauiThemes.Create(new ThemeOptions { Id = "contoso-test", Name = "Contoso", Primary = Colors.Teal });
		try
		{
			MauiThemes.Register(theme);
			MauiThemes.Register(theme with { Name = "Contoso 2" });

			Assert.Single(MauiThemes.All, t => t.Id == "contoso-test");
			Assert.Equal("Contoso 2", MauiThemes.Find("CONTOSO-TEST")!.Name);
		}
		finally
		{
			MauiThemes.Unregister("contoso-test");
		}
		Assert.Null(MauiThemes.Find("contoso-test"));
		Assert.Throws<ArgumentException>(() => MauiThemes.Register(theme with { Id = "material" }));
	}

	[Fact]
	public void ContrastIssuesNameThePairAndTheRatio()
	{
		var theme = MauiThemes.Create(new ThemeOptions
		{
			Id = "low",
			Name = "Low",
			Palette = (p, _) => p with { OnSurface = p.Background },
		});

		var issue = Assert.Single(ThemeContrast.Check(theme), i => i.Variant == "light" && i.Background == "Background");
		Assert.Equal("OnSurface", issue.Foreground);
		Assert.Equal(1, issue.Ratio);
		Assert.Contains("needs 4.5:1", issue.ToString());
	}

	[Fact]
	public void MaterialFluentAndHighContrastMeetContrast()
	{
		Assert.Empty(ThemeContrast.Check(MauiThemes.Material));
		Assert.Empty(ThemeContrast.Check(MauiThemes.Fluent));
		Assert.Empty(ThemeContrast.Check(MauiThemes.HighContrast));
	}

	// Apple's and GNOME's own colors fall short in places (white on systemBlue is 4.02:1): a theme built on them is
	// checked against its base, and a brand color makes nothing worse.
	[Theory]
	[InlineData("cupertino")]
	[InlineData("macos")]
	[InlineData("adwaita")]
	public void ABrandOnAPlatformThemeAddsNoContrastIssues(string baseId)
	{
		var platform = MauiThemes.Find(baseId)!;
		Assert.NotEmpty(ThemeContrast.Check(platform));

		var theme = MauiThemes.Create(new ThemeOptions { Id = "brand", Name = "Brand", BasedOn = platform, Primary = Color.FromArgb("#E91E63"), SurfaceTint = 0.05 });

		Assert.Empty(ThemeContrast.Check(theme, platform));
	}

	[Fact]
	public void ContrastOfBlackOnWhiteIs21()
		=> Assert.Equal(21, ThemeColors.Contrast(Colors.Black, Colors.White), 2);
}

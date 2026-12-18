using Microsoft.Maui.Graphics;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Controls;
using Platform.Maui.Themes;
using Platform.Maui.Themes.Drawn;

namespace Platform.Maui.Themes.Tests;

/// <summary>Text and picker fields drawn in the theme their style carries (<see cref="ThemeField"/>).</summary>
public class FieldThemeTests
{
	static readonly Dictionary<string, Func<View>> s_fields = new()
	{
		[nameof(Entry)] = () => new Entry(),
		[nameof(Editor)] = () => new Editor(),
		[nameof(SearchBar)] = () => new SearchBar(),
		[nameof(Picker)] = () => new Picker(),
		[nameof(DatePicker)] = () => new DatePicker(),
		[nameof(TimePicker)] = () => new TimePicker(),
	};

	public static TheoryData<string> FieldTypes => [.. s_fields.Keys];

	[Theory]
	[MemberData(nameof(FieldTypes))]
	public void EveryFieldStyleCarriesItsTheme(string field)
	{
		foreach (var theme in MauiThemes.All)
		{
			foreach (var dark in new[] { false, true })
			{
				var style = (Style)ThemeStyles.Create(theme, dark)[$"Microsoft.Maui.Controls.{field}"];
				var setter = style.Setters.Single(s => s.Property == ThemeField.ThemeProperty);
				Assert.Equal(new ThemeFieldTheme(theme, dark), setter.Value);
			}
		}
	}

	[Theory]
	[MemberData(nameof(FieldTypes))]
	public void AFieldTakesTheThemeOfItsStyle(string field)
	{
		var view = s_fields[field]();
		var box = new SkiaTextBoxView();
		var resources = ThemeStyles.Create(MauiThemes.Cupertino, dark: true);
		view.Style = (Style)resources[$"Microsoft.Maui.Controls.{field}"];

		DrawnThemeBridge.ScopeField(box, view);

		var theme = Assert.IsType<SkiaTheme>(box.ScopedTheme);
		Assert.Same(theme, box.CurrentTheme);
		Assert.Equal(SkiaControlLook.iOS, theme.Controls.Look);
		Assert.Equal(DrawnThemeBridge.Build(MauiThemes.Cupertino, MauiThemes.Cupertino.Dark, dark: true, highContrast: false).Surface, theme.Surface);
	}

	[Fact]
	public void AFieldWithoutAThemedStyleDrawsInTheAppsTheme()
	{
		var box = new SkiaTextBoxView { ScopedTheme = DrawnThemeBridge.FieldTheme(new(MauiThemes.Material, false)) };

		DrawnThemeBridge.ScopeField(box, new Entry());

		Assert.Null(box.ScopedTheme);
		Assert.Same(SkiaTheme.Current, box.CurrentTheme);
	}

	[Fact]
	public void EachThemeDrawsItsOwnFieldFrames()
	{
		Assert.Equal(SkiaFieldFrame.RoundedRect, Frames(MauiThemes.Cupertino).EntryFrame.Kind);
		Assert.Equal(SkiaFieldFrame.FilledUnderline, Frames(MauiThemes.Material).EntryFrame.Kind);
		Assert.Equal(SkiaFieldFrame.Filled, Frames(MauiThemes.Material).SearchBarFrame.Kind);
		Assert.Equal(SkiaFieldFrame.Outline, Frames(MauiThemes.Fluent).PickerFrame.Kind);
		Assert.Equal(SkiaFieldFrame.Filled, Frames(MauiThemes.Adwaita).EntryFrame.Kind);
		Assert.Equal(SkiaFieldFrame.RoundedRect, Frames(MauiThemes.MacOS).PickerFrame.Kind);

		static SkiaControlStyle Frames(MauiTheme theme) => DrawnThemeBridge.FieldTheme(new(theme, false)).Controls;
	}

	[Fact]
	public void AFieldThemeIsBuiltOncePerVariant()
	{
		var light = DrawnThemeBridge.FieldTheme(new(MauiThemes.Fluent, false));

		Assert.Same(light, DrawnThemeBridge.FieldTheme(new(MauiThemes.Fluent, false)));
		Assert.NotSame(light, DrawnThemeBridge.FieldTheme(new(MauiThemes.Fluent, true)));
	}

	[Fact]
	public void APopupAndWhatsInItDrawInTheFieldsTheme()
	{
		var theme = DrawnThemeBridge.FieldTheme(new(MauiThemes.Adwaita, true));
		var calendar = new SkiaCalendarView();
		var popup = new SkiaView { ScopedTheme = theme };
		popup.Add(calendar);

		Assert.Same(theme, calendar.CurrentTheme);
	}
}

/// <summary>The settled field frames a backend that styles fields itself (Platform.Maui.Themes.Web) uses.</summary>
public class FieldStyleTests
{
	[Fact]
	public void CupertinoKeepsUIKitsFields()
	{
		var theme = new ThemeFieldTheme(MauiThemes.Cupertino, false);

		var entry = ThemeFieldStyles.Resolve(theme, ThemeFieldKind.Entry);
		Assert.Equal(ThemeFieldFrameKind.RoundedRect, entry.Kind);
		Assert.Equal(5f, entry.CornerRadius);
		Assert.Equal(0.5f, entry.Width);
		Assert.Equal(ThemeFieldFrameKind.None, ThemeFieldStyles.Resolve(theme, ThemeFieldKind.Editor).Kind);

		var search = ThemeFieldStyles.Resolve(theme, ThemeFieldKind.SearchBar);
		Assert.Equal(ThemeFieldFrameKind.Filled, search.Kind);
		Assert.True(search.IconCenter > 0);
	}

	[Fact]
	public void MaterialFieldsAreM3FilledAndItsSearchBarAFilledCapsule()
	{
		var theme = new ThemeFieldTheme(MauiThemes.Material, true);
		var palette = MauiThemes.Material.Dark.Palette;

		var entry = ThemeFieldStyles.Resolve(theme, ThemeFieldKind.Entry);
		Assert.Equal(ThemeFieldFrameKind.FilledUnderline, entry.Kind);
		Assert.Equal(Color.FromArgb("#CAC4D0"), entry.Edge);
		Assert.Equal(Color.FromArgb("#36343B"), entry.Fill);
		Assert.Equal(4f, entry.CornerRadius);
		Assert.Equal(palette.OnSurface, entry.HoverEdge);
		Assert.Equal(palette.Primary, entry.ActiveEdge);
		Assert.Equal(56, entry.MinHeight);
		Assert.True(entry.Dark);

		var search = ThemeFieldStyles.Resolve(theme, ThemeFieldKind.SearchBar);
		Assert.Equal(ThemeFieldFrameKind.Filled, search.Kind);
		Assert.Equal(28f, search.CornerRadius);
	}

	[Theory]
	[MemberData(nameof(ThemeTests.ThemeIds), MemberType = typeof(ThemeTests))]
	public void EveryThemeSettlesEveryField(string id)
	{
		var theme = MauiThemes.All.Single(t => t.Id == id);
		foreach (var dark in new[] { false, true })
		{
			foreach (var kind in new[] { ThemeFieldKind.Entry, ThemeFieldKind.Editor, ThemeFieldKind.SearchBar, ThemeFieldKind.Picker })
			{
				var style = ThemeFieldStyles.Resolve(new ThemeFieldTheme(theme, dark), kind);
				Assert.Equal(theme.Variant(dark).Palette.Primary, style.Accent);
				Assert.True(style.CornerRadius >= 0);
				Assert.Equal(style.Kind is ThemeFieldFrameKind.Underline or ThemeFieldFrameKind.None, style.Fill is null);
				Assert.True(kind == ThemeFieldKind.SearchBar || style.IconCenter == 0);
			}
		}
	}
}

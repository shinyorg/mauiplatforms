using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;

namespace Platform.Maui.Themes;

/// <summary>
/// Builds a theme's resource dictionary: implicit styles for the stock controls and style classes for the common
/// variants, every color a dynamic resource (<see cref="ThemeKeys"/>) so light and dark swap without rebuilding.
/// </summary>
/// <remarks>
/// Style classes (StyleClass="..."):
/// <list type="bullet">
/// <item>Label: Display, Headline, Title, Subtitle, Body, Caption; Secondary, Accent, Error, Success, Warning (colors).</item>
/// <item>Button: Filled (the default), Tonal, Outlined, Text, Destructive.</item>
/// <item>Border: Card, Outlined. BoxView: Divider.</item>
/// </list>
/// </remarks>
public static class ThemeStyles
{
	/// <summary>A new dictionary holding <paramref name="theme"/>'s styles, sizes and fonts, and the colors of one variant.</summary>
	public static ResourceDictionary Create(MauiTheme theme, bool dark)
	{
		var resources = new ResourceDictionary();
		var type = theme.Typography;
		var shape = theme.Shape;

		resources[ThemeKeys.FontFamily] = type.FontFamily;
		resources[ThemeKeys.EmphasisFontFamily] = type.EmphasisFontFamily;
		resources[ThemeKeys.DisplaySize] = type.Display.Size;
		resources[ThemeKeys.HeadlineSize] = type.Headline.Size;
		resources[ThemeKeys.TitleSize] = type.Title.Size;
		resources[ThemeKeys.SubtitleSize] = type.Subtitle.Size;
		resources[ThemeKeys.BodySize] = type.Body.Size;
		resources[ThemeKeys.CaptionSize] = type.Caption.Size;
		resources[ThemeKeys.ButtonRadius] = shape.ButtonRadius;
		resources[ThemeKeys.CardRadius] = shape.CardRadius;
		resources[ThemeKeys.ControlRadius] = (double)shape.ControlRadius;
		WriteColors(resources, theme.Variant(dark).Palette);

		AddPages(resources);
		AddText(resources, type);
		AddButtons(resources, theme);
		AddInputs(resources, type, theme.Light.Palette.SwitchThumb is not null, new ThemeFieldTheme(theme, dark));
		AddContainers(resources, shape);
		return resources;
	}

	/// <summary>
	/// A dictionary that undoes <paramref name="removed"/>'s styles once it is out of <paramref name="resources"/>: under
	/// each of its style keys, the style <paramref name="resources"/> resolves without it (the app's own), else an empty
	/// one. Adding it notifies every view of those keys, which MAUI doesn't do when a dictionary is removed.
	/// </summary>
	public static ResourceDictionary CreateReset(ResourceDictionary removed, ResourceDictionary resources)
	{
		var reset = new ResourceDictionary();
		// Implicit styles sit under their target type's name; class styles as a List<Style> under the class's key.
		foreach (var (key, style) in removed.Where(pair => pair.Value is Style).Select(pair => (pair.Key, (Style)pair.Value)))
			reset[key] = resources.TryGetValue(key, out var own) && own is Style ownStyle ? ownStyle : Empty(style);
		foreach (var (key, styles) in removed.Where(pair => pair.Value is List<Style>).Select(pair => (pair.Key, (List<Style>)pair.Value)))
			reset[key] = resources.TryGetValue(key, out var own) && own is List<Style> ownStyles ? ownStyles : styles.Select(Empty).ToList();
		return reset;

		static Style Empty(Style style) => new(style.TargetType) { ApplyToDerivedTypes = style.ApplyToDerivedTypes, Class = style.Class };
	}

	/// <summary>Writes a variant's colors (and their brushes) into a dictionary <see cref="Create"/> made.</summary>
	public static void WriteColors(ResourceDictionary resources, ThemePalette palette)
	{
		Write(resources, ThemeKeys.Background, palette.Background);
		Write(resources, ThemeKeys.Surface, palette.Surface);
		Write(resources, ThemeKeys.SurfaceContainer, palette.SurfaceContainer);
		Write(resources, ThemeKeys.SurfaceVariant, palette.SurfaceVariant);
		Write(resources, ThemeKeys.OnSurface, palette.OnSurface);
		Write(resources, ThemeKeys.OnSurfaceVariant, palette.OnSurfaceVariant);
		Write(resources, ThemeKeys.Outline, palette.Outline);
		Write(resources, ThemeKeys.OutlineVariant, palette.OutlineVariant);
		Write(resources, ThemeKeys.Primary, palette.Primary);
		Write(resources, ThemeKeys.OnPrimary, palette.OnPrimary);
		Write(resources, ThemeKeys.PrimaryContainer, palette.PrimaryContainer);
		Write(resources, ThemeKeys.OnPrimaryContainer, palette.OnPrimaryContainer);
		Write(resources, ThemeKeys.Secondary, palette.Secondary);
		Write(resources, ThemeKeys.OnSecondary, palette.OnSecondary);
		Write(resources, ThemeKeys.Error, palette.Error);
		Write(resources, ThemeKeys.OnError, palette.OnError);
		Write(resources, ThemeKeys.Success, palette.Success);
		Write(resources, ThemeKeys.Warning, palette.Warning);
		Write(resources, ThemeKeys.Scrim, palette.Scrim);
		Write(resources, ThemeKeys.NavigationBar, palette.EffectiveNavigationBar);
		Write(resources, ThemeKeys.OnNavigationBar, palette.EffectiveOnNavigationBar);
		Write(resources, ThemeKeys.TabBar, palette.EffectiveTabBar);
		Write(resources, ThemeKeys.TabBarSelected, palette.EffectiveTabBarSelected);
		Write(resources, ThemeKeys.TabBarUnselected, palette.EffectiveTabBarUnselected);
		Write(resources, ThemeKeys.SwitchOn, palette.EffectiveSwitchOn);
		Write(resources, ThemeKeys.SwitchThumb, palette.SwitchThumb ?? palette.OnPrimary);
		Write(resources, ThemeKeys.SliderThumb, palette.EffectiveSliderThumb);
		Write(resources, ThemeKeys.ActivityIndicator, palette.EffectiveActivityIndicator);
		Write(resources, ThemeKeys.Disabled, palette.Disabled);
		Write(resources, ThemeKeys.OnDisabled, palette.OnDisabled);
	}

	static void Write(ResourceDictionary resources, string key, Color color)
	{
		resources[key] = color;
		resources[ThemeKeys.Brush(key)] = new SolidColorBrush(color);
	}

	static DynamicResource Dynamic(string key) => new(key);

	static DynamicResource DynamicBrush(string key) => new(ThemeKeys.Brush(key));

	// ── Pages and navigation ────────────────────────────────────────────────

	static void AddPages(ResourceDictionary resources)
	{
		resources.Add(Implicit(typeof(ContentPage),
			(VisualElement.BackgroundColorProperty, Dynamic(ThemeKeys.Background))));

		resources.Add(Implicit(typeof(NavigationPage),
			(VisualElement.BackgroundColorProperty, Dynamic(ThemeKeys.Background)),
			(NavigationPage.BarBackgroundColorProperty, Dynamic(ThemeKeys.NavigationBar)),
			(NavigationPage.BarTextColorProperty, Dynamic(ThemeKeys.OnNavigationBar))));

		resources.Add(Implicit(typeof(TabbedPage),
			(VisualElement.BackgroundColorProperty, Dynamic(ThemeKeys.Background)),
			(TabbedPage.BarBackgroundColorProperty, Dynamic(ThemeKeys.TabBar)),
			(TabbedPage.BarTextColorProperty, Dynamic(ThemeKeys.OnNavigationBar)),
			(TabbedPage.SelectedTabColorProperty, Dynamic(ThemeKeys.TabBarSelected)),
			(TabbedPage.UnselectedTabColorProperty, Dynamic(ThemeKeys.TabBarUnselected))));

		resources.Add(Implicit(typeof(Shell),
			(Shell.BackgroundColorProperty, Dynamic(ThemeKeys.NavigationBar)),
			(Shell.ForegroundColorProperty, Dynamic(ThemeKeys.Primary)),
			(Shell.TitleColorProperty, Dynamic(ThemeKeys.OnNavigationBar)),
			(Shell.DisabledColorProperty, Dynamic(ThemeKeys.OnDisabled)),
			(Shell.UnselectedColorProperty, Dynamic(ThemeKeys.TabBarUnselected)),
			(Shell.TabBarBackgroundColorProperty, Dynamic(ThemeKeys.TabBar)),
			(Shell.TabBarForegroundColorProperty, Dynamic(ThemeKeys.TabBarSelected)),
			(Shell.TabBarTitleColorProperty, Dynamic(ThemeKeys.TabBarSelected)),
			(Shell.TabBarUnselectedColorProperty, Dynamic(ThemeKeys.TabBarUnselected)),
			(Shell.FlyoutBackgroundColorProperty, Dynamic(ThemeKeys.Surface))));
	}

	// ── Text ────────────────────────────────────────────────────────────────

	static void AddText(ResourceDictionary resources, ThemeTypography type)
	{
		resources.Add(Implicit(typeof(Label), Font(type, type.Body,
			(Label.TextColorProperty, Dynamic(ThemeKeys.OnSurface)))));

		AddLabelClass(resources, "Display", type, type.Display);
		AddLabelClass(resources, "Headline", type, type.Headline);
		AddLabelClass(resources, "Title", type, type.Title);
		AddLabelClass(resources, "Subtitle", type, type.Subtitle);
		AddLabelClass(resources, "Body", type, type.Body);
		AddLabelClass(resources, "Caption", type, type.Caption,
			(Label.TextColorProperty, Dynamic(ThemeKeys.OnSurfaceVariant)));

		resources.Add(Class(typeof(Label), "Secondary", (Label.TextColorProperty, Dynamic(ThemeKeys.OnSurfaceVariant))));
		resources.Add(Class(typeof(Label), "Accent", (Label.TextColorProperty, Dynamic(ThemeKeys.Primary))));
		resources.Add(Class(typeof(Label), "Error", (Label.TextColorProperty, Dynamic(ThemeKeys.Error))));
		resources.Add(Class(typeof(Label), "Success", (Label.TextColorProperty, Dynamic(ThemeKeys.Success))));
		resources.Add(Class(typeof(Label), "Warning", (Label.TextColorProperty, Dynamic(ThemeKeys.Warning))));
	}

	static void AddLabelClass(ResourceDictionary resources, string name, ThemeTypography type, ThemeFont font, params (BindableProperty Property, object Value)[] extra)
	{
		var setters = new List<(BindableProperty, object)>(Font(type, font))
		{
			(Label.CharacterSpacingProperty, font.CharacterSpacing),
		};
		setters.AddRange(extra);
		resources.Add(Class(typeof(Label), name, [.. setters]));
	}

	/// <summary>The family, size and attributes of a ramp step (FontFamily is left alone for the platform's font).</summary>
	static (BindableProperty Property, object Value)[] Font(ThemeTypography type, ThemeFont font, params (BindableProperty Property, object Value)[] extra)
	{
		var setters = new List<(BindableProperty, object)>
		{
			(Label.FontSizeProperty, font.Size),
			(Label.FontAttributesProperty, type.AttributesOf(font)),
		};
		var family = type.FamilyOf(font);
		if (family.Length > 0)
			setters.Add((Label.FontFamilyProperty, family));
		setters.AddRange(extra);
		return [.. setters];
	}

	// ── Buttons ─────────────────────────────────────────────────────────────

	static void AddButtons(ResourceDictionary resources, MauiTheme theme)
	{
		var type = theme.Typography;
		var shape = theme.Shape;
		var common = new List<(BindableProperty, object)>
		{
			(Button.FontSizeProperty, type.Button.Size),
			(Button.FontAttributesProperty, type.AttributesOf(type.Button)),
			(Button.CharacterSpacingProperty, type.Button.CharacterSpacing),
			(Button.TextTransformProperty, type.ButtonTextTransform),
			(Button.CornerRadiusProperty, shape.ButtonRadius),
			(Button.PaddingProperty, shape.ButtonPadding),
			(VisualElement.MinimumHeightRequestProperty, shape.ButtonMinHeight),
			(Button.BorderWidthProperty, 0d),
		};
		var family = type.FamilyOf(type.Button);
		if (family.Length > 0)
			common.Add((Button.FontFamilyProperty, family));

		// Filled: the default and StyleClass="Filled".
		resources.Add(Implicit(typeof(Button), ButtonColors(common, ThemeKeys.Primary, ThemeKeys.OnPrimary, null, ThemeKeys.Disabled)));
		resources.Add(Class(typeof(Button), "Filled", ButtonColors([], ThemeKeys.Primary, ThemeKeys.OnPrimary, null, ThemeKeys.Disabled)));
		resources.Add(Class(typeof(Button), "Tonal", ButtonColors([], ThemeKeys.PrimaryContainer, ThemeKeys.OnPrimaryContainer, null, ThemeKeys.Disabled)));
		resources.Add(Class(typeof(Button), "Destructive", ButtonColors([], ThemeKeys.Error, ThemeKeys.OnError, null, ThemeKeys.Disabled)));
		resources.Add(Class(typeof(Button), "Outlined", ButtonColors(
			[(Button.BorderWidthProperty, shape.BorderWidth)],
			null, ThemeKeys.Primary, ThemeKeys.Outline, null)));
		resources.Add(Class(typeof(Button), "Text", ButtonColors([], null, ThemeKeys.Primary, null, null)));
	}

	/// <summary>
	/// A button's colors and its Disabled state. A null fill is transparent; a null disabled fill keeps it transparent.
	/// </summary>
	static (BindableProperty Property, object Value)[] ButtonColors(
		IEnumerable<(BindableProperty, object)> common, string? fill, string text, string? border, string? disabledFill)
	{
		var setters = new List<(BindableProperty, object)>(common)
		{
			(VisualElement.BackgroundColorProperty, fill is null ? Colors.Transparent : Dynamic(fill)),
			(Button.TextColorProperty, Dynamic(text)),
			(Button.BorderColorProperty, border is null ? Colors.Transparent : Dynamic(border)),
		};

		var disabled = new VisualState { Name = "Disabled" };
		disabled.Setters.Add(new Setter { Property = Button.TextColorProperty, Value = Dynamic(ThemeKeys.OnDisabled) });
		if (disabledFill is not null)
			disabled.Setters.Add(new Setter { Property = VisualElement.BackgroundColorProperty, Value = Dynamic(disabledFill) });
		if (border is not null)
			disabled.Setters.Add(new Setter { Property = Button.BorderColorProperty, Value = Dynamic(ThemeKeys.Disabled) });
		setters.Add((VisualStateManager.VisualStateGroupsProperty, CommonStates(disabled)));
		return [.. setters];
	}

	static VisualStateGroupList CommonStates(VisualState disabled)
	{
		var group = new VisualStateGroup { Name = "CommonStates" };
		group.States.Add(new VisualState { Name = VisualStateManager.CommonStates.Normal });
		group.States.Add(new VisualState { Name = VisualStateManager.CommonStates.PointerOver });
		group.States.Add(new VisualState { Name = VisualStateManager.CommonStates.Focused });
		group.States.Add(disabled);
		return new VisualStateGroupList { group };
	}

	// ── Inputs ──────────────────────────────────────────────────────────────

	static void AddInputs(ResourceDictionary resources, ThemeTypography type, bool themedSwitchThumb, ThemeFieldTheme field)
	{
		// Every field carries its theme (ThemeField), so a backend bridge draws it in the theme's frame. First, as
		// WithFamily drops the last setter.
		var family = type.FontFamily;
		var size = type.Body.Size;

		foreach (var fieldType in new[] { typeof(Entry), typeof(Editor) })
		{
			resources.Add(Implicit(fieldType, WithFamily(family,
				(ThemeField.ThemeProperty, field),
				(InputView.TextColorProperty, Dynamic(ThemeKeys.OnSurface)),
				(InputView.PlaceholderColorProperty, Dynamic(ThemeKeys.OnSurfaceVariant)),
				(InputView.FontSizeProperty, size),
				(InputView.FontFamilyProperty, family))));
		}

		resources.Add(Implicit(typeof(SearchBar), WithFamily(family,
			(ThemeField.ThemeProperty, field),
			(InputView.TextColorProperty, Dynamic(ThemeKeys.OnSurface)),
			(InputView.PlaceholderColorProperty, Dynamic(ThemeKeys.OnSurfaceVariant)),
			(SearchBar.CancelButtonColorProperty, Dynamic(ThemeKeys.Primary)),
			(InputView.FontSizeProperty, size),
			(InputView.FontFamilyProperty, family))));

		resources.Add(Implicit(typeof(Picker), WithFamily(family,
			(ThemeField.ThemeProperty, field),
			(Picker.TextColorProperty, Dynamic(ThemeKeys.OnSurface)),
			(Picker.TitleColorProperty, Dynamic(ThemeKeys.OnSurfaceVariant)),
			(Picker.FontSizeProperty, size),
			(Picker.FontFamilyProperty, family))));
		resources.Add(Implicit(typeof(DatePicker), WithFamily(family,
			(ThemeField.ThemeProperty, field),
			(DatePicker.TextColorProperty, Dynamic(ThemeKeys.OnSurface)),
			(DatePicker.FontSizeProperty, size),
			(DatePicker.FontFamilyProperty, family))));
		resources.Add(Implicit(typeof(TimePicker), WithFamily(family,
			(ThemeField.ThemeProperty, field),
			(TimePicker.TextColorProperty, Dynamic(ThemeKeys.OnSurface)),
			(TimePicker.FontSizeProperty, size),
			(TimePicker.FontFamilyProperty, family))));

		resources.Add(Implicit(typeof(RadioButton), WithFamily(family,
			(RadioButton.TextColorProperty, Dynamic(ThemeKeys.OnSurface)),
			(RadioButton.FontSizeProperty, size),
			(RadioButton.FontFamilyProperty, family))));
		resources.Add(Implicit(typeof(CheckBox), (CheckBox.ColorProperty, Dynamic(ThemeKeys.Primary))));

		var switchSetters = new List<(BindableProperty, object)> { (Switch.OnColorProperty, Dynamic(ThemeKeys.SwitchOn)) };
		if (themedSwitchThumb)
			switchSetters.Add((Switch.ThumbColorProperty, Dynamic(ThemeKeys.SwitchThumb)));
		resources.Add(Implicit(typeof(Switch), [.. switchSetters]));

		resources.Add(Implicit(typeof(Slider),
			(Slider.MinimumTrackColorProperty, Dynamic(ThemeKeys.Primary)),
			(Slider.MaximumTrackColorProperty, Dynamic(ThemeKeys.SurfaceVariant)),
			(Slider.ThumbColorProperty, Dynamic(ThemeKeys.SliderThumb))));
		resources.Add(Implicit(typeof(ProgressBar), (ProgressBar.ProgressColorProperty, Dynamic(ThemeKeys.Primary))));
		resources.Add(Implicit(typeof(ActivityIndicator), (ActivityIndicator.ColorProperty, Dynamic(ThemeKeys.ActivityIndicator))));
		resources.Add(Implicit(typeof(RefreshView), (RefreshView.RefreshColorProperty, Dynamic(ThemeKeys.Primary))));
		resources.Add(Implicit(typeof(IndicatorView),
			(IndicatorView.IndicatorColorProperty, Dynamic(ThemeKeys.OutlineVariant)),
			(IndicatorView.SelectedIndicatorColorProperty, Dynamic(ThemeKeys.Primary))));
	}

	/// <summary>Drops the FontFamily setter (the last one) when the theme uses the platform's font.</summary>
	static (BindableProperty Property, object Value)[] WithFamily(string family, params (BindableProperty Property, object Value)[] setters)
		=> family.Length > 0 ? setters : setters[..^1];

	// ── Containers ──────────────────────────────────────────────────────────

	static void AddContainers(ResourceDictionary resources, ThemeShape shape)
	{
		resources.Add(Class(typeof(Border), "Card",
			(VisualElement.BackgroundColorProperty, Dynamic(ThemeKeys.SurfaceContainer)),
			(Border.StrokeProperty, shape.CardStroke ? DynamicBrush(ThemeKeys.OutlineVariant) : new SolidColorBrush(Colors.Transparent)),
			(Border.StrokeThicknessProperty, shape.CardStroke ? shape.BorderWidth : 0d),
			(Border.StrokeShapeProperty, new RoundRectangle { CornerRadius = shape.CardRadius }),
			(Border.PaddingProperty, shape.CardPadding)));

		resources.Add(Class(typeof(Border), "Outlined",
			(VisualElement.BackgroundColorProperty, Colors.Transparent),
			(Border.StrokeProperty, DynamicBrush(ThemeKeys.Outline)),
			(Border.StrokeThicknessProperty, shape.BorderWidth),
			(Border.StrokeShapeProperty, new RoundRectangle { CornerRadius = shape.CardRadius }),
			(Border.PaddingProperty, shape.CardPadding)));

		resources.Add(Class(typeof(BoxView), "Divider",
			(BoxView.ColorProperty, Dynamic(ThemeKeys.OutlineVariant)),
			(VisualElement.HeightRequestProperty, shape.DividerThickness)));
	}

	// ── Helpers ─────────────────────────────────────────────────────────────

	static Style Implicit(Type target, params (BindableProperty Property, object Value)[] setters)
		=> Fill(new Style(target) { ApplyToDerivedTypes = true }, setters);

	static Style Class(Type target, string name, params (BindableProperty Property, object Value)[] setters)
		=> Fill(new Style(target) { ApplyToDerivedTypes = true, Class = name }, setters);

	static Style Fill(Style style, (BindableProperty Property, object Value)[] setters)
	{
		foreach (var (property, value) in setters)
			style.Setters.Add(new Setter { Property = property, Value = value });
		return style;
	}
}

using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Platform.Maui.Themes;

namespace SampleGallery.Pages;

/// <summary>
/// Platform.Maui.Themes: pick Cupertino, Material 3, Fluent 2, Adwaita, macOS or High Contrast (or the gallery's own
/// look) and every stock control restyles: the implicit styles, the style classes (StyleClass="Title", "Tonal",
/// "Card", ...) and, on the drawn backends, the control shapes themselves.
/// </summary>
class ThemesPage : SpecimenPage
{
	readonly HorizontalStackLayout _choices = new() { Spacing = 8 };
	readonly Label _about;
	readonly FlexLayout _swatches = new() { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };

	public ThemesPage()
		: base("Themes", "Full themes from Platform.Maui.Themes: colors, type, shapes and control styles, light and dark, switched while the app runs. On the drawn backends the switch, check box and text field shapes change with the theme too.")
	{
		var picker = new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = _choices };
		_about = Specimen("Theme", "Pick a theme; the choice is kept for the next launch. The menu's footer has the same choice.", picker, "");

		Specimen("Type", "Label StyleClass Display, Headline, Title, Subtitle, Body and Caption: the theme's type ramp and fonts.",
			new VerticalStackLayout
			{
				Spacing = 6,
				Children =
				{
					Styled(new Label { Text = "Display" }, "Display"),
					Styled(new Label { Text = "Headline" }, "Headline"),
					Styled(new Label { Text = "Title" }, "Title"),
					Styled(new Label { Text = "Subtitle" }, "Subtitle"),
					Styled(new Label { Text = "Body text reads at the theme's body size." }, "Body"),
					Styled(new Label { Text = "A caption, in the secondary text color." }, "Caption"),
					Row(16,
						Styled(new Label { Text = "Accent" }, "Accent"),
						Styled(new Label { Text = "Success" }, "Success"),
						Styled(new Label { Text = "Warning" }, "Warning"),
						Styled(new Label { Text = "Error" }, "Error")),
				},
			});

		var disabled = new Button { Text = "Disabled", IsEnabled = false };
		Specimen("Buttons", "The implicit style is the filled button; StyleClass Tonal, Outlined, Text and Destructive pick the others.",
			Wrap(10,
				new Button { Text = "Filled" },
				Styled(new Button { Text = "Tonal" }, "Tonal"),
				Styled(new Button { Text = "Outlined" }, "Outlined"),
				Styled(new Button { Text = "Text" }, "Text"),
				Styled(new Button { Text = "Destructive" }, "Destructive"),
				disabled));

		var picker2 = new Picker { Title = "Pick a fruit", WidthRequest = 220, HorizontalOptions = LayoutOptions.Start };
		foreach (var fruit in new[] { "Apple", "Banana", "Cherry" })
			picker2.Items.Add(fruit);
		Specimen("Text fields", "Entry, Editor, SearchBar and the pickers take the theme's text and placeholder colors and font; on a drawn backend their frames take its shape (outlined, filled, underlined, rounded).",
			new VerticalStackLayout
			{
				Spacing = 12,
				MaximumWidthRequest = 420,
				HorizontalOptions = LayoutOptions.Start,
				Children =
				{
					new Entry { Placeholder = "Email address" },
					new Editor { Placeholder = "A few lines about yourself", HeightRequest = 90 },
					new SearchBar { Placeholder = "Search" },
					picker2,
					Row(12, new DatePicker(), new TimePicker()),
				},
			});

		var group = "themes-radio";
		Specimen("Selection", "CheckBox, RadioButton and Switch in the theme's accent; a drawn backend draws them in its shapes (a UISwitch for Cupertino, WinUI's toggle for Fluent, GTK's for Adwaita).",
			new VerticalStackLayout
			{
				Spacing = 10,
				Children =
				{
					Row(18, Labeled(new CheckBox { IsChecked = true }, "Checked"), Labeled(new CheckBox(), "Unchecked")),
					Row(18, new RadioButton { Content = "First", GroupName = group, IsChecked = true }, new RadioButton { Content = "Second", GroupName = group }),
					Row(18, Labeled(new Switch { IsToggled = true }, "On"), Labeled(new Switch(), "Off")),
				},
			});

		Specimen("Range and progress", "Slider, Stepper, ProgressBar and ActivityIndicator.",
			new VerticalStackLayout
			{
				Spacing = 14,
				MaximumWidthRequest = 420,
				HorizontalOptions = LayoutOptions.Start,
				Children =
				{
					new Slider { Minimum = 0, Maximum = 100, Value = 40 },
					new ProgressBar { Progress = 0.65 },
					Row(18, new Stepper { Minimum = 0, Maximum = 10, Value = 3 }, new ActivityIndicator { IsRunning = true, WidthRequest = 28, HeightRequest = 28 }),
				},
			});

		Specimen("Surfaces", "Border StyleClass Card and Outlined, and BoxView StyleClass Divider.",
			Row(16,
				Styled(new Border
				{
					WidthRequest = 240,
					Content = new VerticalStackLayout
					{
						Spacing = 8,
						Children =
						{
							Styled(new Label { Text = "A card" }, "Subtitle"),
							Styled(new BoxView(), "Divider"),
							Styled(new Label { Text = "On the theme's container color, with its corner radius." }, "Caption"),
						},
					},
				}, "Card"),
				Styled(new Border
				{
					WidthRequest = 240,
					Content = new VerticalStackLayout
					{
						Spacing = 8,
						Children =
						{
							Styled(new Label { Text = "Outlined" }, "Subtitle"),
							Styled(new Label { Text = "An edge in the outline color, no fill." }, "Caption"),
						},
					},
				}, "Outlined")));

		Specimen("Colors", "The theme's color roles, as dynamic resources an app can use too (Theme.Primary, Theme.SurfaceContainer, ...).", _swatches);

		Loaded += (_, _) =>
		{
			GalleryThemes.Changed += OnThemeChanged;
			Refresh();
		};
		Unloaded += (_, _) => GalleryThemes.Changed -= OnThemeChanged;
		Refresh();
	}

	void OnThemeChanged(object? sender, EventArgs e) => Refresh();

	void Refresh()
	{
		var current = MauiThemes.Current;
		_about.Text = current is null
			? "The gallery's own look: its violet tokens, Bricolage Grotesque and Instrument Sans."
			: current.Description;

		_choices.Clear();
		foreach (var theme in GalleryThemes.Choices)
		{
			var picked = ReferenceEquals(theme, current);
			var button = new Button { Text = GalleryThemes.NameOf(theme) };
			if (!picked)
				button.StyleClass = ["secondary", "Outlined"];
			button.Clicked += (_, _) => GalleryThemes.Select(theme);
			_choices.Add(button);
		}

		_swatches.Clear();
		if (current is null)
		{
			_swatches.Add(Muted("Pick a theme to see its colors.", 15));
			return;
		}
		foreach (var (name, key) in Roles)
			_swatches.Add(Swatch(name, key));
	}

	static readonly (string Name, string Key)[] Roles =
	[
		("Background", ThemeKeys.Background),
		("Surface", ThemeKeys.Surface),
		("Container", ThemeKeys.SurfaceContainer),
		("Variant", ThemeKeys.SurfaceVariant),
		("On surface", ThemeKeys.OnSurface),
		("Secondary text", ThemeKeys.OnSurfaceVariant),
		("Outline", ThemeKeys.Outline),
		("Primary", ThemeKeys.Primary),
		("Primary container", ThemeKeys.PrimaryContainer),
		("Secondary", ThemeKeys.Secondary),
		("Error", ThemeKeys.Error),
		("Success", ThemeKeys.Success),
		("Warning", ThemeKeys.Warning),
	];

	static View Swatch(string name, string key)
	{
		var chip = new Border
		{
			WidthRequest = 56,
			HeightRequest = 40,
			StrokeThickness = 1,
			StrokeShape = new RoundRectangle { CornerRadius = 8 },
		};
		chip.SetDynamicResource(VisualElement.BackgroundColorProperty, key);
		chip.SetDynamicResource(Border.StrokeProperty, ThemeKeys.Brush(ThemeKeys.OutlineVariant));
		return new ContentView
		{
			Padding = new Thickness(0, 0, 12, 12),
			Content = new VerticalStackLayout
			{
				Spacing = 4,
				WidthRequest = 84,
				Children = { chip, Styled(new Label { Text = name, LineBreakMode = LineBreakMode.WordWrap }, "Caption") },
			},
		};
	}

	static T Styled<T>(T view, string styleClass) where T : VisualElement
	{
		view.StyleClass = [styleClass];
		return view;
	}
}

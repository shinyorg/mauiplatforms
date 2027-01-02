using Microsoft.Maui.Controls.Shapes;

namespace SampleWebOS;

/// <summary>The pieces the screens are made of: cards, rows of cards and the colour key hints.</summary>
static class Cards
{
	/// <summary>
	/// A 16:9 card: the artwork as an ImageButton (what the remote focuses and OK presses), a progress line for a title
	/// in progress, and the title and details below.
	/// </summary>
	public static View Landscape(Show show, Action<Show> open, Action<VisualElement>? focused = null, double width = 384)
	{
		var height = Math.Round(width * 9 / 16);
		var frame = Artwork(show, open, focused, width, height, out var image);
		if (Catalog.Progress.TryGetValue(show, out var progress))
		{
			var track = width - 40;
			frame.Add(new Grid
			{
				InputTransparent = true,
				VerticalOptions = LayoutOptions.End,
				Margin = new Thickness(20, 0, 20, 18),
				HeightRequest = 6,
				Children =
				{
					new BoxView { Color = Color.FromRgba(255, 255, 255, 0.3), CornerRadius = 3 },
					new BoxView { Color = Theme.Accent, CornerRadius = 3, WidthRequest = track * progress, HorizontalOptions = LayoutOptions.Start },
				},
			});
		}
		Theme.GrowOnFocus(image, frame, 1.07);
		return new VerticalStackLayout
		{
			Spacing = 6,
			WidthRequest = width,
			Children = { frame, Spacer(8), Theme.Text(show.Title, 24, bold: true), Theme.Text(show.Meta, 19, Theme.Faint) },
		};
	}

	/// <summary>A 2:3 poster card with the title written across the artwork.</summary>
	public static View Poster(Show show, Action<Show> open, Action<VisualElement>? focused = null)
	{
		const double width = 264, height = 396;
		var frame = Artwork(show, open, focused, width, height, out var image);
		frame.Add(new BoxView
		{
			InputTransparent = true,
			CornerRadius = 16,
			Background = new LinearGradientBrush(
				[new GradientStop(Colors.Transparent, 0.45f), new GradientStop(Color.FromRgba(0, 0, 0, 0.85), 1f)],
				new Point(0.5, 0), new Point(0.5, 1)),
		});
		frame.Add(new VerticalStackLayout
		{
			InputTransparent = true,
			VerticalOptions = LayoutOptions.End,
			Padding = new Thickness(20, 0, 20, 22),
			Spacing = 4,
			Children = { Theme.Text(show.Title, 28, bold: true), Theme.Text(show.Genre, 19, Theme.Muted) },
		});
		Theme.GrowOnFocus(image, frame, 1.07);
		return frame;
	}

	static Grid Artwork(Show show, Action<Show> open, Action<VisualElement>? focused, double width, double height, out ImageButton image)
	{
		image = new ImageButton
		{
			Source = show.Thumbnail,
			Aspect = Aspect.AspectFill,
			CornerRadius = 16,
			BackgroundColor = Theme.Surface,
			WidthRequest = width,
			HeightRequest = height,
		};
		SemanticProperties.SetDescription(image, show.Title);
		image.Clicked += (_, _) => open(show);
		if (focused is not null)
		{
			var button = image;
			image.Focused += (_, _) => focused(button);
		}
		return new Grid { WidthRequest = width, HeightRequest = height, Children = { image } };
	}

	/// <summary>A titled row of cards that scrolls sideways as focus moves along it.</summary>
	public static View Rail(string title, IEnumerable<View> cards)
	{
		var row = new HorizontalStackLayout { Spacing = 32, Padding = new Thickness(Theme.Gutter, 22) };
		foreach (var card in cards)
			row.Add(card);
		return new VerticalStackLayout
		{
			Children =
			{
				new Label { Text = title, FontSize = 32, FontAttributes = FontAttributes.Bold, TextColor = Theme.Foreground, Margin = new Thickness(Theme.Gutter, 0) },
				new ScrollView { Orientation = ScrollOrientation.Horizontal, HorizontalScrollBarVisibility = ScrollBarVisibility.Never, Content = row },
			},
		};
	}

	/// <summary>What the colour keys do on this screen.</summary>
	public static View KeyHints(params (Color Color, string Text)[] hints)
	{
		var row = new HorizontalStackLayout { Spacing = 44 };
		foreach (var (color, text) in hints)
		{
			row.Add(new HorizontalStackLayout
			{
				Spacing = 12,
				Children =
				{
					new Ellipse { Fill = new SolidColorBrush(color), WidthRequest = 22, HeightRequest = 22, VerticalOptions = LayoutOptions.Center },
					Theme.Text(text, 22, Theme.Muted),
				},
			});
		}
		return row;
	}

	public static readonly Color Red = Color.FromArgb("#E5484D");
	public static readonly Color Green = Color.FromArgb("#30A46C");
	public static readonly Color Yellow = Color.FromArgb("#F5D90A");
	public static readonly Color Blue = Color.FromArgb("#3E63DD");

	public static BoxView Spacer(double height) => new() { HeightRequest = height, Color = Colors.Transparent, InputTransparent = true };
}

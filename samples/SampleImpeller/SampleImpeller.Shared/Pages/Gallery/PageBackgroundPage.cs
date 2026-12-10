using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace SampleImpeller.Pages;

/// <summary>
/// A page colored by its BackgroundColor, behind a page-sized GraphicsView that only fills wave bands near the bottom
/// and leaves the rest transparent: the page's blue has to show through above the waves. The waves glide up into
/// place when the page opens, so the frames after the first repaint only what moved. IMPELLER_START_PAGE=page-background
/// opens it as a window's only page: a page that covers the whole surface.
/// </summary>
public class PageBackgroundPage : ContentPage
{
	public PageBackgroundPage()
	{
		Title = "Page Background";
		BackgroundColor = Color.FromArgb("#255AAB");
		SafeAreaEdges = SafeAreaEdges.None;

		Content = new Grid
		{
			SafeAreaEdges = SafeAreaEdges.None,
			Children =
			{
				(_waves = new GraphicsView
				{
					InputTransparent = true,
					HorizontalOptions = LayoutOptions.Fill,
					VerticalOptions = LayoutOptions.Fill,
					Drawable = new WavesDrawable(),
				}),
				new ScrollView
				{
					SafeAreaEdges = SafeAreaEdges.None,
					Content = new VerticalStackLayout
					{
						Padding = new Thickness(24, 64),
						Spacing = 12,
						Children =
						{
							new Label { Text = "Page background", FontSize = 40, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
							new Label
							{
								Text = "The page's BackgroundColor shows above the waves; the waves are a full-page GraphicsView that only fills the lower bands.",
								FontSize = 17,
								TextColor = Color.FromArgb("#D2DFF4"),
							},
						},
					},
				},
			},
		};
	}

	GraphicsView _waves = null!;
	bool _lifted;

	protected override void OnSizeAllocated(double width, double height)
	{
		base.OnSizeAllocated(width, height);
		if (_lifted || width <= 0 || height <= 0)
			return;
		_lifted = true;
		_waves.TranslationY = height * 0.3;
		_ = _waves.TranslateTo(0, 0, 650, Easing.CubicOut);
	}

	sealed class WavesDrawable : IDrawable
	{
		static readonly (double Baseline, Color Fill)[] Bands =
		[
			(0.55, Color.FromArgb("#2F6BC2")),
			(0.68, Color.FromArgb("#1F4F99")),
			(0.82, Color.FromArgb("#173E7C")),
		];

		public void Draw(ICanvas canvas, RectF dirtyRect)
		{
			var width = dirtyRect.Width;
			var height = dirtyRect.Height;
			foreach (var (baseline, fill) in Bands)
			{
				var path = new PathF();
				const int steps = 48;
				for (var i = 0; i <= steps; i++)
				{
					var x = width * i / steps;
					var y = (float)(height * baseline + 18 * Math.Sin(i / (double)steps * Math.PI * 3 + baseline * 10));
					if (i == 0)
						path.MoveTo(x, y);
					else
						path.LineTo(x, y);
				}
				path.LineTo(width, height);
				path.LineTo(0, height);
				path.Close();
				canvas.FillColor = fill;
				canvas.FillPath(path);
			}
		}
	}
}

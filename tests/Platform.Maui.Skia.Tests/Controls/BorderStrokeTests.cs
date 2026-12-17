using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Platform.Maui.Skia.Tests.Accessibility;
using SkiaSharp;

namespace Platform.Maui.Skia.Tests.Controls;

/// <summary>A Border's stroke lies inside its bounds, as on the native backends, and its content starts right under it.</summary>
[Collection("Skia app")]
public class BorderStrokeTests
{
	[Theory]
	[InlineData(0d)]
	[InlineData(6d)]
	public void TheStrokeLiesInsideTheBoundsAndTheContentMeetsIt(double cornerRadius)
	{
		// A bar across the top of the content, as a tab strip's accent: it meets the stroke with no gap.
		var bar = new BoxView { Color = Colors.Red, HeightRequest = 2, VerticalOptions = LayoutOptions.Start };
		var border = new Border
		{
			Stroke = Colors.Blue,
			StrokeThickness = 1,
			StrokeShape = new RoundRectangle { CornerRadius = cornerRadius },
			BackgroundColor = Colors.White,
			Margin = new Thickness(0, 10, 0, 0),
			Content = new Grid { Children = { bar } },
		};
		var root = TestSkiaApplication.Instance.Open(() => new ContentPage { BackgroundColor = Colors.Black, Content = border }, 200, 100);
		using var surface = SKSurface.Create(new SKImageInfo(200, 100, SKColorType.Rgba8888, SKAlphaType.Premul));
		root.RenderFrameRetained(surface.Canvas, contentPreserved: false);
		using var image = surface.Snapshot();
		using var bitmap = SKBitmap.FromImage(image);

		const int x = 100;
		Assert.Equal(SKColors.Black, bitmap.GetPixel(x, 9));
		Assert.Equal(SKColors.Blue, bitmap.GetPixel(x, 10));
		Assert.Equal(SKColors.Red, bitmap.GetPixel(x, 11));
		Assert.Equal(SKColors.Red, bitmap.GetPixel(x, 12));
		Assert.Equal(SKColors.White, bitmap.GetPixel(x, 13));
	}
}

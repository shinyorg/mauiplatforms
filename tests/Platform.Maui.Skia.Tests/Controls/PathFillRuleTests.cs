using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Platform.Maui.Skia.Tests.Accessibility;
using SkiaSharp;
using ShapePath = Microsoft.Maui.Controls.Shapes.Path;

namespace Platform.Maui.Skia.Tests.Controls;

/// <summary>A Path's geometry says how overlapping figures fill: EvenOdd (the default) leaves a hole, Nonzero doesn't.</summary>
[Collection("Skia app")]
public class PathFillRuleTests
{
	// Two squares drawn in the same direction, the smaller inside the larger.
	const string Squares = "M0 0L60 0L60 60L0 60Z M20 20L40 20L40 40L20 40Z";

	[Theory]
	[InlineData(FillRule.EvenOdd, true)]
	[InlineData(FillRule.Nonzero, false)]
	public void TheInnerFigureIsAHoleOnlyUnderEvenOdd(FillRule rule, bool hole)
	{
		var geometry = (PathGeometry)new PathGeometryConverter().ConvertFromInvariantString(Squares)!;
		geometry.FillRule = rule;
		var path = new ShapePath
		{
			Data = geometry,
			Fill = Brush.Red,
			WidthRequest = 60,
			HeightRequest = 60,
			HorizontalOptions = LayoutOptions.Start,
			VerticalOptions = LayoutOptions.Start,
		};
		var root = TestSkiaApplication.Instance.Open(() => new ContentPage { BackgroundColor = Colors.White, Content = path }, 100, 100);
		using var surface = SKSurface.Create(new SKImageInfo(100, 100, SKColorType.Rgba8888, SKAlphaType.Premul));
		root.RenderFrameRetained(surface.Canvas, contentPreserved: false);
		using var image = surface.Snapshot();
		using var bitmap = SKBitmap.FromImage(image);

		Assert.Equal(SKColors.Red, bitmap.GetPixel(10, 30));
		Assert.Equal(hole ? SKColors.White : SKColors.Red, bitmap.GetPixel(30, 30));
	}
}

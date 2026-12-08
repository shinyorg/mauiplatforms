using Microsoft.Maui.Platform.Skia.Controls;
using SkiaSharp;

namespace Platform.Maui.Skia.Tests.Controls;

public class ButtonImageTests
{
	[Fact]
	public void ImageRasterizedAtTwiceItsSizeMeasuresAtItsSizeInPoints()
	{
		// A 20 pt FontImageSource is rasterized at 40 px (scale 2).
		using var surface = SKSurface.Create(new SKImageInfo(40, 40));
		using var image = surface.Snapshot();
		var button = new SkiaButtonView { Padding = new(0), Image = image, ImageScale = 2 };

		Assert.Equal(20, button.Measure(double.PositiveInfinity, double.PositiveInfinity).Width);
	}
}

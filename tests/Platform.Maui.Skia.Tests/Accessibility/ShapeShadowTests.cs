using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using SkiaSharp;

namespace Platform.Maui.Skia.Tests.Accessibility;

/// <summary>A shadow cast as a blurred shape looks like the drop shadow layer it replaces.</summary>
[Collection("Skia app")]
public class ShapeShadowTests
{
	[Fact]
	public void ShapeShadowsMatchDropShadows()
	{
		var stack = new VerticalStackLayout { Padding = 24, Spacing = 24, BackgroundColor = Colors.WhiteSmoke };
		stack.Children.Add(Card(new RoundRectangle { CornerRadius = 16 }, null));
		stack.Children.Add(Card(new Microsoft.Maui.Controls.Shapes.Rectangle(), Colors.LightGray));
		stack.Children.Add(Card(new RoundRectangle { CornerRadius = new CornerRadius(4, 20, 20, 4) }, Colors.SteelBlue));
		stack.Children.Add(Card(new Ellipse(), null));
		var root = TestSkiaApplication.Instance.Open(() => new ContentPage { Content = stack }, 400, 800);
		TestSkiaApplication.Settle(root);

		SKImage Render(bool shapes)
		{
			SkiaRenderDebug.ShapeShadows = shapes;
			try
			{
				SKImage? image = null;
				SkiaView.WithoutPictures(() => image = root.Snapshot(1));
				return image!;
			}
			finally
			{
				SkiaRenderDebug.ShapeShadows = true;
			}
		}

		using var shape = Render(true);
		using var layer = Render(false);
		using var a = SKBitmap.FromImage(shape);
		using var b = SKBitmap.FromImage(layer);
		var worst = 0;
		for (var y = 0; y < a.Height; y++)
		{
			for (var x = 0; x < a.Width; x++)
			{
				var p = a.GetPixel(x, y);
				var q = b.GetPixel(x, y);
				worst = Math.Max(worst, Math.Max(Math.Max(Math.Abs(p.Red - q.Red), Math.Abs(p.Green - q.Green)), Math.Abs(p.Blue - q.Blue)));
			}
		}
		if (Environment.GetEnvironmentVariable("SHADOW_TEST_OUT") is { Length: > 0 } folder)
		{
			File.WriteAllBytes(System.IO.Path.Combine(folder, "shape.png"), shape.Encode(SKEncodedImageFormat.Png, 100).ToArray());
			File.WriteAllBytes(System.IO.Path.Combine(folder, "layer.png"), layer.Encode(SKEncodedImageFormat.Png, 100).ToArray());
		}
		// Blur kernels differ a little (an analytic blur against a layer's Gaussian): a few levels, nothing visible.
		Assert.True(worst <= 12, $"the shape shadow differs from the drop shadow by up to {worst} levels");
	}

	static Border Card(Shape shape, Color? stroke) => new()
	{
		StrokeShape = shape,
		Stroke = stroke,
		StrokeThickness = stroke is null ? 0 : 2,
		BackgroundColor = Colors.White,
		HeightRequest = 100,
		Shadow = new Shadow { Radius = 12, Offset = new Point(0, 4), Brush = Colors.Black, Opacity = 0.35f },
		Content = new Label { Text = "Card", Margin = 12 },
	};
}

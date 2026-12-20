using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Platform.Maui.Skia.Tests.Accessibility;
using SkiaSharp;

namespace Platform.Maui.Skia.Tests.Controls;

/// <summary>What an IDrawable draws under <see cref="ICanvas.Scale"/> is scaled: position, size and stroke alike.</summary>
[Collection("Skia app")]
public class GraphicsViewScaleTests
{
	/// <summary>A cross from 6 to 18 in a 24-unit box, fitted to the view, as a vector icon draws itself.</summary>
	class Cross(bool nested) : IDrawable
	{
		public void Draw(ICanvas canvas, RectF rect)
		{
			canvas.StrokeColor = Colors.Red;
			canvas.StrokeSize = 2;
			canvas.Scale(rect.Width / 24, rect.Height / 24);
			if (nested)
			{
				// Out to the pivot, doubled and halved again, and back: nothing moves.
				canvas.SaveState();
				canvas.Translate(12, 12);
				canvas.Scale(2, 2);
				canvas.Scale(.5f, .5f);
				canvas.Translate(-12, -12);
			}
			canvas.DrawLine(6, 6, 18, 18);
			canvas.DrawLine(18, 6, 6, 18);
			if (nested)
				canvas.RestoreState();
		}
	}

	[Theory]
	[InlineData(12, false)]
	[InlineData(12, true)]
	[InlineData(24, false)]
	[InlineData(48, true)]
	public void AnIconFillsItsViewAndStaysCentered(int size, bool nested)
	{
		var view = new GraphicsView
		{
			Drawable = new Cross(nested),
			WidthRequest = size,
			HeightRequest = size,
			HorizontalOptions = LayoutOptions.Center,
			VerticalOptions = LayoutOptions.Center,
		};
		var root = TestSkiaApplication.Instance.Open(() => new ContentPage { BackgroundColor = Colors.White, Content = view }, 100, 100);
		using var surface = SKSurface.Create(new SKImageInfo(100, 100, SKColorType.Rgba8888, SKAlphaType.Premul));
		root.RenderFrameRetained(surface.Canvas, contentPreserved: false);
		using var image = surface.Snapshot();
		using var bitmap = SKBitmap.FromImage(image);

		var inked = Enumerable.Range(0, 100 * 100).Where(i => bitmap.GetPixel(i % 100, i / 100) != SKColors.White).ToList();
		var (left, right) = (inked.Min(i => i % 100), inked.Max(i => i % 100) + 1);
		var (top, bottom) = (inked.Min(i => i / 100), inked.Max(i => i / 100) + 1);

		Assert.Equal(50, (left + right) / 2d);
		Assert.Equal(50, (top + bottom) / 2d);
		// Half the box, and the stroke's ends.
		Assert.InRange(right - left, size / 2, size / 2 + size / 12 + 2);
	}
}

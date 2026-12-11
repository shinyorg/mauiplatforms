using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Controls;
using SkiaSharp;

namespace Platform.Maui.Skia.Tests.Controls;

/// <summary>The picker field's frame per platform look (SkiaControlStyle.PickerFrame) and ShowFrame.</summary>
public class PickerFrameTests
{
	sealed class Field : SkiaPickerFieldView
	{
		public void DrawFrame(SKCanvas canvas) => DrawBackground(canvas);
	}

	const int Width = 200;
	const int Height = 48;

	static SKBitmap Draw(SkiaControlLook look, bool showFrame = true)
	{
		var light = SkiaTheme.Light;
		try
		{
			SkiaTheme.Light = light with { Controls = SkiaControlStyle.For(look, dark: false) };
			var field = new Field { Frame = new Rect(0, 0, Width, Height), ShowFrame = showFrame };
			var bitmap = new SKBitmap(Width, Height);
			using var canvas = new SKCanvas(bitmap);
			canvas.Clear(SKColors.Transparent);
			field.DrawFrame(canvas);
			return bitmap;
		}
		finally
		{
			SkiaTheme.Light = light;
		}
	}

	[Fact]
	public void DrawnLookOutlinesAFilledBox()
	{
		using var bitmap = Draw(SkiaControlLook.Drawn);
		Assert.NotEqual(0, bitmap.GetPixel(Width / 2, Height / 2).Alpha);
		Assert.NotEqual(0, bitmap.GetPixel(Width / 2, 0).Alpha);
	}

	[Fact]
	public void iOSLookIsAnOpaqueBoxWithAHairlineEdge()
	{
		using var bitmap = Draw(SkiaControlLook.iOS);
		Assert.Equal(SKColors.White, bitmap.GetPixel(Width / 2, Height / 2));
		// A half-point edge: drawn at the top, nothing a point inside it but the fill.
		Assert.NotEqual(SKColors.White, bitmap.GetPixel(Width / 2, 0));
		Assert.Equal(SKColors.White, bitmap.GetPixel(Width / 2, 1));
	}

	[Fact]
	public void AndroidLookIsAnUnderlineWithoutABox()
	{
		using var bitmap = Draw(SkiaControlLook.Android);
		Assert.Equal(0, bitmap.GetPixel(Width / 2, Height / 2).Alpha);
		Assert.Equal(0, bitmap.GetPixel(Width / 2, 0).Alpha);
		Assert.Equal(0, bitmap.GetPixel(0, Height - 9).Alpha);
		Assert.NotEqual(0, bitmap.GetPixel(Width / 2, Height - 9).Alpha);
	}

	[Theory]
	[InlineData(SkiaControlLook.Drawn)]
	[InlineData(SkiaControlLook.iOS)]
	[InlineData(SkiaControlLook.Android)]
	public void ShowFrameFalseDrawsNoFrame(SkiaControlLook look)
	{
		using var bitmap = Draw(look, showFrame: false);
		var drawn = Enumerable.Range(0, Height).SelectMany(y => Enumerable.Range(0, Width).Select(x => bitmap.GetPixel(x, y))).Any(c => c.Alpha != 0);
		Assert.False(drawn);
	}
}

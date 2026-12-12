using Microsoft.Maui;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Controls;
using SkiaSharp;

namespace Platform.Maui.Skia.Tests.Controls;

/// <summary>
/// The text fields' frames per platform look (SkiaControlStyle.EntryFrame / EditorFrame / SearchBarFrame), theming them
/// away (WithoutFieldFrames) and ShowFrame.
/// </summary>
public class FieldFrameTests
{
	sealed class Field : SkiaTextBoxView
	{
		public void DrawFrame(SKCanvas canvas) => DrawBackground(canvas);
	}

	const int Width = 240;
	const int Height = 70;

	static T WithControls<T>(SkiaControlStyle controls, Func<T> action)
	{
		var light = SkiaTheme.Light;
		try
		{
			SkiaTheme.Light = light with { Controls = controls };
			return action();
		}
		finally
		{
			SkiaTheme.Light = light;
		}
	}

	static SKBitmap Draw(SkiaControlStyle controls, SkiaTextFieldKind kind, bool showFrame = true) => WithControls(controls, () =>
	{
		var field = new Field { FieldKind = kind, Frame = new Rect(0, 0, Width, Height), ShowFrame = showFrame };
		var bitmap = new SKBitmap(Width, Height);
		using var canvas = new SKCanvas(bitmap);
		canvas.Clear(SKColors.Transparent);
		field.DrawFrame(canvas);
		return bitmap;
	});

	static SKBitmap Draw(SkiaControlLook look, SkiaTextFieldKind kind, bool showFrame = true)
		=> Draw(SkiaControlStyle.For(look, dark: false), kind, showFrame);

	static bool AnythingDrawn(SKBitmap bitmap)
		=> Enumerable.Range(0, bitmap.Height).SelectMany(y => Enumerable.Range(0, bitmap.Width).Select(x => bitmap.GetPixel(x, y))).Any(c => c.Alpha != 0);

	[Theory]
	[InlineData(SkiaTextFieldKind.Entry)]
	[InlineData(SkiaTextFieldKind.Editor)]
	[InlineData(SkiaTextFieldKind.SearchBar)]
	public void DrawnLookOutlinesAFilledBox(SkiaTextFieldKind kind)
	{
		using var bitmap = Draw(SkiaControlLook.Drawn, kind);
		Assert.NotEqual(0, bitmap.GetPixel(Width / 2, Height / 2).Alpha);
		Assert.NotEqual(0, bitmap.GetPixel(Width / 2, 0).Alpha);
	}

	[Fact]
	public void iOSEntryIsAnOpaqueBoxWithAHairlineEdge()
	{
		using var bitmap = Draw(SkiaControlLook.iOS, SkiaTextFieldKind.Entry);
		Assert.Equal(SKColors.White, bitmap.GetPixel(Width / 2, Height / 2));
		Assert.NotEqual(SKColors.White, bitmap.GetPixel(Width / 2, 0));
		Assert.Equal(SKColors.White, bitmap.GetPixel(Width / 2, 1));
	}

	[Fact]
	public void iOSEditorHasNoFrame()
	{
		using var bitmap = Draw(SkiaControlLook.iOS, SkiaTextFieldKind.Editor);
		Assert.False(AnythingDrawn(bitmap));
	}

	[Fact]
	public void iOSSearchBarIsAnInsetCapsuleWithAMagnifyingGlass()
	{
		using var bitmap = Draw(SkiaControlLook.iOS, SkiaTextFieldKind.SearchBar);
		// The bar around the field is clear; the capsule's corners are round.
		Assert.Equal(0, bitmap.GetPixel(Width / 2, 4).Alpha);
		Assert.Equal(0, bitmap.GetPixel(4, Height / 2).Alpha);
		Assert.Equal(0, bitmap.GetPixel(12, 12).Alpha);
		Assert.Equal(new SKColor(0xFA, 0xFA, 0xFA), bitmap.GetPixel(Width / 2, Height / 2));
		// The glass's lens, left of the text.
		var lens = Enumerable.Range(14, 22).SelectMany(x => Enumerable.Range(20, 30).Select(y => bitmap.GetPixel(x, y)));
		Assert.Contains(lens, c => c.Red < 0x80);
	}

	[Theory]
	[InlineData(SkiaTextFieldKind.Entry)]
	[InlineData(SkiaTextFieldKind.Editor)]
	public void AndroidFieldsAreAnUnderlineWithoutABox(SkiaTextFieldKind kind)
	{
		using var bitmap = Draw(SkiaControlLook.Android, kind);
		Assert.Equal(0, bitmap.GetPixel(Width / 2, Height / 2).Alpha);
		Assert.Equal(0, bitmap.GetPixel(Width / 2, 0).Alpha);
		Assert.Equal(0, bitmap.GetPixel(0, Height - 9).Alpha);
		Assert.NotEqual(0, bitmap.GetPixel(Width / 2, Height - 9).Alpha);
	}

	[Fact]
	public void AndroidSearchBarUnderlinesAfterItsMagnifyingGlass()
	{
		using var bitmap = Draw(SkiaControlLook.Android, SkiaTextFieldKind.SearchBar);
		Assert.Equal(0, bitmap.GetPixel(30, Height - 9).Alpha);
		Assert.NotEqual(0, bitmap.GetPixel(Width / 2, Height - 9).Alpha);
		var glass = Enumerable.Range(14, 20).SelectMany(x => Enumerable.Range(Height / 2 - 12, 24).Select(y => bitmap.GetPixel(x, y)));
		Assert.Contains(glass, c => c.Alpha != 0);
	}

	[Theory]
	[InlineData(SkiaControlLook.Drawn, SkiaTextFieldKind.Entry)]
	[InlineData(SkiaControlLook.Drawn, SkiaTextFieldKind.Editor)]
	[InlineData(SkiaControlLook.Drawn, SkiaTextFieldKind.SearchBar)]
	[InlineData(SkiaControlLook.iOS, SkiaTextFieldKind.Entry)]
	[InlineData(SkiaControlLook.iOS, SkiaTextFieldKind.Editor)]
	[InlineData(SkiaControlLook.iOS, SkiaTextFieldKind.SearchBar)]
	[InlineData(SkiaControlLook.Android, SkiaTextFieldKind.Entry)]
	[InlineData(SkiaControlLook.Android, SkiaTextFieldKind.Editor)]
	[InlineData(SkiaControlLook.Android, SkiaTextFieldKind.SearchBar)]
	public void ShowFrameFalseDrawsNoFrame(SkiaControlLook look, SkiaTextFieldKind kind)
	{
		using var bitmap = Draw(look, kind, showFrame: false);
		Assert.False(AnythingDrawn(bitmap));
	}

	[Theory]
	[InlineData(SkiaControlLook.Drawn, SkiaTextFieldKind.Entry)]
	[InlineData(SkiaControlLook.Drawn, SkiaTextFieldKind.Editor)]
	[InlineData(SkiaControlLook.iOS, SkiaTextFieldKind.Entry)]
	[InlineData(SkiaControlLook.Android, SkiaTextFieldKind.Entry)]
	[InlineData(SkiaControlLook.Android, SkiaTextFieldKind.Editor)]
	public void ThemedAwayFieldsDrawNoFrame(SkiaControlLook look, SkiaTextFieldKind kind)
	{
		using var bitmap = Draw(SkiaControlStyle.For(look, dark: false).WithoutFieldFrames(), kind);
		Assert.False(AnythingDrawn(bitmap));
	}

	[Theory]
	[InlineData(SkiaControlLook.iOS)]
	[InlineData(SkiaControlLook.Android)]
	public void ThemedAwaySearchBarKeepsOnlyItsMagnifyingGlass(SkiaControlLook look)
	{
		using var bitmap = Draw(SkiaControlStyle.For(look, dark: false).WithoutFieldFrames(), SkiaTextFieldKind.SearchBar);
		Assert.Equal(0, bitmap.GetPixel(Width / 2, Height / 2).Alpha);
		Assert.Equal(0, bitmap.GetPixel(Width / 2, Height - 9).Alpha);
		Assert.True(AnythingDrawn(bitmap));
	}

	[Fact]
	public void WithoutFieldFramesDropsEveryFrame()
	{
		var style = SkiaControlStyle.For(SkiaControlLook.iOS, dark: false).WithoutFieldFrames();
		Assert.All(new[] { style.EntryFrame, style.EditorFrame, style.SearchBarFrame, style.PickerFrame }, f => Assert.Equal(SkiaFieldFrame.None, f.Kind));
	}

	[Fact]
	public void iOSSearchBarIsAsTallAsUISearchBar() => WithControls(SkiaControlStyle.For(SkiaControlLook.iOS, dark: false), () =>
	{
		var field = new Field { FieldKind = SkiaTextFieldKind.SearchBar };
		Assert.Equal(70, field.Measure(300, double.PositiveInfinity).Height);
		// A bare text area takes neither the frame's height nor its padding.
		field.ShowFrame = false;
		Assert.True(field.Measure(300, double.PositiveInfinity).Height < 70);
		return 0;
	});

	[Fact]
	public void AppPaddingWinsOverTheFrameStyles() => WithControls(SkiaControlStyle.For(SkiaControlLook.Android, dark: false), () =>
	{
		var styled = new Field().Measure(300, double.PositiveInfinity).Height;
		var padded = new Field { Padding = new Thickness(0) }.Measure(300, double.PositiveInfinity).Height;
		Assert.True(padded < styled);
		return 0;
	});
}

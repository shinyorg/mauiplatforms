using Microsoft.Maui.Platform.Skia.Text;
using SkiaSharp;

namespace Platform.Maui.Skia.Tests.Text;

/// <summary>
/// Renders a sheet of shaped and bidi lines (with carets and a selection) to a CPU surface. Always renders, so drawing
/// is exercised; set TEXT_SNAPSHOT_DIR to keep the PNG for a look.
/// </summary>
public class TextSnapshotTests
{
	static readonly string[] Lines =
	[
		"office affluent fjord — AVATAR Toward",
		"مرحبا بالعالم — السلام عليكم",
		"שלום עולם! (Hello world) 2026",
		"The word שלום means peace.",
		"नमस्ते दुनिया — क्षत्रिय",
		"สวัสดีชาวโลก น้ำใจ",
		"👨‍👩‍👧 🇯🇵 👍🏽 ❤️‍🔥 你好，世界",
	];

	[Fact]
	public void RendersShapingSheet()
	{
		_ = TestFonts.OpenSansFace;
		const int width = 900;
		var style = TestFonts.Style(26) with { FontFamily = null };
		var layouts = Lines.Select(text => new TextLayout(text, style, new TextLayoutOptions())).ToList();
		var mixed = new TextLayout("abc אבג def", style with { FontFamily = TestFonts.OpenSans }, new TextLayoutOptions());
		var rtlFlow = new TextLayout("Hello, world!", style, new TextLayoutOptions { IsRightToLeft = true });
		var height = (int)(layouts.Sum(l => l.Size.Height + 12) + mixed.Size.Height * 2 + rtlFlow.Size.Height + 80);

		using var surface = SKSurface.Create(new SKImageInfo(width, height));
		var canvas = surface.Canvas;
		canvas.Clear(SKColors.White);
		var y = 20f;
		foreach (var layout in layouts)
		{
			layout.Draw(canvas, 20, y, width - 40);
			y += (float)layout.Size.Height + 12;
		}

		// FlowDirection right to left: aligned right, the "!" on the left.
		rtlFlow.Draw(canvas, 20, y, width - 40);
		y += (float)rtlFlow.Size.Height + 12;

		// A selection across the direction change (two pieces) and every caret stop of the mixed line.
		using var selection = new SKPaint { Color = new SKColor(0x33, 0x88, 0xFF, 0x55) };
		foreach (var rect in mixed.SelectionRects(2, 5, float.PositiveInfinity))
			canvas.DrawRect(new SKRect(20 + (float)rect.Left, y + (float)rect.Top, 20 + (float)rect.Right, y + (float)rect.Bottom), selection);
		mixed.Draw(canvas, 20, y, float.PositiveInfinity);
		y += (float)mixed.Size.Height + 8;
		mixed.Draw(canvas, 20, y, float.PositiveInfinity);
		using var caret = new SKPaint { Color = SKColors.Red, StrokeWidth = 1 };
		for (var i = 0; i <= mixed.Text.Length; i++)
		{
			var bounds = mixed.CaretBounds(i, float.PositiveInfinity);
			canvas.DrawLine(20 + (float)bounds.X, y + (float)bounds.Top, 20 + (float)bounds.X, y + (float)bounds.Bottom, caret);
		}

		using var image = surface.Snapshot();
		using var png = image.Encode(SKEncodedImageFormat.Png, 100);
		Assert.True(png.Size > 1000);
		if (Environment.GetEnvironmentVariable("TEXT_SNAPSHOT_DIR") is { Length: > 0 } dir)
		{
			Directory.CreateDirectory(dir);
			using var file = File.Create(Path.Combine(dir, "text-shaping-sheet.png"));
			png.SaveTo(file);
		}
	}
}

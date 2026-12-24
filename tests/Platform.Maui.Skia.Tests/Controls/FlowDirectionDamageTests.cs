using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Platform.Maui.Skia.Tests.Accessibility;
using SkiaSharp;

namespace Platform.Maui.Skia.Tests.Controls;

/// <summary>
/// Turning a layout right to left mirrors what its descendants draw (a slider's track fills from the other end): the
/// retained frame repaints them, and their recorded pictures go, so it equals a whole frame.
/// </summary>
[Collection("Skia app")]
public class FlowDirectionDamageTests
{
	static int Differences(SKSurface retained, SkiaRoot root)
	{
		using var partial = retained.Snapshot();
		SKImage? reference = null;
		SkiaView.WithoutPictures(() => reference = root.Snapshot(1));
		using var whole = reference!;
		using var a = SKBitmap.FromImage(partial);
		using var b = SKBitmap.FromImage(whole);
		var count = 0;
		for (var y = 0; y < a.Height; y++)
		{
			for (var x = 0; x < a.Width; x++)
			{
				var p = a.GetPixel(x, y);
				var q = b.GetPixel(x, y);
				var delta = Math.Max(Math.Max(Math.Abs(p.Red - q.Red), Math.Abs(p.Green - q.Green)), Math.Abs(p.Blue - q.Blue));
				count += delta > 24 ? 1 : 0;
			}
		}
		return count;
	}

	[Fact]
	public void FlippingTheFlowDirectionRepaintsTheDescendants()
	{
		var slider = new Slider { Minimum = 0, Maximum = 1, Value = 0.25, MinimumTrackColor = Colors.Red, MaximumTrackColor = Colors.Blue };
		var layout = new VerticalStackLayout { Padding = 20, Children = { slider, new Label { Text = "Below" } } };
		var root = TestSkiaApplication.Instance.Open(() => new ContentPage { BackgroundColor = Colors.White, Content = layout }, 400, 300);
		using var surface = SKSurface.Create(new SKImageInfo(400, 300, SKColorType.Rgba8888, SKAlphaType.Premul));
		root.RenderFrameRetained(surface.Canvas, contentPreserved: false);

		void Frame(string what)
		{
			TestSkiaApplication.Settle(root);
			var damage = root.RenderFrameRetained(surface.Canvas, contentPreserved: true);
			var diff = Differences(surface, root);
			Assert.True(diff == 0, $"{what}: the partial frame differs from a whole one in {diff} pixels (damage {damage.Bounds})");
		}

		// Idle frames: the slider gets recorded.
		for (var i = 0; i < 4; i++)
			Frame($"idle {i}");
		layout.FlowDirection = FlowDirection.RightToLeft;
		Frame("right to left");
		for (var i = 0; i < 3; i++)
			Frame($"idle after {i}");
		layout.FlowDirection = FlowDirection.LeftToRight;
		Frame("left to right again");

		// On the node alone, as a handler or a control sets it: nothing else invalidates the slider, which matches it.
		var node = (SkiaView)layout.Handler!.PlatformView!;
		for (var i = 0; i < 4; i++)
			Frame($"idle again {i}");
		node.FlowDirection = FlowDirection.RightToLeft;
		Frame("the node right to left");
		node.FlowDirection = FlowDirection.LeftToRight;
		Frame("the node left to right");
	}
}

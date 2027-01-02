using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Controls;

namespace SampleGallery;

/// <summary>
/// Drives a window with synthesized input, as its host would deliver it, to measure and check dirty-region repaint:
/// <list type="bullet">
/// <item>SKIA_BENCH=idle: lets the page animate by itself (the home page draws a moving wave).</item>
/// <item>SKIA_BENCH=caret: focuses the page's first text field and lets the caret blink (run with SKIA_FRAME_STATS=1).</item>
/// <item>SKIA_BENCH=hover: moves the pointer on and off the page's first button, 20 times a second.</item>
/// <item><see cref="Sweep"/>: hovers a grid of points over the window and scrolls under it (the tour's damage check).</item>
/// </list>
/// </summary>
public static class SkiaDamageBench
{
	public static void Run(SkiaRoot root, IDispatcher dispatcher, string scenario, TimeSpan duration, Action done)
	{
		Console.Error.WriteLine($"[bench] {scenario} for {duration.TotalSeconds:0}s (damage tracking {(SkiaRenderDebug.DamageTracking ? "on" : "off")})");
		if (scenario == "idle")
		{
			// Whatever the page animates by itself (the home page's wave).
			SkiaFrameStats.FlushAll();
			dispatcher.DispatchDelayed(duration, () => Finish(done));
			return;
		}

		if (scenario == "caret")
		{
			var field = Find<SkiaTextBoxView>(root);
			if (field is null)
			{
				Console.Error.WriteLine("[bench] no text field on this page");
				done();
				return;
			}
			root.Focus(field);
			// The focus change itself repaints the field: start counting after it.
			dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(300), () =>
			{
				SkiaFrameStats.FlushAll();
				dispatcher.DispatchDelayed(duration, () => Finish(done));
			});
			return;
		}

		if (scenario == "hover")
		{
			var button = Find<SkiaButtonView>(root);
			if (button is null)
			{
				Console.Error.WriteLine("[bench] no button on this page");
				done();
				return;
			}
			var bounds = button.BoundsInRoot();
			var inside = bounds.Center;
			var outside = new Point(bounds.Center.X, bounds.Bottom + 6);
			var on = false;
			var end = DateTime.UtcNow + duration;
			SkiaFrameStats.FlushAll();
			void Step()
			{
				if (DateTime.UtcNow >= end)
				{
					Finish(done);
					return;
				}
				on = !on;
				root.OnPointerMoved(1, on ? inside : outside, SkiaPointerDevice.Mouse, SkiaPointerButtons.None, SkiaKeyModifiers.None);
				dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(50), Step);
			}
			Step();
			return;
		}

		Console.Error.WriteLine($"[bench] unknown scenario {scenario}");
		done();
	}

	static void Finish(Action done)
	{
		SkiaFrameStats.FlushAll();
		done();
	}

	/// <summary>
	/// Hovers every <paramref name="step"/> units across the window (pointer enter/exit repaints, tooltips aside), then
	/// scrolls down and back up in the middle of the content: with SKIA_DEBUG_DAMAGE=verify each frame is checked.
	/// </summary>
	public static void Sweep(SkiaRoot root, IDispatcher dispatcher, double step, Action done)
	{
		var points = new List<Point>();
		for (var y = step / 2; y < root.Height; y += step)
		{
			for (var x = step / 2; x < root.Width; x += step)
				points.Add(new Point(x, y));
		}
		var middle = new Point(root.Width * 0.65, root.Height * 0.6);
		var index = 0;
		var wheel = 0;
		void Next()
		{
			if (index < points.Count)
			{
				root.OnPointerMoved(1, points[index++], SkiaPointerDevice.Mouse, SkiaPointerButtons.None, SkiaKeyModifiers.None);
				dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(12), Next);
				return;
			}
			if (wheel < 16)
			{
				var down = wheel < 8;
				root.OnPointerWheel(middle, new Vector2(0, down ? 60 : -60), SkiaKeyModifiers.None);
				wheel++;
				dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(40), Next);
				return;
			}
			root.OnPointerExitedWindow();
			dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(300), done);
		}
		Next();
	}

	static T? Find<T>(SkiaView view) where T : SkiaView
	{
		if (view is T match && view.IsVisible && view.Width > 0 && view.BoundsInRoot().IntersectsWith(view.Root!.Bounds))
			return match;
		return view.Children.Select(Find<T>).FirstOrDefault(found => found is not null);
	}
}

using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Controls;
using Platform.Maui.Skia.Tests.Accessibility;
using SkiaSharp;

namespace Platform.Maui.Skia.Tests.Controls;

/// <summary>The rubber band, the spring and the fling bounce (<see cref="SkiaOverscroll"/>), one axis at a time.</summary>
public class OverscrollMathTests
{
	static readonly SkiaOverscrollStyle Apple = SkiaOverscrollStyle.Apple;
	static readonly SkiaOverscrollStyle Desktop = SkiaOverscrollStyle.Desktop;

	[Fact]
	public void ResistanceStartsAtItsSlopeAndNeverReachesTheLimit()
	{
		// UIKit's rubber band: slope 0.55 at the edge, tending to the viewport.
		Assert.Equal(0.55, SkiaOverscroll.Resist(0.01, 800, Apple) / 0.01, 2);
		Assert.Equal(0, SkiaOverscroll.Resist(0, 800, Apple));
		Assert.Equal(0, SkiaOverscroll.Resist(-50, 800, Apple));
		var previous = 0.0;
		foreach (var pull in new[] { 10.0, 50, 100, 200, 400, 800, 5000, 1e6 })
		{
			var shown = SkiaOverscroll.Resist(pull, 800, Apple);
			Assert.True(shown > previous, $"a longer pull ({pull}) shows farther");
			Assert.True(shown < pull, "the content moves less than the finger");
			Assert.True(shown < 800, "never past the limit");
			previous = shown;
		}
		// The slight bounce of the desktop hosts stays within 8% of the viewport.
		Assert.True(SkiaOverscroll.Resist(10000, 800, Desktop) < 0.08 * 800);
		Assert.True(SkiaOverscroll.Resist(200, 800, Desktop) < SkiaOverscroll.Resist(200, 800, Apple));
	}

	[Theory]
	[InlineData(1)]
	[InlineData(25)]
	[InlineData(120)]
	[InlineData(600)]
	public void UnresistInvertsResist(double pull)
	{
		foreach (var style in new[] { Apple, SkiaOverscrollStyle.Android, Desktop })
		{
			var shown = SkiaOverscroll.Resist(pull, 700, style);
			Assert.Equal(pull, SkiaOverscroll.Unresist(shown, 700, style), 6);
		}
	}

	[Fact]
	public void VisibleAndRawOffsetsRoundTripOnBothEdges()
	{
		const double max = 1200;
		foreach (var raw in new[] { -300.0, -20, 0, 450, max, max + 20, max + 300 })
		{
			var visible = SkiaOverscroll.ToVisible(raw, max, 800, Apple);
			Assert.Equal(raw, SkiaOverscroll.ToRaw(visible, max, 800, Apple), 6);
			if (raw is >= 0 and <= max)
				Assert.Equal(raw, visible);
			else
				Assert.True(Math.Abs(visible - Math.Clamp(raw, 0, max)) < Math.Abs(raw - Math.Clamp(raw, 0, max)));
		}
		// Without a style (overscroll off) offsets clamp.
		Assert.Equal(0, SkiaOverscroll.ToVisible(-40, max, 800, null));
		Assert.Equal(max, SkiaOverscroll.ToVisible(max + 40, max, 800, null));
	}

	[Fact]
	public void SpringReturnsWithoutOvershootFromRest()
	{
		double x = -120, v = 0;
		var t = 0.0;
		while (t < 2)
		{
			(x, v) = SkiaOverscroll.Spring(x, v, Apple.Stiffness, 1 / 60.0);
			t += 1 / 60.0;
			Assert.True(x <= 0, "critically damped: it never crosses the edge from rest");
		}
		Assert.True(Math.Abs(x) < 0.5);
	}

	[Fact]
	public void SpringStepsComposeLikeOneStep()
	{
		// The closed form: two half steps land where one whole step does, so frame timing doesn't change the motion.
		var whole = SkiaOverscroll.Spring(-80, 300, 11, 0.1);
		var half = SkiaOverscroll.Spring(-80, 300, 11, 0.05);
		var twice = SkiaOverscroll.Spring(half.Displacement, half.Velocity, 11, 0.05);
		Assert.Equal(whole.Displacement, twice.Displacement, 6);
		Assert.Equal(whole.Velocity, twice.Velocity, 6);
	}

	[Fact]
	public void FlingBounceIsCappedPerPlatform()
	{
		foreach (var style in new[] { Apple, SkiaOverscrollStyle.Android, Desktop })
		{
			var v = SkiaOverscroll.BounceVelocity(-50000, 800, style);
			Assert.Equal(style.FlingBounceLimit * 800, SkiaOverscroll.BouncePeak(v, style), 6);
			// A slow fling bounces with its own speed.
			Assert.Equal(200, SkiaOverscroll.BounceVelocity(200, 800, style));
		}
	}

	/// <summary>Runs <see cref="SkiaOverscroll.Step"/> at 60 fps until the axis rests; returns the extremes it went through.</summary>
	static (double Min, double Max, double End, double Seconds) Run(double offset, double velocity, double max, SkiaOverscrollStyle? style)
	{
		double lo = offset, hi = offset, t = 0;
		var settled = false;
		while (!settled && t < 10)
		{
			(offset, velocity, settled) = SkiaOverscroll.Step(offset, velocity, max, 800, style, 1 / 60.0);
			lo = Math.Min(lo, offset);
			hi = Math.Max(hi, offset);
			t += 1 / 60.0;
		}
		return (lo, hi, offset, t);
	}

	[Fact]
	public void FlingIntoTheTopBouncesPastItAndSettlesThere()
	{
		var (min, _, end, seconds) = Run(300, -6000, 2000, Apple);
		Assert.True(min < -5, $"the fling carried past the top ({min})");
		Assert.True(min >= -Apple.FlingBounceLimit * 800 - 1, $"no farther than the cap ({min})");
		Assert.Equal(0, end);
		Assert.True(seconds < 3);
	}

	[Fact]
	public void FlingIntoTheEndBouncesPastItAndSettlesThere()
	{
		var (_, max, end, _) = Run(1700, 6000, 2000, Desktop);
		Assert.True(max > 2000, "past the end");
		Assert.True(max <= 2000 + Desktop.FlingBounceLimit * 800 + 1, "a slight bounce");
		Assert.Equal(2000, end);
	}

	[Fact]
	public void WithoutOverscrollAFlingStopsAtTheEdge()
	{
		var (min, _, end, _) = Run(300, -6000, 2000, null);
		Assert.Equal(0, min);
		Assert.Equal(0, end);
	}

	[Fact]
	public void ReleasedPastTheEdgeSpringsBack()
	{
		var (min, max, end, _) = Run(-90, 0, 2000, Apple);
		Assert.Equal(-90, min);
		Assert.True(max <= 0, "no overshoot into the content");
		Assert.Equal(0, end);
	}

	[Fact]
	public void FlickedBackInwardScrollsOnIntoTheContent()
	{
		// Past the top, flicked up (toward the content) hard: it crosses the edge and keeps flinging inside.
		var (_, max, end, _) = Run(-60, 4000, 2000, Apple);
		Assert.True(max > 100, $"the fling went on into the content ({max})");
		Assert.True(end is > 0 and <= 2000);
	}

	[Fact]
	public void PlatformStyles()
	{
		var style = SkiaOverscrollStyle.ForPlatform();
		if (OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst())
			Assert.Same(SkiaOverscrollStyle.Apple, style);
		else if (OperatingSystem.IsAndroid())
			Assert.Same(SkiaOverscrollStyle.Android, style);
		else
			Assert.Same(SkiaOverscrollStyle.Desktop, style);
		Assert.False(SkiaOverscrollStyle.Android.PreciseWheel);
		Assert.True(SkiaOverscrollStyle.Apple.Limit > SkiaOverscrollStyle.Android.Limit);
		Assert.True(SkiaOverscrollStyle.Android.Limit > SkiaOverscrollStyle.Desktop.Limit);
		Assert.False(SkiaOverscrollStyle.None.Enabled);
	}
}

/// <summary>Overscroll in a scene: touch drags, trackpad scrolls, what MAUI's ScrollView hears, and RefreshView's pull.</summary>
[Collection("Skia app")]
public class OverscrollSceneTests
{
	static ScrollView TallScrollView()
	{
		var stack = new VerticalStackLayout();
		for (var i = 0; i < 40; i++)
			stack.Add(new Rectangle { HeightRequest = 60, Fill = i % 2 == 0 ? Colors.SteelBlue : Colors.Orange });
		return new ScrollView { Content = stack };
	}

	static SkiaScrollView Node(ScrollView view) => (SkiaScrollView)view.Handler!.PlatformView!;

	static void Touch(SkiaRoot root, int kind, double y)
	{
		var p = new Point(200, y);
		if (kind == 0)
			root.OnPointerPressed(7, p, SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, SkiaKeyModifiers.None);
		else if (kind == 1)
			root.OnPointerMoved(7, p, SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, SkiaKeyModifiers.None);
		else
			root.OnPointerReleased(7, p, SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, SkiaKeyModifiers.None);
	}

	/// <summary>A slow drag (no fling) from y0 to y1 in steps, released after a pause.</summary>
	static void Drag(SkiaRoot root, double y0, double y1, bool release = true)
	{
		Touch(root, 0, y0);
		for (var i = 1; i <= 10; i++)
			Touch(root, 1, y0 + (y1 - y0) * i / 10);
		if (!release)
			return;
		Thread.Sleep(350); // the release's velocity samples are too old to fling
		Touch(root, 2, y1);
	}

	/// <summary>Renders frames (running the animations) until the scroll view rests, up to a few seconds.</summary>
	static void Animate(SkiaRoot root, SkiaScrollView scroll, Func<bool>? until = null)
	{
		using var surface = SKSurface.Create(new SKImageInfo(400, 800));
		var deadline = DateTime.UtcNow.AddSeconds(4);
		do
		{
			root.RenderFrame(surface.Canvas);
			Thread.Sleep(8);
		}
		while (DateTime.UtcNow < deadline && (until?.Invoke() ?? scroll.IsOverscrolled));
	}

	[Fact]
	public void TouchDragPastTheTopRubberBandsAndReportsZero()
	{
		var view = TallScrollView();
		var reported = new List<double>();
		view.Scrolled += (_, e) => reported.Add(e.ScrollY);
		var root = TestSkiaApplication.Instance.Open(() => new ContentPage { Content = view });
		var scroll = Node(view);

		Drag(root, 200, 500, release: false);
		var shown = -scroll.ScrollOffset.Y;
		Assert.True(shown > 20, $"the content followed the finger past the top ({shown})");
		Assert.True(shown < 300, $"against a resistance ({shown} of 300)");
		Assert.True(scroll.IsOverscrolled);
		Assert.Equal(0, view.ScrollY);
		Assert.All(reported, y => Assert.True(y >= 0));

		Thread.Sleep(350);
		Touch(root, 2, 500);
		Animate(root, scroll);
		Assert.False(scroll.IsOverscrolled);
		Assert.Equal(0, scroll.ScrollOffset.Y);
		Assert.Equal(0, view.ScrollY);
	}

	[Fact]
	public void TouchDragPastTheEndReportsTheEnd()
	{
		var view = TallScrollView();
		var root = TestSkiaApplication.Instance.Open(() => new ContentPage { Content = view });
		var scroll = Node(view);
		var max = scroll.ContentSize.Height - scroll.Height;
		scroll.ScrollTo(0, max, animated: false);
		Assert.Equal(max, view.ScrollY, 3);

		Drag(root, 600, 300, release: false);
		Assert.True(scroll.ScrollOffset.Y > max + 10, "pulled past the end");
		Assert.Equal(max, view.ScrollY, 3);
		Thread.Sleep(350);
		Touch(root, 2, 300);
		Animate(root, scroll);
		Assert.Equal(max, scroll.ScrollOffset.Y, 3);
	}

	[Fact]
	public void BouncesFalseStopsAtTheEdge()
	{
		var view = TallScrollView();
		SkiaViewProperties.SetBounces(view, false);
		var root = TestSkiaApplication.Instance.Open(() => new ContentPage { Content = view });
		var scroll = Node(view);
		Assert.False(scroll.Bounces);

		Drag(root, 200, 500, release: false);
		Assert.Equal(0, scroll.ScrollOffset.Y);
		Touch(root, 2, 500);
	}

	[Fact]
	public void TrackpadScrollPastTheTopSpringsBackOnceTheDeltasStop()
	{
		var view = TallScrollView();
		var root = TestSkiaApplication.Instance.Open(() => new ContentPage { Content = view });
		var scroll = Node(view);

		for (var i = 0; i < 10; i++)
			root.OnPointerWheel(new Point(200, 300), new Vector2(0, -15), SkiaKeyModifiers.None, precise: true);
		Assert.True(scroll.ScrollOffset.Y < 0, "a trackpad pulls past the top");
		Assert.Equal(0, view.ScrollY);
		Animate(root, scroll);
		Assert.Equal(0, scroll.ScrollOffset.Y);
	}

	[Fact]
	public void TrackpadPhasesHoldTheOverscrollUntilTheFingersLift()
	{
		var view = TallScrollView();
		var root = TestSkiaApplication.Instance.Open(() => new ContentPage { Content = view });
		var scroll = Node(view);

		for (var i = 0; i < 10; i++)
			root.OnPointerWheel(new Point(200, 300), new Vector2(0, -15), SkiaKeyModifiers.None, precise: true, SkiaWheelPhase.Changed);
		var held = scroll.ScrollOffset.Y;
		Assert.True(held < 0);
		using (var surface = SKSurface.Create(new SKImageInfo(400, 800)))
		{
			for (var i = 0; i < 10; i++)
			{
				root.RenderFrame(surface.Canvas);
				Thread.Sleep(16);
			}
		}
		Assert.Equal(held, scroll.ScrollOffset.Y);
		root.OnPointerWheel(new Point(200, 300), new Vector2(0, 0), SkiaKeyModifiers.None, precise: true, SkiaWheelPhase.Ended);
		Animate(root, scroll);
		Assert.Equal(0, scroll.ScrollOffset.Y);
	}

	[Fact]
	public void TrackpadStretchesLessThanAFinger()
	{
		var view = TallScrollView();
		var root = TestSkiaApplication.Instance.Open(() => new ContentPage { Content = view });
		var scroll = Node(view);
		var style = SkiaOverscrollStyle.ForPlatform();

		// However hard the fingers push on the trackpad, the content stays within the trackpad's limit.
		for (var i = 0; i < 200; i++)
			root.OnPointerWheel(new Point(200, 300), new Vector2(0, -30), SkiaKeyModifiers.None, precise: true, SkiaWheelPhase.Changed);
		Assert.True(scroll.ScrollOffset.Y < 0);
		Assert.True(scroll.ScrollOffset.Y > -style.WheelLimit * scroll.Height, $"{scroll.ScrollOffset.Y} past the trackpad's limit");
		root.OnPointerWheel(new Point(200, 300), new Vector2(0, 0), SkiaKeyModifiers.None, precise: true, SkiaWheelPhase.Ended);
	}

	[Fact]
	public void MomentumWithoutPhasesBouncesInsteadOfPulling()
	{
		var view = TallScrollView();
		var root = TestSkiaApplication.Instance.Open(() => new ContentPage { Content = view });
		var scroll = Node(view);
		var style = SkiaOverscrollStyle.ForPlatform();
		var limit = style.ForWheel().FlingBounceLimit * scroll.Height + 1;
		scroll.ScrollTo(0, 100, animated: false);

		// A browser's trackpad momentum (no phases): shrinking deltas, carrying on well past the top.
		foreach (var delta in new[] { 30.0, 28, 26, 24, 22, 20, 18, 16, 14, 12, 10, 8, 6, 4, 2 })
		{
			root.OnPointerWheel(new Point(200, 300), new Vector2(0, (float)-delta), SkiaKeyModifiers.None, precise: true);
			Assert.True(scroll.ScrollOffset.Y > -limit, $"{scroll.ScrollOffset.Y}: momentum pulled past the edge");
		}

		var deepest = 0.0;
		Animate(root, scroll, () =>
		{
			deepest = Math.Min(deepest, scroll.ScrollOffset.Y);
			return scroll.IsOverscrolled || deepest == 0;
		});
		Assert.True(deepest > -limit, $"the momentum bounces a little ({deepest}), not a trackpad pull");
		Assert.Equal(0, scroll.ScrollOffset.Y);
	}

	[Fact]
	public void MomentumThatStartedAsAPullBouncesOnce()
	{
		var view = TallScrollView();
		var root = TestSkiaApplication.Instance.Open(() => new ContentPage { Content = view });
		var scroll = Node(view);
		scroll.ScrollTo(0, 20, animated: false);

		// Momentum (no phases), a delta a frame, so near the top that its first deltas, not yet known to be momentum,
		// pull past it; it carries on long after the bounce has settled.
		using var surface = SKSurface.Create(new SKImageInfo(400, 800));
		var bumps = 0;
		var wasPast = false;
		for (var i = 0; i < 90; i++)
		{
			var delta = Math.Max(0.5, 30 * Math.Pow(0.96, i));
			root.OnPointerWheel(new Point(200, 300), new Vector2(0, (float)-delta), SkiaKeyModifiers.None, precise: true);
			root.RenderFrame(surface.Canvas);
			var past = scroll.ScrollOffset.Y < -0.5;
			if (past && !wasPast)
				bumps++;
			wasPast = past;
			Thread.Sleep(16);
		}
		Animate(root, scroll);
		Assert.Equal(1, bumps);
		Assert.Equal(0, scroll.ScrollOffset.Y);
	}

	[Fact]
	public void MouseWheelNotchesDoNotOverscroll()
	{
		var view = TallScrollView();
		var root = TestSkiaApplication.Instance.Open(() => new ContentPage { Content = view });
		var scroll = Node(view);
		var handled = root.OnPointerWheel(new Point(200, 300), new Vector2(0, -48), SkiaKeyModifiers.None);
		Assert.False(handled);
		Assert.Equal(0, scroll.ScrollOffset.Y);
	}

	[Fact]
	public void RefreshViewStillPullsToRefresh()
	{
		var view = TallScrollView();
		var refresh = new RefreshView { Content = view };
		var refreshed = 0;
		refresh.Refreshing += (_, _) => refreshed++;
		var root = TestSkiaApplication.Instance.Open(() => new ContentPage { Content = refresh });
		var scroll = Node(view);

		Drag(root, 200, 450, release: false);
		Assert.Equal(0, scroll.ScrollOffset.Y);
		Touch(root, 2, 450);
		TestSkiaApplication.Settle(root);
		Assert.True(refresh.IsRefreshing);
		Assert.Equal(1, refreshed);

		// While it refreshes, the content may bounce again.
		Drag(root, 200, 400, release: false);
		Assert.True(scroll.ScrollOffset.Y < 0);
		Touch(root, 2, 400);
		Animate(root, scroll);
		refresh.IsRefreshing = false;
	}
}

using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Controls;
using Platform.Maui.Impeller.Tests.Accessibility;

namespace Platform.Maui.Impeller.Tests.Controls;

/// <summary>The rubber band, the spring and the fling bounce (<see cref="ImpellerOverscroll"/>), one axis at a time.</summary>
public class OverscrollMathTests
{
	static readonly ImpellerOverscrollStyle Apple = ImpellerOverscrollStyle.Apple;
	static readonly ImpellerOverscrollStyle Desktop = ImpellerOverscrollStyle.Desktop;

	[Fact]
	public void ResistanceStartsAtItsSlopeAndNeverReachesTheLimit()
	{
		// UIKit's rubber band: slope 0.55 at the edge, tending to the viewport.
		Assert.Equal(0.55, ImpellerOverscroll.Resist(0.01, 800, Apple) / 0.01, 2);
		Assert.Equal(0, ImpellerOverscroll.Resist(0, 800, Apple));
		Assert.Equal(0, ImpellerOverscroll.Resist(-50, 800, Apple));
		var previous = 0.0;
		foreach (var pull in new[] { 10.0, 50, 100, 200, 400, 800, 5000, 1e6 })
		{
			var shown = ImpellerOverscroll.Resist(pull, 800, Apple);
			Assert.True(shown > previous, $"a longer pull ({pull}) shows farther");
			Assert.True(shown < pull, "the content moves less than the finger");
			Assert.True(shown < 800, "never past the limit");
			previous = shown;
		}
		// The slight bounce of the desktop hosts stays within 8% of the viewport.
		Assert.True(ImpellerOverscroll.Resist(10000, 800, Desktop) < 0.08 * 800);
		Assert.True(ImpellerOverscroll.Resist(200, 800, Desktop) < ImpellerOverscroll.Resist(200, 800, Apple));
	}

	[Theory]
	[InlineData(1)]
	[InlineData(25)]
	[InlineData(120)]
	[InlineData(600)]
	public void UnresistInvertsResist(double pull)
	{
		foreach (var style in new[] { Apple, ImpellerOverscrollStyle.Android, Desktop })
		{
			var shown = ImpellerOverscroll.Resist(pull, 700, style);
			Assert.Equal(pull, ImpellerOverscroll.Unresist(shown, 700, style), 6);
		}
	}

	[Fact]
	public void VisibleAndRawOffsetsRoundTripOnBothEdges()
	{
		const double max = 1200;
		foreach (var raw in new[] { -300.0, -20, 0, 450, max, max + 20, max + 300 })
		{
			var visible = ImpellerOverscroll.ToVisible(raw, max, 800, Apple);
			Assert.Equal(raw, ImpellerOverscroll.ToRaw(visible, max, 800, Apple), 6);
			if (raw is >= 0 and <= max)
				Assert.Equal(raw, visible);
			else
				Assert.True(Math.Abs(visible - Math.Clamp(raw, 0, max)) < Math.Abs(raw - Math.Clamp(raw, 0, max)));
		}
		// Without a style (overscroll off) offsets clamp.
		Assert.Equal(0, ImpellerOverscroll.ToVisible(-40, max, 800, null));
		Assert.Equal(max, ImpellerOverscroll.ToVisible(max + 40, max, 800, null));
	}

	[Fact]
	public void SpringReturnsWithoutOvershootFromRest()
	{
		double x = -120, v = 0;
		var t = 0.0;
		while (t < 2)
		{
			(x, v) = ImpellerOverscroll.Spring(x, v, Apple.Stiffness, 1 / 60.0);
			t += 1 / 60.0;
			Assert.True(x <= 0, "critically damped: it never crosses the edge from rest");
		}
		Assert.True(Math.Abs(x) < 0.5);
	}

	[Fact]
	public void SpringStepsComposeLikeOneStep()
	{
		// The closed form: two half steps land where one whole step does, so frame timing doesn't change the motion.
		var whole = ImpellerOverscroll.Spring(-80, 300, 11, 0.1);
		var half = ImpellerOverscroll.Spring(-80, 300, 11, 0.05);
		var twice = ImpellerOverscroll.Spring(half.Displacement, half.Velocity, 11, 0.05);
		Assert.Equal(whole.Displacement, twice.Displacement, 6);
		Assert.Equal(whole.Velocity, twice.Velocity, 6);
	}

	[Fact]
	public void FlingBounceIsCappedPerPlatform()
	{
		foreach (var style in new[] { Apple, ImpellerOverscrollStyle.Android, Desktop })
		{
			var v = ImpellerOverscroll.BounceVelocity(-50000, 800, style);
			Assert.Equal(style.FlingBounceLimit * 800, ImpellerOverscroll.BouncePeak(v, style), 6);
			// A slow fling bounces with its own speed.
			Assert.Equal(200, ImpellerOverscroll.BounceVelocity(200, 800, style));
		}
	}

	/// <summary>Runs <see cref="ImpellerOverscroll.Step"/> at 60 fps until the axis rests; returns the extremes it went through.</summary>
	static (double Min, double Max, double End, double Seconds) Run(double offset, double velocity, double max, ImpellerOverscrollStyle? style)
	{
		double lo = offset, hi = offset, t = 0;
		var settled = false;
		while (!settled && t < 10)
		{
			(offset, velocity, settled) = ImpellerOverscroll.Step(offset, velocity, max, 800, style, 1 / 60.0);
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
		var style = ImpellerOverscrollStyle.ForPlatform();
		if (OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst())
			Assert.Same(ImpellerOverscrollStyle.Apple, style);
		else if (OperatingSystem.IsAndroid())
			Assert.Same(ImpellerOverscrollStyle.Android, style);
		else
			Assert.Same(ImpellerOverscrollStyle.Desktop, style);
		Assert.False(ImpellerOverscrollStyle.Android.PreciseWheel);
		Assert.True(ImpellerOverscrollStyle.Apple.Limit > ImpellerOverscrollStyle.Android.Limit);
		Assert.True(ImpellerOverscrollStyle.Android.Limit > ImpellerOverscrollStyle.Desktop.Limit);
		Assert.False(ImpellerOverscrollStyle.None.Enabled);
	}
}

/// <summary>
/// Overscroll in a scene: touch drags, trackpad scrolls, what MAUI's ScrollView hears, and RefreshView's pull. Nothing
/// is drawn here (no GPU), so the spring back isn't run: the math tests cover it, and the Skia tests run the same code.
/// </summary>
[Collection("Impeller app")]
public class OverscrollSceneTests
{
	static ScrollView TallScrollView()
	{
		var stack = new VerticalStackLayout();
		for (var i = 0; i < 40; i++)
			stack.Add(new Rectangle { HeightRequest = 60, Fill = i % 2 == 0 ? Colors.SteelBlue : Colors.Orange });
		return new ScrollView { Content = stack };
	}

	static ImpellerScrollView Node(ScrollView view) => (ImpellerScrollView)view.Handler!.PlatformView!;

	static void Touch(ImpellerRoot root, int kind, double y)
	{
		var p = new Point(200, y);
		if (kind == 0)
			root.OnPointerPressed(7, p, ImpellerPointerDevice.Touch, ImpellerPointerButtons.Primary, ImpellerKeyModifiers.None);
		else if (kind == 1)
			root.OnPointerMoved(7, p, ImpellerPointerDevice.Touch, ImpellerPointerButtons.Primary, ImpellerKeyModifiers.None);
		else
			root.OnPointerReleased(7, p, ImpellerPointerDevice.Touch, ImpellerPointerButtons.Primary, ImpellerKeyModifiers.None);
	}

	static void Drag(ImpellerRoot root, double y0, double y1)
	{
		Touch(root, 0, y0);
		for (var i = 1; i <= 10; i++)
			Touch(root, 1, y0 + (y1 - y0) * i / 10);
	}

	[Fact]
	public void TouchDragPastTheTopRubberBandsAndReportsZero()
	{
		var view = TallScrollView();
		var reported = new List<double>();
		view.Scrolled += (_, e) => reported.Add(e.ScrollY);
		var root = TestImpellerApplication.Instance.Open(() => new ContentPage { Content = view });
		var scroll = Node(view);

		Drag(root, 200, 500);
		var shown = -scroll.ScrollOffset.Y;
		Assert.True(shown > 20, $"the content followed the finger past the top ({shown})");
		Assert.True(shown < 300, $"against a resistance ({shown} of 300)");
		Assert.True(scroll.IsOverscrolled);
		Assert.Equal(0, view.ScrollY);
		Assert.All(reported, y => Assert.True(y >= 0));

		// Back up into the content: the same drag scrolls on without a jump.
		Touch(root, 1, 100);
		Assert.True(scroll.ScrollOffset.Y > 0);
		Assert.Equal(scroll.ScrollOffset.Y, view.ScrollY, 3);
		Touch(root, 2, 100);
	}

	[Fact]
	public void TouchDragPastTheEndReportsTheEnd()
	{
		var view = TallScrollView();
		var root = TestImpellerApplication.Instance.Open(() => new ContentPage { Content = view });
		var scroll = Node(view);
		var max = scroll.ContentSize.Height - scroll.Height;
		scroll.ScrollTo(0, max, animated: false);

		Drag(root, 600, 300);
		Assert.True(scroll.ScrollOffset.Y > max + 10, "pulled past the end");
		Assert.Equal(max, view.ScrollY, 3);
		Touch(root, 2, 300);
	}

	[Fact]
	public void BouncesFalseStopsAtTheEdge()
	{
		var view = TallScrollView();
		ImpellerViewProperties.SetBounces(view, false);
		var root = TestImpellerApplication.Instance.Open(() => new ContentPage { Content = view });
		var scroll = Node(view);
		Assert.False(scroll.Bounces);

		Drag(root, 200, 500);
		Assert.Equal(0, scroll.ScrollOffset.Y);
		Touch(root, 2, 500);
	}

	[Fact]
	public void TrackpadPullsPastTheTopButWheelNotchesDoNot()
	{
		var view = TallScrollView();
		var root = TestImpellerApplication.Instance.Open(() => new ContentPage { Content = view });
		var scroll = Node(view);

		Assert.False(root.OnPointerWheel(new Point(200, 300), new Vector2(0, -48), ImpellerKeyModifiers.None));
		Assert.Equal(0, scroll.ScrollOffset.Y);

		for (var i = 0; i < 10; i++)
			root.OnPointerWheel(new Point(200, 300), new Vector2(0, -15), ImpellerKeyModifiers.None, precise: true, ImpellerWheelPhase.Changed);
		Assert.True(scroll.ScrollOffset.Y < 0, "a trackpad pulls past the top");
		Assert.Equal(0, view.ScrollY);
		root.OnPointerWheel(new Point(200, 300), new Vector2(0, 0), ImpellerKeyModifiers.None, precise: true, ImpellerWheelPhase.Ended);
	}

	[Fact]
	public void TrackpadStretchesLessThanAFinger()
	{
		var view = TallScrollView();
		var root = TestImpellerApplication.Instance.Open(() => new ContentPage { Content = view });
		var scroll = Node(view);
		var style = ImpellerOverscrollStyle.ForPlatform();

		// However hard the fingers push on the trackpad, the content stays within the trackpad's limit.
		for (var i = 0; i < 200; i++)
			root.OnPointerWheel(new Point(200, 300), new Vector2(0, -30), ImpellerKeyModifiers.None, precise: true, ImpellerWheelPhase.Changed);
		Assert.True(scroll.ScrollOffset.Y < 0);
		Assert.True(scroll.ScrollOffset.Y > -style.WheelLimit * scroll.Height, $"{scroll.ScrollOffset.Y} past the trackpad's limit");
		root.OnPointerWheel(new Point(200, 300), new Vector2(0, 0), ImpellerKeyModifiers.None, precise: true, ImpellerWheelPhase.Ended);
	}

	[Fact]
	public void MomentumWithoutPhasesBouncesInsteadOfPulling()
	{
		var view = TallScrollView();
		var root = TestImpellerApplication.Instance.Open(() => new ContentPage { Content = view });
		var scroll = Node(view);
		var style = ImpellerOverscrollStyle.ForPlatform();
		var limit = style.ForWheel().FlingBounceLimit * scroll.Height + 1;
		scroll.ScrollTo(0, 100, animated: false);

		// A browser's trackpad momentum (no phases): shrinking deltas, carrying on well past the top.
		foreach (var delta in new[] { 30.0, 28, 26, 24, 22, 20, 18, 16, 14, 12, 10, 8, 6, 4, 2 })
		{
			root.OnPointerWheel(new Point(200, 300), new Vector2(0, (float)-delta), ImpellerKeyModifiers.None, precise: true);
			Assert.True(scroll.ScrollOffset.Y > -limit, $"{scroll.ScrollOffset.Y}: momentum pulled past the edge");
		}
	}

	[Fact]
	public void RefreshViewStillPullsToRefresh()
	{
		var view = TallScrollView();
		var refresh = new RefreshView { Content = view };
		var refreshed = 0;
		refresh.Refreshing += (_, _) => refreshed++;
		var root = TestImpellerApplication.Instance.Open(() => new ContentPage { Content = refresh });
		var scroll = Node(view);

		Drag(root, 200, 450);
		Assert.Equal(0, scroll.ScrollOffset.Y);
		Touch(root, 2, 450);
		TestImpellerApplication.Settle(root);
		Assert.True(refresh.IsRefreshing);
		Assert.Equal(1, refreshed);
		refresh.IsRefreshing = false;
	}
}

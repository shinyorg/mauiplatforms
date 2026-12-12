namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// How a drawn scroll view behaves past its edges: a touch drag (and a trackpad scroll) pulls the content past the edge
/// against a resistance, a fling that reaches the edge carries past it, and both spring back.
/// <list type="bullet">
/// <item>Apple (iOS, Mac Catalyst, macOS and a browser on an Apple device): UIScrollView's rubber band, which a finger
/// can pull up to a viewport away (<see cref="Limit"/> 1) and bounces a fling; a trackpad stretches only a little
/// (<see cref="WheelLimit"/>), as NSScrollView's does.</item>
/// <item>Android: a light rubber band, about as far as Android 12's stretch reaches.</item>
/// <item>Windows, Linux and the other browsers: a slight bounce for touch and precise (trackpad) scrolling.</item>
/// </list>
/// A mouse wheel's notches never overscroll. <see cref="ImpellerControlStyle.Overscroll"/> sets it per theme,
/// <see cref="ImpellerViewProperties.BouncesProperty"/> per view.
/// </summary>
public sealed record ImpellerOverscrollStyle
{
	/// <summary>False turns overscroll off: the content stops at its edges.</summary>
	public bool Enabled { get; init; } = true;

	/// <summary>How far the content moves per unit dragged at the edge (the slope of the rubber band at the start).</summary>
	public double Resistance { get; init; } = 0.5;

	/// <summary>
	/// The distance the content approaches, never reaches, however far it's pulled, as a fraction of the viewport
	/// along the scrolling axis.
	/// </summary>
	public double Limit { get; init; } = 0.08;

	/// <summary>The spring's angular frequency (1/s) bringing the content back: higher returns sooner.</summary>
	public double Stiffness { get; init; } = 18;

	/// <summary>How far a fling carries past the edge at most, as a fraction of the viewport.</summary>
	public double FlingBounceLimit { get; init; } = 0.04;

	/// <summary>Precise (trackpad) scrolling overscrolls too. Mouse wheel notches never do.</summary>
	public bool PreciseWheel { get; init; } = true;

	/// <summary>
	/// The <see cref="Limit"/> of a trackpad's pull past the edge, as a fraction of the viewport: a trackpad stretches
	/// far less than a finger on the screen. Its momentum bounces at most half of it.
	/// </summary>
	public double WheelLimit { get; init; } = 0.08;

	/// <summary>This style for a trackpad: <see cref="Limit"/> is <see cref="WheelLimit"/>, and a bounce carries half of it at most.</summary>
	public ImpellerOverscrollStyle ForWheel() => this with
	{
		Limit = WheelLimit,
		FlingBounceLimit = Math.Min(FlingBounceLimit, WheelLimit / 2),
	};

	/// <summary>UIScrollView's rubber band (its 0.55 coefficient, a viewport-sized limit) and bounce.</summary>
	public static ImpellerOverscrollStyle Apple { get; } = new()
	{
		Resistance = 0.55,
		Limit = 1,
		Stiffness = 11,
		FlingBounceLimit = 0.12,
		WheelLimit = 0.12,
	};

	/// <summary>A light rubber band, about as far as the stretch of Android 12 and later.</summary>
	public static ImpellerOverscrollStyle Android { get; } = new()
	{
		Resistance = 0.5,
		Limit = 0.12,
		Stiffness = 16,
		FlingBounceLimit = 0.05,
		PreciseWheel = false,
	};

	/// <summary>A slight bounce (Windows, Linux, browsers off Apple devices).</summary>
	public static ImpellerOverscrollStyle Desktop { get; } = new();

	/// <summary>No overscroll.</summary>
	public static ImpellerOverscrollStyle None { get; } = new() { Enabled = false };

	/// <summary>The style of the platform this process runs on (a browser asks the host whether it runs on an Apple device).</summary>
	public static ImpellerOverscrollStyle ForPlatform()
		=> OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst() || OperatingSystem.IsMacOS() || OperatingSystem.IsTvOS()
			|| (OperatingSystem.IsBrowser() && ImpellerPlatform.IsApple)
			? Apple
			: OperatingSystem.IsAndroid() ? Android
			: Desktop;
}

/// <summary>
/// The overscroll math, one axis at a time, in the scroll view's offset units: offsets run from 0 to <c>max</c>, and an
/// offset outside that range is overscrolled. A "raw" offset is where the finger (or the trackpad's deltas) put the
/// content without resistance; the visible offset is the raw one with the part past the edge resisted.
/// </summary>
public static class ImpellerOverscroll
{
	/// <summary>Speed (units/s) below which a fling stops.</summary>
	public const double MinFlingVelocity = 10;

	/// <summary>The fling's deceleration: it keeps this fraction of its speed per second.</summary>
	public const double FlingDecayPerSecond = 0.05;

	/// <summary>A spring this close to the edge, this slow, has settled.</summary>
	const double SettleDistance = 0.5;
	const double SettleVelocity = 20;

	/// <summary>
	/// The visible distance past the edge for a pull of <paramref name="distance"/> (≥ 0) past it: Apple's rubber band
	/// <c>L (1 - 1 / (x c / L + 1))</c> with c the <see cref="ImpellerOverscrollStyle.Resistance"/> and L the limit. Its slope is
	/// c at the edge and it tends to L.
	/// </summary>
	public static double Resist(double distance, double viewport, ImpellerOverscrollStyle style)
	{
		var limit = style.Limit * viewport;
		if (distance <= 0 || limit <= 0 || style.Resistance <= 0)
			return 0;
		return limit * (1 - 1 / (distance * style.Resistance / limit + 1));
	}

	/// <summary>The inverse of <see cref="Resist"/>: how far past the edge a pull went for a visible distance.</summary>
	public static double Unresist(double displacement, double viewport, ImpellerOverscrollStyle style)
	{
		var limit = style.Limit * viewport;
		if (displacement <= 0 || limit <= 0 || style.Resistance <= 0)
			return 0;
		var y = Math.Min(displacement, limit * 0.999);
		return limit * y / (style.Resistance * (limit - y));
	}

	/// <summary>The visible offset for a raw one: inside [0, max] unchanged, past an edge resisted (clamped without a style).</summary>
	public static double ToVisible(double raw, double max, double viewport, ImpellerOverscrollStyle? style)
	{
		if (style is null)
			return Math.Clamp(raw, 0, max);
		if (raw < 0)
			return -Resist(-raw, viewport, style);
		return raw > max ? max + Resist(raw - max, viewport, style) : raw;
	}

	/// <summary>The raw offset that shows as <paramref name="visible"/> (the inverse of <see cref="ToVisible"/>).</summary>
	public static double ToRaw(double visible, double max, double viewport, ImpellerOverscrollStyle? style)
	{
		if (style is null)
			return Math.Clamp(visible, 0, max);
		if (visible < 0)
			return -Unresist(-visible, viewport, style);
		return visible > max ? max + Unresist(visible - max, viewport, style) : visible;
	}

	/// <summary>
	/// Advances a critically damped spring pulling <paramref name="displacement"/> back to 0 by <paramref name="dt"/>
	/// seconds: x(t) = (x0 + (v0 + w x0) t) e^(-w t). Without overshoot from rest; with enough velocity toward 0 it
	/// crosses it.
	/// </summary>
	public static (double Displacement, double Velocity) Spring(double displacement, double velocity, double stiffness, double dt)
	{
		var w = stiffness;
		var b = velocity + w * displacement;
		var decay = Math.Exp(-w * dt);
		return ((displacement + b * dt) * decay, (velocity - w * b * dt) * decay);
	}

	/// <summary>
	/// The velocity a fling (or a release) carries past the edge with: as fast as it came, up to the speed that peaks at
	/// <see cref="ImpellerOverscrollStyle.FlingBounceLimit"/> of the viewport (a critically damped spring started at the edge
	/// with v0 peaks at v0 / (w e)).
	/// </summary>
	public static double BounceVelocity(double velocity, double viewport, ImpellerOverscrollStyle style)
	{
		var max = style.FlingBounceLimit * viewport * style.Stiffness * Math.E;
		return Math.Clamp(velocity, -max, max);
	}

	/// <summary>How far a spring started at the edge with <paramref name="velocity"/> carries past it.</summary>
	public static double BouncePeak(double velocity, ImpellerOverscrollStyle style) => Math.Abs(velocity) / (style.Stiffness * Math.E);

	/// <summary>
	/// One animation step of a scrolling axis: inside the range a fling decelerates; reaching an edge it carries past it
	/// (or stops there without a <paramref name="style"/>); past an edge the spring brings it back, and if it comes back
	/// fast enough to cross the edge the fling continues inside. Returns the new offset and velocity, and whether the axis
	/// has come to rest.
	/// </summary>
	public static (double Offset, double Velocity, bool Settled) Step(double offset, double velocity, double max, double viewport, ImpellerOverscrollStyle? style, double dt)
	{
		if (offset < 0 || offset > max)
		{
			var edge = offset < 0 ? 0 : max;
			if (style is null)
				return (edge, 0, true);
			var x = offset - edge;
			var (nx, nv) = Spring(x, velocity, style.Stiffness, dt);
			var crossed = nx != 0 && Math.Sign(nx) != Math.Sign(x);
			if (crossed)
				return max > 0 && Math.Abs(nv) > MinFlingVelocity ? (edge, nv, false) : (edge, 0, true);
			if (Math.Abs(nx) < SettleDistance && Math.Abs(nv) < SettleVelocity)
				return (edge, 0, true);
			return (edge + nx, nv, false);
		}

		if (Math.Abs(velocity) < MinFlingVelocity)
			return (offset, 0, true);
		var next = offset + velocity * dt;
		var decayed = velocity * Math.Pow(FlingDecayPerSecond, dt);
		if (next >= 0 && next <= max)
			return (next, decayed, Math.Abs(decayed) < MinFlingVelocity);

		var reached = next < 0 ? 0 : max;
		if (style is null || max <= 0)
			return (reached, 0, true);
		// Start the bounce from the edge with the fling's speed (capped), a step in.
		var v0 = BounceVelocity(velocity, viewport, style);
		var (bx, bv) = Spring(0, v0, style.Stiffness, dt);
		return (reached + bx, bv, false);
	}
}

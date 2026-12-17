using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Impeller.Controls;

/// <summary>How a <see cref="ImpellerPageHost"/> moves from one page to the next.</summary>
public enum ImpellerPageTransition
{
	/// <summary>The new page replaces the old one at once.</summary>
	None,
	/// <summary>The new page fades in (a tab or flyout item switch).</summary>
	Fade,
	/// <summary>Forward navigation: the new page goes on top of the stack.</summary>
	Push,
	/// <summary>Back navigation: the top page leaves, the one under it comes back.</summary>
	Pop,
}

/// <summary>What push and pop look like.</summary>
public enum ImpellerPageTransitionStyle
{
	/// <summary>iOS: the page slides in over the whole width while the one under it moves a third aside and dims.</summary>
	Cupertino,
	/// <summary>Android: Material's shared X axis, both pages slide a little while one fades through to the other.</summary>
	Material,
	/// <summary>Desktop and web: the new page slides a quarter of the width and fades in; the old one leaves at once.</summary>
	Slide,
}

/// <summary>
/// Holds the current page of a NavigationPage or Shell section. Push and pop animate both pages: the one leaving
/// stays drawn until its transition ends, on an opaque backdrop when it is the page on top so the page under it
/// doesn't show through a page without a background. Input waits while a transition runs, as on the native stacks.
/// </summary>
public class ImpellerPageHost : ImpellerView
{
	/// <summary>The push and pop style: the platform's own on iOS and Android, <see cref="ImpellerPageTransitionStyle.Slide"/> elsewhere.</summary>
	public static ImpellerPageTransitionStyle DefaultStyle { get; set; } =
		OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst() ? ImpellerPageTransitionStyle.Cupertino
		: OperatingSystem.IsAndroid() ? ImpellerPageTransitionStyle.Material
		: ImpellerPageTransitionStyle.Slide;

	readonly TransitionLayer _layer = new();
	Running? _running;

	public ImpellerPageHost()
	{
		ClipsToBounds = true;
	}

	/// <summary>The page shown (or coming in).</summary>
	public ImpellerView? Current { get; private set; }

	/// <summary>A transition is running.</summary>
	public bool IsTransitioning => _running is not null;

	/// <summary>Shows <paramref name="page"/> in place of <see cref="Current"/>, animated as <paramref name="transition"/> says.</summary>
	public void Present(ImpellerView? page, ImpellerPageTransition transition)
	{
		Finish();
		if (page == Current)
			return;
		var leaving = Current;
		Current = page;

		var animate = transition != ImpellerPageTransition.None && leaving is not null && page is not null
			&& Root is not null && Width > 0 && !ImpellerAccessibilitySettings.ReduceMotion;
		if (!animate)
		{
			if (leaving is not null)
				Remove(leaving);
			if (page is not null)
				Add(page);
			return;
		}

		var style = transition == ImpellerPageTransition.Fade ? (ImpellerPageTransitionStyle?)null : DefaultStyle;
		if (style is null or ImpellerPageTransitionStyle.Slide)
		{
			// The old page goes at once; only the new one moves.
			Remove(leaving!);
			Add(page!);
			Start(new Running(this, null, page!, transition, style));
			return;
		}

		// Both pages are drawn while it runs: the one on top is the new page on a push, the leaving page on a pop.
		var (under, over) = transition == ImpellerPageTransition.Push ? (leaving!, page!) : (page!, leaving!);
		if (transition == ImpellerPageTransition.Push)
		{
			Add(_layer);
			Add(page!);
		}
		else
		{
			Insert(0, page!);
			Insert(1, _layer);
		}
		_layer.Frame = Bounds;
		_layer.Under = under;
		_layer.Over = over;
		_layer.Dims = style == ImpellerPageTransitionStyle.Cupertino;
		_layer.Backdrop = BackdropColor();
		Start(new Running(this, leaving, page!, transition, style));
	}

	void Start(Running running)
	{
		_running = running;
		running.Apply(0);
		RequestAnimationFrame(running.Step);
	}

	/// <summary>Ends a running transition where it would end: the leaving page goes, the current one settles.</summary>
	public void Finish()
	{
		if (_running is not { } running)
			return;
		_running = null;
		running.Complete();
	}

	/// <summary>Shows the running transition at <paramref name="t"/> (0 to 1) of its time: for tests.</summary>
	internal void Seek(double t) => _running?.Apply(t);

	/// <summary>The color behind the pages: the nearest opaque background around the host, or the theme's.</summary>
	RenderColor BackdropColor()
	{
		for (var node = Parent; node is not null; node = node.Parent)
		{
			if (node.Background.SolidColor() is { Alpha: >= 1 } color)
				return color.ToRender();
		}
		return ImpellerTheme.Current.Background;
	}

	public override ImpellerView? HitTest(Point point)
	{
		// Taps wait for the transition: none reach a page that is leaving or not yet in place.
		if (_running is not null && IsVisible && point.X >= 0 && point.Y >= 0 && point.X < Width && point.Y < Height)
			return this;
		return base.HitTest(point);
	}

	sealed class Running
	{
		readonly ImpellerPageHost _host;
		readonly ImpellerView? _leaving;
		readonly ImpellerView _entering;
		readonly ImpellerPageTransition _transition;
		readonly ImpellerPageTransitionStyle? _style;
		readonly double _enteringTranslation;
		readonly double _enteringOpacity;
		readonly double _leavingTranslation;
		readonly double _leavingOpacity;
		readonly bool _leavingExcluded;
		readonly double _duration;
		TimeSpan _start = TimeSpan.MinValue;

		public Running(ImpellerPageHost host, ImpellerView? leaving, ImpellerView entering, ImpellerPageTransition transition, ImpellerPageTransitionStyle? style)
		{
			_host = host;
			_leaving = leaving;
			_entering = entering;
			_transition = transition;
			_style = style;
			_enteringTranslation = entering.TranslationX;
			_enteringOpacity = entering.Opacity;
			_duration = style switch
			{
				ImpellerPageTransitionStyle.Cupertino => 380,
				ImpellerPageTransitionStyle.Material => 320,
				ImpellerPageTransitionStyle.Slide => 220,
				_ => 150,
			};
			if (leaving is not null)
			{
				_leavingTranslation = leaving.TranslationX;
				_leavingOpacity = leaving.Opacity;
				// Screen readers see the page that is coming, not the one going.
				_leavingExcluded = leaving.Semantics.IsExcluded;
				leaving.Semantics.IsExcluded = true;
			}
		}

		public void Step(TimeSpan now)
		{
			if (_host._running != this)
				return;
			if (_start == TimeSpan.MinValue)
				_start = now;
			var t = Math.Clamp((now - _start).TotalMilliseconds / _duration, 0, 1);
			Apply(t);
			if (t < 1 && _host.Root is not null)
				_host.RequestAnimationFrame(Step);
			else
				_host.Finish();
		}

		public void Apply(double t)
		{
			var width = _host.Width;
			var direction = _host.IsRightToLeft ? -1 : 1;
			var push = _transition == ImpellerPageTransition.Push;
			switch (_style)
			{
				case ImpellerPageTransitionStyle.Cupertino:
				{
					// UIKit's push: the page on top covers the whole width, the one under it moves a third.
					var p = Ease(t, 0.2, 0.9, 0.25, 1);
					var progress = push ? p : 1 - p;
					var over = push ? _entering : _leaving!;
					var under = push ? _leaving! : _entering;
					over.TranslationX = width * (1 - progress) * direction;
					under.TranslationX = -width * 0.3 * progress * direction;
					_host._layer.Progress = progress;
					_host._layer.Invalidate();
					break;
				}
				case ImpellerPageTransitionStyle.Material:
				{
					// Material's shared X axis: both pages travel the same way while the leaving one fades out
					// first and the entering one fades in after it.
					var p = Ease(t, 0.2, 0, 0, 1);
					var distance = Math.Min(96, width * 0.15) * direction * (push ? 1 : -1);
					_entering.TranslationX = distance * (1 - p);
					_entering.Opacity = _enteringOpacity * Math.Clamp((t - 0.3) / 0.7, 0, 1);
					_leaving!.TranslationX = -distance * p;
					_leaving.Opacity = _leavingOpacity * (1 - Math.Clamp(t / 0.3, 0, 1));
					_host._layer.Progress = push ? p : 1 - p;
					_host._layer.Invalidate();
					break;
				}
				case ImpellerPageTransitionStyle.Slide:
				{
					var p = 1 - Math.Pow(1 - t, 3);
					var distance = Math.Max(48, width * 0.25) * direction * (push ? 1 : -1);
					_entering.TranslationX = distance * (1 - p);
					_entering.Opacity = _enteringOpacity * p;
					break;
				}
				default:
					_entering.Opacity = _enteringOpacity * t;
					break;
			}
		}

		public void Complete()
		{
			_entering.TranslationX = _enteringTranslation;
			_entering.Opacity = _enteringOpacity;
			_host.Remove(_host._layer);
			_host._layer.Under = _host._layer.Over = null;
			if (_leaving is null)
				return;
			_leaving.TranslationX = _leavingTranslation;
			_leaving.Opacity = _leavingOpacity;
			_leaving.Semantics.IsExcluded = _leavingExcluded;
			if (_leaving != _host.Current)
				_host.Remove(_leaving);
		}
	}

	/// <summary>A CSS cubic-bezier(x1, y1, x2, y2) easing at <paramref name="t"/>.</summary>
	internal static double Ease(double t, double x1, double y1, double x2, double y2)
	{
		if (t <= 0 || t >= 1)
			return Math.Clamp(t, 0, 1);
		static double Curve(double s, double a, double b) => 3 * a * s * (1 - s) * (1 - s) + 3 * b * s * s * (1 - s) + s * s * s;
		// Bisection for the curve's s at x = t: monotonic in x for 0 <= x1, x2 <= 1.
		double lo = 0, hi = 1, s = t;
		for (var i = 0; i < 24; i++)
		{
			s = (lo + hi) / 2;
			if (Curve(s, x1, x2) < t)
				lo = s;
			else
				hi = s;
		}
		return Curve(s, y1, y2);
	}

	/// <summary>
	/// Between the two pages: dims the page underneath (Cupertino), casts the top page's edge shadow and fills the
	/// top page's area with the backdrop so a page without a background hides the one under it.
	/// </summary>
	sealed class TransitionLayer : ImpellerView
	{
		public ImpellerView? Under;
		public ImpellerView? Over;
		public double Progress;
		public bool Dims;
		public RenderColor Backdrop;

		public TransitionLayer()
		{
			InputTransparent = true;
			Semantics.IsExcluded = true;
		}

		protected override void OnDraw(ImpellerCanvas canvas)
		{
			if (Over is null)
				return;
			var width = (float)Width;
			var height = (float)Height;
			// The top page's area, from where it has slid to.
			var left = (float)Over.TranslationX;
			var overRect = new RenderRect(left, 0, left + width, height);
			var paint = new RenderPaint { IsAntialias = false };
			if (Dims && Progress > 0)
			{
				paint.Color = new RenderColor(0, 0, 0, (byte)(Progress * 0.1 * 255));
				canvas.DrawRect(RenderRect.Create(width, height), paint);
			}
			if (Dims)
			{
				// The edge shadow on the side the page slides from.
				var rtl = IsRightToLeft;
				var edge = rtl ? overRect.Right : overRect.Left;
				var shadow = rtl ? new RenderRect(edge, 0, edge + 12, height) : new RenderRect(edge - 12, 0, edge, height);
				var alpha = (byte)(0x30 * Math.Clamp(Progress * 4, 0, 1));
				var shader = RenderShader.CreateLinearGradient(
					new RenderPoint(rtl ? shadow.Right : shadow.Left, 0), new RenderPoint(rtl ? shadow.Left : shadow.Right, 0),
					[RenderColors.Transparent, new RenderColor(0, 0, 0, alpha)], null, RenderShaderTileMode.Clamp);
				paint.Shader = shader;
				canvas.DrawRect(shadow, paint);
				paint.Shader = null;
			}
			paint.Color = Backdrop.WithAlpha((byte)(Backdrop.Alpha * Math.Clamp(Over.Opacity, 0, 1)));
			canvas.DrawRect(overRect, paint);
		}
	}
}

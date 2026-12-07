using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia.Handlers;

/// <summary>FlyoutPage's node: the detail, and the flyout pane docked beside it or sliding over it with a scrim.</summary>
public class SkiaFlyoutView : SkiaView
{
	public SkiaFlyoutView()
	{
		Add(DetailHost);
		Add(Scrim);
		Add(Pane);
	}

	public SkiaView DetailHost { get; } = new() { ClipsToBounds = true };

	public SkiaFlyoutScrim Scrim { get; } = new();

	public SkiaFlyoutPane Pane { get; } = new() { ClipsToBounds = true };
}

/// <summary>The dimmed area behind an open overlay flyout; tapping it closes the flyout.</summary>
public class SkiaFlyoutScrim : SkiaView
{
	double _amount;

	public SkiaFlyoutScrim()
	{
		HandlesInput = true;
	}

	public event EventHandler? Tapped;

	/// <summary>0 (hidden) to 1 (fully dimmed).</summary>
	public double Amount
	{
		get => _amount;
		set
		{
			_amount = value;
			IsVisible = value > 0;
			Invalidate();
		}
	}

	protected override void OnDraw(SKCanvas canvas)
	{
		using var paint = new SKPaint { Color = SkiaTheme.Current.Scrim.WithOpacity(_amount) };
		canvas.DrawRect(Bounds.ToSKRect(), paint);
	}

	protected override void OnPointerPressed(SkiaPointerEventArgs e) => e.Handled = true;

	protected override void OnPointerReleased(SkiaPointerEventArgs e) => Tapped?.Invoke(this, EventArgs.Empty);
}

/// <summary>The flyout pane: a surface with a shadow edge when it floats over the detail.</summary>
public class SkiaFlyoutPane : SkiaView
{
	public bool IsOverlay { get; set; }

	protected override bool HitTestSelf(Point point) => true;

	protected override void DrawBackground(SKCanvas canvas)
	{
		if (Background is not null && !Background.IsNullOrEmpty())
		{
			base.DrawBackground(canvas);
		}
		else
		{
			using var fill = new SKPaint { Color = SkiaTheme.Current.Surface };
			canvas.DrawRect(Bounds.ToSKRect(), fill);
		}
	}

	protected override void OnDrawOverlay(SKCanvas canvas)
	{
		// A hairline between a docked flyout and the detail.
		if (IsOverlay)
			return;
		using var line = new SKPaint { Color = SkiaTheme.Current.Outline.WithOpacity(0.6) };
		var x = IsRightToLeft ? 0 : (float)Width - 1;
		canvas.DrawRect(x, 0, 1, (float)Height, line);
	}
}

/// <summary>
/// FlyoutPage. Docked (split) when FlyoutPage asks for split mode, otherwise a pane that slides over the detail.
/// FlyoutPage decides when IsPresented may change, and disagreeing with it makes IsPresented throw; this handler
/// keeps CanChangeIsPresented in step with whether the pane is actually docked.
/// </summary>
public class FlyoutPageHandler : SkiaViewHandler<IFlyoutView, SkiaFlyoutView>
{
	const double DefaultFlyoutWidth = 300;

	/// <summary>Window width from which a flyout with the Default behavior docks.</summary>
	public static double SplitThreshold { get; set; } = 900;

	public static IPropertyMapper<IFlyoutView, FlyoutPageHandler> Mapper =
		new PropertyMapper<IFlyoutView, FlyoutPageHandler>(SkiaViewHandler.ViewMapper)
		{
			[nameof(IFlyoutView.Flyout)] = MapFlyout,
			[nameof(IFlyoutView.Detail)] = MapDetail,
			[nameof(IFlyoutView.IsPresented)] = MapIsPresented,
			[nameof(FlyoutPage.FlyoutLayoutBehavior)] = MapIsPresented,
			[nameof(IFlyoutView.FlyoutWidth)] = MapIsPresented,
		};

	public FlyoutPageHandler() : base(Mapper)
	{
	}

	SkiaView? _flyout;
	SkiaView? _detail;
	bool _split;
	bool _arranged;
	double _open;
	TimeSpan _animationStart = TimeSpan.MinValue;
	double _animationFrom;

	protected override SkiaFlyoutView CreatePlatformView() => new();

	protected override void ConnectHandler(SkiaFlyoutView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.Scrim.Tapped += OnScrimTapped;
		platformView.KeyDown += OnKeyDown;
	}

	protected override void DisconnectHandler(SkiaFlyoutView platformView)
	{
		platformView.Scrim.Tapped -= OnScrimTapped;
		platformView.KeyDown -= OnKeyDown;
		base.DisconnectHandler(platformView);
	}

	void OnScrimTapped(object? sender, EventArgs e) => Close();

	void OnKeyDown(object? sender, SkiaKeyEventArgs e)
	{
		if (e.Key == "Escape" && !_split && VirtualView.IsPresented)
		{
			e.Handled = true;
			Close();
		}
	}

	void Close()
	{
		if (VirtualView is IFlyoutPageController { CanChangeIsPresented: true })
			VirtualView.IsPresented = false;
	}

	/// <summary>True when the flyout is docked beside the detail rather than floating over it.</summary>
	public static bool IsSplit(FlyoutPage page) => page.Handler is FlyoutPageHandler { _split: true };

	bool ComputeSplit(Size size)
		=> VirtualView is IFlyoutPageController controller
			? controller.ShouldShowSplitMode
			: size.Width >= SplitThreshold;

	double FlyoutWidth(double available)
	{
		var width = VirtualView.FlyoutWidth > 0 ? VirtualView.FlyoutWidth : DefaultFlyoutWidth;
		return Math.Min(width, available * 0.85);
	}

	public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
		=> new(double.IsFinite(widthConstraint) ? widthConstraint : 0, double.IsFinite(heightConstraint) ? heightConstraint : 0);

	public override void PlatformArrange(Rect frame)
	{
		base.PlatformArrange(frame);
		var controller = VirtualView as IFlyoutPageController;
		var split = ComputeSplit(frame.Size);
		if (!_arranged || split != _split)
		{
			_arranged = true;
			_split = split;
			// MAUI's semantics: a split flyout is presented and can't be dismissed.
			if (split && controller is not null && !VirtualView.IsPresented)
			{
				controller.CanChangeIsPresented = true;
				VirtualView.IsPresented = true;
			}
			_open = split || VirtualView.IsPresented ? 1 : 0;
			RefreshDetailBar();
		}
		if (controller is not null && controller.CanChangeIsPresented == split)
			controller.CanChangeIsPresented = !split;

		var node = PlatformView;
		var flyoutWidth = FlyoutWidth(frame.Width);
		var rtl = node.IsRightToLeft;
		var detailX = _split && !rtl ? flyoutWidth : 0;
		var detailWidth = _split ? frame.Width - flyoutWidth : frame.Width;

		node.DetailHost.Frame = new Rect(detailX, 0, detailWidth, frame.Height);
		node.Pane.IsOverlay = !_split;
		node.Scrim.Frame = new Rect(0, 0, frame.Width, frame.Height);
		ApplyOpen();

		if (VirtualView.Flyout is { } flyout)
		{
			flyout.Measure(flyoutWidth, frame.Height);
			flyout.Arrange(new Rect(0, 0, flyoutWidth, frame.Height));
		}
		if (VirtualView.Detail is { } detail)
		{
			detail.Measure(detailWidth, frame.Height);
			detail.Arrange(new Rect(0, 0, detailWidth, frame.Height));
		}
	}

	/// <summary>Places the pane for the current open amount (0 closed, 1 open).</summary>
	void ApplyOpen()
	{
		var node = PlatformView;
		var width = FlyoutWidth(node.Width);
		var rtl = node.IsRightToLeft;
		var hidden = (1 - _open) * width;
		var x = rtl ? node.Width - width + hidden : -hidden;
		node.Pane.Frame = new Rect(x, 0, width, node.Height);
		node.Pane.IsVisible = _open > 0;
		node.Scrim.Amount = _split ? 0 : _open;
	}

	void AnimateTo(double target)
	{
		if (PlatformView.Root is null || _split)
		{
			_open = target;
			ApplyOpen();
			return;
		}
		_animationFrom = _open;
		_animationStart = TimeSpan.MinValue;
		var targetValue = target;
		PlatformView.RequestAnimationFrame(Step);

		void Step(TimeSpan now)
		{
			if (_animationStart == TimeSpan.MinValue)
				_animationStart = now;
			var t = Math.Clamp((now - _animationStart).TotalMilliseconds / 220, 0, 1);
			_open = _animationFrom + (targetValue - _animationFrom) * (1 - Math.Pow(1 - t, 3));
			ApplyOpen();
			if (t < 1)
				PlatformView.RequestAnimationFrame(Step);
		}
	}

	void RefreshDetailBar()
	{
		if (VirtualView.Detail?.Handler is NavigationPageHandler navigation)
			navigation.RefreshBar();
	}

	public static void MapFlyout(FlyoutPageHandler handler, IFlyoutView view)
	{
		if (handler._flyout is not null)
			handler.PlatformView.Pane.Remove(handler._flyout);
		handler._flyout = view.Flyout is null ? null : handler.ToPlatform(view.Flyout);
		if (handler._flyout is not null)
			handler.PlatformView.Pane.Add(handler._flyout);
		handler.PlatformView.InvalidateLayout();
	}

	public static void MapDetail(FlyoutPageHandler handler, IFlyoutView view)
	{
		if (handler._detail is not null)
			handler.PlatformView.DetailHost.Remove(handler._detail);
		handler._detail = view.Detail is null ? null : handler.ToPlatform(view.Detail);
		if (handler._detail is not null)
			handler.PlatformView.DetailHost.Add(handler._detail);
		handler.PlatformView.InvalidateLayout();
		handler.RefreshDetailBar();
	}

	public static void MapIsPresented(FlyoutPageHandler handler, IFlyoutView view)
	{
		if (!handler._arranged)
			return;
		var target = handler._split || view.IsPresented ? 1 : 0;
		if (target != handler._open)
			handler.AnimateTo(target);
		handler.PlatformView.InvalidateLayout();
	}
}

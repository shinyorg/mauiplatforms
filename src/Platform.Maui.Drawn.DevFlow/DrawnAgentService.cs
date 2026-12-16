using Microsoft.Maui.Controls;
using Microsoft.Maui.DevFlow.Agent.Core;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Drawn.Automation;

namespace Microsoft.Maui.Platform.Drawn.DevFlow;

/// <summary>
/// The DevFlow agent for apps on a drawn backend. DevFlow's core does everything it can through MAUI (the tree,
/// properties, Button.SendClicked, ScrollView.ScrollToAsync, ...); this fills in what it would ask the platform's
/// views for, through <see cref="IDrawnPlatform.Automation"/>: window bounds, screenshots, and real input (taps,
/// drags, long presses, swipes, pinches, wheel scrolling) sent into the drawn scene. Taps go to the point only when
/// the view is what input there reaches, so a covered view isn't tapped through whatever lies over it.
/// </summary>
public class DrawnAgentService : MauiDevFlowAgentService
{
	// Pointer ids for synthetic input, well clear of the ids hosts give real pointers.
	long _nextPointerId = 9_000_000;

	public DrawnAgentService(AgentOptions? options = null) : base(options)
	{
	}

	/// <summary>The host operating system's name, as DevFlow's other agents report theirs.</summary>
	public static string HostPlatformName
		=> OperatingSystem.IsIOS() ? "iOS"
		: OperatingSystem.IsAndroid() ? "Android"
		: OperatingSystem.IsMacCatalyst() ? "MacCatalyst"
		: OperatingSystem.IsMacOS() ? "macOS"
		: OperatingSystem.IsWindows() ? "WinUI"
		: OperatingSystem.IsBrowser() ? "Browser"
		: OperatingSystem.IsLinux() ? "Linux"
		: "Unknown";

	static bool IsTouchHost => OperatingSystem.IsIOS() || OperatingSystem.IsAndroid();

	// Taps use the host's own kind of pointer (hover and click counts differ); gestures are always touch, which is
	// what pans, swipes and pinches recognize everywhere.
	static DrawnPointerDevice TapDevice => IsTouchHost ? DrawnPointerDevice.Touch : DrawnPointerDevice.Mouse;

	internal static IDrawnAutomation? Automation => DrawnPlatform.CurrentOrNull?.Automation;

	protected override string PlatformName => HostPlatformName;

	protected override string IdiomName => IsTouchHost ? "Phone" : OperatingSystem.IsBrowser() ? "Web" : "Desktop";

	protected override VisualTreeWalker CreateTreeWalker() => new DrawnVisualTreeWalker();

	// Screenshots come back at the window's own scale.
	protected override bool SupportsScreenshotResolutionHints => false;

	// ── Windows ─────────────────────────────────────────────────────────────

	static IDrawnAutomationWindow? WindowOf(IView? view) => view is null ? null : Automation?.WindowOf(view);

	static IDrawnAutomationWindow? WindowOf(IWindow? window) => WindowOf((window as Window)?.Page);

	protected override double GetWindowDisplayDensity(IWindow? window) => WindowOf(window)?.Scale ?? base.GetWindowDisplayDensity(window);

	protected override (double width, double height) GetNativeWindowSize(IWindow window)
		=> WindowOf(window) is { } w ? (w.Size.Width, w.Size.Height) : base.GetNativeWindowSize(window);

	// ── Screenshots ─────────────────────────────────────────────────────────

	protected override Task<byte[]?> CaptureScreenshotAsync(VisualElement rootElement)
		=> Task.FromResult(WindowOf(rootElement)?.SnapshotPng());

	protected override Task<byte[]?> CaptureElementScreenshotAsync(VisualElement element)
		=> Task.FromResult(WindowOf(element) is { } window && window.BoundsOf(element) is { } bounds ? window.SnapshotPng(bounds) : null);

	protected override Task<byte[]?> CaptureFullScreenAsync(int? windowIndex = null)
	{
		var windows = Application.Current?.Windows;
		var index = windowIndex ?? 0;
		var window = windows is not null && index >= 0 && index < windows.Count ? windows[index] : null;
		return Task.FromResult(WindowOf(window)?.SnapshotPng());
	}

	// ── Taps ────────────────────────────────────────────────────────────────

	/// <summary>The element's centre in its window, when input there reaches it.</summary>
	static (IDrawnAutomationWindow Window, Point Point)? Target(VisualElement element, Point? local = null)
	{
		if (WindowOf(element) is not { } window || window.BoundsOf(element) is not { Width: > 0, Height: > 0 } bounds)
			return null;
		var point = local is { } p ? new Point(bounds.X + p.X, bounds.Y + p.Y) : bounds.Center;
		return window.Reaches(element, point) ? (window, point) : null;
	}

	bool Tap(IDrawnAutomationWindow window, Point point)
	{
		var id = Interlocked.Increment(ref _nextPointerId);
		var device = TapDevice;
		window.PointerMoved(id, point, device, DrawnPointerButtons.None);
		window.PointerPressed(id, point, device);
		window.PointerReleased(id, point, device);
		return true;
	}

	// Called first for Button and ImageButton: a real tap, so pressed states, commands and gesture recognizers all run.
	protected override Task<bool> TryNativeTapFirstAsync(VisualElement ve)
		=> Task.FromResult(Target(ve) is { } t && Tap(t.Window, t.Point));

	protected override bool TryNativeTap(VisualElement ve) => Target(ve) is { } t && Tap(t.Window, t.Point);

	protected override bool TryNativeTapOnHandler(IView view)
		=> view is VisualElement element && Target(element) is { } t ? Tap(t.Window, t.Point) : base.TryNativeTapOnHandler(view);

	protected override Task<PointTouchResult> TryNativePointTapAsync(VisualElement element, Point point)
	{
		if (Target(element, point) is not { } t)
			return Task.FromResult(PointTouchResult.Failed($"Input at ({point.X:0.#}, {point.Y:0.#}) doesn't reach the element (it is off screen or covered)"));
		Tap(t.Window, t.Point);
		return Task.FromResult(PointTouchResult.Delivered($"drawn {TapDevice} tap at ({t.Point.X:0.#}, {t.Point.Y:0.#}) in the window"));
	}

	protected override async Task<string?> TryNativeDoubleTap(VisualElement element)
	{
		if (Target(element) is not { } t)
			return null;
		await OnUi(element, () => Tap(t.Window, t.Point));
		await Task.Delay(60).ConfigureAwait(false);
		await OnUi(element, () => Tap(t.Window, t.Point));
		return "drawn double tap";
	}

	protected override async Task<string?> TryNativeLongPress(VisualElement element, int durationMs)
	{
		if (Target(element) is not { } t)
			return null;
		var id = Interlocked.Increment(ref _nextPointerId);
		await OnUi(element, () => t.Window.PointerPressed(id, t.Point, DrawnPointerDevice.Touch));
		await Task.Delay(Math.Max(durationMs, 600)).ConfigureAwait(false);
		await OnUi(element, () => t.Window.PointerReleased(id, t.Point, DrawnPointerDevice.Touch));
		return "drawn long press";
	}

	// ── Drags, swipes, pans and pinches ─────────────────────────────────────

	protected override async Task<PointTouchResult> TryNativePointDragAsync(VisualElement element, Point from, VisualElement endElement, Point to, int holdMs, int durationMs, int steps)
	{
		if (Target(element, from) is not { } start)
			return PointTouchResult.Failed($"Input at ({from.X:0.#}, {from.Y:0.#}) doesn't reach the element (it is off screen or covered)");
		if (start.Window.BoundsOf(endElement) is not { } end)
			return PointTouchResult.Failed("The drop target isn't in the same window");
		var target = new Point(end.X + to.X, end.Y + to.Y);
		await Drag(element, start.Window, [(start.Point, target)], holdMs, durationMs, steps);
		return PointTouchResult.Delivered($"drawn drag from ({start.Point.X:0.#}, {start.Point.Y:0.#}) to ({target.X:0.#}, {target.Y:0.#}) in the window");
	}

	protected override async Task<string?> TryNativeSwipe(VisualElement element, string direction, double distance, int durationMs)
	{
		if (Target(element) is not { } t)
			return null;
		var d = distance > 0 ? distance : 200;
		var (dx, dy) = direction.ToLowerInvariant() switch
		{
			"left" => (-d, 0d),
			"right" => (d, 0d),
			"up" => (0d, -d),
			"down" => (0d, d),
			_ => (0d, 0d),
		};
		if (dx == 0 && dy == 0)
			return null;
		// A swipe crosses its element: centred on it, so it starts and ends on the same view.
		var from = new Point(t.Point.X - dx / 2, t.Point.Y - dy / 2);
		await Drag(element, t.Window, [(from, new Point(from.X + dx, from.Y + dy))], 0, durationMs > 0 ? durationMs : 150, 12);
		return $"drawn swipe {direction}";
	}

	protected override async Task<string?> TryNativePan(VisualElement element, double deltaX, double deltaY, int durationMs, int steps)
	{
		if (Target(element) is not { } t)
			return null;
		await Drag(element, t.Window, [(t.Point, new Point(t.Point.X + deltaX, t.Point.Y + deltaY))], 0, durationMs, steps);
		return "drawn pan";
	}

	protected override async Task<string?> TryNativePinch(VisualElement element, double scale, Point origin, int durationMs, int steps)
	{
		if (Target(element) is not { } t || t.Window.BoundsOf(element) is not { } bounds || scale <= 0)
			return null;
		var centre = Focus(bounds, origin);
		var startSpread = Math.Min(bounds.Width, bounds.Height) / 6;
		var endSpread = startSpread * scale;
		await Drag(element, t.Window,
		[
			(new Point(centre.X - startSpread, centre.Y), new Point(centre.X - endSpread, centre.Y)),
			(new Point(centre.X + startSpread, centre.Y), new Point(centre.X + endSpread, centre.Y)),
		], 0, durationMs, steps);
		return $"drawn pinch ×{scale:0.##}";
	}

	protected override async Task<string?> TryNativeRotate(VisualElement element, double degrees, Point origin, int durationMs, int steps)
	{
		if (Target(element) is not { } t || t.Window.BoundsOf(element) is not { } bounds)
			return null;
		var centre = Focus(bounds, origin);
		var radius = Math.Min(bounds.Width, bounds.Height) / 6;
		var turn = degrees * Math.PI / 180;
		Point At(double angle) => new(centre.X + Math.Cos(angle) * radius, centre.Y + Math.Sin(angle) * radius);
		// Two fingers opposite each other, both turning by the angle: sampled along the arc, not a straight chord.
		var count = Math.Max(steps, 8);
		var ids = new[] { Interlocked.Increment(ref _nextPointerId), Interlocked.Increment(ref _nextPointerId) };
		await OnUi(element, () =>
		{
			t.Window.PointerPressed(ids[0], At(0), DrawnPointerDevice.Touch);
			t.Window.PointerPressed(ids[1], At(Math.PI), DrawnPointerDevice.Touch);
		});
		for (var i = 1; i <= count; i++)
		{
			await Task.Delay(Math.Max(durationMs, 1) / count).ConfigureAwait(false);
			var angle = turn * i / count;
			await OnUi(element, () =>
			{
				t.Window.PointerMoved(ids[0], At(angle), DrawnPointerDevice.Touch, DrawnPointerButtons.Primary);
				t.Window.PointerMoved(ids[1], At(Math.PI + angle), DrawnPointerDevice.Touch, DrawnPointerButtons.Primary);
			});
		}
		await OnUi(element, () =>
		{
			t.Window.PointerReleased(ids[0], At(turn), DrawnPointerDevice.Touch);
			t.Window.PointerReleased(ids[1], At(Math.PI + turn), DrawnPointerDevice.Touch);
		});
		return $"drawn rotate {degrees:0.#}°";
	}

	/// <summary>
	/// Touch pointers going down together, held for <paramref name="holdMs"/>, moving in <paramref name="steps"/>
	/// steps over <paramref name="durationMs"/>, and lifting together. Each step runs on the UI thread with the
	/// delay between them off it, so the scene draws and its gestures see real time pass.
	/// </summary>
	async Task Drag(VisualElement element, IDrawnAutomationWindow window, (Point From, Point To)[] paths, int holdMs, int durationMs, int steps)
	{
		var count = Math.Max(steps, 2);
		var ids = paths.Select(_ => Interlocked.Increment(ref _nextPointerId)).ToArray();
		Point At(int path, double fraction) => new(
			paths[path].From.X + (paths[path].To.X - paths[path].From.X) * fraction,
			paths[path].From.Y + (paths[path].To.Y - paths[path].From.Y) * fraction);

		await OnUi(element, () =>
		{
			for (var p = 0; p < paths.Length; p++)
				window.PointerPressed(ids[p], paths[p].From, DrawnPointerDevice.Touch);
		});
		if (holdMs > 0)
			await Task.Delay(holdMs).ConfigureAwait(false);
		for (var i = 1; i <= count; i++)
		{
			await Task.Delay(Math.Max(durationMs, 1) / count).ConfigureAwait(false);
			var fraction = (double)i / count;
			await OnUi(element, () =>
			{
				for (var p = 0; p < paths.Length; p++)
					window.PointerMoved(ids[p], At(p, fraction), DrawnPointerDevice.Touch, DrawnPointerButtons.Primary);
			});
		}
		await OnUi(element, () =>
		{
			for (var p = 0; p < paths.Length; p++)
				window.PointerReleased(ids[p], paths[p].To, DrawnPointerDevice.Touch);
		});
	}

	// DevFlow gives a gesture's focal point as a fraction of the element (0..1 each way).
	static Point Focus(Rect bounds, Point origin) => new(bounds.X + bounds.Width * origin.X, bounds.Y + bounds.Height * origin.Y);

	static Task OnUi(VisualElement element, Action action) => element.Dispatcher.DispatchAsync(action);

	static Task OnUi(VisualElement element, Func<bool> action) => element.Dispatcher.DispatchAsync(action);

	// ── Scrolling ───────────────────────────────────────────────────────────

	// DevFlow's deltas are the content offset's change (positive Y moves towards the end), as a wheel's are here.
	protected override Task<bool> TryNativeScroll(VisualElement element, double deltaX, double deltaY)
	{
		if (WindowOf(element) is not { } window || window.BoundsOf(element) is not { } bounds)
			return Task.FromResult(false);
		return Task.FromResult(window.Wheel(bounds.Center, deltaX, deltaY));
	}

	protected override Task<bool> TryNativeScrollOnHandler(IView view, double deltaX, double deltaY)
		=> view is VisualElement element ? TryNativeScroll(element, deltaX, deltaY) : base.TryNativeScrollOnHandler(view, deltaX, deltaY);
}

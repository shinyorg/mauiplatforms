using System.Text.Json;
using System.Text.Json.Nodes;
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

	DrawnVisualTreeWalker? _walker;

	protected override VisualTreeWalker CreateTreeWalker() => _walker = new DrawnVisualTreeWalker();

	// Screenshots come back at the window's own scale.
	protected override bool SupportsScreenshotResolutionHints => false;

	// ── Windows ─────────────────────────────────────────────────────────────

	static IDrawnAutomationWindow? WindowOf(IView? view) => view is null ? null : Automation?.WindowOf(view);

	static IDrawnAutomationWindow? WindowOf(IWindow? window) => WindowOf((window as Window)?.Page);

	protected override double GetWindowDisplayDensity(IWindow? window) => WindowOf(window)?.Scale ?? base.GetWindowDisplayDensity(window);

	protected override (double width, double height) GetNativeWindowSize(IWindow window)
		=> WindowOf(window) is { } w ? (w.Size.Width, w.Size.Height) : base.GetNativeWindowSize(window);

	// ── Screenshots ─────────────────────────────────────────────────────────

	// Platform views over the canvas (web views) are captured by their hosts and drawn in: the canvas alone has a hole there.

	protected override Task<byte[]?> CaptureScreenshotAsync(VisualElement rootElement)
		=> Snapshot(rootElement.Dispatcher, () => WindowOf(rootElement) is { } window ? (window, null) : null);

	protected override Task<byte[]?> CaptureElementScreenshotAsync(VisualElement element)
		=> Snapshot(element.Dispatcher, () => WindowOf(element) is { } window && window.BoundsOf(element) is { } bounds ? (window, bounds) : null);

	protected override Task<byte[]?> CaptureFullScreenAsync(int? windowIndex = null)
	{
		var windows = Application.Current?.Windows;
		var index = windowIndex ?? 0;
		var window = windows is not null && index >= 0 && index < windows.Count ? windows[index] : null;
		return window is null ? Task.FromResult<byte[]?>(null) : Snapshot(window.Dispatcher, () => WindowOf(window) is { } w ? (w, null) : null);
	}

	// On the UI thread: the scene and the platform views are read there.
	static Task<byte[]?> Snapshot(IDispatcher dispatcher, Func<(IDrawnAutomationWindow Window, Rect? Crop)?> target)
		=> dispatcher.DispatchAsync(() => target() is { } t ? t.Window.SnapshotPngAsync(t.Crop) : Task.FromResult<byte[]?>(null));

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
		// No real pointer stays there: a hover left behind would bring up tooltips over the next screenshot.
		if (device == DrawnPointerDevice.Mouse)
			window.PointerExited();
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

	// ── The tree ────────────────────────────────────────────────────────────

	/// <summary>
	/// DevFlow's tree, with two corrections: a window that's open shows as visible and enabled (DevFlow's walker only
	/// reads those from views, so every window came out hidden and disabled), and a tree deeper than System.Text.Json's
	/// default 64 levels (each element is two: itself and its children) is still returned: DevFlow's response fails on
	/// one, and real apps' trees reach 32 elements deep.
	/// </summary>
	protected override async Task<HttpResponse> HandleTree(HttpRequest request)
	{
		HttpResponse response;
		try
		{
			response = await base.HandleTree(request);
		}
		catch (JsonException)
		{
			return await DeepTree(request);
		}
		return response.StatusCode == 200 && response.Body is { } body ? WithOpenWindows(response, body) : response;
	}

	static readonly JsonSerializerOptions DeepJson = new() { WriteIndented = true, MaxDepth = 4096 };

	/// <summary>The tree walked and serialized here, without the depth limit (and without DevFlow's capture stamps).</summary>
	async Task<HttpResponse> DeepTree(HttpRequest request)
	{
		if (_app is not { } app || _walker is not { } walker)
			return HttpResponse.Error("Agent not bound to app", 400, null, null);
		var depth = request.QueryParams.TryGetValue("depth", out var d) && int.TryParse(d, out var parsed) ? parsed : 0;
		var windowIndex = ParseWindowIndex(request);
		var tree = await app.Dispatcher.DispatchAsync(() => walker.WalkTree(app, depth, windowIndex));
		foreach (var window in tree.Where(e => e.Type == "Window"))
		{
			window.IsVisible = true;
			window.IsEnabled = true;
		}
		var envelope = request.QueryParams.TryGetValue("envelope", out var e) && bool.TryParse(e, out var wrap) && wrap;
		object body = envelope ? new Dictionary<string, object> { ["elements"] = tree } : tree;
		return new HttpResponse { Body = AgentJson.Serialize(body, DeepJson) };
	}

	static HttpResponse WithOpenWindows(HttpResponse response, string body)
	{
		try
		{
			var node = JsonNode.Parse(body, documentOptions: new JsonDocumentOptions { MaxDepth = 4096 });
			var elements = node is JsonObject wrapper ? wrapper["elements"] as JsonArray : node as JsonArray;
			foreach (var window in (elements ?? []).OfType<JsonObject>().Where(w => (string?)w["type"] == "Window"))
			{
				window["isVisible"] = true;
				window["isEnabled"] = true;
				// "state" repeats them, and DevFlow's client reads them from there.
				if (window["state"] is JsonObject state)
				{
					state["displayed"] = true;
					state["enabled"] = true;
				}
			}
			response.Body = node?.ToJsonString(DeepJson) ?? body;
		}
		catch (JsonException)
		{
		}
		return response;
	}

	/// <summary>
	/// DevFlow's query, with the elements that show first: `ui tap --text` takes the first match, and an app with a
	/// layout per window size has a hidden copy of the same text (the wide layout's, at phone size) earlier in the tree.
	/// </summary>
	protected override async Task<HttpResponse> HandleQuery(HttpRequest request)
	{
		var response = await base.HandleQuery(request);
		if (response.StatusCode != 200 || response.Body is not { } body)
			return response;
		try
		{
			if (JsonNode.Parse(body, documentOptions: new JsonDocumentOptions { MaxDepth = 4096 }) is JsonArray elements)
			{
				var ordered = elements.OrderBy(e => e?["isVisible"]?.GetValue<bool>() == true ? 0 : 1).Select(e => e?.DeepClone()).ToArray();
				response.Body = new JsonArray(ordered).ToJsonString(DeepJson);
			}
		}
		catch (JsonException)
		{
		}
		return response;
	}

	// ── Menus ───────────────────────────────────────────────────────────────

	// Drawn menus (context menus, drop-downs) are drawn in the scene, not the platform's: `ui menu list` shows the open
	// ones as the native menu, and `ui menu invoke` picks their items. `ui menu invoke --key` with no menu item for the
	// key presses it in the scene instead (Escape closes a menu; any key reaches the focused view).

	protected override bool IsNativeMenusSupported => true;

	protected override Task<object?> GetNativeMenusAsync()
		=> OnMain(() => (object?)new Dictionary<string, object>
		{
			["source"] = "drawn",
			["items"] = Windows().SelectMany(w => w.Window.OpenMenus.Select((menu, m) => (Menu: menu, Id: $"drawn:w{w.Index}/m{m}")))
				.SelectMany(menu => MenuItems(menu.Menu.Items, menu.Id, ""))
				.ToList(),
		});

	static List<object> MenuItems(IReadOnlyList<DrawnMenuItem> items, string idPrefix, string pathPrefix)
		=> items.Select((item, i) => (object)new Dictionary<string, object?>
		{
			["id"] = $"{idPrefix}/{i}",
			["title"] = item.Text,
			["path"] = item.IsSeparator ? null : CombineMenuPath(pathPrefix, item.Text),
			["enabled"] = item.IsEnabled,
			["separator"] = item.IsSeparator,
			["checked"] = item.IsChecked,
			["shortcut"] = item.Shortcut,
			["hasSubmenu"] = item.Items is { Count: > 0 },
			["items"] = item.Items is { Count: > 0 } children ? MenuItems(children, $"{idPrefix}/{i}", CombineMenuPath(pathPrefix, item.Text)) : null,
		}).ToList();

	protected override Task<MenuInvokeResult?> InvokeNativeMenuAsync(MenuInvokeRequest request) => OnMain(() => InvokeDrawnMenu(request));

	MenuInvokeResult? InvokeDrawnMenu(MenuInvokeRequest request)
	{
		var windows = Windows().Where(w => request.Window is not { } index || w.Index == index).ToList();
		var match = windows
			.SelectMany(w => w.Window.OpenMenus.Select((menu, m) => (w.Window, Found: FindMenuItem(menu.Items, $"drawn:w{w.Index}/m{m}", "", [], request))))
			.FirstOrDefault(m => m.Found is not null);
		if (match.Found is { } found)
		{
			var picked = match.Window.InvokeMenuItem(found.Titles);
			return new MenuInvokeResult
			{
				Success = picked,
				Source = "drawn",
				Title = found.Titles[^1],
				Path = found.Path,
				Error = picked ? null : $"Menu item '{found.Path}' is disabled",
			};
		}
		if (string.IsNullOrWhiteSpace(request.Key) || windows.FirstOrDefault() is not { Window: { } target })
			return null;
		var key = KeyName(request.Key.Trim());
		var modifiers = Modifiers(request.Modifiers);
		target.KeyDown(key, modifiers);
		target.KeyUp(key, modifiers);
		return new MenuInvokeResult { Success = true, Source = "drawn", Action = "key", Title = key };
	}

	/// <summary>The item the request names (by id, path or title), with the titles leading to it.</summary>
	static (string Path, IReadOnlyList<string> Titles)? FindMenuItem(IReadOnlyList<DrawnMenuItem> items, string idPrefix, string pathPrefix, IReadOnlyList<string> titles, MenuInvokeRequest request)
	{
		var candidates = items.Select((item, i) => (Item: item, Id: $"{idPrefix}/{i}", Path: CombineMenuPath(pathPrefix, item.Text), Titles: (IReadOnlyList<string>)[.. titles, item.Text]))
			.Where(c => !c.Item.IsSeparator)
			.ToList();
		var direct = candidates.FirstOrDefault(c => c.Item.Items is not { Count: > 0 }
			&& ((request.Id is { } id && id == c.Id)
				|| (request.Path is { } path && string.Equals(path.Trim().Trim('/'), c.Path, StringComparison.OrdinalIgnoreCase))
				|| (request.Title is { } title && string.Equals(title, c.Item.Text, StringComparison.OrdinalIgnoreCase))));
		if (direct.Item is not null)
			return (direct.Path, direct.Titles);
		return candidates.Where(c => c.Item.Items is { Count: > 0 })
			.Select(c => FindMenuItem(c.Item.Items!, c.Id, c.Path, c.Titles, request))
			.FirstOrDefault(found => found is not null);
	}

	static string KeyName(string key) => key.ToLowerInvariant() switch
	{
		"esc" or "escape" => "Escape",
		"enter" or "return" => "Enter",
		"tab" => "Tab",
		"space" => " ",
		"backspace" => "Backspace",
		"delete" or "del" => "Delete",
		"up" or "arrowup" => "ArrowUp",
		"down" or "arrowdown" => "ArrowDown",
		"left" or "arrowleft" => "ArrowLeft",
		"right" or "arrowright" => "ArrowRight",
		"home" => "Home",
		"end" => "End",
		"pageup" => "PageUp",
		"pagedown" => "PageDown",
		_ => key,
	};

	static DrawnKeyModifiers Modifiers(string? modifiers)
		=> (modifiers ?? "").Split([',', '+', ' ', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			.Select(m => m.ToLowerInvariant() switch
			{
				"shift" => DrawnKeyModifiers.Shift,
				"ctrl" or "control" => DrawnKeyModifiers.Control,
				"alt" or "option" or "opt" => DrawnKeyModifiers.Alt,
				"cmd" or "command" or "meta" or "super" or "win" => DrawnKeyModifiers.Meta,
				// ⌘ on Apple platforms, Ctrl elsewhere, as Shiny's keyboard shortcuts read it.
				"primary" => OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst() ? DrawnKeyModifiers.Meta : DrawnKeyModifiers.Control,
				_ => DrawnKeyModifiers.None,
			})
			.Aggregate(DrawnKeyModifiers.None, (all, m) => all | m);

	/// <summary>The app's drawn windows, with their index in Application.Windows.</summary>
	static IEnumerable<(int Index, IDrawnAutomationWindow Window)> Windows()
		=> (Application.Current?.Windows ?? []).Select((window, i) => (Index: i, Window: WindowOf(window)))
			.Where(w => w.Window is not null)
			.Select(w => (w.Index, w.Window!));

	Task<T> OnMain<T>(Func<T> action)
		=> (_app?.Dispatcher ?? Application.Current?.Dispatcher) is { } dispatcher ? dispatcher.DispatchAsync(action) : Task.FromResult(action());
}

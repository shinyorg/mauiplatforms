using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Drawn.Automation;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Controls;
using Microsoft.Maui.Platform.Skia.Handlers;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Drawn.Skia;

/// <summary>The Skia backend's <see cref="IDrawnAutomation"/>: a view's node, its root, and input sent into that root.</summary>
sealed class SkiaDrawnAutomation : IDrawnAutomation
{
	public static SkiaDrawnAutomation Instance { get; } = new();

	public IDrawnAutomationWindow? WindowOf(IView view)
		=> NodeOf(view)?.Root is { } root ? new SkiaDrawnAutomationWindow(root) : null;

	internal static SkiaView? NodeOf(IView view)
		=> view.Handler is { } handler ? (handler as ISkiaViewHandler)?.Node ?? handler.PlatformView as SkiaView : null;
}

sealed class SkiaDrawnAutomationWindow(SkiaRoot root) : IDrawnAutomationWindow
{
	public Size Size => new(root.Width, root.Height);

	public double Scale => root.Host.Scale;

	public Rect? BoundsOf(IView view)
	{
		root.UpdateLayout();
		return SkiaDrawnAutomation.NodeOf(view) is { } node && node.Root == root ? Box(node) : null;
	}

	/// <summary>The box around <paramref name="node"/>'s corners in the window (transforms included).</summary>
	static Rect Box(SkiaView node)
	{
		var corners = new[] { node.ToRoot(Point.Zero), node.ToRoot(new Point(node.Width, 0)), node.ToRoot(new Point(0, node.Height)), node.ToRoot(new Point(node.Width, node.Height)) };
		var left = corners.Min(p => p.X);
		var top = corners.Min(p => p.Y);
		return new Rect(left, top, corners.Max(p => p.X) - left, corners.Max(p => p.Y) - top);
	}

	public bool IsShown(IView view)
	{
		root.UpdateLayout();
		if (SkiaDrawnAutomation.NodeOf(view) is not { } node || node.Root != root || node.Width <= 0 || node.Height <= 0)
			return false;
		var shown = Box(node).Intersect(new Rect(0, 0, root.Width, root.Height));
		for (var at = node; at is not null && at != root; at = at.Parent)
		{
			if (!at.IsVisible || at.Opacity <= 0)
				return false;
			// Scroll views clip their content whether or not they say so.
			if (at != node && (at.ClipsToBounds || at is SkiaScrollView))
				shown = shown.Intersect(Box(at));
		}
		return shown.Width > 0 && shown.Height > 0;
	}

	public bool Reaches(IView view, Point point)
	{
		root.UpdateLayout();
		if (SkiaDrawnAutomation.NodeOf(view) is not { } node)
			return false;
		var hit = root.HitTestWindow(point);
		// The view itself, or one inside it, takes the input there.
		for (var at = hit; at is not null; at = at.Parent)
		{
			if (at == node)
				return true;
		}
		// A view that takes no input (a label in a row that handles taps) lets it through to an ancestor, as it does a
		// real finger: that counts, as long as the point is in what shows of the view, inside every view between the two
		// (so not a label scrolled out of its scroll view's viewport, the point landing on the page behind it).
		for (var at = node; at is not null; at = at.Parent)
		{
			if (!at.IsVisible || !at.Bounds.Contains(at.FromRoot(point)))
				return false;
			if (at == hit)
				return true;
		}
		// Nothing there takes input (a label on a page with no handlers): nothing covers the view either.
		return hit is null;
	}

	public byte[]? SnapshotPng(Rect? crop = null)
	{
		using var image = root.Snapshot();
		return Encode(image, crop);
	}

	public async Task<byte[]?> SnapshotPngAsync(Rect? crop = null)
	{
		var scale = Scale;
		using var image = root.Snapshot();
		var natives = Descendants(root).OfType<SkiaNativeViewHost>()
			.Select(host => host.Native as ISkiaNativeSnapshot)
			.Where(native => native?.Placement is not null)
			.ToList();
		if (natives.Count == 0)
			return Encode(image, crop);
		using var surface = SKSurface.Create(new SKImageInfo(image.Width, image.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
		var canvas = surface.Canvas;
		canvas.DrawImage(image, 0, 0);
		foreach (var native in natives)
		{
			var placement = native!.Placement;
			var png = placement is null ? null : await native.SnapshotPngAsync(scale);
			if (png is not null && placement is { } p)
			{
				using var shot = SKImage.FromEncodedData(png);
				if (shot is not null)
				{
					canvas.Save();
					canvas.ClipRect(Scaled(p.Clip, scale));
					canvas.DrawImage(shot, Scaled(p.Bounds, scale), new SKSamplingOptions(SKFilterMode.Linear));
					canvas.Restore();
				}
			}
		}
		using var composed = surface.Snapshot();
		return Encode(composed, crop);
	}

	static SKRect Scaled(Rect r, double scale) => new((float)(r.X * scale), (float)(r.Y * scale), (float)(r.Right * scale), (float)(r.Bottom * scale));

	byte[]? Encode(SKImage image, Rect? crop)
	{
		using var cropped = crop is { } c ? image.Subset(SKRectI.Round(Scaled(c, Scale))) : null;
		using var data = (cropped ?? image).Encode(SKEncodedImageFormat.Png, 100);
		return data?.ToArray();
	}

	static IEnumerable<SkiaView> Descendants(SkiaView view)
		=> view.Children.SelectMany(child => Descendants(child).Prepend(child));

	public IReadOnlyList<DrawnMenu> OpenMenus
		=> root.Overlays.OfType<SkiaMenu>().Where(menu => !menu.IsSubmenu).Select(menu => new DrawnMenu(Items(menu.Entries))).ToList();

	static IReadOnlyList<DrawnMenuItem> Items(IReadOnlyList<SkiaMenuEntry> entries)
		=> entries.Select(e => new DrawnMenuItem(e.Text, e.IsEnabled, e.IsSeparator, e.IsChecked, e.Shortcut, e.Children is { Count: > 0 } children ? Items(children) : null)).ToList();

	public bool InvokeMenuItem(IReadOnlyList<string> path)
	{
		var found = root.Overlays.OfType<SkiaMenu>().Where(menu => !menu.IsSubmenu).Reverse()
			.Select(menu => (Menu: menu, Entry: Find(menu.Entries, path)))
			.FirstOrDefault(m => m.Entry is not null);
		return found.Entry is { } entry && found.Menu.Pick(entry);
	}

	/// <summary>The item at <paramref name="path"/> (titles, ignoring case), through enabled submenus only.</summary>
	static SkiaMenuEntry? Find(IReadOnlyList<SkiaMenuEntry> entries, IReadOnlyList<string> path)
	{
		var entry = path.Count == 0 ? null : entries.FirstOrDefault(e => !e.IsSeparator && string.Equals(e.Text, path[0], StringComparison.OrdinalIgnoreCase));
		if (entry is null || path.Count == 1)
			return entry;
		return entry.IsEnabled && entry.Children is { } children ? Find(children, path.Skip(1).ToList()) : null;
	}

	public void PointerExited() => root.OnPointerExitedWindow();

	public bool PointerPressed(long id, Point point, DrawnPointerDevice device, DrawnPointerButtons button, DrawnKeyModifiers modifiers)
		=> root.OnPointerPressed(id, point, Device(device), (SkiaPointerButtons)(int)button, (SkiaKeyModifiers)(int)modifiers);

	public bool PointerMoved(long id, Point point, DrawnPointerDevice device, DrawnPointerButtons buttons, DrawnKeyModifiers modifiers)
		=> root.OnPointerMoved(id, point, Device(device), (SkiaPointerButtons)(int)buttons, (SkiaKeyModifiers)(int)modifiers);

	public bool PointerReleased(long id, Point point, DrawnPointerDevice device, DrawnPointerButtons button, DrawnKeyModifiers modifiers)
		=> root.OnPointerReleased(id, point, Device(device), (SkiaPointerButtons)(int)button, (SkiaKeyModifiers)(int)modifiers);

	public void PointerCanceled(long id) => root.OnPointerCanceled(id);

	public bool Wheel(Point point, double deltaX, double deltaY, DrawnKeyModifiers modifiers)
		=> root.OnPointerWheel(point, new Vector2(deltaX, deltaY), (SkiaKeyModifiers)(int)modifiers);

	public bool KeyDown(string key, DrawnKeyModifiers modifiers, string? code) => root.OnKeyDown(key, (SkiaKeyModifiers)(int)modifiers, code: code);

	public bool KeyUp(string key, DrawnKeyModifiers modifiers, string? code) => root.OnKeyUp(key, (SkiaKeyModifiers)(int)modifiers, code);

	public void TextInput(string text) => root.OnTextInput(text);

	public bool Focus(IView view)
	{
		if (SkiaDrawnAutomation.NodeOf(view) is not { } node)
			return false;
		root.Focus(node);
		return root.FocusedView == node;
	}

	public void RequestAnimationFrame(Action<TimeSpan> callback) => root.RequestAnimationFrame(callback);

	static SkiaPointerDevice Device(DrawnPointerDevice device) => device switch
	{
		DrawnPointerDevice.Touch => SkiaPointerDevice.Touch,
		DrawnPointerDevice.Pen => SkiaPointerDevice.Pen,
		_ => SkiaPointerDevice.Mouse,
	};
}

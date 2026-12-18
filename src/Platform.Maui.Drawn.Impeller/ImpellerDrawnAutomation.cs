using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Drawn.Automation;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Controls;
using Microsoft.Maui.Platform.Impeller.Handlers;

namespace Microsoft.Maui.Platform.Drawn.Impeller;

/// <summary>The Impeller backend's <see cref="IDrawnAutomation"/>: a view's node, its root, and input sent into that root.</summary>
sealed class ImpellerDrawnAutomation : IDrawnAutomation
{
	public static ImpellerDrawnAutomation Instance { get; } = new();

	public IDrawnAutomationWindow? WindowOf(IView view)
		=> NodeOf(view)?.Root is { } root ? new ImpellerDrawnAutomationWindow(root) : null;

	internal static ImpellerView? NodeOf(IView view)
		=> view.Handler is { } handler ? (handler as IImpellerViewHandler)?.Node ?? handler.PlatformView as ImpellerView : null;
}

sealed class ImpellerDrawnAutomationWindow(ImpellerRoot root) : IDrawnAutomationWindow
{
	public Size Size => new(root.Width, root.Height);

	public double Scale => root.Host.Scale;

	public Rect? BoundsOf(IView view)
	{
		root.UpdateLayout();
		return ImpellerDrawnAutomation.NodeOf(view) is { } node && node.Root == root ? Box(node) : null;
	}

	/// <summary>The box around <paramref name="node"/>'s corners in the window (transforms included).</summary>
	static Rect Box(ImpellerView node)
	{
		var corners = new[] { node.ToRoot(Point.Zero), node.ToRoot(new Point(node.Width, 0)), node.ToRoot(new Point(0, node.Height)), node.ToRoot(new Point(node.Width, node.Height)) };
		var left = corners.Min(p => p.X);
		var top = corners.Min(p => p.Y);
		return new Rect(left, top, corners.Max(p => p.X) - left, corners.Max(p => p.Y) - top);
	}

	public bool IsShown(IView view)
	{
		root.UpdateLayout();
		if (ImpellerDrawnAutomation.NodeOf(view) is not { } node || node.Root != root || node.Width <= 0 || node.Height <= 0)
			return false;
		var shown = Box(node).Intersect(new Rect(0, 0, root.Width, root.Height));
		for (var at = node; at is not null && at != root; at = at.Parent)
		{
			if (!at.IsVisible || at.Opacity <= 0)
				return false;
			// Scroll views clip their content whether or not they say so.
			if (at != node && (at.ClipsToBounds || at is ImpellerScrollView))
				shown = shown.Intersect(Box(at));
		}
		return shown.Width > 0 && shown.Height > 0;
	}

	public bool Reaches(IView view, Point point)
	{
		root.UpdateLayout();
		if (ImpellerDrawnAutomation.NodeOf(view) is not { } node)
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
		if (root.Snapshot() is not { } image || ImpellerImaging.Codec is not { } codec)
			return null;
		var bitmap = crop is { } c ? Crop(image, c, Scale) : image;
		return codec.Encode(bitmap, RenderImageFormat.Png, 100);
	}

	public async Task<byte[]?> SnapshotPngAsync(Rect? crop = null)
	{
		if (root.Snapshot() is not { } image || ImpellerImaging.Codec is not { } codec)
			return null;
		var scale = Scale;
		var natives = Descendants(root).OfType<ImpellerNativeViewHost>()
			.Select(host => host.Native as IImpellerNativeSnapshot)
			.Where(native => native?.Placement is not null)
			.ToList();
		foreach (var native in natives)
		{
			var placement = native!.Placement;
			var png = placement is null ? null : await native.SnapshotPngAsync(scale);
			var shot = png is null ? null : codec.Decode(png, true, out _);
			if (shot is not null && placement is { } p)
				Blit(image, shot, p.Bounds, p.Clip, scale);
		}
		var bitmap = crop is { } c ? Crop(image, c, Scale) : image;
		return codec.Encode(bitmap, RenderImageFormat.Png, 100);
	}

	/// <summary>
	/// Draws <paramref name="source"/> over <paramref name="target"/>, stretched to <paramref name="bounds"/> and showing
	/// only <paramref name="clip"/> (window units): nearest pixel, copied as they are (platform views are opaque).
	/// </summary>
	static void Blit(RenderBitmap target, RenderBitmap source, Rect bounds, Rect clip, double scale)
	{
		var shown = bounds.Intersect(clip);
		var left = Math.Clamp((int)Math.Round(shown.X * scale), 0, target.Width);
		var top = Math.Clamp((int)Math.Round(shown.Y * scale), 0, target.Height);
		var right = Math.Clamp((int)Math.Round(shown.Right * scale), left, target.Width);
		var bottom = Math.Clamp((int)Math.Round(shown.Bottom * scale), top, target.Height);
		var width = Math.Max(1, bounds.Width * scale);
		var height = Math.Max(1, bounds.Height * scale);
		for (var y = top; y < bottom; y++)
		{
			var sy = Math.Clamp((int)((y - bounds.Y * scale) * source.Height / height), 0, source.Height - 1);
			for (var x = left; x < right; x++)
			{
				var sx = Math.Clamp((int)((x - bounds.X * scale) * source.Width / width), 0, source.Width - 1);
				Array.Copy(source.Pixels, (sy * source.Width + sx) * 4, target.Pixels, (y * target.Width + x) * 4, 4);
			}
		}
	}

	static IEnumerable<ImpellerView> Descendants(ImpellerView view)
		=> view.Children.SelectMany(child => Descendants(child).Prepend(child));

	public IReadOnlyList<DrawnMenu> OpenMenus
		=> root.Overlays.OfType<ImpellerMenu>().Where(menu => !menu.IsSubmenu).Select(menu => new DrawnMenu(Items(menu.Entries))).ToList();

	static IReadOnlyList<DrawnMenuItem> Items(IReadOnlyList<ImpellerMenuEntry> entries)
		=> entries.Select(e => new DrawnMenuItem(e.Text, e.IsEnabled, e.IsSeparator, e.IsChecked, e.Shortcut, e.Children is { Count: > 0 } children ? Items(children) : null)).ToList();

	public bool InvokeMenuItem(IReadOnlyList<string> path)
	{
		var found = root.Overlays.OfType<ImpellerMenu>().Where(menu => !menu.IsSubmenu).Reverse()
			.Select(menu => (Menu: menu, Entry: Find(menu.Entries, path)))
			.FirstOrDefault(m => m.Entry is not null);
		return found.Entry is { } entry && found.Menu.Pick(entry);
	}

	/// <summary>The item at <paramref name="path"/> (titles, ignoring case), through enabled submenus only.</summary>
	static ImpellerMenuEntry? Find(IReadOnlyList<ImpellerMenuEntry> entries, IReadOnlyList<string> path)
	{
		var entry = path.Count == 0 ? null : entries.FirstOrDefault(e => !e.IsSeparator && string.Equals(e.Text, path[0], StringComparison.OrdinalIgnoreCase));
		if (entry is null || path.Count == 1)
			return entry;
		return entry.IsEnabled && entry.Children is { } children ? Find(children, path.Skip(1).ToList()) : null;
	}

	public void PointerExited() => root.OnPointerExitedWindow();

	/// <summary>The pixels of <paramref name="crop"/> (window units, scaled to the bitmap's pixels), clamped to the bitmap.</summary>
	static RenderBitmap Crop(RenderBitmap image, Rect crop, double scale)
	{
		var left = Math.Clamp((int)Math.Round(crop.X * scale), 0, image.Width);
		var top = Math.Clamp((int)Math.Round(crop.Y * scale), 0, image.Height);
		var right = Math.Clamp((int)Math.Round(crop.Right * scale), left, image.Width);
		var bottom = Math.Clamp((int)Math.Round(crop.Bottom * scale), top, image.Height);
		var result = new RenderBitmap(Math.Max(1, right - left), Math.Max(1, bottom - top));
		var rowBytes = (right - left) * 4;
		for (var y = top; y < bottom; y++)
			Array.Copy(image.Pixels, (y * image.Width + left) * 4, result.Pixels, (y - top) * result.Width * 4, rowBytes);
		return result;
	}

	public bool PointerPressed(long id, Point point, DrawnPointerDevice device, DrawnPointerButtons button, DrawnKeyModifiers modifiers)
		=> root.OnPointerPressed(id, point, Device(device), (ImpellerPointerButtons)(int)button, (ImpellerKeyModifiers)(int)modifiers);

	public bool PointerMoved(long id, Point point, DrawnPointerDevice device, DrawnPointerButtons buttons, DrawnKeyModifiers modifiers)
		=> root.OnPointerMoved(id, point, Device(device), (ImpellerPointerButtons)(int)buttons, (ImpellerKeyModifiers)(int)modifiers);

	public bool PointerReleased(long id, Point point, DrawnPointerDevice device, DrawnPointerButtons button, DrawnKeyModifiers modifiers)
		=> root.OnPointerReleased(id, point, Device(device), (ImpellerPointerButtons)(int)button, (ImpellerKeyModifiers)(int)modifiers);

	public void PointerCanceled(long id) => root.OnPointerCanceled(id);

	public bool Wheel(Point point, double deltaX, double deltaY, DrawnKeyModifiers modifiers)
		=> root.OnPointerWheel(point, new Vector2(deltaX, deltaY), (ImpellerKeyModifiers)(int)modifiers);

	public bool KeyDown(string key, DrawnKeyModifiers modifiers, string? code) => root.OnKeyDown(key, (ImpellerKeyModifiers)(int)modifiers, code: code);

	public bool KeyUp(string key, DrawnKeyModifiers modifiers, string? code) => root.OnKeyUp(key, (ImpellerKeyModifiers)(int)modifiers, code);

	public void TextInput(string text) => root.OnTextInput(text);

	public bool Focus(IView view)
	{
		if (ImpellerDrawnAutomation.NodeOf(view) is not { } node)
			return false;
		root.Focus(node);
		return root.FocusedView == node;
	}

	public void RequestAnimationFrame(Action<TimeSpan> callback) => root.RequestAnimationFrame(callback);

	static ImpellerPointerDevice Device(DrawnPointerDevice device) => device switch
	{
		DrawnPointerDevice.Touch => ImpellerPointerDevice.Touch,
		DrawnPointerDevice.Pen => ImpellerPointerDevice.Pen,
		_ => ImpellerPointerDevice.Mouse,
	};
}

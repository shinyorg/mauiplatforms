using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Drawn.Automation;
using Microsoft.Maui.Platform.Impeller;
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
		if (ImpellerDrawnAutomation.NodeOf(view) is not { } node || node.Root != root)
			return null;
		var corners = new[] { node.ToRoot(Point.Zero), node.ToRoot(new Point(node.Width, 0)), node.ToRoot(new Point(0, node.Height)), node.ToRoot(new Point(node.Width, node.Height)) };
		var left = corners.Min(p => p.X);
		var top = corners.Min(p => p.Y);
		return new Rect(left, top, corners.Max(p => p.X) - left, corners.Max(p => p.Y) - top);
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
			if (!at.Bounds.Contains(at.FromRoot(point)))
				return false;
			if (at == hit)
				return true;
		}
		return false;
	}

	public byte[]? SnapshotPng(Rect? crop = null)
	{
		if (root.Snapshot() is not { } image || ImpellerImaging.Codec is not { } codec)
			return null;
		var bitmap = crop is { } c ? Crop(image, c, Scale) : image;
		return codec.Encode(bitmap, RenderImageFormat.Png, 100);
	}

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

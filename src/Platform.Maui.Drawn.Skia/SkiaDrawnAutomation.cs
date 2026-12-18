using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Drawn.Automation;
using Microsoft.Maui.Platform.Skia;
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
		if (SkiaDrawnAutomation.NodeOf(view) is not { } node || node.Root != root)
			return null;
		var corners = new[] { node.ToRoot(Point.Zero), node.ToRoot(new Point(node.Width, 0)), node.ToRoot(new Point(0, node.Height)), node.ToRoot(new Point(node.Width, node.Height)) };
		var left = corners.Min(p => p.X);
		var top = corners.Min(p => p.Y);
		return new Rect(left, top, corners.Max(p => p.X) - left, corners.Max(p => p.Y) - top);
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
			if (!at.Bounds.Contains(at.FromRoot(point)))
				return false;
			if (at == hit)
				return true;
		}
		return false;
	}

	public byte[]? SnapshotPng(Rect? crop = null)
	{
		using var image = root.Snapshot();
		var scale = Scale;
		using var cropped = crop is { } c ? image.Subset(SKRectI.Round(new SKRect((float)(c.X * scale), (float)(c.Y * scale), (float)(c.Right * scale), (float)(c.Bottom * scale)))) : null;
		using var data = (cropped ?? image).Encode(SKEncodedImageFormat.Png, 100);
		return data?.ToArray();
	}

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

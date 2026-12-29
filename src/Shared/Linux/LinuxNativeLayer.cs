using System.Runtime.InteropServices;
using Microsoft.Maui.Graphics;
using static Microsoft.Maui.Platform.LinuxHost.GObjectNative;
using static Microsoft.Maui.Platform.LinuxHost.GtkNative;

namespace Microsoft.Maui.Platform.LinuxHost;

/// <summary>
/// The layer platform views (web views) sit in over a window's drawn canvas: one widget added to the window's GtkOverlay
/// (above the accessibility layer), holding a clip box per view. Each clip box is sized to the part of its node the
/// scene's clipping ancestors show and hides everything outside it; the view inside is placed at the node's full bounds,
/// so a web view half scrolled out of a ScrollView is cut off as the drawn content around it is.
/// </summary>
/// <remarks>
/// GTK 4 has no container that allocates children at arbitrary rectangles and clips them (GtkFixed sizes each child to
/// its minimum, GtkOverlay places overlays by alignment), and GirCore 0.8 can't override a widget class's vfuncs from
/// C#. So the boxes are a small GtkWidget subclass registered here with <c>g_type_register_static_simple</c>, whose
/// <c>measure</c>, <c>size_allocate</c> and <c>contains</c> are <see cref="UnmanagedCallersOnlyAttribute"/> functions:
/// a box allocates each child at the rectangle the backend set, the layer box reports no size of its own and never
/// contains a point (clicks between web views reach the canvas below), and a clip box overflows hidden.
/// </remarks>
sealed unsafe class LinuxNativeLayer : IDisposable
{
	// GtkWidgetClass vfunc slots (GTK 4's gtkwidget.h): after GInitiallyUnownedClass (136 bytes) come show, hide, map,
	// unmap, realize, unrealize, root, unroot, size_allocate [8], state_flags_changed, direction_changed,
	// get_request_mode, measure [12], ... snapshot [23], contains [24], then priv and 8 padding pointers.
	const int ObjectClassSize = 136;
	const int SizeAllocateSlot = ObjectClassSize + 8 * 8;
	const int MeasureSlot = ObjectClassSize + 12 * 8;
	const int ContainsSlot = ObjectClassSize + 24 * 8;
	const uint ExpectedWidgetClassSize = ObjectClassSize + 25 * 8 + 8 + 8 * 8;

	static nuint _boxType;
	static bool _registered;

	// Per box: its children's rectangles (in the box's coordinates), and whether the box lets points through.
	static readonly Dictionary<nint, BoxState> Boxes = new();

	sealed class BoxState
	{
		public readonly Dictionary<nint, Rect> Children = new();
		public bool PassThrough;
	}

	readonly nint _overlay;
	nint _layer;

	/// <summary>A layer for the window whose GtkOverlay is <paramref name="overlay"/>; the widget is made with the first view.</summary>
	public LinuxNativeLayer(nint overlay) => _overlay = overlay;

	/// <summary>Whether this GTK has the widget class layout the boxes rely on.</summary>
	public static bool IsSupported => EnsureRegistered();

	/// <summary>Whether <paramref name="widget"/> (a window's focus) is inside one of this layer's views.</summary>
	public bool Contains(nint widget) => _layer != 0 && widget != 0 && (widget == _layer || WidgetIsAncestor(widget, _layer) != 0);

	/// <summary>The keyboard focus of <paramref name="window"/> is in a platform view, so the scene mustn't take its keys.</summary>
	public bool HasFocus(nint window) => _layer != 0 && Contains(RootGetFocus(window));

	/// <summary>A clip box holding <paramref name="view"/> (a new widget, referenced by the caller), hidden until placed.</summary>
	public nint Add(nint view)
	{
		if (!EnsureRegistered())
			throw new PlatformNotSupportedException("This GTK's widget class layout isn't the one the native view layer expects.");
		if (_layer == 0)
		{
			_layer = NewBox(passThrough: true);
			WidgetSetHexpand(_layer, 1);
			WidgetSetVexpand(_layer, 1);
			OverlayAddOverlay(_overlay, _layer);
		}
		var clip = NewBox(passThrough: false);
		WidgetSetOverflow(clip, OverflowHidden);
		WidgetSetParent(view, clip);
		Boxes[clip].Children[view] = Rect.Zero;
		WidgetSetParent(clip, _layer);
		Boxes[_layer].Children[clip] = Rect.Zero;
		WidgetSetVisible(clip, 0);
		return clip;
	}

	/// <summary>Shows <paramref name="view"/> at <paramref name="bounds"/>, cut to <paramref name="clip"/> (window units), or hides it.</summary>
	/// <remarks>
	/// Called after each frame, from inside GTK's paint (the GLArea's render): widgets can't be shown or moved while GTK
	/// snapshots them, so the change is applied from an idle callback, before the next frame's layout.
	/// </remarks>
	public void Place(nint clipBox, nint view, Rect bounds, Rect clip, bool visible)
	{
		if (_layer == 0 || !Boxes.ContainsKey(clipBox))
			return;
		var clipRect = new Rect(Math.Round(clip.X), Math.Round(clip.Y), Math.Round(clip.Width), Math.Round(clip.Height));
		var viewRect = new Rect(Math.Round(bounds.X - clipRect.X), Math.Round(bounds.Y - clipRect.Y), Math.Round(bounds.Width), Math.Round(bounds.Height));
		_pending[clipBox] = (view, viewRect, clipRect, visible);
		if (_applyQueued)
			return;
		_applyQueued = true;
		GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_HIGH_IDLE, () =>
		{
			_applyQueued = false;
			ApplyPending();
			return false;
		});
	}

	readonly Dictionary<nint, (nint View, Rect ViewRect, Rect ClipRect, bool Visible)> _pending = new();
	bool _applyQueued;

	void ApplyPending()
	{
		if (_layer == 0 || !Boxes.TryGetValue(_layer, out var layer))
		{
			_pending.Clear();
			return;
		}
		var relayout = false;
		foreach (var (clipBox, (view, viewRect, clipRect, visible)) in _pending.Where(p => Boxes.ContainsKey(p.Key)))
		{
			var shown = WidgetGetVisible(clipBox) != 0;
			if (!visible)
			{
				if (shown)
					WidgetSetVisible(clipBox, 0);
			}
			else
			{
				var box = Boxes[clipBox];
				var moved = !layer.Children.TryGetValue(clipBox, out var oldClip) || oldClip != clipRect
					|| !box.Children.TryGetValue(view, out var oldView) || oldView != viewRect;
				layer.Children[clipBox] = clipRect;
				box.Children[view] = viewRect;
				if (!shown)
					WidgetSetVisible(clipBox, 1);
				if (moved || !shown)
				{
					WidgetQueueAllocate(clipBox);
					relayout = true;
				}
			}
		}
		_pending.Clear();
		if (relayout)
			WidgetQueueAllocate(_layer);
	}

	/// <summary>Takes <paramref name="view"/> and its clip box out of the layer (the caller drops its own reference to the view).</summary>
	public void Remove(nint clipBox, nint view)
	{
		_pending.Remove(clipBox);
		if (Boxes.TryGetValue(clipBox, out var box))
		{
			box.Children.Remove(view);
			WidgetUnparent(view);
			Boxes.Remove(clipBox);
		}
		if (_layer != 0 && Boxes.TryGetValue(_layer, out var layer))
		{
			layer.Children.Remove(clipBox);
			WidgetUnparent(clipBox);
		}
	}

	public void Dispose()
	{
		if (_layer == 0)
			return;
		if (Boxes.TryGetValue(_layer, out var layer))
		{
			foreach (var clip in layer.Children.Keys.ToList())
				UnparentAll(clip);
			Boxes.Remove(_layer);
		}
		OverlayRemoveOverlay(_overlay, _layer);
		_layer = 0;
	}

	static void UnparentAll(nint clip)
	{
		if (Boxes.TryGetValue(clip, out var box))
		{
			foreach (var child in box.Children.Keys)
				WidgetUnparent(child);
			Boxes.Remove(clip);
		}
		WidgetUnparent(clip);
	}

	static nint NewBox(bool passThrough)
	{
		var box = ObjectNewWithProperties(_boxType, 0, null, null);
		Boxes[box] = new BoxState { PassThrough = passThrough };
		return box;
	}

	static bool EnsureRegistered()
	{
		if (_registered)
			return _boxType != 0;
		_registered = true;
		var parent = WidgetGetType();
		TypeQuery(parent, out var query);
		if (query.ClassSize != ExpectedWidgetClassSize)
		{
			Console.Error.WriteLine($"[maui-linux] GtkWidgetClass is {query.ClassSize} bytes, not {ExpectedWidgetClassSize}: web views are off.");
			return false;
		}
		var name = System.Text.Encoding.UTF8.GetBytes(LinuxHostIdentity.TypePrefix + "NativeBox\0");
		fixed (byte* typeName = name)
		{
			var existing = TypeFromName(typeName);
			_boxType = existing != 0
				? existing
				: TypeRegisterStaticSimple(parent, typeName, query.ClassSize, (nint)(delegate* unmanaged<nint, nint, void>)&ClassInit, query.InstanceSize, 0, 0);
		}
		return _boxType != 0;
	}

	[UnmanagedCallersOnly]
	static void ClassInit(nint klass, nint data)
	{
		*(nint*)(klass + SizeAllocateSlot) = (nint)(delegate* unmanaged<nint, int, int, int, void>)&SizeAllocate;
		*(nint*)(klass + MeasureSlot) = (nint)(delegate* unmanaged<nint, int, int, int*, int*, int*, int*, void>)&Measure;
		*(nint*)(klass + ContainsSlot) = (nint)(delegate* unmanaged<nint, double, double, int>)&ContainsPoint;
	}

	/// <summary>No size of its own: the overlay sizes the layer, and the layer its clip boxes.</summary>
	[UnmanagedCallersOnly]
	static void Measure(nint widget, int orientation, int forSize, int* minimum, int* natural, int* minimumBaseline, int* naturalBaseline)
	{
		*minimum = 0;
		*natural = 0;
		if (minimumBaseline is not null)
			*minimumBaseline = -1;
		if (naturalBaseline is not null)
			*naturalBaseline = -1;
	}

	[UnmanagedCallersOnly]
	static void SizeAllocate(nint widget, int width, int height, int baseline)
	{
		try
		{
			if (!Boxes.TryGetValue(widget, out var box))
				return;
			foreach (var (child, rect) in box.Children)
			{
				// GTK wants every child measured before it's allocated.
				int min, nat;
				WidgetMeasure(child, OrientationHorizontal, -1, &min, &nat, null, null);
				WidgetMeasure(child, 1, -1, &min, &nat, null, null);
				var allocation = new GtkAllocation
				{
					X = (int)rect.X,
					Y = (int)rect.Y,
					Width = Math.Max(1, (int)rect.Width),
					Height = Math.Max(1, (int)rect.Height),
				};
				WidgetSizeAllocate(child, &allocation, -1);
			}
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"[maui-linux] Placing a native view failed: {ex}");
		}
	}

	/// <summary>The layer contains no point (input between views reaches the canvas); a clip box, its own area.</summary>
	[UnmanagedCallersOnly]
	static int ContainsPoint(nint widget, double x, double y)
	{
		if (Boxes.TryGetValue(widget, out var box) && box.PassThrough)
			return 0;
		return x >= 0 && y >= 0 && x < WidgetGetWidth(widget) && y < WidgetGetHeight(widget) ? 1 : 0;
	}
}

/// <summary>
/// Any GTK widget an app gives the host (<c>CreatePlatformView</c>), shown over the canvas in the window's
/// <see cref="LinuxNativeLayer"/>. Disposing takes it off the layer; the caller still owns the widget.
/// </summary>
sealed class LinuxPlatformViewSlot : NativeViewI
{
	readonly LinuxNativeLayer _layer;
	readonly nint _view;
	readonly nint _clip;
	bool _disposed;

	public LinuxPlatformViewSlot(LinuxNativeLayer layer, Gtk.Widget widget)
	{
		_layer = layer;
		_view = ObjectRef(widget.Handle.DangerousGetHandle());
		_clip = layer.Add(_view);
	}

	public void Place(Rect bounds, Rect clip, bool visible)
	{
		if (!_disposed)
			_layer.Place(_clip, _view, bounds, clip, visible);
	}

	public void Dispose()
	{
		if (_disposed)
			return;
		_disposed = true;
		_layer.Remove(_clip, _view);
		ObjectUnref(_view);
	}
}

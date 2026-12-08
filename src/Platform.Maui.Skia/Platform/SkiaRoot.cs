using System.Diagnostics;
using Microsoft.Maui.Graphics;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia;

/// <summary>
/// One window's scene: the root of its <see cref="SkiaView"/> tree. It runs MAUI's layout when something asked
/// for it, draws a frame when anything changed, and routes the host's pointer, keyboard and text input to the
/// nodes (hit testing, capture, hover, focus). Layers, bottom to top: the window content, modal pages, overlays
/// (dialogs, menus).
/// </summary>
public sealed class SkiaRoot : SkiaView
{
	readonly SkiaView _underlayLayer = new() { InputTransparent = true };
	readonly List<IView> _underlays = new();
	readonly SkiaView _contentLayer = new() { };
	readonly SkiaView _modalLayer = new();
	readonly SkiaView _overlayLayer = new();
	readonly List<(SkiaView View, IView? Page, Action<Rect>? Layout)> _modals = new();
	readonly List<Action<TimeSpan>> _frameCallbacks = new();
	readonly Dictionary<long, PointerState> _pointers = new();
	readonly Stopwatch _clock = Stopwatch.StartNew();
	readonly List<SkiaView> _hoverChain = new();
	SkiaView? _content;
	IView? _contentView;
	bool _layoutDirty = true;
	bool _frameRequested;
	bool _rendering;
	(TimeSpan Time, Point Position, int Count) _lastClick;

	public SkiaRoot(ISkiaWindowHost host)
	{
		Host = host;
		base.Add(_underlayLayer);
		base.Add(_contentLayer);
		base.Add(MenuBar);
		base.Add(_modalLayer);
		base.Add(_overlayLayer);
		Attach(this);
		SkiaTheme.Changed += OnThemeChanged;
	}

	readonly SkiaDamage _damage = new();
	bool _fullDamage = true;
	double _paintedScale;
	Size _paintedSize;
	int _paintedFontGeneration = -1;
	readonly List<(SKRectI Rect, TimeSpan Time)> _flashes = new();
	DamageVerifier? _verifier;

	public ISkiaWindowHost Host { get; }

	/// <summary>The window's menu bar (Page.MenuBarItems), above the content when it has items.</summary>
	public Controls.SkiaMenuBarView MenuBar { get; } = new() { IsVisible = false };

	/// <summary>The MAUI window shown here.</summary>
	public IWindow? VirtualWindow { get; set; }

	public SkiaView? FocusedView { get; private set; }

	/// <summary>True after keyboard navigation, false after a click: controls draw focus rings only when it is set.</summary>
	public bool ShowFocusRings { get; private set; }

	/// <summary>The window content's platform view.</summary>
	public SkiaView? Content => _content;

	/// <summary>Raised after every layout pass.</summary>
	public event EventHandler? LayoutUpdated;

	/// <summary>Raised after each frame is drawn: platform views shown over the canvas follow their nodes here.</summary>
	public event EventHandler? FrameRendered;

	/// <summary>True when a modal page or an overlay above <paramref name="view"/>'s layer covers the window (platform views hide then).</summary>
	public bool IsCovered(SkiaView view)
	{
		if (_overlayLayer.Children.Count > 0)
			return true;
		if (_modals.Count == 0)
			return false;
		return !_modals[^1].View.IsAncestorOf(view);
	}

	void OnThemeChanged(object? sender, EventArgs e)
	{
		foreach (var layer in Children)
			layer.RaiseThemeChanged();
		InvalidateLayout();
		InvalidateVisual();
	}

	public void Dispose()
	{
		SkiaTheme.Changed -= OnThemeChanged;
		_verifier?.Dispose();
		_verifier = null;
	}

	// ── Content and layers ──────────────────────────────────────────────────

	public void SetContent(SkiaView? view, IView? virtualView)
	{
		if (_content == view)
			return;
		if (_content is not null)
			_contentLayer.Remove(_content);
		_content = view;
		_contentView = virtualView;
		if (view is not null)
			_contentLayer.Add(view);
		InvalidateLayout();
	}

	public void PushModal(SkiaView view, IView? page) => PushModal(view, page, null);

	/// <summary>Shows a modal layer. <paramref name="layout"/>, when given, lays it out in each pass (a dialog-style modal).</summary>
	public void PushModal(SkiaView view, IView? page, Action<Rect>? layout)
	{
		_modals.Add((view, page, layout));
		_modalLayer.Add(view);
		if (FocusedView is not null && !view.IsAncestorOf(FocusedView))
			Focus(null);
		InvalidateLayout();
	}

	public void PopModal(SkiaView view)
	{
		_modals.RemoveAll(m => m.View == view);
		_modalLayer.Remove(view);
		InvalidateLayout();
	}

	/// <summary>Shows a node above everything (a dialog, a menu). It lays itself out in <see cref="SkiaOverlay.Layout"/>.</summary>
	public void ShowOverlay(SkiaOverlay overlay)
	{
		_overlayLayer.Add(overlay);
		InvalidateLayout();
	}

	public void HideOverlay(SkiaOverlay overlay)
	{
		if (overlay.IsAncestorOf(FocusedView) || FocusedView == overlay)
			Focus(null);
		_overlayLayer.Remove(overlay);
	}

	/// <summary>The layer input and Tab navigation are confined to: the top overlay that is modal, else the top modal page, else the content.</summary>
	SkiaView ActiveLayer
	{
		get
		{
			var overlay = _overlayLayer.Children.OfType<SkiaOverlay>().LastOrDefault(o => o.IsModal);
			if (overlay is not null)
				return overlay;
			return _modals.Count > 0 ? _modals[^1].View : _contentLayer;
		}
	}

	/// <summary>
	/// Shows <paramref name="view"/> (its node is <paramref name="node"/>) beneath the window's content, filling the
	/// window: an app-wide backdrop behind every page. It never takes input; pages with a translucent background show it.
	/// </summary>
	public void AddUnderlay(IView view, SkiaView node)
	{
		node.InputTransparent = true;
		_underlays.Add(view);
		_underlayLayer.Add(node);
		InvalidateLayout();
	}

	/// <summary>Removes a view shown with <see cref="AddUnderlay"/>.</summary>
	public void RemoveUnderlay(IView view)
	{
		if (!_underlays.Remove(view))
			return;
		if (view.Handler?.PlatformView is SkiaView node)
			_underlayLayer.Remove(node);
		InvalidateLayout();
	}

	/// <summary>What assistive technology can reach: the active modal or overlay, else the menu bar, content and non-modal overlays.</summary>
	internal IEnumerable<SkiaView> SemanticLayers()
	{
		var active = ActiveLayer;
		if (active != _contentLayer)
			return [active];
		return [MenuBar, _contentLayer, _overlayLayer];
	}

	/// <summary>Identifies the layer assistive technology is confined to: it changes when a modal page or dialog opens or closes.</summary>
	internal object SemanticLayerKey => ActiveLayer;

	/// <summary>
	/// A screen reader activated the item at <paramref name="position"/> (window units): tap it, as a finger would, so
	/// every control reacts exactly as it does to touch.
	/// </summary>
	public void ActivateAt(Point position)
	{
		const long pointer = -0x5E4A;
		OnPointerPressed(pointer, position, SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, SkiaKeyModifiers.None);
		OnPointerReleased(pointer, position, SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, SkiaKeyModifiers.None);
	}

	internal void OnViewDetached(SkiaView view)
	{
		if (FocusedView == view)
			Focus(null);
		foreach (var state in _pointers.Values.Where(s => s.Capture == view))
			state.Capture = null;
		_hoverChain.Remove(view);
	}

	// ── Invalidation and frames ─────────────────────────────────────────────

	/// <summary>
	/// Asks for a frame that redraws the whole window. Hosts call it when their surface's pixels can't be trusted (a
	/// resize, a new scale, a recreated GPU context); nodes call <see cref="SkiaView.Invalidate"/> instead.
	/// </summary>
	public void InvalidateVisual()
	{
		_fullDamage = true;
		RequestFrame();
	}

	/// <summary>A node's drawing changed: damage it in the next frame.</summary>
	internal void InvalidateView(SkiaView view)
	{
		if (view == this)
			_fullDamage = true;
		else
			view.PaintDirty = true;
		RequestFrame();
	}

	/// <summary>Damage in window units that no node accounts for (a detached node's last area).</summary>
	internal void AddDamage(SKRect rect)
	{
		_damage.Add(rect);
		RequestFrame();
	}

	/// <summary>Asks the host for a frame without damaging anything (an animation step that invalidates what it moves).</summary>
	internal void RequestFrame()
	{
		if (_frameRequested || _rendering)
		{
			// A change made while drawing (an animation step) needs another frame.
			_frameAgain |= _rendering;
			return;
		}
		_frameRequested = true;
		Host.RequestFrame();
	}

	bool _frameAgain;

	public new void InvalidateLayout()
	{
		_layoutDirty = true;
		RequestFrame();
	}

	public new void RequestAnimationFrame(Action<TimeSpan> callback)
	{
		_frameCallbacks.Add(callback);
		RequestFrame();
	}

	/// <summary>The host's window was resized or moved to a display with another scale.</summary>
	public void OnHostResized()
	{
		var size = Host.Size;
		Frame = new Rect(0, 0, size.Width, size.Height);
		_contentLayer.Frame = _modalLayer.Frame = _overlayLayer.Frame = Frame;
		VirtualWindow?.FrameChanged(Host is ISkiaPositionedWindowHost positioned ? positioned.WindowFrame : new Rect(0, 0, size.Width, size.Height));
		_fullDamage = true;
		InvalidateLayout();
	}

	/// <summary>Runs MAUI layout now if anything asked for it.</summary>
	public void UpdateLayout()
	{
		if (!_layoutDirty)
			return;
		_layoutDirty = false;
		var size = Host.Size;
		if (Frame.Size != size)
		{
			Frame = new Rect(0, 0, size.Width, size.Height);
			_contentLayer.Frame = _modalLayer.Frame = _overlayLayer.Frame = _underlayLayer.Frame = Frame;
		}

		var bounds = new Rect(0, 0, size.Width, size.Height);
		foreach (var underlay in _underlays)
		{
			underlay.Measure(bounds.Width, bounds.Height);
			underlay.Arrange(bounds);
		}
		MenuBar.Frame = new Rect(0, 0, size.Width, Controls.SkiaMenuBarView.BarHeight);
		var contentBounds = MenuBar.IsVisible ? new Rect(0, Controls.SkiaMenuBarView.BarHeight, size.Width, Math.Max(0, size.Height - Controls.SkiaMenuBarView.BarHeight)) : bounds;
		_contentLayer.Frame = contentBounds;
		if (_contentView is not null)
		{
			_contentView.Measure(contentBounds.Width, contentBounds.Height);
			_contentView.Arrange(new Rect(0, 0, contentBounds.Width, contentBounds.Height));
		}
		else if (_content is not null)
		{
			_content.Frame = new Rect(0, 0, contentBounds.Width, contentBounds.Height);
		}

		foreach (var (view, page, layout) in _modals)
		{
			if (layout is not null)
			{
				view.Frame = bounds;
				layout(bounds);
			}
			else if (page is not null)
			{
				page.Measure(bounds.Width, bounds.Height);
				page.Arrange(bounds);
			}
			else
			{
				view.Frame = bounds;
			}
		}

		foreach (var overlay in _overlayLayer.Children.OfType<SkiaOverlay>())
			overlay.Layout(size);

		LayoutUpdated?.Invoke(this, EventArgs.Empty);
		UpdateTextInputState();
	}

	/// <summary>
	/// Draws a whole frame. The host calls it after <see cref="ISkiaWindowHost.RequestFrame"/>, with a canvas over the
	/// window's surface in device pixels. For a surface whose pixels persist between frames, call
	/// <see cref="RenderFrameRetained"/> instead: it repaints only what changed.
	/// </summary>
	public void RenderFrame(SKCanvas canvas) => RenderFrameRetained(canvas, contentPreserved: false);

	/// <summary>
	/// Draws a frame into a canvas whose pixels are still those of the last frame this window drew into it (an
	/// offscreen surface the host keeps and copies to the screen, or a swap chain that preserves its buffers),
	/// repainting only the damage: what nodes invalidated, and where nodes moved, appeared or disappeared.
	/// </summary>
	/// <param name="canvas">The window's surface in device pixels; it may be translated (safe-area insets).</param>
	/// <param name="contentPreserved">
	/// False when the pixels can't be trusted (a new or resized surface, a recreated GPU context, another window drawn
	/// into it): the whole window is drawn. A host passes true only for the same surface it drew the last frame into.
	/// </param>
	/// <returns>What was repainted, in the scene's device pixels; empty when nothing changed.</returns>
	public SkiaFrameDamage RenderFrameRetained(SKCanvas canvas, bool contentPreserved)
	{
		var damage = default(SkiaFrameDamage);
		_frameRequested = false;
		_rendering = true;
		_frameAgain = false;
		try
		{
			BeginFrame();
			damage = Paint(canvas, contentPreserved, clearOutside: true);
		}
		finally
		{
			_rendering = false;
		}
		EndFrame();
		return damage;
	}

	/// <summary>
	/// Draws a frame into <paramref name="canvas"/> where it stands (translated and clipped by the caller), over this
	/// window's bounds only: how a host shows a window inside another (the browser's framed windows). Always whole.
	/// </summary>
	public void RenderInto(SKCanvas canvas)
	{
		_frameRequested = false;
		_rendering = true;
		_frameAgain = false;
		try
		{
			BeginFrame();
			Paint(canvas, contentPreserved: false, clearOutside: false);
		}
		finally
		{
			_rendering = false;
		}
		EndFrame();
	}

	/// <summary>Runs the frame's animation callbacks and layout.</summary>
	void BeginFrame()
	{
		if (_frameCallbacks.Count > 0)
		{
			var callbacks = _frameCallbacks.ToArray();
			_frameCallbacks.Clear();
			var now = _clock.Elapsed;
			foreach (var callback in callbacks)
				SafeInvoke(callback, now);
		}

		// Layout may run twice: a pass can ask for another (text that wrapped, a scroll view's content).
		UpdateLayout();
		UpdateLayout();
	}

	void EndFrame()
	{
		try
		{
			FrameRendered?.Invoke(this, EventArgs.Empty);
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("frame rendered", ex);
		}

		if (_frameAgain || _frameCallbacks.Count > 0 || _layoutDirty)
		{
			_frameAgain = false;
			_frameRequested = true;
			Host.RequestFrame();
		}
	}

	/// <summary>
	/// The paint pass and the drawing: works out the damage, then draws the whole window or only the nodes that
	/// intersect each damaged rectangle, clipped to it.
	/// </summary>
	SkiaFrameDamage Paint(SKCanvas canvas, bool contentPreserved, bool clearOutside)
	{
		var started = SkiaFrameStats.Enabled ? Stopwatch.GetTimestamp() : 0;
		var scale = Host.Scale;
		var width = Math.Max(1, (int)Math.Ceiling(Width * scale));
		var height = Math.Max(1, (int)Math.Ceiling(Height * scale));

		if (!contentPreserved || !SkiaRenderDebug.DamageTracking || scale != _paintedScale || Frame.Size != _paintedSize || _paintedFontGeneration != SkiaFonts.Generation)
			_fullDamage = true;
		_paintedScale = scale;
		_paintedSize = Frame.Size;
		_paintedFontGeneration = SkiaFonts.Generation;

		UpdatePaintRects();
		_damage.Full |= _fullDamage;
		_fullDamage = false;
		if (_damage.Trace is not null)
			Console.Error.WriteLine($"[skia-damage-trace] {(_damage.Full ? "full" : _damage.Describe())}");
		var nodes = _damage.NodeCount;
		var rects = _damage.Resolve(scale, width, height);
		_damage.Reset();

		// SKIA_DEBUG_DAMAGE: the tints of earlier frames are repainted away along with this frame's damage (but only
		// this frame's damage gets a new tint).
		var now = _clock.Elapsed;
		var fresh = rects;
		_flashes.RemoveAll(f => now - f.Time > FlashDuration);
		if (rects is not null && _flashes.Count > 0)
			rects = SkiaDamage.Combine(rects, _flashes.Select(f => f.Rect), width, height);

		var window = new SKRectI(0, 0, width, height);
		var result = rects is null
			? new SkiaFrameDamage(true, null, window)
			: new SkiaFrameDamage(false, rects, rects.Length == 0 ? SKRectI.Empty : rects.Aggregate(SKRectI.Union));
		SkiaFrameStats.NodesDrawn = 0;
		DrawDamage(canvas, rects, scale, clearOutside);
		var drawn = SkiaFrameStats.NodesDrawn;

		if (SkiaRenderDebug.VerifyDamage)
		{
			_verifier ??= new DamageVerifier();
			_verifier.Check(this, rects, scale, width, height);
		}

		if (SkiaRenderDebug.FlashDamage)
		{
			foreach (var rect in fresh ?? [])
				_flashes.Add((rect, now));
			if (_flashes.Count > 0)
			{
				DrawFlashes(canvas, now);
				// Keep drawing until the tints have faded.
				_frameAgain = true;
			}
		}

		if (SkiaFrameStats.Enabled)
		{
			var coverage = rects is null ? 1 : rects.Sum(r => (double)r.Width * r.Height) / ((double)width * height);
			SkiaFrameStats.RecordFrame(this, Stopwatch.GetElapsedTime(started).TotalMilliseconds, drawn, nodes, result, coverage);
		}
		return result;
	}

	/// <summary>Draws the window (<paramref name="rects"/> null) or each damaged rectangle, clipped to it.</summary>
	internal void DrawDamage(SKCanvas canvas, SKRectI[]? rects, double scale, bool clearOutside)
	{
		var s = (float)scale;
		var background = SkiaTheme.Current.Background;
		if (rects is null)
		{
			// Clear ignores the matrix: strips a host leaves around the scene (safe areas) get the background too.
			if (clearOutside)
				canvas.Clear(background);
			var save = canvas.Save();
			canvas.Scale(s);
			using (var paint = new SKPaint { Color = background })
				canvas.DrawRect(Bounds.ToSKRect(), paint);
			foreach (var layer in Children)
				layer.Render(canvas, null);
			canvas.RestoreToCount(save);
			return;
		}

		using var fill = new SKPaint { Color = background, BlendMode = SKBlendMode.Src };
		foreach (var rect in rects)
		{
			var save = canvas.Save();
			var device = SKRect.Create(rect.Left, rect.Top, rect.Width, rect.Height);
			canvas.ClipRect(device, SKClipOperation.Intersect, antialias: false);
			canvas.DrawRect(device, fill);
			canvas.Scale(s);
			var cull = new SKRect(rect.Left / s, rect.Top / s, rect.Right / s, rect.Bottom / s);
			foreach (var layer in Children)
				layer.Render(canvas, cull);
			canvas.RestoreToCount(save);
		}
	}

	static readonly TimeSpan FlashDuration = TimeSpan.FromMilliseconds(250);

	/// <summary>SKIA_DEBUG_DAMAGE: tints the rectangles repainted lately, fading out.</summary>
	void DrawFlashes(SKCanvas canvas, TimeSpan now)
	{
		using var paint = new SKPaint { Style = SKPaintStyle.Fill };
		using var outline = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 2 };
		foreach (var (rect, time) in _flashes)
		{
			var fade = 1 - Math.Clamp((now - time) / FlashDuration, 0, 1);
			paint.Color = new SKColor(255, 0, 160, (byte)(90 * fade));
			outline.Color = new SKColor(255, 0, 160, (byte)(200 * fade));
			var r = SKRect.Create(rect.Left, rect.Top, rect.Width, rect.Height);
			canvas.DrawRect(r, paint);
			r.Inflate(-1, -1);
			canvas.DrawRect(r, outline);
		}
	}

	/// <summary>Runs the paint pass over every layer: each node's painted area now, and the damage since last frame.</summary>
	void UpdatePaintRects()
	{
		var window = Bounds.ToSKRect();
		if (PaintDirty || window != PaintRect)
		{
			_damage.Full = true;
			PaintDirty = false;
		}
		PaintRect = window;
		var subtree = window;
		foreach (var layer in Children)
			subtree = SkiaDamage.Union(subtree, layer.UpdatePaint(_damage, SKMatrix.Identity, window, window, 0));
		SubtreePaintRect = subtree;
	}

	/// <summary>
	/// Draws the window into a CPU bitmap, at the host's scale unless another is given. The scene doesn't depend on
	/// its host's GPU surface, so tests and tooling can capture any window this way. Always the whole window.
	/// </summary>
	public SKImage Snapshot(double? scale = null)
	{
		UpdateLayout();
		var s = (float)(scale ?? Host.Scale);
		var info = new SKImageInfo(Math.Max(1, (int)Math.Ceiling(Width * s)), Math.Max(1, (int)Math.Ceiling(Height * s)), SKColorType.Rgba8888, SKAlphaType.Premul);
		using var surface = SKSurface.Create(info);
		var canvas = surface.Canvas;
		canvas.Clear(SkiaTheme.Current.Background);
		canvas.Scale(s);
		foreach (var layer in Children)
			layer.Render(canvas, null);
		return surface.Snapshot();
	}

	static void SafeInvoke(Action<TimeSpan> callback, TimeSpan now)
	{
		try
		{
			callback(now);
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("animation frame", ex);
		}
	}

	// ── Focus ───────────────────────────────────────────────────────────────

	void SetShowFocusRings(bool value)
	{
		if (ShowFocusRings == value)
			return;
		ShowFocusRings = value;
		// The focused control draws its ring only while this is set.
		FocusedView?.Invalidate();
	}

	public void Focus(SkiaView? view)
	{
		if (view is not null && (!view.IsFocusable || !view.IsEffectivelyEnabled || view.Root != this))
			view = null;
		if (FocusedView == view)
			return;
		var old = FocusedView;
		FocusedView = view;
		old?.RaiseFocusChanged(false);
		view?.RaiseFocusChanged(true);
		UpdateTextInputState();
	}

	/// <summary>Tells the host where the focused text field's caret is (or that none is focused).</summary>
	public void UpdateTextInputState()
	{
		if (FocusedView is { AcceptsTextInput: true } editor && editor is ISkiaTextInputClient client)
		{
			var caret = editor.TextInputCaretBounds ?? editor.Bounds;
			var origin = editor.ToRoot(caret.Location);
			Host.UpdateTextInput(client.GetTextInputState(new Rect(origin, caret.Size)));
		}
		else
		{
			Host.UpdateTextInput(null);
		}
	}

	/// <summary>
	/// Scrolls every scroll view around the focused text field so the field (or, when it's taller than the viewport,
	/// its caret line) is visible. Touch hosts call it when the on-screen keyboard shrinks the window or a field gains
	/// focus under it; the host's own caret rectangle is refreshed afterwards.
	/// </summary>
	public void RevealTextInput()
	{
		if (FocusedView is not { AcceptsTextInput: true } editor)
			return;
		UpdateLayout();
		for (var v = editor.Parent; v is not null && v != this; v = v.Parent)
		{
			if (v is Controls.SkiaScrollView scroll)
			{
				var field = editor.BoundsInRoot();
				var caret = editor.TextInputCaretBounds is { } c ? new Rect(editor.ToRoot(c.Location), c.Size) : field;
				scroll.RevealRootRect(field.Height <= scroll.Height - 16 ? field : caret, 8);
			}
		}
		UpdateTextInputState();
	}

	IEnumerable<SkiaView> FocusableViews(SkiaView view)
	{
		if (!view.IsVisible || !view.IsEnabled)
			yield break;
		if (view.IsFocusable)
			yield return view;
		foreach (var child in view.Children)
		{
			foreach (var focusable in FocusableViews(child))
				yield return focusable;
		}
	}

	void MoveFocus(bool backwards)
	{
		var focusable = FocusableViews(ActiveLayer).ToList();
		if (focusable.Count == 0)
			return;
		var index = FocusedView is null ? -1 : focusable.IndexOf(FocusedView);
		var next = backwards
			? focusable[index <= 0 ? focusable.Count - 1 : index - 1]
			: focusable[(index + 1) % focusable.Count];
		Focus(next);
	}

	// ── Pointer input (from the host, in window coordinates) ────────────────

	sealed class PointerState
	{
		public SkiaView? Capture;
		public SkiaView? Target;
		public bool Intercepted;
		public List<(SkiaView Node, Action<SkiaPointerEventArgs> Released)>? Watchers;
	}

	/// <summary>
	/// Calls <paramref name="released"/> when pointer <paramref name="pointerId"/> lifts, even though another view
	/// (a scroll view under a touch) captured it. For observers that don't take the press, such as a
	/// PointerGestureRecognizer's Released; not called when <paramref name="node"/> is the capture itself (it gets the
	/// release anyway).
	/// </summary>
	public void WatchPointerRelease(long pointerId, SkiaView node, Action<SkiaPointerEventArgs> released)
	{
		if (_pointers.TryGetValue(pointerId, out var state))
			(state.Watchers ??= new()).Add((node, released));
	}

	SkiaView? HitTestActive(Point position)
	{
		var layer = ActiveLayer;
		// Overlays that aren't modal (menus) take the pointer before the layer under them.
		foreach (var overlay in _overlayLayer.Children.OfType<SkiaOverlay>().Reverse().TakeWhile(o => o != layer))
		{
			var hit = overlay.HitTest(overlay.FromRoot(position));
			if (hit is not null)
				return hit;
		}
		if (layer == _contentLayer && MenuBar.IsVisible && position.Y < Controls.SkiaMenuBarView.BarHeight)
			return MenuBar.HitTest(MenuBar.FromRoot(position));
		var local = layer.FromRoot(position);
		return layer.HitTest(local);
	}

	/// <summary>The view under <paramref name="position"/> (window units) that input would go to: modals and overlays first.</summary>
	public SkiaView? HitTestWindow(Point position)
	{
		UpdateLayout();
		return HitTestActive(position);
	}

	public bool OnPointerPressed(long id, Point position, SkiaPointerDevice device, SkiaPointerButtons button, SkiaKeyModifiers modifiers)
	{
		UpdateLayout();
		var target = HitTestActive(position);
		var e = new SkiaPointerEventArgs(id, position, device, button, modifiers);

		var now = _clock.Elapsed;
		var near = Math.Abs(_lastClick.Position.X - position.X) < 4 && Math.Abs(_lastClick.Position.Y - position.Y) < 4;
		var count = near && now - _lastClick.Time < TimeSpan.FromMilliseconds(500) ? _lastClick.Count + 1 : 1;
		_lastClick = (now, position, count);
		e.ClickCount = count;

		// Clicking moves focus to the nearest focusable ancestor; clicking elsewhere clears it.
		var focusTarget = target;
		while (focusTarget is not null && !focusTarget.IsFocusable)
			focusTarget = focusTarget.Parent;
		if (button == SkiaPointerButtons.Primary || device != SkiaPointerDevice.Mouse)
			Focus(focusTarget);

		// Ancestors see the press first (a scroll view notes where a drag may start).
		var ancestors = new List<SkiaView>();
		for (var v = target?.Parent; v is not null && v != this; v = v.Parent)
			ancestors.Add(v);
		for (var i = ancestors.Count - 1; i >= 0; i--)
		{
			e.Position = ancestors[i].FromRoot(position);
			ancestors[i].RaisePreviewPointerPressed(e);
		}
		SetShowFocusRings(false);

		var state = new PointerState { Target = target };
		_pointers[id] = state;
		var handler = Bubble(target, e, static (v, args) => v.RaisePointerPressed(args));
		state.Capture = handler ?? target;
		if (state.Capture is { } captured && captured.IsEffectivelyEnabled)
		{
			captured.IsPressed = true;
			if (captured.DrawsPointerState)
				captured.Invalidate();
		}
		return handler is not null;
	}

	public bool OnPointerMoved(long id, Point position, SkiaPointerDevice device, SkiaPointerButtons buttons, SkiaKeyModifiers modifiers)
	{
		var e = new SkiaPointerEventArgs(id, position, device, buttons, modifiers);
		if (_pointers.TryGetValue(id, out var state) && state.Capture is { } capture)
		{
			if (!state.Intercepted)
			{
				// Ancestors of the pressed view may take a drag over (a scroll view, a swipe, a parent's pan).
				var interceptor = FindInterceptor(state, capture, position, e);
				if (interceptor is not null)
				{
					capture.IsPressed = false;
					e.Position = capture.FromRoot(position);
					capture.RaisePointerCanceled(e);
					if (capture.DrawsPointerState)
						capture.Invalidate();
					state.Capture = capture = interceptor;
					state.Intercepted = true;
				}
			}

			e.Position = capture.FromRoot(position);
			capture.RaisePointerMoved(e);
			return true;
		}

		UpdateHover(position, e);
		return false;
	}

	/// <summary>The ancestor that takes a held press over on this move, if any.</summary>
	/// <remarks>
	/// Precedence (the recognizer nearest the press wins, as on UIKit):
	/// <list type="number">
	/// <item>When the capture only taps (<see cref="SkiaView.YieldsDragToAncestors"/>), its nearest enabled ancestor that
	/// pans or swipes (<see cref="SkiaView.TakesOverDescendantDrags"/>) is the press's arbiter.</item>
	/// <item>Built-in interceptors (scroll views, SwipeView, RefreshView, CarouselView, the flyout edge swipes) between the
	/// press and the arbiter are asked first, outermost first: a scroller nearer the press keeps its drag.</item>
	/// <item>Then the arbiter: its own built-in interception, then <see cref="SkiaView.InterceptPointerMoved"/> (its
	/// gesture manager takes the press once it passes the pan slop).</item>
	/// <item>Interceptors outside the arbiter are not asked: a pan nearer the press wins over an outer scroll view.</item>
	/// </list>
	/// Without an arbiter every ancestor is asked, outermost first. That includes those inside the capturing view: when a
	/// scroll view took the press because nothing under the finger did, a SwipeView or RefreshView inside it still gets its
	/// sideways swipe or pull.
	/// </remarks>
	SkiaView? FindInterceptor(PointerState state, SkiaView capture, Point position, SkiaPointerEventArgs e)
	{
		var ancestors = new List<SkiaView>();
		var from = state.Target is { } target && capture.IsAncestorOf(target) ? target : capture;
		for (var v = from.Parent; v is not null && v != this; v = v.Parent)
		{
			if (v != capture)
				ancestors.Add(v);
		}

		// ancestors runs nearest first here.
		var arbiter = capture.YieldsDragToAncestors
			? ancestors.FirstOrDefault(a => a.TakesOverDescendantDrags && a.IsEffectivelyEnabled && a.IsAncestorOf(capture))
			: null;
		var candidates = arbiter is null ? ancestors : ancestors.Where(a => arbiter.IsAncestorOf(a)).ToList();
		candidates.Reverse();
		var interceptor = candidates.FirstOrDefault(a =>
		{
			e.Position = a.FromRoot(position);
			return a.OnInterceptPointerMoved(e);
		});
		if (interceptor is not null || arbiter is null)
			return interceptor;

		e.Position = arbiter.FromRoot(position);
		return arbiter.OnInterceptPointerMoved(e) || arbiter.RaiseInterceptPointerMoved(e) ? arbiter : null;
	}

	public bool OnPointerReleased(long id, Point position, SkiaPointerDevice device, SkiaPointerButtons button, SkiaKeyModifiers modifiers)
	{
		var e = new SkiaPointerEventArgs(id, position, device, button, modifiers) { };
		var handled = false;
		if (_pointers.Remove(id, out var state) && state.Capture is { } capture)
		{
			e.ClickCount = _lastClick.Count;
			e.Position = capture.FromRoot(position);
			capture.IsPressed = false;
			capture.RaisePointerReleased(e);
			if (capture.DrawsPointerState)
				capture.Invalidate();
			handled = true;
		}
		if (state?.Watchers is { } watchers)
		{
			foreach (var (node, released) in watchers.Where(w => w.Node != state.Capture))
			{
				e.Position = node.FromRoot(position);
				released(e);
			}
		}
		if (device == SkiaPointerDevice.Mouse)
			UpdateHover(position, e);
		else
			ClearHover(e);
		return handled;
	}

	public void OnPointerCanceled(long id)
	{
		if (_pointers.Remove(id, out var state) && state.Capture is { } capture)
		{
			var e = new SkiaPointerEventArgs(id, Point.Zero, SkiaPointerDevice.Mouse, SkiaPointerButtons.None, SkiaKeyModifiers.None);
			capture.IsPressed = false;
			capture.RaisePointerCanceled(e);
			if (capture.DrawsPointerState)
				capture.Invalidate();
		}
	}

	/// <summary>The pointer left the window.</summary>
	public void OnPointerExitedWindow()
	{
		var e = new SkiaPointerEventArgs(0, Point.Zero, SkiaPointerDevice.Mouse, SkiaPointerButtons.None, SkiaKeyModifiers.None);
		ClearHover(e);
	}

	public bool OnPointerWheel(Point position, Vector2 delta, SkiaKeyModifiers modifiers)
	{
		UpdateLayout();
		var target = HitTestActive(position);
		var e = new SkiaPointerEventArgs(0, position, SkiaPointerDevice.Mouse, SkiaPointerButtons.None, modifiers) { WheelDelta = delta };
		return Bubble(target, e, static (v, args) => v.RaisePointerWheel(args)) is not null;
	}

	/// <summary>Raises an event on <paramref name="target"/> and its ancestors until one handles it; returns that node.</summary>
	SkiaView? Bubble(SkiaView? target, SkiaPointerEventArgs e, Action<SkiaView, SkiaPointerEventArgs> raise)
	{
		for (var v = target; v is not null && v != this; v = v.Parent)
		{
			if (!v.IsEffectivelyEnabled)
				return null;
			e.Position = v.FromRoot(e.WindowPosition);
			raise(v, e);
			if (e.Handled)
				return v;
		}
		return null;
	}

	void UpdateHover(Point position, SkiaPointerEventArgs e)
	{
		var target = HitTestActive(position);
		var chain = new List<SkiaView>();
		for (var v = target; v is not null && v != this; v = v.Parent)
			chain.Add(v);

		foreach (var left in _hoverChain.Where(v => !chain.Contains(v)).ToList())
		{
			left.IsPointerOver = false;
			e.Position = left.FromRoot(position);
			left.RaisePointerExited(e);
			if (left.DrawsPointerState)
				left.Invalidate();
		}
		foreach (var entered in Enumerable.Reverse(chain).Where(v => !_hoverChain.Contains(v)).ToList())
		{
			entered.IsPointerOver = true;
			e.Position = entered.FromRoot(position);
			entered.RaisePointerEntered(e);
			if (entered.DrawsPointerState)
				entered.Invalidate();
		}
		_hoverChain.Clear();
		_hoverChain.AddRange(chain);

		// Hover moves go to the node under the pointer and bubble (PointerGestureRecognizer.PointerMoved).
		Bubble(target, e, static (v, args) => v.RaisePointerMoved(args));

		var cursor = chain.Select(v => v.Cursor).FirstOrDefault(c => c != SkiaCursor.Default);
		Host.SetCursor(cursor);
	}

	void ClearHover(SkiaPointerEventArgs e)
	{
		foreach (var left in _hoverChain)
		{
			left.IsPointerOver = false;
			left.RaisePointerExited(e);
			if (left.DrawsPointerState)
				left.Invalidate();
		}
		_hoverChain.Clear();
		Host.SetCursor(SkiaCursor.Default);
	}

	// ── Keyboard and text input ─────────────────────────────────────────────

	/// <summary>A key went down. Returns true when the app handled it (the host then suppresses its default).</summary>
	/// <summary>
	/// Every window's key presses before the focused view sees them (app-wide shortcut engines). Set
	/// <see cref="SkiaKeyEventArgs.Handled"/> to consume the key. The sender is the window's <see cref="SkiaRoot"/>.
	/// </summary>
	public static event EventHandler<SkiaKeyEventArgs>? PreviewKeyDown;

	/// <summary>Key releases, before the focused view sees them.</summary>
	public static event EventHandler<SkiaKeyEventArgs>? PreviewKeyUp;

	/// <summary>Whether the focused view takes typed text (a text field, editor or search box).</summary>
	public bool IsTextInputFocused => FocusedView?.AcceptsTextInput == true;

	public bool OnKeyDown(string key, SkiaKeyModifiers modifiers, bool isRepeat = false, string? code = null)
	{
		var e = new SkiaKeyEventArgs(key, modifiers, isRepeat) { Code = code };
		PreviewKeyDown?.Invoke(this, e);
		if (e.Handled)
			return true;
		for (var v = FocusedView ?? ActiveLayer; v is not null && v != this && !e.Handled; v = v.Parent)
			v.RaiseKeyDown(e);
		if (e.Handled)
			return true;

		// The menu bar's keyboard accelerators.
		if (MenuBar.IsVisible && Controls.SkiaMenus.FindAccelerator(MenuBar.Items.SelectMany(i => i.OfType<IMenuElement>()), e) is { } item)
		{
			item.Clicked();
			return true;
		}

		if (key == "Tab" && !modifiers.HasFlag(SkiaKeyModifiers.Control) && !modifiers.HasFlag(SkiaKeyModifiers.Meta))
		{
			SetShowFocusRings(true);
			MoveFocus(modifiers.HasFlag(SkiaKeyModifiers.Shift));
			return true;
		}
		if (key == "Escape" && _overlayLayer.Children.OfType<SkiaOverlay>().LastOrDefault() is { } top && top.DismissOnEscape())
			return true;
		return false;
	}

	public bool OnKeyUp(string key, SkiaKeyModifiers modifiers, string? code = null)
	{
		var e = new SkiaKeyEventArgs(key, modifiers) { Code = code };
		PreviewKeyUp?.Invoke(this, e);
		for (var v = FocusedView; v is not null && v != this && !e.Handled; v = v.Parent)
			v.RaiseKeyUp(e);
		return e.Handled;
	}

	/// <summary>Committed text from the keyboard or input method.</summary>
	public new void OnTextInput(string text)
	{
		if (FocusedView is { AcceptsTextInput: true } editor && !string.IsNullOrEmpty(text))
			editor.OnTextInput(text);
	}

	/// <summary>Input method composition (preedit) text; empty when it ends.</summary>
	public new void OnCompositionChanged(string text, int cursor)
	{
		if (FocusedView is { AcceptsTextInput: true } editor)
			editor.OnCompositionChanged(text, cursor);
	}

	/// <summary>The platform window lost focus: end presses and hover.</summary>
	public void OnHostDeactivated()
	{
		foreach (var id in _pointers.Keys.ToList())
			OnPointerCanceled(id);
		OnPointerExitedWindow();
	}
}

/// <summary>A text-editing node that can describe itself to the host's input method.</summary>
public interface ISkiaTextInputClient
{
	SkiaTextInputState GetTextInputState(Rect caretInWindow);
}

/// <summary>
/// A node shown above the window content in the overlay layer: a dialog, a menu, a picker's list. It sizes and
/// places itself in <see cref="Layout"/> (overlays aren't MAUI views, so MAUI's layout doesn't reach them).
/// </summary>
public abstract class SkiaOverlay : SkiaView
{
	/// <summary>Blocks input to everything below (a dialog). A menu isn't modal: clicking outside dismisses it.</summary>
	public virtual bool IsModal => true;

	public abstract void Layout(Size windowSize);

	/// <summary>Escape was pressed while this is the top overlay. Return true when it closed.</summary>
	public virtual bool DismissOnEscape() => false;
}

/// <summary>Where the backend reports failures that would otherwise vanish (a throwing animation callback).</summary>
public static class SkiaDiagnostics
{
	public static event EventHandler<UnhandledExceptionEventArgs>? UnhandledException;

	public static void ReportUnhandled(string context, Exception exception)
	{
		Console.Error.WriteLine($"[maui-skia] {context} failed: {exception}");
		try
		{
			UnhandledException?.Invoke(null, new UnhandledExceptionEventArgs(exception, isTerminating: false));
		}
		catch (Exception handlerException)
		{
			Console.Error.WriteLine($"[maui-skia] UnhandledException handler failed: {handlerException}");
		}
	}
}

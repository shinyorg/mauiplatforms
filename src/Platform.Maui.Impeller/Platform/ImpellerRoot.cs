using System.Diagnostics;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// One window's scene: the root of its <see cref="ImpellerView"/> tree. It runs MAUI's layout when something asked
/// for it, draws a frame when anything changed, and routes the host's pointer, keyboard and text input to the
/// nodes (hit testing, capture, hover, focus). Layers, bottom to top: the window content, modal pages, overlays
/// (dialogs, menus).
/// </summary>
public sealed class ImpellerRoot : ImpellerView
{
	readonly ImpellerView _underlayLayer = new() { InputTransparent = true };
	readonly List<IView> _underlays = new();
	readonly ImpellerView _contentLayer = new() { };
	readonly ImpellerView _modalLayer = new();
	readonly ImpellerView _overlayLayer = new();
	readonly List<(ImpellerView View, IView? Page, Action<Rect>? Layout)> _modals = new();
	readonly List<Action<TimeSpan>> _frameCallbacks = new();
	readonly Dictionary<long, PointerState> _pointers = new();
	readonly Stopwatch _clock = Stopwatch.StartNew();
	readonly List<ImpellerView> _hoverChain = new();
	ImpellerView? _content;
	IView? _contentView;
	bool _layoutDirty = true;
	bool _frameRequested;
	bool _rendering;
	(TimeSpan Time, Point Position, int Count) _lastClick;

	public ImpellerRoot(IImpellerWindowHost host)
	{
		Host = host;
		base.Add(_underlayLayer);
		base.Add(_contentLayer);
		base.Add(MenuBar);
		base.Add(_modalLayer);
		base.Add(_overlayLayer);
		Attach(this);
		ImpellerTheme.Changed += OnThemeChanged;
	}

	readonly ImpellerDamage _damage = new();
	bool _fullDamage = true;
	double _paintedScale;
	Size _paintedSize;
	int _paintedFontGeneration = -1;
	readonly List<(RenderRectI Rect, TimeSpan Time)> _flashes = new();

	public IImpellerWindowHost Host { get; }

	/// <summary>The window's menu bar (Page.MenuBarItems), above the content when it has items.</summary>
	public Controls.ImpellerMenuBarView MenuBar { get; } = new() { IsVisible = false };

	/// <summary>The MAUI window shown here.</summary>
	public IWindow? VirtualWindow { get; set; }

	RenderColor? _statusBarColor;

	/// <summary>
	/// The color a page's navigation bar draws in the part of it under the system status bar, set by a host whose
	/// native MAUI apps color that strip (Android: the theme's colorPrimary, the AppBarLayout's background). A flyout
	/// and its scrim cover it, as they cover the native app bar; a page without a navigation bar shows its own content.
	/// </summary>
	public RenderColor? StatusBarColor
	{
		get => _statusBarColor;
		set
		{
			if (_statusBarColor == value)
				return;
			_statusBarColor = value;
			InvalidateVisual();
		}
	}

	public ImpellerView? FocusedView { get; private set; }

	/// <summary>True after keyboard navigation, false after a click: controls draw focus rings only when it is set.</summary>
	public bool ShowFocusRings { get; private set; }

	/// <summary>The window content's platform view.</summary>
	public ImpellerView? Content => _content;

	/// <summary>Raised after every layout pass.</summary>
	public event EventHandler? LayoutUpdated;

	/// <summary>Raised after each frame is drawn: platform views shown over the canvas follow their nodes here.</summary>
	public event EventHandler? FrameRendered;

	/// <summary>True when a modal page or an overlay above <paramref name="view"/>'s layer covers the window (platform views hide then).</summary>
	public bool IsCovered(ImpellerView view)
	{
		// Only what overlays the view hides it: a tooltip across the window doesn't blank a web view it isn't over.
		var area = view.BoundsInRoot();
		if (_overlayLayer.Children.Any(o => o is not ImpellerOverlay overlay || overlay.Covers(area)))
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
		ImpellerTheme.Changed -= OnThemeChanged;
	}

	// ── Content and layers ──────────────────────────────────────────────────

	public void SetContent(ImpellerView? view, IView? virtualView)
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

	public void PushModal(ImpellerView view, IView? page) => PushModal(view, page, null);

	/// <summary>Shows a modal layer. <paramref name="layout"/>, when given, lays it out in each pass (a dialog-style modal).</summary>
	public void PushModal(ImpellerView view, IView? page, Action<Rect>? layout)
	{
		_modals.Add((view, page, layout));
		_restoreFocus[view] = FocusedView;
		_modalLayer.Add(view);
		if (FocusedView is not null && !view.IsAncestorOf(FocusedView))
			Focus(null);
		InvalidateLayout();
	}

	public void PopModal(ImpellerView view)
	{
		_modals.RemoveAll(m => m.View == view);
		_modalLayer.Remove(view);
		RestoreFocus(view);
		InvalidateLayout();
	}

	/// <summary>Shows a node above everything (a dialog, a menu). It lays itself out in <see cref="ImpellerOverlay.Layout"/>.</summary>
	/// <summary>The overlays shown over the window's content (menus, tooltips, toasts), the one shown first first.</summary>
	public IReadOnlyList<ImpellerOverlay> Overlays => _overlayLayer.Children.OfType<ImpellerOverlay>().ToList();

	public void ShowOverlay(ImpellerOverlay overlay)
	{
		_restoreFocus[overlay] = FocusedView;
		_overlayLayer.Add(overlay);
		InvalidateLayout();
	}

	public void HideOverlay(ImpellerOverlay overlay)
	{
		if (overlay.IsAncestorOf(FocusedView) || FocusedView == overlay)
			Focus(null);
		_overlayLayer.Remove(overlay);
		RestoreFocus(overlay);
	}

	readonly Dictionary<ImpellerView, ImpellerView?> _restoreFocus = new();

	/// <summary>A dialog, menu or modal page closed: focus goes back where it was before it opened (if that's still there).</summary>
	void RestoreFocus(ImpellerView layer)
	{
		if (!_restoreFocus.Remove(layer, out var previous) || FocusedView is not null || previous is null)
			return;
		if (previous.Root == this && previous.IsFocusable && previous.IsEffectivelyEnabled && !layer.IsAncestorOf(previous))
			Focus(previous);
	}

	/// <summary>
	/// Closes what Escape closes: the top overlay (a dialog, menu or popup), else the top modal page (as Android's back
	/// button does). False when nothing closed.
	/// </summary>
	public bool DismissTopLayer()
	{
		if (_overlayLayer.Children.OfType<ImpellerOverlay>().LastOrDefault() is { } top && top.DismissOnEscape())
			return true;
		if (_modals.Count == 0 || _modals[^1].Page is not Microsoft.Maui.Controls.Page page)
			return false;
		if (!page.SendBackButtonPressed())
			_ = page.Navigation.PopModalAsync();
		return true;
	}

	// ── Requests to assistive technology (through the host bridge's monitor) ─

	/// <summary>The app asked assistive technology for something: <see cref="ImpellerSemanticsMonitor"/> relays it to its bridge.</summary>
	public event EventHandler<ImpellerSemanticRequest>? SemanticRequested;

	/// <summary>
	/// Speaks <paramref name="text"/> through the window's accessibility bridge (SemanticScreenReader.Announce). Returns
	/// false when no bridge took it (the host's Essentials then announce it their own way).
	/// </summary>
	public bool Announce(string text, ImpellerLiveSetting politeness = ImpellerLiveSetting.Polite)
	{
		if (string.IsNullOrEmpty(text))
			return false;
		var request = new ImpellerSemanticRequest { Kind = ImpellerSemanticRequestKind.Announce, Text = text, Politeness = politeness };
		SemanticRequested?.Invoke(this, request);
		return request.Handled;
	}

	/// <summary>Moves the screen reader's cursor to <paramref name="view"/> (SetSemanticFocus); keyboard focus doesn't move.</summary>
	public bool RequestSemanticFocus(ImpellerView view)
	{
		if (view.Root != this)
			return false;
		var request = new ImpellerSemanticRequest { Kind = ImpellerSemanticRequestKind.MoveAccessibilityFocus, NodeId = ImpellerAccessibility.IdOf(view) };
		SemanticRequested?.Invoke(this, request);
		return request.Handled;
	}

	/// <summary>The layer input and Tab navigation are confined to: the top overlay that is modal, else the top modal page, else the content.</summary>
	ImpellerView ActiveLayer
	{
		get
		{
			var overlay = _overlayLayer.Children.OfType<ImpellerOverlay>().LastOrDefault(o => o.IsModal);
			if (overlay is not null)
				return overlay;
			return _modals.Count > 0 ? _modals[^1].View : _contentLayer;
		}
	}

	/// <summary>
	/// Shows <paramref name="view"/> (its node is <paramref name="node"/>) beneath the window's content, filling the
	/// window: an app-wide backdrop behind every page. It never takes input; pages with a translucent background show it.
	/// </summary>
	public void AddUnderlay(IView view, ImpellerView node)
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
		if (view.Handler?.PlatformView is ImpellerView node)
			_underlayLayer.Remove(node);
		InvalidateLayout();
	}

	/// <summary>What assistive technology can reach: the active modal or overlay, else the menu bar, content and non-modal overlays.</summary>
	internal IEnumerable<ImpellerView> SemanticLayers()
	{
		var active = ActiveLayer;
		if (active != _contentLayer)
			return [active];
		return [MenuBar, _contentLayer, _overlayLayer];
	}

	/// <summary>Identifies the layer assistive technology is confined to: it changes when a modal page or dialog opens or closes.</summary>
	internal object SemanticLayerKey => ActiveLayer;

	/// <summary>How many layers are stacked over the content (modal pages plus modal overlays): it grows when one opens.</summary>
	internal int SemanticLayerDepth => _modals.Count + _overlayLayer.Children.OfType<ImpellerOverlay>().Count(o => o.IsModal);

	/// <summary>The title of the layer assistive technology is confined to: the dialog's, or the modal page's.</summary>
	internal string? SemanticLayerTitle => ActiveLayer switch
	{
		ImpellerOverlay overlay => overlay.Semantics.Description ?? overlay.SemanticText,
		var layer when layer == _contentLayer => (_contentView as ITitledElement)?.Title,
		_ => (_modals[^1].Page as ITitledElement)?.Title,
	};

	/// <summary>
	/// A screen reader activated the item at <paramref name="position"/> (window units): tap it, as a finger would, so
	/// every control reacts exactly as it does to touch.
	/// </summary>
	public void ActivateAt(Point position)
	{
		const long pointer = -0x5E4A;
		OnPointerPressed(pointer, position, ImpellerPointerDevice.Touch, ImpellerPointerButtons.Primary, ImpellerKeyModifiers.None);
		OnPointerReleased(pointer, position, ImpellerPointerDevice.Touch, ImpellerPointerButtons.Primary, ImpellerKeyModifiers.None);
	}

	internal void OnViewDetached(ImpellerView view)
	{
		if (FocusedView == view)
			Focus(null);
		foreach (var state in _pointers.Values.Where(s => s.Capture == view))
			state.Capture = null;
		_hoverChain.Remove(view);
		// A view that goes away under the pointer gets no PointerExited: its tooltip would stay up for good.
		var tips = _overlayLayer.Children.OfType<Controls.ImpellerToolTip>().Where(t => t.Owner == view).ToList();
		tips.ForEach(HideOverlay);
	}

	// ── Invalidation and frames ─────────────────────────────────────────────

	/// <summary>
	/// Asks for a frame that redraws the whole window. Hosts call it when their surface's pixels can't be trusted (a
	/// resize, a new scale, a recreated GPU context); nodes call <see cref="ImpellerView.Invalidate"/> instead.
	/// </summary>
	public void InvalidateVisual()
	{
		_fullDamage = true;
		RequestFrame();
	}

	/// <summary>
	/// Drops every node's recorded picture and redraws the whole window: after a hot reload, drawing code may have changed
	/// without any node invalidating.
	/// </summary>
	internal void DropRecordedPictures()
	{
		PictureGeneration++;
		InvalidateVisual();
	}

	/// <summary>Counts the frames painted: the picture cache's clock.</summary>
	internal int FrameNumber { get; private set; }

	/// <summary>Bumped when every node's recorded picture must be dropped (a new scale, fonts loaded).</summary>
	internal int PictureGeneration { get; private set; }

	/// <summary>A node's drawing changed: damage it in the next frame.</summary>
	internal void InvalidateView(ImpellerView view)
	{
		if (view == this)
			_fullDamage = true;
		else
		{
			view.PaintDirty = true;
			view.MarkContentDirty();
		}
		RequestFrame();
	}

	/// <summary>Damage in window units that no node accounts for (a detached node's last area).</summary>
	internal void AddDamage(RenderRect rect)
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

	bool _inLayout;

	/// <summary>
	/// A handler's safe-area padding changed while laying out: sizes measured with the old one settle in another pass
	/// (a frame runs layout twice, so it's usually the same frame).
	/// </summary>
	internal void RequestSafeAreaLayout()
	{
		if (_inLayout)
			_layoutDirty = true;
		else
			InvalidateLayout();
	}

	/// <summary>The host's unsafe bands along each edge (<see cref="IImpellerWindowHost.SafeAreaInsets"/>), never negative.</summary>
	public Thickness SafeAreaInsets
	{
		get
		{
			var insets = Host.SafeAreaInsets;
			return insets == default
				? default
				: new Thickness(Math.Max(0, insets.Left), Math.Max(0, insets.Top), Math.Max(0, insets.Right), Math.Max(0, insets.Bottom));
		}
	}

	/// <summary>The window less its unsafe bands: where drawn popups, menus and dialogs stay.</summary>
	public Rect SafeBounds => ImpellerSafeArea.Inner(Frame.Size, SafeAreaInsets);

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
		VirtualWindow?.FrameChanged(Host is IImpellerPositionedWindowHost positioned ? positioned.WindowFrame : new Rect(0, 0, size.Width, size.Height));
		_fullDamage = true;
		InvalidateLayout();
	}

	/// <summary>Runs MAUI layout now if anything asked for it.</summary>
	public void UpdateLayout()
	{
		if (!_layoutDirty)
			return;
		_layoutDirty = false;
		_inLayout = true;
		try
		{
			LayoutPass();
		}
		finally
		{
			_inLayout = false;
		}
		LayoutUpdated?.Invoke(this, EventArgs.Empty);
		UpdateTextInputState();
	}

	void LayoutPass()
	{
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
		// A drawn menu bar sits below the status bar; the content then starts under it, clear of the band.
		var menuTop = SafeAreaInsets.Top;
		MenuBar.Frame = new Rect(0, menuTop, size.Width, Controls.ImpellerMenuBarView.BarHeight);
		var contentTop = menuTop + Controls.ImpellerMenuBarView.BarHeight;
		var contentBounds = MenuBar.IsVisible ? new Rect(0, contentTop, size.Width, Math.Max(0, size.Height - contentTop)) : bounds;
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

		foreach (var overlay in _overlayLayer.Children.OfType<ImpellerOverlay>())
			overlay.Layout(size);
	}

	/// <summary>
	/// Draws a whole frame. The host calls it after <see cref="IImpellerWindowHost.RequestFrame"/>, with a canvas over the
	/// window's surface in device pixels. For a surface whose pixels persist between frames, call
	/// <see cref="RenderFrameRetained"/> instead: it repaints only what changed.
	/// </summary>
	public void RenderFrame(ImpellerCanvas canvas) => RenderFrameRetained(canvas, contentPreserved: false);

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
	public ImpellerFrameDamage RenderFrameRetained(ImpellerCanvas canvas, bool contentPreserved)
	{
		var damage = default(ImpellerFrameDamage);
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
	public void RenderInto(ImpellerCanvas canvas)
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
			ImpellerDiagnostics.ReportUnhandled("frame rendered", ex);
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
	ImpellerFrameDamage Paint(ImpellerCanvas canvas, bool contentPreserved, bool clearOutside)
	{
		var timed = ImpellerFrameStats.Enabled || ImpellerFrameStats.SceneFrameObserver is not null;
		var started = timed ? Stopwatch.GetTimestamp() : 0;
		var scale = Host.Scale;
		var width = Math.Max(1, (int)Math.Ceiling(Width * scale));
		var height = Math.Max(1, (int)Math.Ceiling(Height * scale));

		var rects = CollectDamage(scale, width, height, contentPreserved, out var nodes);

		// IMPELLER_DEBUG_DAMAGE: the tints of earlier frames are repainted away along with this frame's damage (but only
		// this frame's damage gets a new tint).
		var now = _clock.Elapsed;
		var fresh = rects;
		_flashes.RemoveAll(f => now - f.Time > FlashDuration);
		if (rects is not null && _flashes.Count > 0)
			rects = ImpellerDamage.Combine(rects, _flashes.Select(f => f.Rect), width, height);

		var window = new RenderRectI(0, 0, width, height);
		var result = rects is null
			? new ImpellerFrameDamage(true, null, window)
			: new ImpellerFrameDamage(false, rects, rects.Length == 0 ? RenderRectI.Empty : rects.Aggregate(RenderRectI.Union));
		ImpellerFrameStats.NodesDrawn = 0;
		DrawDamage(canvas, rects, scale, clearOutside);
		var drawn = ImpellerFrameStats.NodesDrawn;

		if (ImpellerRenderDebug.FlashDamage)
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

		if (timed)
		{
			var coverage = rects is null ? 1 : rects.Sum(r => (double)r.Width * r.Height) / ((double)width * height);
			ImpellerFrameStats.RecordFrame(this, Stopwatch.GetElapsedTime(started).TotalMilliseconds, drawn, nodes, result, coverage);
		}
		return result;
	}

	/// <summary>
	/// The paint pass without the drawing: what the next frame repaints, in device pixels (null: the whole window), and
	/// the nodes visited. Needs no canvas, so the damage a change causes (a focus ring moving) can be checked without a GPU.
	/// </summary>
	internal RenderRectI[]? CollectDamage(double scale, int width, int height, bool contentPreserved, out int nodes)
	{
		FrameNumber++;
		// Nodes can draw differently at another scale or with other fonts loaded, without invalidating: re-record.
		if (scale != _paintedScale || _paintedFontGeneration != ImpellerFonts.Generation)
			PictureGeneration++;
		if (!contentPreserved || !ImpellerRenderDebug.DamageTracking || scale != _paintedScale || Frame.Size != _paintedSize || _paintedFontGeneration != ImpellerFonts.Generation)
			_fullDamage = true;
		_paintedScale = scale;
		_paintedSize = Frame.Size;
		_paintedFontGeneration = ImpellerFonts.Generation;

		UpdatePaintRects();
		_damage.Full |= _fullDamage;
		_fullDamage = false;
		if (_damage.Trace is not null)
			Console.Error.WriteLine($"[impeller-damage-trace] {(_damage.Full ? "full" : _damage.Describe())}");
		nodes = _damage.NodeCount;
		var rects = _damage.Resolve(scale, width, height);
		_damage.Reset();
		return rects;
	}

	/// <summary>
	/// Draws the window (<paramref name="rects"/> null) or each damaged rectangle, clipped to it. The scene is drawn
	/// inside a save layer (<see cref="BeginAntialiasedLayer"/>) so that its edges are antialiased.
	/// </summary>
	internal void DrawDamage(ImpellerCanvas canvas, RenderRectI[]? rects, double scale, bool clearOutside)
	{
		var s = (float)scale;
		var background = ImpellerTheme.Current.Background;
		if (rects is null)
		{
			StartPass(canvas, 0, 0, background);
			// Clear ignores the matrix: strips a host leaves around the scene (safe areas) get the background too.
			if (clearOutside)
				canvas.Clear(background);
			var save = canvas.Save();
			var width = (float)Math.Ceiling(Width * s);
			var height = (float)Math.Ceiling(Height * s);
			BeginAntialiasedLayer(canvas, RenderRect.Create(width, height));
			canvas.Scale(s);
			canvas.DrawRect(Bounds.ToRenderRect(), new RenderPaint { Color = background });
			// Culled to the window: nodes the paint pass found off screen (rows scrolled away) are skipped here, not
			// drawn and clipped away by the renderer.
			var window = Bounds.ToRenderRect();
			foreach (var layer in DrawnLayers())
				layer.Render(canvas, window);
			canvas.RestoreToCount(save);
			return;
		}

		var fill = new RenderPaint { Color = background, BlendMode = RenderBlendMode.Src };
		foreach (var rect in rects)
		{
			var save = canvas.Save();
			var device = RenderRect.Create(rect.Left, rect.Top, rect.Width, rect.Height);
			canvas.ClipRect(device, RenderClipOperation.Intersect, antialias: false);
			StartPass(canvas, device.Left, device.Top, background);
			BeginAntialiasedLayer(canvas, device);
			canvas.DrawRect(device, fill);
			canvas.Scale(s);
			var cull = new RenderRect(rect.Left / s, rect.Top / s, rect.Right / s, rect.Bottom / s);
			foreach (var layer in DrawnLayers())
				layer.Render(canvas, cull);
			canvas.RestoreToCount(save);
		}
	}

	static readonly RenderPaint s_layerReplace = new() { BlendMode = RenderBlendMode.Src };

	/// <summary>
	/// Opens a save layer over <paramref name="bounds"/> (device pixels) that replaces what's under it when restored.
	/// Impeller antialiases paths only through MSAA, and only the render targets it makes for save layers are
	/// multisampled (4x, on Metal and on OpenGL ES 3 / WebGL2): the root pass draws straight into the surface it's given,
	/// and the surfaces the hosts draw into (the retained offscreen surface, snapshots) are single-sampled. Drawn there,
	/// a rotated rectangle, a path or a stroke has stair-stepped edges. Drawn in a layer, the frame is rendered with
	/// MSAA, resolved, and copied over the damaged area. Src keeps a translucent background from blending over the
	/// pixels kept from the last frame.
	/// </summary>
	static void BeginAntialiasedLayer(ImpellerCanvas canvas, RenderRect bounds)
	{
		if (ImpellerRenderDebug.LayerAntialiasing)
			canvas.SaveLayer(bounds, s_layerReplace);
	}

	/// <summary>
	/// Draws one pixel at (<paramref name="x"/>, <paramref name="y"/>), which the frame then paints over, so that
	/// nothing after it can become the surface's clear color. Impeller turns the draws a pass starts with that cover
	/// the whole target with one color (a Clear, the window's background, a page's BackgroundColor) into the clear
	/// color of its render target instead of drawing them, and a surface whose earlier pixels are kept (the
	/// retained surface hosts repaint their damage into, loaded rather than cleared) never applies that color: those
	/// areas stayed black.
	/// </summary>
	static void StartPass(ImpellerCanvas canvas, float x, float y, RenderColor color)
		=> canvas.DrawRect(RenderRect.Create(x, y, 1, 1), new RenderPaint { Color = color, BlendMode = RenderBlendMode.Src });

	static readonly TimeSpan FlashDuration = TimeSpan.FromMilliseconds(250);

	/// <summary>IMPELLER_DEBUG_DAMAGE: tints the rectangles repainted lately, fading out.</summary>
	void DrawFlashes(ImpellerCanvas canvas, TimeSpan now)
	{
		var paint = new RenderPaint { Style = RenderPaintStyle.Fill };
		var outline = new RenderPaint { Style = RenderPaintStyle.Stroke, StrokeWidth = 2 };
		foreach (var (rect, time) in _flashes)
		{
			var fade = 1 - Math.Clamp((now - time) / FlashDuration, 0, 1);
			paint.Color = new RenderColor(255, 0, 160, (byte)(90 * fade));
			outline.Color = new RenderColor(255, 0, 160, (byte)(200 * fade));
			var r = RenderRect.Create(rect.Left, rect.Top, rect.Width, rect.Height);
			canvas.DrawRect(r, paint);
			r.Inflate(-1, -1);
			canvas.DrawRect(r, outline);
		}
	}

	/// <summary>
	/// The layers a frame draws, bottom to top: all of them, or, while a full-window modal page covers the window
	/// opaquely (its theme backdrop, <see cref="ImpellerView.CoversWindow"/>), that modal and what's above it only. The pages
	/// under it can't show, so drawing them would be overdraw.
	/// </summary>
	internal IEnumerable<ImpellerView> DrawnLayers()
	{
		var modals = _modalLayer.Children;
		var cover = -1;
		for (var i = modals.Count - 1; i >= 0 && cover < 0; i--)
		{
			if (modals[i].CoversWindow && modals[i].Frame.Contains(Bounds))
				cover = i;
		}
		return cover < 0 ? Children : modals.Skip(cover).Append(_overlayLayer);
	}

	/// <summary>Runs the paint pass over every layer: each node's painted area now, and the damage since last frame.</summary>
	void UpdatePaintRects()
	{
		var window = Bounds.ToRenderRect();
		if (PaintDirty || window != PaintRect)
		{
			_damage.Full = true;
			PaintDirty = false;
		}
		PaintRect = window;
		var subtree = window;
		foreach (var layer in Children)
			subtree = ImpellerDamage.Union(subtree, layer.UpdatePaint(_damage, RenderMatrix.Identity, window, window, 0));
		SubtreePaintRect = subtree;
	}

	/// <summary>
	/// Records the whole window, at the host's scale unless another is given, as a picture in device pixels: the
	/// scene doesn't depend on its host's GPU surface, so tooling can replay any window this way.
	/// </summary>
	public RenderPicture RecordFrame(double? scale = null)
	{
		UpdateLayout();
		var s = (float)(scale ?? Host.Scale);
		var size = RenderRect.Create((float)Math.Ceiling(Width * s), (float)Math.Ceiling(Height * s));
		using var canvas = new ImpellerCanvas(size);
		canvas.Clear(ImpellerTheme.Current.Background);
		// Antialiased like the frames hosts draw (the snapshot's offscreen surface is single-sampled too).
		BeginAntialiasedLayer(canvas, size);
		canvas.DrawRect(size, new RenderPaint { Color = ImpellerTheme.Current.Background });
		canvas.Scale(s);
		foreach (var layer in DrawnLayers())
			layer.Render(canvas, null);
		return canvas.EndRecording();
	}

	/// <summary>
	/// Draws the window into a bitmap through the host's offscreen renderer (<see cref="ImpellerGraphics.Rasterizer"/>),
	/// at the host's scale unless another is given; null when the host has none. Always the whole window.
	/// </summary>
	public RenderBitmap? Snapshot(double? scale = null)
	{
		if (ImpellerGraphics.Rasterizer is not { } rasterize)
			return null;
		var s = scale ?? Host.Scale;
		using var picture = RecordFrame(s);
		return rasterize(picture, Math.Max(1, (int)Math.Ceiling(Width * s)), Math.Max(1, (int)Math.Ceiling(Height * s)));
	}

	static void SafeInvoke(Action<TimeSpan> callback, TimeSpan now)
	{
		try
		{
			callback(now);
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("animation frame", ex);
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

	public void Focus(ImpellerView? view)
	{
		if (view is not null && (!view.IsFocusable || !view.IsEffectivelyEnabled || view.Root != this))
			view = null;
		if (FocusedView == view)
			return;
		var old = FocusedView;
		FocusedView = view;
		old?.RaiseFocusChanged(false);
		view?.RaiseFocusChanged(true);
		_contentKind = null;
		UpdateTextInputState();
	}

	/// <summary>Tells the host where the focused text field's caret is (or that none is focused).</summary>
	public void UpdateTextInputState()
	{
		if (FocusedView is { AcceptsTextInput: true } editor && editor is IImpellerTextInputClient client)
		{
			var caret = editor.TextInputCaretBounds ?? editor.Bounds;
			var origin = editor.ToRoot(caret.Location);
			Host.UpdateTextInput(client.GetTextInputState(new Rect(origin, caret.Size)) with { ContentKind = ContentKindOf(editor) });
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
			if (v is Controls.ImpellerScrollView scroll)
			{
				var field = editor.BoundsInRoot();
				var caret = editor.TextInputCaretBounds is { } c ? new Rect(editor.ToRoot(c.Location), c.Size) : field;
				scroll.RevealRootRect(field.Height <= scroll.Height - 16 ? field : caret, 8);
			}
		}
		UpdateTextInputState();
	}

	// ── Password AutoFill ────────────────────────────────────────────────────

	(ImpellerView View, ImpellerTextContentKind Kind)? _contentKind;

	/// <summary>The single-line text fields of the active layer in reading order: where a login form's fields are found.</summary>
	List<Controls.ImpellerTextBoxView> LoginFields() => FocusableViews(ActiveLayer)
		.OfType<Controls.ImpellerTextBoxView>()
		.Where(f => !f.IsMultiline)
		.ToList();

	/// <summary>
	/// What a text field holds for the platform's AutoFill: a password field is a password (a new one when another
	/// password field is next to it: sign-up and change-password forms), the field just before a password field is its
	/// username. Kept for the focused field, as caret moves ask for it on every keystroke.
	/// </summary>
	ImpellerTextContentKind ContentKindOf(ImpellerView editor)
	{
		if (_contentKind is { } cached && cached.View == editor)
			return cached.Kind;
		var kind = ImpellerTextContentKind.Text;
		if (editor is Controls.ImpellerTextBoxView { IsMultiline: false } field)
		{
			var fields = LoginFields();
			var i = fields.IndexOf(field);
			var previous = i > 0 ? fields[i - 1] : null;
			var next = i >= 0 && i + 1 < fields.Count ? fields[i + 1] : null;
			if (field.IsPassword)
				kind = previous is { IsPassword: true } || next is { IsPassword: true } ? ImpellerTextContentKind.NewPassword : ImpellerTextContentKind.Password;
			else if (next is { IsPassword: true })
				kind = ImpellerTextContentKind.Username;
		}
		_contentKind = (editor, kind);
		return kind;
	}

	/// <summary>
	/// The platform's AutoFill filled a login form: <paramref name="text"/> replaces the text of the focused field when
	/// it holds <paramref name="kind"/>, else of the field beside it that does (the username before a focused password
	/// field, the password after a focused username field), as the user's edit.
	/// </summary>
	public void OnAutofill(ImpellerTextContentKind kind, string text)
	{
		if (FocusedView is not Controls.ImpellerTextBoxView focused)
			return;
		var focusedKind = ContentKindOf(focused);
		var target = focusedKind == kind ? focused : AutofillPartner(focused, focusedKind, kind);
		target?.SemanticSetText(text ?? "");
	}

	Controls.ImpellerTextBoxView? AutofillPartner(Controls.ImpellerTextBoxView focused, ImpellerTextContentKind focusedKind, ImpellerTextContentKind kind)
	{
		var fields = LoginFields();
		var i = fields.IndexOf(focused);
		if (i < 0)
			return null;
		if (kind == ImpellerTextContentKind.Username && focusedKind is ImpellerTextContentKind.Password or ImpellerTextContentKind.NewPassword)
			return i > 0 && !fields[i - 1].IsPassword ? fields[i - 1] : null;
		if (kind is ImpellerTextContentKind.Password or ImpellerTextContentKind.NewPassword && focusedKind == ImpellerTextContentKind.Username)
			return fields[i + 1];
		return null;
	}

	IEnumerable<ImpellerView> FocusableViews(ImpellerView view)
	{
		if (!view.IsVisible || !view.IsEnabled || view.Opacity <= 0)
			yield break;
		if (view.IsFocusable)
			yield return view;
		foreach (var child in view.Children)
		{
			foreach (var focusable in FocusableViews(child))
				yield return focusable;
		}
	}

	/// <summary>
	/// The Tab order of the active layer: focusable views in reading order, sorted by TabIndex (ties keep reading order),
	/// without IsTabStop=false views, and with each group of radio buttons or list items as one stop (arrow keys move
	/// inside it).
	/// </summary>
	internal List<ImpellerView> TabOrder()
	{
		var focused = FocusedView;
		return FocusableViews(ActiveLayer)
			.Where(v => v == focused || (v.IsTabStop && IsGroupEntry(v)))
			.Select((v, i) => (View: v, Index: i))
			.OrderBy(x => x.View.TabIndex)
			.ThenBy(x => x.Index)
			.Select(x => x.View)
			.ToList();
	}

	/// <summary>
	/// Return in a field whose ReturnType is Next: focus the next text field in Tab order. After the last one focus
	/// stays, and touch hosts put the keyboard away as they do for Done.
	/// </summary>
	internal void FocusNextTextField(ImpellerView field)
	{
		var order = TabOrder();
		var next = order.Skip(order.IndexOf(field) + 1).FirstOrDefault(v => v.AcceptsTextInput);
		if (next is null)
			return;
		Focus(next);
		if (next.IsFocused)
			ImpellerAccessibility.ShowOnScreen(next);
	}

	void MoveFocus(bool backwards)
	{
		var focusable = TabOrder();
		if (focusable.Count == 0)
			return;
		var index = FocusedView is null ? -1 : focusable.IndexOf(FocusedView);
		var next = backwards
			? focusable[index <= 0 ? focusable.Count - 1 : index - 1]
			: focusable[(index + 1) % focusable.Count];
		Focus(next);
		if (next.IsFocused)
			ImpellerAccessibility.ShowOnScreen(next);
	}

	static ImpellerSemanticRole RoleOf(ImpellerView view) => view.Semantics.RoleOverride ?? view.Semantics.Role;

	/// <summary>Radio buttons and list items move focus among their siblings with the arrow keys (one Tab stop per group).</summary>
	static bool IsRovingMember(ImpellerView view) => RoleOf(view) is ImpellerSemanticRole.RadioButton or ImpellerSemanticRole.ListItem or ImpellerSemanticRole.Cell;

	/// <summary>The focusable siblings of a roving view with its role, in order (data index for list items, else reading order).</summary>
	static List<ImpellerView> GroupOf(ImpellerView view)
	{
		var role = RoleOf(view);
		var siblings = view.Parent?.Children ?? [view];
		return siblings
			.Where(s => s.IsFocusable && s.IsVisible && s.IsEffectivelyEnabled && RoleOf(s) == role)
			.Select((s, i) => (View: s, Index: s.SemanticCollectionItem?.Index ?? i))
			.OrderBy(x => x.Index)
			.Select(x => x.View)
			.ToList();
	}

	bool IsGroupEntry(ImpellerView view)
	{
		if (!IsRovingMember(view))
			return true;
		var group = GroupOf(view);
		var entry = group.FirstOrDefault(v => v == FocusedView)
			?? group.FirstOrDefault(v => v.SemanticChecked == true || v.SemanticSelected == true)
			?? group.FirstOrDefault();
		return entry == view;
	}

	/// <summary>Arrow keys (and Home / End) inside a group of radio buttons or list items; a radio button is checked as it gets focus.</summary>
	bool MoveInGroup(ImpellerView focused, string key)
	{
		var group = GroupOf(focused);
		var index = group.IndexOf(focused);
		if (index < 0)
			return false;
		var item = focused.SemanticCollectionItem;
		var columns = item is { Column: >= 0 } && focused.Parent?.SemanticCollection is { ColumnCount: > 1 } collection ? collection.ColumnCount : 1;
		var rtl = focused.IsRightToLeft;
		var step = key switch
		{
			"ArrowLeft" => rtl ? 1 : -1,
			"ArrowRight" => rtl ? -1 : 1,
			"ArrowUp" => -columns,
			"ArrowDown" => columns,
			_ => 0,
		};
		var dataIndex = item?.Index ?? index;
		var count = item?.SetSize ?? group.Count;
		var target = key switch
		{
			"Home" => 0,
			"End" => count - 1,
			_ => Math.Clamp(dataIndex + step, 0, Math.Max(0, count - 1)),
		};
		if (target == dataIndex)
			return true;
		var next = item is null ? group[Math.Clamp(target, 0, group.Count - 1)] : FindItem(focused.Parent, target);
		if (next is null)
			return false;
		SetShowFocusRings(true);
		Focus(next);
		ImpellerAccessibility.ShowOnScreen(next);
		if (RoleOf(next) == ImpellerSemanticRole.RadioButton && next.SemanticChecked != true)
			ImpellerAccessibility.Perform(this, ImpellerAccessibility.IdOf(next), ImpellerSemanticAction.Activate);
		return true;
	}

	/// <summary>The realized item with data index <paramref name="index"/> in a list, realizing it first when it isn't.</summary>
	ImpellerView? FindItem(ImpellerView? list, int index)
	{
		ImpellerView? Realized() => list?.Children.FirstOrDefault(c => c.SemanticCollectionItem?.Index == index && c.IsFocusable);
		if (Realized() is { } found)
			return found;
		if (list is null || !list.SemanticScrollToIndex(index))
			return null;
		UpdateLayout();
		return Realized();
	}

	// ── Pointer input (from the host, in window coordinates) ────────────────

	sealed class PointerState
	{
		public ImpellerView? Capture;
		public ImpellerView? Target;
		public bool Intercepted;
		public List<(ImpellerView Node, Action<ImpellerPointerEventArgs> Released)>? Watchers;
		public List<Action>? EndWatchers;
	}

	/// <summary>
	/// Calls <paramref name="released"/> when pointer <paramref name="pointerId"/> lifts, even though another view
	/// (a scroll view under a touch) captured it. For observers that don't take the press, such as a
	/// PointerGestureRecognizer's Released; not called when <paramref name="node"/> is the capture itself (it gets the
	/// release anyway).
	/// </summary>
	public void WatchPointerRelease(long pointerId, ImpellerView node, Action<ImpellerPointerEventArgs> released)
	{
		if (_pointers.TryGetValue(pointerId, out var state))
			(state.Watchers ??= new()).Add((node, released));
	}

	/// <summary>
	/// Calls <paramref name="ended"/> once when pointer <paramref name="pointerId"/> stops being a press: it lifts, it is
	/// canceled, or a view takes the drag over (a scroll view, a swipe, a pan). For views that arm something on a press
	/// without capturing it, such as a long press: the press is usually captured by another view (the one under it, or
	/// an ancestor that handles taps), and only that one hears the release or the cancel.
	/// </summary>
	public void WatchPointerEnd(long pointerId, Action ended)
	{
		if (_pointers.TryGetValue(pointerId, out var state))
			(state.EndWatchers ??= new()).Add(ended);
		else
			ended();
	}

	/// <summary>Tells the press's end watchers it is over (once).</summary>
	static void EndPress(PointerState state)
	{
		var watchers = state.EndWatchers;
		state.EndWatchers = null;
		if (watchers is null)
			return;
		foreach (var ended in watchers)
			ended();
	}

	ImpellerView? HitTestActive(Point position)
	{
		var layer = ActiveLayer;
		// Overlays that aren't modal (menus) take the pointer before the layer under them.
		foreach (var overlay in _overlayLayer.Children.OfType<ImpellerOverlay>().Reverse().TakeWhile(o => o != layer))
		{
			var hit = overlay.HitTest(overlay.FromRoot(position));
			if (hit is not null)
				return hit;
		}
		if (layer == _contentLayer && MenuBar.IsVisible && position.Y < Controls.ImpellerMenuBarView.BarHeight)
			return MenuBar.HitTest(MenuBar.FromRoot(position));
		var local = layer.FromRoot(position);
		return layer.HitTest(local);
	}

	/// <summary>The view under <paramref name="position"/> (window units) that input would go to: modals and overlays first.</summary>
	public ImpellerView? HitTestWindow(Point position)
	{
		UpdateLayout();
		return HitTestActive(position);
	}

	public bool OnPointerPressed(long id, Point position, ImpellerPointerDevice device, ImpellerPointerButtons button, ImpellerKeyModifiers modifiers)
	{
		UpdateLayout();
		var target = HitTestActive(position);
		var e = new ImpellerPointerEventArgs(id, position, device, button, modifiers);

		var now = _clock.Elapsed;
		var near = Math.Abs(_lastClick.Position.X - position.X) < 4 && Math.Abs(_lastClick.Position.Y - position.Y) < 4;
		var count = near && now - _lastClick.Time < TimeSpan.FromMilliseconds(500) ? _lastClick.Count + 1 : 1;
		_lastClick = (now, position, count);
		e.ClickCount = count;

		// Clicking moves focus to the nearest focusable ancestor; clicking elsewhere clears it.
		var focusTarget = target;
		while (focusTarget is not null && !focusTarget.IsFocusable)
			focusTarget = focusTarget.Parent;
		if (button == ImpellerPointerButtons.Primary || device != ImpellerPointerDevice.Mouse)
			Focus(focusTarget);

		// Ancestors see the press first (a scroll view notes where a drag may start), outermost first. One may claim it
		// (Handled): a gliding scroll view stopped by the touch, which is then its own and never reaches the views
		// under the finger (no tap, no long press), as on iOS and Android.
		var ancestors = new List<ImpellerView>();
		for (var v = target?.Parent; v is not null && v != this; v = v.Parent)
			ancestors.Add(v);
		ImpellerView? claimant = null;
		for (var i = ancestors.Count - 1; i >= 0 && claimant is null; i--)
		{
			e.Position = ancestors[i].FromRoot(position);
			ancestors[i].RaisePreviewPointerPressed(e);
			if (e.Handled)
				claimant = ancestors[i];
		}
		SetShowFocusRings(false);

		var state = new PointerState { Target = target };
		// A press under the same id that never ended (a lost release) ends now.
		if (_pointers.TryGetValue(id, out var previous))
			EndPress(previous);
		_pointers[id] = state;
		if (claimant is not null)
		{
			state.Capture = claimant;
			state.Intercepted = true;
			return true;
		}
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

	public bool OnPointerMoved(long id, Point position, ImpellerPointerDevice device, ImpellerPointerButtons buttons, ImpellerKeyModifiers modifiers)
	{
		var e = new ImpellerPointerEventArgs(id, position, device, buttons, modifiers);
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
					// No longer a press on what was under it: a long press armed there stands down.
					EndPress(state);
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
	/// <item>When the capture only taps (<see cref="ImpellerView.YieldsDragToAncestors"/>), its nearest enabled ancestor that
	/// pans or swipes (<see cref="ImpellerView.TakesOverDescendantDrags"/>) is the press's arbiter.</item>
	/// <item>Built-in interceptors (scroll views, SwipeView, RefreshView, CarouselView, the flyout edge swipes) between the
	/// press and the arbiter are asked first, outermost first: a scroller nearer the press keeps its drag.</item>
	/// <item>Then the arbiter: its own built-in interception, then <see cref="ImpellerView.InterceptPointerMoved"/> (its
	/// gesture manager takes the press once it passes the pan slop).</item>
	/// <item>Interceptors outside the arbiter are not asked: a pan nearer the press wins over an outer scroll view.</item>
	/// </list>
	/// Without an arbiter every ancestor is asked, outermost first. That includes those inside the capturing view: when a
	/// scroll view took the press because nothing under the finger did, a SwipeView or RefreshView inside it still gets its
	/// sideways swipe or pull.
	/// </remarks>
	ImpellerView? FindInterceptor(PointerState state, ImpellerView capture, Point position, ImpellerPointerEventArgs e)
	{
		if (capture.KeepsDrag)
			return null;
		var ancestors = new List<ImpellerView>();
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

	public bool OnPointerReleased(long id, Point position, ImpellerPointerDevice device, ImpellerPointerButtons button, ImpellerKeyModifiers modifiers)
	{
		var e = new ImpellerPointerEventArgs(id, position, device, button, modifiers) { };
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
		if (state is not null)
			EndPress(state);
		if (device == ImpellerPointerDevice.Mouse)
			UpdateHover(position, e);
		else
			ClearHover(e);
		return handled;
	}

	public void OnPointerCanceled(long id)
	{
		if (_pointers.Remove(id, out var state) && state.Capture is { } capture)
		{
			var e = new ImpellerPointerEventArgs(id, Point.Zero, ImpellerPointerDevice.Mouse, ImpellerPointerButtons.None, ImpellerKeyModifiers.None);
			capture.IsPressed = false;
			capture.RaisePointerCanceled(e);
			if (capture.DrawsPointerState)
				capture.Invalidate();
		}
		if (state is not null)
			EndPress(state);
	}

	/// <summary>The pointer left the window.</summary>
	public void OnPointerExitedWindow()
	{
		var e = new ImpellerPointerEventArgs(0, Point.Zero, ImpellerPointerDevice.Mouse, ImpellerPointerButtons.None, ImpellerKeyModifiers.None);
		ClearHover(e);
	}

	/// <summary>
	/// A wheel or trackpad scroll. <paramref name="precise"/>: the device scrolls by pixels (a trackpad), so scroll views
	/// may overscroll; <paramref name="phase"/>: where that gesture is, when the host knows.
	/// </summary>
	public bool OnPointerWheel(Point position, Vector2 delta, ImpellerKeyModifiers modifiers, bool precise = false, ImpellerWheelPhase phase = ImpellerWheelPhase.None)
	{
		UpdateLayout();
		var target = HitTestActive(position);
		var e = new ImpellerPointerEventArgs(0, position, ImpellerPointerDevice.Mouse, ImpellerPointerButtons.None, modifiers) { WheelDelta = delta, WheelPrecise = precise, WheelPhase = phase };
		var scrolled = Bubble(target, e, static (v, args) => v.RaisePointerWheel(args)) is not null;
		// The content moved under a still pointer: what it hovers changes with it (a list's rows).
		if (scrolled && _pointers.Count == 0)
		{
			UpdateLayout();
			UpdateHover(position, new ImpellerPointerEventArgs(0, position, ImpellerPointerDevice.Mouse, ImpellerPointerButtons.None, modifiers));
		}
		return scrolled;
	}

	/// <summary>Raises an event on <paramref name="target"/> and its ancestors until one handles it; returns that node.</summary>
	ImpellerView? Bubble(ImpellerView? target, ImpellerPointerEventArgs e, Action<ImpellerView, ImpellerPointerEventArgs> raise)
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

	void UpdateHover(Point position, ImpellerPointerEventArgs e)
	{
		var target = HitTestActive(position);
		var chain = new List<ImpellerView>();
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

		var cursor = chain.Select(v => v.Cursor).FirstOrDefault(c => c != ImpellerCursor.Default);
		Host.SetCursor(cursor);
	}

	void ClearHover(ImpellerPointerEventArgs e)
	{
		foreach (var left in _hoverChain)
		{
			left.IsPointerOver = false;
			left.RaisePointerExited(e);
			if (left.DrawsPointerState)
				left.Invalidate();
		}
		_hoverChain.Clear();
		Host.SetCursor(ImpellerCursor.Default);
	}

	// ── Keyboard and text input ─────────────────────────────────────────────

	/// <summary>A key went down. Returns true when the app handled it (the host then suppresses its default).</summary>
	/// <summary>
	/// Every window's key presses before the focused view sees them (app-wide shortcut engines). Set
	/// <see cref="ImpellerKeyEventArgs.Handled"/> to consume the key. The sender is the window's <see cref="ImpellerRoot"/>.
	/// </summary>
	public static event EventHandler<ImpellerKeyEventArgs>? PreviewKeyDown;

	/// <summary>Key releases, before the focused view sees them.</summary>
	public static event EventHandler<ImpellerKeyEventArgs>? PreviewKeyUp;

	/// <summary>Whether the focused view takes typed text (a text field, editor or search box).</summary>
	public bool IsTextInputFocused => FocusedView?.AcceptsTextInput == true;

	public bool OnKeyDown(string key, ImpellerKeyModifiers modifiers, bool isRepeat = false, string? code = null)
	{
		var e = new ImpellerKeyEventArgs(key, modifiers, isRepeat) { Code = code };
		// An open menu has the keyboard first, as a native one does: Escape closes it rather than doing what the app
		// maps Escape to (closing the page under it, and leaving the menu open over the next one).
		if (_overlayLayer.Children.OfType<Controls.ImpellerMenu>().LastOrDefault() is { } menu)
		{
			menu.RaiseKeyDown(e);
			if (!e.Handled && key == "Escape" && menu.DismissOnEscape())
				e.Handled = true;
			if (e.Handled)
				return true;
		}
		PreviewKeyDown?.Invoke(this, e);
		if (e.Handled)
			return true;
		for (var v = FocusedView ?? ActiveLayer; v is not null && v != this && !e.Handled; v = v.Parent)
			v.RaiseKeyDown(e);
		if (e.Handled)
			return true;

		// The menu bar's keyboard accelerators.
		if (MenuBar.IsVisible && Controls.ImpellerMenus.FindAccelerator(MenuBar.Items.SelectMany(i => i.OfType<IMenuElement>()), e) is { } item)
		{
			item.Clicked();
			return true;
		}

		if (key == "Tab" && !modifiers.HasFlag(ImpellerKeyModifiers.Control) && !modifiers.HasFlag(ImpellerKeyModifiers.Meta))
		{
			SetShowFocusRings(true);
			MoveFocus(modifiers.HasFlag(ImpellerKeyModifiers.Shift));
			return true;
		}
		var plain = (modifiers & ~ImpellerKeyModifiers.Shift) == ImpellerKeyModifiers.None;
		if (plain && key is "ArrowUp" or "ArrowDown" or "ArrowLeft" or "ArrowRight" or "Home" or "End" && FocusedView is { } member && IsRovingMember(member))
			return MoveInGroup(member, key);
		// Enter / Space on a view whose meaning is a tap gesture (a card, a list item) taps it.
		if (plain && key is " " or "Enter" && !isRepeat && FocusedView?.Semantics.Tap is { } tap)
			return tap();
		if (key == "Escape")
			return DismissTopLayer();
		return false;
	}

	public bool OnKeyUp(string key, ImpellerKeyModifiers modifiers, string? code = null)
	{
		var e = new ImpellerKeyEventArgs(key, modifiers) { Code = code };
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
public interface IImpellerTextInputClient
{
	ImpellerTextInputState GetTextInputState(Rect caretInWindow);
}

/// <summary>
/// A node shown above the window content in the overlay layer: a dialog, a menu, a picker's list. It sizes and
/// places itself in <see cref="Layout"/> (overlays aren't MAUI views, so MAUI's layout doesn't reach them).
/// </summary>
public abstract class ImpellerOverlay : ImpellerView
{
	/// <summary>Blocks input to everything below (a dialog). A menu isn't modal: clicking outside dismisses it.</summary>
	public virtual bool IsModal => true;

	public abstract void Layout(Size windowSize);

	/// <summary>Whether this overlay is drawn over <paramref name="area"/> (window units): a platform view there is hidden.</summary>
	public virtual bool Covers(Rect area) => true;

	/// <summary>The window less its unsafe bands (status bar, home indicator): where a popup's card stays.</summary>
	protected Rect SafeBounds(Size windowSize) => Root is { } root ? ImpellerSafeArea.Inner(windowSize, root.SafeAreaInsets) : new Rect(Point.Zero, windowSize);

	/// <summary>Escape was pressed while this is the top overlay. Return true when it closed.</summary>
	public virtual bool DismissOnEscape() => false;
}

/// <summary>Where the backend reports failures that would otherwise vanish (a throwing animation callback).</summary>
public static class ImpellerDiagnostics
{
	public static event EventHandler<UnhandledExceptionEventArgs>? UnhandledException;

	public static void ReportUnhandled(string context, Exception exception)
	{
		Console.Error.WriteLine($"[maui-impeller] {context} failed: {exception}");
		try
		{
			UnhandledException?.Invoke(null, new UnhandledExceptionEventArgs(exception, isTerminating: false));
		}
		catch (Exception handlerException)
		{
			Console.Error.WriteLine($"[maui-impeller] UnhandledException handler failed: {handlerException}");
		}
	}
}

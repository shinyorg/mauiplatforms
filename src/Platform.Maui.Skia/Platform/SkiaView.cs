using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Skia;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia;

/// <summary>
/// A node in a window's drawn scene: the platform view of every Skia handler. MAUI's cross-platform layout
/// sets <see cref="Frame"/>; the node draws itself in its own coordinates, then its children, and takes part in
/// hit testing, pointer and keyboard routing and focus. Nothing here is native: one GPU surface per window
/// (see <see cref="SkiaRoot"/>) shows the whole tree.
/// </summary>
public class SkiaView
{
	readonly List<SkiaView> _children = new();
	Rect _frame;
	double _opacity = 1;
	bool _isVisible = true;
	bool _isEnabled = true;
	Paint? _background;
	IShape? _clip;
	IShadow? _shadow;
	bool _clipsToBounds;
	int _zIndex;
	double _translationX, _translationY, _scaleX = 1, _scaleY = 1, _rotation, _anchorX = 0.5, _anchorY = 0.5;
	SkiaRoot? _root;

	public SkiaView? Parent { get; private set; }

	SkiaTheme? _scopedTheme;

	/// <summary>
	/// A theme for this view and everything in it, in place of <see cref="SkiaTheme.Current"/>: a theme applied to part of an
	/// app (Platform.Maui.Themes styles a field this way), or a popup drawn in its field's theme. Null takes the parent's.
	/// The controls that honor it draw with <see cref="CurrentTheme"/>.
	/// </summary>
	public SkiaTheme? ScopedTheme
	{
		get => _scopedTheme;
		set
		{
			if (ReferenceEquals(_scopedTheme, value))
				return;
			_scopedTheme = value;
			OnScopedThemeChanged();
			InvalidateLayout();
			Invalidate();
		}
	}

	/// <summary>The theme this view draws with: the nearest <see cref="ScopedTheme"/> up from it, else <see cref="SkiaTheme.Current"/>.</summary>
	public SkiaTheme CurrentTheme
	{
		get
		{
			for (var view = this; view is not null; view = view.Parent)
			{
				if (view._scopedTheme is { } theme)
					return theme;
			}
			return SkiaTheme.Current;
		}
	}

	/// <summary>Called when <see cref="ScopedTheme"/> changes, for a view that caches what it measured or drew with the theme.</summary>
	protected virtual void OnScopedThemeChanged()
	{
	}

	public IReadOnlyList<SkiaView> Children => _children;

	/// <summary>The window this node is shown in, once it is attached to one.</summary>
	public SkiaRoot? Root => _root;

	/// <summary>Position in the parent and size, in device-independent units. Set by layout.</summary>
	public Rect Frame
	{
		get => _frame;
		set
		{
			if (_frame == value)
				return;
			var resized = _frame.Size != value.Size;
			_frame = value;
			if (resized)
				OnSizeChanged();
			Invalidate();
		}
	}

	public double Width => _frame.Width;

	public double Height => _frame.Height;

	public Rect Bounds => new(0, 0, _frame.Width, _frame.Height);

	/// <summary>The safe-area padding this node's handler put around its content (see <see cref="SkiaSafeArea"/>).</summary>
	internal Thickness SafeAreaPadding { get; set; }

	public double Opacity { get => _opacity; set => Set(ref _opacity, value); }

	public bool IsVisible { get => _isVisible; set => Set(ref _isVisible, value); }

	public bool IsEnabled
	{
		get => _isEnabled;
		set
		{
			if (_isEnabled == value)
				return;
			_isEnabled = value;
			if (!value && IsFocused)
				_root?.Focus(null);
			Invalidate();
		}
	}

	/// <summary>True when this node and every ancestor are enabled.</summary>
	public bool IsEffectivelyEnabled => _isEnabled && (Parent?.IsEffectivelyEnabled ?? true);

	/// <summary>Not hit by the pointer itself; children still are (MAUI cascades the property where it should).</summary>
	public bool InputTransparent { get; set; }

	public Paint? Background { get => _background; set => SetRef(ref _background, value); }

	/// <summary>MAUI's IView.Clip geometry, in local coordinates.</summary>
	public IShape? Clip { get => _clip; set => SetRef(ref _clip, value); }

	public IShadow? Shadow { get => _shadow; set => SetRef(ref _shadow, value); }

	public bool ClipsToBounds { get => _clipsToBounds; set => Set(ref _clipsToBounds, value); }

	public int ZIndex
	{
		get => _zIndex;
		set
		{
			if (_zIndex == value)
				return;
			_zIndex = value;
			// The new order only shows where this node overlaps its siblings: inside its own painted area.
			Invalidate();
		}
	}

	public double TranslationX { get => _translationX; set => Set(ref _translationX, value); }
	public double TranslationY { get => _translationY; set => Set(ref _translationY, value); }
	public double ScaleX { get => _scaleX; set => Set(ref _scaleX, value); }
	public double ScaleY { get => _scaleY; set => Set(ref _scaleY, value); }
	public double Rotation { get => _rotation; set => Set(ref _rotation, value); }
	public double AnchorX { get => _anchorX; set => Set(ref _anchorX, value); }
	public double AnchorY { get => _anchorY; set => Set(ref _anchorY, value); }

	Point _childrenOffset;

	/// <summary>
	/// Shifts the children (not this node's own drawing) up and left by this much: a scroll view's scroll position.
	/// Drawing, hit testing and coordinate conversion all account for it.
	/// </summary>
	public Point ChildrenOffset
	{
		get => _childrenOffset;
		protected set
		{
			if (_childrenOffset == value)
				return;
			_childrenOffset = value;
			Invalidate();
		}
	}

	FlowDirection _flowDirection = FlowDirection.MatchParent;

	public FlowDirection FlowDirection
	{
		get => _flowDirection;
		set
		{
			if (_flowDirection == value)
				return;
			_flowDirection = value;
			// The node and the descendants that match it may draw mirrored now (text alignment, toggles, chevrons):
			// repaint them all, and drop the pictures they recorded the other way round.
			InvalidateSubtree();
		}
	}

	/// <summary>Invalidates this node and every descendant (a change they all resolve through, such as the flow direction).</summary>
	void InvalidateSubtree()
	{
		Invalidate();
		foreach (var child in _children)
			child.InvalidateSubtree();
	}

	/// <summary>Right-to-left after resolving MatchParent up the tree.</summary>
	public bool IsRightToLeft => FlowDirection switch
	{
		FlowDirection.RightToLeft => true,
		FlowDirection.LeftToRight => false,
		_ => Parent?.IsRightToLeft ?? false,
	};

	public string? AutomationId { get; set; }

	/// <summary>Accessible name, hint and role, for the host's accessibility bridge.</summary>
	public SkiaSemantics Semantics { get; } = new();

	static int s_nextSemanticId;
	int _semanticId;

	/// <summary>A stable id for the view in the accessibility tree.</summary>
	internal int SemanticId => _semanticId != 0 ? _semanticId : _semanticId = Interlocked.Increment(ref s_nextSemanticId);

	internal bool HasSemanticId(int id) => _semanticId != 0 && _semanticId == id;

	/// <summary>
	/// Whether the node acts on the pointer itself (a canvas raising touches, a text field, a scroll view): MAUI
	/// recognizers that only watch a press (pinch, drag) then leave it to the node instead of taking it.
	/// </summary>
	public virtual bool HandlesPointerNatively => false;

	/// <summary>What the view says when the app gives it no Description: a label's or button's text.</summary>
	protected internal virtual string? SemanticText => null;

	/// <summary>The view's current value for assistive technology: a field's text, a slider's position.</summary>
	protected internal virtual string? SemanticValue => null;

	/// <summary>Checked / on state for check boxes, switches and radio buttons.</summary>
	protected internal virtual bool? SemanticChecked => null;

	protected internal virtual string? SemanticPlaceholder => null;

	/// <summary>
	/// A host bridge asks for <paramref name="action"/> (VoiceOver's press or increment, ...). Return true when handled;
	/// otherwise <see cref="SkiaAccessibility.Perform"/> falls back to a tap, arrow keys, focus or scrolling.
	/// </summary>
	protected internal virtual bool OnSemanticAction(SkiaSemanticAction action) => false;

	internal bool HasContextMenu => Semantics.HasContextMenu;

	/// <summary>Parts of one drawn view that read as items of their own (a tab bar's tabs). Activating one taps its center.</summary>
	protected internal virtual void AddVirtualSemantics(List<SkiaVirtualSemantic> items)
	{
	}

	// Optional semantics that bridges with richer models (TalkBack, VoiceOver, UIA) read and act on; see SkiaSemanticActions.

	/// <summary>A slider's or progress bar's range and position (TalkBack RangeInfo, VoiceOver adjustable).</summary>
	protected internal virtual SkiaSemanticRange? SemanticRange => null;

	/// <summary>Sets the value a screen reader asked for (clamped by the view); false when the view isn't adjustable.</summary>
	protected internal virtual bool SemanticSetValue(double value) => false;

	/// <summary>An editable field's selection (caret when the length is 0), in UTF-16 units of <see cref="SemanticValue"/>.</summary>
	protected internal virtual SkiaTextSelection? SemanticTextSelection => null;

	/// <summary>Replaces an editable field's text, as an edit by the user; false when it isn't editable.</summary>
	protected internal virtual bool SemanticSetText(string text) => false;

	/// <summary>Selects text in an editable field (caret when the length is 0); false when it isn't editable.</summary>
	protected internal virtual bool SemanticSetTextSelection(int start, int length) => false;

	/// <summary>True for a password field: bridges announce it as one and never read its text.</summary>
	protected internal virtual bool SemanticIsPassword => false;

	/// <summary>
	/// The ways the view can scroll right now. A view that returns anything but <see cref="SkiaSemanticScroll.None"/>
	/// for <see cref="SkiaSemanticScroll.Container"/> is a scroll container: SkiaAccessibility.Collect emits it when asked to.
	/// </summary>
	protected internal virtual SkiaSemanticScroll SemanticScroll => SkiaSemanticScroll.None;

	/// <summary>Scrolls about a page forward (down / right) or backward; false when it can't move that way.</summary>
	protected internal virtual bool SemanticScrollPage(bool forward) => false;

	/// <summary>
	/// True while the view covers and blocks what's drawn beneath it (a flyout's scrim): the accessibility tree then
	/// skips its earlier siblings, as a screen reader can't reach them by touch either.
	/// </summary>
	protected internal virtual bool SemanticBlocksBelow => false;

	/// <summary>For a list or grid: its size and selection mode, counted from the data (virtualized items included).</summary>
	protected internal virtual SkiaSemanticCollection? SemanticCollection => null;

	/// <summary>For an item of a list or grid: its position (index, row, column) among all the items, realized or not.</summary>
	protected internal virtual SkiaSemanticCollectionItem? SemanticCollectionItem => null;

	/// <summary>Expanded (true) or collapsed (false) for a control that opens something (a picker's popup, a flyout); null otherwise.</summary>
	protected internal virtual bool? SemanticExpanded => null;

	/// <summary>Selected state of the view itself (a list item); null when it isn't selectable.</summary>
	protected internal virtual bool? SemanticSelected => null;

	/// <summary>True while the view shows work in progress (a running activity indicator).</summary>
	protected internal virtual bool SemanticIsBusy => false;

	/// <summary>
	/// The view reads as one item with the texts of everything inside it (a list item, a swipe row), unless something
	/// inside it is interactive: then it stays a container of those items.
	/// </summary>
	protected internal virtual bool SemanticMergesDescendants => false;

	/// <summary>Extra actions a screen reader offers on the item (SwipeView items); the ids are the view's own.</summary>
	protected internal virtual void AddSemanticCustomActions(List<SkiaSemanticCustomAction> actions)
	{
	}

	/// <summary>Runs one of the actions from <see cref="AddSemanticCustomActions"/>; false when it's gone.</summary>
	protected internal virtual bool OnSemanticCustomAction(int id) => false;

	/// <summary>For a text view (a field, a label): its text for reading by character, word or line; null for others.</summary>
	protected internal virtual ISkiaSemanticText? SemanticTextContent => this as ISkiaSemanticText;

	/// <summary>For a list: brings the item at a data index into view (realizing it); false when it can't.</summary>
	protected internal virtual bool SemanticScrollToIndex(int index) => false;

	/// <summary>The pointer cursor while the pointer is over this node (the nearest ancestor that sets one wins).</summary>
	public SkiaCursor Cursor { get; set; }

	/// <summary>Takes keyboard focus when clicked or tabbed to.</summary>
	public bool IsFocusable { get; set; }

	/// <summary>Whether Tab stops here (VisualElement.IsTabStop); the view can still take focus by click or from code.</summary>
	public bool IsTabStop { get; set; } = true;

	/// <summary>Tab order (VisualElement.TabIndex): lower first, ties in reading order.</summary>
	public int TabIndex { get; set; }

	/// <summary>
	/// Whether the window draws the standard focus ring around this view while it has keyboard focus after keyboard use.
	/// Controls that draw a ring of their own (a switch's thumb) or show focus otherwise (a text field's caret) say no.
	/// </summary>
	protected internal virtual bool DrawsDefaultFocusRing => true;

	/// <summary>The corner radius of the standard focus ring.</summary>
	protected internal virtual double FocusRingRadius => SkiaTheme.Current.CornerRadius;

	public bool IsFocused => _root?.FocusedView == this;

	/// <summary>True while the pointer is over this node or one of its children.</summary>
	public bool IsPointerOver { get; internal set; }

	/// <summary>
	/// Whether the node's drawing depends on <see cref="IsPointerOver"/> or <see cref="IsPressed"/>: the window repaints
	/// it when they change. Only the controls that draw a hover or press state say yes, so the pointer moving across a
	/// page repaints just the control it enters and the one it leaves (not the labels, layouts and scroll views around
	/// them). A control that tracks the part under the pointer itself (a stepper's halves, a slider's thumb) says no and
	/// invalidates when that part changes.
	/// </summary>
	protected internal virtual bool DrawsPointerState => false;

	/// <summary>True while a press that started on this node is held.</summary>
	public bool IsPressed { get; internal set; }

	/// <summary>The MAUI view this node renders, for tooling and the accessibility bridge.</summary>
	public IView? VirtualView { get; set; }

	// Input events, raised before the matching virtual method. Setting Handled stops the route.
	public event EventHandler<SkiaPointerEventArgs>? PointerPressed;
	public event EventHandler<SkiaPointerEventArgs>? PointerMoved;
	public event EventHandler<SkiaPointerEventArgs>? PointerReleased;
	public event EventHandler<SkiaPointerEventArgs>? PointerCanceled;
	public event EventHandler<SkiaPointerEventArgs>? PointerEntered;
	public event EventHandler<SkiaPointerEventArgs>? PointerExited;
	public event EventHandler<SkiaPointerEventArgs>? PointerWheel;
	public event EventHandler<SkiaKeyEventArgs>? KeyDown;
	public event EventHandler<SkiaKeyEventArgs>? KeyUp;
	public event EventHandler<bool>? FocusChanged;
	public event EventHandler? SizeChanged;

	/// <summary>
	/// Raised on this node when a press starts on one of its descendants, before the press is delivered (ancestors
	/// outermost first, after <see cref="OnPreviewPointerPressed"/>). Lets an observer note where a drag may start.
	/// </summary>
	public event EventHandler<SkiaPointerEventArgs>? PreviewPointerPressed;

	/// <summary>
	/// Gesture arbitration: raised on this node, when it <see cref="TakesOverDescendantDrags"/>, on every move of a press
	/// held by a descendant that <see cref="YieldsDragToAncestors"/>. Set Handled to take the press over: the descendant
	/// gets PointerCanceled (its tap doesn't fire) and later events come here. The nearest such ancestor is the only one
	/// asked, and it is asked ahead of scroll views and swipe containers outside it (see SkiaRoot.OnPointerMoved).
	/// </summary>
	public event EventHandler<SkiaPointerEventArgs>? InterceptPointerMoved;

	/// <summary>
	/// The node's press recognizers are only taps: an ancestor that <see cref="TakesOverDescendantDrags"/> may take its
	/// press over once the pointer moves past that ancestor's slop (as a parent's pan recognizer does on UIKit and WinUI).
	/// </summary>
	public bool YieldsDragToAncestors { get; set; }

	/// <summary>
	/// The node pans or swipes (a gesture recognizer): it may take over a press held by a descendant that
	/// <see cref="YieldsDragToAncestors"/>, through <see cref="InterceptPointerMoved"/>.
	/// </summary>
	public bool TakesOverDescendantDrags { get; set; }

	// ── Tree ────────────────────────────────────────────────────────────────

	public void Add(SkiaView child) => Insert(_children.Count, child);

	public void Insert(int index, SkiaView child)
	{
		ArgumentNullException.ThrowIfNull(child);
		child.Parent?.Remove(child);
		_children.Insert(Math.Clamp(index, 0, _children.Count), child);
		child.Parent = this;
		if (_root is not null)
			child.Attach(_root);
		MarkContentDirty();
		// No damage for this node itself: the child has no painted area yet, so the next frame's paint pass damages
		// wherever it lands.
		_root?.RequestFrame();
	}

	public bool Remove(SkiaView child)
	{
		if (!_children.Remove(child))
			return false;
		child.Parent = null;
		MarkContentDirty();
		// Detach damages the area the child and its descendants painted last frame.
		child.Detach();
		_root?.RequestFrame();
		return true;
	}

	public void RemoveAt(int index)
	{
		if (index >= 0 && index < _children.Count)
			Remove(_children[index]);
	}

	public void Replace(int index, SkiaView child)
	{
		if (index >= 0 && index < _children.Count)
		{
			if (_children[index] == child)
				return;
			RemoveAt(index);
		}
		Insert(index, child);
	}

	public void Clear()
	{
		foreach (var child in _children.ToArray())
			Remove(child);
	}

	public bool IsAncestorOf(SkiaView? view)
	{
		for (var v = view?.Parent; v is not null; v = v.Parent)
		{
			if (v == this)
				return true;
		}
		return false;
	}

	int _themeGeneration = SkiaTheme.Generation;

	internal void Attach(SkiaRoot root)
	{
		_root = root;
		foreach (var child in _children)
			child.Attach(root);
		// The theme changed while this view wasn't in a window (a tab in the background, a covered page).
		if (_themeGeneration != SkiaTheme.Generation)
			RaiseOwnThemeChanged();
		OnAttached();
	}

	internal void Detach()
	{
		var root = _root;
		root?.AddDamage(SubtreePaintRect);
		foreach (var child in _children)
			child.Detach();
		PaintRect = SubtreePaintRect = SKRect.Empty;
		PaintDirty = false;
		// Changes made while detached invalidate nothing: start over when attached again.
		DropPicture();
		_contentDirty = true;
		_paintSubtreeDirty = true;
		_root = null;
		root?.OnViewDetached(this);
		OnDetached();
	}

	protected virtual void OnAttached()
	{
	}

	protected virtual void OnDetached()
	{
	}

	protected virtual void OnSizeChanged() => SizeChanged?.Invoke(this, EventArgs.Empty);

	/// <summary>Raised when the light/dark theme changed: colors that came from <see cref="SkiaTheme"/> tokens need resolving again.</summary>
	public event EventHandler? ThemeChanged;

	internal void RaiseThemeChanged()
	{
		RaiseOwnThemeChanged();
		foreach (var child in _children.ToArray())
			child.RaiseThemeChanged();
	}

	void RaiseOwnThemeChanged()
	{
		_themeGeneration = SkiaTheme.Generation;
		OnThemeChanged();
		ThemeChanged?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>The theme changed. Controls that cache theme colors (in text styles, layouts) drop those caches here.</summary>
	protected virtual void OnThemeChanged() => Invalidate();

	// ── Invalidation ────────────────────────────────────────────────────────

	/// <summary>
	/// The node's drawing changed: the next frame repaints the area it (and its descendants) painted last frame and
	/// the area it paints now. Moves and resizes need no call (the frame's paint pass compares every node's painted
	/// area with the last frame's), but anything that changes what <see cref="OnDraw"/> or
	/// <see cref="OnDrawOverlay"/> draws must call it.
	/// </summary>
	public void Invalidate() => _root?.InvalidateView(this);

	/// <summary>
	/// Asks the window to run MAUI's layout before the next frame. It damages nothing by itself (MAUI invalidates the
	/// measure of every ancestor up to the page): nodes the layout moves or resizes are repainted by the paint pass, and
	/// a change to what a node draws calls <see cref="Invalidate"/>.
	/// </summary>
	public void InvalidateLayout() => _root?.InvalidateLayout();

	/// <summary>Calls <paramref name="callback"/> before the next frame is drawn, with the frame time.</summary>
	public void RequestAnimationFrame(Action<TimeSpan> callback) => _root?.RequestAnimationFrame(callback);

	protected void Set<T>(ref T field, T value) where T : struct
	{
		if (EqualityComparer<T>.Default.Equals(field, value))
			return;
		field = value;
		Invalidate();
	}

	protected void SetRef<T>(ref T field, T value) where T : class?
	{
		if (ReferenceEquals(field, value))
			return;
		field = value;
		Invalidate();
	}

	// ── Measure ─────────────────────────────────────────────────────────────

	/// <summary>The natural size of the node's own content within the constraints (infinite = unconstrained).</summary>
	public virtual Size Measure(double widthConstraint, double heightConstraint) => Size.Zero;

	// ── Transforms ──────────────────────────────────────────────────────────

	bool HasRenderTransform => _translationX != 0 || _translationY != 0 || _scaleX != 1 || _scaleY != 1 || _rotation != 0;

	/// <summary>Maps local coordinates to the parent's: frame offset, then translation, scale and rotation about the anchor.</summary>
	public SKMatrix LocalTransform
	{
		get
		{
			var m = SKMatrix.CreateTranslation((float)(_frame.X + _translationX), (float)(_frame.Y + _translationY));
			if (_scaleX == 1 && _scaleY == 1 && _rotation == 0)
				return m;
			var ax = (float)(_frame.Width * _anchorX);
			var ay = (float)(_frame.Height * _anchorY);
			m = m.PreConcat(SKMatrix.CreateTranslation(ax, ay));
			if (_rotation != 0)
				m = m.PreConcat(SKMatrix.CreateRotationDegrees((float)_rotation));
			if (_scaleX != 1 || _scaleY != 1)
				m = m.PreConcat(SKMatrix.CreateScale((float)_scaleX, (float)_scaleY));
			return m.PreConcat(SKMatrix.CreateTranslation(-ax, -ay));
		}
	}

	/// <summary>Maps a child's coordinates into its parent's, including the parent's <see cref="ChildrenOffset"/>.</summary>
	SKMatrix ToParentTransform()
	{
		var m = LocalTransform;
		if (Parent is { } parent && parent._childrenOffset != Point.Zero)
			m = SKMatrix.CreateTranslation((float)-parent._childrenOffset.X, (float)-parent._childrenOffset.Y).PreConcat(m);
		return m;
	}

	/// <summary>Maps local coordinates to the window's.</summary>
	public SKMatrix TransformToRoot()
	{
		var m = SKMatrix.Identity;
		for (var v = this; v is not null && v is not SkiaRoot; v = v.Parent)
			m = v.ToParentTransform().PreConcat(m);
		return m;
	}

	/// <summary>Converts a point in window coordinates to this node's coordinates.</summary>
	public Point FromRoot(Point point)
	{
		var p = new SKPoint((float)point.X, (float)point.Y);
		return TransformToRoot().TryInvert(out var inverse) ? inverse.MapPoint(p).ToPoint() : point;
	}

	/// <summary>Converts a point in this node's coordinates to window coordinates.</summary>
	public Point ToRoot(Point point) => TransformToRoot().MapPoint(new SKPoint((float)point.X, (float)point.Y)).ToPoint();

	/// <summary>This node's bounds in window coordinates (the bounding box, when transformed).</summary>
	public Rect BoundsInRoot()
	{
		var a = ToRoot(Point.Zero);
		var b = ToRoot(new Point(Width, Height));
		var c = ToRoot(new Point(Width, 0));
		var d = ToRoot(new Point(0, Height));
		var left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X));
		var top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
		var right = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X));
		var bottom = Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y));
		return new Rect(left, top, right - left, bottom - top);
	}

	// ── Rendering ───────────────────────────────────────────────────────────

	/// <summary>Children in drawing order: by ZIndex, then insertion order.</summary>
	protected IEnumerable<SkiaView> ChildrenInDrawOrder() => HasZIndex() ? _children.OrderBy(c => c._zIndex) : _children;

	bool HasZIndex()
	{
		foreach (var child in _children)
		{
			if (child._zIndex != 0)
				return true;
		}
		return false;
	}

	/// <summary>Records the node and its children as a picture at its own origin (a drag preview, a snapshot).</summary>
	public SKPicture RecordPicture()
	{
		using var recorder = new SKPictureRecorder();
		var canvas = recorder.BeginRecording(new SKRect(0, 0, (float)Math.Max(1, Width), (float)Math.Max(1, Height)));
		canvas.Translate(-(float)_frame.X, -(float)_frame.Y);
		Render(canvas);
		return recorder.EndRecording();
	}

	internal void Render(SKCanvas canvas) => Render(canvas, null);

	/// <summary>
	/// Draws the node and its children. With <paramref name="cull"/> (window units), nodes whose painted area (from
	/// the frame's paint pass) misses it are skipped: a partial frame draws only what intersects its damage.
	/// </summary>
	internal void Render(SKCanvas canvas, SKRect? cull)
	{
		if (!_isVisible || _opacity <= 0 || _frame.Width < 0 || _frame.Height < 0)
			return;
		if (cull is { } c && !SkiaDamage.Intersects(SubtreePaintRect, c))
			return;
		SkiaFrameStats.NodesDrawn++;

		var save = canvas.Save();
		canvas.Concat(LocalTransform);
		var picture = s_bypassPictures || !SkiaRenderDebug.PictureCache ? null : CachedPicture();
		if (picture is not null)
			canvas.DrawPicture(picture);
		else
			RenderContent(canvas, cull);
		canvas.RestoreToCount(save);
	}

	/// <summary>The node's drawing and its children's, in local coordinates (after <see cref="LocalTransform"/>).</summary>
	void RenderContent(SKCanvas canvas, SKRect? cull)
	{
		var save = canvas.Save();

		// A shadow, or partial opacity, applies to the node with its children: draw them into a layer. A node whose
		// opaque background covers everything it shows casts the shadow of that shape instead: a blurred shape is a
		// cheap analytic draw on the GPU, a drop shadow filter an offscreen layer blurred every frame.
		var shapeShadow = _shadow is not null && _clip is null && SkiaRenderDebug.ShapeShadows && HasOpaqueShadowShape;
		using var shadowFilter = _shadow is null || shapeShadow ? null : SkiaPaints.CreateShadowFilter(_shadow);
		if (shadowFilter is not null || _opacity < 1)
		{
			using var layerPaint = new SKPaint { ImageFilter = shadowFilter, Color = SKColors.Black.WithAlpha((byte)(Math.Min(1, _opacity) * 255)) };
			canvas.SaveLayer(layerPaint);
		}
		if (shapeShadow)
			DrawShapeShadow(canvas, _shadow!);

		if (_clip is not null)
		{
			using var path = SkiaPaints.ShapePath(_clip, Bounds);
			if (path is not null)
				canvas.ClipPath(path, antialias: true);
		}

		DrawBackground(canvas);
		OnDraw(canvas);

		if (_children.Count > 0)
		{
			var childSave = canvas.Save();
			ClipChildren(canvas);
			if (_childrenOffset != Point.Zero)
				canvas.Translate((float)-_childrenOffset.X, (float)-_childrenOffset.Y);
			// Descendants of a subtree the paint pass moved whole hold old painted areas: don't cull with them.
			var childCull = _descendantsStale ? null : cull;
			foreach (var child in ChildrenInDrawOrder())
				child.Render(canvas, childCull);
			canvas.RestoreToCount(childSave);
		}

		OnDrawOverlay(canvas);
		if (_root is { ShowFocusRings: true } root && root.FocusedView == this && DrawsDefaultFocusRing)
			Controls.SkiaControlChrome.DrawFocusRing(canvas, Bounds, FocusRingRadius);
		canvas.RestoreToCount(save);
	}

	// ── Picture cache ───────────────────────────────────────────────────────
	//
	// A subtree that hasn't changed for a couple of frames keeps what it draws as an SKPicture, and later frames replay
	// it: one call instead of the walk, the managed drawing code and a P/Invoke per draw. Scrolling then moves rows that
	// replay their pictures. It rests on the contract damage tracking already has: whatever changes what a node draws
	// calls Invalidate, which drops the pictures of the node and of every ancestor (they hold it inline or by reference).

	/// <summary>Frames a subtree must stay unchanged before it's recorded: a node that changes every frame never pays for recording.</summary>
	const int PromoteAfter = 2;

	SKPicture? _picture;
	int _cleanSince;
	bool _contentDirty = true;
	bool _cacheable;
	int _pictureGeneration;

	/// <summary>Set while drawing a frame that must not use the pictures (the damage verifier's reference frame).</summary>
	[ThreadStatic]
	static bool s_bypassPictures;

	/// <summary>Draws without the picture cache while <paramref name="draw"/> runs.</summary>
	internal static void WithoutPictures(Action draw)
	{
		var was = s_bypassPictures;
		s_bypassPictures = true;
		try
		{
			draw();
		}
		finally
		{
			s_bypassPictures = was;
		}
	}

	/// <summary>
	/// False for a node whose drawing can't be replayed later: one that draws a GPU texture valid for one frame (video,
	/// camera), or that changes without calling <see cref="Invalidate"/>. Its ancestors aren't cached either.
	/// </summary>
	protected internal virtual bool CachesPicture => true;

	/// <summary>What this node draws changed: drops its picture and every ancestor's.</summary>
	internal void MarkContentDirty()
	{
		// All the way up: an ancestor recorded while this node was hidden holds no copy of it, but its picture is still stale.
		for (var v = this; v is not null; v = v.Parent)
		{
			v._contentDirty = true;
			v._paintSubtreeDirty = true;
			v.DropPicture();
		}
	}

	/// <summary>Whether the node holds a recorded picture now (tests).</summary>
	internal bool HasCachedPicture => _picture is not null;

	void DropPicture()
	{
		_picture?.Dispose();
		_picture = null;
	}

	/// <summary>The picture to replay, recording it once the node has been clean long enough; null: draw directly.</summary>
	SKPicture? CachedPicture()
	{
		if (_root is not { } root)
			return null;
		var frame = root.FrameNumber;
		if (_pictureGeneration != root.PictureGeneration)
		{
			_pictureGeneration = root.PictureGeneration;
			DropPicture();
			_contentDirty = true;
		}
		if (_contentDirty)
		{
			_contentDirty = false;
			_cleanSince = frame;
			return null;
		}
		if (_picture is null && frame - _cleanSince >= PromoteAfter && _cacheable)
		{
			using var recorder = new SKPictureRecorder();
			// The whole subtree, wherever it reaches (shadows, overflowing children): the cull rect only bounds replay's
			// quick reject, and a cacheable subtree is on screen.
			var recording = recorder.BeginRecording(new SKRect(-1e6f, -1e6f, 1e6f, 1e6f));
			RenderContent(recording, null);
			_picture = recorder.EndRecording();
		}
		return _picture;
	}

	/// <summary>Clips the children before they draw. Clips to the bounds when <see cref="ClipsToBounds"/> is set.</summary>
	protected virtual void ClipChildren(SKCanvas canvas)
	{
		if (_clipsToBounds)
			canvas.ClipRect(Bounds.ToSKRect());
	}

	// ── Damage (dirty-region repaint) ───────────────────────────────────────

	/// <summary>
	/// What <see cref="ClipChildren"/> clips the children to, in local coordinates (null: nothing). Damage tracking
	/// uses it to bound where the children can paint, so an override of <see cref="ClipChildren"/> that clips
	/// differently overrides this too.
	/// </summary>
	protected virtual Rect? ChildClipBounds => _clipsToBounds ? Bounds : null;

	/// <summary>
	/// Where the node's own drawing (background, <see cref="OnDraw"/>, <see cref="OnDrawOverlay"/>) can reach, in
	/// local coordinates: the bounds plus a margin for focus rings and antialiasing. A node that draws further outside
	/// its bounds (a badge, a pull indicator, a glow) overrides it, or a partial frame would leave its old pixels behind.
	/// </summary>
	protected virtual Rect PaintBounds => Bounds.Inflate(PaintMargin, PaintMargin);

	/// <summary>The margin around the bounds every node is assumed to paint into (focus rings reach 4.5 units out in high contrast).</summary>
	public const double PaintMargin = 5;

	/// <summary>
	/// True for a node that samples what was drawn under it (a backdrop blur): when damage touches it, its whole area
	/// is repainted, since it must not read back the pixels it drew over last frame.
	/// </summary>
	protected virtual bool ReadsBackdrop => false;

	/// <summary>
	/// True for a node that paints the whole window with an opaque fill (the theme backdrop under a full-window modal
	/// page): the root then draws nothing under it.
	/// </summary>
	internal virtual bool CoversWindow => false;

	/// <summary>Window-unit area the node itself painted in the last frame (empty when hidden or not drawn yet).</summary>
	internal SKRect PaintRect;

	/// <summary>The union of <see cref="PaintRect"/> over this node and its descendants.</summary>
	internal SKRect SubtreePaintRect;

	/// <summary>Set by <see cref="Invalidate"/>: the next paint pass damages the old and new subtree areas.</summary>
	internal bool PaintDirty;

	/// <summary>
	/// The frame's paint pass: works out where this node and its descendants paint now (window units, after
	/// transforms, clips and shadow outsets), damages what changed, and returns the subtree's area.
	/// </summary>
	/// <param name="toWindow">Maps the parent's child coordinates (after its ChildrenOffset) to the window's.</param>
	/// <param name="clip">Where the clips of the ancestors let anything show.</param>
	/// <param name="shadowClip">With <paramref name="shadowOutset"/>: the clip outside the outermost ancestor casting a shadow.</param>
	/// <param name="shadowOutset">How far the shadows of ancestors spread this node's pixels.</param>
	internal SKRect UpdatePaint(SkiaDamage damage, SKMatrix toWindow, SKRect clip, SKRect shadowClip, float shadowOutset)
	{
		damage.NodeCount++;
		if (!_isVisible || _opacity <= 0 || _frame.Width < 0 || _frame.Height < 0)
		{
			// Draws nothing: no reason to keep its ancestors from being recorded (showing it again invalidates them).
			_cacheable = true;
			ClearPaint(damage);
			return SKRect.Empty;
		}

		var m = toWindow.PreConcat(LocalTransform);
		if (_shadow is not null)
		{
			var extent = SkiaDamage.ShadowExtent(_shadow);
			if (extent > 0)
			{
				if (shadowOutset <= 0)
					shadowClip = clip;
				shadowOutset += extent * SkiaDamage.MaxScale(m);
			}
		}
		if (_clip is not null)
		{
			using var path = SkiaPaints.ShapePath(_clip, Bounds);
			if (path is not null)
				clip = SkiaDamage.Intersect(clip, m.MapRect(path.Bounds));
		}

		var self = SkiaDamage.Clip(m.MapRect(PaintBounds.ToSKRect()), clip, shadowClip, shadowOutset);

		// A subtree unchanged inside since its last full pass moves (a row scrolling) as one box, its descendants
		// unvisited: when it's recorded (it draws as one picture) or when it's wholly clipped away (it isn't drawn).
		var moved = _paintSubtreeDirty || PaintDirty ? SKRect.Empty : SkiaDamage.Clip(m.MapRect(_localSubtreeBounds), clip, shadowClip, shadowOutset);
		if (!_paintSubtreeDirty && !PaintDirty && (_picture is not null || moved.IsEmpty))
		{
			if (moved != SubtreePaintRect || self != PaintRect)
			{
				damage.Add(SubtreePaintRect);
				damage.Add(moved);
			}
			_descendantsStale = true;
			_cacheable = !self.IsEmpty;
			PaintRect = self;
			SubtreePaintRect = moved;
			return moved;
		}

		// The old area first: the children's own changes inside it then add nothing. Descendants skipped while the
		// subtree was recorded hold old areas: this node's area covers wherever they were.
		if (PaintDirty || _descendantsStale)
			damage.Add(SubtreePaintRect);
		var stale = _descendantsStale;
		_descendantsStale = false;
		var subtree = self;
		var local = PaintBounds.ToSKRect();
		// Only a subtree wholly on screen is recorded: one with parts scrolled away (a ScrollView's content) would record
		// rows nobody sees. Its visible rows are recorded on their own.
		var cacheable = !self.IsEmpty && CachesPicture && !ReadsBackdrop;
		if (_children.Count > 0)
		{
			var childClip = ChildClipBounds is { } bounds ? SkiaDamage.Intersect(clip, m.MapRect(bounds.ToSKRect())) : clip;
			var childMatrix = _childrenOffset == Point.Zero ? m : m.PreConcat(SKMatrix.CreateTranslation((float)-_childrenOffset.X, (float)-_childrenOffset.Y));
			var children = SKRect.Empty;
			foreach (var child in _children)
			{
				subtree = SkiaDamage.Union(subtree, child.UpdatePaint(damage, childMatrix, childClip, shadowClip, shadowOutset));
				cacheable &= child._cacheable;
				if (child._isVisible && child._opacity > 0)
					children = SkiaDamage.Union(children, child.ExtentInParent());
			}
			if (ChildClipBounds is { } childBounds)
				children = SkiaDamage.Intersect(children, childBounds.ToSKRect());
			local = SkiaDamage.Union(local, children);
		}
		_cacheable = cacheable;
		_localSubtreeBounds = local;
		_paintSubtreeDirty = false;

		if (PaintDirty || stale)
		{
			damage.Trace?.Add($"{VirtualView?.ToString() ?? ToString()} {subtree}");
			damage.Add(subtree);
			PaintDirty = false;
		}
		else if (self != PaintRect)
		{
			damage.Add(PaintRect);
			damage.Add(self);
		}
		PaintRect = self;
		SubtreePaintRect = subtree;
		if (ReadsBackdrop && !self.IsEmpty)
			damage.AddBackdropReader(this);
		return subtree;
	}

	/// <summary>Where this node and its descendants can paint, in local coordinates, ignoring the ancestors' clips.</summary>
	SKRect _localSubtreeBounds;

	/// <summary>Set while the paint pass moves this subtree as a whole: the descendants' painted areas are old.</summary>
	bool _descendantsStale;

	/// <summary>Something in the subtree was invalidated since its last full paint pass (<see cref="_localSubtreeBounds"/> may be out of date).</summary>
	bool _paintSubtreeDirty = true;

	/// <summary><see cref="_localSubtreeBounds"/> in the parent's child coordinates: clipped, spread by the shadow, transformed.</summary>
	SKRect ExtentInParent()
	{
		var local = _localSubtreeBounds;
		if (_clip is not null)
		{
			using var path = SkiaPaints.ShapePath(_clip, Bounds);
			if (path is not null)
				local = SkiaDamage.Intersect(local, path.Bounds);
		}
		if (_shadow is not null && SkiaDamage.ShadowExtent(_shadow) is var extent and > 0)
			local.Inflate(extent, extent);
		return LocalTransform.MapRect(local);
	}

	/// <summary>The node (or an ancestor) is hidden: damage what it painted last and forget it.</summary>
	void ClearPaint(SkiaDamage damage)
	{
		PaintDirty = false;
		_descendantsStale = false;
		if (SubtreePaintRect.IsEmpty && PaintRect.IsEmpty)
			return;
		damage.Add(SubtreePaintRect);
		PaintRect = SubtreePaintRect = SKRect.Empty;
		foreach (var child in _children)
			child.ClearPaint(damage);
	}

	/// <summary>
	/// True when the node's opaque background covers everything it and its children show, so its shadow is the shadow
	/// of <see cref="DrawShadowShape"/>'s shape (as on Android, where a view's outline casts it). The default: an opaque
	/// solid background over the bounds, with the children clipped to them.
	/// </summary>
	protected virtual bool HasOpaqueShadowShape => _clipsToBounds && IsOpaque(_background);

	/// <summary>Fills the shape that casts the shadow with <paramref name="paint"/> (see <see cref="HasOpaqueShadowShape"/>).</summary>
	protected virtual void DrawShadowShape(SKCanvas canvas, SKPaint paint) => canvas.DrawRect(Bounds.ToSKRect(), paint);

	/// <summary>A solid paint with no transparency.</summary>
	protected static bool IsOpaque(Paint? paint) => paint is SolidPaint { Color: { } color } && color.Alpha >= 1;

	void DrawShapeShadow(SKCanvas canvas, IShadow shadow)
	{
		var color = (shadow.Paint.SolidColor() ?? Colors.Black).ToSK().WithOpacity(shadow.Opacity);
		if (color.Alpha == 0)
			return;
		var sigma = Math.Max(0, (float)shadow.Radius) / 2f;
		using var paint = new SKPaint { IsAntialias = true, Color = color };
		if (sigma > 0)
			paint.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, sigma);
		var save = canvas.Save();
		canvas.Translate((float)shadow.Offset.X, (float)shadow.Offset.Y);
		DrawShadowShape(canvas, paint);
		canvas.RestoreToCount(save);
	}

	/// <summary>Fills <see cref="Background"/> over the bounds. Controls with a shaped background override it.</summary>
	protected virtual void DrawBackground(SKCanvas canvas)
	{
		if (_background is null || _background.IsNullOrEmpty())
			return;
		using var paint = SkiaPaints.Fill(_background, Bounds);
		if (paint is not null)
			canvas.DrawRect(Bounds.ToSKRect(), paint);
	}

	/// <summary>Draws the node's own content in local coordinates, under its children.</summary>
	protected virtual void OnDraw(SKCanvas canvas)
	{
	}

	/// <summary>Draws over the children (scroll bars, focus rings).</summary>
	protected virtual void OnDrawOverlay(SKCanvas canvas)
	{
	}

	// ── Hit testing ─────────────────────────────────────────────────────────

	/// <summary>The deepest visible node under <paramref name="point"/> (local coordinates) that takes input, or null.</summary>
	public virtual SkiaView? HitTest(Point point)
	{
		if (!_isVisible || _opacity <= 0)
			return null;

		var inside = point.X >= 0 && point.Y >= 0 && point.X < _frame.Width && point.Y < _frame.Height;
		if (!inside && (_clipsToBounds || _clip is not null))
			return null;

		var target = new SKPoint((float)(point.X + _childrenOffset.X), (float)(point.Y + _childrenOffset.Y));
		foreach (var child in ChildrenInDrawOrder().Reverse())
		{
			var hit = child.LocalTransform.TryInvert(out var inverse) ? child.HitTest(inverse.MapPoint(target).ToPoint()) : null;
			if (hit is not null)
				return hit;
		}

		return inside && !InputTransparent && HitTestSelf(point) ? this : null;
	}

	/// <summary>Whether a point inside the bounds hits this node itself (not a child). Plain containers let it through.</summary>
	protected virtual bool HitTestSelf(Point point) => _background is not null && !_background.IsNullOrEmpty() || HandlesInput;

	/// <summary>True when the node reacts to the pointer (a control, or a view with gesture recognizers).</summary>
	public bool HandlesInput { get; set; }

	// ── Input routing (called by SkiaRoot) ──────────────────────────────────

	internal void RaisePointerPressed(SkiaPointerEventArgs e) { PointerPressed?.Invoke(this, e); if (!e.Handled) OnPointerPressed(e); }
	internal void RaisePointerMoved(SkiaPointerEventArgs e) { PointerMoved?.Invoke(this, e); if (!e.Handled) OnPointerMoved(e); }
	internal void RaisePointerReleased(SkiaPointerEventArgs e) { PointerReleased?.Invoke(this, e); if (!e.Handled) OnPointerReleased(e); }
	internal void RaisePointerCanceled(SkiaPointerEventArgs e) { PointerCanceled?.Invoke(this, e); OnPointerCanceled(e); }
	internal void RaisePointerEntered(SkiaPointerEventArgs e) { PointerEntered?.Invoke(this, e); OnPointerEntered(e); }
	internal void RaisePointerExited(SkiaPointerEventArgs e) { PointerExited?.Invoke(this, e); OnPointerExited(e); }
	internal void RaisePointerWheel(SkiaPointerEventArgs e) { PointerWheel?.Invoke(this, e); if (!e.Handled) OnPointerWheel(e); }
	internal void RaisePreviewPointerPressed(SkiaPointerEventArgs e) { OnPreviewPointerPressed(e); PreviewPointerPressed?.Invoke(this, e); }

	/// <summary>Asks this node, as the press's arbitrating ancestor, whether it takes the press over.</summary>
	internal bool RaiseInterceptPointerMoved(SkiaPointerEventArgs e)
	{
		var handled = e.Handled;
		e.Handled = false;
		InterceptPointerMoved?.Invoke(this, e);
		var takes = e.Handled;
		e.Handled = handled;
		return takes;
	}
	internal void RaiseKeyDown(SkiaKeyEventArgs e) { KeyDown?.Invoke(this, e); if (!e.Handled) OnKeyDown(e); }
	internal void RaiseKeyUp(SkiaKeyEventArgs e) { KeyUp?.Invoke(this, e); if (!e.Handled) OnKeyUp(e); }

	internal void RaiseFocusChanged(bool focused)
	{
		OnFocusChanged(focused);
		FocusChanged?.Invoke(this, focused);
		Invalidate();
	}

	protected virtual void OnPointerPressed(SkiaPointerEventArgs e) { }
	protected virtual void OnPointerMoved(SkiaPointerEventArgs e) { }
	protected virtual void OnPointerReleased(SkiaPointerEventArgs e) { }
	protected virtual void OnPointerCanceled(SkiaPointerEventArgs e) { }
	protected virtual void OnPointerEntered(SkiaPointerEventArgs e) { }
	protected virtual void OnPointerExited(SkiaPointerEventArgs e) { }
	protected virtual void OnPointerWheel(SkiaPointerEventArgs e) { }
	protected virtual void OnKeyDown(SkiaKeyEventArgs e) { }
	protected virtual void OnKeyUp(SkiaKeyEventArgs e) { }
	protected virtual void OnFocusChanged(bool focused) { }

	/// <summary>
	/// Called for each ancestor of the press target, outermost first, on every move of a held pointer. Return true
	/// to take the gesture over (a scroll view does once the drag passes the slop): the target gets
	/// PointerCanceled and later events come here.
	/// </summary>
	protected internal virtual bool OnInterceptPointerMoved(SkiaPointerEventArgs e) => false;

	/// <summary>Called for each ancestor of the press target, outermost first, before the press is delivered.</summary>
	protected internal virtual void OnPreviewPointerPressed(SkiaPointerEventArgs e) { }

	/// <summary>Text typed while this node has focus (after the input method has composed it).</summary>
	protected internal virtual void OnTextInput(string text) { }

	/// <summary>Input method composition (preedit) text, or empty when composition ends.</summary>
	protected internal virtual void OnCompositionChanged(string text, int cursor) { }

	/// <summary>True when the node edits text: the host shows the on-screen keyboard and routes the input method here.</summary>
	public virtual bool AcceptsTextInput => false;

	/// <summary>Where the caret is, in local coordinates, so the host can place the input method's candidate window.</summary>
	public virtual Rect? TextInputCaretBounds => null;

	public override string ToString() => $"SkiaView {AutomationId} {_frame}";
}

/// <summary>Accessibility information for the host bridge (VoiceOver, TalkBack, UIA, AT-SPI, ARIA).</summary>
public sealed class SkiaSemantics
{
	/// <summary>The app's name for the view (SemanticProperties.Description, AutomationProperties.Name): wins over the view's own text.</summary>
	public string? Description { get; set; }
	public string? Hint { get; set; }
	public SkiaSemanticRole Role { get; set; }
	public int HeadingLevel { get; set; }
	/// <summary>Removes the view and everything in it (AutomationProperties.ExcludedWithChildren).</summary>
	public bool IsExcluded { get; set; }
	/// <summary>Removes the view but keeps its children (AutomationProperties.IsInAccessibleTree = false).</summary>
	public bool IsHidden { get; set; }
	/// <summary>The view whose text names this one (AutomationProperties.LabeledBy), looked up when the tree is read.</summary>
	public Func<SkiaView?>? LabeledBy { get; set; }
	/// <summary>The view has a context menu (FlyoutBase.ContextFlyout): bridges offer "show menu".</summary>
	public bool HasContextMenu { get; set; }
	/// <summary>The context menu's entries, offered as custom actions too (each runs its menu item).</summary>
	public IReadOnlyList<(string Label, Action Invoke)> ContextActions { get; set; } = [];
	/// <summary>A role the app asked for (<see cref="SkiaSemanticProperties.RoleProperty"/>), winning over the control's own.</summary>
	public SkiaSemanticRole? RoleOverride { get; set; }
	/// <summary>Updates are spoken (a live region): polite waits for the screen reader to finish, assertive interrupts.</summary>
	public SkiaLiveSetting LiveSetting { get; set; }
	/// <summary>A landmark the view marks (navigation, main content, search), for landmark navigation.</summary>
	public SkiaLandmark Landmark { get; set; }
	/// <summary>Expanded / collapsed as the app reports it (<see cref="SkiaSemanticProperties.IsExpandedProperty"/>), winning over the control's own.</summary>
	public bool? Expanded { get; set; }
	/// <summary>A required field (<see cref="SkiaSemanticProperties.IsRequiredProperty"/>).</summary>
	public bool IsRequired { get; set; }
	/// <summary>An invalid value's error text (<see cref="SkiaSemanticProperties.ErrorTextProperty"/>); null while valid.</summary>
	public string? ErrorText { get; set; }
	/// <summary>
	/// The view has a primary single-tap gesture (TapGestureRecognizer): with no role of its own it reads as a button,
	/// merging the texts inside it, and takes keyboard focus (Enter and Space tap it). Set by the gesture manager.
	/// </summary>
	public bool ActivatesOnTap { get; set; }
	/// <summary>Runs the view's tap gesture (keyboard activation, a screen reader's press); set with <see cref="ActivatesOnTap"/>.</summary>
	public Func<bool>? Tap { get; set; }
}

public enum SkiaSemanticRole
{
	None,
	Text,
	Button,
	TextField,
	CheckBox,
	Switch,
	Slider,
	ProgressBar,
	Image,
	Header,
	Link,
	List,
	Tab,
	RadioButton,
	/// <summary>A described container (a Border or layout with a Description).</summary>
	Group,
	/// <summary>A scroll container; only emitted by <c>SkiaAccessibility.Collect(root, includeScrollContainers: true)</c>.</summary>
	ScrollView,
	/// <summary>A control that steps a value up and down (Stepper).</summary>
	Stepper,
	/// <summary>The drawn menu bar; its titles are <see cref="MenuItem"/> items.</summary>
	MenuBar,
	/// <summary>A menu bar title or an entry of a drawn menu.</summary>
	MenuItem,
	/// <summary>A dialog (an alert, an action sheet, a prompt): modal while it is up.</summary>
	Dialog,
	/// <summary>A dialog that needs a response (reserved: dialogs read as <see cref="Dialog"/>).</summary>
	Alert,
	/// <summary>An item of a <see cref="List"/> (CollectionView, CarouselView).</summary>
	ListItem,
	/// <summary>Items in rows and columns (a CollectionView grid layout, a calendar month).</summary>
	Grid,
	/// <summary>An item of a <see cref="Grid"/>.</summary>
	Cell,
	/// <summary>A field that opens a list or a popup to choose from (Picker, DatePicker, TimePicker).</summary>
	ComboBox,
	/// <summary>A drawn menu (a context menu, a menu bar menu); its entries are <see cref="MenuItem"/> items.</summary>
	Menu,
	/// <summary>A row of tabs; its items are <see cref="Tab"/> items.</summary>
	TabList,
	/// <summary>A bar of commands (the navigation bar).</summary>
	Toolbar,
	/// <summary>A set of radio buttons (a layout with RadioButtonGroup.GroupName).</summary>
	RadioGroup,
}

/// <summary>How a live region's updates are spoken.</summary>
public enum SkiaLiveSetting
{
	Off,
	/// <summary>After the screen reader finishes what it is saying.</summary>
	Polite,
	/// <summary>At once, interrupting.</summary>
	Assertive,
}

/// <summary>A region of the window screen readers can jump between.</summary>
public enum SkiaLandmark
{
	None,
	/// <summary>Navigation (a tab bar, a flyout, a side menu).</summary>
	Navigation,
	/// <summary>The page's main content.</summary>
	Main,
	/// <summary>A search field or area.</summary>
	Search,
	/// <summary>The top bar of the window or page.</summary>
	Banner,
	/// <summary>Supporting content beside the main content.</summary>
	Complementary,
	/// <summary>Information at the end of the page (a footer).</summary>
	ContentInfo,
	/// <summary>A named region of its own.</summary>
	Region,
}

public enum SkiaCursor
{
	Default,
	Arrow,
	Hand,
	IBeam,
	Move,
	ResizeHorizontal,
	ResizeVertical,
	NotAllowed,
}

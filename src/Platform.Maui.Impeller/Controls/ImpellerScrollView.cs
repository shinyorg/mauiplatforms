using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Impeller.Controls;

/// <summary>
/// Scrolls its content: mouse wheel and trackpad, touch drag with momentum, draggable overlay scroll bars, and
/// animated <see cref="ScrollTo"/>. Nested scroll views pass the wheel on once they can't scroll further.
/// </summary>
/// <remarks>
/// Overscroll (<see cref="ImpellerOverscrollStyle"/>, <see cref="Bounces"/>): a touch drag or a trackpad scroll pulls the
/// content past an edge against a resistance and a fling carries past it, then a spring brings it back. While it is
/// past an edge, <see cref="ScrollOffset"/> (where the content is drawn) is outside [0, max], but
/// <see cref="Scrolled"/> reports the offset clamped to the range, so MAUI's ScrollX / ScrollY and the Scrolled events
/// never go negative or past the end (as on Android and Windows; UIKit's negative offsets during a bounce aren't passed
/// on).
/// </remarks>
public class ImpellerScrollView : ImpellerView
{
	public override bool HandlesPointerNatively => true;

	const double DragSlop = 8;
	const double BarThickness = 6;
	const double BarMargin = 2;

	ScrollOrientation _orientation = ScrollOrientation.Vertical;
	ScrollBarVisibility _horizontalBar = ScrollBarVisibility.Default;
	ScrollBarVisibility _verticalBar = ScrollBarVisibility.Default;
	Point _pressStart;
	Point _offsetAtPress;
	bool _dragging;
	(Point Position, TimeSpan Time)[] _samples = [];
	Vector2 _velocity;
	// The fling and overscroll spring animation runs (Animate).
	bool _flinging;
	TimeSpan _lastFrame;
	// The offset last reported by Scrolled: always inside the range.
	Point _reported;
	// A precise wheel scroll past an edge without phases (web, Windows, Linux) springs back once its deltas stop.
	bool _wheelHold;
	// The system's momentum already bounced at the edge: the rest of it is spent.
	bool _momentumSpent;
	TimeSpan _lastWheel = TimeSpan.MinValue;
	static readonly TimeSpan WheelIdle = TimeSpan.FromMilliseconds(120);
	// The overscroll past the edge is a trackpad's (its tighter limit, ImpellerOverscrollStyle.ForWheel), until it settles.
	bool _wheelPulling;
	ImpellerOverscrollStyle? _wheelSource;
	ImpellerOverscrollStyle? _wheelStyle;
	// A host without phases: the last precise deltas, how many shrank in a row, and whether they are the momentum.
	double _lastWheelDx;
	double _lastWheelDy;
	int _wheelDecays;
	bool _wheelCoasting;
	// Shrinking deltas this many times in a row are the system's momentum, not the fingers.
	const int CoastingDecays = 3;
	(Point From, Point To, TimeSpan Start, TimeSpan Duration)? _animation;
	TimeSpan _barsShownAt = TimeSpan.FromDays(-1);
	bool _barsFading;
	// The bars' opacity as of the last animation frame: drawing uses it, so a frame draws the same however often it's rendered.
	double _barOpacity;
	bool? _draggingVerticalBar;
	double _barGrab;

	public ImpellerScrollView()
	{
		ClipsToBounds = true;
	}

	/// <summary>
	/// Raised when the scroll position changes, with the new offsets, clamped to the scroll range: an overscroll (the
	/// content pulled past an edge) reports the edge.
	/// </summary>
	public event EventHandler<Point>? Scrolled;

	/// <summary>
	/// False keeps the content at its edges: no rubber band past them, no bounce. True (the default) overscrolls as the
	/// theme's <see cref="ImpellerControlStyle.Overscroll"/> says (the platform's behavior unless the app changed it).
	/// </summary>
	public bool Bounces { get; set; } = true;

	/// <summary>The overscroll in effect, or null when this view doesn't overscroll.</summary>
	ImpellerOverscrollStyle? Overscroll
	{
		get
		{
			if (!Bounces)
				return null;
			var style = ImpellerTheme.Current.Controls.EffectiveOverscroll;
			if (!style.Enabled)
				return null;
			if (!_wheelPulling)
				return style;
			if (!ReferenceEquals(style, _wheelSource))
			{
				_wheelSource = style;
				_wheelStyle = style.ForWheel();
			}
			return _wheelStyle;
		}
	}

	/// <summary>The overscroll of an axis: null when it doesn't scroll, its content fits or overscroll is off.</summary>
	ImpellerOverscrollStyle? OverscrollX => ScrollsHorizontally && MaxX > 0 ? Overscroll : null;
	ImpellerOverscrollStyle? OverscrollY => ScrollsVertically && MaxY > 0 ? Overscroll : null;

	/// <summary>True while the content is past an edge (pulled, or springing back).</summary>
	public bool IsOverscrolled
	{
		get
		{
			var offset = ChildrenOffset;
			return offset.X < 0 || offset.Y < 0 || offset.X > MaxX || offset.Y > MaxY;
		}
	}

	/// <summary>Raised when a scroll started by <see cref="ScrollTo"/> has finished.</summary>
	public event EventHandler? ScrollFinished;

	public ScrollOrientation Orientation { get => _orientation; set { _orientation = value; Clamp(); } }
	public ScrollBarVisibility HorizontalScrollBarVisibility { get => _horizontalBar; set => Set(ref _horizontalBar, value); }
	public ScrollBarVisibility VerticalScrollBarVisibility { get => _verticalBar; set => Set(ref _verticalBar, value); }

	protected bool ScrollsHorizontally => _orientation is ScrollOrientation.Horizontal or ScrollOrientation.Both;
	protected bool ScrollsVertically => _orientation is ScrollOrientation.Vertical or ScrollOrientation.Both;

	/// <summary>Where the content is drawn: outside [0, max] while it is overscrolled (<see cref="Scrolled"/> reports it clamped).</summary>
	public Point ScrollOffset => ChildrenOffset;

	/// <summary>The extent of the content: the far edges of the children. A virtualizing subclass reports its own.</summary>
	public virtual Size ContentSize
	{
		get
		{
			double right = 0, bottom = 0;
			foreach (var child in Children)
			{
				right = Math.Max(right, child.Frame.Right);
				bottom = Math.Max(bottom, child.Frame.Bottom);
			}
			return new Size(right + ContentInset.Right, bottom + ContentInset.Bottom);
		}
	}

	/// <summary>
	/// Room around the content inside the scrolled area (the safe area of a ScrollView under a system bar): the content
	/// starts clear of the bar and scrolls under it. The handler places the content past the leading insets; the
	/// trailing ones extend <see cref="ContentSize"/>.
	/// </summary>
	public Thickness ContentInset { get; set; }

	/// <summary>
	/// Clips the content to the area inside <see cref="ContentInset"/>, so it doesn't scroll under the bar: an Android
	/// ScrollView's safe-area padding (clipToPadding) rather than iOS's content inset.
	/// </summary>
	public bool ClipsToContentInset { get; set; }

	Rect InsetBounds => ImpellerSafeArea.Inner(Bounds.Size, ContentInset);

	protected override void ClipChildren(ImpellerCanvas canvas)
	{
		if (ClipsToContentInset && ContentInset != default)
			canvas.ClipRect(InsetBounds.ToRenderRect());
		else
			base.ClipChildren(canvas);
	}

	protected override Rect? ChildClipBounds => ClipsToContentInset && ContentInset != default ? InsetBounds : base.ChildClipBounds;

	protected double MaxX => ScrollsHorizontally ? Math.Max(0, ContentSize.Width - Width) : 0;
	protected double MaxY => ScrollsVertically ? Math.Max(0, ContentSize.Height - Height) : 0;

	/// <summary>Re-clamps the offset after the content or viewport changed size (an overscroll being dragged or animated stays).</summary>
	public void Clamp() => SetOffset(ChildrenOffset, overscroll: _dragging || _flinging);

	/// <summary>
	/// Scrolls at once so a rectangle in window coordinates lies inside the viewport, <paramref name="margin"/> from its
	/// edges (the top-left edge wins when it doesn't fit). Used to keep the focused text field above the on-screen keyboard.
	/// </summary>
	public void RevealRootRect(Rect rectInRoot, double margin)
	{
		var topLeft = FromRoot(rectInRoot.Location);
		var bottomRight = FromRoot(new Point(rectInRoot.Right, rectInRoot.Bottom));
		var offset = ChildrenOffset;
		double Delta(double start, double end, double viewport)
		{
			if (end + margin > viewport)
				return Math.Min(end + margin - viewport, start - margin);
			return start - margin < 0 ? start - margin : 0;
		}
		var dx = ScrollsHorizontally ? Delta(topLeft.X, bottomRight.X, Width) : 0;
		var dy = ScrollsVertically ? Delta(topLeft.Y, bottomRight.Y, Height) : 0;
		if (dx == 0 && dy == 0)
			return;
		_flinging = false;
		_animation = null;
		SetOffset(new Point(offset.X + dx, offset.Y + dy));
	}

	protected internal override ImpellerSemanticScroll SemanticScroll
	{
		get
		{
			var offset = ChildrenOffset;
			var horizontal = !ScrollsVertically && ScrollsHorizontally;
			var position = horizontal ? offset.X : offset.Y;
			var max = horizontal ? MaxX : MaxY;
			var scroll = ImpellerSemanticScroll.Container | (horizontal ? ImpellerSemanticScroll.Horizontal : ImpellerSemanticScroll.None);
			if (position < max - 0.5)
				scroll |= ImpellerSemanticScroll.Forward;
			if (position > 0.5)
				scroll |= ImpellerSemanticScroll.Backward;
			return scroll;
		}
	}

	/// <summary>A screen reader's page scroll: most of a viewport, so the last visible line stays in view.</summary>
	protected internal override bool SemanticScrollPage(bool forward)
	{
		var horizontal = !ScrollsVertically && ScrollsHorizontally;
		var page = (horizontal ? Width : Height) * 0.8 * (forward ? 1 : -1);
		var before = ChildrenOffset;
		ScrollTo(before.X + (horizontal ? page : 0), before.Y + (horizontal ? 0 : page), animated: false);
		return ChildrenOffset != before;
	}


	/// <summary>"Page 2 of 5" style position for assistive technology after a page scroll (1-based page, page count).</summary>
	public (int Page, int Pages) PagePosition
	{
		get
		{
			var vertical = MaxY > 0;
			var viewport = vertical ? Height : Width;
			var content = vertical ? ContentSize.Height : ContentSize.Width;
			var offset = vertical ? ChildrenOffset.Y : ChildrenOffset.X;
			if (viewport <= 0)
				return (1, 1);
			var pages = Math.Max(1, (int)Math.Ceiling(content / viewport));
			var page = Math.Clamp((int)Math.Round(offset / viewport) + 1, 1, pages);
			return (page, pages);
		}
	}

	Point Clamped(Point offset) => new(Math.Clamp(offset.X, 0, MaxX), Math.Clamp(offset.Y, 0, MaxY));

	/// <summary>
	/// Moves the content. Past an edge only with <paramref name="overscroll"/> (on an axis that overscrolls); otherwise
	/// clamped. <see cref="Scrolled"/> follows the clamped offset.
	/// </summary>
	void SetOffset(Point offset, bool overscroll = false)
	{
		var clamped = Clamped(offset);
		var visible = overscroll
			? new Point(OverscrollX is null ? clamped.X : offset.X, OverscrollY is null ? clamped.Y : offset.Y)
			: clamped;
		if (visible != ChildrenOffset)
		{
			ChildrenOffset = visible;
			ShowBars();
		}
		if (clamped == _reported)
			return;
		_reported = clamped;
		Scrolled?.Invoke(this, clamped);
	}

	/// <summary>The scroll position as reported by <see cref="Scrolled"/>: inside the range.</summary>
	internal Point ReportedOffset => _reported;

	/// <summary>
	/// The content above (or before) the viewport grew or shrank by a distance: moves the offset with it, so what shows
	/// stays where it is. A drag, fling or animated scroll under way carries on from there.
	/// </summary>
	private protected void ShiftContent(double dx, double dy)
	{
		_offsetAtPress = new Point(_offsetAtPress.X + dx, _offsetAtPress.Y + dy);
		if (_animation is { } a)
			_animation = a with { From = new Point(a.From.X + dx, a.From.Y + dy), To = new Point(a.To.X + dx, a.To.Y + dy) };
		var offset = ChildrenOffset;
		SetOffset(new Point(offset.X + dx, offset.Y + dy), overscroll: _dragging || _flinging);
	}

	/// <summary>The raw (unresisted) offset of a visible one: where a drag would have put the content without resistance.</summary>
	Point RawOffset(Point visible) => new(
		ImpellerOverscroll.ToRaw(visible.X, MaxX, Width, OverscrollX),
		ImpellerOverscroll.ToRaw(visible.Y, MaxY, Height, OverscrollY));

	/// <summary>The visible offset of a raw one: past an edge resisted.</summary>
	Point VisibleOffset(Point raw) => new(
		ImpellerOverscroll.ToVisible(raw.X, MaxX, Width, OverscrollX),
		ImpellerOverscroll.ToVisible(raw.Y, MaxY, Height, OverscrollY));

	protected override void OnSizeChanged()
	{
		base.OnSizeChanged();
		Clamp();
	}

	/// <summary>Scrolls to an offset, animated or at once; <see cref="ScrollFinished"/> follows.</summary>
	public void ScrollTo(double x, double y, bool animated)
	{
		_flinging = false;
		_wheelHold = false;
		_wheelPulling = false;
		var target = new Point(Math.Clamp(x, 0, MaxX), Math.Clamp(y, 0, MaxY));
		if (!animated || Root is null || ImpellerAccessibilitySettings.ReduceMotion)
		{
			_animation = null;
			SetOffset(target);
			ScrollFinished?.Invoke(this, EventArgs.Empty);
			return;
		}
		_animation = (ChildrenOffset, target, TimeSpan.MinValue, TimeSpan.FromMilliseconds(250));
		RequestAnimationFrame(AnimateScroll);
	}

	void AnimateScroll(TimeSpan now)
	{
		if (_animation is not { } a)
			return;
		if (a.Start == TimeSpan.MinValue)
			_animation = a = a with { Start = now };
		var t = Math.Clamp((now - a.Start).TotalMilliseconds / a.Duration.TotalMilliseconds, 0, 1);
		var eased = 1 - Math.Pow(1 - t, 3);
		// From an overscrolled offset (a carousel snapping after a pull past its first page) the way back is drawn too.
		SetOffset(new Point(a.From.X + (a.To.X - a.From.X) * eased, a.From.Y + (a.To.Y - a.From.Y) * eased), overscroll: true);
		if (t < 1)
		{
			RequestAnimationFrame(AnimateScroll);
			return;
		}
		_animation = null;
		ScrollFinished?.Invoke(this, EventArgs.Empty);
	}

	// ── Wheel ───────────────────────────────────────────────────────────────

	protected override void OnPointerWheel(ImpellerPointerEventArgs e)
	{
		var dx = e.WheelDelta.X;
		var dy = e.WheelDelta.Y;
		// A horizontal-only scroller takes the vertical wheel too.
		if (!ScrollsVertically && ScrollsHorizontally && dx == 0)
			(dx, dy) = (dy, 0);
		if (e.Modifiers.HasFlag(ImpellerKeyModifiers.Shift) && ScrollsHorizontally && dx == 0)
			(dx, dy) = (dy, 0);

		dx = ScrollsHorizontally ? dx : 0;
		dy = ScrollsVertically ? dy : 0;
		if (e.WheelPrecise && Overscroll is { PreciseWheel: true } && (MaxX > 0 || MaxY > 0))
		{
			e.Handled = OnPreciseWheel(dx, dy, e.WheelPhase);
			return;
		}

		var before = ChildrenOffset;
		_animation = null;
		_flinging = false;
		_wheelHold = false;
		SetOffset(new Point(before.X + dx, before.Y + dy));
		// Handled only when it moved: otherwise an outer scroll view gets the wheel.
		e.Handled = ChildrenOffset != before;
	}

	/// <summary>
	/// A trackpad scroll (pixel deltas): past an edge it pulls the content against the resistance (a trackpad's, which
	/// stretches far less than a finger's on a screen), and the content springs back when the fingers lift
	/// (<see cref="ImpellerWheelPhase.Ended"/>) or, without phases, once the deltas stop or start to coast. The system's
	/// momentum reaching an edge bounces, a little. Returns whether this view used the deltas.
	/// </summary>
	bool OnPreciseWheel(double dx, double dy, ImpellerWheelPhase phase)
	{
		var now = CurrentTime();
		var sinceLast = _lastWheel == TimeSpan.MinValue ? 0 : (now - _lastWheel).TotalSeconds;
		_lastWheel = now;
		var before = ChildrenOffset;
		var coasting = phase == ImpellerWheelPhase.Momentum || (phase == ImpellerWheelPhase.None && Coasting(dx, dy, sinceLast));
		if (!coasting)
			_momentumSpent = false;
		if (phase == ImpellerWheelPhase.Ended)
		{
			_wheelHold = false;
			if (IsOverscrolled)
				StartMotion(Vector2.Zero);
			return IsOverscrolled;
		}
		if (coasting)
			return OnWheelMomentum(before, dx, dy, sinceLast);

		// Fingers on the trackpad (or a host without phases): at an edge an outer scroll view that can still move takes
		// the deltas, as a mouse wheel's.
		var moved = new Point(before.X + dx, before.Y + dy);
		if (!IsOverscrolled && Clamped(moved) == before && OuterScrollCanTake(dx, dy))
			return false;
		_animation = null;
		_flinging = false;
		_wheelPulling = true;
		var raw = RawOffset(before);
		SetOffset(VisibleOffset(new Point(raw.X + dx, raw.Y + dy)), overscroll: true);
		// Without phases nothing says the fingers lifted: spring back once the deltas stop.
		if (phase == ImpellerWheelPhase.None && IsOverscrolled)
		{
			_wheelHold = true;
			StartMotion(Vector2.Zero);
		}
		return ChildrenOffset != before || IsOverscrolled;
	}

	/// <summary>
	/// Whether the deltas of a host without phases (a browser) are the system's momentum: nothing says the fingers
	/// lifted, but momentum shrinks event after event while fingers rarely do. A pause, a reversal or a fresh push ends it.
	/// </summary>
	bool Coasting(double dx, double dy, double sinceLast)
	{
		var (px, py) = (_lastWheelDx, _lastWheelDy);
		(_lastWheelDx, _lastWheelDy) = (dx, dy);
		var magnitude = Math.Sqrt(dx * dx + dy * dy);
		var previous = Math.Sqrt(px * px + py * py);
		// Coalesced events make momentum uneven: once coasting, only a pause or a reversal ends it.
		var newStroke = sinceLast <= 0 || sinceLast * 1000 > WheelIdle.TotalMilliseconds
			|| dx * px + dy * py < 0
			|| (!_wheelCoasting && magnitude > previous * 1.5 + 1);
		if (newStroke)
		{
			_wheelDecays = 0;
			_wheelCoasting = false;
			return false;
		}
		if (_wheelCoasting)
			return true;
		_wheelDecays = magnitude < previous ? _wheelDecays + 1 : 0;
		_wheelCoasting = _wheelDecays >= CoastingDecays;
		return _wheelCoasting;
	}

	/// <summary>The system's momentum after the fingers lifted: reaching an edge it bounces with its speed.</summary>
	bool OnWheelMomentum(Point before, double dx, double dy, double sinceLast)
	{
		_wheelPulling = true;
		// The momentum of a scroll that was pulled past the edge, or that is bouncing, is spent on the bounce (all of
		// it: once the spring has settled, the rest mustn't bounce again). A host without phases held the pull until
		// the deltas stopped: the momentum lets it go now.
		if (_momentumSpent || IsOverscrolled || _flinging)
		{
			_momentumSpent = true;
			_wheelHold = false;
			return true;
		}
		var target = new Point(before.X + dx, before.Y + dy);
		SetOffset(target);
		if (target == Clamped(target))
			return ChildrenOffset != before;
		// The deltas come about once a frame: their speed is the bounce's.
		var dt = Math.Clamp(sinceLast, 1.0 / 240, 1.0 / 30);
		_momentumSpent = true;
		StartMotion(new Vector2(dx / dt, dy / dt));
		return true;
	}

	/// <summary>Whether a scroll view around this one could scroll by the content delta (dx, dy).</summary>
	bool OuterScrollCanTake(double dx, double dy)
	{
		for (var v = Parent; v is not null; v = v.Parent)
		{
			if (v is ImpellerScrollView outer && outer.CanScrollToward(-dx, -dy))
				return true;
		}
		return false;
	}

	// ── Drag (touch and pen) ────────────────────────────────────────────────

	/// <summary>Mouse drags scroll too (a carousel), not only touch and pen.</summary>
	public bool AllowsMouseDrag { get; set; }

	bool Drags(ImpellerPointerEventArgs e) => e.Device != ImpellerPointerDevice.Mouse || AllowsMouseDrag;

	/// <summary>A fling still moving at least this fast (units per second) is caught by a touch, which is then the scroll view's alone.</summary>
	const double CatchSpeed = 50;

	protected internal override void OnPreviewPointerPressed(ImpellerPointerEventArgs e)
	{
		if (!Drags(e))
			return;
		var gliding = _flinging && !IsOverscrolled && Math.Abs(_velocity.X) + Math.Abs(_velocity.Y) > CatchSpeed;
		BeginDrag(e);
		if (!gliding)
			return;
		// The touch that stops a glide is this view's (as on iOS and Android): it drags from here, and what's under the
		// finger gets no tap and no long press from it (a finger resting after stopping a flick opened a context menu).
		_dragging = true;
		StartDrag(e);
		e.Handled = true;
	}

	protected internal override bool OnInterceptPointerMoved(ImpellerPointerEventArgs e)
	{
		if (!Drags(e) || _dragging)
			return false;
		var dx = e.WindowPosition.X - _pressStart.X;
		var dy = e.WindowPosition.Y - _pressStart.Y;
		var wants = (ScrollsVertically && MaxY > 0 && Math.Abs(dy) > DragSlop && Math.Abs(dy) >= Math.Abs(dx))
			|| (ScrollsHorizontally && MaxX > 0 && Math.Abs(dx) > DragSlop && Math.Abs(dx) >= Math.Abs(dy));
		// Nested scrolling on touch: take the drag only if this view can move that way, and a scroll view under the
		// finger inside this one can't (it keeps its own drag; at its edge the drag goes to whoever can use it, such
		// as a RefreshView's pull or this view). A drag toward an edge this view is at overscrolls it, unless a scroll
		// view inside can overscroll instead (the innermost bounces, as on UIKit) or a RefreshView around it pulls.
		if (wants && InnerScrollCanTake(dx, dy))
			wants = false;
		else if (wants && !CanScrollToward(dx, dy))
			wants = CanOverscrollToward(dx, dy) && !InnerScrollCanOverscroll(dx, dy) && !RefreshPulls(dx, dy);
		_dragging = wants;
		if (wants)
			StartDrag(e);
		return wants;
	}

	/// <summary>Whether a drag by (dx, dy) would pull this view past an edge, along its main axis.</summary>
	bool CanOverscrollToward(double dx, double dy)
		=> Math.Abs(dy) >= Math.Abs(dx) ? OverscrollY is not null : OverscrollX is not null;

	bool InnerScrollCanOverscroll(double dx, double dy)
	{
		for (var v = HitTest(FromRoot(_pressStart)); v is not null && v != this; v = v.Parent)
		{
			if (v is ImpellerScrollView inner && inner.CanOverscrollToward(dx, dy))
				return true;
		}
		return false;
	}

	/// <summary>A downward drag at the top that a RefreshView around this view takes for its pull.</summary>
	bool RefreshPulls(double dx, double dy)
		=> dy > 0 && Math.Abs(dy) >= Math.Abs(dx) && ChildrenOffset.Y <= 0.5 && InsidePullingRefreshView();

	/// <summary>A RefreshView around this view would take a pull down at the top.</summary>
	bool InsidePullingRefreshView()
	{
		for (var v = Parent; v is not null; v = v.Parent)
		{
			if (v is Handlers.ImpellerRefreshView { AcceptsPull: true })
				return true;
		}
		return false;
	}

	/// <summary>Whether a drag by (dx, dy) (finger movement) would move the content, along its main axis.</summary>
	bool CanScrollToward(double dx, double dy)
	{
		if (Math.Abs(dy) >= Math.Abs(dx))
			return ScrollsVertically && (dy < 0 ? ChildrenOffset.Y < MaxY - 0.5 : ChildrenOffset.Y > 0.5);
		return ScrollsHorizontally && (dx < 0 ? ChildrenOffset.X < MaxX - 0.5 : ChildrenOffset.X > 0.5);
	}

	bool InnerScrollCanTake(double dx, double dy)
	{
		for (var v = HitTest(FromRoot(_pressStart)); v is not null && v != this; v = v.Parent)
		{
			if (v is ImpellerScrollView inner && inner.CanScrollToward(dx, dy))
				return true;
		}
		return false;
	}

	void BeginDrag(ImpellerPointerEventArgs e)
	{
		_pressStart = e.WindowPosition;
		_offsetAtPress = RawOffset(ChildrenOffset);
		// A press stops a fling, but a bounce keeps springing back unless the press turns into a drag (a tap on an item
		// while the list bounces mustn't leave it hanging past the edge).
		if (!IsOverscrolled)
		{
			_flinging = false;
			_animation = null;
			_wheelPulling = false;
		}
		_wheelHold = false;
		_samples = [(e.WindowPosition, CurrentTime())];
	}

	/// <summary>The press became this view's drag: catch a bounce where it is (the content doesn't jump to the finger).</summary>
	void StartDrag(ImpellerPointerEventArgs e)
	{
		if (_flinging || _animation is not null)
		{
			var raw = RawOffset(ChildrenOffset);
			_offsetAtPress = new Point(raw.X + (e.WindowPosition.X - _pressStart.X), raw.Y + (e.WindowPosition.Y - _pressStart.Y));
		}
		_flinging = false;
		_animation = null;
	}

	protected override void OnPointerPressed(ImpellerPointerEventArgs e)
	{
		// The scroll bars take mouse drags.
		var bar = BarAt(e.Position);
		if (bar is not null && e.Device == ImpellerPointerDevice.Mouse)
		{
			_draggingVerticalBar = bar;
			var thumb = bar.Value ? VerticalThumb() : HorizontalThumb();
			_barGrab = bar.Value ? e.Position.Y - thumb.Top : e.Position.X - thumb.Left;
			e.Handled = true;
			return;
		}
		if (Drags(e) && (MaxX > 0 || MaxY > 0))
		{
			BeginDrag(e);
			_dragging = true;
			StartDrag(e);
			e.Handled = true;
		}
	}

	protected override void OnPointerMoved(ImpellerPointerEventArgs e)
	{
		if (_draggingVerticalBar is { } vertical)
		{
			if (vertical)
			{
				var track = Height - 2 * BarMargin - VerticalThumb().Height;
				var fraction = track <= 0 ? 0 : (e.Position.Y - _barGrab - BarMargin) / track;
				SetOffset(new Point(ChildrenOffset.X, fraction * MaxY));
			}
			else
			{
				var track = Width - 2 * BarMargin - HorizontalThumb().Width;
				var fraction = track <= 0 ? 0 : (e.Position.X - _barGrab - BarMargin) / track;
				SetOffset(new Point(fraction * MaxX, ChildrenOffset.Y));
			}
			return;
		}

		if (!_dragging)
		{
			if (e.Buttons == ImpellerPointerButtons.None)
				UpdateBarHover(e.Position);
			return;
		}
		var dx = e.WindowPosition.X - _pressStart.X;
		var dy = e.WindowPosition.Y - _pressStart.Y;
		var raw = new Point(_offsetAtPress.X - (ScrollsHorizontally ? dx : 0), _offsetAtPress.Y - (ScrollsVertically ? dy : 0));
		// A RefreshView around this view pulls instead of the content going past the top.
		if (raw.Y < 0 && InsidePullingRefreshView())
			raw = new Point(raw.X, 0);
		SetOffset(VisibleOffset(raw), overscroll: true);
		_samples = _samples.Append((e.WindowPosition, CurrentTime())).TakeLast(5).ToArray();
	}

	protected override void OnPointerReleased(ImpellerPointerEventArgs e)
	{
		_draggingVerticalBar = null;
		if (!_dragging)
			return;
		_dragging = false;
		var now = CurrentTime();
		var first = _samples.FirstOrDefault();
		var elapsed = (now - first.Time).TotalSeconds;
		var velocity = _samples.Length >= 2 && elapsed > 0 && elapsed < 0.3
			? new Vector2(
				ScrollsHorizontally ? -(e.WindowPosition.X - first.Position.X) / elapsed : 0,
				ScrollsVertically ? -(e.WindowPosition.Y - first.Position.Y) / elapsed : 0)
			: Vector2.Zero;
		if (OnDragReleased(velocity))
			return;
		// Released past an edge: the spring takes it back, carrying the release's speed outward (capped) or, flicked
		// back inward, scrolling on into the content.
		var offset = ChildrenOffset;
		var vx = offset.X < 0 || offset.X > MaxX ? Bounce(velocity.X, Width, OverscrollX) : velocity.X;
		var vy = offset.Y < 0 || offset.Y > MaxY ? Bounce(velocity.Y, Height, OverscrollY) : velocity.Y;
		if (IsOverscrolled || Math.Abs(vx) > 50 || Math.Abs(vy) > 50)
			StartMotion(new Vector2(vx, vy));
	}

	static double Bounce(double velocity, double viewport, ImpellerOverscrollStyle? style)
		=> style is null ? 0 : ImpellerOverscroll.BounceVelocity(velocity, viewport, style);

	protected override void OnPointerCanceled(ImpellerPointerEventArgs e)
	{
		var dragging = _dragging;
		_dragging = false;
		_draggingVerticalBar = null;
		// Another view took the drag (a RefreshView's pull, a swipe): an overscroll springs back.
		if (dragging && IsOverscrolled)
			StartMotion(Vector2.Zero);
	}

	/// <summary>A touch drag ended with <paramref name="velocity"/> (units per second). Return true to take over (paging snaps instead of flinging).</summary>
	protected virtual bool OnDragReleased(Vector2 velocity) => false;

	/// <summary>True while a touch drag is scrolling.</summary>
	protected bool IsDragging => _dragging;

	readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

	TimeSpan CurrentTime() => _clock.Elapsed;

	/// <summary>Starts (or retargets) the fling / spring animation with a velocity in units per second.</summary>
	void StartMotion(Vector2 velocity)
	{
		_velocity = velocity;
		_animation = null;
		if (_flinging)
			return;
		_flinging = true;
		_lastFrame = TimeSpan.MinValue;
		RequestAnimationFrame(Animate);
	}

	/// <summary>
	/// One frame of the fling and the overscroll spring, each axis on its own (<see cref="ImpellerOverscroll.Step"/>): a
	/// fling decelerates (losing 95% of its speed per second), reaching an edge it bounces past it, and an overscroll
	/// springs back.
	/// </summary>
	void Animate(TimeSpan now)
	{
		if (!_flinging)
			return;
		// The first frame only starts the clock: with no time elapsed the offset can't change, which the check below
		// would take for having stopped (so a touch fling never moved).
		if (_lastFrame == TimeSpan.MinValue)
		{
			_lastFrame = now;
			RequestAnimationFrame(Animate);
			return;
		}
		var dt = Math.Min(0.05, (now - _lastFrame).TotalSeconds);
		_lastFrame = now;
		// A trackpad scroll without phases holds its overscroll while the deltas keep coming.
		if (_wheelHold && CurrentTime() - _lastWheel < WheelIdle)
		{
			RequestAnimationFrame(Animate);
			return;
		}
		_wheelHold = false;
		var offset = ChildrenOffset;
		var (x, vx, settledX) = ScrollsHorizontally
			? ImpellerOverscroll.Step(offset.X, _velocity.X, MaxX, Width, OverscrollX, dt)
			: (offset.X, 0, true);
		var (y, vy, settledY) = ScrollsVertically
			? ImpellerOverscroll.Step(offset.Y, _velocity.Y, MaxY, Height, OverscrollY, dt)
			: (offset.Y, 0, true);
		SetOffset(new Point(x, y), overscroll: true);
		_velocity = new Vector2(vx, vy);
		_flinging = !(settledX && settledY);
		if (_flinging)
			RequestAnimationFrame(Animate);
		else
			_wheelPulling = false;
	}

	// ── Scroll bars ─────────────────────────────────────────────────────────

	bool _barHover;

	void UpdateBarHover(Point position)
	{
		var hover = BarAt(position) is not null;
		if (hover == _barHover)
			return;
		_barHover = hover;
		ShowBars();
	}

	void ShowBars()
	{
		_barsShownAt = CurrentTime();
		_barOpacity = BarOpacity;
		Invalidate();
		if (!_barsFading)
		{
			_barsFading = true;
			RequestAnimationFrame(FadeBars);
		}
	}

	void FadeBars(TimeSpan now)
	{
		// Repaint only while the opacity changes: not every frame the pointer rests on a bar.
		var opacity = BarOpacity;
		if (opacity != _barOpacity)
		{
			_barOpacity = opacity;
			Invalidate();
		}
		if (opacity > 0)
			RequestAnimationFrame(FadeBars);
		else
			_barsFading = false;
	}

	double BarOpacity
	{
		get
		{
			if (_barHover || _draggingVerticalBar is not null || IsPointerOver && _dragging)
				return 1;
			var since = (CurrentTime() - _barsShownAt).TotalMilliseconds;
			return since < 800 ? 1 : since < 1100 ? 1 - (since - 800) / 300 : 0;
		}
	}

	bool ShowsVerticalBar => ScrollsVertically && MaxY > 0 && _verticalBar != ScrollBarVisibility.Never;
	bool ShowsHorizontalBar => ScrollsHorizontally && MaxX > 0 && _horizontalBar != ScrollBarVisibility.Never;

	Rect VerticalThumb()
	{
		var track = Height - 2 * BarMargin;
		var content = Math.Max(ContentSize.Height, Height);
		var y = ChildrenOffset.Y;
		var clamped = Math.Clamp(y, 0, MaxY);
		// Past an edge the thumb shrinks against it, as UIKit's does.
		var length = Math.Max(24, track * Height / content);
		if (y != clamped)
			length = Math.Max(BarThickness, length - Math.Abs(y - clamped));
		var top = BarMargin + (MaxY <= 0 ? 0 : (track - length) * clamped / MaxY);
		return new Rect(Width - BarThickness - BarMargin, top, BarThickness, length);
	}

	Rect HorizontalThumb()
	{
		var track = Width - 2 * BarMargin;
		var content = Math.Max(ContentSize.Width, Width);
		var x = ChildrenOffset.X;
		var clamped = Math.Clamp(x, 0, MaxX);
		var length = Math.Max(24, track * Width / content);
		if (x != clamped)
			length = Math.Max(BarThickness, length - Math.Abs(x - clamped));
		var left = BarMargin + (MaxX <= 0 ? 0 : (track - length) * clamped / MaxX);
		return new Rect(left, Height - BarThickness - BarMargin, length, BarThickness);
	}

	/// <summary>True for the vertical bar, false for the horizontal one, null for neither.</summary>
	bool? BarAt(Point p)
	{
		if (ShowsVerticalBar && p.X >= Width - BarThickness - 3 * BarMargin && p.X <= Width)
			return true;
		if (ShowsHorizontalBar && p.Y >= Height - BarThickness - 3 * BarMargin && p.Y <= Height)
			return false;
		return null;
	}

	protected override bool HitTestSelf(Point point) => true;

	protected override void OnDrawOverlay(ImpellerCanvas canvas)
	{
		var always = (_verticalBar == ScrollBarVisibility.Always && ShowsVerticalBar) || (_horizontalBar == ScrollBarVisibility.Always && ShowsHorizontalBar);
		var opacity = always ? 1 : _barOpacity;
		if (opacity <= 0)
			return;
		var paint = new RenderPaint { IsAntialias = true, Color = ImpellerTheme.Current.OnSurface.WithOpacity(0.4 * opacity) };
		if (ShowsVerticalBar)
		{
			var thumb = ImpellerPaints.RoundRect(VerticalThumb(), BarThickness / 2);
			canvas.DrawRoundRect(thumb, paint);
		}
		if (ShowsHorizontalBar)
		{
			var thumb = ImpellerPaints.RoundRect(HorizontalThumb(), BarThickness / 2);
			canvas.DrawRoundRect(thumb, paint);
		}
	}
}

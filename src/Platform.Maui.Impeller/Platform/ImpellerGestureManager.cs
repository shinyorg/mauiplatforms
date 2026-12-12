using System.Collections.Specialized;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// Raises a view's MAUI gesture recognizers (tap, pan, swipe, pinch, drag, pointer) from its node's pointer events.
/// </summary>
/// <remarks>
/// The first pointer pressed drives tap, pan, swipe and drag. A second touch on the view turns the gesture into a pinch
/// (canceling a pan in progress). Ctrl+wheel, which is how browsers and trackpads report a pinch on desktops, pinches
/// too. A drag starts once the press moves past the slop with a mouse or pen, or after a long press on touch.
/// <para>
/// Arbitration: a view whose only press recognizers are taps yields its press to the nearest ancestor that pans or
/// swipes once the pointer moves past <see cref="PanSlop"/> (as UIKit and WinUI do). The ancestor's manager notes the
/// press from <see cref="ImpellerView.PreviewPointerPressed"/>, takes it in <see cref="ImpellerView.InterceptPointerMoved"/>,
/// and pans from the original press position; the tapping view gets PointerCanceled, so its tap doesn't fire.
/// </para>
/// </remarks>
internal sealed class ImpellerGestureManager : IDisposable
{
	/// <summary>Device-independent units the pointer moves before a press becomes a pan or a drag.</summary>
	const double PanSlop = 6;

	static readonly TimeSpan LongPress = TimeSpan.FromMilliseconds(500);
	static readonly TimeSpan WheelPinchIdle = TimeSpan.FromMilliseconds(250);

	readonly View _view;
	readonly ImpellerView _node;
	readonly Dictionary<long, Point> _down = new();
	long _primary = -1;
	Point _pressStart;
	Point _pressLocal;
	ImpellerPointerDevice _pressDevice;
	bool _pressed;
	bool _panning;
	int _panId;
	bool _setCursor;
	bool _pinching;
	bool _pinched;
	double _pinchDistance;
	int _pressGeneration;
	ImpellerDragSession? _drag;
	bool _wheelPinching;
	DateTime _lastWheelPinch;
	// The last press that started on a descendant (from PreviewPointerPressed), for taking it over.
	long _previewId = -1;
	Point _previewStart;
	Point _previewLocal;
	ImpellerPointerDevice _previewDevice;

	public ImpellerGestureManager(View view, ImpellerView node)
	{
		_view = view;
		_node = node;
		if (_view.GestureRecognizers is INotifyCollectionChanged observable)
			observable.CollectionChanged += OnGesturesChanged;
		if (Composite is INotifyCollectionChanged composite)
			composite.CollectionChanged += OnGesturesChanged;
		_node.PointerPressed += OnPressed;
		_node.PointerMoved += OnMoved;
		_node.PointerReleased += OnReleased;
		_node.PointerCanceled += OnCanceled;
		_node.PointerEntered += OnEntered;
		_node.PointerExited += OnExited;
		_node.PointerWheel += OnWheel;
		_node.PreviewPointerPressed += OnPreviewPressed;
		_node.InterceptPointerMoved += OnInterceptMoved;
		Update();
	}

	void OnGesturesChanged(object? sender, NotifyCollectionChangedEventArgs e) => Update();

	IList<IGestureRecognizer> Recognizers => _view.GestureRecognizers;

	/// <summary>
	/// The app's recognizers plus MAUI's own: a view whose visual states include PointerOver gets a PointerGestureRecognizer
	/// there that sets VisualElement.IsPointerOver and moves it to (and out of) that state, as on the native backends.
	/// </summary>
	IList<IGestureRecognizer> Composite => ((Microsoft.Maui.Controls.Internals.IGestureController)_view).CompositeGestureRecognizers;

	bool HasPressGestures => Recognizers.Any(r => r is TapGestureRecognizer or PanGestureRecognizer or SwipeGestureRecognizer or PinchGestureRecognizer or DragGestureRecognizer);

	/// <summary>
	/// Whether a press belongs to the recognizers (so the node's own pointer handling doesn't see it and the pointer is
	/// captured here). Tap, pan and swipe always take it. Pinch and drag only watch it on a node that handles the pointer
	/// itself: a zoomable canvas keeps its own touch input, and the second finger or the drag still arrive here.
	/// </summary>
	bool ClaimsPress => Recognizers.Any(r => r is TapGestureRecognizer or PanGestureRecognizer or SwipeGestureRecognizer)
		|| (!_node.HandlesPointerNatively && Recognizers.Any(r => r is PinchGestureRecognizer or DragGestureRecognizer));

	DragGestureRecognizer? Draggable => Recognizers.OfType<DragGestureRecognizer>().FirstOrDefault(d => d.CanDrag);

	void Update()
	{
		// A PointerOver visual state needs the pointer too: the view is hit (and hovered) even without a background.
		if (Recognizers.Count > 0 || Composite.Any(r => r is PointerGestureRecognizer))
			_node.HandlesInput = true;
		var drags = Recognizers.Any(r => r is PanGestureRecognizer or SwipeGestureRecognizer);
		_node.TakesOverDescendantDrags = drags;
		_node.YieldsDragToAncestors = Recognizers.Any(r => r is TapGestureRecognizer)
			&& !drags
			&& !Recognizers.Any(r => r is PinchGestureRecognizer or DragGestureRecognizer);
		var tappable = Recognizers.OfType<TapGestureRecognizer>().Any();
		UpdateAccessibleTap();
		if (tappable && _node.Cursor == ImpellerCursor.Default)
		{
			_node.Cursor = ImpellerCursor.Hand;
			_setCursor = true;
		}
		else if (!tappable && _setCursor)
		{
			_node.Cursor = ImpellerCursor.Default;
			_setCursor = false;
		}
	}

	bool _setFocusable;

	/// <summary>
	/// A primary single tap (as MAUI's native backends define an accessible tap): the view reads as a button when it has
	/// no role of its own (see ImpellerAccessibility), takes keyboard focus, and Enter / Space or a screen reader's press run
	/// the tap.
	/// </summary>
	void UpdateAccessibleTap()
	{
		var accessible = Recognizers.OfType<TapGestureRecognizer>().Any(t => t.NumberOfTapsRequired == 1 && t.Buttons.HasFlag(ButtonsMask.Primary));
		var semantics = _node.Semantics;
		semantics.ActivatesOnTap = accessible;
		semantics.Tap = accessible ? AccessibleTap : null;
		if (accessible && !_node.IsFocusable)
		{
			_node.IsFocusable = true;
			_setFocusable = true;
		}
		else if (!accessible && _setFocusable)
		{
			_node.IsFocusable = false;
			_setFocusable = false;
		}
	}

	bool AccessibleTap()
	{
		if (!_view.IsEnabled)
			return false;
		var taps = Recognizers.OfType<TapGestureRecognizer>().Where(t => t.NumberOfTapsRequired == 1 && t.Buttons.HasFlag(ButtonsMask.Primary)).ToList();
		var center = _node.ToRoot(new Point(_node.Width / 2, _node.Height / 2));
		foreach (var tap in taps)
			tap.SendTapped(_view, ImpellerGesturePositions.From(center));
		return taps.Count > 0;
	}

	void OnPressed(object? sender, ImpellerPointerEventArgs e)
	{
		SendPointer(PointerKind.Pressed, e);
		// A pointer recognizer doesn't take the press, so on touch a scroll view around it captures the pointer:
		// still tell the recognizer when it lifts.
		if (!ClaimsPress && Recognizers.OfType<PointerGestureRecognizer>().Any())
			_node.Root?.WatchPointerRelease(e.PointerId, _node, released => SendPointer(PointerKind.Released, released));
		if (!HasPressGestures || !_view.IsEnabled)
			return;

		// A second finger on the view: a pinch, if the view has one.
		if (_pressed && e.PointerId != _primary && e.Device == ImpellerPointerDevice.Touch)
		{
			_down[e.PointerId] = e.WindowPosition;
			e.Handled |= ClaimsPress;
			if (_down.Count == 2 && Recognizers.OfType<PinchGestureRecognizer>().Any())
				StartPinch();
			return;
		}

		var secondary = e.Buttons.HasFlag(ImpellerPointerButtons.Secondary);
		var tapForButton = Recognizers.OfType<TapGestureRecognizer>().Any(t => t.Buttons.HasFlag(secondary ? ButtonsMask.Secondary : ButtonsMask.Primary));
		if (secondary && !tapForButton)
			return;
		_down.Clear();
		_down[e.PointerId] = e.WindowPosition;
		_primary = e.PointerId;
		_pressed = true;
		_panning = false;
		_pinching = false;
		_pinched = false;
		_pressStart = e.WindowPosition;
		_pressLocal = e.Position;
		_pressDevice = e.Device;
		e.Handled |= ClaimsPress;

		// Touch drags start on a long press, so a quick swipe still scrolls or pans.
		var generation = ++_pressGeneration;
		if (e.Device == ImpellerPointerDevice.Touch && Draggable is not null)
			_view.Dispatcher.DispatchDelayed(LongPress, () => StartDragAfterHold(generation));
	}

	void OnPreviewPressed(object? sender, ImpellerPointerEventArgs e)
	{
		var primaryButton = e.Device != ImpellerPointerDevice.Mouse || !e.Buttons.HasFlag(ImpellerPointerButtons.Secondary);
		_previewId = primaryButton && !_pressed ? e.PointerId : -1;
		_previewStart = e.WindowPosition;
		_previewLocal = e.Position;
		_previewDevice = e.Device;
	}

	/// <summary>
	/// A descendant that only taps holds a press: take it over once it moves past the pan slop, and pan (or swipe) from
	/// where it started. The root then moves the press here, and <see cref="OnMoved"/> starts the pan.
	/// </summary>
	void OnInterceptMoved(object? sender, ImpellerPointerEventArgs e)
	{
		var mine = !_pressed && _view.IsEnabled && e.PointerId == _previewId && _node.TakesOverDescendantDrags;
		if (!mine || Distance(e.WindowPosition, _previewStart) < PanSlop)
			return;
		_down.Clear();
		_down[e.PointerId] = e.WindowPosition;
		_primary = e.PointerId;
		_pressed = true;
		_panning = false;
		_pinching = false;
		_pinched = false;
		_pressStart = _previewStart;
		_pressLocal = _previewLocal;
		_pressDevice = _previewDevice;
		++_pressGeneration;
		_previewId = -1;
		e.Handled = true;
	}

	void StartDragAfterHold(int generation)
	{
		var stillHeld = _pressed && generation == _pressGeneration && !_panning && !_pinching && _drag is null;
		if (stillHeld && _down.TryGetValue(_primary, out var at) && Distance(at, _pressStart) < PanSlop)
			StartDrag(at);
	}

	void StartDrag(Point window)
	{
		if (Draggable is not { } drag)
			return;
		_drag = ImpellerDragSession.Start(_view, _node, drag, window, _pressLocal);
		if (_drag is not null && _panning)
		{
			_panning = false;
			foreach (IPanGestureController pan in Recognizers.OfType<PanGestureRecognizer>().ToList())
				pan.SendPanCanceled(_view, _panId);
		}
	}

	void OnMoved(object? sender, ImpellerPointerEventArgs e)
	{
		if (!_pressed || !_down.ContainsKey(e.PointerId))
		{
			SendPointer(PointerKind.Moved, e);
			return;
		}
		_down[e.PointerId] = e.WindowPosition;

		if (_pinching)
		{
			UpdatePinch();
			return;
		}
		if (e.PointerId != _primary)
			return;
		if (_drag is not null)
		{
			_drag.Move(e.WindowPosition);
			return;
		}

		var dx = e.WindowPosition.X - _pressStart.X;
		var dy = e.WindowPosition.Y - _pressStart.Y;
		var beyondSlop = Math.Sqrt(dx * dx + dy * dy) >= PanSlop;
		if (beyondSlop && _pressDevice != ImpellerPointerDevice.Touch && Draggable is not null)
		{
			StartDrag(e.WindowPosition);
			if (_drag is not null)
				return;
		}

		var pans = Recognizers.OfType<PanGestureRecognizer>().ToList();
		if (pans.Count == 0)
			return;
		if (!_panning && beyondSlop)
		{
			_panning = true;
			_panId++;
			foreach (IPanGestureController pan in pans)
				pan.SendPanStarted(_view, _panId);
		}
		if (_panning)
		{
			foreach (IPanGestureController pan in pans)
				pan.SendPan(_view, dx, dy, _panId);
		}
	}

	void OnReleased(object? sender, ImpellerPointerEventArgs e)
	{
		SendPointer(PointerKind.Released, e);
		if (!_pressed || !_down.Remove(e.PointerId))
			return;

		if (_pinching)
		{
			EndPinch();
			_pinched = true;
		}
		if (_pinched)
		{
			// The gesture was a pinch: the remaining finger doesn't tap, pan or swipe, and lifting the last one (the
			// primary or not) ends the press, so the next touch starts a new gesture.
			if (_down.Count == 0)
				_pressed = false;
			return;
		}
		if (e.PointerId != _primary)
			return;
		_pressed = false;
		_down.Clear();

		if (_drag is { } drag)
		{
			_drag = null;
			drag.Complete(e.WindowPosition);
			return;
		}

		var dx = e.WindowPosition.X - _pressStart.X;
		var dy = e.WindowPosition.Y - _pressStart.Y;

		if (_panning)
		{
			_panning = false;
			foreach (IPanGestureController pan in Recognizers.OfType<PanGestureRecognizer>().ToList())
				pan.SendPanCompleted(_view, _panId);
		}

		foreach (var swipe in Recognizers.OfType<SwipeGestureRecognizer>().ToList())
			RaiseSwipe(swipe, dx, dy);

		var inside = e.Position.X >= 0 && e.Position.Y >= 0 && e.Position.X <= _node.Width && e.Position.Y <= _node.Height;
		var moved = Math.Sqrt(dx * dx + dy * dy) >= PanSlop;
		if (!inside || moved || !_view.IsEnabled)
			return;

		var button = e.Buttons.HasFlag(ImpellerPointerButtons.Secondary) ? ButtonsMask.Secondary : ButtonsMask.Primary;
		var taps = Recognizers.OfType<TapGestureRecognizer>()
			.Where(t => t.Buttons.HasFlag(button) && e.ClickCount % Math.Max(1, t.NumberOfTapsRequired) == 0)
			.ToList();
		foreach (var tap in taps)
			tap.SendTapped(_view, ImpellerGesturePositions.From(e.WindowPosition));
	}

	void OnCanceled(object? sender, ImpellerPointerEventArgs e)
	{
		if (_panning)
		{
			foreach (IPanGestureController pan in Recognizers.OfType<PanGestureRecognizer>().ToList())
				pan.SendPanCanceled(_view, _panId);
		}
		if (_pinching)
		{
			foreach (IPinchGestureController pinch in Recognizers.OfType<PinchGestureRecognizer>().ToList())
				pinch.SendPinchCanceled(_view);
		}
		_drag?.Cancel();
		_drag = null;
		_pressed = false;
		_panning = false;
		_pinching = false;
		_down.Clear();
	}

	void OnEntered(object? sender, ImpellerPointerEventArgs e) => SendPointer(PointerKind.Entered, e);

	void OnExited(object? sender, ImpellerPointerEventArgs e) => SendPointer(PointerKind.Exited, e);

	// ── Pinch ───────────────────────────────────────────────────────────────

	(Point A, Point B) TwoPointers()
	{
		var points = _down.Values.Take(2).ToList();
		return (points[0], points[1]);
	}

	/// <summary>The pinch center as MAUI reports it: a fraction (0–1) of the view's size.</summary>
	Point ScaleOrigin(Point windowCenter)
	{
		var local = _node.FromRoot(windowCenter);
		return new Point(_node.Width > 0 ? local.X / _node.Width : 0.5, _node.Height > 0 ? local.Y / _node.Height : 0.5);
	}

	void StartPinch()
	{
		if (_panning)
		{
			_panning = false;
			foreach (IPanGestureController pan in Recognizers.OfType<PanGestureRecognizer>().ToList())
				pan.SendPanCanceled(_view, _panId);
		}
		var (a, b) = TwoPointers();
		_pinching = true;
		_pinchDistance = Math.Max(1, Distance(a, b));
		var origin = ScaleOrigin(Midpoint(a, b));
		foreach (IPinchGestureController pinch in Recognizers.OfType<PinchGestureRecognizer>().ToList())
			pinch.SendPinchStarted(_view, origin);
	}

	void UpdatePinch()
	{
		if (_down.Count < 2)
			return;
		var (a, b) = TwoPointers();
		var distance = Math.Max(1, Distance(a, b));
		var scale = distance / _pinchDistance;
		_pinchDistance = distance;
		var origin = ScaleOrigin(Midpoint(a, b));
		foreach (IPinchGestureController pinch in Recognizers.OfType<PinchGestureRecognizer>().ToList())
			pinch.SendPinch(_view, scale, origin);
	}

	void EndPinch()
	{
		_pinching = false;
		foreach (IPinchGestureController pinch in Recognizers.OfType<PinchGestureRecognizer>().ToList())
			pinch.SendPinchEnded(_view);
	}

	/// <summary>Ctrl+wheel: a trackpad pinch in browsers, and the desktop's zoom gesture. It ends once the wheel goes quiet.</summary>
	void OnWheel(object? sender, ImpellerPointerEventArgs e)
	{
		var pinches = Recognizers.OfType<PinchGestureRecognizer>().ToList();
		if (pinches.Count == 0 || !e.Modifiers.HasFlag(ImpellerKeyModifiers.Control) || !_view.IsEnabled)
			return;
		e.Handled = true;
		var origin = ScaleOrigin(e.WindowPosition);
		if (!_wheelPinching)
		{
			_wheelPinching = true;
			foreach (IPinchGestureController pinch in pinches)
				pinch.SendPinchStarted(_view, origin);
			_view.Dispatcher.DispatchDelayed(WheelPinchIdle, EndWheelPinchWhenIdle);
		}
		_lastWheelPinch = DateTime.UtcNow;
		var scale = Math.Exp(-e.WheelDelta.Y / 200.0);
		foreach (IPinchGestureController pinch in pinches)
			pinch.SendPinch(_view, scale, origin);
	}

	void EndWheelPinchWhenIdle()
	{
		var idle = DateTime.UtcNow - _lastWheelPinch;
		if (idle < WheelPinchIdle)
		{
			_view.Dispatcher.DispatchDelayed(WheelPinchIdle - idle, EndWheelPinchWhenIdle);
			return;
		}
		_wheelPinching = false;
		foreach (IPinchGestureController pinch in Recognizers.OfType<PinchGestureRecognizer>().ToList())
			pinch.SendPinchEnded(_view);
	}

	static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

	static Point Midpoint(Point a, Point b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);

	// ── Swipe and pointer ───────────────────────────────────────────────────

	void RaiseSwipe(SwipeGestureRecognizer swipe, double dx, double dy)
	{
		var threshold = swipe.Threshold;
		SwipeDirection? direction = Math.Abs(dx) >= Math.Abs(dy) && Math.Abs(dx) >= threshold
			? dx > 0 ? SwipeDirection.Right : SwipeDirection.Left
			: Math.Abs(dy) >= threshold
				? dy > 0 ? SwipeDirection.Down : SwipeDirection.Up
				: null;
		if (direction is { } d && swipe.Direction.HasFlag(d))
			swipe.SendSwiped(_view, d);
	}

	enum PointerKind
	{
		Entered,
		Exited,
		Moved,
		Pressed,
		Released,
	}

	void SendPointer(PointerKind kind, ImpellerPointerEventArgs e)
	{
		var pointers = Composite.OfType<PointerGestureRecognizer>().ToList();
		if (pointers.Count == 0)
			return;
		var getPosition = ImpellerGesturePositions.From(e.WindowPosition);
		var button = e.Buttons.HasFlag(ImpellerPointerButtons.Secondary) ? ButtonsMask.Secondary : ButtonsMask.Primary;
		// A selected list or flyout item keeps Selected: MAUI's PointerOver recognizer recomputes the state from its
		// internal IsItemSelected, which the drawn handlers can't set (they go to the Selected state instead).
		var keepSelected = kind is PointerKind.Entered or PointerKind.Exited && IsInSelectedState(_view);
		foreach (var pointer in pointers)
		{
			switch (kind)
			{
				case PointerKind.Entered:
					pointer.SendPointerEntered(_view, getPosition, null, button);
					break;
				case PointerKind.Exited:
					pointer.SendPointerExited(_view, getPosition, null, button);
					break;
				case PointerKind.Moved:
					pointer.SendPointerMoved(_view, getPosition, null, button);
					break;
				case PointerKind.Pressed:
					pointer.SendPointerPressed(_view, getPosition, null, button);
					break;
				case PointerKind.Released:
					pointer.SendPointerReleased(_view, getPosition, null, button);
					break;
			}
		}
		if (keepSelected && !IsInSelectedState(_view))
			VisualStateManager.GoToState(_view, VisualStateManager.CommonStates.Selected);
	}

	static bool IsInSelectedState(VisualElement view)
		=> VisualStateManager.HasVisualStateGroups(view)
			&& VisualStateManager.GetVisualStateGroups(view).Any(g => g.CurrentState?.Name == VisualStateManager.CommonStates.Selected);

	public void Dispose()
	{
		if (_view.GestureRecognizers is INotifyCollectionChanged observable)
			observable.CollectionChanged -= OnGesturesChanged;
		if (Composite is INotifyCollectionChanged composite)
			composite.CollectionChanged -= OnGesturesChanged;
		_node.PointerPressed -= OnPressed;
		_node.PointerMoved -= OnMoved;
		_node.PointerReleased -= OnReleased;
		_node.PointerCanceled -= OnCanceled;
		_node.PointerEntered -= OnEntered;
		_node.PointerExited -= OnExited;
		_node.PointerWheel -= OnWheel;
		_node.PreviewPointerPressed -= OnPreviewPressed;
		_node.InterceptPointerMoved -= OnInterceptMoved;
		_node.TakesOverDescendantDrags = false;
		_node.YieldsDragToAncestors = false;
		_node.Semantics.ActivatesOnTap = false;
		_node.Semantics.Tap = null;
		if (_setFocusable)
			_node.IsFocusable = false;
		_drag?.Cancel();
		_drag = null;
	}
}

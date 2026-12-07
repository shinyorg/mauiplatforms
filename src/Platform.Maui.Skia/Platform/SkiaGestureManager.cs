using System.Collections.Specialized;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Skia;

/// <summary>Raises a view's MAUI gesture recognizers (tap, pan, swipe, pointer) from its node's pointer events.</summary>
internal sealed class SkiaGestureManager : IDisposable
{
	/// <summary>Device-independent units the pointer moves before a press becomes a pan.</summary>
	const double PanSlop = 6;

	readonly View _view;
	readonly SkiaView _node;
	Point _pressStart;
	bool _pressed;
	bool _panning;
	int _panId;
	bool _setCursor;

	public SkiaGestureManager(View view, SkiaView node)
	{
		_view = view;
		_node = node;
		if (_view.GestureRecognizers is INotifyCollectionChanged observable)
			observable.CollectionChanged += OnGesturesChanged;
		_node.PointerPressed += OnPressed;
		_node.PointerMoved += OnMoved;
		_node.PointerReleased += OnReleased;
		_node.PointerCanceled += OnCanceled;
		_node.PointerEntered += OnEntered;
		_node.PointerExited += OnExited;
		Update();
	}

	void OnGesturesChanged(object? sender, NotifyCollectionChangedEventArgs e) => Update();

	IList<IGestureRecognizer> Recognizers => _view.GestureRecognizers;

	bool HasPressGestures => Recognizers.Any(r => r is TapGestureRecognizer or PanGestureRecognizer or SwipeGestureRecognizer);

	void Update()
	{
		if (Recognizers.Count > 0)
			_node.HandlesInput = true;
		var tappable = Recognizers.OfType<TapGestureRecognizer>().Any();
		if (tappable && _node.Cursor == SkiaCursor.Default)
		{
			_node.Cursor = SkiaCursor.Hand;
			_setCursor = true;
		}
		else if (!tappable && _setCursor)
		{
			_node.Cursor = SkiaCursor.Default;
			_setCursor = false;
		}
	}

	void OnPressed(object? sender, SkiaPointerEventArgs e)
	{
		SendPointer(PointerKind.Pressed, e);
		if (!HasPressGestures || !_view.IsEnabled)
			return;
		var secondary = e.Buttons.HasFlag(SkiaPointerButtons.Secondary);
		var tapForButton = Recognizers.OfType<TapGestureRecognizer>().Any(t => t.Buttons.HasFlag(secondary ? ButtonsMask.Secondary : ButtonsMask.Primary));
		if (secondary && !tapForButton)
			return;
		_pressed = true;
		_panning = false;
		_pressStart = e.WindowPosition;
		e.Handled = true;
	}

	void OnMoved(object? sender, SkiaPointerEventArgs e)
	{
		if (!_pressed)
		{
			SendPointer(PointerKind.Moved, e);
			return;
		}

		var dx = e.WindowPosition.X - _pressStart.X;
		var dy = e.WindowPosition.Y - _pressStart.Y;
		var pans = Recognizers.OfType<PanGestureRecognizer>().ToList();
		if (pans.Count == 0)
			return;

		if (!_panning && Math.Sqrt(dx * dx + dy * dy) >= PanSlop)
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

	void OnReleased(object? sender, SkiaPointerEventArgs e)
	{
		SendPointer(PointerKind.Released, e);
		if (!_pressed)
			return;
		_pressed = false;

		var dx = e.WindowPosition.X - _pressStart.X;
		var dy = e.WindowPosition.Y - _pressStart.Y;

		if (_panning)
		{
			_panning = false;
			foreach (IPanGestureController pan in Recognizers.OfType<PanGestureRecognizer>())
				pan.SendPanCompleted(_view, _panId);
		}

		foreach (var swipe in Recognizers.OfType<SwipeGestureRecognizer>())
			RaiseSwipe(swipe, dx, dy);

		var inside = e.Position.X >= 0 && e.Position.Y >= 0 && e.Position.X <= _node.Width && e.Position.Y <= _node.Height;
		var moved = Math.Sqrt(dx * dx + dy * dy) >= PanSlop;
		if (!inside || moved || !_view.IsEnabled)
			return;

		var button = e.Buttons.HasFlag(SkiaPointerButtons.Secondary) ? ButtonsMask.Secondary : ButtonsMask.Primary;
		var taps = Recognizers.OfType<TapGestureRecognizer>()
			.Where(t => t.Buttons.HasFlag(button) && e.ClickCount % Math.Max(1, t.NumberOfTapsRequired) == 0)
			.ToList();
		foreach (var tap in taps)
			RaiseTap(tap, e.Position);
	}

	void OnCanceled(object? sender, SkiaPointerEventArgs e)
	{
		if (_panning)
		{
			foreach (IPanGestureController pan in Recognizers.OfType<PanGestureRecognizer>())
				pan.SendPanCanceled(_view, _panId);
		}
		_pressed = false;
		_panning = false;
	}

	void OnEntered(object? sender, SkiaPointerEventArgs e) => SendPointer(PointerKind.Entered, e);

	void OnExited(object? sender, SkiaPointerEventArgs e) => SendPointer(PointerKind.Exited, e);

	void RaiseTap(TapGestureRecognizer tap, Point position)
	{
		tap.SendTapped(_view, relativeTo => relativeTo is null || relativeTo == _view ? position : null);
	}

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

	void SendPointer(PointerKind kind, SkiaPointerEventArgs e)
	{
		var pointers = Recognizers.OfType<PointerGestureRecognizer>().ToList();
		if (pointers.Count == 0)
			return;
		var position = e.Position;
		Func<IElement?, Point?> getPosition = relativeTo => relativeTo is null || relativeTo == _view ? position : null;
		var button = e.Buttons.HasFlag(SkiaPointerButtons.Secondary) ? ButtonsMask.Secondary : ButtonsMask.Primary;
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
	}

	public void Dispose()
	{
		if (_view.GestureRecognizers is INotifyCollectionChanged observable)
			observable.CollectionChanged -= OnGesturesChanged;
		_node.PointerPressed -= OnPressed;
		_node.PointerMoved -= OnMoved;
		_node.PointerReleased -= OnReleased;
		_node.PointerCanceled -= OnCanceled;
		_node.PointerEntered -= OnEntered;
		_node.PointerExited -= OnExited;
	}
}

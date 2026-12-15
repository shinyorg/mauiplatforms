using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Drawn;

/// <summary>
/// The base of a new control drawn once for every backend: override <see cref="OnDraw"/> (and the input methods it
/// needs) and it runs on Skia, Impeller and Maui.Graphics through their adapters, and on stock .NET MAUI inside a
/// GraphicsView (<see cref="DrawnHostingExtensions.UseDrawnNative"/>).
/// </summary>
/// <remarks>
/// On the drawn backends the control gets the whole of <see cref="DrawnRenderer"/>: keyboard focus, text input, cursors,
/// wheel and hover, and screen reader semantics. In a native GraphicsView it gets drawing, touches and the mouse, and
/// hover; the keyboard, focus and semantics are left to the platform's GraphicsView.
/// </remarks>
public abstract class DrawnView : View, IGraphicsView
{
	DrawnViewRenderer? _renderer;
	NativeHost? _native;

	protected DrawnView()
	{
	}

	/// <summary>The node drawing the control, or null before its handler connects.</summary>
	protected IDrawnHost? Host => _renderer?.HostOrNull ?? _native;

	/// <summary>The renderer the drawn backends host (one per handler).</summary>
	internal DrawnRenderer CreateRenderer() => _renderer = new DrawnViewRenderer(this);

	// ── What a control overrides ──────────────────────────────────────────

	/// <summary>Draws the control in its own coordinates. <paramref name="bounds"/> is (0, 0, Width, Height).</summary>
	protected abstract void OnDraw(ICanvas canvas, RectF bounds);

	/// <summary>The control's natural size for the constraints (which may be infinite). The default takes the constraints, or 0 where infinite.</summary>
	protected virtual Size GetNaturalSize(double widthConstraint, double heightConstraint)
		=> new(double.IsFinite(widthConstraint) ? widthConstraint : 0, double.IsFinite(heightConstraint) ? heightConstraint : 0);

	protected virtual void OnPointerPressed(DrawnPointerEventArgs e) { }
	protected virtual void OnPointerMoved(DrawnPointerEventArgs e) { }
	protected virtual void OnPointerReleased(DrawnPointerEventArgs e) { }
	protected virtual void OnPointerCanceled(DrawnPointerEventArgs e) { }
	protected virtual void OnPointerEntered(DrawnPointerEventArgs e) { }
	protected virtual void OnPointerExited(DrawnPointerEventArgs e) { }
	protected virtual void OnPointerWheel(DrawnPointerEventArgs e) { }
	protected virtual void OnKeyDown(DrawnKeyEventArgs e) { }
	protected virtual void OnKeyUp(DrawnKeyEventArgs e) { }
	protected virtual void OnTextInput(string text) { }
	protected virtual void OnFocusChanged(bool focused) { }

	/// <summary>Performs a screen reader's action (Activate, Increment, Decrement); true when the control did.</summary>
	protected virtual bool OnSemanticAction(DrawnSemanticAction action) => false;

	/// <summary>The control's value for screen readers ("50%").</summary>
	protected virtual string? SemanticValue => null;

	/// <summary>The checked state of a check box or switch, else null.</summary>
	protected virtual bool? SemanticChecked => null;

	/// <summary>True when the control edits text (it then gets <see cref="OnTextInput"/> and the on-screen keyboard).</summary>
	protected virtual bool AcceptsTextInput => false;

	/// <summary>The control was connected to a backend: start animations and subscriptions here.</summary>
	protected virtual void OnHostAttached() { }

	/// <summary>The control was disconnected from its backend.</summary>
	protected virtual void OnHostDetached() { }

	// ── State the control sets ────────────────────────────────────────────

	bool _handlesInput = true;
	bool _isFocusable;
	DrawnCursor _cursor;
	DrawnSemanticRole _role;

	/// <summary>True (the default) when presses on the control go to it, not to what is under it.</summary>
	protected bool HandlesInput
	{
		get => _handlesInput;
		set { _handlesInput = value; if (_renderer is not null) _renderer.HandlesInput = value; }
	}

	/// <summary>True when the control can take the keyboard focus.</summary>
	protected bool IsFocusable
	{
		get => _isFocusable;
		set { _isFocusable = value; if (_renderer is not null) _renderer.IsFocusable = value; }
	}

	/// <summary>The mouse cursor over the control.</summary>
	protected DrawnCursor Cursor
	{
		get => _cursor;
		set { _cursor = value; if (_renderer is not null) _renderer.Cursor = value; }
	}

	/// <summary>What the control is to a screen reader.</summary>
	protected DrawnSemanticRole SemanticRole
	{
		get => _role;
		set { _role = value; if (_renderer is not null) _renderer.SemanticRole = value; }
	}

	// ── What a control calls ──────────────────────────────────────────────

	/// <summary>Repaints the control on the next frame.</summary>
	public void Invalidate() => Host?.Invalidate();

	/// <summary>Calls <paramref name="callback"/> before the next frame; ask again from it to animate.</summary>
	protected void RequestAnimationFrame(Action<TimeSpan> callback) => Host?.RequestAnimationFrame(callback);

	// ── The drawn backends' renderer ──────────────────────────────────────

	sealed class DrawnViewRenderer(DrawnView view) : DrawnRenderer
	{
		protected override void OnAttached()
		{
			HandlesInput = view._handlesInput;
			IsFocusable = view._isFocusable;
			Cursor = view._cursor;
			SemanticRole = view._role;
			view.OnHostAttached();
		}

		protected override void OnDetached() => view.OnHostDetached();

		public override void Draw(ICanvas canvas, RectF bounds) => view.OnDraw(canvas, bounds);
		public override Size Measure(double widthConstraint, double heightConstraint) => view.GetNaturalSize(widthConstraint, heightConstraint);
		public override void Arrange(Rect bounds) { }
		public override bool AcceptsTextInput => view.AcceptsTextInput;
		public override void OnPointerPressed(DrawnPointerEventArgs e) => view.OnPointerPressed(e);
		public override void OnPointerMoved(DrawnPointerEventArgs e) => view.OnPointerMoved(e);
		public override void OnPointerReleased(DrawnPointerEventArgs e) => view.OnPointerReleased(e);
		public override void OnPointerCanceled(DrawnPointerEventArgs e) => view.OnPointerCanceled(e);
		public override void OnPointerEntered(DrawnPointerEventArgs e) => view.OnPointerEntered(e);
		public override void OnPointerExited(DrawnPointerEventArgs e) => view.OnPointerExited(e);
		public override void OnPointerWheel(DrawnPointerEventArgs e) => view.OnPointerWheel(e);
		public override void OnKeyDown(DrawnKeyEventArgs e) => view.OnKeyDown(e);
		public override void OnKeyUp(DrawnKeyEventArgs e) => view.OnKeyUp(e);
		public override void OnTextInput(string text) => view.OnTextInput(text);
		public override void OnFocusChanged(bool focused) => view.OnFocusChanged(focused);
		public override string? SemanticValue => view.SemanticValue;
		public override bool? SemanticChecked => view.SemanticChecked;
		public override bool OnSemanticAction(DrawnSemanticAction action) => view.OnSemanticAction(action);
	}

	// ── Stock .NET MAUI: the platform's GraphicsView ─────────────────────

	protected override void OnHandlerChanged()
	{
		base.OnHandlerChanged();
		// A drawn backend's adapter attaches its renderer itself (in ConnectHandler, which runs after this); any other
		// handler is the platform's GraphicsView.
		var native = Handler is not null and not IDrawnAdapterHandler;
		if (native && _native is null)
		{
			_native = new NativeHost(this);
			OnHostAttached();
		}
		else if (!native && _native is not null)
		{
			_native.Stop();
			_native = null;
			OnHostDetached();
		}
	}

	IDrawable IGraphicsView.Drawable => _drawable ??= new NativeDrawable(this);
	NativeDrawable? _drawable;

	void IGraphicsView.Invalidate() => Handler?.Invoke(nameof(IGraphicsView.Invalidate));

	// The platform GraphicsView's interactions, as pointer events (one pointer: the platforms report the touches as one).
	bool _pressed;
	bool _hovering;

	DrawnPointerEventArgs NativeArgs(PointF[] points, DrawnPointerButtons buttons)
	{
		var p = points.Length > 0 ? points[0] : PointF.Zero;
		return new DrawnPointerEventArgs(0, new Point(p.X, p.Y), DrawnPointerDevice.Touch, buttons, DrawnKeyModifiers.None);
	}

	void IGraphicsView.StartHoverInteraction(PointF[] points)
	{
		_hovering = true;
		OnPointerEntered(NativeArgs(points, DrawnPointerButtons.None));
	}

	void IGraphicsView.MoveHoverInteraction(PointF[] points)
	{
		if (!_pressed)
			OnPointerMoved(NativeArgs(points, DrawnPointerButtons.None));
	}

	void IGraphicsView.EndHoverInteraction()
	{
		if (!_hovering)
			return;
		_hovering = false;
		OnPointerExited(NativeArgs([], DrawnPointerButtons.None));
	}

	void IGraphicsView.StartInteraction(PointF[] points)
	{
		_pressed = true;
		OnPointerPressed(NativeArgs(points, DrawnPointerButtons.Primary));
	}

	void IGraphicsView.DragInteraction(PointF[] points)
	{
		if (_pressed)
			OnPointerMoved(NativeArgs(points, DrawnPointerButtons.Primary));
	}

	void IGraphicsView.EndInteraction(PointF[] points, bool isInsideBounds)
	{
		if (!_pressed)
			return;
		_pressed = false;
		var e = NativeArgs(points, DrawnPointerButtons.None);
		if (isInsideBounds)
			OnPointerReleased(e);
		else
			OnPointerCanceled(e);
	}

	void IGraphicsView.CancelInteraction()
	{
		if (!_pressed)
			return;
		_pressed = false;
		OnPointerCanceled(NativeArgs([], DrawnPointerButtons.None));
	}

	sealed class NativeDrawable(DrawnView view) : IDrawable
	{
		public void Draw(ICanvas canvas, RectF dirtyRect)
		{
			try
			{
				view.OnDraw(canvas, new RectF(0, 0, (float)view.Width, (float)view.Height));
			}
			catch (Exception ex)
			{
				DrawnDiagnostics.Report($"{view}.OnDraw", ex);
			}
		}
	}

	/// <summary>The host inside a native GraphicsView: repaints through the handler, animates on the dispatcher.</summary>
	sealed class NativeHost(DrawnView view) : IDrawnHost
	{
		readonly List<Action<TimeSpan>> _frameCallbacks = [];
		IDispatcherTimer? _timer;
		readonly long _start = Environment.TickCount64;

		public string Backend => "Native";
		public double DisplayScale => DeviceDisplay.Current.MainDisplayInfo.Density is > 0 and var d ? d : 1;
		public bool IsFocused => view.IsFocused;
		public Size Size => new(view.Width, view.Height);

		public void Invalidate() => ((IGraphicsView)view).Invalidate();

		public void InvalidateMeasure() => ((IView)view).InvalidateMeasure();

		public bool Focus() => false;

		public void RequestAnimationFrame(Action<TimeSpan> callback)
		{
			_frameCallbacks.Add(callback);
			if (_timer is not null)
				return;
			_timer = view.Dispatcher.CreateTimer();
			_timer.Interval = TimeSpan.FromMilliseconds(16);
			_timer.IsRepeating = false;
			_timer.Tick += OnTick;
			_timer.Start();
		}

		void OnTick(object? sender, EventArgs e)
		{
			Stop();
			var callbacks = _frameCallbacks.ToArray();
			_frameCallbacks.Clear();
			var time = TimeSpan.FromMilliseconds(Environment.TickCount64 - _start);
			foreach (var callback in callbacks)
				callback(time);
		}

		public void Stop()
		{
			if (_timer is null)
				return;
			_timer.Tick -= OnTick;
			_timer.Stop();
			_timer = null;
		}
	}
}

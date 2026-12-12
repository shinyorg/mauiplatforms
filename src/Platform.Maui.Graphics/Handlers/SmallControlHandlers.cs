using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.MauiGraphics.Controls;
using Microsoft.Maui.Platform.MauiGraphics.Text;

namespace Microsoft.Maui.Platform.MauiGraphics.Handlers;

/// <summary>IndicatorView's dots: tap one to move the position.</summary>
public class MgIndicatorView : MgView
{
	public MgIndicatorView()
	{
		HandlesInput = true;
		Cursor = MgCursor.Hand;
	}

	public event EventHandler<int>? PositionTapped;

	public int Count { get; set; }
	public int Position { get; set; }
	public int MaximumVisible { get; set; } = int.MaxValue;
	public bool HideSingle { get; set; } = true;
	public double IndicatorSize { get; set; } = 6;
	public Paint? IndicatorColor { get; set; }
	public Paint? SelectedIndicatorColor { get; set; }
	public bool Square { get; set; }

	const double Spacing = 8;

	int Visible => Math.Min(Count, Math.Max(0, MaximumVisible));

	public override Size Measure(double widthConstraint, double heightConstraint)
	{
		if (Count == 0 || (Count == 1 && HideSingle))
			return Size.Zero;
		var size = Math.Max(IndicatorSize, 1);
		return new Size(Visible * size + (Visible - 1) * Spacing + 8, size + 8);
	}

	double StartX(double size) => (Width - (Visible * size + (Visible - 1) * Spacing)) / 2;

	protected override void OnDraw(MgCanvas canvas)
	{
		if (Count == 0 || (Count == 1 && HideSingle))
			return;
		var theme = MgTheme.Current;
		var size = Math.Max(IndicatorSize, 1);
		var x = StartX(size);
		var y = (Height - size) / 2;
		var paint = new RenderPaint { IsAntialias = true };
		for (var i = 0; i < Visible; i++)
		{
			var rect = new Rect(x + i * (size + Spacing), y, size, size);
			var selected = i == Position;
			var fill = selected ? SelectedIndicatorColor : IndicatorColor;
			if (!MgPaints.Apply(paint, fill, rect))
				paint.Color = selected ? theme.Primary : theme.OnSurfaceMuted.WithOpacity(0.4);
			if (Square)
				canvas.DrawRect(rect.ToRenderRect(), paint);
			else
				canvas.DrawOval(rect.ToRenderRect(), paint);
		}
	}

	protected override void OnPointerPressed(MgPointerEventArgs e) => e.Handled = true;

	protected override void OnPointerReleased(MgPointerEventArgs e)
	{
		var size = Math.Max(IndicatorSize, 1);
		var index = (int)Math.Floor((e.Position.X - StartX(size) + Spacing / 2) / (size + Spacing));
		if (index >= 0 && index < Visible)
			PositionTapped?.Invoke(this, index);
	}
}

public class IndicatorViewHandler : MgViewHandler<IIndicatorView, MgIndicatorView>
{
	public static IPropertyMapper<IIndicatorView, IndicatorViewHandler> Mapper =
		new PropertyMapper<IIndicatorView, IndicatorViewHandler>(MgViewHandler.ViewMapper)
		{
			[nameof(IIndicatorView.Count)] = MapAll,
			[nameof(IIndicatorView.Position)] = MapAll,
			[nameof(IIndicatorView.HideSingle)] = MapAll,
			[nameof(IIndicatorView.MaximumVisible)] = MapAll,
			[nameof(IIndicatorView.IndicatorSize)] = MapAll,
			[nameof(IIndicatorView.IndicatorColor)] = MapAll,
			[nameof(IIndicatorView.SelectedIndicatorColor)] = MapAll,
			[nameof(IIndicatorView.IndicatorsShape)] = MapAll,
		};

	public IndicatorViewHandler() : base(Mapper)
	{
	}

	protected override MgIndicatorView CreatePlatformView() => new();

	protected override void ConnectHandler(MgIndicatorView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.PositionTapped += OnTapped;
	}

	protected override void DisconnectHandler(MgIndicatorView platformView)
	{
		platformView.PositionTapped -= OnTapped;
		base.DisconnectHandler(platformView);
	}

	void OnTapped(object? sender, int position)
	{
		if (CurrentView is { } view)
			view.Position = position;
	}

	static void MapAll(IndicatorViewHandler handler, IIndicatorView view)
	{
		var node = handler.PlatformView;
		node.Count = view.Count;
		node.Position = view.Position;
		node.HideSingle = view.HideSingle;
		node.MaximumVisible = view.MaximumVisible;
		node.IndicatorSize = view.IndicatorSize;
		node.IndicatorColor = view.IndicatorColor;
		node.SelectedIndicatorColor = view.SelectedIndicatorColor;
		node.Square = view.IndicatorsShape is Microsoft.Maui.Controls.Shapes.Rectangle or Microsoft.Maui.Controls.Shapes.RoundRectangle;
		handler.InvalidateNativeMeasure();
		node.InvalidateLayout();
		node.Invalidate();
	}
}

/// <summary>A radio button: a ring with a dot and its content (text, or a view through a ControlTemplate).</summary>
public class MgRadioButtonView : MgToggleBase
{
	bool _isChecked;
	string _text = "";
	TextLayout? _layout;

	public MgRadioButtonView()
	{
		Semantics.Role = MgSemanticRole.RadioButton;
	}

	public event EventHandler? Checked;

	protected internal override string? SemanticText => _text;

	protected internal override bool? SemanticChecked => _isChecked;

	public Color? TextColor { get; set; }
	public Font Font { get; set; } = Font.Default;
	public Color? BorderColor { get; set; }

	public string Text
	{
		get => _text;
		set
		{
			_text = value ?? "";
			_layout = null;
			Invalidate();
		}
	}

	public bool IsChecked
	{
		get => _isChecked;
		set
		{
			if (_isChecked == value)
				return;
			_isChecked = value;
			AnimateTo(value ? 1 : 0, Root is not null);
		}
	}

	protected override void OnThemeChanged()
	{
		_layout = null;
		base.OnThemeChanged();
	}

	TextLayout Layout => _layout ??= new TextLayout(_text, TextStyle.From(Font, TextColor?.ToRender() ?? MgTheme.Current.OnSurface), new TextLayoutOptions());

	protected override void Activate()
	{
		if (_isChecked)
			return;
		IsChecked = true;
		Checked?.Invoke(this, EventArgs.Empty);
	}

	public override Size Measure(double widthConstraint, double heightConstraint)
	{
		var text = _text.Length > 0 ? Layout.Size : Size.Zero;
		return new Size(32 + (text.Width > 0 ? text.Width + 4 : 0), Math.Max(32, text.Height));
	}

	protected override void OnDraw(MgCanvas canvas)
	{
		var theme = MgTheme.Current;
		var opacity = EnabledOpacity(this);
		var center = new RenderPoint(16, (float)Height / 2);
		DrawHalo(canvas, center, 18, theme.Primary);
		var paint = new RenderPaint { IsAntialias = true, Style = RenderPaintStyle.Stroke, StrokeWidth = 2 };
		var p = (float)Progress;
		paint.Color = (BorderColor?.ToRender() ?? (p > 0.5 ? theme.Primary : theme.OnSurfaceMuted)).WithOpacity(opacity);
		canvas.DrawCircle(center, 9, paint);
		if (p > 0)
		{
			paint.Style = RenderPaintStyle.Fill;
			paint.Color = theme.Primary.WithOpacity(opacity);
			canvas.DrawCircle(center, 5 * p, paint);
		}
		if (_text.Length > 0)
			Layout.Draw(canvas, 36, (float)(Height - Layout.Size.Height) / 2, (float)Layout.Size.Width, opacity);
		if (IsFocused && Root?.ShowFocusRings == true)
			MgControlChrome.DrawFocusRing(canvas, new Rect(7, Height / 2 - 9, 18, 18), 9);
	}
}

/// <summary>
/// RadioButton. With a ControlTemplate (MAUI's default for non-string content), it's a templated view and the
/// ContentViewHandler draws it; without one, a drawn ring and text. Checking unchecks the group through MAUI.
/// </summary>
public class RadioButtonHandler : MgViewHandler<IRadioButton, MgRadioButtonView>
{
	public static IPropertyMapper<IRadioButton, RadioButtonHandler> Mapper =
		new PropertyMapper<IRadioButton, RadioButtonHandler>(MgViewHandler.ViewMapper)
		{
			[nameof(IRadioButton.IsChecked)] = (h, v) => h.PlatformView.IsChecked = v.IsChecked,
			[nameof(IContentView.Content)] = MapContent,
			[nameof(ITextStyle.TextColor)] = MapContent,
			[nameof(ITextStyle.Font)] = MapContent,
			[nameof(IButtonStroke.StrokeColor)] = (h, v) => { h.PlatformView.BorderColor = v.StrokeColor; h.PlatformView.Invalidate(); },
		};

	public RadioButtonHandler() : base(Mapper)
	{
	}

	protected override MgRadioButtonView CreatePlatformView() => new();

	protected override void ConnectHandler(MgRadioButtonView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.Checked += OnChecked;
	}

	protected override void DisconnectHandler(MgRadioButtonView platformView)
	{
		platformView.Checked -= OnChecked;
		base.DisconnectHandler(platformView);
	}

	void OnChecked(object? sender, EventArgs e)
	{
		if (CurrentView is { } view)
			view.IsChecked = true;
	}

	static void MapContent(RadioButtonHandler handler, IRadioButton view)
	{
		handler.PlatformView.Text = view is RadioButton radio ? radio.ContentAsString() : view.Content?.ToString() ?? "";
		if (view is ITextStyle style)
		{
			handler.PlatformView.TextColor = style.TextColor;
			handler.PlatformView.Font = style.Font;
		}
		handler.InvalidateNativeMeasure();
		handler.PlatformView.InvalidateLayout();
	}
}

/// <summary>A stepper: a pill with − and + halves.</summary>
public class MgStepperView : MgView
{
	// It draws its own focus indicator.
	protected internal override bool DrawsDefaultFocusRing => false;

	int _pressedHalf;

	public MgStepperView()
	{
		HandlesInput = true;
		IsFocusable = true;
		Cursor = MgCursor.Hand;
		Semantics.Role = MgSemanticRole.Stepper;
	}

	public event EventHandler<int>? Stepped;

	/// <summary>The stepper's value as assistive technology reads it (the handler keeps it current).</summary>
	public string? ValueText { get; set; }

	/// <summary>The stepper's range, value and interval as assistive technology sees them (the handler keeps it current).</summary>
	public MgSemanticRange? Range { get; set; }

	protected internal override string? SemanticValue => ValueText;

	protected internal override MgSemanticRange? SemanticRange => Range;

	/// <summary>A screen reader's adjustment: one step toward the asked value.</summary>
	protected internal override bool SemanticSetValue(double value)
	{
		if (Range is not { } range || value.Equals(range.Current))
			return false;
		var direction = value > range.Current ? 1 : -1;
		if (direction > 0 ? !CanIncrement : !CanDecrement)
			return false;
		Stepped?.Invoke(this, direction);
		return true;
	}

	public bool CanDecrement { get; set; } = true;
	public bool CanIncrement { get; set; } = true;

	public override Size Measure(double widthConstraint, double heightConstraint) => new(104, MgTheme.Current.ControlHeight);

	const double NaturalWidth = 104;

	/// <summary>The control draws at its natural width (start-aligned) when its frame is wider.</summary>
	Rect Control
	{
		get
		{
			var width = Math.Min(Width, NaturalWidth);
			return new Rect(IsRightToLeft ? Width - width : 0, 0, width, Height);
		}
	}

	protected override bool HitTestSelf(Point point) => Control.Contains(point);

	protected override void OnDraw(MgCanvas canvas)
	{
		var theme = MgTheme.Current;
		var opacity = IsEffectivelyEnabled ? 1 : theme.DisabledOpacity;
		var control = Control;
		var rect = control.Inflate(-0.5, -0.5);
		var shape = MgPaints.RoundRect(rect, theme.CornerRadius);
		var paint = new RenderPaint { IsAntialias = true, Color = theme.Surface };
		canvas.DrawRoundRect(shape, paint);
		var mid = (float)(control.X + control.Width / 2);
		// The state layer of the half under the press, or else under the pointer.
		var half = _pressedHalf != 0 ? _pressedHalf : _hoverHalf;
		var state = half == 0 ? 0 : theme.Controls.StateLayerOpacity(IsEffectivelyEnabled && CanStep(half), _pressedHalf != 0, _hoverHalf != 0);
		if (state > 0)
		{
			var save = canvas.Save();
			canvas.ClipRoundRect(shape, antialias: true);
			paint.Color = theme.OnSurface.WithOpacity(state);
			canvas.DrawRect(half < 0 ? (float)control.X : mid, 0, (float)control.Width / 2, (float)Height, paint);
			canvas.RestoreToCount(save);
		}
		paint.Style = RenderPaintStyle.Stroke;
		paint.StrokeWidth = 1;
		paint.Color = theme.Outline;
		canvas.DrawRoundRect(shape, paint);
		canvas.DrawLine(mid, 6, mid, (float)Height - 6, paint);

		paint.StrokeWidth = 2;
		paint.StrokeCap = RenderStrokeCap.Round;
		var cy = (float)Height / 2;
		var left = (float)(control.X + control.Width / 4);
		var right = (float)(control.X + control.Width * 3 / 4);
		paint.Color = theme.OnSurface.WithOpacity(opacity * (CanDecrement ? 1 : 0.38));
		canvas.DrawLine(left - 6, cy, left + 6, cy, paint);
		paint.Color = theme.OnSurface.WithOpacity(opacity * (CanIncrement ? 1 : 0.38));
		canvas.DrawLine(right - 6, cy, right + 6, cy, paint);
		canvas.DrawLine(right, cy - 6, right, cy + 6, paint);
		if (IsFocused && Root?.ShowFocusRings == true)
			MgControlChrome.DrawFocusRing(canvas, control, theme.CornerRadius);
	}

	int _hoverHalf;

	// It shows the pointer per half (see _hoverHalf), so entering and leaving repaint nothing by themselves.
	protected internal override bool DrawsPointerState => false;

	bool CanStep(int half) => half < 0 ? CanDecrement : CanIncrement;

	int HalfAt(Point p) => !Control.Contains(p) ? 0 : p.X < Control.X + Control.Width / 2 ? -1 : 1;

	void SetHoverHalf(int half)
	{
		if (_hoverHalf == half)
			return;
		_hoverHalf = half;
		Invalidate();
	}

	protected override void OnPointerMoved(MgPointerEventArgs e)
	{
		if (_pressedHalf == 0)
			SetHoverHalf(HalfAt(e.Position));
	}

	protected override void OnPointerExited(MgPointerEventArgs e) => SetHoverHalf(0);

	protected override void OnPointerPressed(MgPointerEventArgs e)
	{
		e.Handled = true;
		_pressedHalf = e.Position.X < Control.X + Control.Width / 2 ? -1 : 1;
		Invalidate();
	}

	protected override void OnPointerReleased(MgPointerEventArgs e)
	{
		var half = _pressedHalf;
		_pressedHalf = 0;
		_hoverHalf = e.Device == MgPointerDevice.Mouse ? HalfAt(e.Position) : 0;
		Invalidate();
		var inside = e.Position.X >= 0 && e.Position.Y >= 0 && e.Position.X <= Width && e.Position.Y <= Height;
		if (inside && half != 0)
			Stepped?.Invoke(this, half);
	}

	protected override void OnPointerCanceled(MgPointerEventArgs e)
	{
		_pressedHalf = 0;
		Invalidate();
	}

	protected override void OnKeyDown(MgKeyEventArgs e)
	{
		var direction = e.Key switch { "ArrowUp" or "ArrowRight" or "+" => 1, "ArrowDown" or "ArrowLeft" or "-" => -1, _ => 0 };
		if (direction != 0)
		{
			e.Handled = true;
			Stepped?.Invoke(this, direction);
		}
	}
}

public class StepperHandler : MgViewHandler<IStepper, MgStepperView>
{
	public static IPropertyMapper<IStepper, StepperHandler> Mapper =
		new PropertyMapper<IStepper, StepperHandler>(MgViewHandler.ViewMapper)
		{
			[nameof(IStepper.Value)] = MapLimits,
			[nameof(IStepper.Minimum)] = MapLimits,
			[nameof(IStepper.Maximum)] = MapLimits,
		};

	public StepperHandler() : base(Mapper)
	{
	}

	protected override MgStepperView CreatePlatformView() => new();

	protected override void ConnectHandler(MgStepperView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.Stepped += OnStepped;
	}

	protected override void DisconnectHandler(MgStepperView platformView)
	{
		platformView.Stepped -= OnStepped;
		base.DisconnectHandler(platformView);
	}

	void OnStepped(object? sender, int direction)
	{
		if (CurrentView is not { } view)
			return;
		view.Value = Math.Clamp(view.Value + direction * view.Interval, view.Minimum, view.Maximum);
	}

	static void MapLimits(StepperHandler handler, IStepper view)
	{
		handler.PlatformView.CanDecrement = view.Value > view.Minimum;
		handler.PlatformView.CanIncrement = view.Value < view.Maximum;
		handler.PlatformView.ValueText = view.Value.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);
		handler.PlatformView.Range = new MgSemanticRange(view.Minimum, view.Maximum, view.Value, view.Interval);
		handler.PlatformView.Invalidate();
	}
}

/// <summary>ImageButton: an image with the button's press feedback, stroke, corner radius and padding.</summary>
public class MgImageButtonView : MgImageView
{
	// Its look follows the pointer (a hover state layer, a darker outline) and the press.
	protected internal override bool DrawsPointerState => true;

	// It draws its own focus indicator.
	protected internal override bool DrawsDefaultFocusRing => false;

	public MgImageButtonView()
	{
		HandlesInput = true;
		IsFocusable = true;
		Cursor = MgCursor.Hand;
		Semantics.Role = MgSemanticRole.Button;
	}

	public event EventHandler? Pressed;
	public event EventHandler? Released;
	public event EventHandler? Clicked;

	public double CornerRadius { get; set; }
	public Color? StrokeColor { get; set; }
	public double StrokeThickness { get; set; }
	public Thickness Padding { get; set; }

	public override Size Measure(double widthConstraint, double heightConstraint)
	{
		var image = base.Measure(widthConstraint - Padding.HorizontalThickness, heightConstraint - Padding.VerticalThickness);
		return new Size(image.Width + Padding.HorizontalThickness, image.Height + Padding.VerticalThickness);
	}

	protected override void ClipChildren(MgCanvas canvas)
	{
	}

	protected override Rect? ChildClipBounds => null;

	protected override void OnDraw(MgCanvas canvas)
	{
		var save = canvas.Save();
		var shape = MgPaints.RoundRect(Bounds, CornerRadius);
		if (CornerRadius > 0)
			canvas.ClipRoundRect(shape, antialias: true);
		canvas.Translate((float)Padding.Left, (float)Padding.Top);
		DrawImageIn(canvas, new Rect(0, 0, Math.Max(0, Width - Padding.HorizontalThickness), Math.Max(0, Height - Padding.VerticalThickness)));
		canvas.RestoreToCount(save);

		var state = MgControlChrome.StateLayer(this);
		if (state > 0)
		{
			var wash = new RenderPaint { IsAntialias = true, Color = MgTheme.Current.OnSurface.WithOpacity(state) };
			canvas.DrawRoundRect(shape, wash);
		}
		if (StrokeColor is not null && StrokeThickness > 0)
		{
			var stroke = new RenderPaint { IsAntialias = true, Style = RenderPaintStyle.Stroke, StrokeWidth = (float)StrokeThickness, Color = StrokeColor.ToRender() };
			var inset = StrokeThickness / 2;
			var inner = MgPaints.RoundRect(Bounds.Inflate(-inset, -inset), Math.Max(0, CornerRadius - inset));
			canvas.DrawRoundRect(inner, stroke);
		}
		if (IsFocused && Root?.ShowFocusRings == true)
			MgControlChrome.DrawFocusRing(canvas, Bounds, CornerRadius);
	}

	protected override void OnPointerPressed(MgPointerEventArgs e)
	{
		e.Handled = true;
		Pressed?.Invoke(this, EventArgs.Empty);
	}

	protected override void OnPointerReleased(MgPointerEventArgs e)
	{
		Released?.Invoke(this, EventArgs.Empty);
		if (e.Position.X >= 0 && e.Position.Y >= 0 && e.Position.X <= Width && e.Position.Y <= Height && IsEffectivelyEnabled)
			Clicked?.Invoke(this, EventArgs.Empty);
	}

	protected override void OnPointerCanceled(MgPointerEventArgs e) => Released?.Invoke(this, EventArgs.Empty);

	protected override void OnKeyDown(MgKeyEventArgs e)
	{
		if (e.Key is " " or "Enter")
		{
			e.Handled = true;
			Pressed?.Invoke(this, EventArgs.Empty);
			Released?.Invoke(this, EventArgs.Empty);
			Clicked?.Invoke(this, EventArgs.Empty);
		}
	}
}

public class ImageButtonHandler : MgViewHandler<IImageButton, MgImageButtonView>
{
	public static IPropertyMapper<IImageButton, ImageButtonHandler> Mapper =
		new PropertyMapper<IImageButton, ImageButtonHandler>(MgViewHandler.ViewMapper)
		{
			[nameof(IImage.Aspect)] = (h, v) => h.PlatformView.Aspect = v.Aspect,
			[nameof(IImageSourcePart.Source)] = MapSource,
			[nameof(IButtonStroke.CornerRadius)] = MapStroke,
			[nameof(IButtonStroke.StrokeColor)] = MapStroke,
			[nameof(IButtonStroke.StrokeThickness)] = MapStroke,
			[nameof(IPadding.Padding)] = (h, v) => { h.PlatformView.Padding = v.Padding; h.InvalidateNativeMeasure(); h.PlatformView.InvalidateLayout(); },
		};

	public ImageButtonHandler() : base(Mapper)
	{
	}

	CancellationTokenSource? _load;

	protected override MgImageButtonView CreatePlatformView() => new();

	protected override void ConnectHandler(MgImageButtonView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.Pressed += OnPressed;
		platformView.Released += OnReleased;
		platformView.Clicked += OnClicked;
	}

	protected override void DisconnectHandler(MgImageButtonView platformView)
	{
		platformView.Pressed -= OnPressed;
		platformView.Released -= OnReleased;
		platformView.Clicked -= OnClicked;
		_load?.Cancel();
		base.DisconnectHandler(platformView);
	}

	void OnPressed(object? sender, EventArgs e) => CurrentView?.Pressed();
	void OnReleased(object? sender, EventArgs e) => CurrentView?.Released();
	void OnClicked(object? sender, EventArgs e) => CurrentView?.Clicked();

	static void MapStroke(ImageButtonHandler handler, IImageButton view)
	{
		handler.PlatformView.CornerRadius = view.CornerRadius;
		handler.PlatformView.StrokeColor = view.StrokeColor;
		handler.PlatformView.StrokeThickness = view.StrokeThickness;
		handler.PlatformView.Invalidate();
	}

	static void MapSource(ImageButtonHandler handler, IImageButton view)
	{
		handler._load?.Cancel();
		var cts = handler._load = new CancellationTokenSource();
		view.UpdateIsLoading(true);
		_ = LoadAsync();

		async Task LoadAsync()
		{
			var (bitmap, scale) = await MgImages.LoadAsync(view.Source, null, cts.Token);
			if (cts.IsCancellationRequested)
				return;
			handler.PlatformView.ImageScale = scale;
			handler.PlatformView.Image = bitmap;
			handler.InvalidateNativeMeasure();
			handler.PlatformView.InvalidateLayout();
			view.UpdateIsLoading(false);
		}
	}
}

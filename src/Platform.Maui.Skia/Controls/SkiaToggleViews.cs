using Microsoft.Maui.Graphics;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia.Controls;

/// <summary>Shared behavior of small interactive controls: focusable, click to activate, Space to toggle, an animated 0..1 state.</summary>
public abstract class SkiaToggleBase : SkiaView
{
	// Its look follows the pointer (a hover state layer, a darker outline) and the press.
	protected internal override bool DrawsPointerState => true;

	// It draws its own focus indicator.
	protected internal override bool DrawsDefaultFocusRing => false;

	double _progress;
	double _target;
	TimeSpan _animationStart = TimeSpan.MinValue;
	double _animationFrom;

	protected SkiaToggleBase()
	{
		HandlesInput = true;
		IsFocusable = true;
		Cursor = SkiaCursor.Hand;
	}

	/// <summary>0..1, animating towards the checked state.</summary>
	protected double Progress => _progress;

	protected void AnimateTo(double target, bool animated)
	{
		_target = target;
		if (!animated || Root is null)
		{
			_progress = target;
			Invalidate();
			return;
		}
		_animationFrom = _progress;
		_animationStart = TimeSpan.MinValue;
		RequestAnimationFrame(Step);
	}

	void Step(TimeSpan now)
	{
		if (_animationStart == TimeSpan.MinValue)
			_animationStart = now;
		var t = Math.Clamp((now - _animationStart).TotalMilliseconds / 150, 0, 1);
		_progress = _animationFrom + (_target - _animationFrom) * (1 - Math.Pow(1 - t, 3));
		Invalidate();
		if (t < 1)
			RequestAnimationFrame(Step);
	}

	protected abstract void Activate();

	protected override void OnPointerPressed(SkiaPointerEventArgs e)
	{
		if (e.Buttons == SkiaPointerButtons.Primary || e.Device != SkiaPointerDevice.Mouse)
			e.Handled = true;
	}

	protected override void OnPointerReleased(SkiaPointerEventArgs e)
	{
		var inside = e.Position.X >= 0 && e.Position.Y >= 0 && e.Position.X <= Width && e.Position.Y <= Height;
		if (inside && IsEffectivelyEnabled)
			Activate();
	}

	protected override void OnKeyDown(SkiaKeyEventArgs e)
	{
		if (e.Key == " " && !e.IsRepeat)
		{
			e.Handled = true;
			Activate();
		}
	}

	protected static float EnabledOpacity(SkiaView view) => view.IsEffectivelyEnabled ? 1 : SkiaTheme.Current.DisabledOpacity;

	/// <summary>The hover/press halo around a control's knob, as Material draws it.</summary>
	protected void DrawHalo(SKCanvas canvas, SKPoint center, float radius, SKColor color)
	{
		var alpha = SkiaControlChrome.StateLayer(this);
		if (alpha <= 0)
			return;
		using var paint = new SKPaint { IsAntialias = true, Color = color.WithOpacity(alpha) };
		canvas.DrawCircle(center, radius, paint);
	}
}

public class SkiaCheckBoxView : SkiaToggleBase
{
	bool _isChecked;

	public SkiaCheckBoxView()
	{
		Semantics.Role = SkiaSemanticRole.CheckBox;
	}

	public event EventHandler<bool>? CheckedChanged;

	public Color? Color { get; set; }

	protected internal override bool? SemanticChecked => IsChecked;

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

	protected override void Activate()
	{
		IsChecked = !IsChecked;
		CheckedChanged?.Invoke(this, IsChecked);
	}

	public override Size Measure(double widthConstraint, double heightConstraint)
	{
		var size = SkiaTheme.Current.Controls.CheckBoxViewSize;
		return new(size, size);
	}

	protected override void OnDraw(SKCanvas canvas)
	{
		var theme = SkiaTheme.Current;
		var style = theme.Controls;
		var accent = Color?.ToSK() ?? style.CheckBoxColor ?? theme.Primary;
		var opacity = EnabledOpacity(this);
		var center = new SKPoint((float)Width / 2, (float)Height / 2);
		// The Material halo shows hover and press; without it (UIKit) the pointer's hover still gets a faint one.
		if (style.CheckBoxHalo || !IsPressed)
			DrawHalo(canvas, center, 18, accent);

		var size = style.CheckBoxSize;
		var box = new SKRect(center.X - size / 2, center.Y - size / 2, center.X + size / 2, center.Y + size / 2);
		var circle = style.CheckBoxShape == SkiaCheckBoxShape.Circle;
		var p = (float)Progress;
		var outlineColor = style.CheckBoxOutlineFollowsColor ? accent : style.CheckBoxUncheckedColor ?? theme.OnSurfaceMuted;

		using var paint = new SKPaint { IsAntialias = true };
		if (p > 0)
		{
			paint.Color = accent.WithOpacity(opacity * Math.Min(1, p * 2));
			if (circle)
				canvas.DrawCircle(center, size / 2, paint);
			else
				canvas.DrawRoundRect(box, 3, 3, paint);
		}
		// A UIKit check box keeps its tinted ring when checked; a Material one fades the outline into the fill.
		var outlineAlpha = style.CheckBoxOutlineFollowsColor ? 1 : 1 - p;
		if (outlineAlpha > 0)
		{
			paint.Style = SKPaintStyle.Stroke;
			paint.StrokeWidth = 2;
			paint.Color = outlineColor.WithOpacity(opacity * outlineAlpha);
			if (circle)
				canvas.DrawCircle(center, size / 2 - 1, paint);
			else
				canvas.DrawRoundRect(new SKRect(box.Left + 1, box.Top + 1, box.Right - 1, box.Bottom - 1), 2, 2, paint);
		}
		if (p > 0)
		{
			// The check draws itself in as the box fills.
			using var checkBuilder = new SKPathBuilder();
			if (circle)
			{
				// MauiCheckBox's check mark, in a circle of side size - 2 (its unit path, offset as UIKit draws it).
				var d = size - 2;
				var x0 = box.Left + 1 + 0.05f * d;
				var y0 = box.Top + 1 + 0.1f * d;
				checkBuilder.MoveTo(x0 + 0.15f * d, y0 + 0.42f * d);
				checkBuilder.LineTo(x0 + 0.33f * d, y0 + 0.6f * d);
				checkBuilder.LineTo(x0 + 0.72f * d, y0 + 0.22f * d);
			}
			else
			{
				checkBuilder.MoveTo(box.Left + 4, box.MidY);
				checkBuilder.LineTo(box.Left + 7.5f, box.MidY + 3.5f);
				checkBuilder.LineTo(box.Right - 4, box.Top + 5);
			}
			using var check = checkBuilder.Detach();
			using var measure = new SKPathMeasure(check);
			using var partialBuilder = new SKPathBuilder();
			measure.GetSegment(0, measure.Length * p, partialBuilder, true);
			using var partial = partialBuilder.Detach();
			paint.Style = SKPaintStyle.Stroke;
			paint.StrokeWidth = circle ? Math.Max(1, 0.077f * (size - 2)) : 2;
			paint.StrokeCap = SKStrokeCap.Round;
			paint.StrokeJoin = SKStrokeJoin.Round;
			paint.Color = (style.CheckMarkColor ?? theme.OnPrimary).WithOpacity(opacity);
			canvas.DrawPath(partial, paint);
		}
	}

	protected override void OnDrawOverlay(SKCanvas canvas)
	{
		if (!IsFocused || Root?.ShowFocusRings != true)
			return;
		var style = SkiaTheme.Current.Controls;
		var half = style.CheckBoxSize / 2;
		var radius = style.CheckBoxShape == SkiaCheckBoxShape.Circle ? half : 3;
		SkiaControlChrome.DrawFocusRing(canvas, new Rect(Width / 2 - half, Height / 2 - half, half * 2, half * 2), radius);
	}
}

public class SkiaSwitchView : SkiaToggleBase
{
	bool _isOn;

	public SkiaSwitchView()
	{
		Semantics.Role = SkiaSemanticRole.Switch;
	}

	public event EventHandler<bool>? Toggled;

	public Color? TrackColor { get; set; }
	public Color? ThumbColor { get; set; }

	protected internal override bool? SemanticChecked => IsOn;

	public bool IsOn
	{
		get => _isOn;
		set
		{
			if (_isOn == value)
				return;
			_isOn = value;
			AnimateTo(value ? 1 : 0, Root is not null);
		}
	}

	protected override void Activate()
	{
		IsOn = !IsOn;
		Toggled?.Invoke(this, IsOn);
	}

	public override Size Measure(double widthConstraint, double heightConstraint)
	{
		var style = SkiaTheme.Current.Controls;
		return new(style.SwitchWidth, style.SwitchHeight);
	}

	/// <summary>
	/// The track, in the view. A view wider than the switch (HorizontalOptions Fill in a wide slot) places it as the
	/// platform's switch does (<see cref="SkiaControlStyle.SwitchFillAlignment"/>): at the start on iOS, at the end on
	/// Android; a narrower one centers it.
	/// </summary>
	SKRect Track(SkiaControlStyle style)
	{
		var width = style.SwitchWidth;
		var height = style.SwitchHeight;
		var spare = (float)Width - width;
		var atEnd = style.SwitchFillAlignment == Primitives.LayoutAlignment.End;
		var left = spare <= 0 || style.SwitchFillAlignment == Primitives.LayoutAlignment.Center ? spare / 2
			: atEnd != IsRightToLeft ? spare
			: 0;
		var top = ((float)Height - height) / 2;
		return new SKRect(left, top, left + width, top + height);
	}

	protected override void OnDraw(SKCanvas canvas)
	{
		var theme = SkiaTheme.Current;
		var style = theme.Controls;
		var opacity = EnabledOpacity(this);
		var p = (float)Progress;
		var track = Track(style);
		// MAUI's TrackColor is OnColor while on and OffColor while off.
		var onColor = (IsOn ? TrackColor?.ToSK() : null) ?? style.SwitchOnColor ?? theme.Primary;
		var offColor = (IsOn ? null : TrackColor?.ToSK()) ?? style.SwitchOffColor ?? theme.SurfaceVariant;
		var visualP = IsRightToLeft ? 1 - p : p;

		if (style.SwitchShape == SkiaSwitchShape.Cupertino)
		{
			DrawCupertino(canvas, track, onColor, offColor, p, visualP, opacity, style);
			return;
		}

		var radius = track.Height / 2;
		using var paint = new SKPaint { IsAntialias = true };
		paint.Color = Lerp(offColor, onColor, p).WithOpacity(opacity);
		canvas.DrawRoundRect(track, radius, radius, paint);
		if (p < 1)
		{
			paint.Style = SKPaintStyle.Stroke;
			paint.StrokeWidth = 2;
			paint.Color = theme.OnSurfaceMuted.WithOpacity(opacity * (1 - p));
			canvas.DrawRoundRect(new SKRect(track.Left + 1, track.Top + 1, track.Right - 1, track.Bottom - 1), radius - 1, radius - 1, paint);
			paint.Style = SKPaintStyle.Fill;
		}

		var thumb = radius / 2 + radius / 4 * p + (IsPressed ? 2 : 0);
		var center = new SKPoint(track.Left + radius + (track.Width - radius * 2) * visualP, track.MidY);
		DrawHalo(canvas, center, radius + 4, onColor);
		paint.Color = (ThumbColor?.ToSK() ?? style.SwitchThumbColor ?? Lerp(theme.OnSurfaceMuted, theme.OnPrimary, p)).WithOpacity(opacity);
		canvas.DrawCircle(center, thumb, paint);
	}

	// A UISwitch: a filled pill (no outline), the on color growing over the off track, a white thumb (a circle with a soft
	// shadow before iOS 26, a capsule without one since) that widens while pressed.
	void DrawCupertino(SKCanvas canvas, SKRect track, SKColor onColor, SKColor offColor, float p, float visualP, float opacity, SkiaControlStyle style)
	{
		var radius = track.Height / 2;
		using var paint = new SKPaint { IsAntialias = true };
		// WithOpacity scales the color's own alpha (a translucent off track keeps its alpha, not its square).
		paint.Color = offColor.WithOpacity(opacity * (1 - p));
		canvas.DrawRoundRect(track, radius, radius, paint);
		if (p > 0)
		{
			paint.Color = onColor.WithOpacity(opacity * p);
			canvas.DrawRoundRect(track, radius, radius, paint);
		}

		const float inset = 2;
		var thumbHeight = track.Height - inset * 2;
		var thumbWidth = (style.SwitchThumbWidth > 0 ? style.SwitchThumbWidth : thumbHeight) + (IsPressed ? 7 : 0);
		var travel = track.Width - inset * 2 - thumbWidth;
		var left = track.Left + inset + travel * visualP;
		var thumb = new SKRect(left, track.Top + inset, left + thumbWidth, track.Top + inset + thumbHeight);
		var thumbColor = ThumbColor?.ToSK() ?? style.SwitchThumbColor ?? SKColors.White;

		if (style.SwitchThumbShadow)
		{
			using var shadow = new SKPaint { IsAntialias = true, Color = SKColors.Black.WithOpacity(0.15 * opacity) };
			shadow.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 3);
			canvas.DrawRoundRect(new SKRect(thumb.Left, thumb.Top + 3, thumb.Right, thumb.Bottom + 3), thumbHeight / 2, thumbHeight / 2, shadow);
			shadow.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 0.5f);
			shadow.Color = SKColors.Black.WithOpacity(0.06 * opacity);
			canvas.DrawRoundRect(new SKRect(thumb.Left - 0.5f, thumb.Top, thumb.Right + 0.5f, thumb.Bottom + 1), thumbHeight / 2, thumbHeight / 2, shadow);
		}
		paint.Color = thumbColor.WithOpacity(opacity);
		canvas.DrawRoundRect(thumb, thumbHeight / 2, thumbHeight / 2, paint);

		// Hover (an iPad pointer, a mouse): a faint wash of the label color over the whole switch.
		if (IsPointerOver && !IsPressed && IsEffectivelyEnabled && style.HoverLayerOpacity > 0)
		{
			paint.Color = SkiaTheme.Current.OnSurface.WithOpacity(style.HoverLayerOpacity);
			canvas.DrawRoundRect(track, radius, radius, paint);
		}
	}

	static SKColor Lerp(SKColor a, SKColor b, float t) => new(
		(byte)(a.Red + (b.Red - a.Red) * t),
		(byte)(a.Green + (b.Green - a.Green) * t),
		(byte)(a.Blue + (b.Blue - a.Blue) * t),
		(byte)(a.Alpha + (b.Alpha - a.Alpha) * t));

	protected override void OnDrawOverlay(SKCanvas canvas)
	{
		if (!IsFocused || Root?.ShowFocusRings != true)
			return;
		var track = Track(SkiaTheme.Current.Controls);
		SkiaControlChrome.DrawFocusRing(canvas, new Rect(track.Left, track.Top, track.Width, track.Height), track.Height / 2);
	}
}

public class SkiaSliderView : SkiaView
{
	// It draws its own focus indicator.
	protected internal override bool DrawsDefaultFocusRing => false;

	double _value;
	double _minimum;
	double _maximum = 1;
	bool _dragging;

	public SkiaSliderView()
	{
		HandlesInput = true;
		IsFocusable = true;
		Cursor = SkiaCursor.Hand;
		Semantics.Role = SkiaSemanticRole.Slider;
	}

	public event EventHandler<double>? ValueChanged;
	public event EventHandler? DragStarted;
	public event EventHandler? DragCompleted;

	public Color? MinimumTrackColor { get; set; }
	public Color? MaximumTrackColor { get; set; }
	public Color? ThumbColor { get; set; }

	public double Minimum { get => _minimum; set => Set(ref _minimum, value); }
	public double Maximum { get => _maximum; set => Set(ref _maximum, value); }

	protected internal override string? SemanticValue => _value.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);
	public double Value { get => _value; set => Set(ref _value, value); }

	protected internal override SkiaSemanticRange? SemanticRange => new(_minimum, _maximum, _value);

	protected internal override bool SemanticSetValue(double value)
	{
		Change(value);
		return true;
	}

	double Fraction => _maximum > _minimum ? Math.Clamp((_value - _minimum) / (_maximum - _minimum), 0, 1) : 0;

	const float ThumbRadius = 10;

	public override Size Measure(double widthConstraint, double heightConstraint)
		=> new(double.IsFinite(widthConstraint) ? Math.Max(100, widthConstraint) : 200, 40);

	void SetFromPosition(double x)
	{
		var track = Width - 2 * ThumbRadius;
		var fraction = track <= 0 ? 0 : Math.Clamp((x - ThumbRadius) / track, 0, 1);
		if (IsRightToLeft)
			fraction = 1 - fraction;
		Change(_minimum + fraction * (_maximum - _minimum));
	}

	void Change(double value)
	{
		value = Math.Clamp(value, Math.Min(_minimum, _maximum), Math.Max(_minimum, _maximum));
		if (value.Equals(_value))
			return;
		Value = value;
		ValueChanged?.Invoke(this, value);
	}

	protected override void OnPointerPressed(SkiaPointerEventArgs e)
	{
		e.Handled = true;
		_dragging = true;
		Invalidate();
		DragStarted?.Invoke(this, EventArgs.Empty);
		SetFromPosition(e.Position.X);
	}

	protected override void OnPointerMoved(SkiaPointerEventArgs e)
	{
		if (_dragging)
			SetFromPosition(e.Position.X);
		else
			ThumbHovered = OverThumb(e.Position);
	}

	protected override void OnPointerExited(SkiaPointerEventArgs e) => ThumbHovered = false;

	bool _thumbHovered;

	/// <summary>True while the pointer hovers the thumb (the slider highlights its thumb, not the whole track).</summary>
	public bool ThumbHovered
	{
		get => _thumbHovered;
		private set
		{
			if (_thumbHovered == value)
				return;
			_thumbHovered = value;
			Invalidate();
		}
	}

	// The thumb hovers how Material's handle does: within the halo around it.
	const float HaloRadius = 20;

	float ThumbX
	{
		get
		{
			var left = ThumbRadius;
			var right = (float)Width - ThumbRadius;
			var fraction = (float)(IsRightToLeft ? 1 - Fraction : Fraction);
			return left + (right - left) * fraction;
		}
	}

	bool OverThumb(Point p)
	{
		var dx = p.X - ThumbX;
		var dy = p.Y - Height / 2;
		return dx * dx + dy * dy <= HaloRadius * HaloRadius;
	}

	// Only the thumb shows the pointer: entering the slider elsewhere repaints nothing.
	protected internal override bool DrawsPointerState => false;

	protected override void OnPointerReleased(SkiaPointerEventArgs e)
	{
		EndDrag();
		ThumbHovered = e.Device == SkiaPointerDevice.Mouse && OverThumb(e.Position);
	}

	protected override void OnPointerCanceled(SkiaPointerEventArgs e) => EndDrag();

	void EndDrag()
	{
		if (!_dragging)
			return;
		_dragging = false;
		Invalidate();
		DragCompleted?.Invoke(this, EventArgs.Empty);
	}

	protected override void OnKeyDown(SkiaKeyEventArgs e)
	{
		var step = (_maximum - _minimum) / 20;
		var direction = e.Key switch
		{
			"ArrowRight" or "ArrowUp" => 1,
			"ArrowLeft" or "ArrowDown" => -1,
			_ => 0,
		};
		if (IsRightToLeft && e.Key is "ArrowRight" or "ArrowLeft")
			direction = -direction;
		if (direction != 0)
		{
			Change(_value + direction * step);
			e.Handled = true;
		}
		else if (e.Key is "Home" or "End")
		{
			Change(e.Key == "Home" ? _minimum : _maximum);
			e.Handled = true;
		}
	}

	protected override void OnDraw(SKCanvas canvas)
	{
		var theme = SkiaTheme.Current;
		var opacity = IsEffectivelyEnabled ? 1 : theme.DisabledOpacity;
		var y = (float)Height / 2;
		var left = ThumbRadius;
		var right = (float)Width - ThumbRadius;
		var x = ThumbX;
		var accent = MinimumTrackColor?.ToSK() ?? theme.Primary;

		using var paint = new SKPaint { IsAntialias = true, StrokeCap = SKStrokeCap.Round, StrokeWidth = 4 };
		paint.Color = (MaximumTrackColor?.ToSK() ?? theme.SurfaceVariant).WithOpacity(opacity);
		canvas.DrawLine(IsRightToLeft ? left : x, y, IsRightToLeft ? x : right, y, paint);
		paint.Color = accent.WithOpacity(opacity);
		canvas.DrawLine(IsRightToLeft ? x : left, y, IsRightToLeft ? right : x, y, paint);

		var halo = theme.Controls.StateLayerOpacity(IsEffectivelyEnabled, _dragging, _thumbHovered);
		if (halo > 0)
		{
			using var haloPaint = new SKPaint { IsAntialias = true, Color = accent.WithOpacity(halo) };
			canvas.DrawCircle(x, y, HaloRadius, haloPaint);
		}
		paint.Color = (ThumbColor?.ToSK() ?? accent).WithOpacity(opacity);
		canvas.DrawCircle(x, y, ThumbRadius, paint);

		if (IsFocused && Root?.ShowFocusRings == true)
			SkiaControlChrome.DrawFocusRing(canvas, new Rect(x - ThumbRadius, y - ThumbRadius, ThumbRadius * 2, ThumbRadius * 2), ThumbRadius);
	}
}

public class SkiaProgressView : SkiaView
{
	double _progress;

	public SkiaProgressView()
	{
		Semantics.Role = SkiaSemanticRole.ProgressBar;
	}

	public double Progress { get => _progress; set => Set(ref _progress, Math.Clamp(value, 0, 1)); }

	protected internal override string? SemanticValue => _progress.ToString("P0", System.Globalization.CultureInfo.CurrentCulture);

	protected internal override SkiaSemanticRange? SemanticRange => new(0, 1, _progress);
	public Color? ProgressColor { get; set; }

	public override Size Measure(double widthConstraint, double heightConstraint)
		=> new(double.IsFinite(widthConstraint) ? widthConstraint : 200, 8);

	protected override void OnDraw(SKCanvas canvas)
	{
		var theme = SkiaTheme.Current;
		var y = (float)Height / 2;
		var bar = new SKRect(0, y - 2, (float)Width, y + 2);
		using var paint = new SKPaint { IsAntialias = true, Color = theme.SurfaceVariant };
		canvas.DrawRoundRect(bar, 2, 2, paint);
		paint.Color = ProgressColor?.ToSK() ?? theme.Primary;
		var filled = (float)(Width * _progress);
		if (filled > 0)
		{
			var rect = IsRightToLeft ? new SKRect(bar.Right - filled, bar.Top, bar.Right, bar.Bottom) : new SKRect(0, bar.Top, filled, bar.Bottom);
			canvas.DrawRoundRect(rect, 2, 2, paint);
		}
	}
}

public class SkiaActivityIndicatorView : SkiaView
{
	bool _isRunning;
	double _angle;
	TimeSpan _last = TimeSpan.MinValue;

	public SkiaActivityIndicatorView()
	{
		Semantics.Role = SkiaSemanticRole.ProgressBar;
	}

	// An indeterminate progress bar, busy while it runs.
	protected internal override bool SemanticIsBusy => _isRunning;

	protected internal override string? SemanticText => _isRunning ? "In progress" : null;

	public Color? Color { get; set; }

	public bool IsRunning
	{
		get => _isRunning;
		set
		{
			if (_isRunning == value)
				return;
			_isRunning = value;
			_last = TimeSpan.MinValue;
			if (value)
				RequestAnimationFrame(Spin);
			Invalidate();
		}
	}

	protected override void OnAttached()
	{
		base.OnAttached();
		if (_isRunning)
			RequestAnimationFrame(Spin);
	}

	void Spin(TimeSpan now)
	{
		if (!_isRunning || Root is null || !IsVisible)
			return;
		if (_last != TimeSpan.MinValue)
			_angle = (_angle + (now - _last).TotalSeconds * 300) % 360;
		_last = now;
		Invalidate();
		RequestAnimationFrame(Spin);
	}

	public override Size Measure(double widthConstraint, double heightConstraint) => new(40, 40);

	protected override void OnDraw(SKCanvas canvas)
	{
		if (!_isRunning)
			return;
		var size = (float)Math.Min(Width, Height) - 8;
		if (size <= 0)
			return;
		var rect = SKRect.Create(((float)Width - size) / 2, ((float)Height - size) / 2, size, size);
		using var paint = new SKPaint
		{
			IsAntialias = true,
			Style = SKPaintStyle.Stroke,
			StrokeWidth = Math.Max(2, size / 10),
			StrokeCap = SKStrokeCap.Round,
			Color = Color?.ToSK() ?? SkiaTheme.Current.Primary,
		};
		// The arc grows and shrinks as it turns.
		var sweep = 60 + 200 * (float)Math.Abs(Math.Sin(_angle * Math.PI / 360));
		using var builder = new SKPathBuilder();
		builder.AddArc(rect, (float)_angle * 2, sweep);
		using var path = builder.Detach();
		canvas.DrawPath(path, paint);
	}
}

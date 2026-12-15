#if DRAWN
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Drawn;

namespace SampleGallery.Pages;

/// <summary>
/// A control written once on Platform.Maui.Drawn and run unchanged by every drawn backend (Skia, Impeller,
/// Maui.Graphics) and, through UseDrawnNative, by stock .NET MAUI.
/// </summary>
public class DrawnControlPage : ContentPage
{
	public DrawnControlPage()
	{
		Title = "Drawn Control";

		var readout = new Label { FontSize = 14, HorizontalOptions = LayoutOptions.Center, AutomationId = "DrawnKnobReadout" };
		var knob = new DrawnKnob { WidthRequest = 180, HeightRequest = 180, HorizontalOptions = LayoutOptions.Center, AutomationId = "DrawnKnob" };
		SemanticProperties.SetDescription(knob, "Volume");
		knob.ValueChanged += (_, _) =>
		{
			readout.Text = $"Value {knob.Value:F0}";
			// For tests/browser/drawn-controls.mjs.
			Console.WriteLine($"[drawn-knob] value {knob.Value:F0} focused {knob.IsFocused}");
		};
		readout.Text = $"Value {knob.Value:F0}";

		var reset = new Button { Text = "Reset to 50", HorizontalOptions = LayoutOptions.Center };
		reset.Clicked += (_, _) => knob.Value = 50;

		Content = new ScrollView
		{
			Content = new VerticalStackLayout
			{
				Padding = 24,
				Spacing = 16,
				Children =
				{
					new Label
					{
						Text = "DrawnKnob is a DrawnView: one class, drawn through Microsoft.Maui.Graphics' ICanvas, with "
							+ "pointer, wheel, keyboard, focus, cursor and screen reader support from the drawn controls layer. "
							+ $"This backend: {DrawnPlatform.CurrentOrNull?.Backend ?? "none"}.",
						FontSize = 13,
					},
					knob,
					readout,
					new Label
					{
						Text = "Drag around the knob, scroll over it, or Tab to it and use the arrow keys, Home and End.",
						FontSize = 12,
						TextColor = Colors.Gray,
						HorizontalTextAlignment = TextAlignment.Center,
					},
					reset,
				},
			},
		};
	}
}

/// <summary>A rotary knob from 0 to 100: the sample's write-once drawn control.</summary>
public class DrawnKnob : DrawnView
{
	public static readonly BindableProperty ValueProperty = BindableProperty.Create(
		nameof(Value), typeof(double), typeof(DrawnKnob), 50.0,
		coerceValue: static (_, value) => Math.Clamp((double)value, 0, 100),
		propertyChanged: static (bindable, _, _) => ((DrawnKnob)bindable).OnValueChanged());

	public static readonly BindableProperty AccentColorProperty = BindableProperty.Create(
		nameof(AccentColor), typeof(Color), typeof(DrawnKnob), Color.FromArgb("#4F7CFF"),
		propertyChanged: static (bindable, _, _) => ((DrawnKnob)bindable).Invalidate());

	const float StartAngle = 135f;
	const float Sweep = 270f;

	bool _dragging;
	bool _hovered;
	double _glow;
	double _glowTarget;
	bool _animating;

	public DrawnKnob()
	{
		IsFocusable = true;
		Cursor = DrawnCursor.Hand;
		SemanticRole = DrawnSemanticRole.Slider;
	}

	public double Value
	{
		get => (double)GetValue(ValueProperty);
		set => SetValue(ValueProperty, value);
	}

	public Color AccentColor
	{
		get => (Color)GetValue(AccentColorProperty);
		set => SetValue(AccentColorProperty, value);
	}

	public event EventHandler? ValueChanged;

	void OnValueChanged()
	{
		Invalidate();
		ValueChanged?.Invoke(this, EventArgs.Empty);
	}

	protected override Size GetNaturalSize(double widthConstraint, double heightConstraint) => new(120, 120);

	protected override void OnDraw(ICanvas canvas, RectF bounds)
	{
		var size = Math.Min(bounds.Width, bounds.Height);
		var cx = bounds.Center.X;
		var cy = bounds.Center.Y;
		var radius = size / 2 - 14;
		if (radius <= 0)
			return;

		var accent = AccentColor;
		var arc = new RectF(cx - radius, cy - radius, radius * 2, radius * 2);

		// The glow: hover and focus fade it in.
		if (_glow > 0)
		{
			canvas.FillColor = accent.WithAlpha((float)(0.18 * _glow));
			canvas.FillCircle(cx, cy, radius + 10);
		}

		// Track, then the value's arc (Maui.Graphics angles run counter-clockwise from 3 o'clock).
		canvas.StrokeLineCap = LineCap.Round;
		canvas.StrokeSize = 10;
		canvas.StrokeColor = Colors.Gray.WithAlpha(0.25f);
		canvas.DrawArc(arc, -StartAngle, -(StartAngle + Sweep), true, false);
		var end = StartAngle + Sweep * (float)(Value / 100);
		if (Value > 0)
		{
			canvas.StrokeColor = accent;
			canvas.DrawArc(arc, -StartAngle, -end, true, false);
		}

		// The cap and its pointer.
		var cap = radius - 18;
		canvas.FillColor = _dragging ? accent.WithLuminosity(0.9f) : Color.FromArgb("#F4F6FB");
		canvas.SetShadow(new SizeF(0, 2), 6, Colors.Black.WithAlpha(0.25f));
		canvas.FillCircle(cx, cy, cap);
		canvas.SetShadow(SizeF.Zero, 0, null);
		var angle = end * MathF.PI / 180;
		canvas.StrokeColor = accent;
		canvas.StrokeSize = 4;
		canvas.DrawLine(cx + MathF.Cos(angle) * cap * 0.35f, cy + MathF.Sin(angle) * cap * 0.35f, cx + MathF.Cos(angle) * cap * 0.85f, cy + MathF.Sin(angle) * cap * 0.85f);

		canvas.FontColor = Colors.Black;
		canvas.FontSize = 22;
		canvas.DrawString($"{Value:F0}", new RectF(cx - cap, cy + cap * 0.15f, cap * 2, cap * 0.7f), HorizontalAlignment.Center, VerticalAlignment.Center);
	}

	// ── Input ─────────────────────────────────────────────────────────────

	protected override void OnPointerPressed(DrawnPointerEventArgs e)
	{
		_dragging = true;
		SetValueFrom(e.Position);
		e.Handled = true;
	}

	protected override void OnPointerMoved(DrawnPointerEventArgs e)
	{
		if (!_dragging)
			return;
		SetValueFrom(e.Position);
		e.Handled = true;
	}

	protected override void OnPointerReleased(DrawnPointerEventArgs e) => EndDrag();

	protected override void OnPointerCanceled(DrawnPointerEventArgs e) => EndDrag();

	void EndDrag()
	{
		_dragging = false;
		Invalidate();
	}

	protected override void OnPointerEntered(DrawnPointerEventArgs e)
	{
		_hovered = true;
		AnimateGlow();
	}

	protected override void OnPointerExited(DrawnPointerEventArgs e)
	{
		_hovered = false;
		AnimateGlow();
	}

	protected override void OnPointerWheel(DrawnPointerEventArgs e)
	{
		var delta = Math.Abs(e.WheelDelta.Y) >= Math.Abs(e.WheelDelta.X) ? e.WheelDelta.Y : e.WheelDelta.X;
		if (delta == 0)
			return;
		Value += e.WheelPrecise ? delta / 4 : Math.Sign(delta) * 2;
		e.Handled = true;
	}

	protected override void OnKeyDown(DrawnKeyEventArgs e)
	{
		var step = e.Shift ? 10 : 1;
		switch (e.Key)
		{
			case "ArrowUp" or "ArrowRight":
				Value += step;
				break;
			case "ArrowDown" or "ArrowLeft":
				Value -= step;
				break;
			case "Home":
				Value = 0;
				break;
			case "End":
				Value = 100;
				break;
			default:
				return;
		}
		e.Handled = true;
	}

	protected override void OnFocusChanged(bool focused) => AnimateGlow();

	protected override string? SemanticValue => $"{Value:F0}";

	protected override bool OnSemanticAction(DrawnSemanticAction action)
	{
		switch (action)
		{
			case DrawnSemanticAction.Increment:
				Value += 5;
				return true;
			case DrawnSemanticAction.Decrement:
				Value -= 5;
				return true;
			default:
				return false;
		}
	}

	/// <summary>The value at a point: its angle around the centre, along the 270° track.</summary>
	void SetValueFrom(Point position)
	{
		var dx = position.X - Width / 2;
		var dy = position.Y - Height / 2;
		var degrees = Math.Atan2(dy, dx) * 180 / Math.PI;
		var along = (degrees - StartAngle + 360) % 360;
		// The gap at the bottom snaps to the nearer end.
		if (along > Sweep)
			along = along - Sweep < (360 - Sweep) / 2 ? Sweep : 0;
		Value = Math.Round(along / Sweep * 100);
	}

	// ── Animation ─────────────────────────────────────────────────────────

	void AnimateGlow()
	{
		_glowTarget = _hovered || IsFocused ? 1 : 0;
		if (_animating)
			return;
		_animating = true;
		RequestAnimationFrame(Step);
	}

	void Step(TimeSpan _)
	{
		_glow += Math.Sign(_glowTarget - _glow) * 0.12;
		var done = Math.Abs(_glowTarget - _glow) < 0.12;
		if (done)
			_glow = _glowTarget;
		Invalidate();
		if (done)
			_animating = false;
		else
			RequestAnimationFrame(Step);
	}
}
#endif

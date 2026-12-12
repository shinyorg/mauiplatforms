using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia.Text;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia.Controls;

/// <summary>
/// A push button: a filled rounded rectangle (the theme's primary color unless the app sets a background) with a
/// label and an optional image, hover/press/focus states, and Space/Enter activation.
/// </summary>
public class SkiaButtonView : SkiaView
{
	// Its look follows the pointer (a hover state layer, a darker outline) and the press.
	protected internal override bool DrawsPointerState => true;

	// It draws its own focus indicator.
	protected internal override bool DrawsDefaultFocusRing => false;

	string _text = "";
	TextStyle? _style;
	Color? _textColor;
	Font _font = Font.Default;
	double _characterSpacing;
	Thickness _padding = new(16, 8);
	double _cornerRadius = -1;
	Paint? _stroke;
	double _strokeThickness;
	SKImage? _image;
	double _imageSpacing = 8;
	LineBreakMode _lineBreakMode = LineBreakMode.NoWrap;
	readonly TextLayoutCache _cache = new();

	public SkiaButtonView()
	{
		HandlesInput = true;
		IsFocusable = true;
		Cursor = SkiaCursor.Hand;
		Semantics.Role = SkiaSemanticRole.Button;
	}

	public event EventHandler? Pressed;
	public event EventHandler? Released;
	public event EventHandler? Clicked;

	public string Text { get => _text; set { if (_text != value) { _text = value ?? ""; TextChanged(); } } }

	protected internal override string? SemanticText => _text;
	public Color? TextColor { get => _textColor; set { _textColor = value; TextChanged(); } }
	public Font Font { get => _font; set { _font = value; TextChanged(); } }
	public double CharacterSpacing { get => _characterSpacing; set { _characterSpacing = value; TextChanged(); } }
	public LineBreakMode LineBreakMode { get => _lineBreakMode; set { _lineBreakMode = value; TextChanged(); } }
	public Thickness Padding { get => _padding; set { _padding = value; Invalidate(); } }

	/// <summary>Corner radius; negative for the theme's.</summary>
	public double CornerRadius { get => _cornerRadius; set => Set(ref _cornerRadius, value); }
	public Paint? Stroke { get => _stroke; set => SetRef(ref _stroke, value); }
	public double StrokeThickness { get => _strokeThickness; set => Set(ref _strokeThickness, value); }
	public SKImage? Image { get => _image; set { _image = value; Invalidate(); InvalidateLayout(); } }

	/// <summary>True when the app set a background: draw it instead of the theme's fill.</summary>
	bool HasCustomBackground => Background is not null && !Background.IsNullOrEmpty();

	protected override void OnThemeChanged()
	{
		base.OnThemeChanged();
		TextChanged();
	}

	void TextChanged()
	{
		_style = null;
		_cache.Clear();
		Invalidate();
	}

	SKColor ForegroundColor => _textColor?.ToSK() ?? (HasCustomBackground ? SkiaTheme.Current.OnSurface : SkiaTheme.Current.OnPrimary);

	TextStyle Style => _style ??= TextStyle.From(_font, ForegroundColor, _characterSpacing);

	TextLayout Layout(double width)
		=> _cache.Get([new TextSpan(_text, Style)], Style, new TextLayoutOptions { LineBreakMode = _lineBreakMode, Alignment = TextAlignment.Center }, (float)width);

	/// <summary>The scale the image was rasterized at (font glyphs and SVGs are drawn larger than their size in points).</summary>
	public double ImageScale { get; set; } = 1;

	Size ImageSize => _image is null ? Size.Zero : new Size(_image.Width / ImageScale, _image.Height / ImageScale);

	public override Size Measure(double widthConstraint, double heightConstraint)
	{
		var image = ImageSize;
		var imageWidth = image.Width > 0 ? image.Width + (_text.Length > 0 ? _imageSpacing : 0) : 0;
		var text = _text.Length > 0 ? Layout(widthConstraint - _padding.HorizontalThickness - imageWidth).Size : Size.Zero;
		var height = Math.Max(text.Height, image.Height) + _padding.VerticalThickness;
		return new Size(text.Width + imageWidth + _padding.HorizontalThickness, Math.Max(height, SkiaTheme.Current.ControlHeight));
	}

	protected override void DrawBackground(SKCanvas canvas)
	{
		var theme = SkiaTheme.Current;
		var radius = _cornerRadius >= 0 ? _cornerRadius : theme.CornerRadius;
		var bounds = Bounds;
		using var shape = SkiaPaints.RoundRect(bounds, radius);
		var opacity = IsEffectivelyEnabled ? 1 : theme.DisabledOpacity;

		using var fill = new SKPaint { IsAntialias = true };
		if (HasCustomBackground)
			SkiaPaints.Apply(fill, Background, bounds);
		else
			fill.Color = theme.Primary;
		fill.Color = fill.Color.WithOpacity(opacity);
		canvas.DrawRoundRect(shape, fill);

		// State layer: a translucent wash of the foreground color, as Material does.
		var state = SkiaControlChrome.StateLayer(this);
		if (state > 0)
		{
			using var wash = new SKPaint { IsAntialias = true, Color = ForegroundColor.WithOpacity(state) };
			canvas.DrawRoundRect(shape, wash);
		}

		if (_stroke is not null && _strokeThickness > 0)
		{
			using var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = (float)_strokeThickness };
			if (SkiaPaints.Apply(stroke, _stroke, bounds))
			{
				var inset = (float)_strokeThickness / 2;
				using var inner = SkiaPaints.RoundRect(bounds.Inflate(-inset, -inset), Math.Max(0, radius - inset));
				canvas.DrawRoundRect(inner, stroke);
			}
		}
	}

	protected override void OnDraw(SKCanvas canvas)
	{
		var opacity = IsEffectivelyEnabled ? 1f : SkiaTheme.Current.DisabledOpacity;
		var content = new Rect(_padding.Left, _padding.Top, Width - _padding.HorizontalThickness, Height - _padding.VerticalThickness);
		var image = ImageSize;
		var imageWidth = image.Width > 0 ? image.Width + (_text.Length > 0 ? _imageSpacing : 0) : 0;
		var layout = _text.Length > 0 ? Layout(content.Width - imageWidth) : null;
		var total = (layout?.Size.Width ?? 0) + imageWidth;
		var x = content.X + (content.Width - total) / 2;

		if (_image is not null)
		{
			var y = content.Y + (content.Height - image.Height) / 2;
			using var paint = new SKPaint { Color = SKColors.White.WithOpacity(opacity) };
			canvas.DrawImage(_image, new SKRect((float)x, (float)y, (float)(x + image.Width), (float)(y + image.Height)), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
			x += imageWidth;
		}

		if (layout is not null)
		{
			var y = content.Y + (content.Height - layout.Size.Height) / 2;
			layout.Draw(canvas, (float)x, (float)y, (float)layout.Size.Width, opacity);
		}
	}

	protected override void OnDrawOverlay(SKCanvas canvas)
	{
		if (IsFocused && Root?.ShowFocusRings == true)
			SkiaControlChrome.DrawFocusRing(canvas, Bounds, _cornerRadius >= 0 ? _cornerRadius : SkiaTheme.Current.CornerRadius);
	}

	protected override void OnPointerPressed(SkiaPointerEventArgs e)
	{
		if (e.Buttons != SkiaPointerButtons.Primary && e.Device == SkiaPointerDevice.Mouse)
			return;
		e.Handled = true;
		Pressed?.Invoke(this, EventArgs.Empty);
	}

	protected override void OnPointerReleased(SkiaPointerEventArgs e)
	{
		Released?.Invoke(this, EventArgs.Empty);
		var inside = e.Position.X >= 0 && e.Position.Y >= 0 && e.Position.X <= Width && e.Position.Y <= Height;
		if (inside && IsEffectivelyEnabled)
			Clicked?.Invoke(this, EventArgs.Empty);
	}

	protected override void OnPointerCanceled(SkiaPointerEventArgs e) => Released?.Invoke(this, EventArgs.Empty);

	protected override void OnKeyDown(SkiaKeyEventArgs e)
	{
		if (e.Key is " " or "Enter" && !e.IsRepeat)
		{
			e.Handled = true;
			Pressed?.Invoke(this, EventArgs.Empty);
			Released?.Invoke(this, EventArgs.Empty);
			Clicked?.Invoke(this, EventArgs.Empty);
		}
	}
}

/// <summary>Drawing shared by the controls.</summary>
public static class SkiaControlChrome
{
	/// <summary>
	/// The opacity of a control's state layer (its content color washed over it): pressed, hovered, or 0 when neither or
	/// disabled, from the theme's <see cref="SkiaControlStyle"/>.
	/// </summary>
	public static double StateLayer(SkiaView view)
		=> SkiaTheme.Current.Controls.StateLayerOpacity(view.IsEffectivelyEnabled, view.IsPressed, view.IsPointerOver);

	public static void DrawFocusRing(SKCanvas canvas, Rect bounds, double radius)
	{
		var theme = SkiaTheme.Current;
		var width = theme.FocusRingWidth;
		using var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = width, Color = theme.Primary };
		var outset = width / 2 + 1.5;
		using var ring = SkiaPaints.RoundRect(bounds.Inflate(outset, outset), radius + outset);
		canvas.DrawRoundRect(ring, paint);
	}
}

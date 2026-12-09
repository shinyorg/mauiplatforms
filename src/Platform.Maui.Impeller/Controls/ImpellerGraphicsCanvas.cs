using System.Numerics;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Text;
using Microsoft.Maui.Platform.Impeller.Text;
using GraphicsImage = Microsoft.Maui.Graphics.IImage;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>Microsoft.Maui.Graphics' drawing state for <see cref="ImpellerGraphicsCanvas"/>: the paints, font and shadow.</summary>
public sealed class ImpellerGraphicsCanvasState : CanvasState
{
	public ImpellerGraphicsCanvasState()
	{
	}

	public ImpellerGraphicsCanvasState(ImpellerGraphicsCanvasState prototype) : base(prototype)
	{
		FillColor = prototype.FillColor;
		FillShader = prototype.FillShader;
		StrokeColor = prototype.StrokeColor;
		FontColor = prototype.FontColor;
		Font = prototype.Font;
		FontSize = prototype.FontSize;
		Alpha = prototype.Alpha;
		BlendMode = prototype.BlendMode;
		StrokeWidth = prototype.StrokeWidth;
		MiterLimit = prototype.MiterLimit;
		LineCap = prototype.LineCap;
		LineJoin = prototype.LineJoin;
		Dash = prototype.Dash;
		Shadow = prototype.Shadow;
	}

	public RenderColor FillColor = RenderColors.White;
	public RenderShader? FillShader;
	public RenderColor StrokeColor = RenderColors.Black;
	public RenderColor FontColor = RenderColors.Black;
	public IFont? Font;
	public float FontSize = 12;
	public float Alpha = 1;
	public RenderBlendMode BlendMode = RenderBlendMode.SrcOver;
	public float StrokeWidth = 1;
	public float MiterLimit = 10;
	public RenderStrokeCap LineCap;
	public RenderStrokeJoin LineJoin;
	public RenderPathEffect? Dash;
	public RenderImageFilter? Shadow;

	public RenderPaint FillPaint() => new()
	{
		IsAntialias = true,
		Color = FillShader is null ? FillColor.WithOpacity(Alpha) : RenderColors.Black.WithOpacity(Alpha),
		Shader = FillShader,
		BlendMode = BlendMode,
		ImageFilter = Shadow,
	};

	public RenderPaint StrokePaint() => new()
	{
		IsAntialias = true,
		Style = RenderPaintStyle.Stroke,
		Color = StrokeColor.WithOpacity(Alpha),
		StrokeWidth = StrokeWidth,
		StrokeMiter = MiterLimit,
		StrokeCap = LineCap,
		StrokeJoin = LineJoin,
		PathEffect = Dash,
		BlendMode = BlendMode,
		ImageFilter = Shadow,
	};
}

sealed class ImpellerGraphicsCanvasStateService : ICanvasStateService<ImpellerGraphicsCanvasState>
{
	public ImpellerGraphicsCanvasState CreateNew(object context) => new();

	public ImpellerGraphicsCanvasState CreateCopy(ImpellerGraphicsCanvasState prototype) => new(prototype);
}

sealed class ImpellerStringSizeService : IStringSizeService
{
	public SizeF GetStringSize(string value, IFont font, float fontSize)
		=> ImpellerGraphicsCanvas.Measure(value, font, fontSize, float.PositiveInfinity);

	public SizeF GetStringSize(string value, IFont font, float fontSize, HorizontalAlignment horizontalAlignment, VerticalAlignment verticalAlignment)
		=> GetStringSize(value, font, fontSize);
}

/// <summary>
/// Microsoft.Maui.Graphics' <see cref="ICanvas"/> over an <see cref="ImpellerCanvas"/>: what GraphicsView drawables,
/// shapes and third-party chart and gauge controls draw with. Text goes through the backend's own layout (shaping,
/// fallback fonts, bidi), images through <see cref="ImpellerGraphicsImage"/>.
/// </summary>
public sealed class ImpellerGraphicsCanvas : AbstractCanvas<ImpellerGraphicsCanvasState>
{
	ImpellerCanvas? _canvas;

	public ImpellerGraphicsCanvas() : base(new ImpellerGraphicsCanvasStateService(), new ImpellerStringSizeService())
	{
	}

	/// <summary>The canvas drawn on; set around each IDrawable.Draw.</summary>
	public ImpellerCanvas? Canvas
	{
		get => _canvas;
		set
		{
			_canvas = value;
			ResetState();
		}
	}

	ImpellerCanvas C => _canvas ?? throw new InvalidOperationException("ImpellerGraphicsCanvas.Canvas isn't set.");

	public override void SaveState()
	{
		base.SaveState();
		_canvas?.Save();
	}

	public override bool RestoreState()
	{
		_canvas?.Restore();
		return base.RestoreState();
	}

	// ── State setters ─────────────────────────────────────────────────────

	public override Color FillColor
	{
		set
		{
			CurrentState.FillColor = value.ToRender(RenderColors.White);
			CurrentState.FillShader = null;
		}
	}

	public override Color FontColor { set => CurrentState.FontColor = value.ToRender(RenderColors.Black); }

	public override IFont Font { set => CurrentState.Font = value; }

	public override float FontSize { set => CurrentState.FontSize = value; }

	public override float Alpha { set => CurrentState.Alpha = Math.Clamp(value, 0, 1); }

	public override bool Antialias { set { } }

	public override BlendMode BlendMode { set => CurrentState.BlendMode = ToRender(value); }

	protected override float PlatformStrokeSize { set => CurrentState.StrokeWidth = value; }

	public override float MiterLimit { set => CurrentState.MiterLimit = value; }

	public override Color StrokeColor { set => CurrentState.StrokeColor = value.ToRender(RenderColors.Black); }

	public override LineCap StrokeLineCap
	{
		set => CurrentState.LineCap = value switch
		{
			LineCap.Round => RenderStrokeCap.Round,
			LineCap.Square => RenderStrokeCap.Square,
			_ => RenderStrokeCap.Butt,
		};
	}

	public override LineJoin StrokeLineJoin
	{
		set => CurrentState.LineJoin = value switch
		{
			LineJoin.Round => RenderStrokeJoin.Round,
			LineJoin.Bevel => RenderStrokeJoin.Bevel,
			_ => RenderStrokeJoin.Miter,
		};
	}

	protected override void PlatformSetStrokeDashPattern(float[] strokePattern, float strokeDashOffset, float strokeSize)
	{
		if (strokePattern is null || strokePattern.Length < 2)
		{
			CurrentState.Dash = null;
			return;
		}
		var pattern = strokePattern.Length % 2 == 0 ? strokePattern : [.. strokePattern, .. strokePattern];
		var scaled = pattern.Select(p => Math.Max(0.01f, p * Math.Max(1, strokeSize))).ToArray();
		CurrentState.Dash = RenderPathEffect.CreateDash(scaled, strokeDashOffset * Math.Max(1, strokeSize));
	}

	public override void SetFillPaint(Paint paint, RectF rectangle)
	{
		var target = new RenderPaint();
		if (ImpellerPaints.Apply(target, paint, rectangle))
		{
			CurrentState.FillColor = target.Color;
			CurrentState.FillShader = target.Shader;
		}
		else
		{
			CurrentState.FillColor = RenderColors.Transparent;
			CurrentState.FillShader = null;
		}
	}

	public override void SetShadow(SizeF offset, float blur, Color color)
	{
		CurrentState.Shadow = color is null || color.Alpha <= 0
			? null
			: RenderImageFilter.CreateDropShadow(offset.Width, offset.Height, blur / 2, blur / 2, color.ToRender());
	}

	// ── Shapes ────────────────────────────────────────────────────────────

	protected override void PlatformDrawLine(float x1, float y1, float x2, float y2) => C.DrawLine(x1, y1, x2, y2, CurrentState.StrokePaint());

	protected override void PlatformDrawArc(float x, float y, float width, float height, float startAngle, float endAngle, bool clockwise, bool close)
		=> C.DrawPath(ArcPath(x, y, width, height, startAngle, endAngle, clockwise, close), CurrentState.StrokePaint());

	public override void FillArc(float x, float y, float width, float height, float startAngle, float endAngle, bool clockwise)
		=> C.DrawPath(ArcPath(x, y, width, height, startAngle, endAngle, clockwise, close: true), CurrentState.FillPaint());

	static RenderPath ArcPath(float x, float y, float width, float height, float startAngle, float endAngle, bool clockwise, bool close)
	{
		var arc = new PathF();
		arc.AddArc(x, y, x + width, y + height, startAngle, endAngle, clockwise);
		if (close)
			arc.Close();
		return RenderPath.FromPathF(arc);
	}

	protected override void PlatformDrawRectangle(float x, float y, float width, float height)
		=> C.DrawRect(RenderRect.Create(x, y, width, height), CurrentState.StrokePaint());

	public override void FillRectangle(float x, float y, float width, float height)
		=> C.DrawRect(RenderRect.Create(x, y, width, height), CurrentState.FillPaint());

	protected override void PlatformDrawRoundedRectangle(float x, float y, float width, float height, float cornerRadius)
		=> C.DrawRoundRect(RenderRect.Create(x, y, width, height), cornerRadius, cornerRadius, CurrentState.StrokePaint());

	public override void FillRoundedRectangle(float x, float y, float width, float height, float cornerRadius)
		=> C.DrawRoundRect(RenderRect.Create(x, y, width, height), cornerRadius, cornerRadius, CurrentState.FillPaint());

	protected override void PlatformDrawEllipse(float x, float y, float width, float height)
		=> C.DrawOval(RenderRect.Create(x, y, width, height), CurrentState.StrokePaint());

	public override void FillEllipse(float x, float y, float width, float height)
		=> C.DrawOval(RenderRect.Create(x, y, width, height), CurrentState.FillPaint());

	protected override void PlatformDrawPath(PathF path) => C.DrawPath(RenderPath.FromPathF(path), CurrentState.StrokePaint());

	public override void FillPath(PathF path, WindingMode windingMode)
	{
		var p = RenderPath.FromPathF(path);
		p.FillType = windingMode == WindingMode.EvenOdd ? RenderPathFillType.EvenOdd : RenderPathFillType.Winding;
		C.DrawPath(p, CurrentState.FillPaint());
	}

	// ── Clips and transforms ──────────────────────────────────────────────

	public override void SubtractFromClip(float x, float y, float width, float height)
		=> C.ClipRect(RenderRect.Create(x, y, width, height), RenderClipOperation.Difference);

	public override void ClipPath(PathF path, WindingMode windingMode = WindingMode.NonZero)
	{
		var p = RenderPath.FromPathF(path);
		p.FillType = windingMode == WindingMode.EvenOdd ? RenderPathFillType.EvenOdd : RenderPathFillType.Winding;
		C.ClipPath(p, RenderClipOperation.Intersect, true);
	}

	public override void ClipRectangle(float x, float y, float width, float height) => C.ClipRect(RenderRect.Create(x, y, width, height));

	protected override void PlatformRotate(float degrees, float radians, float x, float y) => C.RotateDegrees(degrees, x, y);

	protected override void PlatformRotate(float degrees, float radians) => C.RotateDegrees(degrees);

	protected override void PlatformScale(float fx, float fy) => C.Scale(fx, fy);

	protected override void PlatformTranslate(float tx, float ty) => C.Translate(tx, ty);

	protected override void PlatformConcatenateTransform(Matrix3x2 transform)
		=> C.Concat(new RenderMatrix(transform.M11, transform.M21, transform.M31, transform.M12, transform.M22, transform.M32, 0, 0, 1));

	// ── Images ────────────────────────────────────────────────────────────

	public override void DrawImage(GraphicsImage image, float x, float y, float width, float height)
	{
		var paint = new RenderPaint { IsAntialias = true, Color = RenderColors.Black.WithOpacity(CurrentState.Alpha), BlendMode = CurrentState.BlendMode, ImageFilter = CurrentState.Shadow };
		var dest = RenderRect.Create(x, y, width, height);
		var sampling = new RenderSamplingOptions(RenderFilterMode.Linear, RenderMipmapMode.Linear);
		switch (image)
		{
			case ImpellerGraphicsImage own when own.Image is { } render:
				C.DrawImage(render, dest, sampling, paint);
				break;
			case not null:
				// Another backend's image: draw its pixels through PNG.
				using (var stream = new MemoryStream())
				{
					image.Save(stream);
					using var decoded = RenderImage.FromEncodedData(stream.ToArray());
					if (decoded is not null)
						C.DrawImage(decoded, dest, sampling, paint);
				}
				break;
		}
	}

	// ── Text ──────────────────────────────────────────────────────────────

	TextStyle Style(IFont? font, float size, RenderColor color) => new()
	{
		FontFamily = string.IsNullOrEmpty(font?.Name) ? null : font!.Name,
		FontWeight = font?.Weight ?? 400,
		Italic = font?.StyleType is FontStyleType.Italic or FontStyleType.Oblique,
		FontSize = size > 0 ? size : 12,
		Color = color,
		AutoScale = false,
	};

	internal static SizeF Measure(string value, IFont? font, float size, float maxWidth)
	{
		var style = new TextStyle
		{
			FontFamily = string.IsNullOrEmpty(font?.Name) ? null : font!.Name,
			FontWeight = font?.Weight ?? 400,
			Italic = font?.StyleType is FontStyleType.Italic or FontStyleType.Oblique,
			FontSize = size > 0 ? size : 12,
			AutoScale = false,
		};
		var layout = new TextLayout(value ?? "", style, new TextLayoutOptions { MaxWidth = maxWidth });
		return new SizeF((float)layout.Size.Width, (float)layout.Size.Height);
	}

	/// <summary>One line with its baseline at <paramref name="y"/>, aligned on <paramref name="x"/>.</summary>
	public override void DrawString(string value, float x, float y, HorizontalAlignment horizontalAlignment)
	{
		if (string.IsNullOrEmpty(value))
			return;
		var layout = new TextLayout(value, Style(CurrentState.Font, CurrentState.FontSize, CurrentState.FontColor), new TextLayoutOptions { LineBreakMode = LineBreakMode.NoWrap });
		var width = (float)layout.Size.Width;
		var left = horizontalAlignment switch
		{
			HorizontalAlignment.Center => x - width / 2,
			HorizontalAlignment.Right => x - width,
			_ => x,
		};
		var baseline = layout.Lines.Count > 0 ? layout.Lines[0].Baseline : 0;
		layout.Draw(C, left, y - baseline, width, CurrentState.Alpha);
	}

	public override void DrawString(string value, float x, float y, float width, float height, HorizontalAlignment horizontalAlignment,
		VerticalAlignment verticalAlignment, TextFlow textFlow = TextFlow.ClipBounds, float lineSpacingAdjustment = 0)
	{
		if (string.IsNullOrEmpty(value))
			return;
		var alignment = horizontalAlignment switch
		{
			HorizontalAlignment.Center => TextAlignment.Center,
			HorizontalAlignment.Right => TextAlignment.End,
			_ => TextAlignment.Start,
		};
		var layout = new TextLayout(value, Style(CurrentState.Font, CurrentState.FontSize, CurrentState.FontColor), new TextLayoutOptions
		{
			MaxWidth = width > 0 ? width : float.PositiveInfinity,
			Alignment = alignment,
		});
		var textHeight = (float)layout.Size.Height + lineSpacingAdjustment * Math.Max(0, layout.Lines.Count - 1);
		var top = verticalAlignment switch
		{
			VerticalAlignment.Center => y + (height - textHeight) / 2,
			VerticalAlignment.Bottom => y + height - textHeight,
			_ => y,
		};
		var save = C.Save();
		if (textFlow == TextFlow.ClipBounds)
			C.ClipRect(RenderRect.Create(x, y, width, height));
		layout.Draw(C, x, top, width, CurrentState.Alpha);
		C.RestoreToCount(save);
	}

	public override void DrawText(IAttributedText value, float x, float y, float width, float height)
		=> DrawString(value?.Text ?? "", x, y, width, height, HorizontalAlignment.Left, VerticalAlignment.Top);

	static RenderBlendMode ToRender(BlendMode mode) => mode switch
	{
		BlendMode.Multiply => RenderBlendMode.Multiply,
		BlendMode.Screen => RenderBlendMode.Screen,
		BlendMode.Overlay => RenderBlendMode.Overlay,
		BlendMode.Darken => RenderBlendMode.Darken,
		BlendMode.Lighten => RenderBlendMode.Lighten,
		BlendMode.ColorDodge => RenderBlendMode.ColorDodge,
		BlendMode.ColorBurn => RenderBlendMode.ColorBurn,
		BlendMode.SoftLight => RenderBlendMode.SoftLight,
		BlendMode.HardLight => RenderBlendMode.HardLight,
		BlendMode.Difference => RenderBlendMode.Difference,
		BlendMode.Exclusion => RenderBlendMode.Exclusion,
		BlendMode.Hue => RenderBlendMode.Hue,
		BlendMode.Saturation => RenderBlendMode.Saturation,
		BlendMode.Color => RenderBlendMode.Color,
		BlendMode.Luminosity => RenderBlendMode.Luminosity,
		BlendMode.Clear => RenderBlendMode.Clear,
		BlendMode.Copy => RenderBlendMode.Src,
		BlendMode.SourceIn => RenderBlendMode.SrcIn,
		BlendMode.SourceOut => RenderBlendMode.SrcOut,
		BlendMode.SourceAtop => RenderBlendMode.SrcATop,
		BlendMode.DestinationOver => RenderBlendMode.DstOver,
		BlendMode.DestinationIn => RenderBlendMode.DstIn,
		BlendMode.DestinationOut => RenderBlendMode.DstOut,
		BlendMode.DestinationAtop => RenderBlendMode.DstATop,
		BlendMode.Xor => RenderBlendMode.Xor,
		BlendMode.PlusDarker => RenderBlendMode.Multiply,
		BlendMode.PlusLighter => RenderBlendMode.Plus,
		_ => RenderBlendMode.SrcOver,
	};
}

/// <summary>Microsoft.Maui.Graphics' <see cref="IImage"/> for this backend: decoded pixels the canvas draws as a texture.</summary>
public sealed class ImpellerGraphicsImage : GraphicsImage
{
	public ImpellerGraphicsImage(RenderImage image) => Image = image;

	public RenderImage? Image { get; private set; }

	public float Width => Image?.Width ?? 0;

	public float Height => Image?.Height ?? 0;

	public GraphicsImage Downsize(float maxWidthOrHeight, bool disposeOriginal = false) => this;

	public GraphicsImage Downsize(float maxWidth, float maxHeight, bool disposeOriginal = false) => this;

	public GraphicsImage Resize(float width, float height, ResizeMode resizeMode = ResizeMode.Fit, bool disposeOriginal = false) => this;

	public void Save(Stream stream, ImageFormat format = ImageFormat.Png, float quality = 1)
	{
		if (Image?.Bitmap is not { } bitmap)
			return;
		var bytes = format == ImageFormat.Png
			? bitmap.EncodePng()
			: ImpellerImaging.Codec?.Encode(bitmap, RenderImageFormat.Jpeg, (int)Math.Round(quality * 100)) ?? bitmap.EncodePng();
		stream.Write(bytes);
	}

	public Task SaveAsync(Stream stream, ImageFormat format = ImageFormat.Png, float quality = 1)
	{
		Save(stream, format, quality);
		return Task.CompletedTask;
	}

	public GraphicsImage ToPlatformImage() => this;

	public void Draw(ICanvas canvas, RectF dirtyRect) => canvas.DrawImage(this, dirtyRect.X, dirtyRect.Y, dirtyRect.Width, dirtyRect.Height);

	public void Dispose()
	{
		Image?.Dispose();
		Image = null;
	}
}

/// <summary>Microsoft.Maui.Graphics' image loading for this backend: the host's codec decodes.</summary>
public sealed class ImpellerImageLoadingService : IImageLoadingService
{
	public GraphicsImage FromStream(Stream stream, ImageFormat format = ImageFormat.Png)
	{
		using var memory = new MemoryStream();
		stream.CopyTo(memory);
		var image = RenderImage.FromEncodedData(memory.ToArray()) ?? throw new InvalidOperationException("The image couldn't be decoded.");
		return new ImpellerGraphicsImage(image);
	}
}

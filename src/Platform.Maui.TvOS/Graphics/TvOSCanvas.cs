using System.Numerics;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS;

/// <summary>
/// A Microsoft.Maui.Graphics <see cref="ICanvas"/> that draws with CoreGraphics into a <see cref="CGContext"/>.
/// Microsoft.Maui.Graphics ships no tvOS build (NuGet resolves its platform-neutral one, which has no
/// <c>PlatformCanvas</c>), so GraphicsView drawables on Apple TV draw through this.
/// <para>
/// Coordinates are MAUI's: y grows downwards, angles are degrees. The context is expected to be y-down too, as
/// UIKit sets it up for <c>UIView.Draw</c> and <c>UIGraphicsImageRenderer</c>.
/// </para>
/// <para>
/// State lives in two places. Everything CoreGraphics keeps in its graphics state (transform, clip, line width, cap,
/// join, miter limit, alpha, blend mode, antialiasing, shadow) is set on the context as it changes and saved and
/// restored with it. What has to be resolved at draw time (stroke and fill colours, the fill paint, the dash
/// pattern, which scales with the stroke size, and the font) is kept in <see cref="State"/> on a parallel stack.
/// </para>
/// </summary>
public sealed class TvOSCanvas : ICanvas
{
    internal const float DefaultFontSize = 12;

    static readonly CGColorSpace Srgb = CGColorSpace.CreateSrgb()!;

    readonly Stack<State> _states = new();
    CGContext _context;
    State _state = new();

    sealed record State
    {
        public float StrokeSize { get; set; } = 1;
        public float[]? DashPattern { get; set; }
        public float DashOffset { get; set; }
        public Color StrokeColor { get; set; } = Colors.Black;
        public Color FillColor { get; set; } = Colors.White;
        public Paint? FillPaint { get; set; }
        public RectF FillPaintRect { get; set; }
        public Color FontColor { get; set; } = Colors.Black;
        public IFont? Font { get; set; }
        public float FontSize { get; set; } = DefaultFontSize;
        public float Alpha { get; set; } = 1;
        public bool HasShadow { get; set; }
    }

    /// <summary>
    /// Draws into <paramref name="context"/>, or into the one passed to <see cref="Begin"/> (a view reuses one canvas
    /// for every draw); call <see cref="Begin"/> first and <see cref="End"/> after.
    /// </summary>
    public TvOSCanvas(CGContext? context = null)
    {
        _context = context!;
    }

    /// <summary>The context being drawn into.</summary>
    public CGContext Context => _context;

    /// <summary>Points to pixels: the screen scale (1 on a 1080p Apple TV, 2 on 4K).</summary>
    public float DisplayScale { get; set; } = 1;

    /// <summary>
    /// Starts drawing into the context (or a new one), with the canvas defaults: black 1-point strokes, white fills,
    /// black 12-point system text. The context's own state is saved so <see cref="End"/> leaves it as it was.
    /// </summary>
    public void Begin(CGContext? context = null)
    {
        if (context != null)
            _context = context;
        if (_context == null)
            throw new InvalidOperationException("TvOSCanvas has no CGContext to draw into.");
        _states.Clear();
        _state = new State();
        _context.SaveState();
        _beginTransform = _context.GetCTM();
        ApplyDefaults();
    }

    /// <summary>Unwinds anything the drawable left saved and restores the context to how <see cref="Begin"/> found it.</summary>
    public void End()
    {
        while (RestoreState())
        {
        }
        _context.RestoreState();
    }

    void ApplyDefaults()
    {
        _context.SetLineWidth(1);
        _context.SetLineCap(CGLineCap.Butt);
        _context.SetLineJoin(CGLineJoin.Miter);
        _context.SetMiterLimit(10);
        _context.SetAlpha(1);
        _context.SetBlendMode(CGBlendMode.Normal);
        _context.SetShouldAntialias(true);
        _context.SetShadow(CGSize.Empty, 0, null);
    }

    // ----- Stroke -----

    public float StrokeSize
    {
        set
        {
            _state.StrokeSize = value;
            _context.SetLineWidth(value);
        }
    }

    public float MiterLimit { set => _context.SetMiterLimit(value); }

    public Color StrokeColor { set => _state.StrokeColor = value ?? Colors.Black; }

    public LineCap StrokeLineCap
    {
        set => _context.SetLineCap(value switch
        {
            LineCap.Round => CGLineCap.Round,
            LineCap.Square => CGLineCap.Square,
            _ => CGLineCap.Butt,
        });
    }

    public LineJoin StrokeLineJoin
    {
        set => _context.SetLineJoin(value switch
        {
            LineJoin.Round => CGLineJoin.Round,
            LineJoin.Bevel => CGLineJoin.Bevel,
            _ => CGLineJoin.Miter,
        });
    }

    /// <summary>Dash and gap lengths in multiples of the stroke size, as on every MAUI platform.</summary>
    public float[] StrokeDashPattern { set => _state.DashPattern = value is { Length: > 0 } ? value : null; }

    /// <summary>Where the dash pattern starts, in multiples of the stroke size.</summary>
    public float StrokeDashOffset { set => _state.DashOffset = value; }

    // ----- Fill, text, compositing -----

    public Color FillColor
    {
        set
        {
            _state.FillColor = value ?? Colors.White;
            _state.FillPaint = null;
        }
    }

    public Color FontColor { set => _state.FontColor = value ?? Colors.Black; }

    public IFont Font { set => _state.Font = value; }

    public float FontSize { set => _state.FontSize = value; }

    public float Alpha
    {
        set
        {
            _state.Alpha = Math.Clamp(value, 0, 1);
            _context.SetAlpha(_state.Alpha);
        }
    }

    public bool Antialias { set => _context.SetShouldAntialias(value); }

    public BlendMode BlendMode { set => _context.SetBlendMode(ToCGBlendMode(value)); }

    static CGBlendMode ToCGBlendMode(BlendMode mode) => mode switch
    {
        BlendMode.Multiply => CGBlendMode.Multiply,
        BlendMode.Screen => CGBlendMode.Screen,
        BlendMode.Overlay => CGBlendMode.Overlay,
        BlendMode.Darken => CGBlendMode.Darken,
        BlendMode.Lighten => CGBlendMode.Lighten,
        BlendMode.ColorDodge => CGBlendMode.ColorDodge,
        BlendMode.ColorBurn => CGBlendMode.ColorBurn,
        BlendMode.SoftLight => CGBlendMode.SoftLight,
        BlendMode.HardLight => CGBlendMode.HardLight,
        BlendMode.Difference => CGBlendMode.Difference,
        BlendMode.Exclusion => CGBlendMode.Exclusion,
        BlendMode.Hue => CGBlendMode.Hue,
        BlendMode.Saturation => CGBlendMode.Saturation,
        BlendMode.Color => CGBlendMode.Color,
        BlendMode.Luminosity => CGBlendMode.Luminosity,
        BlendMode.Clear => CGBlendMode.Clear,
        BlendMode.Copy => CGBlendMode.Copy,
        BlendMode.SourceIn => CGBlendMode.SourceIn,
        BlendMode.SourceOut => CGBlendMode.SourceOut,
        BlendMode.SourceAtop => CGBlendMode.SourceAtop,
        BlendMode.DestinationOver => CGBlendMode.DestinationOver,
        BlendMode.DestinationIn => CGBlendMode.DestinationIn,
        BlendMode.DestinationOut => CGBlendMode.DestinationOut,
        BlendMode.DestinationAtop => CGBlendMode.DestinationAtop,
        BlendMode.Xor => CGBlendMode.XOR,
        BlendMode.PlusDarker => CGBlendMode.PlusDarker,
        BlendMode.PlusLighter => CGBlendMode.PlusLighter,
        _ => CGBlendMode.Normal,
    };

    // ----- State -----

    public void SaveState()
    {
        _states.Push(_state with { });
        _context.SaveState();
    }

    public bool RestoreState()
    {
        if (!_states.TryPop(out var state))
            return false;
        _state = state;
        _context.RestoreState();
        return true;
    }

    public void ResetState()
    {
        while (RestoreState())
        {
        }
        // Back to the context as Begin found it (its transform and clip included), then to the canvas defaults.
        _context.RestoreState();
        _context.SaveState();
        _state = new State();
        ApplyDefaults();
    }

    // ----- Transforms -----

    public void Rotate(float degrees, float x, float y)
    {
        _context.TranslateCTM(x, y);
        _context.RotateCTM(Radians(degrees));
        _context.TranslateCTM(-x, -y);
    }

    /// <summary>Rotates clockwise on screen for positive degrees (the context is y-down).</summary>
    public void Rotate(float degrees) => _context.RotateCTM(Radians(degrees));

    public void Scale(float sx, float sy) => _context.ScaleCTM(sx, sy);

    public void Translate(float tx, float ty) => _context.TranslateCTM(tx, ty);

    public void ConcatenateTransform(Matrix3x2 transform) =>
        _context.ConcatCTM(new CGAffineTransform(transform.M11, transform.M12, transform.M21, transform.M22, transform.M31, transform.M32));

    static nfloat Radians(float degrees) => (nfloat)(degrees * Math.PI / 180);

    // ----- Shadow -----

    /// <summary>
    /// A drop shadow under everything drawn after it, until the state is restored or the shadow is cleared with a
    /// null or transparent colour. As on MAUI's iOS canvas, the offset and blur grow and shrink with the drawable's
    /// scale but don't turn with its rotation: a shadow always falls the same way on screen. CoreGraphics takes them in
    /// the context's base space, which UIKit sets up in points with y growing downwards like the user space, so a
    /// positive height casts the shadow down at 1x and 2x alike.
    /// </summary>
    public void SetShadow(SizeF offset, float blur, Color color)
    {
        if (color == null || color.Alpha <= 0)
        {
            _state.HasShadow = false;
            _context.SetShadow(CGSize.Empty, 0, null);
            return;
        }

        // The drawable's own transform (the CTM now, relative to the CTM drawing began with): only its scale applies.
        var transform = CGAffineTransform.Multiply(_context.GetCTM(), _beginTransform.Invert());
        var scale = (nfloat)Math.Sqrt(Math.Abs(transform.A * transform.D - transform.B * transform.C));

        _state.HasShadow = true;
        using var cgColor = ToCGColor(color);
        _context.SetShadow(new CGSize(offset.Width * scale, offset.Height * scale), blur * scale, cgColor);
    }

    // The CTM when drawing began (UIKit's y-down flip at the screen scale, plus wherever the context was translated
    // to): what the drawable's own transforms are measured from.
    CGAffineTransform _beginTransform = CGAffineTransform.MakeIdentity();

    // ----- Shapes -----

    public void DrawLine(float x1, float y1, float x2, float y2)
    {
        _context.MoveTo(x1, y1);
        _context.AddLineToPoint(x2, y2);
        Stroke();
    }

    public void DrawRectangle(float x, float y, float width, float height)
    {
        _context.AddRect(new CGRect(x, y, width, height));
        Stroke();
    }

    public void FillRectangle(float x, float y, float width, float height)
    {
        var rect = new CGRect(x, y, width, height);
        Fill(() => _context.AddRect(rect), rect, false);
    }

    public void DrawRoundedRectangle(float x, float y, float width, float height, float cornerRadius)
    {
        using var path = RoundedRect(x, y, width, height, cornerRadius);
        _context.AddPath(path);
        Stroke();
    }

    public void FillRoundedRectangle(float x, float y, float width, float height, float cornerRadius)
    {
        using var path = RoundedRect(x, y, width, height, cornerRadius);
        Fill(() => _context.AddPath(path), path.BoundingBox, false);
    }

    static CGPath RoundedRect(float x, float y, float width, float height, float cornerRadius)
    {
        var rect = new CGRect(x, y, width, height).Standardize();
        // CoreGraphics rejects corners bigger than half a side; clamp as the other platforms do.
        var radius = Math.Clamp(cornerRadius, 0, (float)Math.Min(rect.Width, rect.Height) / 2);
        return CGPath.FromRoundedRect(rect, radius, radius);
    }

    public void DrawEllipse(float x, float y, float width, float height)
    {
        _context.AddEllipseInRect(new CGRect(x, y, width, height));
        Stroke();
    }

    public void FillEllipse(float x, float y, float width, float height)
    {
        var rect = new CGRect(x, y, width, height);
        Fill(() => _context.AddEllipseInRect(rect), rect, false);
    }

    public void DrawArc(float x, float y, float width, float height, float startAngle, float endAngle, bool clockwise, bool closed)
    {
        using var path = new CGPath();
        AddArc(path, x, y, x + width, y + height, startAngle, endAngle, clockwise, false);
        if (closed)
            path.CloseSubpath();
        _context.AddPath(path);
        Stroke();
    }

    public void FillArc(float x, float y, float width, float height, float startAngle, float endAngle, bool clockwise)
    {
        using var path = new CGPath();
        AddArc(path, x, y, x + width, y + height, startAngle, endAngle, clockwise, false);
        path.CloseSubpath();
        Fill(() => _context.AddPath(path), path.BoundingBox, false);
    }

    public void DrawPath(PathF path)
    {
        if (path == null)
            return;
        _context.AddPath(ToCGPath(path));
        Stroke();
    }

    public void FillPath(PathF path, WindingMode windingMode)
    {
        if (path == null)
            return;
        var cgPath = ToCGPath(path);
        Fill(() => _context.AddPath(cgPath), cgPath.BoundingBox, windingMode == WindingMode.EvenOdd);
    }

    // ----- Clipping -----

    public void ClipPath(PathF path, WindingMode windingMode = WindingMode.NonZero)
    {
        if (path == null)
            return;
        _context.AddPath(ToCGPath(path));
        if (windingMode == WindingMode.EvenOdd)
            _context.EOClip();
        else
            _context.Clip();
    }

    public void ClipRectangle(float x, float y, float width, float height) => _context.ClipToRect(new CGRect(x, y, width, height));

    /// <summary>Removes a rectangle from the clip: the current clip's bounds and the rectangle, clipped even-odd.</summary>
    public void SubtractFromClip(float x, float y, float width, float height)
    {
        var bounds = _context.GetClipBoundingBox();
        var hole = new CGRect(x, y, width, height);
        _context.AddRect(CGRect.Union(bounds, hole).Inset(-1, -1));
        _context.AddRect(hole);
        _context.EOClip();
    }

    // ----- Paint -----

    /// <summary>
    /// The fill for the shapes drawn after it: a <see cref="SolidPaint"/> colour, a linear or radial gradient (its
    /// points relative to <paramref name="rectangle"/>), an image tiled from the rectangle's corner, or a pattern.
    /// </summary>
    public void SetFillPaint(Paint paint, RectF rectangle)
    {
        switch (paint)
        {
            case null:
                FillColor = Colors.White;
                break;
            case SolidPaint solid:
                FillColor = solid.Color ?? Colors.White;
                break;
            case GradientPaint gradient when gradient.GradientStops is not { Length: > 0 }:
                FillColor = Colors.Transparent;
                break;
            case GradientPaint or ImagePaint or PatternPaint:
                _state.FillPaint = paint;
                _state.FillPaintRect = rectangle;
                break;
            default:
                FillColor = paint.ToColor() ?? Colors.White;
                break;
        }
    }

    // ----- Text -----

    /// <summary>A single line of text whose baseline starts (left), centres or ends (right) at x, y.</summary>
    public void DrawString(string value, float x, float y, HorizontalAlignment horizontalAlignment)
    {
        if (string.IsNullOrEmpty(value))
            return;

        var font = TvOSGraphicsFonts.Get(_state.Font, _state.FontSize);
        using var text = new NSAttributedString(value, TextAttributes(font, null));
        var width = (float)text.Size.Width;
        var left = horizontalAlignment switch
        {
            HorizontalAlignment.Center => x - width / 2,
            HorizontalAlignment.Right => x - width,
            _ => x,
        };
        // UIKit draws a line from the top of its line box: lift it by the ascender so the baseline lands on y.
        WithUIKitContext(() => text.DrawString(new CGPoint(left, y - font.Ascender)));
    }

    /// <summary>
    /// Text laid out in a rectangle: wrapped to its width, aligned horizontally and vertically in it, and clipped to
    /// it unless <paramref name="textFlow"/> is <see cref="TextFlow.OverflowBounds"/>.
    /// </summary>
    public void DrawString(string value, float x, float y, float width, float height, HorizontalAlignment horizontalAlignment,
        VerticalAlignment verticalAlignment, TextFlow textFlow = TextFlow.ClipBounds, float lineSpacingAdjustment = 0)
    {
        if (string.IsNullOrEmpty(value))
            return;

        var font = TvOSGraphicsFonts.Get(_state.Font, _state.FontSize);
        using var paragraph = Paragraph(horizontalAlignment, lineSpacingAdjustment);
        using var text = new NSAttributedString(value, TextAttributes(font, paragraph));
        DrawInRect(text, new CGRect(x, y, width, height), verticalAlignment, textFlow);
    }

    /// <summary>
    /// Rich text (bold, italic, underline, strikethrough, colour, font and size per run) laid out at the top left of
    /// the rectangle, in the canvas font and colour where a run doesn't say otherwise.
    /// </summary>
    public void DrawText(Microsoft.Maui.Graphics.Text.IAttributedText value, float x, float y, float width, float height)
    {
        if (value == null || string.IsNullOrEmpty(value.Text))
            return;

        var font = TvOSGraphicsFonts.Get(_state.Font, _state.FontSize);
        using var paragraph = Paragraph(HorizontalAlignment.Left, 0);
        using var text = new NSMutableAttributedString(value.Text, TextAttributes(font, paragraph));
        var runs = (value.Runs ?? []).Where(r => r.Length > 0 && r.Start >= 0 && r.Start + r.Length <= value.Text.Length).ToList();
        foreach (var run in runs)
            ApplyRun(text, run);
        AddListMarkers(text, value.Text, runs, font);
        DrawInRect(text, new CGRect(x, y, width, height), VerticalAlignment.Top, TextFlow.ClipBounds);
    }

    void ApplyRun(NSMutableAttributedString text, Microsoft.Maui.Graphics.Text.IAttributedTextRun run)
    {
        var attributes = run.Attributes;
        if (attributes == null)
            return;

        var range = new NSRange(run.Start, run.Length);
        string? Get(Microsoft.Maui.Graphics.Text.TextAttribute key) => attributes.TryGetValue(key, out var v) ? v : null;
        bool Flag(Microsoft.Maui.Graphics.Text.TextAttribute key) => bool.TryParse(Get(key), out var on) && on;

        var bold = Flag(Microsoft.Maui.Graphics.Text.TextAttribute.Bold);
        var italic = Flag(Microsoft.Maui.Graphics.Text.TextAttribute.Italic);
        var name = Get(Microsoft.Maui.Graphics.Text.TextAttribute.FontName);
        var sizeText = Get(Microsoft.Maui.Graphics.Text.TextAttribute.FontSize);
        if (bold || italic || name != null || sizeText != null)
        {
            var size = float.TryParse(sizeText, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s) ? s : _state.FontSize;
            var baseFont = _state.Font;
            IFont runFont = new Microsoft.Maui.Graphics.Font(
                name ?? baseFont?.Name ?? string.Empty,
                bold ? FontWeights.Bold : baseFont?.Weight ?? FontWeights.Regular,
                italic ? FontStyleType.Italic : baseFont?.StyleType ?? FontStyleType.Normal);
            text.AddAttribute(UIStringAttributeKey.Font, TvOSGraphicsFonts.Get(runFont, size), range);
        }

        if (Get(Microsoft.Maui.Graphics.Text.TextAttribute.Color) is { } colorText && Color.TryParse(colorText, out var color))
            text.AddAttribute(UIStringAttributeKey.ForegroundColor, ToUIColor(color), range);
        if (Get(Microsoft.Maui.Graphics.Text.TextAttribute.Background) is { } backgroundText && Color.TryParse(backgroundText, out var background))
            text.AddAttribute(UIStringAttributeKey.BackgroundColor, ToUIColor(background), range);
        if (Flag(Microsoft.Maui.Graphics.Text.TextAttribute.Underline))
            text.AddAttribute(UIStringAttributeKey.UnderlineStyle, NSNumber.FromInt32((int)NSUnderlineStyle.Single), range);
        if (Flag(Microsoft.Maui.Graphics.Text.TextAttribute.Strikethrough))
            text.AddAttribute(UIStringAttributeKey.StrikethroughStyle, NSNumber.FromInt32((int)NSUnderlineStyle.Single), range);

        // superscript and subscript: smaller, raised or lowered off the baseline
        var superscript = Flag(Microsoft.Maui.Graphics.Text.TextAttribute.Superscript);
        var subscript = Flag(Microsoft.Maui.Graphics.Text.TextAttribute.Subscript);
        if (superscript || subscript)
        {
            var size = (float.TryParse(sizeText, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s2) ? s2 : _state.FontSize);
            var runFont = TvOSGraphicsFonts.Get(_state.Font, size * 0.7f);
            text.AddAttribute(UIStringAttributeKey.Font, runFont, range);
            text.AddAttribute(UIStringAttributeKey.BaselineOffset, NSNumber.FromFloat(superscript ? size * 0.35f : -size * 0.15f), range);
        }
    }

    /// <summary>
    /// Bulleted lists: each line of an UnorderedList run starts with its marker (the run's Marker attribute, or a
    /// bullet) and wraps under its text rather than under the marker. Inserted last to first, so the runs' positions
    /// stay valid while the text grows.
    /// </summary>
    static void AddListMarkers(NSMutableAttributedString text, string source, IReadOnlyList<Microsoft.Maui.Graphics.Text.IAttributedTextRun> runs, UIFont font)
    {
        var inserts = new List<(int At, string Marker)>();
        foreach (var run in runs.Where(r => r.Attributes != null && r.Attributes.TryGetValue(Microsoft.Maui.Graphics.Text.TextAttribute.UnorderedList, out var on) && bool.TryParse(on, out var isOn) && isOn))
        {
            var marker = run.Attributes!.TryGetValue(Microsoft.Maui.Graphics.Text.TextAttribute.Marker, out var m) && !string.IsNullOrEmpty(m) ? m : "•";
            var end = run.Start + run.Length;
            var lineStarts = Enumerable.Range(run.Start, run.Length)
                .Where(i => i == 0 || source[i - 1] == '\n')
                .Where(i => i < end && source[i] != '\n');
            inserts.AddRange(lineStarts.Select(i => (i, marker)));
        }
        if (inserts.Count == 0)
            return;

        var indent = (nfloat)Math.Ceiling(new NSString("• ").GetSizeUsingAttributes(new UIStringAttributes { Font = font }).Width * 1.6);
        foreach (var (at, marker) in inserts.Distinct().OrderByDescending(i => i.At))
        {
            var range = new NSRange(at, 0);
            var attributes = text.GetAttributes(Math.Min(at, Math.Max(0, (nint)text.Length - 1)), out _);
            using var prefix = new NSAttributedString($"{marker}\t", attributes);
            text.Replace(range, prefix);
        }

        foreach (var (at, _) in inserts)
        {
            // the paragraph (in the grown text) of each list line: a hanging indent and a tab stop at the text
            var paragraph = new NSMutableParagraphStyle
            {
                HeadIndent = indent,
                FirstLineHeadIndent = 0,
                TabStops = [new NSTextTab(UITextAlignment.Left, indent, new NSDictionary())],
            };
            var shifted = at + inserts.Distinct().Where(i => i.At < at).Sum(i => i.Marker.Length + 1);
            var paragraphRange = new NSString(text.Value).GetParagraphRange(new NSRange(Math.Min(shifted, Math.Max(0, (nint)text.Length - 1)), 0));
            text.AddAttribute(UIStringAttributeKey.ParagraphStyle, paragraph, paragraphRange);
        }
    }

    void DrawInRect(NSAttributedString text, CGRect rect, VerticalAlignment verticalAlignment, TextFlow textFlow)
    {
        if (rect.Width <= 0)
            return;

        var options = NSStringDrawingOptions.UsesLineFragmentOrigin | NSStringDrawingOptions.UsesFontLeading;
        var measured = text.GetBoundingRect(new CGSize(rect.Width, nfloat.MaxValue), options, null);
        var textHeight = (nfloat)Math.Ceiling(measured.Height);
        var top = verticalAlignment switch
        {
            VerticalAlignment.Center => rect.Y + (rect.Height - textHeight) / 2,
            VerticalAlignment.Bottom => rect.Y + rect.Height - textHeight,
            _ => rect.Y,
        };

        WithUIKitContext(() =>
        {
            _context.SaveState();
            if (textFlow == TextFlow.ClipBounds)
                _context.ClipToRect(rect);
            text.DrawString(new CGRect(rect.X, top, rect.Width, textHeight), options, null);
            _context.RestoreState();
        });
    }

    UIStringAttributes TextAttributes(UIFont font, NSParagraphStyle? paragraph)
    {
        var attributes = new UIStringAttributes
        {
            Font = font,
            ForegroundColor = ToUIColor(_state.FontColor),
        };
        if (paragraph != null)
            attributes.ParagraphStyle = paragraph;
        return attributes;
    }

    static NSMutableParagraphStyle Paragraph(HorizontalAlignment alignment, float lineSpacingAdjustment) => new()
    {
        Alignment = alignment switch
        {
            HorizontalAlignment.Center => UITextAlignment.Center,
            HorizontalAlignment.Right => UITextAlignment.Right,
            HorizontalAlignment.Justified => UITextAlignment.Justified,
            _ => UITextAlignment.Left,
        },
        LineBreakMode = UILineBreakMode.WordWrap,
        LineSpacing = Math.Max(0, lineSpacingAdjustment),
    };

    /// <summary>The size a single line of text takes in a font; see <see cref="TvOSStringSizeService"/>.</summary>
    public SizeF GetStringSize(string value, IFont font, float fontSize) => TvOSStringSizeService.Measure(value, font, fontSize);

    public SizeF GetStringSize(string value, IFont font, float fontSize, HorizontalAlignment horizontalAlignment, VerticalAlignment verticalAlignment)
        => TvOSStringSizeService.Measure(value, font, fontSize);

    /// <summary>
    /// UIKit's string drawing draws into the current UIKit context. Inside <c>UIView.Draw</c> that is already this
    /// context; anywhere else (an offscreen render, a pattern tile) it is pushed for the call.
    /// </summary>
    void WithUIKitContext(Action draw)
    {
        var current = UIGraphics.GetCurrentContext();
        var push = current == null || current.Handle != _context.Handle;
        if (push)
            UIGraphics.PushContext(_context);
        try
        {
            draw();
        }
        finally
        {
            if (push)
                UIGraphics.PopContext();
        }
    }

    // ----- Images -----

    /// <summary>
    /// Draws an image stretched into the rectangle, honouring the canvas alpha, blend mode, clip and shadow. Takes a
    /// <see cref="TvOSImage"/> directly, and decodes any other IImage (Microsoft.Maui.Graphics' byte-backed
    /// <c>PlatformImage</c> included) once.
    /// </summary>
    public void DrawImage(Microsoft.Maui.Graphics.IImage image, float x, float y, float width, float height)
    {
        if (image == null || width <= 0 || height <= 0)
            return;
        var cgImage = TvOSImageDecoder.ToCGImage(image);
        if (cgImage == null)
            return;
        DrawCGImage(cgImage, new CGRect(x, y, width, height));
    }

    /// <summary>CGContext.DrawImage draws y-up; flip around the rectangle so the image is upright in the y-down space.</summary>
    void DrawCGImage(CGImage image, CGRect rect)
    {
        _context.SaveState();
        _context.TranslateCTM(rect.X, rect.Y + rect.Height);
        _context.ScaleCTM(1, -1);
        _context.DrawImage(new CGRect(0, 0, rect.Width, rect.Height), image);
        _context.RestoreState();
    }

    // ----- Drawing helpers -----

    /// <summary>Strokes the current path with the stroke colour and the dash pattern scaled by the stroke size.</summary>
    void Stroke()
    {
        using var color = ToCGColor(_state.StrokeColor);
        _context.SetStrokeColor(color);
        if (_state.DashPattern is { } pattern)
        {
            var size = Math.Max(_state.StrokeSize, 0.0001f);
            var lengths = new nfloat[pattern.Length];
            for (var i = 0; i < pattern.Length; i++)
                lengths[i] = pattern[i] * size;
            _context.SetLineDash(_state.DashOffset * size, lengths);
        }
        else
        {
            _context.SetLineDash(0, null);
        }
        _context.StrokePath();
    }

    /// <summary>
    /// Fills a shape with the fill colour, or with the fill paint: the shape becomes a clip the gradient, image or
    /// pattern is painted through. A shadow would be clipped away with it, so such fills are drawn in a transparency
    /// layer and the shadow is cast by the layer as a whole.
    /// </summary>
    void Fill(Action addShape, CGRect shapeBounds, bool evenOdd)
    {
        if (_state.FillPaint is not { } paint)
        {
            using var color = ToCGColor(_state.FillColor);
            _context.SetFillColor(color);
            addShape();
            _context.DrawPath(evenOdd ? CGPathDrawingMode.EOFill : CGPathDrawingMode.Fill);
            return;
        }

        var layered = _state.HasShadow;
        if (layered)
            _context.BeginTransparencyLayer(null);
        _context.SaveState();
        if (layered)
            _context.SetShadow(CGSize.Empty, 0, null);
        addShape();
        if (evenOdd)
            _context.EOClip();
        else
            _context.Clip();
        PaintClip(paint, _state.FillPaintRect, shapeBounds);
        _context.RestoreState();
        if (layered)
            _context.EndTransparencyLayer();
    }

    /// <summary>Paints a gradient, image or pattern through the current clip (the shape being filled).</summary>
    void PaintClip(Paint paint, RectF rect, CGRect shapeBounds)
    {
        switch (paint)
        {
            case LinearGradientPaint linear:
                using (var gradient = Gradient(linear))
                {
                    var start = new CGPoint(rect.X + linear.StartPoint.X * rect.Width, rect.Y + linear.StartPoint.Y * rect.Height);
                    var end = new CGPoint(rect.X + linear.EndPoint.X * rect.Width, rect.Y + linear.EndPoint.Y * rect.Height);
                    _context.DrawLinearGradient(gradient, start, end, CGGradientDrawingOptions.DrawsBeforeStartLocation | CGGradientDrawingOptions.DrawsAfterEndLocation);
                }
                break;

            case RadialGradientPaint radial:
                using (var gradient = Gradient(radial))
                {
                    var center = new CGPoint(rect.X + radial.Center.X * rect.Width, rect.Y + radial.Center.Y * rect.Height);
                    var radius = (nfloat)(radial.Radius * Math.Max(rect.Width, rect.Height));
                    _context.DrawRadialGradient(gradient, center, 0, center, radius, CGGradientDrawingOptions.DrawsAfterEndLocation);
                }
                break;

            case ImagePaint { Image: { } image } when TvOSImageDecoder.ToCGImage(image) is { } cgImage:
                // A byte-backed PlatformImage may not know its size: fall back to the decoded pixels at the screen scale.
                var tileSize = image.Width > 0 && image.Height > 0
                    ? new CGSize(image.Width, image.Height)
                    : new CGSize(cgImage.Width / DisplayScale, cgImage.Height / DisplayScale);
                Tile(cgImage, tileSize, new CGPoint(rect.X, rect.Y), shapeBounds);
                break;

            case PatternPaint { Pattern: { } pattern } when RenderPattern(pattern) is { } tile:
                Tile(tile, new CGSize(pattern.StepX, pattern.StepY), new CGPoint(rect.X, rect.Y), shapeBounds);
                break;
        }
    }

    CGGradient Gradient(GradientPaint paint)
    {
        var stops = paint.GradientStops.OrderBy(s => s.Offset).ToArray();
        var colors = new CGColor[stops.Length];
        var locations = new nfloat[stops.Length];
        for (var i = 0; i < stops.Length; i++)
        {
            colors[i] = ToCGColor(stops[i].Color ?? Colors.Transparent);
            locations[i] = Math.Clamp(stops[i].Offset, 0, 1);
        }
        return new CGGradient(Srgb, colors, locations);
    }

    /// <summary>Repeats a tile of <paramref name="step"/> size from <paramref name="origin"/> over the shape's bounds.</summary>
    void Tile(CGImage tile, CGSize step, CGPoint origin, CGRect bounds)
    {
        if (step.Width < 1 || step.Height < 1)
            return;

        // Start on the tile grid, at the tile at or before the shape's top left.
        var startX = origin.X + Math.Floor((bounds.Left - origin.X) / step.Width) * step.Width;
        var startY = origin.Y + Math.Floor((bounds.Top - origin.Y) / step.Height) * step.Height;
        var columns = (int)Math.Ceiling((bounds.Right - startX) / step.Width);
        var rows = (int)Math.Ceiling((bounds.Bottom - startY) / step.Height);
        // A pathological step against a huge shape would loop forever; nobody can see more than this many tiles.
        if ((long)columns * rows > 20_000)
            return;

        // Tiles abut at fractional pixel positions: antialiased, each edge would blend half-covered pixels with the
        // background and leave hairline seams. Aliased, every pixel belongs to exactly one tile (the shape's own edge
        // is still antialiased by the clip).
        _context.SaveState();
        _context.SetShouldAntialias(false);
        _context.InterpolationQuality = CGInterpolationQuality.High;
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < columns; column++)
                DrawCGImage(tile, new CGRect(startX + column * step.Width, startY + row * step.Height, step.Width, step.Height));
        }
        _context.RestoreState();
    }

    /// <summary>Draws one cell of a pattern (its StepX by StepY area) into an image at the screen scale.</summary>
    CGImage? RenderPattern(IPattern pattern)
    {
        if (pattern.StepX < 1 || pattern.StepY < 1)
            return null;

        var format = new UIGraphicsImageRendererFormat { Scale = DisplayScale, Opaque = false };
        using var renderer = new UIGraphicsImageRenderer(new CGSize(pattern.StepX, pattern.StepY), format);
        var image = renderer.CreateImage(context =>
        {
            var canvas = new TvOSCanvas(context.CGContext) { DisplayScale = DisplayScale };
            canvas.Begin();
            pattern.Draw(canvas);
            canvas.End();
        });
        return image.CGImage;
    }

    internal static CGColor ToCGColor(Color color) =>
        new(Srgb, new nfloat[] { color.Red, color.Green, color.Blue, color.Alpha });

    static UIColor ToUIColor(Color color) => UIColor.FromRGBA(color.Red, color.Green, color.Blue, color.Alpha);

    // ----- Paths -----

    /// <summary>
    /// The CGPath for a PathF, kept on the PathF (<see cref="PathF.PlatformPath"/>, which PathF clears and disposes
    /// whenever the path changes), so a drawable that keeps its geometry doesn't rebuild it every frame.
    /// </summary>
    internal static CGPath ToCGPath(PathF path)
    {
        if (path.PlatformPath is CGPath cached)
            return cached;

        var cgPath = new CGPath();
        // One pass, keeping the point and arc indexes as it goes (PathF.GetSegmentInfo counts from the start each call).
        var point = 0;
        var angle = 0;
        var clockwise = 0;
        foreach (var operation in path.SegmentTypes)
        {
            switch (operation)
            {
                case PathOperation.Move:
                    cgPath.MoveToPoint(path[point].X, path[point].Y);
                    point += 1;
                    break;
                case PathOperation.Line:
                    cgPath.AddLineToPoint(path[point].X, path[point].Y);
                    point += 1;
                    break;
                case PathOperation.Quad:
                    cgPath.AddQuadCurveToPoint(path[point].X, path[point].Y, path[point + 1].X, path[point + 1].Y);
                    point += 2;
                    break;
                case PathOperation.Cubic:
                    cgPath.AddCurveToPoint(path[point].X, path[point].Y, path[point + 1].X, path[point + 1].Y, path[point + 2].X, path[point + 2].Y);
                    point += 3;
                    break;
                case PathOperation.Arc:
                    AddArc(cgPath, path[point].X, path[point].Y, path[point + 1].X, path[point + 1].Y,
                        path.GetArcAngle(angle), path.GetArcAngle(angle + 1), path.GetArcClockwise(clockwise), true);
                    point += 2;
                    angle += 2;
                    clockwise += 1;
                    break;
                case PathOperation.Close:
                    cgPath.CloseSubpath();
                    break;
            }
        }
        path.PlatformPath = cgPath;
        return cgPath;
    }

    /// <summary>
    /// Adds an elliptical arc on the ellipse inscribed in the two corners, with MAUI's arc semantics: angles in
    /// degrees, 0 at three o'clock and growing counterclockwise on screen (as in a y-up space), and
    /// <paramref name="clockwise"/> choosing which way round the arc runs on screen. A sweep of 360 degrees or more
    /// is the whole ellipse. The arc is joined to the current point with a line, as CoreGraphics does.
    /// </summary>
    static void AddArc(CGPath path, float x1, float y1, float x2, float y2, float startAngle, float endAngle, bool clockwise, bool joinCurrentPoint)
    {
        var cx = (x1 + x2) / 2f;
        var cy = (y1 + y2) / 2f;
        var rx = Math.Abs(x2 - x1) / 2f;
        var ry = Math.Abs(y2 - y1) / 2f;
        if (rx <= 0 || ry <= 0)
            return;

        var full = Math.Abs(endAngle - startAngle) >= 360;
        var start = Normalize(startAngle);
        var end = Normalize(endAngle);
        float sweep;
        if (full)
            sweep = 360;
        else if (clockwise)
            sweep = start >= end ? start - end : 360 - (end - start);
        else
            sweep = end >= start ? end - start : 360 - (start - end);

        // In the y-down space a MAUI angle a sits at screen angle -a, and screen-clockwise is increasing angle there.
        var transform = new CGAffineTransform(rx, 0, 0, ry, cx, cy);
        var startRadians = (nfloat)(-start * Math.PI / 180);
        var delta = (nfloat)((clockwise ? sweep : -sweep) * Math.PI / 180);
        if (!joinCurrentPoint || path.IsEmpty)
        {
            var first = transform.TransformPoint(new CGPoint(Math.Cos(startRadians), Math.Sin(startRadians)));
            path.MoveToPoint(first);
        }
        path.AddRelativeArc(transform, 0, 0, 1, startRadians, delta);
    }

    static float Normalize(float degrees)
    {
        var d = degrees % 360;
        return d < 0 ? d + 360 : d;
    }
}

/// <summary>
/// Measures text for Microsoft.Maui.Graphics (<see cref="IStringSizeService"/>, and <see cref="ICanvas.GetStringSize(string, IFont, float)"/>)
/// with the same fonts <see cref="TvOSCanvas"/> draws with.
/// </summary>
public sealed class TvOSStringSizeService : IStringSizeService
{
    public SizeF GetStringSize(string value, IFont font, float fontSize) => Measure(value, font, fontSize);

    public SizeF GetStringSize(string value, IFont font, float fontSize, HorizontalAlignment horizontalAlignment, VerticalAlignment verticalAlignment)
        => Measure(value, font, fontSize);

    internal static SizeF Measure(string value, IFont? font, float fontSize)
    {
        if (string.IsNullOrEmpty(value))
            return SizeF.Zero;
        var attributes = new UIStringAttributes { Font = TvOSGraphicsFonts.Get(font, fontSize) };
        using var text = new NSAttributedString(value, attributes);
        var rect = text.GetBoundingRect(new CGSize(nfloat.MaxValue, nfloat.MaxValue),
            NSStringDrawingOptions.UsesLineFragmentOrigin | NSStringDrawingOptions.UsesFontLeading, null);
        return new SizeF((float)Math.Ceiling(rect.Width), (float)Math.Ceiling(rect.Height));
    }
}

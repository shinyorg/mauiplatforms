using System.Numerics;
using Microsoft.Maui.Graphics.Text;
using GraphicsFont = Microsoft.Maui.Graphics.Font;
using GraphicsImage = Microsoft.Maui.Graphics.IImage;

namespace Sample.Gallery.Graphics;

/// <summary>The panels of the canvas test sheet; each one exercises a group of ICanvas features.</summary>
public enum CanvasSheet
{
    Strokes,
    Arcs,
    Shapes,
    Gradients,
    Text,
    Clipping,
    Compositing,
    Images,
}

/// <summary>
/// One panel of the GraphicsView test sheet. Everything is drawn in a 400 x 400 design space scaled to the panel, with a
/// caption under each sample, so the same drawable can be compared with MAUI on iOS side by side.
/// </summary>
public sealed class CanvasSheetDrawable(CanvasSheet sheet) : IDrawable
{
    const float Design = 400;

    static readonly Color Ink = Colors.White;
    static readonly Color Muted = Color.FromArgb("#A3A8BC");
    static readonly Color Guide = Color.FromArgb("#FB7185");
    static readonly Color Violet = Color.FromArgb("#8B5CF6");
    static readonly Color Cyan = Color.FromArgb("#22D3EE");
    static readonly Color Pink = Color.FromArgb("#F472B6");
    static readonly Color Amber = Color.FromArgb("#FBBF24");
    static readonly Color Emerald = Color.FromArgb("#34D399");

    /// <summary>Artwork for the image panel, once it has downloaded.</summary>
    public GraphicsImage? Image { get; set; }

    /// <summary>A small copy of the artwork, the tile of the ImagePaint sample.</summary>
    public GraphicsImage? Tile { get; set; }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        var scale = Math.Min(dirtyRect.Width, dirtyRect.Height) / Design;
        canvas.Translate((dirtyRect.Width - Design * scale) / 2, (dirtyRect.Height - Design * scale) / 2);
        canvas.Scale(scale, scale);

        switch (sheet)
        {
            case CanvasSheet.Strokes: Strokes(canvas); break;
            case CanvasSheet.Arcs: Arcs(canvas); break;
            case CanvasSheet.Shapes: Shapes(canvas); break;
            case CanvasSheet.Gradients: Gradients(canvas); break;
            case CanvasSheet.Text: Text(canvas); break;
            case CanvasSheet.Clipping: Clipping(canvas); break;
            case CanvasSheet.Compositing: Compositing(canvas); break;
            case CanvasSheet.Images: Images(canvas); break;
        }
    }

    static void Caption(ICanvas canvas, string text, float x, float y, float width = 120)
    {
        canvas.FontColor = Muted;
        canvas.FontSize = 15;
        canvas.Font = GraphicsFont.Default;
        canvas.DrawString(text, x, y, width, 22, HorizontalAlignment.Center, VerticalAlignment.Top);
    }

    // Caps, joins, dash patterns and offsets, stroke widths.
    static void Strokes(ICanvas canvas)
    {
        canvas.StrokeColor = Cyan;
        canvas.StrokeSize = 18;
        LineCap[] caps = [LineCap.Butt, LineCap.Round, LineCap.Square];
        for (var i = 0; i < caps.Length; i++)
        {
            var y = 30 + i * 34;
            canvas.StrokeLineCap = caps[i];
            canvas.DrawLine(40, y, 200, y);
        }
        // Guides at the line ends: square and round caps overhang them by half the width.
        canvas.StrokeLineCap = LineCap.Butt;
        canvas.StrokeColor = Guide;
        canvas.StrokeSize = 1;
        canvas.DrawLine(40, 12, 40, 116);
        canvas.DrawLine(200, 12, 200, 116);
        Caption(canvas, "butt / round / square", 40, 124, 160);

        LineJoin[] joins = [LineJoin.Miter, LineJoin.Round, LineJoin.Bevel];
        canvas.StrokeColor = Amber;
        canvas.StrokeSize = 14;
        for (var i = 0; i < joins.Length; i++)
        {
            canvas.StrokeLineJoin = joins[i];
            var x = 236 + i * 52;
            var path = new PathF();
            path.MoveTo(x, 110);
            path.LineTo(x + 20, 30);
            path.LineTo(x + 40, 110);
            canvas.DrawPath(path);
        }
        Caption(canvas, "miter / round / bevel", 232, 124, 160);

        // Dashes are in multiples of the stroke width.
        canvas.StrokeLineJoin = LineJoin.Miter;
        canvas.StrokeColor = Pink;
        canvas.StrokeSize = 6;
        canvas.StrokeDashPattern = [2, 2];
        canvas.DrawLine(40, 180, 360, 180);
        canvas.StrokeDashPattern = [4, 2, 1, 2];
        canvas.DrawLine(40, 206, 360, 206);
        canvas.StrokeDashOffset = 2;
        canvas.DrawLine(40, 232, 360, 232);
        canvas.StrokeLineCap = LineCap.Round;
        canvas.StrokeDashPattern = [0, 2];
        canvas.StrokeDashOffset = 0;
        canvas.DrawLine(40, 258, 360, 258);
        canvas.StrokeDashPattern = [];
        canvas.StrokeLineCap = LineCap.Butt;
        Caption(canvas, "dash 2,2 · 4,2,1,2 · offset 2 · round dots", 40, 272, 320);

        float[] widths = [1, 2, 4, 8, 16];
        canvas.StrokeColor = Emerald;
        for (var i = 0; i < widths.Length; i++)
        {
            canvas.StrokeSize = widths[i];
            canvas.DrawRectangle(40 + i * 66, 312, 48, 48);
        }
        Caption(canvas, "1 · 2 · 4 · 8 · 16", 40, 370, 320);
    }

    // MAUI arc semantics: degrees, 0 at three o'clock, counterclockwise for growing angles, the clockwise flag picks the way round.
    static void Arcs(ICanvas canvas)
    {
        void Frame(float x, float y)
        {
            canvas.StrokeColor = Color.FromArgb("#2A2F42");
            canvas.StrokeSize = 1;
            canvas.DrawEllipse(x, y, 100, 100);
            // A dot at 0 degrees (three o'clock), where every arc here starts.
            canvas.FillColor = Guide;
            canvas.FillCircle(x + 100, y + 50, 5);
        }

        Frame(30, 30);
        canvas.StrokeColor = Cyan;
        canvas.StrokeSize = 8;
        canvas.DrawArc(30, 30, 100, 100, 0, 90, false, false);
        Caption(canvas, "0→90 ccw", 20, 142);

        Frame(150, 30);
        canvas.StrokeColor = Amber;
        canvas.StrokeSize = 8;
        canvas.DrawArc(150, 30, 100, 100, 0, 90, true, false);
        Caption(canvas, "0→90 cw", 140, 142);

        Frame(270, 30);
        canvas.StrokeColor = Pink;
        canvas.StrokeSize = 6;
        canvas.DrawArc(270, 30, 100, 100, 45, 315, false, true);
        Caption(canvas, "45→315 closed", 260, 142);

        Frame(30, 200);
        canvas.FillColor = Violet;
        canvas.FillArc(30, 200, 100, 100, 0, 270, false);
        Caption(canvas, "fill 0→270 ccw", 20, 312);

        Frame(150, 200);
        canvas.FillColor = Emerald;
        canvas.FillArc(150, 200, 100, 100, 0, 270, true);
        Caption(canvas, "fill 0→270 cw", 140, 312);

        // A gauge-style sweep through a path: from 225 clockwise to -45 (the bottom gap is open).
        Frame(270, 200);
        var path = new PathF();
        path.AddArc(270, 200, 370, 300, 225, -45, true);
        canvas.StrokeColor = Cyan;
        canvas.StrokeSize = 10;
        canvas.StrokeLineCap = LineCap.Round;
        canvas.DrawPath(path);
        canvas.StrokeLineCap = LineCap.Butt;
        Caption(canvas, "path 225→-45 cw", 260, 312);

        // An ellipse arc.
        canvas.StrokeColor = Amber;
        canvas.StrokeSize = 5;
        canvas.DrawArc(60, 334, 280, 40, 180, 0, false, false);
        Caption(canvas, "ellipse 180→0 ccw (bottom half)", 80, 378, 240);
    }

    // Rectangles, rounded corners (one radius and per corner), ellipses, curves and winding modes.
    static void Shapes(ICanvas canvas)
    {
        canvas.FillColor = Violet;
        canvas.FillRectangle(30, 30, 100, 70);
        canvas.StrokeColor = Ink;
        canvas.StrokeSize = 3;
        canvas.DrawRectangle(30, 30, 100, 70);
        Caption(canvas, "rect", 20, 108);

        canvas.FillColor = Cyan;
        canvas.FillRoundedRectangle(150, 30, 100, 70, 20);
        canvas.DrawRoundedRectangle(150, 30, 100, 70, 20);
        Caption(canvas, "radius 20", 140, 108);

        canvas.FillColor = Pink;
        canvas.FillRoundedRectangle(new RectF(270, 30, 100, 70), 0, 30, 30, 0);
        canvas.DrawRoundedRectangle(new RectF(270, 30, 100, 70), 0, 30, 30, 0);
        Caption(canvas, "corners 0,30,30,0", 255, 108, 130);

        canvas.FillColor = Amber;
        canvas.FillEllipse(30, 150, 100, 70);
        canvas.DrawEllipse(30, 150, 100, 70);
        Caption(canvas, "ellipse", 20, 228);

        var curves = new PathF();
        curves.MoveTo(150, 220);
        curves.QuadTo(175, 130, 200, 220);
        curves.CurveTo(215, 130, 235, 260, 250, 160);
        canvas.StrokeColor = Emerald;
        canvas.StrokeSize = 5;
        canvas.DrawPath(curves);
        Caption(canvas, "quad + cubic", 140, 228);

        var triangle = new PathF();
        triangle.MoveTo(270, 220);
        triangle.LineTo(320, 145);
        triangle.LineTo(370, 220);
        triangle.Close();
        canvas.FillColor = Violet.WithAlpha(0.6f);
        canvas.FillPath(triangle);
        canvas.StrokeColor = Ink;
        canvas.StrokeSize = 3;
        canvas.DrawPath(triangle);
        Caption(canvas, "closed path", 260, 228);

        // The same five-point star, non-zero then even-odd: even-odd leaves the middle empty.
        var star = Star(110, 320, 60);
        canvas.FillColor = Amber;
        canvas.FillPath(star, WindingMode.NonZero);
        Caption(canvas, "non-zero", 50, 380);

        star = Star(290, 320, 60);
        canvas.FillPath(star, WindingMode.EvenOdd);
        Caption(canvas, "even-odd", 230, 380);
    }

    static PathF Star(float cx, float cy, float r)
    {
        var path = new PathF();
        for (var i = 0; i < 5; i++)
        {
            var a = -Math.PI / 2 + i * 4 * Math.PI / 5;
            var x = cx + r * (float)Math.Cos(a);
            var y = cy + r * (float)Math.Sin(a);
            if (i == 0)
                path.MoveTo(x, y);
            else
                path.LineTo(x, y);
        }
        path.Close();
        return path;
    }

    // Linear and radial gradients relative to a rectangle, through rounded shapes and paths, and with a shadow.
    static void Gradients(ICanvas canvas)
    {
        var horizontal = new RectF(30, 30, 340, 60);
        canvas.SetFillPaint(new LinearGradientPaint([new PaintGradientStop(0, Violet), new PaintGradientStop(0.5f, Pink), new PaintGradientStop(1, Amber)],
            new Point(0, 0), new Point(1, 0)), horizontal);
        canvas.FillRoundedRectangle(horizontal, 16);
        Caption(canvas, "linear, 3 stops, left → right", 30, 96, 340);

        var diagonal = new RectF(30, 140, 150, 150);
        canvas.SetFillPaint(new LinearGradientPaint([new PaintGradientStop(0, Cyan), new PaintGradientStop(1, Violet)],
            new Point(0, 0), new Point(1, 1)), diagonal);
        canvas.FillEllipse(diagonal);
        Caption(canvas, "diagonal in ellipse", 30, 296, 150);

        var radial = new RectF(220, 140, 150, 150);
        canvas.SetFillPaint(new RadialGradientPaint([new PaintGradientStop(0, Colors.White), new PaintGradientStop(0.4f, Amber), new PaintGradientStop(1, Colors.Transparent)],
            new Point(0.35, 0.35), 0.6), radial);
        canvas.FillRectangle(radial);
        Caption(canvas, "radial off-centre", 220, 296, 150);

        canvas.SaveState();
        canvas.SetShadow(new SizeF(0, 10), 16, Colors.Black.WithAlpha(0.8f));
        var card = new RectF(60, 330, 280, 40);
        canvas.SetFillPaint(new LinearGradientPaint([new PaintGradientStop(0, Emerald), new PaintGradientStop(1, Cyan)],
            new Point(0, 0), new Point(1, 0)), card);
        canvas.FillRoundedRectangle(card, 20);
        canvas.RestoreState();
        Caption(canvas, "gradient + shadow (down)", 60, 374, 280);
    }

    // Single-line text on a baseline, text laid out in rectangles with the 9 alignments, weights and styles, rich text.
    static void Text(ICanvas canvas)
    {
        // A baseline guide: the three strings sit on it, left-, centre- and right-aligned at the dots.
        canvas.StrokeColor = Guide;
        canvas.StrokeSize = 1;
        canvas.DrawLine(20, 50, 380, 50);
        canvas.FillColor = Guide;
        canvas.FillCircle(30, 50, 3);
        canvas.FillCircle(200, 50, 3);
        canvas.FillCircle(370, 50, 3);
        canvas.FontColor = Ink;
        canvas.FontSize = 28;
        canvas.Font = GraphicsFont.DefaultBold;
        canvas.DrawString("Left", 30, 50, HorizontalAlignment.Left);
        canvas.DrawString("Centre", 200, 50, HorizontalAlignment.Center);
        canvas.DrawString("Right", 370, 50, HorizontalAlignment.Right);
        Caption(canvas, "baseline at y, x = left / centre / right", 60, 58, 280);

        // Nine boxes: rows are top / centre / bottom, columns left / centre / right.
        canvas.Font = GraphicsFont.Default;
        canvas.FontSize = 16;
        HorizontalAlignment[] columns = [HorizontalAlignment.Left, HorizontalAlignment.Center, HorizontalAlignment.Right];
        VerticalAlignment[] rows = [VerticalAlignment.Top, VerticalAlignment.Center, VerticalAlignment.Bottom];
        for (var r = 0; r < 3; r++)
        {
            for (var c = 0; c < 3; c++)
            {
                var x = 20 + c * 122;
                var y = 92 + r * 52;
                canvas.StrokeColor = Color.FromArgb("#3A405A");
                canvas.DrawRectangle(x, y, 116, 46);
                canvas.FontColor = Ink;
                canvas.DrawString($"{rows[r]} {columns[c]}", x, y, 116, 46, columns[c], rows[r]);
            }
        }

        // Weights through IFont, and the system font in italic.
        int[] weights = [FontWeights.Light, FontWeights.Regular, FontWeights.SemiBold, FontWeights.Heavy];
        canvas.FontSize = 24;
        for (var i = 0; i < weights.Length; i++)
        {
            canvas.Font = new GraphicsFont(null, weights[i]);
            canvas.FontColor = i % 2 == 0 ? Cyan : Amber;
            canvas.DrawString("Aa", 40 + i * 64, 280, HorizontalAlignment.Left);
        }
        canvas.Font = new GraphicsFont(null, FontWeights.Regular, FontStyleType.Italic);
        canvas.FontColor = Pink;
        canvas.DrawString("Italic", 300, 280, HorizontalAlignment.Left);

        // Wrapped text clipped to its box, then rich text.
        canvas.Font = GraphicsFont.Default;
        canvas.FontSize = 15;
        canvas.FontColor = Muted;
        canvas.DrawString("Long text wraps inside its rectangle and is clipped at the bottom edge of it, as on iOS.",
            20, 296, 180, 54, HorizontalAlignment.Left, VerticalAlignment.Top);
        canvas.StrokeColor = Color.FromArgb("#3A405A");
        canvas.DrawRectangle(20, 296, 180, 54);

        var rich = new AttributedText("Rich bold italic underlined text", [
            new AttributedTextRun(5, 4, new TextAttributes { [TextAttribute.Bold] = "true" }),
            new AttributedTextRun(10, 6, new TextAttributes { [TextAttribute.Italic] = "true", [TextAttribute.Color] = "#F472B6" }),
            new AttributedTextRun(17, 10, new TextAttributes { [TextAttribute.Underline] = "true" }),
        ]);
        canvas.FontSize = 18;
        canvas.FontColor = Ink;
        canvas.DrawText(rich, 214, 296, 170, 60);
        Caption(canvas, "wrap + clip · rich text", 100, 368, 200);
    }

    // Clip to a path, to a rectangle, and punch a hole out of the clip.
    static void Clipping(ICanvas canvas)
    {
        void Stripes(float x, float y, float size)
        {
            for (var i = 0; i < 10; i++)
            {
                canvas.FillColor = i % 2 == 0 ? Violet : Cyan;
                canvas.FillRectangle(x + i * size / 10, y, size / 10, size);
            }
        }

        canvas.SaveState();
        var circle = new PathF();
        circle.AppendCircle(100, 100, 70);
        canvas.ClipPath(circle);
        Stripes(30, 30, 140);
        canvas.RestoreState();
        Caption(canvas, "ClipPath (circle)", 20, 176, 160);

        canvas.SaveState();
        canvas.ClipRectangle(250, 50, 100, 100);
        Stripes(230, 30, 140);
        canvas.RestoreState();
        canvas.StrokeColor = Guide;
        canvas.StrokeSize = 1;
        canvas.DrawRectangle(230, 30, 140, 140);
        Caption(canvas, "ClipRectangle", 220, 176, 160);

        canvas.SaveState();
        canvas.SubtractFromClip(80, 250, 60, 60);
        Stripes(40, 210, 140);
        canvas.RestoreState();
        Caption(canvas, "SubtractFromClip", 30, 356, 160);

        // Even-odd clip: a ring.
        canvas.SaveState();
        var ring = new PathF();
        ring.AppendCircle(300, 280, 70);
        ring.AppendCircle(300, 280, 35);
        canvas.ClipPath(ring, WindingMode.EvenOdd);
        Stripes(230, 210, 140);
        canvas.RestoreState();
        Caption(canvas, "ClipPath even-odd", 220, 356, 160);
    }

    // Shadows (offset follows the y-down space), alpha, blend modes.
    static void Compositing(ICanvas canvas)
    {
        canvas.SaveState();
        canvas.SetShadow(new SizeF(12, 12), 8, Colors.Black.WithAlpha(0.9f));
        canvas.FillColor = Cyan;
        canvas.FillRoundedRectangle(30, 30, 100, 80, 14);
        canvas.SetShadow(new SizeF(0, 0), 24, Amber);
        canvas.FillColor = Amber;
        canvas.FillEllipse(170, 30, 80, 80);
        canvas.SetShadow(new SizeF(-10, -10), 4, Pink.WithAlpha(0.9f));
        canvas.StrokeColor = Ink;
        canvas.StrokeSize = 6;
        canvas.DrawLine(290, 100, 370, 40);
        canvas.RestoreState();
        Caption(canvas, "shadow +12,+12", 20, 122);
        Caption(canvas, "glow", 150, 122);
        Caption(canvas, "shadow -10,-10", 270, 122);

        // Alpha applies to everything drawn while set.
        float[] alphas = [1, 0.75f, 0.5f, 0.25f];
        for (var i = 0; i < alphas.Length; i++)
        {
            canvas.SaveState();
            canvas.Alpha = alphas[i];
            canvas.FillColor = Violet;
            canvas.FillRectangle(30 + i * 40, 160, 60, 60);
            canvas.RestoreState();
        }
        Caption(canvas, "alpha 1 → 0.25", 30, 228, 180);

        // Blend modes: three circles in multiply and screen.
        void Venn(float x, float y, BlendMode mode)
        {
            canvas.SaveState();
            canvas.BlendMode = mode;
            canvas.FillColor = Color.FromArgb("#FF4D6D");
            canvas.FillCircle(x, y, 34);
            canvas.FillColor = Color.FromArgb("#3DDC97");
            canvas.FillCircle(x + 30, y, 34);
            canvas.FillColor = Color.FromArgb("#4C8DFF");
            canvas.FillCircle(x + 15, y + 26, 34);
            canvas.RestoreState();
        }

        canvas.FillColor = Colors.White;
        canvas.FillRoundedRectangle(230, 150, 150, 110, 12);
        Venn(275, 185, BlendMode.Multiply);
        Caption(canvas, "multiply on white", 245, 268);

        Venn(70, 300, BlendMode.Screen);
        Caption(canvas, "screen", 30, 370);

        // Antialiasing off: a jagged diagonal next to a smooth one.
        canvas.StrokeColor = Ink;
        canvas.StrokeSize = 3;
        canvas.Antialias = false;
        canvas.DrawLine(240, 300, 300, 360);
        canvas.Antialias = true;
        canvas.DrawLine(300, 300, 360, 360);
        Caption(canvas, "aliased / smooth", 240, 370);
    }

    // Images drawn, rotated and scaled through transforms; image and pattern paints.
    void Images(ICanvas canvas)
    {
        if (Image is { } image)
        {
            canvas.DrawImage(image, 30, 30, 100, 150);
            Caption(canvas, "DrawImage", 20, 186);

            canvas.SaveState();
            canvas.Rotate(10, 210, 100);
            canvas.SetShadow(new SizeF(0, 8), 12, Colors.Black.WithAlpha(0.7f));
            canvas.DrawImage(image, 165, 30, 90, 140);
            canvas.RestoreState();
            Caption(canvas, "rotated 10°", 150, 186);

            // A skew through ConcatenateTransform, at half alpha.
            canvas.SaveState();
            canvas.ConcatenateTransform(Matrix3x2.CreateSkew(-0.25f, 0, new Vector2(330, 105)));
            canvas.Alpha = 0.5f;
            canvas.DrawImage(image, 290, 30, 80, 150);
            canvas.RestoreState();
            Caption(canvas, "skew + alpha 0.5", 270, 186);
        }
        if (Tile is { } tile)
        {
            var tiled = new RectF(30, 220, 160, 130);
            canvas.SetFillPaint(new ImagePaint { Image = tile }, tiled);
            canvas.FillRoundedRectangle(tiled, 18);
            Caption(canvas, "ImagePaint (tiled)", 30, 356, 160);
        }
        if (Image == null)
        {
            canvas.FontColor = Muted;
            canvas.FontSize = 18;
            canvas.DrawString("Loading artwork…", 0, 0, 400, 200, HorizontalAlignment.Center, VerticalAlignment.Center);
        }

        // A pattern paint: a dot grid drawn by IPattern.
        var patterned = new RectF(220, 220, 150, 130);
        canvas.SetFillPaint(new PatternPaint { Pattern = new DotPattern() }, patterned);
        canvas.FillEllipse(patterned);
        Caption(canvas, "PatternPaint", 215, 356, 160);
    }

    sealed class DotPattern : IPattern
    {
        public float Width => 16;
        public float Height => 16;
        public float StepX => 16;
        public float StepY => 16;

        public void Draw(ICanvas canvas)
        {
            canvas.FillColor = Color.FromArgb("#1F2333");
            canvas.FillRectangle(0, 0, 16, 16);
            canvas.FillColor = Amber;
            canvas.FillCircle(8, 8, 4);
        }
    }
}

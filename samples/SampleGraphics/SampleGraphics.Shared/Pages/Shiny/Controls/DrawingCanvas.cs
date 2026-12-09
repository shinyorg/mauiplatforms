using Microsoft.Maui.Graphics;

namespace Sample.Controls;

public class DrawingCanvas : GraphicsView, IDrawable
{
    readonly List<List<PointF>> committedStrokes = [];
    List<PointF> activeStroke = [];

    public static readonly BindableProperty StrokeColorProperty = BindableProperty.Create(
        nameof(StrokeColor),
        typeof(Color),
        typeof(DrawingCanvas),
        Colors.Black);

    public static readonly BindableProperty StrokeWidthProperty = BindableProperty.Create(
        nameof(StrokeWidth),
        typeof(float),
        typeof(DrawingCanvas),
        3f);

    public Color StrokeColor
    {
        get => (Color)GetValue(StrokeColorProperty);
        set => SetValue(StrokeColorProperty, value);
    }

    public float StrokeWidth
    {
        get => (float)GetValue(StrokeWidthProperty);
        set => SetValue(StrokeWidthProperty, value);
    }

    public DrawingCanvas()
    {
        Drawable = this;

        StartInteraction += OnStartInteraction;
        DragInteraction += OnDragInteraction;
        EndInteraction += OnEndInteraction;
    }

    void OnStartInteraction(object? sender, TouchEventArgs e)
    {
        if (e.Touches.Length == 0)
            return;

        activeStroke = [e.Touches[0]];
        Invalidate();
    }

    void OnDragInteraction(object? sender, TouchEventArgs e)
    {
        if (e.Touches.Length == 0 || activeStroke.Count == 0)
            return;

        activeStroke.Add(e.Touches[0]);
        Invalidate();
    }

    void OnEndInteraction(object? sender, TouchEventArgs e)
    {
        if (activeStroke.Count > 1)
            committedStrokes.Add(activeStroke);

        activeStroke = [];
        Invalidate();
    }

    public void Clear()
    {
        committedStrokes.Clear();
        activeStroke = [];
        Invalidate();
    }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        canvas.StrokeColor = StrokeColor;
        canvas.StrokeSize = StrokeWidth;
        canvas.StrokeLineCap = LineCap.Round;
        canvas.StrokeLineJoin = LineJoin.Round;

        foreach (var stroke in committedStrokes)
            DrawStroke(canvas, stroke);

        if (activeStroke.Count > 1)
            DrawStroke(canvas, activeStroke);
    }

    static void DrawStroke(ICanvas canvas, List<PointF> points)
    {
        if (points.Count < 2)
            return;

        var path = new PathF();
        path.MoveTo(points[0]);
        for (var i = 1; i < points.Count; i++)
            path.LineTo(points[i]);

        canvas.DrawPath(path);
    }

    public Stream? ExportToPng(int width, int height)
    {
        if (committedStrokes.Count == 0)
            return null;

        // Find bounding box of all strokes
        var allPoints = committedStrokes.SelectMany(s => s).ToList();
        if (allPoints.Count == 0)
            return null;

        var minX = allPoints.Min(p => p.X);
        var minY = allPoints.Min(p => p.Y);
        var maxX = allPoints.Max(p => p.X);
        var maxY = allPoints.Max(p => p.Y);
        var strokeWidth = (float)Width > 0 ? (float)Width : 300f;
        var strokeHeight = (float)Height > 0 ? (float)Height : 150f;

        // Scale strokes to fit the export dimensions
        var scaleX = width / strokeWidth;
        var scaleY = height / strokeHeight;

        // The controls sample exports through MAUI's platform bitmap service, which plain net11.0 lacks. Here the strokes
        // are recorded with the backend's canvas and drawn off screen by the host's rasterizer (CoreGraphics on Apple,
        // an offscreen Canvas 2D in the browser).
        if (Microsoft.Maui.Platform.MauiGraphics.MgGraphics.Rasterizer is not { } rasterize)
            return null;
        using var recorder = new Microsoft.Maui.Platform.MauiGraphics.MgCanvas(Microsoft.Maui.Platform.MauiGraphics.RenderRect.Create(width, height));
        recorder.Clear(Microsoft.Maui.Platform.MauiGraphics.RenderColors.White);
        var paint = new Microsoft.Maui.Platform.MauiGraphics.RenderPaint
        {
            IsAntialias = true,
            Style = Microsoft.Maui.Platform.MauiGraphics.RenderPaintStyle.Stroke,
            Color = Microsoft.Maui.Platform.MauiGraphics.MgPaints.ToRender(StrokeColor),
            StrokeWidth = StrokeWidth * Math.Min(scaleX, scaleY),
            StrokeCap = Microsoft.Maui.Platform.MauiGraphics.RenderStrokeCap.Round,
            StrokeJoin = Microsoft.Maui.Platform.MauiGraphics.RenderStrokeJoin.Round,
        };

        foreach (var stroke in committedStrokes.Where(s => s.Count >= 2))
        {
            var path = new Microsoft.Maui.Platform.MauiGraphics.RenderPath();
            path.MoveTo(stroke[0].X * scaleX, stroke[0].Y * scaleY);
            for (var i = 1; i < stroke.Count; i++)
                path.LineTo(stroke[i].X * scaleX, stroke[i].Y * scaleY);
            recorder.DrawPath(path, paint);
        }

        if (rasterize(recorder.EndRecording(), width, height) is not { } bitmap)
            return null;
        var ms = new MemoryStream(bitmap.EncodePng());
        return ms;
    }
}

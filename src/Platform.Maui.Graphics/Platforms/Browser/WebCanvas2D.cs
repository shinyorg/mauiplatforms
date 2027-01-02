using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using Microsoft.Maui.Platform.MauiGraphics.Web.Interop;

namespace Microsoft.Maui.Platform.MauiGraphics.Web;

/// <summary>
/// A Microsoft.Maui.Graphics <see cref="ICanvas"/> over the page's HTML canvas (Canvas 2D). Calls are encoded into one
/// float command buffer per frame, which maui-mg-web.js replays onto the 2D context in a single interop call
/// (<see cref="Flush"/>). Paths are sent once and drawn by id after that (a JS Path2D per <see cref="PathF"/>), and so
/// are images (an offscreen canvas per <see cref="WebImage"/>).
/// </summary>
[SupportedOSPlatform("browser")]
public sealed class WebCanvas2D : ICanvas
{
	// Opcodes, shared with maui-mg-web.js (drawFrame).
	internal const int OpSave = 1, OpRestore = 2, OpTransform = 3, OpFillColor = 4, OpStrokeColor = 5, OpStrokeWidth = 6,
		OpLineCap = 7, OpLineJoin = 8, OpMiter = 9, OpDash = 10, OpAlpha = 11, OpBlend = 12, OpShadow = 13,
		OpDefinePath = 20, OpReleasePath = 21, OpFillPath = 22, OpStrokePath = 23, OpClipPath = 24, OpClipRect = 25, OpSubtractRect = 26,
		OpFillRect = 30, OpStrokeRect = 31, OpFillRoundRect = 32, OpStrokeRoundRect = 33, OpFillEllipse = 34, OpStrokeEllipse = 35, OpLine = 36,
		OpLinearGradient = 40, OpRadialGradient = 41,
		OpDrawImage = 50, OpReleaseImage = 51, OpSmoothing = 52,
		OpBeginLayer = 60, OpEndLayer = 61,
		OpGlyphs = 70,
		OpClear = 80;

	// Path commands inside OpDefinePath.
	const int PathMove = 0, PathLine = 1, PathQuad = 2, PathCubic = 3, PathClose = 4;

	struct State
	{
		public Color? Fill;
		public Color? Stroke;
		public float StrokeWidth;
		public LineCap Cap;
		public LineJoin Join;
		public float Miter;
		public float Alpha;
		public BlendMode Blend;
		public bool Dashed;
		public bool Shadowed;
		public bool Smoothing;
	}

	sealed class PathHandle(int id)
	{
		public int Id { get; } = id;

		~PathHandle() => ReleasedPaths.Enqueue(Id);
	}

	static readonly ConditionalWeakTable<PathF, PathHandle> Paths = new();
	internal static readonly ConcurrentQueue<int> ReleasedPaths = new();
	internal static readonly ConcurrentQueue<int> ReleasedImages = new();
	static int s_nextPathId;

	float[] _buffer = new float[1 << 16];
	int _length;
	readonly List<State> _states = new();
	State _state = Initial;
	Paint? _fillPaint;
	float[]? _dashPattern;
	float _dashOffset;
	float _strokeSize = 1;

	static readonly State Initial = new() { StrokeWidth = 1, Miter = 10, Alpha = 1, Blend = BlendMode.Normal, Smoothing = true };

	public float DisplayScale { get; set; } = 1;

	/// <summary>Starts a frame: forgets the state of the last one (the JS side resets its context too).</summary>
	internal void Begin()
	{
		_length = 0;
		_states.Clear();
		_state = Initial;
		_fillPaint = null;
		_dashPattern = null;
		while (ReleasedPaths.TryDequeue(out var path))
			Write(OpReleasePath, path);
		while (ReleasedImages.TryDequeue(out var image))
			Write(OpReleaseImage, image);
	}

	/// <summary>Plays the commands into an offscreen canvas and returns its pixels (premultiplied RGBA).</summary>
	internal RenderBitmap Rasterize(int width, int height)
	{
		var pixels = MgWebJs.RasterizeFrame(_buffer.AsSpan(0, _length), width, height);
		_length = 0;
		RenderBitmap.Premultiply(pixels);
		return new RenderBitmap(width, height, pixels);
	}

	/// <summary>Sends the frame's commands to the 2D context.</summary>
	internal void Flush(int width, int height)
	{
		MgWebJs.DrawFrame(_buffer.AsSpan(0, _length), width, height);
		_length = 0;
	}

	// ── Encoding ───────────────────────────────────────────────────────────

	void Ensure(int count)
	{
		if (_length + count <= _buffer.Length)
			return;
		Array.Resize(ref _buffer, Math.Max(_buffer.Length * 2, _length + count));
	}

	internal void Write(float op)
	{
		Ensure(1);
		_buffer[_length++] = op;
	}

	internal void Write(float op, float a)
	{
		Ensure(2);
		_buffer[_length++] = op;
		_buffer[_length++] = a;
	}

	internal void Write(float op, float a, float b)
	{
		Ensure(3);
		_buffer[_length++] = op;
		_buffer[_length++] = a;
		_buffer[_length++] = b;
	}

	internal void Write(float op, float a, float b, float c, float d)
	{
		Ensure(5);
		_buffer[_length++] = op;
		_buffer[_length++] = a;
		_buffer[_length++] = b;
		_buffer[_length++] = c;
		_buffer[_length++] = d;
	}

	internal void Write(float op, float a, float b, float c, float d, float e)
	{
		Ensure(6);
		_buffer[_length++] = op;
		_buffer[_length++] = a;
		_buffer[_length++] = b;
		_buffer[_length++] = c;
		_buffer[_length++] = d;
		_buffer[_length++] = e;
	}

	internal void WriteColor(int op, Color? color)
	{
		var c = color ?? Colors.Transparent;
		Write(op, c.Red, c.Green, c.Blue, c.Alpha);
	}

	/// <summary>The id of <paramref name="path"/>'s Path2D, sending its outline the first time.</summary>
	internal int PathId(PathF path)
	{
		if (Paths.TryGetValue(path, out var handle))
			return handle.Id;
		handle = new PathHandle(Interlocked.Increment(ref s_nextPathId));
		Paths.Add(path, handle);
		DefinePath(handle.Id, path);
		return handle.Id;
	}

	void DefinePath(int id, PathF path)
	{
		// Arcs (PathF.AddArc) are rare here (the scene's paths come from RenderPath): sent flattened.
		var source = path.SegmentTypes.Any(t => t == PathOperation.Arc) ? path.GetFlattenedPath() : path;
		var points = source.Points.ToArray();
		var types = source.SegmentTypes.ToArray();
		Ensure(3 + types.Length + points.Length * 2);
		_buffer[_length++] = OpDefinePath;
		_buffer[_length++] = id;
		var countAt = _length++;
		var start = _length;
		var p = 0;
		foreach (var type in types)
		{
			switch (type)
			{
				case PathOperation.Move:
					_buffer[_length++] = PathMove;
					WritePoints(points, ref p, 1);
					break;
				case PathOperation.Line:
					_buffer[_length++] = PathLine;
					WritePoints(points, ref p, 1);
					break;
				case PathOperation.Quad:
					_buffer[_length++] = PathQuad;
					WritePoints(points, ref p, 2);
					break;
				case PathOperation.Cubic:
					_buffer[_length++] = PathCubic;
					WritePoints(points, ref p, 3);
					break;
				case PathOperation.Close:
					_buffer[_length++] = PathClose;
					break;
			}
		}
		_buffer[countAt] = _length - start;
	}

	void WritePoints(PointF[] points, ref int index, int count)
	{
		for (var i = 0; i < count && index < points.Length; i++, index++)
		{
			_buffer[_length++] = points[index].X;
			_buffer[_length++] = points[index].Y;
		}
	}

	// ── State ──────────────────────────────────────────────────────────────

	public float StrokeSize
	{
		set
		{
			_strokeSize = value;
			if (_state.StrokeWidth == value)
				return;
			_state.StrokeWidth = value;
			Write(OpStrokeWidth, value);
		}
	}

	public float MiterLimit
	{
		set
		{
			if (_state.Miter == value)
				return;
			_state.Miter = value;
			Write(OpMiter, value);
		}
	}

	public Color StrokeColor
	{
		set
		{
			if (Equals(_state.Stroke, value))
				return;
			_state.Stroke = value;
			WriteColor(OpStrokeColor, value);
		}
	}

	public LineCap StrokeLineCap
	{
		set
		{
			if (_state.Cap == value)
				return;
			_state.Cap = value;
			Write(OpLineCap, (int)value);
		}
	}

	public LineJoin StrokeLineJoin
	{
		set
		{
			if (_state.Join == value)
				return;
			_state.Join = value;
			Write(OpLineJoin, (int)value);
		}
	}

	public float[] StrokeDashPattern
	{
		set
		{
			_dashPattern = value;
			WriteDash();
		}
	}

	public float StrokeDashOffset
	{
		set
		{
			_dashOffset = value;
			if (_dashPattern is not null)
				WriteDash();
		}
	}

	/// <summary>Maui.Graphics' dash pattern is in stroke widths.</summary>
	void WriteDash()
	{
		var pattern = _dashPattern;
		if (pattern is null or { Length: 0 })
		{
			if (!_state.Dashed)
				return;
			_state.Dashed = false;
			Write(OpDash, 0, 0);
			return;
		}
		_state.Dashed = true;
		Ensure(3 + pattern.Length);
		_buffer[_length++] = OpDash;
		_buffer[_length++] = pattern.Length;
		foreach (var value in pattern)
			_buffer[_length++] = value * _strokeSize;
		_buffer[_length++] = _dashOffset * _strokeSize;
	}

	public Color FillColor
	{
		set
		{
			_fillPaint = null;
			if (Equals(_state.Fill, value))
				return;
			_state.Fill = value;
			WriteColor(OpFillColor, value);
		}
	}

	public Color FontColor
	{
		set { }
	}

	public IFont Font
	{
		set { }
	}

	public float FontSize
	{
		set { }
	}

	public float Alpha
	{
		set
		{
			if (_state.Alpha == value)
				return;
			_state.Alpha = value;
			Write(OpAlpha, value);
		}
	}

	public bool Antialias
	{
		set { }
	}

	public BlendMode BlendMode
	{
		set
		{
			if (_state.Blend == value)
				return;
			_state.Blend = value;
			Write(OpBlend, (int)value);
		}
	}

	/// <summary>Image smoothing (bilinear) on or off for the images drawn next.</summary>
	internal bool ImageSmoothing
	{
		set
		{
			if (_state.Smoothing == value)
				return;
			_state.Smoothing = value;
			Write(OpSmoothing, value ? 1 : 0);
		}
	}

	public void SaveState()
	{
		_states.Add(_state);
		Write(OpSave);
	}

	public bool RestoreState()
	{
		if (_states.Count == 0)
			return false;
		_state = _states[^1];
		_states.RemoveAt(_states.Count - 1);
		Write(OpRestore);
		return true;
	}

	public void ResetState()
	{
		while (RestoreState())
		{
		}
	}

	public void SetShadow(SizeF offset, float blur, Color color)
	{
		if (color is null || color.Alpha == 0)
		{
			if (!_state.Shadowed)
				return;
			_state.Shadowed = false;
			Write(OpShadow, 0, 0, 0, 0, 0);
			Write(0, 0);
			return;
		}
		_state.Shadowed = true;
		Ensure(8);
		_buffer[_length++] = OpShadow;
		_buffer[_length++] = offset.Width;
		_buffer[_length++] = offset.Height;
		_buffer[_length++] = blur;
		_buffer[_length++] = color.Red;
		_buffer[_length++] = color.Green;
		_buffer[_length++] = color.Blue;
		_buffer[_length++] = color.Alpha;
	}

	public void SetFillPaint(Paint paint, RectF rectangle)
	{
		switch (paint)
		{
			case SolidPaint solid:
				FillColor = solid.Color;
				return;
			case LinearGradientPaint linear:
				WriteGradient(OpLinearGradient, linear.GradientStops,
					rectangle.X + (float)linear.StartPoint.X * rectangle.Width, rectangle.Y + (float)linear.StartPoint.Y * rectangle.Height,
					rectangle.X + (float)linear.EndPoint.X * rectangle.Width, rectangle.Y + (float)linear.EndPoint.Y * rectangle.Height,
					0);
				_fillPaint = paint;
				return;
			case RadialGradientPaint radial:
				WriteGradient(OpRadialGradient, radial.GradientStops,
					rectangle.X + (float)radial.Center.X * rectangle.Width, rectangle.Y + (float)radial.Center.Y * rectangle.Height,
					(float)radial.Radius * Math.Max(rectangle.Width, rectangle.Height), 0, 0);
				_fillPaint = paint;
				return;
			default:
				FillColor = paint?.ForegroundColor ?? Colors.Transparent;
				return;
		}
	}

	/// <summary>A gradient fill for the next fill only (as Maui.Graphics' paints are used), then the fill color again.</summary>
	void WriteGradient(int op, PaintGradientStop[] stops, float a, float b, float c, float d, float e)
	{
		Ensure(7 + stops.Length * 5);
		_buffer[_length++] = op;
		_buffer[_length++] = a;
		_buffer[_length++] = b;
		_buffer[_length++] = c;
		_buffer[_length++] = d;
		_buffer[_length++] = e;
		_buffer[_length++] = stops.Length;
		foreach (var stop in stops)
		{
			var color = stop.Color ?? Colors.Transparent;
			_buffer[_length++] = Math.Clamp(stop.Offset, 0, 1);
			_buffer[_length++] = color.Red;
			_buffer[_length++] = color.Green;
			_buffer[_length++] = color.Blue;
			_buffer[_length++] = color.Alpha;
		}
	}

	// ── Transforms and clips ───────────────────────────────────────────────

	public void Rotate(float degrees, float x, float y)
	{
		Translate(x, y);
		Rotate(degrees);
		Translate(-x, -y);
	}

	public void Rotate(float degrees) => ConcatenateTransform(Matrix3x2.CreateRotation(degrees * MathF.PI / 180));

	public void Scale(float sx, float sy) => ConcatenateTransform(Matrix3x2.CreateScale(sx, sy));

	public void Translate(float tx, float ty) => ConcatenateTransform(Matrix3x2.CreateTranslation(tx, ty));

	public void ConcatenateTransform(Matrix3x2 m)
	{
		if (m.IsIdentity)
			return;
		Ensure(7);
		_buffer[_length++] = OpTransform;
		_buffer[_length++] = m.M11;
		_buffer[_length++] = m.M12;
		_buffer[_length++] = m.M21;
		_buffer[_length++] = m.M22;
		_buffer[_length++] = m.M31;
		_buffer[_length++] = m.M32;
	}

	public void ClipPath(PathF path, WindingMode windingMode = WindingMode.NonZero)
	{
		var id = PathId(path);
		Write(OpClipPath, id, windingMode == WindingMode.EvenOdd ? 1 : 0);
	}

	public void ClipRectangle(float x, float y, float width, float height) => Write(OpClipRect, x, y, width, height);

	public void SubtractFromClip(float x, float y, float width, float height) => Write(OpSubtractRect, x, y, width, height);

	// ── Drawing ────────────────────────────────────────────────────────────

	/// <summary>Writes the op of a fill, after its gradient if one was set (it applies to this fill only).</summary>
	void Fill(float op, float x, float y, float width, float height)
	{
		Write(op, x, y, width, height);
		_fillPaint = null;
	}

	public void DrawPath(PathF path)
	{
		var id = PathId(path);
		Write(OpStrokePath, id);
	}

	public void FillPath(PathF path, WindingMode windingMode)
	{
		var id = PathId(path);
		Write(OpFillPath, id, windingMode == WindingMode.EvenOdd ? 1 : 0);
		_fillPaint = null;
	}

	public void DrawLine(float x1, float y1, float x2, float y2) => Write(OpLine, x1, y1, x2, y2);

	public void DrawArc(float x, float y, float width, float height, float startAngle, float endAngle, bool clockwise, bool closed)
	{
		var path = new PathF();
		path.AddArc(x, y, x + width, y + height, startAngle, endAngle, clockwise);
		if (closed)
			path.Close();
		DrawTransientPath(path, fill: false);
	}

	public void FillArc(float x, float y, float width, float height, float startAngle, float endAngle, bool clockwise)
	{
		var path = new PathF();
		path.AddArc(x, y, x + width, y + height, startAngle, endAngle, clockwise);
		path.Close();
		DrawTransientPath(path, fill: true);
	}

	/// <summary>A path drawn once: defined, drawn and released in the same frame.</summary>
	void DrawTransientPath(PathF path, bool fill)
	{
		var id = Interlocked.Increment(ref s_nextPathId);
		DefinePath(id, path);
		if (fill)
			Write(OpFillPath, id, 0);
		else
			Write(OpStrokePath, id);
		Write(OpReleasePath, id);
		_fillPaint = null;
	}

	public void DrawRectangle(float x, float y, float width, float height) => Write(OpStrokeRect, x, y, width, height);

	public void FillRectangle(float x, float y, float width, float height) => Fill(OpFillRect, x, y, width, height);

	public void DrawRoundedRectangle(float x, float y, float width, float height, float cornerRadius)
		=> Write(OpStrokeRoundRect, x, y, width, height, cornerRadius);

	public void FillRoundedRectangle(float x, float y, float width, float height, float cornerRadius)
	{
		Write(OpFillRoundRect, x, y, width, height, cornerRadius);
		_fillPaint = null;
	}

	public void DrawEllipse(float x, float y, float width, float height) => Write(OpStrokeEllipse, x, y, width, height);

	public void FillEllipse(float x, float y, float width, float height) => Fill(OpFillEllipse, x, y, width, height);

	/// <summary>Text is drawn as glyph runs (<see cref="WebPlatformCanvas"/>); strings aren't used by the backend.</summary>
	public void DrawString(string value, float x, float y, HorizontalAlignment horizontalAlignment)
	{
	}

	public void DrawString(string value, float x, float y, float width, float height, HorizontalAlignment horizontalAlignment, VerticalAlignment verticalAlignment, TextFlow textFlow = TextFlow.ClipBounds, float lineSpacingAdjustment = 0)
	{
	}

	public void DrawText(Microsoft.Maui.Graphics.Text.IAttributedText value, float x, float y, float width, float height)
	{
	}

	public void DrawImage(Microsoft.Maui.Graphics.IImage image, float x, float y, float width, float height)
	{
		if (image is WebImage web)
			Write(OpDrawImage, web.Id, x, y, width, height);
	}

	public SizeF GetStringSize(string value, IFont font, float fontSize) => new(value.Length * fontSize * 0.55f, fontSize * 1.2f);

	public SizeF GetStringSize(string value, IFont font, float fontSize, HorizontalAlignment horizontalAlignment, VerticalAlignment verticalAlignment)
		=> GetStringSize(value, font, fontSize);
}

/// <summary>An image the page's 2D context draws: an offscreen canvas in maui-mg-web.js holding the pixels, by id.</summary>
[SupportedOSPlatform("browser")]
public sealed class WebImage : Microsoft.Maui.Graphics.IImage
{
	static int s_nextId;
	bool _disposed;

	internal WebImage(RenderBitmap bitmap)
	{
		Id = Interlocked.Increment(ref s_nextId);
		Width = bitmap.Width;
		Height = bitmap.Height;
		// ImageData is unpremultiplied.
		var pixels = (byte[])bitmap.Pixels.Clone();
		for (var i = 0; i + 3 < pixels.Length; i += 4)
		{
			var a = pixels[i + 3];
			if (a is not (0 or 255))
			{
				pixels[i] = (byte)Math.Min(255, pixels[i] * 255 / a);
				pixels[i + 1] = (byte)Math.Min(255, pixels[i + 1] * 255 / a);
				pixels[i + 2] = (byte)Math.Min(255, pixels[i + 2] * 255 / a);
			}
		}
		MgWebJs.DefineImage(Id, bitmap.Width, bitmap.Height, pixels);
	}

	internal int Id { get; }

	public float Width { get; }

	public float Height { get; }

	public Microsoft.Maui.Graphics.IImage Downsize(float maxWidthOrHeight, bool disposeOriginal = false) => this;

	public Microsoft.Maui.Graphics.IImage Downsize(float maxWidth, float maxHeight, bool disposeOriginal = false) => this;

	public Microsoft.Maui.Graphics.IImage Resize(float width, float height, ResizeMode resizeMode = ResizeMode.Fit, bool disposeOriginal = false) => this;

	public void Save(Stream stream, ImageFormat format = ImageFormat.Png, float quality = 1) => throw new NotSupportedException();

	public Task SaveAsync(Stream stream, ImageFormat format = ImageFormat.Png, float quality = 1) => throw new NotSupportedException();

	public Microsoft.Maui.Graphics.IImage ToPlatformImage() => this;

	public void Draw(ICanvas canvas, RectF dirtyRect) => canvas.DrawImage(this, dirtyRect.X, dirtyRect.Y, Width, Height);

	public void Dispose()
	{
		if (_disposed)
			return;
		_disposed = true;
		WebCanvas2D.ReleasedImages.Enqueue(Id);
		GC.SuppressFinalize(this);
	}

	~WebImage() => WebCanvas2D.ReleasedImages.Enqueue(Id);
}

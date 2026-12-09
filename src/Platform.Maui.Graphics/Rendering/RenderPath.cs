using System.Globalization;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.MauiGraphics;

public enum RenderPathFillType
{
	Winding,
	EvenOdd,
	InverseWinding,
	InverseEvenOdd,
}

public enum RenderPathDirection
{
	Clockwise,
	CounterClockwise,
}

public enum RenderPathVerb : byte
{
	Move,
	Line,
	Quad,
	/// <summary>A rational quadratic (exact for elliptical arcs); renderers without conics use <see cref="RenderPath.ConicToCubic"/>.</summary>
	Conic,
	Cubic,
	Close,
}

public enum RenderPathOp
{
	Difference,
	Intersect,
	Union,
	Xor,
	ReverseDifference,
}

/// <summary>One verb of a path with its points: p0 is the current point before the verb (for Move, the new point).</summary>
public readonly record struct RenderPathSegment(RenderPathVerb Verb, RenderPoint P0, RenderPoint P1, RenderPoint P2, RenderPoint P3, float Weight);

/// <summary>
/// A managed vector path: contours of lines, quadratic, conic and cubic curves. It has no native resources;
/// renderers translate it (and cache the result by <see cref="Version"/>). Geometry the backend needs beyond drawing
/// (bounds, hit testing, measuring, dashing, unions, SVG path data) is computed here.
/// </summary>
public sealed class RenderPath
{
	readonly List<RenderPathVerb> _verbs = new();
	readonly List<RenderPoint> _points = new();
	readonly List<float> _weights = new();
	int _lastMoveIndex = -1;
	bool _needsMove = true;
	RenderPathFillType _fillType;
	static int s_nextId;

	public RenderPath()
	{
		Id = Interlocked.Increment(ref s_nextId);
	}

	public RenderPath(RenderPath other) : this()
	{
		_verbs.AddRange(other._verbs);
		_points.AddRange(other._points);
		_weights.AddRange(other._weights);
		_lastMoveIndex = other._lastMoveIndex;
		_needsMove = other._needsMove;
		_fillType = other._fillType;
	}

	/// <summary>Unique per instance: with <see cref="Version"/>, the key renderers cache native paths under.</summary>
	public int Id { get; }

	/// <summary>Changes on every edit.</summary>
	public int Version { get; private set; }

	public RenderPathFillType FillType
	{
		get => _fillType;
		set
		{
			if (_fillType == value)
				return;
			_fillType = value;
			Version++;
		}
	}

	public bool IsInverseFillType => _fillType is RenderPathFillType.InverseWinding or RenderPathFillType.InverseEvenOdd;

	public bool IsEmpty => _verbs.Count == 0;

	public int PointCount => _points.Count;

	public int VerbCount => _verbs.Count;

	public IReadOnlyList<RenderPathVerb> Verbs => _verbs;

	public IReadOnlyList<RenderPoint> Points => _points;

	public RenderPoint LastPoint => _points.Count == 0 ? RenderPoint.Empty : _points[^1];

	/// <summary>The bounds of every point, control points included (cheap; not the tight curve bounds).</summary>
	public RenderRect Bounds
	{
		get
		{
			if (_points.Count == 0)
				return RenderRect.Empty;
			float l = float.MaxValue, t = float.MaxValue, r = float.MinValue, b = float.MinValue;
			foreach (var p in _points)
			{
				l = Math.Min(l, p.X);
				t = Math.Min(t, p.Y);
				r = Math.Max(r, p.X);
				b = Math.Max(b, p.Y);
			}
			return new RenderRect(l, t, r, b);
		}
	}

	/// <summary>The bounds of the curves themselves.</summary>
	public RenderRect TightBounds
	{
		get
		{
			var contours = Flatten(0.05f);
			float l = float.MaxValue, t = float.MaxValue, r = float.MinValue, b = float.MinValue;
			var any = false;
			foreach (var contour in contours)
			{
				foreach (var p in contour.Points)
				{
					any = true;
					l = Math.Min(l, p.X);
					t = Math.Min(t, p.Y);
					r = Math.Max(r, p.X);
					b = Math.Max(b, p.Y);
				}
			}
			return any ? new RenderRect(l, t, r, b) : RenderRect.Empty;
		}
	}

	public void Reset()
	{
		_verbs.Clear();
		_points.Clear();
		_weights.Clear();
		_lastMoveIndex = -1;
		_needsMove = true;
		Version++;
	}

	// ── Building ──────────────────────────────────────────────────────────

	public void MoveTo(float x, float y) => MoveTo(new RenderPoint(x, y));

	public void MoveTo(RenderPoint p)
	{
		_lastMoveIndex = _points.Count;
		_verbs.Add(RenderPathVerb.Move);
		_points.Add(p);
		_needsMove = false;
		Version++;
	}

	void EnsureMove()
	{
		if (!_needsMove)
			return;
		var start = _lastMoveIndex >= 0 ? _points[_lastMoveIndex] : RenderPoint.Empty;
		MoveTo(start);
	}

	public void LineTo(float x, float y) => LineTo(new RenderPoint(x, y));

	public void LineTo(RenderPoint p)
	{
		EnsureMove();
		_verbs.Add(RenderPathVerb.Line);
		_points.Add(p);
		Version++;
	}

	public void QuadTo(float x1, float y1, float x2, float y2) => QuadTo(new RenderPoint(x1, y1), new RenderPoint(x2, y2));

	public void QuadTo(RenderPoint p1, RenderPoint p2)
	{
		EnsureMove();
		_verbs.Add(RenderPathVerb.Quad);
		_points.Add(p1);
		_points.Add(p2);
		Version++;
	}

	public void ConicTo(float x1, float y1, float x2, float y2, float weight) => ConicTo(new RenderPoint(x1, y1), new RenderPoint(x2, y2), weight);

	public void ConicTo(RenderPoint p1, RenderPoint p2, float weight)
	{
		if (!(weight > 0))
		{
			LineTo(p2);
			return;
		}
		if (weight == 1)
		{
			QuadTo(p1, p2);
			return;
		}
		EnsureMove();
		_verbs.Add(RenderPathVerb.Conic);
		_points.Add(p1);
		_points.Add(p2);
		_weights.Add(weight);
		Version++;
	}

	public void CubicTo(float x1, float y1, float x2, float y2, float x3, float y3)
		=> CubicTo(new RenderPoint(x1, y1), new RenderPoint(x2, y2), new RenderPoint(x3, y3));

	public void CubicTo(RenderPoint p1, RenderPoint p2, RenderPoint p3)
	{
		EnsureMove();
		_verbs.Add(RenderPathVerb.Cubic);
		_points.Add(p1);
		_points.Add(p2);
		_points.Add(p3);
		Version++;
	}

	public void Close()
	{
		if (_verbs.Count > 0 && _verbs[^1] != RenderPathVerb.Close)
		{
			_verbs.Add(RenderPathVerb.Close);
			Version++;
		}
		_needsMove = true;
	}

	public void RMoveTo(float dx, float dy)
	{
		var p = LastPoint;
		MoveTo(p.X + dx, p.Y + dy);
	}

	public void RLineTo(float dx, float dy)
	{
		var p = CurrentPoint;
		LineTo(p.X + dx, p.Y + dy);
	}

	/// <summary>The point the next verb starts from (the contour's start after a Close).</summary>
	RenderPoint CurrentPoint => _needsMove && _lastMoveIndex >= 0 ? _points[_lastMoveIndex] : LastPoint;

	/// <summary>
	/// Appends an arc of the ellipse inscribed in <paramref name="oval"/>, from <paramref name="startAngle"/> through
	/// <paramref name="sweepAngle"/> degrees (clockwise in y-down coordinates). It joins the current contour with a
	/// line unless <paramref name="forceMoveTo"/> or there's no contour.
	/// </summary>
	public void ArcTo(RenderRect oval, float startAngle, float sweepAngle, bool forceMoveTo)
	{
		if (oval.Width < 0 || oval.Height < 0)
			return;
		if (Math.Abs(sweepAngle) >= 360 && forceMoveTo)
		{
			AddOval(oval, sweepAngle > 0 ? RenderPathDirection.Clockwise : RenderPathDirection.CounterClockwise);
			return;
		}
		var cx = oval.MidX;
		var cy = oval.MidY;
		var rx = oval.Width / 2;
		var ry = oval.Height / 2;
		var start = startAngle * MathF.PI / 180f;
		var sweep = Math.Clamp(sweepAngle, -360f, 360f) * MathF.PI / 180f;
		var first = new RenderPoint(cx + rx * MathF.Cos(start), cy + ry * MathF.Sin(start));
		if (forceMoveTo || _needsMove || _verbs.Count == 0)
			MoveTo(first);
		else if (LastPoint != first)
			LineTo(first);
		AppendArcConics(cx, cy, rx, ry, start, sweep);
	}

	/// <summary>Starts a new contour with the arc (no joining line).</summary>
	public void AddArc(RenderRect oval, float startAngle, float sweepAngle) => ArcTo(oval, startAngle, sweepAngle, forceMoveTo: true);

	/// <summary>Conics of at most 90° each, from the current point (on the ellipse at <paramref name="start"/>) through <paramref name="sweep"/> radians.</summary>
	void AppendArcConics(float cx, float cy, float rx, float ry, float start, float sweep)
	{
		if (sweep == 0)
			return;
		var segments = Math.Max(1, (int)Math.Ceiling(Math.Abs(sweep) / (MathF.PI / 2) - 1e-4f));
		var step = sweep / segments;
		var w = MathF.Cos(step / 2);
		var a0 = start;
		for (var i = 0; i < segments; i++)
		{
			var a1 = a0 + step;
			var mid = (a0 + a1) / 2;
			var control = new RenderPoint(cx + rx * MathF.Cos(mid) / w, cy + ry * MathF.Sin(mid) / w);
			var end = new RenderPoint(cx + rx * MathF.Cos(a1), cy + ry * MathF.Sin(a1));
			ConicTo(control, end, w);
			a0 = a1;
		}
	}

	/// <summary>An SVG elliptical arc from the current point to (<paramref name="x"/>, <paramref name="y"/>).</summary>
	public void ArcTo(float rx, float ry, float xAxisRotate, bool largeArc, bool sweepClockwise, float x, float y)
	{
		EnsureMove();
		var p0 = LastPoint;
		var p1 = new RenderPoint(x, y);
		if (p0 == p1)
			return;
		rx = Math.Abs(rx);
		ry = Math.Abs(ry);
		if (rx == 0 || ry == 0)
		{
			LineTo(p1);
			return;
		}
		// SVG implementation notes F.6: endpoint to center parameterization.
		var phi = xAxisRotate * Math.PI / 180;
		var cosPhi = Math.Cos(phi);
		var sinPhi = Math.Sin(phi);
		var dx2 = (p0.X - p1.X) / 2.0;
		var dy2 = (p0.Y - p1.Y) / 2.0;
		var x1p = cosPhi * dx2 + sinPhi * dy2;
		var y1p = -sinPhi * dx2 + cosPhi * dy2;
		double rxs = rx, rys = ry;
		var lambda = x1p * x1p / (rxs * rxs) + y1p * y1p / (rys * rys);
		if (lambda > 1)
		{
			var s = Math.Sqrt(lambda);
			rxs *= s;
			rys *= s;
		}
		var num = rxs * rxs * rys * rys - rxs * rxs * y1p * y1p - rys * rys * x1p * x1p;
		var den = rxs * rxs * y1p * y1p + rys * rys * x1p * x1p;
		var coef = den == 0 ? 0 : Math.Sqrt(Math.Max(0, num / den));
		if (largeArc == sweepClockwise)
			coef = -coef;
		var cxp = coef * (rxs * y1p / rys);
		var cyp = coef * -(rys * x1p / rxs);
		var cx = cosPhi * cxp - sinPhi * cyp + (p0.X + p1.X) / 2.0;
		var cy = sinPhi * cxp + cosPhi * cyp + (p0.Y + p1.Y) / 2.0;
		var theta1 = Angle(1, 0, (x1p - cxp) / rxs, (y1p - cyp) / rys);
		var dtheta = Angle((x1p - cxp) / rxs, (y1p - cyp) / rys, (-x1p - cxp) / rxs, (-y1p - cyp) / rys);
		if (!sweepClockwise && dtheta > 0)
			dtheta -= 2 * Math.PI;
		else if (sweepClockwise && dtheta < 0)
			dtheta += 2 * Math.PI;

		var segments = Math.Max(1, (int)Math.Ceiling(Math.Abs(dtheta) / (Math.PI / 2) - 1e-6));
		var step = dtheta / segments;
		var w = (float)Math.Cos(step / 2);
		var a0 = theta1;
		for (var i = 0; i < segments; i++)
		{
			var a1 = a0 + step;
			var mid = (a0 + a1) / 2;
			var control = Map(Math.Cos(mid) / w, Math.Sin(mid) / w);
			var end = i == segments - 1 ? p1 : Map(Math.Cos(a1), Math.Sin(a1));
			ConicTo(control, end, w);
			a0 = a1;
		}

		RenderPoint Map(double ux, double uy)
		{
			var ex = ux * rxs;
			var ey = uy * rys;
			return new RenderPoint((float)(cosPhi * ex - sinPhi * ey + cx), (float)(sinPhi * ex + cosPhi * ey + cy));
		}

		static double Angle(double ux, double uy, double vx, double vy)
		{
			var a = Math.Atan2(uy, ux);
			var b = Math.Atan2(vy, vx);
			var d = b - a;
			while (d > Math.PI)
				d -= 2 * Math.PI;
			while (d < -Math.PI)
				d += 2 * Math.PI;
			return ux == 1 && uy == 0 ? b : d;
		}
	}

	public void AddRect(RenderRect rect, RenderPathDirection direction = RenderPathDirection.Clockwise)
	{
		MoveTo(rect.Left, rect.Top);
		if (direction == RenderPathDirection.Clockwise)
		{
			LineTo(rect.Right, rect.Top);
			LineTo(rect.Right, rect.Bottom);
			LineTo(rect.Left, rect.Bottom);
		}
		else
		{
			LineTo(rect.Left, rect.Bottom);
			LineTo(rect.Right, rect.Bottom);
			LineTo(rect.Right, rect.Top);
		}
		Close();
	}

	const float QuarterWeight = 0.70710678118f;

	public void AddOval(RenderRect rect, RenderPathDirection direction = RenderPathDirection.Clockwise)
	{
		var cx = rect.MidX;
		var cy = rect.MidY;
		var l = rect.Left;
		var t = rect.Top;
		var r = rect.Right;
		var b = rect.Bottom;
		MoveTo(r, cy);
		if (direction == RenderPathDirection.Clockwise)
		{
			ConicTo(r, b, cx, b, QuarterWeight);
			ConicTo(l, b, l, cy, QuarterWeight);
			ConicTo(l, t, cx, t, QuarterWeight);
			ConicTo(r, t, r, cy, QuarterWeight);
		}
		else
		{
			ConicTo(r, t, cx, t, QuarterWeight);
			ConicTo(l, t, l, cy, QuarterWeight);
			ConicTo(l, b, cx, b, QuarterWeight);
			ConicTo(r, b, r, cy, QuarterWeight);
		}
		Close();
	}

	public void AddCircle(float x, float y, float radius, RenderPathDirection direction = RenderPathDirection.Clockwise)
	{
		if (radius <= 0)
			return;
		AddOval(new RenderRect(x - radius, y - radius, x + radius, y + radius), direction);
	}

	public void AddRoundRect(RenderRect rect, float rx, float ry, RenderPathDirection direction = RenderPathDirection.Clockwise)
		=> AddRoundRect(new RenderRoundRect(rect, rx, ry), direction);

	public void AddRoundRect(RenderRoundRect rrect, RenderPathDirection direction = RenderPathDirection.Clockwise)
	{
		var rect = rrect.Rect;
		if (rrect.IsRect)
		{
			AddRect(rect, direction);
			return;
		}
		var tl = rrect.GetRadii(RenderRoundRectCorner.UpperLeft);
		var tr = rrect.GetRadii(RenderRoundRectCorner.UpperRight);
		var br = rrect.GetRadii(RenderRoundRectCorner.LowerRight);
		var bl = rrect.GetRadii(RenderRoundRectCorner.LowerLeft);
		float l = rect.Left, t = rect.Top, r = rect.Right, b = rect.Bottom;
		if (direction == RenderPathDirection.Clockwise)
		{
			MoveTo(l + tl.X, t);
			LineTo(r - tr.X, t);
			Corner(r, t, r, t + tr.Y, tr);
			LineTo(r, b - br.Y);
			Corner(r, b, r - br.X, b, br);
			LineTo(l + bl.X, b);
			Corner(l, b, l, b - bl.Y, bl);
			LineTo(l, t + tl.Y);
			Corner(l, t, l + tl.X, t, tl);
		}
		else
		{
			MoveTo(l + tl.X, t);
			Corner(l, t, l, t + tl.Y, tl);
			LineTo(l, b - bl.Y);
			Corner(l, b, l + bl.X, b, bl);
			LineTo(r - br.X, b);
			Corner(r, b, r, b - br.Y, br);
			LineTo(r, t + tr.Y);
			Corner(r, t, r - tr.X, t, tr);
		}
		Close();

		void Corner(float cornerX, float cornerY, float endX, float endY, RenderPoint radius)
		{
			if (radius.IsEmpty)
				LineTo(endX, endY);
			else
				ConicTo(cornerX, cornerY, endX, endY, QuarterWeight);
		}
	}

	public void AddPoly(ReadOnlySpan<RenderPoint> points, bool close = true)
	{
		if (points.Length == 0)
			return;
		MoveTo(points[0]);
		for (var i = 1; i < points.Length; i++)
			LineTo(points[i]);
		if (close)
			Close();
	}

	public void AddPath(RenderPath other) => AddPath(other, RenderMatrix.Identity);

	public void AddPath(RenderPath other, RenderMatrix matrix)
	{
		var identity = matrix.IsIdentity;
		foreach (var segment in other.Segments())
		{
			switch (segment.Verb)
			{
				case RenderPathVerb.Move:
					MoveTo(identity ? segment.P0 : matrix.MapPoint(segment.P0));
					break;
				case RenderPathVerb.Line:
					LineTo(identity ? segment.P1 : matrix.MapPoint(segment.P1));
					break;
				case RenderPathVerb.Quad:
					QuadTo(Map(segment.P1), Map(segment.P2));
					break;
				case RenderPathVerb.Conic:
					ConicTo(Map(segment.P1), Map(segment.P2), segment.Weight);
					break;
				case RenderPathVerb.Cubic:
					CubicTo(Map(segment.P1), Map(segment.P2), Map(segment.P3));
					break;
				case RenderPathVerb.Close:
					Close();
					break;
			}
		}

		RenderPoint Map(RenderPoint p) => identity ? p : matrix.MapPoint(p);
	}

	/// <summary>Maps every point through <paramref name="matrix"/>.</summary>
	public void Transform(RenderMatrix matrix)
	{
		if (matrix.IsIdentity)
			return;
		for (var i = 0; i < _points.Count; i++)
			_points[i] = matrix.MapPoint(_points[i]);
		Version++;
	}

	public void Offset(float dx, float dy) => Transform(RenderMatrix.CreateTranslation(dx, dy));

	// ── Reading ───────────────────────────────────────────────────────────

	/// <summary>The verbs with their points, in order.</summary>
	public IEnumerable<RenderPathSegment> Segments()
	{
		var pi = 0;
		var wi = 0;
		var current = RenderPoint.Empty;
		var start = RenderPoint.Empty;
		for (var i = 0; i < _verbs.Count; i++)
		{
			var verb = _verbs[i];
			switch (verb)
			{
				case RenderPathVerb.Move:
					current = start = _points[pi++];
					yield return new RenderPathSegment(verb, current, default, default, default, 0);
					break;
				case RenderPathVerb.Line:
				{
					var p1 = _points[pi++];
					yield return new RenderPathSegment(verb, current, p1, default, default, 0);
					current = p1;
					break;
				}
				case RenderPathVerb.Quad:
				{
					var p1 = _points[pi++];
					var p2 = _points[pi++];
					yield return new RenderPathSegment(verb, current, p1, p2, default, 0);
					current = p2;
					break;
				}
				case RenderPathVerb.Conic:
				{
					var p1 = _points[pi++];
					var p2 = _points[pi++];
					yield return new RenderPathSegment(verb, current, p1, p2, default, _weights[wi++]);
					current = p2;
					break;
				}
				case RenderPathVerb.Cubic:
				{
					var p1 = _points[pi++];
					var p2 = _points[pi++];
					var p3 = _points[pi++];
					yield return new RenderPathSegment(verb, current, p1, p2, p3, 0);
					current = p3;
					break;
				}
				case RenderPathVerb.Close:
					yield return new RenderPathSegment(verb, current, start, default, default, 0);
					current = start;
					break;
			}
		}
	}

	/// <summary>
	/// The cubic closest to a conic (exact at the ends and tangents; within a hair of a circular arc up to 90°): for
	/// renderers that draw cubics but not conics.
	/// </summary>
	public static (RenderPoint C1, RenderPoint C2) ConicToCubic(RenderPoint p0, RenderPoint p1, RenderPoint p2, float weight)
	{
		var k = 4f * weight / (3f * (1f + weight));
		return (p0 + (p1 - p0) * k, p2 + (p1 - p2) * k);
	}

	/// <summary>A contour as a polyline.</summary>
	public sealed class Contour
	{
		public List<RenderPoint> Points { get; } = new();
		public bool Closed { get; set; }
	}

	/// <summary>The path as polylines, within <paramref name="tolerance"/> of the curves.</summary>
	public List<Contour> Flatten(float tolerance = 0.25f)
	{
		var result = new List<Contour>();
		Contour? contour = null;
		foreach (var s in Segments())
		{
			switch (s.Verb)
			{
				case RenderPathVerb.Move:
					contour = new Contour();
					contour.Points.Add(s.P0);
					result.Add(contour);
					break;
				case RenderPathVerb.Line:
					contour!.Points.Add(s.P1);
					break;
				case RenderPathVerb.Quad:
				{
					var n = Steps(Math.Max(0, (s.P0 - s.P1 * 2 + s.P2.ToVector()).Length) / 4f, tolerance);
					for (var i = 1; i <= n; i++)
						contour!.Points.Add(EvalQuad(s.P0, s.P1, s.P2, i / (float)n));
					break;
				}
				case RenderPathVerb.Conic:
				{
					var n = Steps((s.P0 - s.P1 * 2 + s.P2.ToVector()).Length / 4f, tolerance) * 2;
					for (var i = 1; i <= n; i++)
						contour!.Points.Add(EvalConic(s.P0, s.P1, s.P2, s.Weight, i / (float)n));
					break;
				}
				case RenderPathVerb.Cubic:
				{
					var d1 = (s.P0 - s.P1 * 2 + s.P2.ToVector()).Length;
					var d2 = (s.P1 - s.P2 * 2 + s.P3.ToVector()).Length;
					var n = Steps(Math.Max(d1, d2) * 0.75f, tolerance);
					for (var i = 1; i <= n; i++)
						contour!.Points.Add(EvalCubic(s.P0, s.P1, s.P2, s.P3, i / (float)n));
					break;
				}
				case RenderPathVerb.Close:
					if (contour is not null)
						contour.Closed = true;
					break;
			}
		}
		return result;

		static int Steps(float deviation, float tolerance) => Math.Clamp((int)Math.Ceiling(Math.Sqrt(deviation / Math.Max(1e-3f, tolerance))), 1, 256);
	}

	static RenderPoint EvalQuad(RenderPoint p0, RenderPoint p1, RenderPoint p2, float t)
	{
		var mt = 1 - t;
		return new RenderPoint(mt * mt * p0.X + 2 * mt * t * p1.X + t * t * p2.X, mt * mt * p0.Y + 2 * mt * t * p1.Y + t * t * p2.Y);
	}

	static RenderPoint EvalConic(RenderPoint p0, RenderPoint p1, RenderPoint p2, float w, float t)
	{
		var mt = 1 - t;
		var a = mt * mt;
		var b = 2 * w * mt * t;
		var c = t * t;
		var d = a + b + c;
		return new RenderPoint((a * p0.X + b * p1.X + c * p2.X) / d, (a * p0.Y + b * p1.Y + c * p2.Y) / d);
	}

	static RenderPoint EvalCubic(RenderPoint p0, RenderPoint p1, RenderPoint p2, RenderPoint p3, float t)
	{
		var mt = 1 - t;
		var a = mt * mt * mt;
		var b = 3 * mt * mt * t;
		var c = 3 * mt * t * t;
		var d = t * t * t;
		return new RenderPoint(a * p0.X + b * p1.X + c * p2.X + d * p3.X, a * p0.Y + b * p1.Y + c * p2.Y + d * p3.Y);
	}

	/// <summary>Whether (x, y) is inside the filled path, by its fill type.</summary>
	public bool Contains(float x, float y)
	{
		var winding = 0;
		var crossings = 0;
		foreach (var contour in Flatten(0.1f))
		{
			var pts = contour.Points;
			// Every contour counts as closed for filling.
			for (var i = 0; i < pts.Count; i++)
			{
				var a = pts[i];
				var b = pts[(i + 1) % pts.Count];
				if (a.Y <= y)
				{
					if (b.Y > y && Cross(a, b, x, y) > 0)
					{
						winding++;
						crossings++;
					}
				}
				else if (b.Y <= y && Cross(a, b, x, y) < 0)
				{
					winding--;
					crossings++;
				}
			}
		}
		var inside = _fillType is RenderPathFillType.EvenOdd or RenderPathFillType.InverseEvenOdd ? (crossings & 1) != 0 : winding != 0;
		return IsInverseFillType ? !inside : inside;

		static float Cross(RenderPoint a, RenderPoint b, float x, float y) => (b.X - a.X) * (y - a.Y) - (x - a.X) * (b.Y - a.Y);
	}

	// ── Effects ───────────────────────────────────────────────────────────

	/// <summary>The path cut into dashes (a polyline per dash): what a stroke with a dash effect follows.</summary>
	public RenderPath Dash(ReadOnlySpan<float> intervals, float phase, float tolerance = 0.25f)
	{
		var result = new RenderPath();
		var total = 0f;
		foreach (var interval in intervals)
			total += Math.Max(0, interval);
		if (total <= 0 || intervals.Length < 2)
		{
			result.AddPath(this);
			return result;
		}

		var intervalArray = intervals.ToArray();
		foreach (var contour in Flatten(tolerance))
		{
			var pts = new List<RenderPoint>(contour.Points);
			if (contour.Closed && pts.Count > 1 && pts[^1] != pts[0])
				pts.Add(pts[0]);

			// Start inside the pattern at the phase (which may be negative or past one period).
			var offset = phase % total;
			if (offset < 0)
				offset += total;
			var index = 0;
			while (offset >= intervalArray[index])
			{
				offset -= intervalArray[index];
				index = (index + 1) % intervalArray.Length;
			}
			var remaining = intervalArray[index] - offset;
			var on = index % 2 == 0;
			var drawing = false;

			for (var i = 0; i + 1 < pts.Count; i++)
			{
				var a = pts[i];
				var b = pts[i + 1];
				var length = RenderPoint.Distance(a, b);
				var pos = 0f;
				while (length - pos > 0)
				{
					var step = Math.Min(remaining, length - pos);
					var from = Lerp(a, b, length == 0 ? 0 : pos / length);
					var to = Lerp(a, b, length == 0 ? 0 : (pos + step) / length);
					if (on)
					{
						if (!drawing)
						{
							result.MoveTo(from);
							drawing = true;
						}
						result.LineTo(to);
					}
					pos += step;
					remaining -= step;
					if (remaining <= 1e-6f)
					{
						index = (index + 1) % intervalArray.Length;
						remaining = intervalArray[index];
						on = index % 2 == 0;
						drawing = false;
					}
				}
			}
		}
		return result;
	}

	static RenderPoint Lerp(RenderPoint a, RenderPoint b, float t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

	/// <summary>
	/// The path combined with <paramref name="other"/> (curves are flattened first; the result is polygons with the
	/// winding fill type). Null when either path can't be combined.
	/// </summary>
	public RenderPath? Op(RenderPath other, RenderPathOp op) => RenderPathBoolean.Combine(this, other, op);

	// ── SVG path data ─────────────────────────────────────────────────────

	/// <summary>Parses SVG path data ("M10 10 h 20 a5 5 0 0 1 5 5 z"); null when it's malformed.</summary>
	public static RenderPath? ParseSvgPathData(string? data)
	{
		if (string.IsNullOrWhiteSpace(data))
			return null;
		var path = new RenderPath();
		var reader = new SvgPathReader(data);
		var command = '\0';
		var current = RenderPoint.Empty;
		var start = RenderPoint.Empty;
		var lastControl = RenderPoint.Empty;
		var lastCommand = '\0';
		while (reader.TryNextCommand(ref command))
		{
			var relative = char.IsLower(command);
			var upper = char.ToUpperInvariant(command);
			var origin = relative ? current : RenderPoint.Empty;
			switch (upper)
			{
				case 'M':
				{
					if (!reader.TryPoint(out var p))
						return path.IsEmpty ? null : path;
					current = start = p + origin;
					path.MoveTo(current);
					// Further pairs after a moveto are implicit linetos.
					command = relative ? 'l' : 'L';
					break;
				}
				case 'L':
				{
					if (!reader.TryPoint(out var p))
						return path;
					current = p + origin;
					path.LineTo(current);
					break;
				}
				case 'H':
				{
					if (!reader.TryNumber(out var x))
						return path;
					current = new RenderPoint(relative ? current.X + x : x, current.Y);
					path.LineTo(current);
					break;
				}
				case 'V':
				{
					if (!reader.TryNumber(out var y))
						return path;
					current = new RenderPoint(current.X, relative ? current.Y + y : y);
					path.LineTo(current);
					break;
				}
				case 'C':
				{
					if (!reader.TryPoint(out var c1) || !reader.TryPoint(out var c2) || !reader.TryPoint(out var e))
						return path;
					c1 += origin;
					c2 += origin;
					e += origin;
					path.CubicTo(c1, c2, e);
					lastControl = c2;
					current = e;
					break;
				}
				case 'S':
				{
					if (!reader.TryPoint(out var c2) || !reader.TryPoint(out var e))
						return path;
					var c1 = lastCommand is 'C' or 'S' ? current + (current - lastControl) : current;
					c2 += origin;
					e += origin;
					path.CubicTo(c1, c2, e);
					lastControl = c2;
					current = e;
					break;
				}
				case 'Q':
				{
					if (!reader.TryPoint(out var c) || !reader.TryPoint(out var e))
						return path;
					c += origin;
					e += origin;
					path.QuadTo(c, e);
					lastControl = c;
					current = e;
					break;
				}
				case 'T':
				{
					if (!reader.TryPoint(out var e))
						return path;
					var c = lastCommand is 'Q' or 'T' ? current + (current - lastControl) : current;
					e += origin;
					path.QuadTo(c, e);
					lastControl = c;
					current = e;
					break;
				}
				case 'A':
				{
					if (!reader.TryNumber(out var rx) || !reader.TryNumber(out var ry) || !reader.TryNumber(out var rotation)
						|| !reader.TryFlag(out var large) || !reader.TryFlag(out var sweep) || !reader.TryPoint(out var e))
						return path;
					e += origin;
					path.ArcTo(rx, ry, rotation, large, sweep, e.X, e.Y);
					current = e;
					break;
				}
				case 'Z':
					path.Close();
					current = start;
					break;
				default:
					return path.IsEmpty ? null : path;
			}
			lastCommand = upper;
		}
		return path;
	}

	ref struct SvgPathReader
	{
		readonly ReadOnlySpan<char> _s;
		int _i;

		public SvgPathReader(string s)
		{
			_s = s;
			_i = 0;
		}

		void SkipSeparators()
		{
			while (_i < _s.Length && (char.IsWhiteSpace(_s[_i]) || _s[_i] == ','))
				_i++;
		}

		/// <summary>Moves to the next command letter, or keeps <paramref name="command"/> when more numbers follow (implicit repeat).</summary>
		public bool TryNextCommand(ref char command)
		{
			SkipSeparators();
			if (_i >= _s.Length)
				return false;
			var c = _s[_i];
			if (char.IsLetter(c) && c is not ('e' or 'E'))
			{
				command = c;
				_i++;
				return true;
			}
			// Numbers without a letter repeat the last command (not after Z).
			return command != '\0' && char.ToUpperInvariant(command) != 'Z';
		}

		public bool TryNumber(out float value)
		{
			SkipSeparators();
			value = 0;
			var start = _i;
			if (_i < _s.Length && (_s[_i] == '+' || _s[_i] == '-'))
				_i++;
			var digits = false;
			var dot = false;
			while (_i < _s.Length)
			{
				var c = _s[_i];
				if (char.IsDigit(c))
				{
					digits = true;
					_i++;
				}
				else if (c == '.' && !dot)
				{
					dot = true;
					_i++;
				}
				else
				{
					break;
				}
			}
			if (digits && _i < _s.Length && (_s[_i] == 'e' || _s[_i] == 'E'))
			{
				var mark = _i;
				_i++;
				if (_i < _s.Length && (_s[_i] == '+' || _s[_i] == '-'))
					_i++;
				var exponentDigits = false;
				while (_i < _s.Length && char.IsDigit(_s[_i]))
				{
					exponentDigits = true;
					_i++;
				}
				if (!exponentDigits)
					_i = mark;
			}
			if (!digits)
			{
				_i = start;
				return false;
			}
			return float.TryParse(_s[start.._i], NumberStyles.Float, CultureInfo.InvariantCulture, out value);
		}

		public bool TryPoint(out RenderPoint point)
		{
			point = RenderPoint.Empty;
			if (!TryNumber(out var x) || !TryNumber(out var y))
				return false;
			point = new RenderPoint(x, y);
			return true;
		}

		/// <summary>Arc flags are a single 0 or 1 that may run into the next number ("a1 1 0 00 10 10").</summary>
		public bool TryFlag(out bool flag)
		{
			SkipSeparators();
			flag = false;
			if (_i >= _s.Length || (_s[_i] != '0' && _s[_i] != '1'))
				return false;
			flag = _s[_i] == '1';
			_i++;
			return true;
		}
	}

	// ── MAUI geometry ─────────────────────────────────────────────────────

	/// <summary>Converts a Microsoft.Maui.Graphics path (as MAUI's Skia backend did, arcs included).</summary>
	public static RenderPath FromPathF(PathF source)
	{
		var path = new RenderPath();
		var pointIndex = 0;
		var arcAngleIndex = 0;
		var arcClockwiseIndex = 0;
		foreach (var operation in source.SegmentTypes)
		{
			switch (operation)
			{
				case PathOperation.Move:
					path.MoveTo(source[pointIndex++].ToRenderPoint());
					break;
				case PathOperation.Line:
					path.LineTo(source[pointIndex++].ToRenderPoint());
					break;
				case PathOperation.Quad:
				{
					var control = source[pointIndex++];
					var end = source[pointIndex++];
					path.QuadTo(control.ToRenderPoint(), end.ToRenderPoint());
					break;
				}
				case PathOperation.Cubic:
				{
					var c1 = source[pointIndex++];
					var c2 = source[pointIndex++];
					var end = source[pointIndex++];
					path.CubicTo(c1.ToRenderPoint(), c2.ToRenderPoint(), end.ToRenderPoint());
					break;
				}
				case PathOperation.Arc:
				{
					var topLeft = source[pointIndex++];
					var bottomRight = source[pointIndex++];
					var startAngle = source.GetArcAngle(arcAngleIndex++);
					var endAngle = source.GetArcAngle(arcAngleIndex++);
					var clockwise = source.GetArcClockwise(arcClockwiseIndex++);
					while (startAngle < 0)
						startAngle += 360;
					while (endAngle < 0)
						endAngle += 360;
					var sweep = GetSweep(startAngle, endAngle, clockwise);
					startAngle *= -1;
					if (!clockwise)
						sweep *= -1;
					path.ArcTo(new RenderRect(topLeft.X, topLeft.Y, bottomRight.X, bottomRight.Y), startAngle, sweep, false);
					break;
				}
				case PathOperation.Close:
					path.Close();
					break;
			}
		}
		return path;
	}

	static float GetSweep(float angle1, float angle2, bool clockwise)
	{
		if (clockwise)
			return angle2 > angle1 ? angle1 + (360 - angle2) : angle1 - angle2;
		return angle1 > angle2 ? angle2 + (360 - angle1) : angle2 - angle1;
	}
}

file static class RenderPointVectorExtensions
{
	/// <summary>Lets curve math add a point as a vector.</summary>
	public static RenderSize ToVector(this RenderPoint p) => new(p.X, p.Y);
}

/// <summary>Walks a path's contours by length: partial strokes (an animated check mark) and positions along a curve.</summary>
public sealed class RenderPathMeasure
{
	readonly List<RenderPath.Contour> _contours;
	int _contour = -1;
	float[] _lengths = [];
	List<RenderPoint> _points = new();

	public RenderPathMeasure(RenderPath path, bool forceClosed = false, float resScale = 1)
	{
		_contours = path.Flatten(0.25f / Math.Max(0.01f, resScale));
		if (forceClosed)
		{
			foreach (var contour in _contours)
				contour.Closed = true;
		}
		NextContour();
	}

	/// <summary>The current contour's length.</summary>
	public float Length => _lengths.Length == 0 ? 0 : _lengths[^1];

	public bool IsClosed => _contour >= 0 && _contour < _contours.Count && _contours[_contour].Closed;

	/// <summary>Moves to the next contour; false when there are no more.</summary>
	public bool NextContour()
	{
		_contour++;
		if (_contour >= _contours.Count)
		{
			_points = new();
			_lengths = [];
			return false;
		}
		var contour = _contours[_contour];
		_points = new List<RenderPoint>(contour.Points);
		if (contour.Closed && _points.Count > 1 && _points[^1] != _points[0])
			_points.Add(_points[0]);
		_lengths = new float[_points.Count];
		for (var i = 1; i < _points.Count; i++)
			_lengths[i] = _lengths[i - 1] + RenderPoint.Distance(_points[i - 1], _points[i]);
		return true;
	}

	/// <summary>The point and unit tangent at <paramref name="distance"/> along the current contour.</summary>
	public bool GetPositionAndTangent(float distance, out RenderPoint position, out RenderPoint tangent)
	{
		position = tangent = RenderPoint.Empty;
		if (_points.Count < 2)
			return false;
		distance = Math.Clamp(distance, 0, Length);
		var i = Segment(distance);
		var a = _points[i];
		var b = _points[i + 1];
		var span = _lengths[i + 1] - _lengths[i];
		var t = span <= 0 ? 0 : (distance - _lengths[i]) / span;
		position = new RenderPoint(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
		tangent = RenderPoint.Normalize(b - a);
		return true;
	}

	/// <summary>Appends the part of the current contour between two distances to <paramref name="destination"/>.</summary>
	public bool GetSegment(float start, float stop, RenderPath destination, bool startWithMoveTo)
	{
		var length = Length;
		start = Math.Max(0, start);
		stop = Math.Min(length, stop);
		if (_points.Count < 2 || start >= stop)
			return false;
		GetPositionAndTangent(start, out var first, out _);
		if (startWithMoveTo)
			destination.MoveTo(first);
		else
			destination.LineTo(first);
		var i = Segment(start) + 1;
		while (i < _points.Count && _lengths[i] < stop)
		{
			destination.LineTo(_points[i]);
			i++;
		}
		GetPositionAndTangent(stop, out var last, out _);
		destination.LineTo(last);
		return true;
	}

	/// <summary>The index of the polyline segment that holds <paramref name="distance"/>.</summary>
	int Segment(float distance)
	{
		var index = Array.BinarySearch(_lengths, distance);
		if (index < 0)
			index = ~index - 1;
		return Math.Clamp(index, 0, _points.Count - 2);
	}
}

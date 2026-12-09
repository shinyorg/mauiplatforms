using System.Runtime.CompilerServices;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Impeller;

// Renderer-neutral geometry for the drawn backend. The scene, layout, damage tracking and drawn controls use these
// instead of a graphics library's types, so the same core drives the SkiaSharp and Impeller renderers. They follow
// the semantics of the SkiaSharp structs they replaced (edges rather than origin + size, IsEmpty meaning "all zero",
// row-major matrices with PreConcat applying the argument first) so behavior and pixels stay the same.

/// <summary>A point in floating-point coordinates.</summary>
public struct RenderPoint : IEquatable<RenderPoint>
{
	public static readonly RenderPoint Empty;

	public float X;
	public float Y;

	public RenderPoint(float x, float y)
	{
		X = x;
		Y = y;
	}

	public readonly bool IsEmpty => this == Empty;

	public readonly float Length => MathF.Sqrt(X * X + Y * Y);

	public readonly float LengthSquared => X * X + Y * Y;

	public void Offset(float dx, float dy)
	{
		X += dx;
		Y += dy;
	}

	public void Offset(RenderPoint p)
	{
		X += p.X;
		Y += p.Y;
	}

	public static float Distance(RenderPoint a, RenderPoint b) => (a - b).Length;

	public static RenderPoint Normalize(RenderPoint p)
	{
		var length = p.Length;
		return length == 0 ? Empty : new RenderPoint(p.X / length, p.Y / length);
	}

	public static RenderPoint operator +(RenderPoint a, RenderPoint b) => new(a.X + b.X, a.Y + b.Y);
	public static RenderPoint operator -(RenderPoint a, RenderPoint b) => new(a.X - b.X, a.Y - b.Y);
	public static RenderPoint operator +(RenderPoint a, RenderSize b) => new(a.X + b.Width, a.Y + b.Height);
	public static RenderPoint operator -(RenderPoint a, RenderSize b) => new(a.X - b.Width, a.Y - b.Height);
	public static RenderPoint operator *(RenderPoint a, float s) => new(a.X * s, a.Y * s);
	public static bool operator ==(RenderPoint a, RenderPoint b) => a.X == b.X && a.Y == b.Y;
	public static bool operator !=(RenderPoint a, RenderPoint b) => !(a == b);

	public readonly bool Equals(RenderPoint other) => this == other;
	public override readonly bool Equals(object? obj) => obj is RenderPoint p && this == p;
	public override readonly int GetHashCode() => HashCode.Combine(X, Y);
	public override readonly string ToString() => $"{{X={X}, Y={Y}}}";
}

/// <summary>A point in integer (pixel) coordinates.</summary>
public struct RenderPointI : IEquatable<RenderPointI>
{
	public static readonly RenderPointI Empty;

	public int X;
	public int Y;

	public RenderPointI(int x, int y)
	{
		X = x;
		Y = y;
	}

	public readonly bool IsEmpty => this == Empty;

	public static implicit operator RenderPoint(RenderPointI p) => new(p.X, p.Y);
	public static bool operator ==(RenderPointI a, RenderPointI b) => a.X == b.X && a.Y == b.Y;
	public static bool operator !=(RenderPointI a, RenderPointI b) => !(a == b);

	public readonly bool Equals(RenderPointI other) => this == other;
	public override readonly bool Equals(object? obj) => obj is RenderPointI p && this == p;
	public override readonly int GetHashCode() => HashCode.Combine(X, Y);
	public override readonly string ToString() => $"{{X={X}, Y={Y}}}";
}

/// <summary>A size in floating-point units.</summary>
public struct RenderSize : IEquatable<RenderSize>
{
	public static readonly RenderSize Empty;

	public float Width;
	public float Height;

	public RenderSize(float width, float height)
	{
		Width = width;
		Height = height;
	}

	public readonly bool IsEmpty => this == Empty;

	public readonly RenderPoint ToPoint() => new(Width, Height);

	public static bool operator ==(RenderSize a, RenderSize b) => a.Width == b.Width && a.Height == b.Height;
	public static bool operator !=(RenderSize a, RenderSize b) => !(a == b);

	public readonly bool Equals(RenderSize other) => this == other;
	public override readonly bool Equals(object? obj) => obj is RenderSize s && this == s;
	public override readonly int GetHashCode() => HashCode.Combine(Width, Height);
	public override readonly string ToString() => $"{{Width={Width}, Height={Height}}}";
}

/// <summary>A size in integer (pixel) units.</summary>
public struct RenderSizeI : IEquatable<RenderSizeI>
{
	public static readonly RenderSizeI Empty;

	public int Width;
	public int Height;

	public RenderSizeI(int width, int height)
	{
		Width = width;
		Height = height;
	}

	public readonly bool IsEmpty => this == Empty;

	public static implicit operator RenderSize(RenderSizeI s) => new(s.Width, s.Height);
	public static bool operator ==(RenderSizeI a, RenderSizeI b) => a.Width == b.Width && a.Height == b.Height;
	public static bool operator !=(RenderSizeI a, RenderSizeI b) => !(a == b);

	public readonly bool Equals(RenderSizeI other) => this == other;
	public override readonly bool Equals(object? obj) => obj is RenderSizeI s && this == s;
	public override readonly int GetHashCode() => HashCode.Combine(Width, Height);
	public override readonly string ToString() => $"{{Width={Width}, Height={Height}}}";
}

/// <summary>A rectangle by its edges, in floating-point coordinates.</summary>
public struct RenderRect : IEquatable<RenderRect>
{
	public static readonly RenderRect Empty;

	public float Left;
	public float Top;
	public float Right;
	public float Bottom;

	public RenderRect(float left, float top, float right, float bottom)
	{
		Left = left;
		Top = top;
		Right = right;
		Bottom = bottom;
	}

	public readonly float MidX => Left + Width / 2f;
	public readonly float MidY => Top + Height / 2f;
	public readonly float Width => Right - Left;
	public readonly float Height => Bottom - Top;

	/// <summary>True when every edge is zero (as SkiaSharp defined it), not merely when the area is zero.</summary>
	public readonly bool IsEmpty => this == Empty;

	public RenderSize Size
	{
		readonly get => new(Width, Height);
		set
		{
			Right = Left + value.Width;
			Bottom = Top + value.Height;
		}
	}

	public RenderPoint Location
	{
		readonly get => new(Left, Top);
		set => this = Create(value, Size);
	}

	public readonly RenderRect Standardized => new(Math.Min(Left, Right), Math.Min(Top, Bottom), Math.Max(Left, Right), Math.Max(Top, Bottom));

	public static RenderRect Create(float width, float height) => new(0, 0, width, height);
	public static RenderRect Create(float x, float y, float width, float height) => new(x, y, x + width, y + height);
	public static RenderRect Create(RenderPoint location, RenderSize size) => Create(location.X, location.Y, size.Width, size.Height);
	public static RenderRect Create(RenderSize size) => Create(0, 0, size.Width, size.Height);

	public readonly bool Contains(float x, float y) => x >= Left && x < Right && y >= Top && y < Bottom;
	public readonly bool Contains(RenderPoint p) => Contains(p.X, p.Y);
	public readonly bool Contains(RenderRect r) => Left <= r.Left && Right >= r.Right && Top <= r.Top && Bottom >= r.Bottom;

	public readonly bool IntersectsWith(RenderRect r) => Left < r.Right && r.Left < Right && Top < r.Bottom && r.Top < Bottom;
	public readonly bool IntersectsWithInclusive(RenderRect r) => Left <= r.Right && r.Left <= Right && Top <= r.Bottom && r.Top <= Bottom;

	public static RenderRect Intersect(RenderRect a, RenderRect b)
		=> a.IntersectsWithInclusive(b) ? new RenderRect(Math.Max(a.Left, b.Left), Math.Max(a.Top, b.Top), Math.Min(a.Right, b.Right), Math.Min(a.Bottom, b.Bottom)) : Empty;

	public void Intersect(RenderRect r) => this = Intersect(this, r);

	public static RenderRect Union(RenderRect a, RenderRect b)
		=> new(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));

	public void Union(RenderRect r) => this = Union(this, r);

	public static RenderRect Inflate(RenderRect r, float x, float y)
	{
		r.Inflate(x, y);
		return r;
	}

	public void Inflate(float x, float y)
	{
		Left -= x;
		Top -= y;
		Right += x;
		Bottom += y;
	}

	public void Inflate(RenderSize size) => Inflate(size.Width, size.Height);

	public void Offset(float x, float y)
	{
		Left += x;
		Top += y;
		Right += x;
		Bottom += y;
	}

	public void Offset(RenderPoint p) => Offset(p.X, p.Y);

	public readonly RenderRect AspectFit(RenderSize size) => AspectResize(size, fit: true);
	public readonly RenderRect AspectFill(RenderSize size) => AspectResize(size, fit: false);

	readonly RenderRect AspectResize(RenderSize size, bool fit)
	{
		if (size.Width == 0 || size.Height == 0 || Width == 0 || Height == 0)
			return Create(MidX, MidY, 0, 0);
		var aspect = size.Width / size.Height;
		var w = Width;
		var h = Height;
		if (fit ? Width / Height > aspect : Width / Height < aspect)
			w = h * aspect;
		else
			h = w / aspect;
		return Create(MidX - w / 2, MidY - h / 2, w, h);
	}

	public static bool operator ==(RenderRect a, RenderRect b) => a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom;
	public static bool operator !=(RenderRect a, RenderRect b) => !(a == b);
	public static implicit operator RenderRect(RenderRectI r) => new(r.Left, r.Top, r.Right, r.Bottom);

	public readonly bool Equals(RenderRect other) => this == other;
	public override readonly bool Equals(object? obj) => obj is RenderRect r && this == r;
	public override readonly int GetHashCode() => HashCode.Combine(Left, Top, Right, Bottom);
	public override readonly string ToString() => $"{{Left={Left},Top={Top},Width={Width},Height={Height}}}";
}

/// <summary>A rectangle by its edges, in integer (pixel) coordinates.</summary>
public struct RenderRectI : IEquatable<RenderRectI>
{
	public static readonly RenderRectI Empty;

	public int Left;
	public int Top;
	public int Right;
	public int Bottom;

	public RenderRectI(int left, int top, int right, int bottom)
	{
		Left = left;
		Top = top;
		Right = right;
		Bottom = bottom;
	}

	public readonly int MidX => Left + Width / 2;
	public readonly int MidY => Top + Height / 2;
	public readonly int Width => Right - Left;
	public readonly int Height => Bottom - Top;
	public readonly bool IsEmpty => this == Empty;
	public readonly RenderSizeI Size => new(Width, Height);
	public readonly RenderPointI Location => new(Left, Top);

	public static RenderRectI Create(int width, int height) => new(0, 0, width, height);
	public static RenderRectI Create(int x, int y, int width, int height) => new(x, y, x + width, y + height);

	public readonly bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;
	public readonly bool Contains(RenderRectI r) => Left <= r.Left && Right >= r.Right && Top <= r.Top && Bottom >= r.Bottom;
	public readonly bool IntersectsWith(RenderRectI r) => Left < r.Right && r.Left < Right && Top < r.Bottom && r.Top < Bottom;
	public readonly bool IntersectsWithInclusive(RenderRectI r) => Left <= r.Right && r.Left <= Right && Top <= r.Bottom && r.Top <= Bottom;

	public static RenderRectI Intersect(RenderRectI a, RenderRectI b)
		=> a.IntersectsWithInclusive(b) ? new RenderRectI(Math.Max(a.Left, b.Left), Math.Max(a.Top, b.Top), Math.Min(a.Right, b.Right), Math.Min(a.Bottom, b.Bottom)) : Empty;

	public void Intersect(RenderRectI r) => this = Intersect(this, r);

	public static RenderRectI Union(RenderRectI a, RenderRectI b)
		=> new(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));

	public void Union(RenderRectI r) => this = Union(this, r);

	public void Inflate(int x, int y)
	{
		Left -= x;
		Top -= y;
		Right += x;
		Bottom += y;
	}

	public void Offset(int x, int y)
	{
		Left += x;
		Top += y;
		Right += x;
		Bottom += y;
	}

	public static RenderRectI Ceiling(RenderRect value) => Ceiling(value, false);

	public static RenderRectI Ceiling(RenderRect value, bool outwards)
	{
		int x, y;
		if (outwards && value.Width > 0 && value.Height > 0)
		{
			x = (int)Math.Floor(value.Left);
			y = (int)Math.Floor(value.Top);
		}
		else
		{
			x = (int)Math.Ceiling(value.Left);
			y = (int)Math.Ceiling(value.Top);
		}
		return new RenderRectI(x, y, (int)Math.Ceiling(value.Right), (int)Math.Ceiling(value.Bottom));
	}

	public static RenderRectI Floor(RenderRect value) => Floor(value, false);

	public static RenderRectI Floor(RenderRect value, bool inwards)
	{
		int x, y;
		if (inwards && value.Width > 0 && value.Height > 0)
		{
			x = (int)Math.Ceiling(value.Left);
			y = (int)Math.Ceiling(value.Top);
		}
		else
		{
			x = (int)Math.Floor(value.Left);
			y = (int)Math.Floor(value.Top);
		}
		return new RenderRectI(x, y, (int)Math.Floor(value.Right), (int)Math.Floor(value.Bottom));
	}

	public static RenderRectI Round(RenderRect value)
		=> new((int)Math.Round(value.Left), (int)Math.Round(value.Top), (int)Math.Round(value.Right), (int)Math.Round(value.Bottom));

	public static RenderRectI Truncate(RenderRect value)
		=> new((int)value.Left, (int)value.Top, (int)value.Right, (int)value.Bottom);

	public static bool operator ==(RenderRectI a, RenderRectI b) => a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom;
	public static bool operator !=(RenderRectI a, RenderRectI b) => !(a == b);

	public readonly bool Equals(RenderRectI other) => this == other;
	public override readonly bool Equals(object? obj) => obj is RenderRectI r && this == r;
	public override readonly int GetHashCode() => HashCode.Combine(Left, Top, Right, Bottom);
	public override readonly string ToString() => $"{{Left={Left},Top={Top},Width={Width},Height={Height}}}";
}

/// <summary>A rectangle with an elliptical radius per corner (top-left, top-right, bottom-right, bottom-left).</summary>
public sealed class RenderRoundRect
{
	readonly RenderPoint[] _radii = new RenderPoint[4];

	public RenderRoundRect()
	{
	}

	public RenderRoundRect(RenderRect rect) => Rect = rect;

	public RenderRoundRect(RenderRect rect, float xRadius, float yRadius) => SetRect(rect, xRadius, yRadius);

	public RenderRect Rect { get; private set; }

	/// <summary>Radii in the order top-left, top-right, bottom-right, bottom-left.</summary>
	public ReadOnlySpan<RenderPoint> Radii => _radii;

	public RenderPoint GetRadii(RenderRoundRectCorner corner) => _radii[(int)corner];

	/// <summary>Every corner square (zero radii).</summary>
	public bool IsRect => _radii[0].IsEmpty && _radii[1].IsEmpty && _radii[2].IsEmpty && _radii[3].IsEmpty;

	/// <summary>All four corners share one radius.</summary>
	public bool IsSimple => _radii[0] == _radii[1] && _radii[1] == _radii[2] && _radii[2] == _radii[3];

	public void SetRect(RenderRect rect, float xRadius, float yRadius)
	{
		var r = new RenderPoint(Math.Max(0, xRadius), Math.Max(0, yRadius));
		SetRectRadii(rect, [r, r, r, r]);
	}

	/// <summary>Sets the rectangle and the four corners' radii, scaled down together where neighbors would overlap.</summary>
	public void SetRectRadii(RenderRect rect, ReadOnlySpan<RenderPoint> radii)
	{
		Rect = rect.Standardized;
		for (var i = 0; i < 4; i++)
		{
			var r = radii[i];
			_radii[i] = r.X <= 0 || r.Y <= 0 ? RenderPoint.Empty : r;
		}
		ScaleRadii();
	}

	public void Inflate(float dx, float dy)
	{
		var rect = Rect;
		rect.Inflate(dx, dy);
		Rect = rect;
		for (var i = 0; i < 4; i++)
		{
			if (!_radii[i].IsEmpty)
				_radii[i] = new RenderPoint(Math.Max(0, _radii[i].X + dx), Math.Max(0, _radii[i].Y + dy));
		}
		ScaleRadii();
	}

	public void Deflate(float dx, float dy) => Inflate(-dx, -dy);

	public void Offset(float dx, float dy)
	{
		var rect = Rect;
		rect.Offset(dx, dy);
		Rect = rect;
	}

	/// <summary>As Skia's SkRRect: when two radii on a side sum to more than the side, every radius shrinks by the same factor.</summary>
	void ScaleRadii()
	{
		double scale = 1;
		var w = Rect.Width;
		var h = Rect.Height;
		scale = Fit(scale, _radii[0].X, _radii[1].X, w);
		scale = Fit(scale, _radii[1].Y, _radii[2].Y, h);
		scale = Fit(scale, _radii[2].X, _radii[3].X, w);
		scale = Fit(scale, _radii[3].Y, _radii[0].Y, h);
		if (scale >= 1)
			return;
		for (var i = 0; i < 4; i++)
			_radii[i] = new RenderPoint((float)(_radii[i].X * scale), (float)(_radii[i].Y * scale));

		static double Fit(double scale, double a, double b, double limit)
		{
			var sum = a + b;
			return sum > limit && sum > 0 ? Math.Min(scale, limit / sum) : scale;
		}
	}
}

public enum RenderRoundRectCorner
{
	UpperLeft,
	UpperRight,
	LowerRight,
	LowerLeft,
}

/// <summary>
/// A 3×3 transform, row-major: x' = ScaleX·x + SkewX·y + TransX, y' = SkewY·x + ScaleY·y + TransY, divided by
/// Persp0·x + Persp1·y + Persp2. <see cref="PreConcat"/> applies its argument first (this × m).
/// </summary>
public struct RenderMatrix : IEquatable<RenderMatrix>
{
	public static readonly RenderMatrix Empty;

	public static readonly RenderMatrix Identity = new() { ScaleX = 1, ScaleY = 1, Persp2 = 1 };

	public float ScaleX;
	public float SkewX;
	public float TransX;
	public float SkewY;
	public float ScaleY;
	public float TransY;
	public float Persp0;
	public float Persp1;
	public float Persp2;

	public RenderMatrix(float scaleX, float skewX, float transX, float skewY, float scaleY, float transY, float persp0, float persp1, float persp2)
	{
		ScaleX = scaleX;
		SkewX = skewX;
		TransX = transX;
		SkewY = skewY;
		ScaleY = scaleY;
		TransY = transY;
		Persp0 = persp0;
		Persp1 = persp1;
		Persp2 = persp2;
	}

	public readonly bool IsIdentity => this == Identity;

	public readonly bool IsAffine => Persp0 == 0 && Persp1 == 0 && Persp2 == 1;

	public readonly bool IsInvertible => TryInvert(out _);

	/// <summary>The nine values in row-major order.</summary>
	public float[] Values
	{
		readonly get => [ScaleX, SkewX, TransX, SkewY, ScaleY, TransY, Persp0, Persp1, Persp2];
		set
		{
			ScaleX = value[0];
			SkewX = value[1];
			TransX = value[2];
			SkewY = value[3];
			ScaleY = value[4];
			TransY = value[5];
			Persp0 = value[6];
			Persp1 = value[7];
			Persp2 = value[8];
		}
	}

	public static RenderMatrix CreateIdentity() => Identity;

	public static RenderMatrix CreateTranslation(float x, float y)
	{
		if (x == 0 && y == 0)
			return Identity;
		var m = Identity;
		m.TransX = x;
		m.TransY = y;
		return m;
	}

	public static RenderMatrix CreateScale(float x, float y)
	{
		if (x == 1 && y == 1)
			return Identity;
		var m = Identity;
		m.ScaleX = x;
		m.ScaleY = y;
		return m;
	}

	public static RenderMatrix CreateScale(float x, float y, float pivotX, float pivotY)
	{
		if (x == 1 && y == 1)
			return Identity;
		var m = Identity;
		m.ScaleX = x;
		m.ScaleY = y;
		m.TransX = pivotX - x * pivotX;
		m.TransY = pivotY - y * pivotY;
		return m;
	}

	public static RenderMatrix CreateScaleTranslation(float sx, float sy, float tx, float ty)
	{
		if (sx == 0 && sy == 0 && tx == 0 && ty == 0)
			return Empty;
		var m = Identity;
		m.ScaleX = sx;
		m.ScaleY = sy;
		m.TransX = tx;
		m.TransY = ty;
		return m;
	}

	public static RenderMatrix CreateRotation(float radians)
	{
		if (radians == 0)
			return Identity;
		var sin = (float)Math.Sin(radians);
		var cos = (float)Math.Cos(radians);
		var m = Identity;
		m.ScaleX = cos;
		m.SkewX = -sin;
		m.SkewY = sin;
		m.ScaleY = cos;
		return m;
	}

	public static RenderMatrix CreateRotation(float radians, float pivotX, float pivotY)
	{
		if (radians == 0)
			return Identity;
		var sin = (float)Math.Sin(radians);
		var cos = (float)Math.Cos(radians);
		var m = Identity;
		m.ScaleX = cos;
		m.SkewX = -sin;
		m.SkewY = sin;
		m.ScaleY = cos;
		m.TransX = sin * pivotY + (1 - cos) * pivotX;
		m.TransY = -sin * pivotX + (1 - cos) * pivotY;
		return m;
	}

	const float DegreesToRadians = MathF.PI / 180f;

	public static RenderMatrix CreateRotationDegrees(float degrees) => degrees == 0 ? Identity : CreateRotation(degrees * DegreesToRadians);

	public static RenderMatrix CreateRotationDegrees(float degrees, float pivotX, float pivotY)
		=> degrees == 0 ? Identity : CreateRotation(degrees * DegreesToRadians, pivotX, pivotY);

	public static RenderMatrix CreateSkew(float x, float y)
	{
		if (x == 0 && y == 0)
			return Identity;
		var m = Identity;
		m.SkewX = x;
		m.SkewY = y;
		return m;
	}

	/// <summary>a × b: <paramref name="b"/> applies first.</summary>
	public static RenderMatrix Concat(RenderMatrix a, RenderMatrix b)
	{
		if (a.IsAffine && b.IsAffine)
		{
			return new RenderMatrix(
				a.ScaleX * b.ScaleX + a.SkewX * b.SkewY,
				a.ScaleX * b.SkewX + a.SkewX * b.ScaleY,
				a.ScaleX * b.TransX + a.SkewX * b.TransY + a.TransX,
				a.SkewY * b.ScaleX + a.ScaleY * b.SkewY,
				a.SkewY * b.SkewX + a.ScaleY * b.ScaleY,
				a.SkewY * b.TransX + a.ScaleY * b.TransY + a.TransY,
				0, 0, 1);
		}
		return new RenderMatrix(
			(float)((double)a.ScaleX * b.ScaleX + (double)a.SkewX * b.SkewY + (double)a.TransX * b.Persp0),
			(float)((double)a.ScaleX * b.SkewX + (double)a.SkewX * b.ScaleY + (double)a.TransX * b.Persp1),
			(float)((double)a.ScaleX * b.TransX + (double)a.SkewX * b.TransY + (double)a.TransX * b.Persp2),
			(float)((double)a.SkewY * b.ScaleX + (double)a.ScaleY * b.SkewY + (double)a.TransY * b.Persp0),
			(float)((double)a.SkewY * b.SkewX + (double)a.ScaleY * b.ScaleY + (double)a.TransY * b.Persp1),
			(float)((double)a.SkewY * b.TransX + (double)a.ScaleY * b.TransY + (double)a.TransY * b.Persp2),
			(float)((double)a.Persp0 * b.ScaleX + (double)a.Persp1 * b.SkewY + (double)a.Persp2 * b.Persp0),
			(float)((double)a.Persp0 * b.SkewX + (double)a.Persp1 * b.ScaleY + (double)a.Persp2 * b.Persp1),
			(float)((double)a.Persp0 * b.TransX + (double)a.Persp1 * b.TransY + (double)a.Persp2 * b.Persp2));
	}

	/// <summary>this × <paramref name="matrix"/>: the argument applies first.</summary>
	public readonly RenderMatrix PreConcat(RenderMatrix matrix) => Concat(this, matrix);

	/// <summary><paramref name="matrix"/> × this: the argument applies last.</summary>
	public readonly RenderMatrix PostConcat(RenderMatrix matrix) => Concat(matrix, this);

	public readonly bool TryInvert(out RenderMatrix inverse)
	{
		if (IsAffine)
		{
			var det = (double)ScaleX * ScaleY - (double)SkewX * SkewY;
			if (det == 0 || !double.IsFinite(det) || Math.Abs(det) < 1e-24)
			{
				inverse = Empty;
				return false;
			}
			var inv = 1.0 / det;
			inverse = new RenderMatrix(
				(float)(ScaleY * inv),
				(float)(-SkewX * inv),
				(float)(((double)SkewX * TransY - (double)ScaleY * TransX) * inv),
				(float)(-SkewY * inv),
				(float)(ScaleX * inv),
				(float)(((double)SkewY * TransX - (double)ScaleX * TransY) * inv),
				0, 0, 1);
			return inverse.IsFinite();
		}

		double a = ScaleX, b = SkewX, c = TransX, d = SkewY, e = ScaleY, f = TransY, g = Persp0, h = Persp1, i = Persp2;
		var A = e * i - f * h;
		var B = -(d * i - f * g);
		var C = d * h - e * g;
		var determinant = a * A + b * B + c * C;
		if (determinant == 0 || !double.IsFinite(determinant))
		{
			inverse = Empty;
			return false;
		}
		var s = 1.0 / determinant;
		inverse = new RenderMatrix(
			(float)(A * s), (float)(-(b * i - c * h) * s), (float)((b * f - c * e) * s),
			(float)(B * s), (float)((a * i - c * g) * s), (float)(-(a * f - c * d) * s),
			(float)(C * s), (float)(-(a * h - b * g) * s), (float)((a * e - b * d) * s));
		return inverse.IsFinite();
	}

	public readonly RenderMatrix Invert() => TryInvert(out var inverse) ? inverse : Empty;

	readonly bool IsFinite()
		=> float.IsFinite(ScaleX) && float.IsFinite(SkewX) && float.IsFinite(TransX) && float.IsFinite(SkewY) && float.IsFinite(ScaleY)
			&& float.IsFinite(TransY) && float.IsFinite(Persp0) && float.IsFinite(Persp1) && float.IsFinite(Persp2);

	public readonly RenderPoint MapPoint(float x, float y)
	{
		var px = ScaleX * x + SkewX * y + TransX;
		var py = SkewY * x + ScaleY * y + TransY;
		if (IsAffine)
			return new RenderPoint(px, py);
		var w = Persp0 * x + Persp1 * y + Persp2;
		var inv = w == 0 ? 0 : 1 / w;
		return new RenderPoint(px * inv, py * inv);
	}

	public readonly RenderPoint MapPoint(RenderPoint point) => MapPoint(point.X, point.Y);

	/// <summary>Maps a direction (ignores translation).</summary>
	public readonly RenderPoint MapVector(float x, float y)
	{
		if (IsAffine)
			return new RenderPoint(ScaleX * x + SkewX * y, SkewY * x + ScaleY * y);
		var origin = MapPoint(0, 0);
		var p = MapPoint(x, y);
		return p - origin;
	}

	public readonly RenderPoint MapVector(RenderPoint vector) => MapVector(vector.X, vector.Y);

	/// <summary>The bounds of the four mapped corners.</summary>
	public readonly RenderRect MapRect(RenderRect rect)
	{
		if (IsAffine && SkewX == 0 && SkewY == 0)
		{
			var l = rect.Left * ScaleX + TransX;
			var r = rect.Right * ScaleX + TransX;
			var t = rect.Top * ScaleY + TransY;
			var b = rect.Bottom * ScaleY + TransY;
			return new RenderRect(Math.Min(l, r), Math.Min(t, b), Math.Max(l, r), Math.Max(t, b));
		}
		var p0 = MapPoint(rect.Left, rect.Top);
		var p1 = MapPoint(rect.Right, rect.Top);
		var p2 = MapPoint(rect.Right, rect.Bottom);
		var p3 = MapPoint(rect.Left, rect.Bottom);
		return new RenderRect(
			Math.Min(Math.Min(p0.X, p1.X), Math.Min(p2.X, p3.X)),
			Math.Min(Math.Min(p0.Y, p1.Y), Math.Min(p2.Y, p3.Y)),
			Math.Max(Math.Max(p0.X, p1.X), Math.Max(p2.X, p3.X)),
			Math.Max(Math.Max(p0.Y, p1.Y), Math.Max(p2.Y, p3.Y)));
	}

	public readonly void MapPoints(Span<RenderPoint> points)
	{
		for (var i = 0; i < points.Length; i++)
			points[i] = MapPoint(points[i]);
	}

	public static bool operator ==(RenderMatrix a, RenderMatrix b)
		=> a.ScaleX == b.ScaleX && a.SkewX == b.SkewX && a.TransX == b.TransX && a.SkewY == b.SkewY && a.ScaleY == b.ScaleY
			&& a.TransY == b.TransY && a.Persp0 == b.Persp0 && a.Persp1 == b.Persp1 && a.Persp2 == b.Persp2;

	public static bool operator !=(RenderMatrix a, RenderMatrix b) => !(a == b);

	public readonly bool Equals(RenderMatrix other) => this == other;
	public override readonly bool Equals(object? obj) => obj is RenderMatrix m && this == m;
	public override readonly int GetHashCode() => HashCode.Combine(ScaleX, SkewX, TransX, SkewY, ScaleY, TransY, HashCode.Combine(Persp0, Persp1, Persp2));
	public override readonly string ToString() => $"[{ScaleX}, {SkewX}, {TransX}; {SkewY}, {ScaleY}, {TransY}; {Persp0}, {Persp1}, {Persp2}]";
}

/// <summary>Conversions between MAUI's geometry and the renderer-neutral types.</summary>
public static class RenderGeometryExtensions
{
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static RenderRect ToRenderRect(this Rect rect) => new((float)rect.Left, (float)rect.Top, (float)rect.Right, (float)rect.Bottom);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static RenderRect ToRenderRect(this RectF rect) => new(rect.Left, rect.Top, rect.Right, rect.Bottom);

	public static Rect ToRect(this RenderRect rect) => new(rect.Left, rect.Top, rect.Width, rect.Height);

	public static RectF ToRectF(this RenderRect rect) => new(rect.Left, rect.Top, rect.Width, rect.Height);

	public static Point ToPoint(this RenderPoint point) => new(point.X, point.Y);

	public static PointF ToPointF(this RenderPoint point) => new(point.X, point.Y);

	public static RenderPoint ToRenderPoint(this Point point) => new((float)point.X, (float)point.Y);

	public static RenderPoint ToRenderPoint(this PointF point) => new(point.X, point.Y);

	public static Size ToSize(this RenderSize size) => new(size.Width, size.Height);

	public static RenderSize ToRenderSize(this Size size) => new((float)size.Width, (float)size.Height);

	/// <summary>The rectangle moved in by <paramref name="x"/> and <paramref name="y"/> on each side.</summary>
	public static RenderRect Shrink(this RenderRect rect, float x, float y) => new(rect.Left + x, rect.Top + y, rect.Right - x, rect.Bottom - y);
}

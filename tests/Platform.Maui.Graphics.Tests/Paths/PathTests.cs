using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.MauiGraphics;

namespace Platform.Maui.Graphics.Tests.Paths;

/// <summary>
/// The backend's managed paths: SVG path data, hit testing, flattening, measuring, dashing, boolean operations, and what
/// MgCanvas records for a path (the <see cref="PathF"/> each platform canvas fills). No canvas of a platform is involved.
/// </summary>
public class PathTests
{
	static void AssertRect(RenderRect expected, RenderRect actual, float tolerance = 0.01f)
	{
		Assert.Equal(expected.Left, actual.Left, tolerance);
		Assert.Equal(expected.Top, actual.Top, tolerance);
		Assert.Equal(expected.Right, actual.Right, tolerance);
		Assert.Equal(expected.Bottom, actual.Bottom, tolerance);
	}

	static float Area(RenderPath path)
	{
		// The shoelace formula over the flattened contours (signed areas summed: holes wound the other way subtract).
		var area = 0f;
		foreach (var contour in path.Flatten(0.05f))
		{
			var points = contour.Points;
			for (var i = 0; i < points.Count; i++)
			{
				var a = points[i];
				var b = points[(i + 1) % points.Count];
				area += a.X * b.Y - b.X * a.Y;
			}
		}
		return Math.Abs(area / 2);
	}

	[Fact]
	public void SvgPathDataWithAbsoluteAndRelativeCommandsParses()
	{
		var path = RenderPath.ParseSvgPathData("M10 10 H 90 V 90 H 10 Z");
		Assert.NotNull(path);
		AssertRect(new RenderRect(10, 10, 90, 90), path.Bounds);

		var relative = RenderPath.ParseSvgPathData("m10 10 h80 v80 h-80 z");
		Assert.NotNull(relative);
		AssertRect(path.Bounds, relative.Bounds);
	}

	[Fact]
	public void CoordinatesAfterAMoveAreLines()
	{
		// "M 0 0 10 0 10 10": the pairs after a moveto are implicit linetos.
		var path = RenderPath.ParseSvgPathData("M 0 0 10 0 10 10");
		Assert.NotNull(path);
		Assert.Equal([RenderPathVerb.Move, RenderPathVerb.Line, RenderPathVerb.Line], path.Verbs);
	}

	[Fact]
	public void PackedNumbersParse()
	{
		// No separators: a sign or a second decimal point starts the next number.
		var path = RenderPath.ParseSvgPathData("M.5.5L-1-1l2.5.5");
		Assert.NotNull(path);
		Assert.Equal(new RenderPoint(0.5f, 0.5f), path.Points[0]);
		Assert.Equal(new RenderPoint(-1, -1), path.Points[1]);
		Assert.Equal(new RenderPoint(1.5f, -0.5f), path.Points[2]);
	}

	[Fact]
	public void ArcCommandDrawsTheHalfCircleItAsksFor()
	{
		// From (0,50) to (100,50) with radius 50, sweeping clockwise: the upper half of a circle around (50,50).
		var path = RenderPath.ParseSvgPathData("M0 50 A50 50 0 0 1 100 50");
		Assert.NotNull(path);
		AssertRect(new RenderRect(0, 0, 100, 50), path.TightBounds, 0.5f);
	}

	[Fact]
	public void SmoothCurvesReflectTheLastControlPoint()
	{
		// S after C mirrors the C's second control point: a symmetric wave whose crest and trough are equally far out.
		var path = RenderPath.ParseSvgPathData("M0 50 C 25 0, 25 0, 50 50 S 75 100, 100 50");
		Assert.NotNull(path);
		var bounds = path.TightBounds;
		Assert.Equal(50 - bounds.Top, bounds.Bottom - 50, 0.5f);
	}

	[Fact]
	public void MalformedPathDataIsNull()
	{
		Assert.Null(RenderPath.ParseSvgPathData(null));
		Assert.Null(RenderPath.ParseSvgPathData("   "));
	}

	[Fact]
	public void ContainsFollowsTheFillRule()
	{
		var donut = new RenderPath();
		donut.AddCircle(50, 50, 40);
		donut.AddCircle(50, 50, 20);
		// Two circles wound the same way: the hole is filled under nonzero, empty under even-odd.
		Assert.True(donut.Contains(50, 50));
		donut.FillType = RenderPathFillType.EvenOdd;
		Assert.False(donut.Contains(50, 50));
		Assert.True(donut.Contains(50, 15));
		Assert.False(donut.Contains(5, 5));
	}

	[Fact]
	public void FlattenedCircleStaysOnItsRadius()
	{
		var circle = new RenderPath();
		circle.AddCircle(0, 0, 100);
		var contour = Assert.Single(circle.Flatten(0.25f));
		Assert.True(contour.Closed);
		Assert.All(contour.Points, p => Assert.InRange(MathF.Sqrt(p.X * p.X + p.Y * p.Y), 99.5f, 100.5f));
	}

	[Fact]
	public void MeasureGivesTheLengthOfEachContour()
	{
		var path = new RenderPath();
		path.AddRect(RenderRect.Create(0, 0, 30, 40));
		path.AddCircle(100, 100, 10);
		var measure = new RenderPathMeasure(path);
		Assert.Equal(140, measure.Length, 0.01f);
		Assert.True(measure.IsClosed);
		Assert.True(measure.NextContour());
		// Measured along the flattened circle (0.25 px from the curve): a hair shorter than 2πr.
		Assert.Equal(2 * MathF.PI * 10, measure.Length, 0.25f);
		Assert.False(measure.NextContour());
	}

	[Fact]
	public void MeasureFindsThePositionAndTangentAlongALine()
	{
		var line = new RenderPath();
		line.MoveTo(0, 0);
		line.LineTo(100, 0);
		var measure = new RenderPathMeasure(line);
		Assert.True(measure.GetPositionAndTangent(25, out var position, out var tangent));
		Assert.Equal(new RenderPoint(25, 0), position);
		Assert.Equal(1, tangent.X, 0.001f);
		Assert.Equal(0, tangent.Y, 0.001f);
	}

	[Fact]
	public void DashingSplitsALineIntoItsIntervals()
	{
		var line = new RenderPath();
		line.MoveTo(0, 0);
		line.LineTo(100, 0);
		var dashes = line.Dash([10, 5], 0);
		// 100 / 15 = 6 whole periods and 10 more: seven dashes of 10.
		Assert.Equal(7, dashes.Verbs.Count(v => v == RenderPathVerb.Move));
		var measure = new RenderPathMeasure(dashes);
		var total = measure.Length;
		while (measure.NextContour())
			total += measure.Length;
		Assert.Equal(70, total, 0.01f);
	}

	[Fact]
	public void DashPhaseShiftsThePattern()
	{
		var line = new RenderPath();
		line.MoveTo(0, 0);
		line.LineTo(30, 0);
		// Starting 5 into the period: the first dash is half as long.
		var dashes = line.Dash([10, 10], 5);
		var first = new RenderPathMeasure(dashes);
		Assert.Equal(5, first.Length, 0.01f);
	}

	[Fact]
	public void BooleanOperationsCombineTwoSquares()
	{
		var a = new RenderPath();
		a.AddRect(RenderRect.Create(0, 0, 20, 20));
		var b = new RenderPath();
		b.AddRect(RenderRect.Create(10, 10, 20, 20));

		var union = a.Op(b, RenderPathOp.Union);
		Assert.NotNull(union);
		Assert.Equal(700, Area(union), 0.5f);
		AssertRect(new RenderRect(0, 0, 30, 30), union.Bounds);

		var intersect = a.Op(b, RenderPathOp.Intersect);
		Assert.NotNull(intersect);
		Assert.Equal(100, Area(intersect), 0.5f);
		AssertRect(new RenderRect(10, 10, 20, 20), intersect.Bounds);

		var difference = a.Op(b, RenderPathOp.Difference);
		Assert.NotNull(difference);
		Assert.Equal(300, Area(difference), 0.5f);
		Assert.False(difference.Contains(15, 15));
		Assert.True(difference.Contains(5, 5));

		var xor = a.Op(b, RenderPathOp.Xor);
		Assert.NotNull(xor);
		Assert.False(xor.Contains(15, 15));
		Assert.True(xor.Contains(25, 25));
	}

	[Fact]
	public void TransformMovesEveryPoint()
	{
		var path = new RenderPath();
		path.AddRect(RenderRect.Create(0, 0, 10, 10));
		path.Transform(RenderMatrix.CreateScale(2, 3));
		path.Offset(5, 5);
		AssertRect(new RenderRect(5, 5, 25, 35), path.Bounds);
	}

	[Fact]
	public void PathFRoundTripKeepsTheOutline()
	{
		var path = RenderPath.ParseSvgPathData("M0 0 L 40 0 Q 60 0 60 20 C 60 40 40 60 20 60 Z")!;
		var back = RenderPath.FromPathF(path.ToPathF());
		AssertRect(path.Bounds, back.Bounds);
		AssertRect(path.TightBounds, back.TightBounds, 0.1f);
	}

	[Fact]
	public void ConicsBecomeCubicsForMauiGraphics()
	{
		// Maui.Graphics has no conics: a rounded corner (a conic in the path) is a cubic in the PathF.
		var path = new RenderPath();
		path.MoveTo(0, 0);
		path.ConicTo(10, 0, 10, 10, MathF.Sqrt(0.5f));
		var pathF = path.ToPathF();
		Assert.Contains(PathOperation.Cubic, pathF.SegmentTypes);
		Assert.DoesNotContain(PathOperation.Quad, pathF.SegmentTypes);
		AssertRect(path.TightBounds, RenderPath.FromPathF(pathF).TightBounds, 0.05f);
	}

	[Fact]
	public void CanvasRecordsAPathAsItIsWhenDrawn()
	{
		var path = new RenderPath();
		path.AddRect(RenderRect.Create(0, 0, 10, 10));
		using var canvas = new MgCanvas();
		canvas.DrawPath(path, new RenderPaint { Color = RenderColors.Black });
		// The owner reuses its path for the next frame: the recording keeps the outline it had.
		path.Reset();
		path.AddCircle(0, 0, 50);
		using var picture = canvas.EndRecording();

		var shape = Assert.IsType<ShapeOp>(Assert.Single(picture.Ops));
		Assert.Equal(ShapeKind.Path, shape.Kind);
		Assert.NotNull(shape.Path);
		var bounds = shape.Path.Bounds;
		Assert.Equal(10, bounds.Width, 0.01);
		Assert.Equal(10, bounds.Height, 0.01);
	}

	[Fact]
	public void CanvasSkipsAnEmptyPath()
	{
		using var canvas = new MgCanvas();
		canvas.DrawPath(new RenderPath(), new RenderPaint());
		using var picture = canvas.EndRecording();
		Assert.Empty(picture.Ops);
	}

	[Fact]
	public void DashedStrokesAreRecordedAsTheirDashes()
	{
		var line = new RenderPath();
		line.MoveTo(0, 0);
		line.LineTo(100, 0);
		var paint = new RenderPaint
		{
			Style = RenderPaintStyle.Stroke,
			StrokeWidth = 2,
			PathEffect = RenderPathEffect.CreateDash([10, 10], 0),
		};
		using var canvas = new MgCanvas();
		canvas.DrawPath(line, paint);
		using var picture = canvas.EndRecording();

		var shape = Assert.IsType<ShapeOp>(Assert.Single(picture.Ops));
		Assert.NotNull(shape.Path);
		// Five dashes of 10 across 100.
		Assert.Equal(5, shape.Path.SegmentTypes.Count(t => t == PathOperation.Move));
	}

	[Fact]
	public void ClipPathsAreRecordedAsPathF()
	{
		var clip = new RenderPath();
		clip.AddCircle(50, 50, 25);
		using var canvas = new MgCanvas();
		canvas.ClipPath(clip);
		canvas.DrawRect(RenderRect.Create(0, 0, 100, 100), new RenderPaint());
		using var picture = canvas.EndRecording();

		var op = Assert.IsType<ClipOp>(picture.Ops[0]);
		Assert.Equal(ClipShape.Path, op.Shape);
		Assert.NotNull(op.Path);
		// PathF's own Bounds include the control points: measure the outline.
		Assert.Equal(50, RenderPath.FromPathF(op.Path).TightBounds.Width, 0.1f);
	}
}

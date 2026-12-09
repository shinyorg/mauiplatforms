using Clipper2Lib;

namespace Microsoft.Maui.Platform.MauiGraphics;

/// <summary>Boolean operations on paths (Clipper2 over the flattened contours): SVG clip-path unions and friends.</summary>
static class RenderPathBoolean
{
	const float Tolerance = 0.05f;

	public static RenderPath? Combine(RenderPath a, RenderPath b, RenderPathOp op)
	{
		var subject = ToPaths(a);
		var clip = ToPaths(b);
		var fill = a.FillType is RenderPathFillType.EvenOdd or RenderPathFillType.InverseEvenOdd ? FillRule.EvenOdd : FillRule.NonZero;
		var result = op switch
		{
			RenderPathOp.Union => Clipper.Union(subject, clip, fill),
			RenderPathOp.Intersect => Clipper.Intersect(subject, clip, fill),
			RenderPathOp.Difference => Clipper.Difference(subject, clip, fill),
			RenderPathOp.ReverseDifference => Clipper.Difference(clip, subject, fill),
			RenderPathOp.Xor => Clipper.Xor(subject, clip, fill),
			_ => null,
		};
		if (result is null)
			return null;

		var path = new RenderPath { FillType = RenderPathFillType.Winding };
		foreach (var polygon in result.Where(p => p.Count > 1))
		{
			path.MoveTo((float)polygon[0].x, (float)polygon[0].y);
			for (var i = 1; i < polygon.Count; i++)
				path.LineTo((float)polygon[i].x, (float)polygon[i].y);
			path.Close();
		}
		return path;
	}

	static PathsD ToPaths(RenderPath path)
	{
		var paths = new PathsD();
		foreach (var contour in path.Flatten(Tolerance).Where(c => c.Points.Count > 1))
		{
			var polygon = new PathD(contour.Points.Count);
			foreach (var p in contour.Points)
				polygon.Add(new PointD(p.X, p.Y));
			paths.Add(polygon);
		}
		return paths;
	}
}

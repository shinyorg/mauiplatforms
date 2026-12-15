using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia;

/// <summary>
/// SKIA_DEBUG_DAMAGE=verify: keeps a CPU copy of the retained frame, repaints the same damage into it, renders the whole
/// window beside it and compares. Any difference is a damage bug (a node that changed without invalidating, or that
/// paints outside its PaintBounds); the copy is then resynchronized so one bug reports once.
/// </summary>
internal sealed class DamageVerifier : IDisposable
{
	SKSurface? _retained;
	SKSurface? _full;
	SKImageInfo _info;
	int _frame;

	public void Check(SkiaRoot root, SKRectI[]? rects, double scale, int width, int height)
	{
		var fresh = false;
		if (_retained is null || _info.Width != width || _info.Height != height)
		{
			Dispose();
			_info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
			_retained = SKSurface.Create(_info);
			_full = SKSurface.Create(_info);
			fresh = true;
		}
		if (_retained is null || _full is null)
			return;
		_frame++;
		root.DrawDamage(_retained.Canvas, fresh ? null : rects, scale, clearOutside: true);
		if (fresh || rects is null)
			return;

		// Frames with no damage are checked too: nothing may have changed without saying so.
		SkiaView.WithoutPictures(() => root.DrawDamage(_full.Canvas, null, scale, clearOutside: true));
		SkiaRenderDebug.VerifyFrames++;

		using var a = _retained.PeekPixels();
		using var b = _full.PeekPixels();
		var (count, bounds, maxDiff, seams) = Compare(a, b, rects);
		if (count == 0)
		{
			// Antialiased edges cut by a damage rectangle can come out a few levels different on the CPU (the
			// rasterizer starts its edges at the clip): not a damage bug, but resynchronize so they don't show up later
			// as stale pixels.
			if (seams > 0)
				_full.Draw(_retained.Canvas, 0, 0, null);
			return;
		}

		SkiaRenderDebug.VerifyFailures++;
		var damaged = rects.Length == 0 ? "none" : string.Join(" ", rects.Select(r => $"[{r.Left},{r.Top} {r.Width}x{r.Height}]"));
		Console.Error.WriteLine($"[skia-damage] frame {_frame}: {count} pixels differ (max {maxDiff}) in [{bounds.Left},{bounds.Top} {bounds.Width}x{bounds.Height}] px; damage {damaged}; suspects: {Suspects(root, bounds, scale)}");
		if (SkiaRenderDebug.VerifyOutput is { Length: > 0 } folder)
		{
			Directory.CreateDirectory(folder);
			Save(_retained, Path.Combine(folder, $"damage-{SkiaRenderDebug.VerifyFailures:000}-retained.png"));
			Save(_full, Path.Combine(folder, $"damage-{SkiaRenderDebug.VerifyFailures:000}-full.png"));
		}
		_full.Draw(_retained.Canvas, 0, 0, null);
	}

	/// <summary>
	/// Pixels that differ by more than a couple of levels, except small differences within eight pixels inside the edge
	/// of a damage rectangle (antialiasing seams, counted separately). Anything outside the damage is stale: a bug.
	/// </summary>
	static (int Count, SKRectI Bounds, int MaxDiff, int Seams) Compare(SKPixmap a, SKPixmap b, SKRectI[] rects)
	{
		const int tolerance = 2;
		const int seamTolerance = 64;
		const int seamBand = 8;
		var count = 0;
		var seams = 0;
		var maxDiff = 0;
		int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
		var pa = a.GetPixelSpan();
		var pb = b.GetPixelSpan();
		for (var y = 0; y < a.Height; y++)
		{
			var ra = pa.Slice(y * a.RowBytes, a.Width * 4);
			var rb = pb.Slice(y * b.RowBytes, b.Width * 4);
			for (var x = 0; x < a.Width; x++)
			{
				var i = x * 4;
				var d = Math.Max(Math.Max(Math.Abs(ra[i] - rb[i]), Math.Abs(ra[i + 1] - rb[i + 1])), Math.Max(Math.Abs(ra[i + 2] - rb[i + 2]), Math.Abs(ra[i + 3] - rb[i + 3])));
				if (d > tolerance)
				{
					var seam = d <= seamTolerance && rects.Any(r => r.Contains(x, y) && (x - r.Left < seamBand || r.Right - 1 - x < seamBand || y - r.Top < seamBand || r.Bottom - 1 - y < seamBand));
					if (seam)
						seams++;
					else
					{
						count++;
						maxDiff = Math.Max(maxDiff, d);
						left = Math.Min(left, x);
						right = Math.Max(right, x + 1);
						top = Math.Min(top, y);
						bottom = Math.Max(bottom, y + 1);
					}
				}
			}
		}
		return count == 0 ? (0, SKRectI.Empty, 0, seams) : (count, new SKRectI(left, top, right, bottom), maxDiff, seams);
	}

	/// <summary>The deepest nodes whose painted area covers the differing pixels: where to look for a missing Invalidate.</summary>
	static string Suspects(SkiaRoot root, SKRectI bounds, double scale)
	{
		var s = (float)scale;
		var area = new SKRect(bounds.Left / s, bounds.Top / s, bounds.Right / s, bounds.Bottom / s);
		var found = new List<SkiaView>();
		Collect(root, area, found);
		return found.Count == 0 ? "none" : string.Join(", ", found.Take(6).Select(v => $"{v.VirtualView?.ToString() ?? v.ToString()} {v.PaintRect}"));
	}

	static void Collect(SkiaView view, SKRect area, List<SkiaView> found)
	{
		var hits = view.Children.Where(c => SkiaDamage.Intersects(c.SubtreePaintRect, area)).ToList();
		foreach (var child in hits)
			Collect(child, area, found);
		if (hits.Count == 0 && SkiaDamage.Intersects(view.PaintRect, area))
			found.Add(view);
	}

	static void Save(SKSurface surface, string file)
	{
		using var image = surface.Snapshot();
		using var data = image.Encode(SKEncodedImageFormat.Png, 100);
		File.WriteAllBytes(file, data.ToArray());
	}

	public void Dispose()
	{
		_retained?.Dispose();
		_full?.Dispose();
		_retained = _full = null;
	}
}

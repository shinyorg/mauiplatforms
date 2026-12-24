using System.Diagnostics;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// What a frame drawn with <see cref="ImpellerRoot.RenderFrameRetained"/> repainted, in the window's device pixels (the
/// scene's own pixels: a host that translates the canvas, for safe-area insets, offsets them itself).
/// </summary>
public readonly struct ImpellerFrameDamage
{
	readonly RenderRectI[]? _rects;

	internal ImpellerFrameDamage(bool isFull, RenderRectI[]? rects, RenderRectI bounds)
	{
		IsFull = isFull;
		_rects = rects;
		Bounds = bounds;
	}

	/// <summary>The whole window was drawn (the first frame, a resize, a lost surface, a theme change, too much damage).</summary>
	public bool IsFull { get; }

	/// <summary>Nothing changed: the frame drew nothing, and a host may skip presenting it.</summary>
	public bool IsEmpty => !IsFull && (_rects is null || _rects.Length == 0);

	/// <summary>The repainted rectangles (empty when <see cref="IsFull"/>: then <see cref="Bounds"/> is the window).</summary>
	public IReadOnlyList<RenderRectI> Rects => _rects ?? [];

	/// <summary>The bounding box of everything repainted.</summary>
	public RenderRectI Bounds { get; }
}

/// <summary>
/// Dirty-region repaint switches. <c>IMPELLER_DAMAGE=0</c> turns damage tracking off (every frame redraws the window, as
/// before it existed). <c>IMPELLER_DEBUG_DAMAGE=1</c> tints every repainted rectangle for a moment;
/// <c>IMPELLER_DEBUG_DAMAGE=verify</c> also renders each frame in full on the CPU beside a CPU copy of the retained frame
/// and reports any pixel that differs (a missing <see cref="ImpellerView.Invalidate"/>, a node painting outside its
/// <see cref="ImpellerView.PaintBounds"/>), writing the two images to <c>IMPELLER_DEBUG_DAMAGE_DIR</c> when set.
/// </summary>
public static class ImpellerRenderDebug
{
	static readonly string? s_debug = Environment.GetEnvironmentVariable("IMPELLER_DEBUG_DAMAGE");

	/// <summary>Whether frames drawn with <see cref="ImpellerRoot.RenderFrameRetained"/> repaint only their damage.</summary>
	public static bool DamageTracking { get; set; } = Environment.GetEnvironmentVariable("IMPELLER_DAMAGE") is not ("0" or "false");

	/// <summary>
	/// Whether the scene is drawn inside a multisampled save layer so its edges are antialiased (on by default;
	/// <c>IMPELLER_LAYER_AA=0</c> draws straight into the single-sampled surface, with stair-stepped path edges).
	/// </summary>
	public static bool LayerAntialiasing { get; set; } = Environment.GetEnvironmentVariable("IMPELLER_LAYER_AA") is not ("0" or "false");

	/// <summary>
	/// Whether subtrees that stay unchanged are recorded once and replayed (ImpellerView's picture cache).
	/// <c>IMPELLER_PICTURE_CACHE=0</c> turns it off.
	/// </summary>
	public static bool PictureCache { get; set; } = Environment.GetEnvironmentVariable("IMPELLER_PICTURE_CACHE") is not ("0" or "false");

	/// <summary>
	/// Whether a node whose opaque background covers what it shows casts its shadow as a blurred shape rather than
	/// through a drop shadow layer. <c>IMPELLER_SHAPE_SHADOWS=0</c> turns it off.
	/// </summary>
	public static bool ShapeShadows { get; set; } = Environment.GetEnvironmentVariable("IMPELLER_SHAPE_SHADOWS") is not ("0" or "false");

	/// <summary>Tints the repainted rectangles of each partial frame.</summary>
	public static bool FlashDamage { get; set; } = s_debug is { Length: > 0 } and not ("0" or "false");

	/// <summary>Checks every partial frame against a full one (slow: two extra CPU renders per frame).</summary>
	public static bool VerifyDamage { get; set; } = s_debug is "verify";

	/// <summary>Where <see cref="VerifyDamage"/> writes the images of a frame that differs.</summary>
	public static string? VerifyOutput { get; set; } = Environment.GetEnvironmentVariable("IMPELLER_DEBUG_DAMAGE_DIR");

	/// <summary>Frames that differed since start (verify mode).</summary>
	public static int VerifyFailures { get; internal set; }

	/// <summary>Frames checked since start (verify mode).</summary>
	public static int VerifyFrames { get; internal set; }
}

/// <summary>
/// A debug frame counter: <c>IMPELLER_FRAME_STATS=1</c> prints, every two seconds of activity, how many frames each window
/// drew, how long the scene took to draw on the CPU (and the host's whole frame, flush and present included, when the
/// host reports it), how many nodes were drawn out of how many, and how much of the window was repainted.
/// </summary>
public static class ImpellerFrameStats
{
	public static bool Enabled { get; set; } = Environment.GetEnvironmentVariable("IMPELLER_FRAME_STATS") is { Length: > 0 } and not ("0" or "false");

	/// <summary>Called with the CPU milliseconds of every scene render (the UI thread's share of a frame), whether or not
	/// <see cref="Enabled"/> is set: a benchmark's hook.</summary>
	public static Action<double>? SceneFrameObserver { get; set; }

	/// <summary>Called with the milliseconds of every host frame (render, flush, present), whether or not
	/// <see cref="Enabled"/> is set: a benchmark's hook.</summary>
	public static Action<double>? HostFrameObserver { get; set; }

	/// <summary>Benchmarks: called with each host frame's present share (see <see cref="RecordHostFrame"/>).</summary>
	public static Action<double>? PresentFrameObserver { get; set; }

	/// <summary>Nodes drawn by the frame being rendered (counted by <see cref="ImpellerView"/>).</summary>
	internal static int NodesDrawn;

	sealed class Window
	{
		public readonly Stopwatch Since = Stopwatch.StartNew();
		public int Frames, Full, Partial, Empty, HostFrames;
		public double RenderMs, RenderMax, HostMs, HostMax, Coverage;
		public long Drawn, Total;
	}

	static readonly Dictionary<ImpellerRoot, Window> s_windows = new();

	internal static void RecordFrame(ImpellerRoot root, double renderMs, int drawn, int total, in ImpellerFrameDamage damage, double coverage)
	{
		SceneFrameObserver?.Invoke(renderMs);
		if (!Enabled)
			return;
		var w = Get(root);
		w.Frames++;
		if (damage.IsFull)
			w.Full++;
		else if (damage.IsEmpty)
			w.Empty++;
		else
			w.Partial++;
		w.RenderMs += renderMs;
		w.RenderMax = Math.Max(w.RenderMax, renderMs);
		w.Drawn += drawn;
		w.Total += total;
		w.Coverage += coverage;
		Flush(root, w, false);
	}

	/// <summary>Hosts: the time their whole frame took (render, flush, present), after <see cref="ImpellerRoot.RenderFrameRetained"/>.</summary>
	/// <param name="root">The window's scene.</param>
	/// <param name="milliseconds">The whole frame, present included.</param>
	/// <param name="presentMilliseconds">
	/// Of that, the time spent handing the frame to the system (eglSwapBuffers, unlockCanvasAndPost), where a host
	/// waits for a free buffer when frames come faster than the display takes them; 0 when the host doesn't measure it.
	/// </param>
	public static void RecordHostFrame(ImpellerRoot root, double milliseconds, double presentMilliseconds = 0)
	{
		HostFrameObserver?.Invoke(milliseconds);
		PresentFrameObserver?.Invoke(presentMilliseconds);
		if (!Enabled)
			return;
		var w = Get(root);
		w.HostFrames++;
		w.HostMs += milliseconds;
		w.HostMax = Math.Max(w.HostMax, milliseconds);
	}

	/// <summary>Prints what was collected so far for every window (a benchmark's end).</summary>
	public static void FlushAll()
	{
		foreach (var (root, w) in s_windows)
			Flush(root, w, true);
	}

	static Window Get(ImpellerRoot root)
	{
		if (!s_windows.TryGetValue(root, out var w))
			s_windows[root] = w = new Window();
		return w;
	}

	static void Flush(ImpellerRoot root, Window w, bool force)
	{
		if (w.Frames == 0 || (!force && w.Since.Elapsed < TimeSpan.FromSeconds(2)))
			return;
		var seconds = w.Since.Elapsed.TotalSeconds;
		var host = w.HostFrames > 0 ? $", host {w.HostMs / w.HostFrames:0.00}ms avg (max {w.HostMax:0.00})" : "";
		Console.Error.WriteLine(
			$"[impeller-stats] {seconds:0.0}s: {w.Frames} frames ({w.Partial} partial, {w.Full} full, {w.Empty} empty), " +
			$"render {w.RenderMs / w.Frames:0.00}ms avg (max {w.RenderMax:0.00}){host}, " +
			$"drawn {w.Drawn / (double)w.Frames:0} of {w.Total / (double)w.Frames:0} nodes, repainted {100 * w.Coverage / w.Frames:0.0}% of the window");
		s_windows[root] = new Window();
	}
}

/// <summary>
/// Collects one window's damage for a frame, in window units, and turns it into a few device-pixel rectangles.
/// </summary>
internal sealed class ImpellerDamage
{
	/// <summary>More rectangles than this are merged (each costs a pass over the tree).</summary>
	const int MaxRects = 4;

	/// <summary>Damage covering more of the window than this is drawn as a full frame.</summary>
	const double FullThreshold = 0.6;

	readonly List<RenderRect> _rects = new();
	readonly List<ImpellerView> _backdropReaders = new();

	public int NodeCount;

	public List<string>? Trace = Environment.GetEnvironmentVariable("IMPELLER_DAMAGE_TRACE") is { Length: > 0 } ? new() : null;

	/// <summary>Everything must be drawn this frame.</summary>
	public bool Full;

	public bool HasDamage => Full || _rects.Count > 0;

	public void Add(RenderRect rect)
	{
		if (rect.IsEmpty || !float.IsFinite(rect.Left) || !float.IsFinite(rect.Top) || !float.IsFinite(rect.Right) || !float.IsFinite(rect.Bottom))
			return;
		// A scroll moves every child inside the viewport that is already damaged: keep the list short.
		if (_rects.Any(r => r.Contains(rect)))
			return;
		_rects.Add(rect);
	}

	public string Describe() => string.Join(" ", _rects.Take(8).Select(r => $"[{r.Left:0},{r.Top:0} {r.Width:0}x{r.Height:0}]")) + (_rects.Count > 8 ? $" +{_rects.Count - 8}" : "") + (Trace is { Count: > 0 } ? " dirty: " + string.Join("; ", Trace.Take(6)) : "");

	public void AddBackdropReader(ImpellerView view) => _backdropReaders.Add(view);

	public void Reset()
	{
		_rects.Clear();
		_backdropReaders.Clear();
		Full = false;
		NodeCount = 0;
		Trace?.Clear();
	}

	/// <summary>
	/// The frame's device-pixel rectangles for a window of <paramref name="width"/> by <paramref name="height"/> pixels
	/// at <paramref name="scale"/>. Null when the frame must be drawn in full.
	/// </summary>
	public RenderRectI[]? Resolve(double scale, int width, int height)
	{
		if (Full)
			return null;
		ExpandForBackdropReaders();

		var window = new RenderRectI(0, 0, width, height);
		var rects = new List<RenderRectI>(_rects.Count);
		foreach (var rect in _rects.Select(r => ToDevice(r, scale, window)).Where(r => !r.IsEmpty))
			rects.Add(rect);
		Merge(rects);

		long area = rects.Sum(r => (long)r.Width * r.Height);
		if (area > FullThreshold * width * height)
			return null;
		return rects.ToArray();
	}

	/// <summary>Device-pixel rectangles plus more, merged the same way; null when that makes a full frame.</summary>
	public static RenderRectI[]? Combine(RenderRectI[] rects, IEnumerable<RenderRectI> more, int width, int height)
	{
		var all = rects.Concat(more).ToList();
		Merge(all);
		long area = all.Sum(r => (long)r.Width * r.Height);
		return area > FullThreshold * width * height ? null : all.ToArray();
	}

	/// <summary>
	/// Window units repainted around a node that reads its backdrop. The frame is drawn in a save layer bounded by the
	/// damage, so a blur sees only what was repainted: with this margin its edges sample the same pixels as in a whole frame.
	/// </summary>
	const float BackdropMargin = 24;

	/// <summary>A node that reads its backdrop is repainted whole, with a margin, once anything under it changes.</summary>
	void ExpandForBackdropReaders()
	{
		for (var pass = 0; pass < 3 && _backdropReaders.Count > 0; pass++)
		{
			var touched = _backdropReaders
				.Where(v => _rects.Any(r => Intersects(r, v.PaintRect)))
				.Select(v => Inflate(v.PaintRect, BackdropMargin))
				.Where(area => !_rects.Contains(area))
				.ToList();
			if (touched.Count == 0)
				return;
			foreach (var area in touched)
				_rects.Add(area);
		}
	}

	static RenderRect Inflate(RenderRect rect, float margin)
		=> new(rect.Left - margin, rect.Top - margin, rect.Right + margin, rect.Bottom + margin);

	/// <summary>
	/// Window units to whole device pixels, a pixel wider on each side for antialiasing. Rounded outwards: a plain
	/// ceiling would round the left and top edges in, losing that pixel there.
	/// </summary>
	static RenderRectI ToDevice(RenderRect rect, double scale, RenderRectI window)
	{
		var s = (float)scale;
		var device = new RenderRect(rect.Left * s - 1, rect.Top * s - 1, rect.Right * s + 1, rect.Bottom * s + 1);
		var r = RenderRectI.Ceiling(device, outwards: true);
		return RenderRectI.Intersect(r, window);
	}

	/// <summary>Joins overlapping rectangles, then the pairs whose union wastes the least area, until few enough remain.</summary>
	static void Merge(List<RenderRectI> rects)
	{
		var merged = true;
		while (merged)
		{
			merged = false;
			for (var i = 0; i < rects.Count; i++)
			{
				var j = i + 1;
				while (j < rects.Count)
				{
					if (Touches(rects[i], rects[j]))
					{
						rects[i] = RenderRectI.Union(rects[i], rects[j]);
						rects.RemoveAt(j);
						merged = true;
					}
					else
					{
						j++;
					}
				}
			}
		}

		while (rects.Count > MaxRects)
		{
			var best = (I: 0, J: 1, Waste: long.MaxValue);
			for (var i = 0; i < rects.Count; i++)
			{
				for (var j = i + 1; j < rects.Count; j++)
				{
					var u = RenderRectI.Union(rects[i], rects[j]);
					var waste = (long)u.Width * u.Height - (long)rects[i].Width * rects[i].Height - (long)rects[j].Width * rects[j].Height;
					if (waste < best.Waste)
						best = (i, j, waste);
				}
			}
			rects[best.I] = RenderRectI.Union(rects[best.I], rects[best.J]);
			rects.RemoveAt(best.J);
			// The union may now overlap others.
			Merge(rects);
		}
	}

	static bool Touches(RenderRectI a, RenderRectI b) => a.Left <= b.Right && b.Left <= a.Right && a.Top <= b.Bottom && b.Top <= a.Bottom;

	// ── Geometry helpers for the paint pass ─────────────────────────────────

	public static bool Intersects(RenderRect a, RenderRect b)
		=> !a.IsEmpty && !b.IsEmpty && a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;

	public static RenderRect Intersect(RenderRect a, RenderRect b)
	{
		var r = new RenderRect(Math.Max(a.Left, b.Left), Math.Max(a.Top, b.Top), Math.Min(a.Right, b.Right), Math.Min(a.Bottom, b.Bottom));
		return r.Left < r.Right && r.Top < r.Bottom ? r : RenderRect.Empty;
	}

	public static RenderRect Union(RenderRect a, RenderRect b)
	{
		if (a.IsEmpty)
			return b;
		if (b.IsEmpty)
			return a;
		return new RenderRect(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));
	}

	/// <summary>A node's painted area: inside the clips, or spread by ancestors' shadows and then inside the clip outside them.</summary>
	public static RenderRect Clip(RenderRect rect, RenderRect clip, RenderRect shadowClip, float shadowOutset)
	{
		var inside = Intersect(rect, clip);
		if (shadowOutset <= 0 || inside.IsEmpty)
			return inside;
		inside.Inflate(shadowOutset, shadowOutset);
		return Intersect(inside, shadowClip);
	}

	/// <summary>How far a MAUI shadow reaches past what casts it, in the caster's units (offset plus three sigmas).</summary>
	public static float ShadowExtent(IShadow shadow)
	{
		var offset = Math.Max(Math.Abs(shadow.Offset.X), Math.Abs(shadow.Offset.Y));
		// ImpellerPaints.CreateShadowFilter uses sigma = radius / 2.
		return (float)(offset + Math.Max(0, shadow.Radius) * 1.5 + 1);
	}

	/// <summary>The largest factor a transform scales lengths by.</summary>
	public static float MaxScale(RenderMatrix m)
	{
		var x = Math.Sqrt(m.ScaleX * m.ScaleX + m.SkewY * m.SkewY);
		var y = Math.Sqrt(m.SkewX * m.SkewX + m.ScaleY * m.ScaleY);
		return (float)Math.Max(1e-3, Math.Max(x, y));
	}
}

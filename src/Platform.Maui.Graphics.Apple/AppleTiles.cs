using CoreGraphics;
using Microsoft.Maui.Graphics.Platform;
#if __IOS__
using UIKit;
using PlatformView = UIKit.UIView;
#else
using AppKit;
using PlatformView = AppKit.NSView;
#endif

namespace Microsoft.Maui.Platform.MauiGraphics.Apple;

/// <summary>
/// The window's pixels on Apple: a grid of tile views behind everything else in the canvas view, of which a frame
/// redraws only the tiles its damage touches. UIKit and AppKit redraw a view's whole layer even for
/// setNeedsDisplayInRect, so one view for the window would mean the whole window rasterized again every frame; a tile is
/// a view of its own, so the system rasterizes only the tiles that changed. (A view's drawRect records into a context
/// the system rasterizes itself, so the tiles are views, not bare layers, whose contexts are bitmaps this process would
/// fill.)
/// </summary>
/// <remarks>
/// At each display refresh the host calls <see cref="Present"/>: the scene renders its next frame, with its damage
/// snapped to the tile grid (<see cref="MgRoot.DamageGrid"/>) so the frame paints every tile it touches in full, and
/// only those tiles are marked. Each marked tile then plays the frame clipped to itself, skipping the recorded subtrees
/// outside it. A tile asked to draw that the current frame doesn't cover (the first frame, a resize, a backing store
/// the system dropped) draws a whole frame instead, and marks every other tile.
/// </remarks>
internal sealed class AppleTiles
{
	/// <summary>The tiles' size, in points.</summary>
	public const double TileSize = 256;

	/// <summary>Refreshes a marked tile may wait to be drawn before the next frame goes ahead anyway (whole).</summary>
	const int MaxWaits = 30;

	readonly PlatformView _host;
	readonly Func<bool, (RenderPicture Picture, MgFrameDamage Damage)> _render;
	readonly PlatformCanvas _canvas;
	readonly List<TileView> _tiles = new();
	readonly HashSet<TileView> _marked = new();
	RenderPicture? _picture;
	RenderRectI[]? _covered;
	CGSize _size;
	double _scale = 1;
	bool _valid;
	int _waits;
	double _frameMs;

	/// <param name="host">The canvas view: the tiles are its first subviews, under the views placed over the canvas.</param>
	/// <param name="render">
	/// Renders the scene's next frame into a recording in the window's pixels, given whether the tiles still show the
	/// last one; returns the picture and what it repainted.
	/// </param>
	public AppleTiles(PlatformView host, Func<bool, (RenderPicture, MgFrameDamage)> render)
	{
		_host = host;
		_render = render;
		var colorSpace = CGColorSpace.CreateSrgb();
		_canvas = new PlatformCanvas(() => colorSpace);
	}

	/// <summary>The grid the scene's damage is snapped to, in device pixels.</summary>
	public int GridPixels => (int)Math.Round(TileSize * _scale);

	/// <summary>Called with the milliseconds of each frame (the render plus the tiles' draws), for the host's stats.</summary>
	public Action<double>? FrameDrawn { get; set; }

	/// <summary>
	/// Lays the tiles out over <paramref name="size"/> points at <paramref name="scale"/> pixels per point: after a
	/// resize, every tile draws a whole frame.
	/// </summary>
	public void Layout(CGSize size, double scale)
	{
		if (size == _size && scale == _scale && _tiles.Count > 0)
			return;
		_size = size;
		_scale = scale;
		var columns = Math.Max(0, (int)Math.Ceiling(size.Width / TileSize));
		var rows = Math.Max(0, (int)Math.Ceiling(size.Height / TileSize));
		while (_tiles.Count > columns * rows)
		{
			var last = _tiles[^1];
			_tiles.RemoveAt(_tiles.Count - 1);
			_marked.Remove(last);
			last.RemoveFromSuperview();
			last.Dispose();
		}
		while (_tiles.Count < columns * rows)
		{
			var tile = new TileView(this);
#if __IOS__
			_host.InsertSubview(tile, _tiles.Count);
#else
			_host.AddSubview(tile, NSWindowOrderingMode.Below, null);
#endif
			_tiles.Add(tile);
		}
		var grid = GridPixels;
		var widthPx = (int)Math.Ceiling(size.Width * scale);
		var heightPx = (int)Math.Ceiling(size.Height * scale);
		for (var i = 0; i < _tiles.Count; i++)
		{
			var tile = _tiles[i];
			var x = i % columns * TileSize;
			var y = i / columns * TileSize;
			tile.Frame = new CGRect(x, y, Math.Min(TileSize, size.Width - x), Math.Min(TileSize, size.Height - y));
#if __IOS__
			tile.ContentScaleFactor = (nfloat)scale;
#endif
			var left = i % columns * grid;
			var top = i / columns * grid;
			tile.Pixels = new RenderRectI(left, top, Math.Min(left + grid, widthPx), Math.Min(top + grid, heightPx));
		}
		Invalidate();
	}

	/// <summary>The tiles can't be trusted: the next frame is whole.</summary>
	public void Invalidate()
	{
		_valid = false;
		MarkAll();
	}

	/// <summary>Tiles are still waiting to draw the last frame.</summary>
	public bool IsBusy => _marked.Count > 0 && ++_waits < MaxWaits;

	/// <summary>At a display refresh: renders the scene's next frame and marks the tiles it repainted.</summary>
	public void Present()
	{
		if (_tiles.Count == 0)
			return;
		if (_marked.Count > 0)
		{
			// A marked tile never drew (the window was hidden): start over with a whole frame.
			_marked.Clear();
			_valid = false;
		}
		_waits = 0;
		var started = System.Diagnostics.Stopwatch.GetTimestamp();
		var (picture, damage) = _render(_valid);
		_frameMs = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
		if (damage.IsEmpty)
			return;
		_picture = picture;
		_covered = damage.IsFull ? null : damage.Rects.ToArray();
		_valid = true;
		if (_covered is null)
		{
			MarkAll();
			return;
		}
		foreach (var tile in _tiles.Where(t => _covered.Any(r => Intersects(r, t.Pixels))))
			Mark(tile);
	}

	void MarkAll()
	{
		foreach (var tile in _tiles)
			Mark(tile);
	}

	void Mark(TileView tile)
	{
		_marked.Add(tile);
#if __IOS__
		tile.SetNeedsDisplay();
#else
		tile.NeedsDisplay = true;
#endif
	}

	/// <summary>Whether <paramref name="view"/> is one of the tiles (input and accessibility look through them).</summary>
	public static bool IsTile(PlatformView? view) => view is TileView;

	void Draw(TileView tile)
	{
#if __IOS__
		var context = UIGraphics.GetCurrentContext();
#else
		var context = NSGraphicsContext.CurrentContext?.CGContext;
#endif
		if (context is null)
			return;
		var started = System.Diagnostics.Stopwatch.GetTimestamp();
		if (_picture is null || !Covers(tile.Pixels))
			DrawWhole();
		var pixels = tile.Pixels;
		if (_picture is { } picture && !pixels.IsEmpty)
		{
			context.SaveState();
			// The context is in the tile's points: down to the window's pixels, at the tile's corner.
			context.ScaleCTM((nfloat)(1 / _scale), (nfloat)(1 / _scale));
			context.TranslateCTM(-pixels.Left, -pixels.Top);
			context.ClipToRect(new CGRect(pixels.Left, pixels.Top, pixels.Width, pixels.Height));
			try
			{
				_canvas.Context = context;
				_canvas.DisplayScale = (float)_scale;
				new MgCanvasPlayer(_canvas, MgGraphics.Platform) { Cull = new RenderRect(pixels.Left, pixels.Top, pixels.Right, pixels.Bottom) }.Play(picture);
			}
			catch (Exception ex)
			{
				MgDiagnostics.ReportUnhandled("frame", ex);
				_valid = false;
			}
			finally
			{
				_canvas.Context = null;
				context.RestoreState();
			}
		}
		_frameMs += System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
		if (_marked.Remove(tile) && _marked.Count == 0)
		{
			FrameDrawn?.Invoke(_frameMs);
			_frameMs = 0;
		}
	}

	/// <summary>A tile the current frame doesn't cover was asked to draw: the window, whole, and every tile marked.</summary>
	void DrawWhole()
	{
		var (picture, _) = _render(false);
		_picture = picture;
		_covered = null;
		_valid = true;
		MarkAll();
	}

	bool Covers(RenderRectI pixels) => _covered is null || _covered.Any(r => Contains(r, pixels));

	static bool Contains(RenderRectI outer, RenderRectI inner)
		=> outer.Left <= inner.Left && outer.Top <= inner.Top && outer.Right >= inner.Right && outer.Bottom >= inner.Bottom;

	static bool Intersects(RenderRectI a, RenderRectI b)
		=> a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;

	/// <summary>One tile: an opaque view that draws its part of the current frame, and takes no input.</summary>
	sealed class TileView : PlatformView
	{
		readonly AppleTiles _owner;

		public TileView(AppleTiles owner) : base(CGRect.Empty)
		{
			_owner = owner;
#if __IOS__
			Opaque = true;
			ClearsContextBeforeDrawing = false;
			UserInteractionEnabled = false;
			IsAccessibilityElement = false;
			AccessibilityElementsHidden = true;
#else
			WantsLayer = true;
			LayerContentsRedrawPolicy = NSViewLayerContentsRedrawPolicy.OnSetNeedsDisplay;
			AccessibilityElement = false;
#endif
		}

		/// <summary>The tile's part of the window, in device pixels.</summary>
		public RenderRectI Pixels { get; set; }

#if __IOS__
		public override void Draw(CGRect rect) => _owner.Draw(this);
#else
		public override bool IsFlipped => true;

		public override bool IsOpaque => true;

		// Clicks, drags and drops go to the canvas view under the tile.
		public override NSView? HitTest(CGPoint point) => null;

		public override void DrawRect(CGRect dirtyRect) => _owner.Draw(this);
#endif
	}
}

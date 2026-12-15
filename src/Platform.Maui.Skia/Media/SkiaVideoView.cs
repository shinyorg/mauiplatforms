using Microsoft.Maui.Graphics;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia.Media;

/// <summary>How a video frame fits its node.</summary>
public enum SkiaVideoAspect
{
	/// <summary>The whole frame, letterboxed (MediaAspect.AspectFit, PreviewScaleMode.Fit).</summary>
	Fit,
	/// <summary>Fills the node, cropping the frame (MediaAspect.AspectFill, PreviewScaleMode.Fill).</summary>
	Fill,
	/// <summary>Stretched to the node (MediaAspect.Fill).</summary>
	Stretch,
}

/// <summary>A video overlay (<see cref="ISkiaVideoFrameSource.CreateOverlay"/>) that can follow the node's fit and mirroring.</summary>
public interface ISkiaVideoOverlay : ISkiaNativeView
{
	SkiaVideoAspect Aspect { set; }
	bool Mirror { set; }
}

/// <summary>
/// A scene node showing an <see cref="ISkiaVideoFrameSource"/>: each frame is imported into the frame being drawn
/// (a GPU texture on GPU renderers, a CPU image otherwise) and drawn like any image, so drawn content can sit on top of
/// it, and the node's clip, transforms and opacity apply. Sources whose pixels can't be read fall back to the
/// platform's own view placed over the canvas (with drawn content then underneath it).
/// </summary>
public class SkiaVideoView : SkiaView
{
	/// <summary>Draws a GPU texture that's only valid for the frame it was wrapped in: never recorded.</summary>
	protected internal override bool CachesPicture => false;

	ISkiaVideoFrameSource? _source;
	SkiaVideoAspect _aspect;
	bool? _mirror;
	bool _showFrame = true;
	SKColorFilter? _colorFilter;
	ISkiaNativeView? _overlay;
	SkiaRoot? _subscribedRoot;
	Rect _videoRect;

	/// <summary>What to show. The node redraws whenever the source has a new frame.</summary>
	public ISkiaVideoFrameSource? Source
	{
		get => _source;
		set
		{
			if (ReferenceEquals(_source, value))
				return;
			if (_source is not null)
			{
				_source.FrameAvailable -= OnFrameAvailable;
				_source.ReadableChanged -= OnFrameAvailable;
			}
			DisposeOverlay();
			_source = value;
			if (_source is not null)
			{
				_source.FrameAvailable += OnFrameAvailable;
				_source.ReadableChanged += OnFrameAvailable;
			}
			Invalidate();
		}
	}

	public SkiaVideoAspect Aspect { get => _aspect; set => Set(ref _aspect, value); }

	/// <summary>Mirrors the picture horizontally; null follows <see cref="ISkiaVideoFrameSource.IsMirrored"/>.</summary>
	public bool? Mirror
	{
		get => _mirror;
		set
		{
			_mirror = value;
			Invalidate();
		}
	}

	/// <summary>False hides the picture (a camera's ShowPreview) while the source keeps running.</summary>
	public bool ShowFrame { get => _showFrame; set => Set(ref _showFrame, value); }

	/// <summary>Applied to the picture (camera colour effects).</summary>
	public SKColorFilter? ColorFilter { get => _colorFilter; set => SetRef(ref _colorFilter, value); }

	/// <summary>Draws over the picture, given the rectangle it landed in (draw effects, analysis overlays).</summary>
	public Action<SKCanvas, SKRect>? DrawOver { get; set; }

	/// <summary>Where the picture landed in the last frame, in local units (for mapping overlays and taps).</summary>
	public Rect VideoRect => _videoRect;

	void OnFrameAvailable(object? sender, EventArgs e) => Invalidate();

	protected override void OnAttached()
	{
		base.OnAttached();
		if (Root is { } root && !ReferenceEquals(root, _subscribedRoot))
		{
			if (_subscribedRoot is not null)
				_subscribedRoot.FrameRendered -= OnFrameRendered;
			_subscribedRoot = root;
			root.FrameRendered += OnFrameRendered;
		}
	}

	protected override void OnDetached()
	{
		if (_subscribedRoot is not null)
			_subscribedRoot.FrameRendered -= OnFrameRendered;
		_subscribedRoot = null;
		_overlay?.Place(Rect.Zero, Rect.Zero, false);
		base.OnDetached();
	}

	/// <summary>The rectangle a <paramref name="width"/> by <paramref name="height"/> picture takes in <paramref name="bounds"/>.</summary>
	public static SKRect Fit(SKRect bounds, float width, float height, SkiaVideoAspect aspect)
	{
		if (aspect == SkiaVideoAspect.Stretch || width <= 0 || height <= 0)
			return bounds;
		var sx = bounds.Width / width;
		var sy = bounds.Height / height;
		var s = aspect == SkiaVideoAspect.Fill ? Math.Max(sx, sy) : Math.Min(sx, sy);
		var w = width * s;
		var h = height * s;
		return SKRect.Create(bounds.MidX - w / 2, bounds.MidY - h / 2, w, h);
	}

	protected override void OnDraw(SKCanvas canvas)
	{
		_videoRect = Rect.Zero;
		if (_source is not { } source || Width <= 0 || Height <= 0)
			return;
		if (!source.IsReadable)
		{
			_overlay ??= source.CreateOverlay();
			return;
		}
		DisposeOverlay();
		if (!_showFrame)
			return;

		// The picture's size on screen in device pixels, so CPU imports are made at the size they're shown.
		var m = canvas.TotalMatrix;
		var scaleX = MathF.Sqrt(m.ScaleX * m.ScaleX + m.SkewY * m.SkewY);
		var scaleY = MathF.Sqrt(m.ScaleY * m.ScaleY + m.SkewX * m.SkewX);
		var target = new SKSizeI(Math.Max(1, (int)Math.Ceiling(Width * scaleX)), Math.Max(1, (int)Math.Ceiling(Height * scaleY)));
		var image = source.AcquireFrame(SkiaGpuFrame.Current, target);
		if (image is null)
			return;

		var rotation = ((source.Rotation % 360) + 360) % 360;
		var sideways = rotation is 90 or 270;
		var natural = source.FrameSize;
		// The source's natural size gives the aspect ratio (a CPU image may have been made at the node's size).
		float width = natural.Width > 0 ? natural.Width : image.Width;
		float height = natural.Height > 0 ? natural.Height : image.Height;
		var bounds = Bounds.ToSKRect();
		var dest = Fit(bounds, sideways ? height : width, sideways ? width : height, _aspect);
		var visible = SKRect.Intersect(dest, bounds);
		_videoRect = new Rect(visible.Left, visible.Top, visible.Width, visible.Height);

		var save = canvas.Save();
		canvas.ClipRect(bounds);
		canvas.Translate(dest.MidX, dest.MidY);
		if (_mirror ?? source.IsMirrored)
			canvas.Scale(-1, 1);
		if (rotation != 0)
			canvas.RotateDegrees(rotation);
		var drawSize = sideways ? new SKSize(dest.Height, dest.Width) : dest.Size;
		var drawRect = SKRect.Create(-drawSize.Width / 2, -drawSize.Height / 2, drawSize.Width, drawSize.Height);
		using (var paint = new SKPaint { ColorFilter = _colorFilter })
			canvas.DrawImage(image, SKRect.Create(0, 0, image.Width, image.Height), drawRect, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None), paint);
		canvas.RestoreToCount(save);

		DrawOver?.Invoke(canvas, dest);
	}

	// The overlay fallback follows the node after each frame, like SkiaNativeViewHost's platform views.
	void OnFrameRendered(object? sender, EventArgs e)
	{
		if (_overlay is null || Root is not { } root)
			return;
		var bounds = BoundsInRoot();
		var clip = bounds;
		var visible = IsVisible && Width > 0 && Height > 0 && _showFrame;
		for (var v = Parent; v is not null && v is not SkiaRoot; v = v.Parent)
		{
			visible &= v.IsVisible && v.Opacity > 0;
			if (v.ClipsToBounds)
				clip = clip.Intersect(v.BoundsInRoot());
		}
		visible &= clip.Width > 0 && clip.Height > 0 && !root.IsCovered(this);
		if (_overlay is ISkiaVideoOverlay video)
		{
			video.Aspect = _aspect;
			video.Mirror = _mirror ?? _source?.IsMirrored ?? false;
		}
		_overlay.Place(bounds, clip, visible);
	}

	void DisposeOverlay()
	{
		if (_overlay is null)
			return;
		_overlay.Place(Rect.Zero, Rect.Zero, false);
		_overlay.Dispose();
		_overlay = null;
	}
}

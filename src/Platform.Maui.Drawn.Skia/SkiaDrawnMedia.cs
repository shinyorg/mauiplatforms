using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Drawn.Media;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Controls;
using Microsoft.Maui.Platform.Skia.Handlers;
using Microsoft.Maui.Platform.Skia.Media;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Drawn.Skia;

/// <summary>A <see cref="DrawnVideoView"/> as a <see cref="SkiaDrawnVideoNode"/>.</summary>
public sealed class SkiaDrawnVideoHandler : SkiaViewHandler<DrawnVideoView, SkiaDrawnVideoNode>
{
	public static IPropertyMapper<DrawnVideoView, SkiaDrawnVideoHandler> Mapper =
		new PropertyMapper<DrawnVideoView, SkiaDrawnVideoHandler>(SkiaViewHandler.ViewMapper)
		{
			[nameof(DrawnVideoView.Source)] = static (h, v) => h.PlatformView.Source = (v.Source as SkiaDrawnVideoSource)?.Inner,
			[nameof(DrawnVideoView.Aspect)] = static (h, v) => h.PlatformView.Aspect = (SkiaVideoAspect)(int)v.Aspect,
			[nameof(DrawnVideoView.Mirror)] = static (h, v) => h.PlatformView.Mirror = v.Mirror,
			[nameof(DrawnVideoView.ShowFrame)] = static (h, v) => h.PlatformView.ShowFrame = v.ShowFrame,
			[nameof(DrawnVideoView.ColorMatrix)] = MapColorMatrix,
			[nameof(DrawnVideoView.Mask)] = static (h, v) => h.PlatformView.Invalidate(),
			[nameof(DrawnVideoView.MaskColor)] = static (h, v) => h.PlatformView.Invalidate(),
		};

	public static CommandMapper<DrawnVideoView, SkiaDrawnVideoHandler> CommandMapper =
		new(SkiaViewHandler.ViewCommandMapper)
		{
			[nameof(DrawnVideoView.InvalidateMask)] = static (h, _, _) => h.PlatformView.Invalidate(),
		};

	public SkiaDrawnVideoHandler() : base(Mapper, CommandMapper)
	{
	}

	static void MapColorMatrix(SkiaDrawnVideoHandler handler, DrawnVideoView view)
	{
		var old = handler.PlatformView.ColorFilter;
		handler.PlatformView.ColorFilter = view.ColorMatrix is { } matrix ? SKColorFilter.CreateColorMatrix(matrix) : null;
		old?.Dispose();
	}

	protected override SkiaDrawnVideoNode CreatePlatformView() => new();

	protected override void ConnectHandler(SkiaDrawnVideoNode platformView)
	{
		base.ConnectHandler(platformView);
		platformView.View = VirtualView;
	}

	protected override void DisconnectHandler(SkiaDrawnVideoNode platformView)
	{
		platformView.View = null;
		platformView.Source = null;
		platformView.ColorFilter?.Dispose();
		platformView.ColorFilter = null;
		base.DisconnectHandler(platformView);
	}

	// A video has no natural size: it takes what the layout offers.
	protected override Size MeasureNative(double widthConstraint, double heightConstraint)
		=> new(double.IsFinite(widthConstraint) ? widthConstraint : 320, double.IsFinite(heightConstraint) ? heightConstraint : 180);
}

/// <summary>A <see cref="SkiaVideoView"/> that can show its picture through a mask drawn with <see cref="ICanvas"/>.</summary>
public sealed class SkiaDrawnVideoNode : SkiaVideoView
{
	readonly SkiaGraphicsCanvas _graphics = new();

	internal DrawnVideoView? View { get; set; }

	protected override void OnDraw(SKCanvas canvas)
	{
		if (View is not { } view || view.Mask == DrawnVideoMask.None || Width <= 0 || Height <= 0)
		{
			base.OnDraw(canvas);
			return;
		}
		var bounds = Bounds.ToSKRect();
		if (view.Mask == DrawnVideoMask.KnockOut)
		{
			// The video, then a sheet over it with the mask knocked out.
			base.OnDraw(canvas);
			canvas.SaveLayer(bounds, null);
			using (var sheet = new SKPaint { Color = (view.MaskColor ?? Colors.Transparent).ToSK() })
				canvas.DrawRect(bounds, sheet);
			DrawMask(canvas, view, SKBlendMode.DstOut);
			canvas.Restore();
		}
		else
		{
			// The video seen only through the mask.
			canvas.SaveLayer(bounds, null);
			base.OnDraw(canvas);
			DrawMask(canvas, view, SKBlendMode.DstIn);
			canvas.Restore();
		}
	}

	void DrawMask(SKCanvas canvas, DrawnVideoView view, SKBlendMode blend)
	{
		using var paint = new SKPaint { BlendMode = blend };
		canvas.SaveLayer(paint);
		_graphics.Canvas = canvas;
		try
		{
			view.DrawMask?.Invoke(_graphics, new RectF(0, 0, (float)Width, (float)Height));
		}
		catch (Exception ex)
		{
			DrawnDiagnostics.Report($"{view}.DrawMask", ex);
		}
		finally
		{
			_graphics.Canvas = null;
		}
		canvas.Restore();
	}
}

/// <summary>The Skia backend's media platform as an <see cref="IDrawnMediaPlatform"/>.</summary>
sealed class SkiaDrawnMediaPlatform(ISkiaMediaPlatform inner) : IDrawnMediaPlatform
{
	SkiaDrawnCamera? _camera;

	public IDrawnMediaPlayer CreatePlayer() => new SkiaDrawnMediaPlayer(inner.CreatePlayer());

	public IDrawnCamera? Camera => inner.Camera is { } camera ? _camera ??= new SkiaDrawnCamera(camera) : null;

	public byte[]? ApplyColorMatrix(byte[] jpeg, float[] matrix, double quality)
	{
		using var bitmap = SKBitmap.Decode(jpeg);
		if (bitmap is null)
			return null;
		using var surface = SKSurface.Create(new SKImageInfo(bitmap.Width, bitmap.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
		if (surface is null)
			return null;
		using (var filter = SKColorFilter.CreateColorMatrix(matrix))
		using (var paint = new SKPaint { ColorFilter = filter })
			surface.Canvas.DrawBitmap(bitmap, 0, 0, SKSamplingOptions.Default, paint);
		using var image = surface.Snapshot();
		using var data = image.Encode(SKEncodedImageFormat.Jpeg, (int)Math.Round(Math.Clamp(quality, 0, 1) * 100));
		return data?.ToArray();
	}
}

/// <summary>A Skia frame source behind an <see cref="IDrawnVideoSource"/>.</summary>
sealed class SkiaDrawnVideoSource(ISkiaVideoFrameSource inner) : IDrawnVideoSource
{
	public ISkiaVideoFrameSource Inner => inner;

	public event EventHandler? FrameAvailable
	{
		add => inner.FrameAvailable += value;
		remove => inner.FrameAvailable -= value;
	}
}

sealed class SkiaDrawnMediaPlayer : IDrawnMediaPlayer
{
	readonly ISkiaMediaPlayer _inner;
	EventHandler<DrawnMediaEvent>? _event;

	public SkiaDrawnMediaPlayer(ISkiaMediaPlayer inner)
	{
		_inner = inner;
		Video = new SkiaDrawnVideoSource(inner.Video);
		inner.Event += OnEvent;
	}

	public IDrawnVideoSource Video { get; }

	public DrawnMediaFeatures Features => (DrawnMediaFeatures)(int)_inner.Features;

	public void Open(DrawnMediaSource? source)
		=> _inner.Open(source is null ? null : new SkiaMediaSource((SkiaMediaSourceKind)(int)source.Kind, source.Path, source.Bytes, source.MimeType));

	public void Play() => _inner.Play();

	public void Pause() => _inner.Pause();

	public void Stop() => _inner.Stop();

	public void Seek(TimeSpan position) => _inner.Seek(position);

	public double Volume { set => _inner.Volume = value; }

	public bool Muted { set => _inner.Muted = value; }

	public double Rate { set => _inner.Rate = value; }

	public bool Loop { set => _inner.Loop = value; }

	public bool KeepScreenOn { set => _inner.KeepScreenOn = value; }

	public TimeSpan Position => _inner.Position;

	public TimeSpan Duration => _inner.Duration;

	public double Buffered => _inner.Buffered;

	public (int Width, int Height) VideoSize => (_inner.VideoSize.Width, _inner.VideoSize.Height);

	public void SetNowPlaying(bool enabled, string? title, string? artist, string? album, string? artworkUrl)
		=> _inner.SetNowPlaying(enabled, title, artist, album, artworkUrl);

	public Task<bool> EnterPictureInPictureAsync() => _inner.EnterPictureInPictureAsync();

	public Task ExitPictureInPictureAsync() => _inner.ExitPictureInPictureAsync();

	public event EventHandler<DrawnMediaEvent>? Event
	{
		add => _event += value;
		remove => _event -= value;
	}

	void OnEvent(object? sender, SkiaMediaEvent e) => _event?.Invoke(this, new DrawnMediaEvent((DrawnMediaEventKind)(int)e.Kind, e.Value, e.Text));

	public void Dispose()
	{
		_inner.Event -= OnEvent;
		_inner.Dispose();
	}
}

sealed class SkiaDrawnCamera(ISkiaCamera inner) : IDrawnCamera
{
	public Task<bool> RequestPermissionAsync(bool microphone) => inner.RequestPermissionAsync(microphone);

	public async Task<IReadOnlyList<DrawnCameraDevice>> GetDevicesAsync()
	{
		var devices = await inner.GetDevicesAsync();
		return devices.Select(static d => new DrawnCameraDevice(d.Id, d.Name, (DrawnCameraFacing)(int)d.Facing, d.IsDefault)).ToList();
	}

	public async Task<IDrawnCameraSession> OpenAsync(DrawnCameraRequest request, CancellationToken cancellationToken = default)
	{
		var session = await inner.OpenAsync(new SkiaCameraRequest(request.DeviceId, (SkiaCameraFacing)(int)request.Facing, request.Audio), cancellationToken);
		return new SkiaDrawnCameraSession(session);
	}
}

sealed class SkiaDrawnCameraSession : IDrawnCameraSession
{
	readonly ISkiaCameraSession _inner;
	EventHandler<DrawnLumaFrame>? _luminance;
	EventHandler<string>? _failed;

	public SkiaDrawnCameraSession(ISkiaCameraSession inner)
	{
		_inner = inner;
		Video = new SkiaDrawnVideoSource(inner.Video);
		inner.LuminanceReady += OnLuminance;
		inner.Failed += OnFailed;
	}

	public IDrawnVideoSource Video { get; }

	public DrawnCameraFacing Facing => (DrawnCameraFacing)(int)_inner.Facing;

	public DrawnCameraControls Controls => new(_inner.Controls.MinZoom, _inner.Controls.MaxZoom, _inner.Controls.Torch);

	public Task SetZoomAsync(double zoom) => _inner.SetZoomAsync(zoom);

	public Task SetTorchAsync(bool on) => _inner.SetTorchAsync(on);

	public async Task<DrawnPhoto> CapturePhotoAsync(double jpegQuality)
	{
		var photo = await _inner.CapturePhotoAsync(jpegQuality);
		return new DrawnPhoto(photo.Data, photo.Width, photo.Height);
	}

	public Task StartRecordingAsync(bool audio) => _inner.StartRecordingAsync(audio);

	public async Task<DrawnRecording> StopRecordingAsync()
	{
		var recording = await _inner.StopRecordingAsync();
		return new DrawnRecording(recording.Data, recording.MimeType, recording.Duration);
	}

	public bool RequestLuminance(int maxSide) => _inner.RequestLuminance(maxSide);

	public event EventHandler<DrawnLumaFrame>? LuminanceReady
	{
		add => _luminance += value;
		remove => _luminance -= value;
	}

	public event EventHandler<string>? Failed
	{
		add => _failed += value;
		remove => _failed -= value;
	}

	void OnLuminance(object? sender, SkiaLumaFrame f)
		=> _luminance?.Invoke(this, new DrawnLumaFrame(f.Data, f.Width, f.Height, f.Rotation, f.Mirrored, f.Timestamp));

	void OnFailed(object? sender, string message) => _failed?.Invoke(this, message);

	public ValueTask DisposeAsync()
	{
		_inner.LuminanceReady -= OnLuminance;
		_inner.Failed -= OnFailed;
		return _inner.DisposeAsync();
	}
}

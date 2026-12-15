using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Drawn.Media;
using Microsoft.Maui.Platform.MauiGraphics;
using Microsoft.Maui.Platform.MauiGraphics.Controls;
using Microsoft.Maui.Platform.MauiGraphics.Handlers;
using Microsoft.Maui.Platform.MauiGraphics.Media;

namespace Microsoft.Maui.Platform.Drawn.Graphics;

/// <summary>A <see cref="DrawnVideoView"/> as a <see cref="MgDrawnVideoNode"/>.</summary>
public sealed class MgDrawnVideoHandler : MgViewHandler<DrawnVideoView, MgDrawnVideoNode>
{
	public static IPropertyMapper<DrawnVideoView, MgDrawnVideoHandler> Mapper =
		new PropertyMapper<DrawnVideoView, MgDrawnVideoHandler>(MgViewHandler.ViewMapper)
		{
			[nameof(DrawnVideoView.Source)] = static (h, v) => h.PlatformView.Source = (v.Source as MgDrawnVideoSource)?.Inner,
			[nameof(DrawnVideoView.Aspect)] = static (h, v) => h.PlatformView.Aspect = (MgVideoAspect)(int)v.Aspect,
			[nameof(DrawnVideoView.Mirror)] = static (h, v) => h.PlatformView.Mirror = v.Mirror,
			[nameof(DrawnVideoView.ShowFrame)] = static (h, v) => h.PlatformView.ShowFrame = v.ShowFrame,
			[nameof(DrawnVideoView.ColorMatrix)] = static (h, v) => h.PlatformView.ColorFilter = v.ColorMatrix is { } m ? RenderColorFilter.CreateColorMatrix(m) : null,
			[nameof(DrawnVideoView.Mask)] = static (h, v) => h.PlatformView.Invalidate(),
			[nameof(DrawnVideoView.MaskColor)] = static (h, v) => h.PlatformView.Invalidate(),
		};

	public static CommandMapper<DrawnVideoView, MgDrawnVideoHandler> CommandMapper =
		new(MgViewHandler.ViewCommandMapper)
		{
			[nameof(DrawnVideoView.InvalidateMask)] = static (h, _, _) => h.PlatformView.Invalidate(),
		};

	public MgDrawnVideoHandler() : base(Mapper, CommandMapper)
	{
	}

	protected override MgDrawnVideoNode CreatePlatformView() => new();

	protected override void ConnectHandler(MgDrawnVideoNode platformView)
	{
		base.ConnectHandler(platformView);
		platformView.View = VirtualView;
	}

	protected override void DisconnectHandler(MgDrawnVideoNode platformView)
	{
		platformView.View = null;
		platformView.Source = null;
		base.DisconnectHandler(platformView);
	}

	// A video has no natural size: it takes what the layout offers.
	protected override Size MeasureNative(double widthConstraint, double heightConstraint)
		=> new(double.IsFinite(widthConstraint) ? widthConstraint : 320, double.IsFinite(heightConstraint) ? heightConstraint : 180);
}

/// <summary>A <see cref="MgVideoView"/> that can show its picture through a mask drawn with <see cref="ICanvas"/>.</summary>
public sealed class MgDrawnVideoNode : MgVideoView
{
	readonly MgGraphicsCanvas _graphics = new();

	internal DrawnVideoView? View { get; set; }

	protected override void OnDraw(MgCanvas canvas)
	{
		if (View is not { } view || view.Mask == DrawnVideoMask.None || Width <= 0 || Height <= 0)
		{
			base.OnDraw(canvas);
			return;
		}
		var bounds = Bounds.ToRenderRect();
		if (view.Mask == DrawnVideoMask.KnockOut)
		{
			// The video, then a sheet over it with the mask knocked out.
			base.OnDraw(canvas);
			canvas.SaveLayer(bounds, null);
			canvas.DrawRect(bounds, new RenderPaint { Color = (view.MaskColor ?? Colors.Transparent).ToRender() });
			DrawMask(canvas, view, RenderBlendMode.DstOut);
			canvas.Restore();
		}
		else
		{
			// The video seen only through the mask.
			canvas.SaveLayer(bounds, null);
			base.OnDraw(canvas);
			DrawMask(canvas, view, RenderBlendMode.DstIn);
			canvas.Restore();
		}
	}

	void DrawMask(MgCanvas canvas, DrawnVideoView view, RenderBlendMode blend)
	{
		canvas.SaveLayer(new RenderPaint { BlendMode = blend });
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

/// <summary>The Maui.Graphics backend's media platform as an <see cref="IDrawnMediaPlatform"/>.</summary>
sealed class MgDrawnMediaPlatform(IMgMediaPlatform inner) : IDrawnMediaPlatform
{
	MgDrawnCamera? _camera;

	public IDrawnMediaPlayer CreatePlayer() => new MgDrawnMediaPlayer(inner.CreatePlayer());

	public IDrawnCamera? Camera => inner.Camera is { } camera ? _camera ??= new MgDrawnCamera(camera) : null;

	public byte[]? ApplyColorMatrix(byte[] jpeg, float[] matrix, double quality)
	{
		if (MgImaging.Codec is not { } codec || codec.Decode(jpeg, true, out _) is not { } bitmap)
			return null;
		var filtered = ColorFilters.Apply(bitmap, RenderColorFilter.CreateColorMatrix(matrix));
		return codec.Encode(filtered, RenderImageFormat.Jpeg, (int)Math.Round(Math.Clamp(quality, 0, 1) * 100));
	}
}

/// <summary>A Maui.Graphics frame source behind an <see cref="IDrawnVideoSource"/>.</summary>
sealed class MgDrawnVideoSource(IMgVideoFrameSource inner) : IDrawnVideoSource
{
	public IMgVideoFrameSource Inner => inner;

	public event EventHandler? FrameAvailable
	{
		add => inner.FrameAvailable += value;
		remove => inner.FrameAvailable -= value;
	}
}

sealed class MgDrawnMediaPlayer : IDrawnMediaPlayer
{
	readonly IMgMediaPlayer _inner;
	EventHandler<DrawnMediaEvent>? _event;

	public MgDrawnMediaPlayer(IMgMediaPlayer inner)
	{
		_inner = inner;
		Video = new MgDrawnVideoSource(inner.Video);
		inner.Event += OnEvent;
	}

	public IDrawnVideoSource Video { get; }

	public DrawnMediaFeatures Features => (DrawnMediaFeatures)(int)_inner.Features;

	public void Open(DrawnMediaSource? source)
		=> _inner.Open(source is null ? null : new MgMediaSource((MgMediaSourceKind)(int)source.Kind, source.Path, source.Bytes, source.MimeType));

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

	void OnEvent(object? sender, MgMediaEvent e) => _event?.Invoke(this, new DrawnMediaEvent((DrawnMediaEventKind)(int)e.Kind, e.Value, e.Text));

	public void Dispose()
	{
		_inner.Event -= OnEvent;
		_inner.Dispose();
	}
}

sealed class MgDrawnCamera(IMgCamera inner) : IDrawnCamera
{
	public Task<bool> RequestPermissionAsync(bool microphone) => inner.RequestPermissionAsync(microphone);

	public async Task<IReadOnlyList<DrawnCameraDevice>> GetDevicesAsync()
	{
		var devices = await inner.GetDevicesAsync();
		return devices.Select(static d => new DrawnCameraDevice(d.Id, d.Name, (DrawnCameraFacing)(int)d.Facing, d.IsDefault)).ToList();
	}

	public async Task<IDrawnCameraSession> OpenAsync(DrawnCameraRequest request, CancellationToken cancellationToken = default)
	{
		var session = await inner.OpenAsync(new MgCameraRequest(request.DeviceId, (MgCameraFacing)(int)request.Facing, request.Audio), cancellationToken);
		return new MgDrawnCameraSession(session);
	}
}

sealed class MgDrawnCameraSession : IDrawnCameraSession
{
	readonly IMgCameraSession _inner;
	EventHandler<DrawnLumaFrame>? _luminance;
	EventHandler<string>? _failed;

	public MgDrawnCameraSession(IMgCameraSession inner)
	{
		_inner = inner;
		Video = new MgDrawnVideoSource(inner.Video);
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

	void OnLuminance(object? sender, MgLumaFrame f)
		=> _luminance?.Invoke(this, new DrawnLumaFrame(f.Data, f.Width, f.Height, f.Rotation, f.Mirrored, f.Timestamp));

	void OnFailed(object? sender, string message) => _failed?.Invoke(this, message);

	public ValueTask DisposeAsync()
	{
		_inner.LuminanceReady -= OnLuminance;
		_inner.Failed -= OnFailed;
		return _inner.DisposeAsync();
	}
}

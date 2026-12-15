using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Drawn.Media;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Controls;
using Microsoft.Maui.Platform.Impeller.Handlers;
using Microsoft.Maui.Platform.Impeller.Media;

namespace Microsoft.Maui.Platform.Drawn.Impeller;

/// <summary>A <see cref="DrawnVideoView"/> as a <see cref="ImpellerDrawnVideoNode"/>.</summary>
public sealed class ImpellerDrawnVideoHandler : ImpellerViewHandler<DrawnVideoView, ImpellerDrawnVideoNode>
{
	public static IPropertyMapper<DrawnVideoView, ImpellerDrawnVideoHandler> Mapper =
		new PropertyMapper<DrawnVideoView, ImpellerDrawnVideoHandler>(ImpellerViewHandler.ViewMapper)
		{
			[nameof(DrawnVideoView.Source)] = static (h, v) => h.PlatformView.Source = (v.Source as ImpellerDrawnVideoSource)?.Inner,
			[nameof(DrawnVideoView.Aspect)] = static (h, v) => h.PlatformView.Aspect = (ImpellerVideoAspect)(int)v.Aspect,
			[nameof(DrawnVideoView.Mirror)] = static (h, v) => h.PlatformView.Mirror = v.Mirror,
			[nameof(DrawnVideoView.ShowFrame)] = static (h, v) => h.PlatformView.ShowFrame = v.ShowFrame,
			[nameof(DrawnVideoView.ColorMatrix)] = static (h, v) => h.PlatformView.ColorFilter = v.ColorMatrix is { } m ? RenderColorFilter.CreateColorMatrix(m) : null,
			[nameof(DrawnVideoView.Mask)] = static (h, v) => h.PlatformView.Invalidate(),
			[nameof(DrawnVideoView.MaskColor)] = static (h, v) => h.PlatformView.Invalidate(),
		};

	public static CommandMapper<DrawnVideoView, ImpellerDrawnVideoHandler> CommandMapper =
		new(ImpellerViewHandler.ViewCommandMapper)
		{
			[nameof(DrawnVideoView.InvalidateMask)] = static (h, _, _) => h.PlatformView.Invalidate(),
		};

	public ImpellerDrawnVideoHandler() : base(Mapper, CommandMapper)
	{
	}

	protected override ImpellerDrawnVideoNode CreatePlatformView() => new();

	protected override void ConnectHandler(ImpellerDrawnVideoNode platformView)
	{
		base.ConnectHandler(platformView);
		platformView.View = VirtualView;
	}

	protected override void DisconnectHandler(ImpellerDrawnVideoNode platformView)
	{
		platformView.View = null;
		platformView.Source = null;
		base.DisconnectHandler(platformView);
	}

	// A video has no natural size: it takes what the layout offers.
	protected override Size MeasureNative(double widthConstraint, double heightConstraint)
		=> new(double.IsFinite(widthConstraint) ? widthConstraint : 320, double.IsFinite(heightConstraint) ? heightConstraint : 180);
}

/// <summary>A <see cref="ImpellerVideoView"/> that can show its picture through a mask drawn with <see cref="ICanvas"/>.</summary>
public sealed class ImpellerDrawnVideoNode : ImpellerVideoView
{
	readonly ImpellerGraphicsCanvas _graphics = new();

	internal DrawnVideoView? View { get; set; }

	protected override void OnDraw(ImpellerCanvas canvas)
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

	void DrawMask(ImpellerCanvas canvas, DrawnVideoView view, RenderBlendMode blend)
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

/// <summary>The Impeller backend's media platform as an <see cref="IDrawnMediaPlatform"/>.</summary>
sealed class ImpellerDrawnMediaPlatform(IImpellerMediaPlatform inner) : IDrawnMediaPlatform
{
	ImpellerDrawnCamera? _camera;

	public IDrawnMediaPlayer CreatePlayer() => new ImpellerDrawnMediaPlayer(inner.CreatePlayer());

	public IDrawnCamera? Camera => inner.Camera is { } camera ? _camera ??= new ImpellerDrawnCamera(camera) : null;

	public byte[]? ApplyColorMatrix(byte[] jpeg, float[] matrix, double quality)
	{
		if (ImpellerImaging.Codec is not { } codec || codec.Decode(jpeg, true, out _) is not { } bitmap)
			return null;
		return codec.Encode(ApplyMatrix(bitmap, matrix), RenderImageFormat.Jpeg, (int)Math.Round(Math.Clamp(quality, 0, 1) * 100));
	}

	/// <summary>
	/// A copy of premultiplied RGBA pixels through a row-major 4×5 colour matrix on unpremultiplied 0..1 values (the
	/// preview's <see cref="RenderColorFilter.CreateColorMatrix"/>), so a captured photo matches what the preview showed.
	/// </summary>
	static RenderBitmap ApplyMatrix(RenderBitmap bitmap, float[] m)
	{
		var result = new RenderBitmap(bitmap.Width, bitmap.Height);
		var src = bitmap.Pixels;
		var dst = result.Pixels;
		Span<float> c = stackalloc float[4];
		Span<float> o = stackalloc float[4];
		for (var i = 0; i + 3 < src.Length; i += 4)
		{
			var a = src[i + 3] / 255f;
			c[3] = a;
			var unpremultiply = a > 0 ? 1f / (255f * a) : 0f;
			c[0] = src[i] * unpremultiply;
			c[1] = src[i + 1] * unpremultiply;
			c[2] = src[i + 2] * unpremultiply;
			for (var row = 0; row < 4; row++)
			{
				var r = row * 5;
				o[row] = Math.Clamp(m[r] * c[0] + m[r + 1] * c[1] + m[r + 2] * c[2] + m[r + 3] * c[3] + m[r + 4], 0, 1);
			}
			dst[i] = (byte)Math.Round(o[0] * o[3] * 255);
			dst[i + 1] = (byte)Math.Round(o[1] * o[3] * 255);
			dst[i + 2] = (byte)Math.Round(o[2] * o[3] * 255);
			dst[i + 3] = (byte)Math.Round(o[3] * 255);
		}
		return result;
	}
}

/// <summary>A Impeller frame source behind an <see cref="IDrawnVideoSource"/>.</summary>
sealed class ImpellerDrawnVideoSource(IImpellerVideoFrameSource inner) : IDrawnVideoSource
{
	public IImpellerVideoFrameSource Inner => inner;

	public event EventHandler? FrameAvailable
	{
		add => inner.FrameAvailable += value;
		remove => inner.FrameAvailable -= value;
	}
}

sealed class ImpellerDrawnMediaPlayer : IDrawnMediaPlayer
{
	readonly IImpellerMediaPlayer _inner;
	EventHandler<DrawnMediaEvent>? _event;

	public ImpellerDrawnMediaPlayer(IImpellerMediaPlayer inner)
	{
		_inner = inner;
		Video = new ImpellerDrawnVideoSource(inner.Video);
		inner.Event += OnEvent;
	}

	public IDrawnVideoSource Video { get; }

	public DrawnMediaFeatures Features => (DrawnMediaFeatures)(int)_inner.Features;

	public void Open(DrawnMediaSource? source)
		=> _inner.Open(source is null ? null : new ImpellerMediaSource((ImpellerMediaSourceKind)(int)source.Kind, source.Path, source.Bytes, source.MimeType));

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

	void OnEvent(object? sender, ImpellerMediaEvent e) => _event?.Invoke(this, new DrawnMediaEvent((DrawnMediaEventKind)(int)e.Kind, e.Value, e.Text));

	public void Dispose()
	{
		_inner.Event -= OnEvent;
		_inner.Dispose();
	}
}

sealed class ImpellerDrawnCamera(IImpellerCamera inner) : IDrawnCamera
{
	public Task<bool> RequestPermissionAsync(bool microphone) => inner.RequestPermissionAsync(microphone);

	public async Task<IReadOnlyList<DrawnCameraDevice>> GetDevicesAsync()
	{
		var devices = await inner.GetDevicesAsync();
		return devices.Select(static d => new DrawnCameraDevice(d.Id, d.Name, (DrawnCameraFacing)(int)d.Facing, d.IsDefault)).ToList();
	}

	public async Task<IDrawnCameraSession> OpenAsync(DrawnCameraRequest request, CancellationToken cancellationToken = default)
	{
		var session = await inner.OpenAsync(new ImpellerCameraRequest(request.DeviceId, (ImpellerCameraFacing)(int)request.Facing, request.Audio), cancellationToken);
		return new ImpellerDrawnCameraSession(session);
	}
}

sealed class ImpellerDrawnCameraSession : IDrawnCameraSession
{
	readonly IImpellerCameraSession _inner;
	EventHandler<DrawnLumaFrame>? _luminance;
	EventHandler<string>? _failed;

	public ImpellerDrawnCameraSession(IImpellerCameraSession inner)
	{
		_inner = inner;
		Video = new ImpellerDrawnVideoSource(inner.Video);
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

	void OnLuminance(object? sender, ImpellerLumaFrame f)
		=> _luminance?.Invoke(this, new DrawnLumaFrame(f.Data, f.Width, f.Height, f.Rotation, f.Mirrored, f.Timestamp));

	void OnFailed(object? sender, string message) => _failed?.Invoke(this, message);

	public ValueTask DisposeAsync()
	{
		_inner.LuminanceReady -= OnLuminance;
		_inner.Failed -= OnFailed;
		return _inner.DisposeAsync();
	}
}

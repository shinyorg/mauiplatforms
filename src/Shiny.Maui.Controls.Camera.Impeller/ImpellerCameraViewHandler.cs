using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Handlers;
using Microsoft.Maui.Platform.Impeller.Media;
using Shiny.Controls.Analysis;
using Shiny.Controls.Camera;

namespace Shiny.Maui.Controls.Camera.Impeller;

/// <summary>
/// <see cref="CameraView"/> on the Impeller backend: the host's camera (<see cref="IImpellerMediaPlatform.Camera"/>) previewed by
/// a <see cref="ImpellerVideoView"/>, so anything MAUI draws over the view (shutter, overlays, detection boxes) sits on top.
/// </summary>
/// <remarks>
/// Supported: camera selection (<see cref="CameraView.Facing"/> / <see cref="CameraView.CameraId"/>), start/stop through
/// <see cref="CameraView.IsActive"/>, zoom and torch where the camera exposes them, <see cref="CameraView.ScaleMode"/>,
/// <see cref="CameraView.ShowPreview"/>, mirroring of front cameras and webcams (preview only), colour effects and
/// the built-in colour filters (drawn as a Impeller colour matrix and baked into stills), capture effects, JPEG stills and
/// recordings, and frame analyzers (<see cref="CameraView.Analyzer"/>: the barcode analyzer and any other
/// <see cref="IFrameAnalyzer"/>) on luminance the host reads back. Not yet: flash, focus control, drawn and shader effects (see
/// docs/skia/media-camera-plan.md).
/// </remarks>
public class ImpellerCameraViewHandler : ImpellerViewHandler<CameraView, ImpellerVideoView>, ICameraViewController
{
	public static IPropertyMapper<CameraView, ImpellerCameraViewHandler> Mapper =
		new PropertyMapper<CameraView, ImpellerCameraViewHandler>(ImpellerViewHandler.ViewMapper)
		{
			[nameof(CameraView.Facing)] = MapCamera,
			[nameof(CameraView.CameraId)] = MapCamera,
			[nameof(CameraView.IsActive)] = MapIsActive,
			[nameof(CameraView.IsTorchOn)] = MapTorch,
			[nameof(CameraView.Zoom)] = MapZoom,
			[nameof(CameraView.ScaleMode)] = MapScaleMode,
			[nameof(CameraView.ShowPreview)] = MapShowPreview,
			[nameof(CameraView.Filter)] = MapEffects,
			[nameof(CameraView.Effects)] = MapEffects,
			[nameof(CameraView.Analyzer)] = MapAnalyzer,
			[nameof(CameraView.AnalysisResolution)] = MapAnalysisResolution,
		};

	public ImpellerCameraViewHandler() : base(Mapper)
	{
		_analysis = new ImpellerFrameAnalysisRunner(() => CurrentView);
	}

	readonly ImpellerFrameAnalysisRunner _analysis;

	IImpellerCameraSession? _session;
	Task? _starting;
	// Bumped by every start and stop, so a start that finishes after a newer request is discarded.
	int _generation;
	RenderColorFilter? _colorFilter;

	static IImpellerCamera? Camera => IPlatformApplication.Current?.Services.GetService<IImpellerMediaPlatform>()?.Camera;

	// The node, or null once disconnected (PlatformView throws then; a stop or a late start can run after disconnect).
	ImpellerVideoView? Node => ((IElementHandler)this).PlatformView as ImpellerVideoView;

	protected override ImpellerVideoView CreatePlatformView() => new() { Aspect = ImpellerVideoAspect.Fill, ClipsToBounds = true };

	protected override void ConnectHandler(ImpellerVideoView platformView)
	{
		base.ConnectHandler(platformView);
		_analysis.Connect();
	}

	protected override void DisconnectHandler(ImpellerVideoView platformView)
	{
		StopSession();
		_analysis.Disconnect();
		platformView.Source = null;
		platformView.ColorFilter = null;
		_colorFilter = null;
		base.DisconnectHandler(platformView);
	}

	// A camera preview has no natural size: it fills what the layout offers.
	protected override Size MeasureNative(double widthConstraint, double heightConstraint)
		=> new(double.IsFinite(widthConstraint) ? widthConstraint : 320, double.IsFinite(heightConstraint) ? heightConstraint : 240);

	// ---- ICameraViewController ------------------------------------------------

	public async Task<bool> RequestPermissionAsync(CancellationToken ct = default)
	{
		if (Camera is not { } camera)
			return false;
		try
		{
			return await camera.RequestPermissionAsync(false);
		}
		catch (Exception ex)
		{
			CurrentView?.OnCameraError(ex.Message, ex);
			return false;
		}
	}

	public async Task<IReadOnlyList<CameraInfo>> GetAvailableCamerasAsync(CancellationToken ct = default)
	{
		if (Camera is not { } camera)
			return [];
		var devices = await camera.GetDevicesAsync();
		return devices.Select(d => new CameraInfo(d.Id, d.Name, ToFacing(d.Facing), d.IsDefault)).ToList();
	}

	static CameraFacing ToFacing(ImpellerCameraFacing facing) => facing switch
	{
		ImpellerCameraFacing.Front => CameraFacing.Front,
		ImpellerCameraFacing.Back => CameraFacing.Back,
		_ => CameraFacing.External,
	};

	public Task StartAsync(CancellationToken ct = default)
	{
		if (_session is not null)
			return Task.CompletedTask;
		return _starting ??= StartCoreAsync();
	}

	async Task StartCoreAsync()
	{
		var generation = ++_generation;
		try
		{
			if (CurrentView is not { } view)
				return;
			if (Camera is not { } camera)
			{
				view.OnCameraError("This host has no camera (it registers no IImpellerMediaPlatform camera).", null);
				return;
			}
			var facing = view.Facing switch
			{
				CameraFacing.Front => ImpellerCameraFacing.Front,
				CameraFacing.Back => ImpellerCameraFacing.Back,
				_ => ImpellerCameraFacing.Unknown,
			};
			var session = await camera.OpenAsync(new ImpellerCameraRequest(string.IsNullOrEmpty(view.CameraId) ? null : view.CameraId, facing));
			if (generation != _generation || CurrentView is not { } current || Node is not { } node)
			{
				await session.DisposeAsync();
				return;
			}

			_session = session;
			session.Failed += OnSessionFailed;
			node.Source = session.Video;
			_analysis.SetSession(session);
			current.OnZoomRangeChanged(session.Controls.MinZoom, session.Controls.MaxZoom);
			MapZoom(this, current);
			MapTorch(this, current);
		}
		catch (Exception ex)
		{
			if (generation == _generation)
				CurrentView?.OnCameraError($"Failed to start camera: {ex.Message}", ex);
		}
		finally
		{
			if (generation == _generation)
				_starting = null;
		}
	}

	void OnSessionFailed(object? sender, string message) => CurrentView?.OnCameraError(message, null);

	public Task StopAsync(CancellationToken ct = default)
	{
		StopSession();
		return Task.CompletedTask;
	}

	void StopSession()
	{
		_generation++;
		_starting = null;
		var session = _session;
		_session = null;
		_analysis.SetSession(null);
		if (Node is { } node)
			node.Source = null;
		if (session is null)
			return;
		session.Failed -= OnSessionFailed;
		_ = session.DisposeAsync().AsTask();
	}

	async Task RestartAsync()
	{
		StopSession();
		await StartAsync();
	}

	public async Task<CameraPhoto> CapturePhotoAsync(CancellationToken ct = default)
	{
		if (_session is not { } session || CurrentView is not { } view)
			throw new InvalidOperationException("The camera is not started.");

		var quality = Math.Clamp(view.PhotoJpegQuality, 0.05, 1);
		var photo = await session.CapturePhotoAsync(quality);
		var bytes = photo.Data;
		// The preview's colour effects, baked into the still (never mirrored).
		if (ColorMatrix(view) is { } matrix)
			bytes = Bake(bytes, matrix, quality) ?? bytes;
		foreach (var effect in view.EffectChain.CaptureEffects.Where(e => e.IsEnabled))
			bytes = await effect.ApplyAsync(bytes, ct);
		return new CameraPhoto(bytes, photo.Width, photo.Height);
	}

	static byte[]? Bake(byte[] jpeg, float[] matrix, double quality)
	{
		if (ImpellerImaging.Codec is not { } codec || codec.Decode(jpeg, true, out _) is not { } bitmap)
			return null;
		return codec.Encode(ApplyMatrix(bitmap, matrix), RenderImageFormat.Jpeg, (int)Math.Round(quality * 100));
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

	VideoRecordingOptions? _recording;

	public async Task StartVideoRecordingAsync(VideoRecordingOptions options, CancellationToken ct = default)
	{
		if (_session is not { } session)
			throw new InvalidOperationException("The camera is not started.");
		_recording = options;
		await session.StartRecordingAsync(options.IncludeAudio);
	}

	/// <summary>
	/// Stops recording and writes the clip to the app's file system (in memory on WebAssembly). Recordings come
	/// straight off the camera: effects are applied to the preview and stills only.
	/// </summary>
	public async Task<CameraVideo> StopVideoRecordingAsync(CancellationToken ct = default)
	{
		if (_session is not { } session)
			throw new InvalidOperationException("The camera is not started.");
		var recording = await session.StopRecordingAsync();
		var extension = recording.MimeType.StartsWith("video/mp4", StringComparison.OrdinalIgnoreCase) ? ".mp4"
			: recording.MimeType.StartsWith("video/quicktime", StringComparison.OrdinalIgnoreCase) ? ".mov"
			: ".webm";
		var path = _recording?.FilePath;
		_recording = null;
		if (string.IsNullOrEmpty(path))
			path = Path.Combine(Path.GetTempPath(), $"shiny-video-{DateTime.UtcNow:yyyyMMdd-HHmmss}{extension}");
		var directory = Path.GetDirectoryName(path);
		if (!string.IsNullOrEmpty(directory))
			Directory.CreateDirectory(directory);
		await File.WriteAllBytesAsync(path, recording.Data, ct);
		return new CameraVideo(path, recording.Duration);
	}

	// ---- mappers ----------------------------------------------------------------

	public static void MapIsActive(ImpellerCameraViewHandler handler, CameraView view)
	{
		if (view.IsActive)
			_ = handler.StartAsync();
		else
			handler.StopSession();
	}

	/// <summary>The view's frame analyzer (barcodes, motion, ...), run on luminance the host reads back.</summary>
	public static void MapAnalyzer(ImpellerCameraViewHandler handler, CameraView view) => handler._analysis.SetAnalyzer(view.Analyzer);

	public static void MapAnalysisResolution(ImpellerCameraViewHandler handler, CameraView view) => handler._analysis.SetResolution(view.AnalysisResolution);

	public static void MapCamera(ImpellerCameraViewHandler handler, CameraView view)
	{
		if (handler._session is not null || handler._starting is not null)
			_ = handler.RestartAsync();
	}

	public static async void MapZoom(ImpellerCameraViewHandler handler, CameraView view)
	{
		if (handler._session is not { } session || session.Controls.MaxZoom <= session.Controls.MinZoom)
			return;
		try
		{
			await session.SetZoomAsync(Math.Clamp(view.Zoom, session.Controls.MinZoom, session.Controls.MaxZoom));
		}
		catch (Exception ex)
		{
			view.OnCameraError($"Zoom failed: {ex.Message}", ex);
		}
	}

	public static async void MapTorch(ImpellerCameraViewHandler handler, CameraView view)
	{
		if (handler._session is not { Controls.Torch: true } session)
			return;
		try
		{
			await session.SetTorchAsync(view.IsTorchOn);
		}
		catch (Exception ex)
		{
			view.OnCameraError($"Torch failed: {ex.Message}", ex);
		}
	}

	public static void MapScaleMode(ImpellerCameraViewHandler handler, CameraView view)
	{
		if (handler.PlatformView is { } node)
			node.Aspect = view.ScaleMode == PreviewScaleMode.AspectFit ? ImpellerVideoAspect.Fit : ImpellerVideoAspect.Fill;
	}

	// Hides the picture only; the camera (and any recording) keeps running.
	public static void MapShowPreview(ImpellerCameraViewHandler handler, CameraView view)
	{
		if (handler.PlatformView is { } node)
			node.ShowFrame = view.ShowPreview;
	}

	/// <summary>The enabled colour effects (the built-in colour filters among them), composed into one Impeller matrix.</summary>
	public static void MapEffects(ImpellerCameraViewHandler handler, CameraView view)
	{
		var matrix = ColorMatrix(view);
		var filter = matrix is null ? null : RenderColorFilter.CreateColorMatrix(matrix);
		if (handler.PlatformView is { } node)
			node.ColorFilter = filter;
		handler._colorFilter = filter;
	}

	static float[]? ColorMatrix(CameraView view)
	{
		var effects = view.EffectChain.Effects.Where(e => e.IsEnabled).OfType<IColorEffect>().Select(e => e.ColorMatrix).ToList();
		if (effects.Count == 0)
			return null;
		var combined = effects.Aggregate(ColorMatrix4x5.Identity, (all, next) => all.Then(next));
		// Shiny's matrices and Impeller's agree: row-major [r g b a offset], offsets in 0..1.
		return combined.IsIdentity ? null : combined.Values.ToArray();
	}
}

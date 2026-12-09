using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia.Handlers;
using Microsoft.Maui.Platform.Skia.Media;
using Shiny.Controls.Analysis;
using Shiny.Controls.Camera;
using SkiaSharp;

namespace Shiny.Maui.Controls.Camera.Skia;

/// <summary>
/// <see cref="CameraView"/> on the Skia backend: the host's camera (<see cref="ISkiaMediaPlatform.Camera"/>) previewed by
/// a <see cref="SkiaVideoView"/>, so anything MAUI draws over the view (shutter, overlays, detection boxes) sits on top.
/// </summary>
/// <remarks>
/// Supported: camera selection (<see cref="CameraView.Facing"/> / <see cref="CameraView.CameraId"/>), start/stop through
/// <see cref="CameraView.IsActive"/>, zoom and torch where the camera exposes them, <see cref="CameraView.ScaleMode"/>,
/// <see cref="CameraView.ShowPreview"/>, mirroring of front cameras and webcams (preview only), colour effects and
/// the built-in colour filters (drawn as a Skia colour matrix and baked into stills), capture effects, JPEG stills and
/// recordings, and frame analyzers (<see cref="CameraView.Analyzer"/>: the barcode analyzer and any other
/// <see cref="IFrameAnalyzer"/>) on luminance the host reads back. Not yet: flash, focus control, drawn and shader effects (see
/// docs/skia/media-camera-plan.md).
/// </remarks>
public class SkiaCameraViewHandler : SkiaViewHandler<CameraView, SkiaVideoView>, ICameraViewController
{
	public static IPropertyMapper<CameraView, SkiaCameraViewHandler> Mapper =
		new PropertyMapper<CameraView, SkiaCameraViewHandler>(SkiaViewHandler.ViewMapper)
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

	public SkiaCameraViewHandler() : base(Mapper)
	{
		_analysis = new SkiaFrameAnalysisRunner(() => CurrentView);
	}

	readonly SkiaFrameAnalysisRunner _analysis;

	ISkiaCameraSession? _session;
	Task? _starting;
	// Bumped by every start and stop, so a start that finishes after a newer request is discarded.
	int _generation;
	SKColorFilter? _colorFilter;

	static ISkiaCamera? Camera => IPlatformApplication.Current?.Services.GetService<ISkiaMediaPlatform>()?.Camera;

	// The node, or null once disconnected (PlatformView throws then; a stop or a late start can run after disconnect).
	SkiaVideoView? Node => ((IElementHandler)this).PlatformView as SkiaVideoView;

	protected override SkiaVideoView CreatePlatformView() => new() { Aspect = SkiaVideoAspect.Fill, ClipsToBounds = true };

	protected override void ConnectHandler(SkiaVideoView platformView)
	{
		base.ConnectHandler(platformView);
		_analysis.Connect();
	}

	protected override void DisconnectHandler(SkiaVideoView platformView)
	{
		StopSession();
		_analysis.Disconnect();
		platformView.Source = null;
		platformView.ColorFilter = null;
		_colorFilter?.Dispose();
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

	static CameraFacing ToFacing(SkiaCameraFacing facing) => facing switch
	{
		SkiaCameraFacing.Front => CameraFacing.Front,
		SkiaCameraFacing.Back => CameraFacing.Back,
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
				view.OnCameraError("This host has no camera (it registers no ISkiaMediaPlatform camera).", null);
				return;
			}
			var facing = view.Facing switch
			{
				CameraFacing.Front => SkiaCameraFacing.Front,
				CameraFacing.Back => SkiaCameraFacing.Back,
				_ => SkiaCameraFacing.Unknown,
			};
			var session = await camera.OpenAsync(new SkiaCameraRequest(string.IsNullOrEmpty(view.CameraId) ? null : view.CameraId, facing));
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
		using var data = image.Encode(SKEncodedImageFormat.Jpeg, (int)Math.Round(quality * 100));
		return data?.ToArray();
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

	public static void MapIsActive(SkiaCameraViewHandler handler, CameraView view)
	{
		if (view.IsActive)
			_ = handler.StartAsync();
		else
			handler.StopSession();
	}

	/// <summary>The view's frame analyzer (barcodes, motion, ...), run on luminance the host reads back.</summary>
	public static void MapAnalyzer(SkiaCameraViewHandler handler, CameraView view) => handler._analysis.SetAnalyzer(view.Analyzer);

	public static void MapAnalysisResolution(SkiaCameraViewHandler handler, CameraView view) => handler._analysis.SetResolution(view.AnalysisResolution);

	public static void MapCamera(SkiaCameraViewHandler handler, CameraView view)
	{
		if (handler._session is not null || handler._starting is not null)
			_ = handler.RestartAsync();
	}

	public static async void MapZoom(SkiaCameraViewHandler handler, CameraView view)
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

	public static async void MapTorch(SkiaCameraViewHandler handler, CameraView view)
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

	public static void MapScaleMode(SkiaCameraViewHandler handler, CameraView view)
	{
		if (handler.PlatformView is { } node)
			node.Aspect = view.ScaleMode == PreviewScaleMode.AspectFit ? SkiaVideoAspect.Fit : SkiaVideoAspect.Fill;
	}

	// Hides the picture only; the camera (and any recording) keeps running.
	public static void MapShowPreview(SkiaCameraViewHandler handler, CameraView view)
	{
		if (handler.PlatformView is { } node)
			node.ShowFrame = view.ShowPreview;
	}

	/// <summary>The enabled colour effects (the built-in colour filters among them), composed into one Skia matrix.</summary>
	public static void MapEffects(SkiaCameraViewHandler handler, CameraView view)
	{
		var matrix = ColorMatrix(view);
		var filter = matrix is null ? null : SKColorFilter.CreateColorMatrix(matrix);
		if (handler.PlatformView is { } node)
			node.ColorFilter = filter;
		handler._colorFilter?.Dispose();
		handler._colorFilter = filter;
	}

	static float[]? ColorMatrix(CameraView view)
	{
		var effects = view.EffectChain.Effects.Where(e => e.IsEnabled).OfType<IColorEffect>().Select(e => e.ColorMatrix).ToList();
		if (effects.Count == 0)
			return null;
		var combined = effects.Aggregate(ColorMatrix4x5.Identity, (all, next) => all.Then(next));
		// Shiny's matrices and Skia's agree: row-major [r g b a offset], offsets in 0..1.
		return combined.IsIdentity ? null : combined.Values.ToArray();
	}
}

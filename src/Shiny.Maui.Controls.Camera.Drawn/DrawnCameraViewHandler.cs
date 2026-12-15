using Microsoft.Maui;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Drawn;
using Microsoft.Maui.Platform.Drawn.Media;
using Shiny.Controls.Analysis;
using Shiny.Controls.Camera;

namespace Shiny.Maui.Controls.Camera.Drawn;

/// <summary>
/// <see cref="CameraView"/> on every drawn backend: the host's camera (<see cref="IDrawnMediaPlatform.Camera"/>)
/// previewed by a <see cref="DrawnVideoView"/>, so anything MAUI draws over the view (shutter, overlays, detection
/// boxes) sits on top. A <see cref="DrawnViewHandler{TView}"/>: CameraView finds its <see cref="ICameraViewController"/>
/// on its handler.
/// </summary>
/// <remarks>
/// Supported: camera selection (<see cref="CameraView.Facing"/> / <see cref="CameraView.CameraId"/>), start/stop through
/// <see cref="CameraView.IsActive"/>, zoom and torch where the camera exposes them, <see cref="CameraView.ScaleMode"/>,
/// <see cref="CameraView.ShowPreview"/>, mirroring of front cameras and webcams (preview only), colour effects and
/// the built-in colour filters (drawn as a colour matrix and baked into stills), capture effects, JPEG stills and
/// recordings, and frame analyzers (<see cref="CameraView.Analyzer"/>: the barcode analyzer and any other
/// <see cref="IFrameAnalyzer"/>) on luminance the host reads back. Not yet: flash, focus control, drawn and shader effects (see
/// docs/skia/media-camera-plan.md).
/// </remarks>
public class DrawnCameraViewHandler : DrawnViewHandler<CameraView>, ICameraViewController
{
	public static IPropertyMapper<CameraView, DrawnCameraViewHandler> Mapper =
		new PropertyMapper<CameraView, DrawnCameraViewHandler>(DrawnViewHandler.ViewMapper)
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

	public DrawnCameraViewHandler() : base(Mapper)
	{
		_analysis = new DrawnFrameAnalysisRunner(() => CurrentView);
	}

	readonly DrawnFrameAnalysisRunner _analysis;
	readonly DrawnVideoView _video = new() { Aspect = DrawnVideoAspect.Fill };

	IDrawnCameraSession? _session;
	Task? _starting;
	// Bumped by every start and stop, so a start that finishes after a newer request is discarded.
	int _generation;
	bool _connected;

	static IDrawnMediaPlatform? Media => DrawnPlatform.CurrentOrNull?.Media;

	static IDrawnCamera? Camera => Media?.Camera;

	// The preview, or null once disconnected (a stop or a late start can run after disconnect).
	DrawnVideoView? Node => _connected ? _video : null;

	protected override DrawnRenderer CreateRenderer() => new PreviewRenderer(_video);

	protected override void ConnectHandler(object platformView)
	{
		base.ConnectHandler(platformView);
		_connected = true;
		_analysis.Connect();
	}

	protected override void DisconnectHandler(object platformView)
	{
		StopSession();
		_analysis.Disconnect();
		_connected = false;
		_video.Source = null;
		_video.ColorMatrix = null;
		base.DisconnectHandler(platformView);
	}

	/// <summary>The preview: a video view filling the camera view, clipped to it. A camera preview has no natural size.</summary>
	sealed class PreviewRenderer(DrawnVideoView video) : DrawnRenderer
	{
		protected override void OnAttached()
		{
			base.OnAttached();
			SetContent(video);
		}

		protected override void OnDetached()
		{
			SetContent(null);
			base.OnDetached();
		}

		public override Size Measure(double widthConstraint, double heightConstraint)
			=> new(double.IsFinite(widthConstraint) ? widthConstraint : 320, double.IsFinite(heightConstraint) ? heightConstraint : 240);

		public override void Arrange(Rect bounds)
		{
			IView content = video;
			content.Measure(bounds.Width, bounds.Height);
			content.Arrange(bounds);
		}
	}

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

	static CameraFacing ToFacing(DrawnCameraFacing facing) => facing switch
	{
		DrawnCameraFacing.Front => CameraFacing.Front,
		DrawnCameraFacing.Back => CameraFacing.Back,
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
				view.OnCameraError("This host has no camera (its drawn backend has no media platform with a camera).", null);
				return;
			}
			var facing = view.Facing switch
			{
				CameraFacing.Front => DrawnCameraFacing.Front,
				CameraFacing.Back => DrawnCameraFacing.Back,
				_ => DrawnCameraFacing.Unknown,
			};
			var session = await camera.OpenAsync(new DrawnCameraRequest(string.IsNullOrEmpty(view.CameraId) ? null : view.CameraId, facing));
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
			bytes = Media?.ApplyColorMatrix(bytes, matrix, quality) ?? bytes;
		foreach (var effect in view.EffectChain.CaptureEffects.Where(e => e.IsEnabled))
			bytes = await effect.ApplyAsync(bytes, ct);
		return new CameraPhoto(bytes, photo.Width, photo.Height);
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

	public static void MapIsActive(DrawnCameraViewHandler handler, CameraView view)
	{
		if (view.IsActive)
			_ = handler.StartAsync();
		else
			handler.StopSession();
	}

	/// <summary>The view's frame analyzer (barcodes, motion, ...), run on luminance the host reads back.</summary>
	public static void MapAnalyzer(DrawnCameraViewHandler handler, CameraView view) => handler._analysis.SetAnalyzer(view.Analyzer);

	public static void MapAnalysisResolution(DrawnCameraViewHandler handler, CameraView view) => handler._analysis.SetResolution(view.AnalysisResolution);

	public static void MapCamera(DrawnCameraViewHandler handler, CameraView view)
	{
		if (handler._session is not null || handler._starting is not null)
			_ = handler.RestartAsync();
	}

	public static async void MapZoom(DrawnCameraViewHandler handler, CameraView view)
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

	public static async void MapTorch(DrawnCameraViewHandler handler, CameraView view)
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

	public static void MapScaleMode(DrawnCameraViewHandler handler, CameraView view)
		=> handler._video.Aspect = view.ScaleMode == PreviewScaleMode.AspectFit ? DrawnVideoAspect.Fit : DrawnVideoAspect.Fill;

	// Hides the picture only; the camera (and any recording) keeps running.
	public static void MapShowPreview(DrawnCameraViewHandler handler, CameraView view) => handler._video.ShowFrame = view.ShowPreview;

	/// <summary>The enabled colour effects (the built-in colour filters among them), composed into one colour matrix.</summary>
	public static void MapEffects(DrawnCameraViewHandler handler, CameraView view) => handler._video.ColorMatrix = ColorMatrix(view);

	static float[]? ColorMatrix(CameraView view)
	{
		var effects = view.EffectChain.Effects.Where(e => e.IsEnabled).OfType<IColorEffect>().Select(e => e.ColorMatrix).ToList();
		if (effects.Count == 0)
			return null;
		var combined = effects.Aggregate(ColorMatrix4x5.Identity, (all, next) => all.Then(next));
		// Shiny's matrices and DrawnVideoView's agree: row-major [r g b a offset], offsets in 0..1.
		return combined.IsIdentity ? null : combined.Values.ToArray();
	}
}

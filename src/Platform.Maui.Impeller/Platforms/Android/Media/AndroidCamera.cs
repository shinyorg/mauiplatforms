using System.Diagnostics;
using Android.Content;
using Android.Graphics;
using Android.Hardware.Camera2;
using Android.Hardware.Camera2.Params;
using Android.Media;
using Android.OS;
using Android.Views;
using Microsoft.Maui.ApplicationModel;
using AndroidSize = Android.Util.Size;
using Rect = Android.Graphics.Rect;
using Image = Android.Media.Image;
using Exception = System.Exception;
using Math = System.Math;

namespace Microsoft.Maui.Platform.Impeller.Android.Media;

using Microsoft.Maui.Platform.Impeller.Media;

/// <summary>
/// The Android host's cameras on Camera2 (platform APIs only, like <see cref="AndroidMediaPlayer"/>: no CameraX). The
/// app's manifest must declare <c>android.permission.CAMERA</c> (and <c>RECORD_AUDIO</c> for recordings with sound).
/// </summary>
public sealed class AndroidCamera : IImpellerCamera
{
	readonly Context _context;

	public AndroidCamera(Context context) => _context = context;

	CameraManager Manager => (CameraManager)_context.GetSystemService(Context.CameraService)!;

	public async Task<bool> RequestPermissionAsync(bool microphone)
	{
		var granted = await RequestAsync(new Permissions.Camera());
		if (granted && microphone)
			await RequestAsync(new Permissions.Microphone());
		return granted;
	}

	internal static async Task<bool> RequestAsync(Permissions.BasePlatformPermission permission)
	{
		var status = await MainThread.InvokeOnMainThreadAsync(permission.CheckStatusAsync);
		if (status == PermissionStatus.Granted)
			return true;
		status = await MainThread.InvokeOnMainThreadAsync(permission.RequestAsync);
		return status == PermissionStatus.Granted;
	}

	public Task<IReadOnlyList<ImpellerCameraDevice>> GetDevicesAsync()
	{
		var manager = Manager;
		var ids = manager.GetCameraIdList();
		IReadOnlyList<ImpellerCameraDevice> devices = ids
			.Select((id, index) => Describe(manager, id, index == 0))
			.ToList();
		return Task.FromResult(devices);
	}

	static ImpellerCameraDevice Describe(CameraManager manager, string id, bool isDefault)
	{
		var facing = FacingOf(manager.GetCameraCharacteristics(id));
		var name = facing switch
		{
			ImpellerCameraFacing.Front => $"Front camera ({id})",
			ImpellerCameraFacing.Back => $"Back camera ({id})",
			_ => $"External camera ({id})",
		};
		return new ImpellerCameraDevice(id, name, facing, isDefault);
	}

	internal static ImpellerCameraFacing FacingOf(CameraCharacteristics characteristics)
		=> (characteristics.Get(CameraCharacteristics.LensFacing!) as Java.Lang.Integer)?.IntValue() switch
		{
			(int)LensFacing.Front => ImpellerCameraFacing.Front,
			(int)LensFacing.Back => ImpellerCameraFacing.Back,
			(int)LensFacing.External => ImpellerCameraFacing.External,
			_ => ImpellerCameraFacing.Unknown,
		};

	public async Task<IImpellerCameraSession> OpenAsync(ImpellerCameraRequest request, CancellationToken cancellationToken = default)
	{
		var granted = await RequestAsync(new Permissions.Camera());
		if (!granted)
			throw new UnauthorizedAccessException("Camera access was denied (Settings > Apps > Permissions > Camera).");
		await MainThread.InvokeOnMainThreadAsync(() => { });

		var manager = Manager;
		var id = Pick(manager, request) ?? throw new InvalidOperationException("No camera is available.");
		var session = new AndroidCameraSession(_context, manager, id);
		try
		{
			await session.OpenAsync();
			cancellationToken.ThrowIfCancellationRequested();
		}
		catch
		{
			await session.DisposeAsync();
			throw;
		}
		return session;
	}

	static string? Pick(CameraManager manager, ImpellerCameraRequest request)
	{
		var ids = manager.GetCameraIdList();
		if (!string.IsNullOrEmpty(request.DeviceId) && ids.Contains(request.DeviceId))
			return request.DeviceId;
		var wanted = request.Facing is ImpellerCameraFacing.Unknown ? ImpellerCameraFacing.Back : request.Facing;
		return ids.FirstOrDefault(id => FacingOf(manager.GetCameraCharacteristics(id)) == wanted) ?? ids.FirstOrDefault();
	}
}

/// <summary>
/// An open Camera2 device. Its capture session feeds the preview (the <see cref="AndroidVideoSource"/>'s SurfaceTexture,
/// so frames reach the scene as a GL external texture like video), a JPEG <see cref="ImageReader"/> for stills, a
/// YUV_420_888 reader for frame analysis while one is wanted, and a <see cref="MediaRecorder"/> surface while recording
/// (the session is rebuilt when the set of outputs changes). Device and session callbacks arrive on the main looper; the
/// readers' on a background thread.
/// </summary>
internal sealed class AndroidCameraSession : IImpellerCameraSession
{
	// Preview and recordings at most this size (in sensor orientation); the analysis reader picks its own size.
	const int MaxPreviewArea = 1920 * 1080;

	readonly Context _context;
	readonly CameraManager _manager;
	readonly string _id;
	readonly CameraCharacteristics _characteristics;
	readonly Handler _main = new(Looper.MainLooper!);
	readonly HandlerThread _thread = new("maui-impeller-camera");
	readonly Handler _background;
	readonly AndroidVideoSource _video;
	readonly AndroidSize _previewSize;
	readonly int _sensorOrientation;
	readonly bool _hasAutoFocus;
	readonly bool _useZoomRatio;
	readonly Rect? _activeArray;
	readonly Stopwatch _clock = Stopwatch.StartNew();
	CameraDevice? _device;
	CameraCaptureSession? _session;
	Surface? _previewSurface;
	ImageReader? _jpegReader;
	ImageReader? _lumaReader;
	AndroidSize? _lumaSize;
	ImageListener? _jpegListener;
	ImageListener? _lumaListener;
	MediaRecorder? _recorder;
	Surface? _recorderSurface;
	string? _recordingPath;
	Stopwatch? _recordingClock;
	TaskCompletionSource<bool> _configured = new(TaskCreationOptions.RunContinuationsAsynchronously);
	TaskCompletionSource<byte[]>? _pendingJpeg;
	int _configureGeneration;
	double _zoom = 1;
	bool _torch;
	volatile int _lumaWanted;
	volatile int _displayDegrees;
	byte[]? _lumaScratch;
	bool _disposed;

	public AndroidCameraSession(Context context, CameraManager manager, string id)
	{
		_context = context;
		_manager = manager;
		_id = id;
		_characteristics = manager.GetCameraCharacteristics(id);
		_thread.Start();
		_background = new Handler(_thread.Looper!);
		Facing = AndroidCamera.FacingOf(_characteristics);
		_sensorOrientation = (_characteristics.Get(CameraCharacteristics.SensorOrientation!) as Java.Lang.Integer)?.IntValue() ?? 90;
		var minFocus = (_characteristics.Get(CameraCharacteristics.LensInfoMinimumFocusDistance!) as Java.Lang.Float)?.FloatValue() ?? 0;
		_hasAutoFocus = minFocus > 0;
		var torch = (_characteristics.Get(CameraCharacteristics.FlashInfoAvailable!) as Java.Lang.Boolean)?.BooleanValue() ?? false;

		var map = _characteristics.Get(CameraCharacteristics.ScalerStreamConfigurationMap!) as StreamConfigurationMap
			?? throw new InvalidOperationException("The camera reports no output sizes.");
		_previewSize = PickPreviewSize(map.GetOutputSizes((int)ImageFormatType.Private) ?? []);

		double minZoom = 1, maxZoom = 1;
		if (OperatingSystem.IsAndroidVersionAtLeast(30) && _characteristics.Get(CameraCharacteristics.ControlZoomRatioRange!) is global::Android.Util.Range range
			&& range.Lower is Java.Lang.Float lower && range.Upper is Java.Lang.Float upper)
		{
			_useZoomRatio = true;
			minZoom = lower.FloatValue();
			maxZoom = upper.FloatValue();
		}
		else
		{
			maxZoom = (_characteristics.Get(CameraCharacteristics.ScalerAvailableMaxDigitalZoom!) as Java.Lang.Float)?.FloatValue() ?? 1;
			_activeArray = _characteristics.Get(CameraCharacteristics.SensorInfoActiveArraySize!) as Rect;
		}
		_zoom = Math.Clamp(1, minZoom, maxZoom);
		Controls = new ImpellerCameraControls(minZoom, Math.Min(maxZoom, 10), torch);

		_video = new AndroidVideoSource(OnPreviewSurface)
		{
			// Front cameras preview like a mirror (stills and recordings never are).
			Mirrored = Facing == ImpellerCameraFacing.Front,
		};
		_video.SetFrameSize(new RenderSizeI(_previewSize.Width, _previewSize.Height));
		_video.FrameAvailable += OnPreviewFrame;
		UpdateDisplayRotation();
	}

	public IImpellerVideoFrameSource Video => _video;

	public ImpellerCameraFacing Facing { get; }

	public ImpellerCameraControls Controls { get; }

	public event EventHandler<string>? Failed;

	public event EventHandler<ImpellerLumaFrame>? LuminanceReady;

	// The largest size up to 1080p, preferring 16:9.
	static AndroidSize PickPreviewSize(AndroidSize[] sizes)
	{
		var fitting = sizes.Where(s => s.Width * s.Height <= MaxPreviewArea).ToList();
		if (fitting.Count == 0)
			return sizes.OrderBy(s => s.Width * s.Height).FirstOrDefault() ?? new AndroidSize(1280, 720);
		var wide = fitting.Where(s => Math.Abs(s.Width * 9 - s.Height * 16) < s.Height).ToList();
		return (wide.Count > 0 ? wide : fitting).OrderByDescending(s => s.Width * s.Height).First();
	}

	internal async Task OpenAsync()
	{
		var opened = new TaskCompletionSource<CameraDevice>(TaskCreationOptions.RunContinuationsAsynchronously);
		_manager.OpenCamera(_id, new DeviceCallback(this, opened), _main);
		_device = await opened.Task;

		var map = (StreamConfigurationMap)_characteristics.Get(CameraCharacteristics.ScalerStreamConfigurationMap!)!;
		var jpeg = (map.GetOutputSizes((int)ImageFormatType.Jpeg) ?? []).OrderByDescending(s => s.Width * s.Height).FirstOrDefault() ?? _previewSize;
		_jpegReader = ImageReader.NewInstance(jpeg.Width, jpeg.Height, ImageFormatType.Jpeg, 2);
		_jpegListener = new ImageListener(OnJpeg);
		_jpegReader.SetOnImageAvailableListener(_jpegListener, _background);
		// The session starts once the preview has its surface (the first time the scene draws the camera).
		if (_previewSurface is not null)
			Configure();
	}

	// ---- display rotation and orientation --------------------------------------------

	void UpdateDisplayRotation()
	{
		var display = OperatingSystem.IsAndroidVersionAtLeast(30)
			? Microsoft.Maui.ApplicationModel.Platform.CurrentActivity?.Display
#pragma warning disable CA1422 // DefaultDisplay is deprecated on API 30 (the branch above covers it).
			: Microsoft.Maui.ApplicationModel.Platform.CurrentActivity?.WindowManager?.DefaultDisplay;
#pragma warning restore CA1422
		var degrees = display?.Rotation switch
		{
			SurfaceOrientation.Rotation90 => 90,
			SurfaceOrientation.Rotation180 => 180,
			SurfaceOrientation.Rotation270 => 270,
			_ => 0,
		};
		_displayDegrees = degrees;
		// The SurfaceTexture's transform turns the picture upright for the device's natural orientation; when the
		// interface rotates with the device the picture turns back by as much.
		_video.ExtraRotation = -degrees;
	}

	/// <summary>The clockwise turn that makes a buffer in sensor orientation upright on the screen as it is now.</summary>
	int UprightRotation()
	{
		var display = _displayDegrees;
		return Facing == ImpellerCameraFacing.Front
			? (_sensorOrientation + display) % 360
			: (_sensorOrientation - display + 360) % 360;
	}

	void OnPreviewFrame(object? sender, EventArgs e) => UpdateDisplayRotation();

	// ---- session ----------------------------------------------------------------------

	void OnPreviewSurface(Surface? surface)
	{
		_previewSurface = surface;
		if (surface is null)
		{
			CloseSession();
			return;
		}
		if (_device is not null)
			Configure();
	}

	void CloseSession()
	{
		_configureGeneration++;
		var session = _session;
		_session = null;
		try
		{
			session?.Close();
		}
		catch (Java.Lang.Exception)
		{
			// The device went away meanwhile.
		}
	}

	/// <summary>(Re)builds the capture session with the outputs wanted now. Main thread.</summary>
	void Configure()
	{
		if (_disposed || _device is not { } device || _previewSurface is not { } preview)
			return;
		CloseSession();
		var generation = _configureGeneration;
		if (_configured.Task.IsCompleted)
			_configured = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var surfaces = new List<Surface> { preview };
		if (_recorderSurface is { } recorder)
			surfaces.Add(recorder);
		else if (_jpegReader?.Surface is { } jpeg)
			surfaces.Add(jpeg);
		if (_lumaReader?.Surface is { } luma)
			surfaces.Add(luma);
		try
		{
#pragma warning disable CA1422 // createCaptureSession(List) is deprecated on API 30 in favour of SessionConfiguration; it still works and covers API 26.
			device.CreateCaptureSession(surfaces, new SessionCallback(this, generation), _main);
#pragma warning restore CA1422
		}
		catch (Exception ex)
		{
			Fail($"The camera session could not be created: {ex.Message}");
		}
	}

	void OnConfigured(CameraCaptureSession session, int generation)
	{
		if (generation != _configureGeneration || _disposed)
		{
			session.Close();
			return;
		}
		_session = session;
		Repeat();
		_configured.TrySetResult(true);
	}

	void OnConfigureFailed(int generation)
	{
		if (generation != _configureGeneration || _disposed)
			return;
		_configured.TrySetException(new InvalidOperationException("The camera rejected its outputs."));
		Fail("The camera session could not be configured.");
	}

	/// <summary>The repeating request: preview (+ recorder, + analysis) with the current focus, zoom and torch.</summary>
	void Repeat()
	{
		if (_session is not { } session || _device is not { } device || _previewSurface is not { } preview)
			return;
		try
		{
			var builder = device.CreateCaptureRequest(_recorderSurface is null ? CameraTemplate.Preview : CameraTemplate.Record);
			builder.AddTarget(preview);
			if (_recorderSurface is { } recorder)
				builder.AddTarget(recorder);
			if (_lumaReader?.Surface is { } luma)
				builder.AddTarget(luma);
			Apply(builder, _recorderSurface is null ? ControlAFMode.ContinuousPicture : ControlAFMode.ContinuousVideo);
			session.SetRepeatingRequest(builder.Build(), null, _main);
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"[maui-impeller] camera request failed: {ex.Message}");
		}
	}

	void Apply(CaptureRequest.Builder builder, ControlAFMode focus)
	{
		if (_hasAutoFocus)
			builder.Set(CaptureRequest.ControlAfMode!, Java.Lang.Integer.ValueOf((int)focus));
		builder.Set(CaptureRequest.ControlAeMode!, Java.Lang.Integer.ValueOf((int)ControlAEMode.On));
		builder.Set(CaptureRequest.FlashMode!, Java.Lang.Integer.ValueOf((int)(_torch ? FlashMode.Torch : FlashMode.Off)));
		if (_useZoomRatio)
		{
			if (OperatingSystem.IsAndroidVersionAtLeast(30))
				builder.Set(CaptureRequest.ControlZoomRatio!, Java.Lang.Float.ValueOf((float)_zoom));
		}
		else if (_activeArray is { } active && _zoom > 1)
		{
			var w = (int)(active.Width() / _zoom);
			var h = (int)(active.Height() / _zoom);
			var x = active.Left + (active.Width() - w) / 2;
			var y = active.Top + (active.Height() - h) / 2;
			builder.Set(CaptureRequest.ScalerCropRegion!, new Rect(x, y, x + w, y + h));
		}
	}

	void Fail(string message)
	{
		if (_disposed)
			return;
		Failed?.Invoke(this, message);
	}

	// ---- controls -------------------------------------------------------------------

	public Task SetZoomAsync(double zoom)
	{
		_zoom = Math.Clamp(zoom, Controls.MinZoom, Controls.MaxZoom);
		Repeat();
		return Task.CompletedTask;
	}

	public Task SetTorchAsync(bool on)
	{
		_torch = on && Controls.Torch;
		Repeat();
		return Task.CompletedTask;
	}

	// ---- frame analysis -----------------------------------------------------------------

	/// <summary>
	/// The analysis reader (YUV_420_888 at about <paramref name="maxSide"/>, the preview's aspect) is added to the session
	/// the first time, or when the size changes; its next image's Y plane is copied (block-averaged down when needed).
	/// </summary>
	public bool RequestLuminance(int maxSide)
	{
		maxSide = Math.Max(160, maxSide);
		_lumaWanted = maxSide;
		_main.Post(() => EnsureLumaReader(maxSide));
		return true;
	}

	void EnsureLumaReader(int maxSide)
	{
		if (_disposed)
			return;
		var map = (StreamConfigurationMap?)_characteristics.Get(CameraCharacteristics.ScalerStreamConfigurationMap!);
		var sizes = map?.GetOutputSizes((int)ImageFormatType.Yuv420888) ?? [];
		var aspect = _previewSize.Width / (double)_previewSize.Height;
		var sameAspect = sizes.Where(s => Math.Abs(s.Width / (double)s.Height - aspect) < 0.02).ToList();
		var candidates = sameAspect.Count > 0 ? sameAspect : sizes.ToList();
		var size = candidates.Where(s => Math.Max(s.Width, s.Height) <= maxSide).OrderByDescending(s => s.Width * s.Height).FirstOrDefault()
			?? candidates.OrderBy(s => s.Width * s.Height).FirstOrDefault();
		if (size is null)
			return;
		if (_lumaReader is not null && _lumaSize is { } current && current.Width == size.Width && current.Height == size.Height)
			return;
		var old = _lumaReader;
		_lumaSize = size;
		_lumaListener ??= new ImageListener(OnLumaImage);
		_lumaReader = ImageReader.NewInstance(size.Width, size.Height, ImageFormatType.Yuv420888, 2);
		_lumaReader.SetOnImageAvailableListener(_lumaListener, _background);
		Configure();
		old?.SetOnImageAvailableListener(null, null);
		old?.Close();
	}

	// Background thread: every analysis image is taken (the reader holds two); a wanted one is turned into luminance.
	void OnLumaImage(ImageReader reader)
	{
		Image? image = null;
		try
		{
			image = reader.AcquireLatestImage();
			if (image is null)
				return;
			var maxSide = _lumaWanted;
			if (maxSide <= 0)
				return;
			_lumaWanted = 0;
			var plane = image.GetPlanes()![0];
			var width = image.Width;
			var height = image.Height;
			var buffer = plane.Buffer!;
			var length = buffer.Remaining();
			if (_lumaScratch is null || _lumaScratch.Length < length)
				_lumaScratch = new byte[length];
			var address = buffer.GetDirectBufferAddress();
			if (address != IntPtr.Zero)
				System.Runtime.InteropServices.Marshal.Copy(address + buffer.Position(), _lumaScratch, 0, length);
			else
				buffer.Get(_lumaScratch, 0, length);
			var step = ImpellerCameraFrames.Step(width, height, maxSide);
			var luma = ImpellerCameraFrames.DownscalePlane(_lumaScratch.AsSpan(0, length), width, height, plane.RowStride, plane.PixelStride, step, out var w, out var h);
			LuminanceReady?.Invoke(this, new ImpellerLumaFrame(luma, w, h, UprightRotation(), Facing == ImpellerCameraFacing.Front, _clock.Elapsed));
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"[maui-impeller] camera analysis frame failed: {ex.Message}");
		}
		finally
		{
			image?.Close();
		}
	}

	// ---- stills -------------------------------------------------------------------

	public async Task<ImpellerPhoto> CapturePhotoAsync(double jpegQuality)
	{
		if (_recorderSurface is not null)
			throw new InvalidOperationException("Photos can't be taken while recording on this camera.");
		await _configured.Task;
		if (_session is not { } session || _device is not { } device || _jpegReader?.Surface is not { } jpeg)
			throw new InvalidOperationException("The camera is not running.");
		var quality = Math.Clamp(jpegQuality, 0.05, 1);
		var done = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
		_pendingJpeg?.TrySetCanceled();
		_pendingJpeg = done;
		var builder = device.CreateCaptureRequest(CameraTemplate.StillCapture);
		builder.AddTarget(jpeg);
		Apply(builder, ControlAFMode.ContinuousPicture);
		builder.Set(CaptureRequest.JpegQuality!, Java.Lang.Byte.ValueOf((sbyte)Math.Round(quality * 100)));
		// Pixels stay in sensor orientation here (no JPEG_ORIENTATION: devices differ in whether they rotate or tag);
		// they're turned upright below.
		var rotation = UprightRotation();
		session.Capture(builder.Build(), null, _main);
		var timeout = Task.Delay(TimeSpan.FromSeconds(10));
		if (await Task.WhenAny(done.Task, timeout) == timeout)
			throw new TimeoutException("The camera took no photo.");
		var bytes = await done.Task;
		return await Task.Run(() => ImpellerCameraFrames.RotateJpeg(bytes, rotation, quality));
	}

	// Background thread.
	void OnJpeg(ImageReader reader)
	{
		using var image = reader.AcquireNextImage();
		if (image is null)
			return;
		var buffer = image.GetPlanes()![0].Buffer!;
		var bytes = new byte[buffer.Remaining()];
		buffer.Get(bytes);
		_pendingJpeg?.TrySetResult(bytes);
	}

	// ---- recordings -------------------------------------------------------------------

	public async Task StartRecordingAsync(bool audio)
	{
		if (_recorder is not null)
			throw new InvalidOperationException("Already recording.");
		var withAudio = audio && await AndroidCamera.RequestAsync(new Permissions.Microphone());
		await MainThread.InvokeOnMainThreadAsync(() => { });
		var path = System.IO.Path.Combine(_context.CacheDir?.AbsolutePath ?? System.IO.Path.GetTempPath(), $"maui-impeller-recording-{Guid.NewGuid():N}.mp4");
		var recorder = OperatingSystem.IsAndroidVersionAtLeast(31) ? new MediaRecorder(_context) :
#pragma warning disable CA1422 // The parameterless constructor is deprecated on API 31 (the branch above covers it).
			new MediaRecorder();
#pragma warning restore CA1422
		try
		{
			if (withAudio)
				recorder.SetAudioSource(AudioSource.Camcorder);
			recorder.SetVideoSource(VideoSource.Surface);
			recorder.SetOutputFormat(OutputFormat.Mpeg4);
			recorder.SetOutputFile(path);
			recorder.SetVideoEncodingBitRate(_previewSize.Width * _previewSize.Height >= MaxPreviewArea ? 10_000_000 : 5_000_000);
			recorder.SetVideoFrameRate(30);
			recorder.SetVideoSize(_previewSize.Width, _previewSize.Height);
			recorder.SetVideoEncoder(VideoEncoder.H264);
			if (withAudio)
			{
				recorder.SetAudioEncoder(AudioEncoder.Aac);
				recorder.SetAudioSamplingRate(44100);
				recorder.SetAudioEncodingBitRate(128_000);
			}
			recorder.SetOrientationHint(UprightRotation());
			recorder.Prepare();
		}
		catch (Exception ex)
		{
			recorder.Release();
			TryDelete(path);
			throw new InvalidOperationException($"The recording could not start: {ex.Message}", ex);
		}
		_recorder = recorder;
		_recorderSurface = recorder.Surface;
		_recordingPath = path;
		Configure();
		try
		{
			await _configured.Task;
			recorder.Start();
			_recordingClock = Stopwatch.StartNew();
		}
		catch
		{
			ReleaseRecorder();
			Configure();
			throw;
		}
	}

	public async Task<ImpellerRecording> StopRecordingAsync()
	{
		var recorder = _recorder ?? throw new InvalidOperationException("Not recording.");
		var path = _recordingPath!;
		var duration = _recordingClock?.Elapsed ?? TimeSpan.Zero;
		// Stop the frames first, so the encoder isn't fed while it finishes.
		CloseSession();
		Exception? failure = null;
		try
		{
			recorder.Stop();
		}
		catch (Java.Lang.RuntimeException ex)
		{
			// Thrown when no frame was recorded.
			failure = ex;
		}
		ReleaseRecorder();
		Configure();
		if (failure is not null)
		{
			TryDelete(path);
			throw new InvalidOperationException("No frames were recorded.", failure);
		}
		var bytes = await File.ReadAllBytesAsync(path);
		TryDelete(path);
		return new ImpellerRecording(bytes, "video/mp4", duration);
	}

	void ReleaseRecorder()
	{
		_recorder?.Reset();
		_recorder?.Release();
		_recorder?.Dispose();
		_recorder = null;
		_recorderSurface = null;
		_recordingClock = null;
		_recordingPath = null;
	}

	static void TryDelete(string path)
	{
		try
		{
			File.Delete(path);
		}
		catch (IOException)
		{
		}
	}

	// ---- teardown ---------------------------------------------------------------------

	internal void OnDeviceLost(string message)
	{
		_device?.Close();
		_device = null;
		_session = null;
		Fail(message);
	}

	public ValueTask DisposeAsync()
	{
		if (_disposed)
			return ValueTask.CompletedTask;
		_disposed = true;
		_video.FrameAvailable -= OnPreviewFrame;
		if (_recorder is not null)
		{
			var path = _recordingPath;
			try
			{
				_recorder.Stop();
			}
			catch (Java.Lang.RuntimeException)
			{
			}
			ReleaseRecorder();
			if (path is not null)
				TryDelete(path);
		}
		CloseSession();
		_device?.Close();
		_device = null;
		_pendingJpeg?.TrySetCanceled();
		_configured.TrySetCanceled();
		_jpegReader?.SetOnImageAvailableListener(null, null);
		_jpegReader?.Close();
		_lumaReader?.SetOnImageAvailableListener(null, null);
		_lumaReader?.Close();
		_jpegReader = null;
		_lumaReader = null;
		_thread.QuitSafely();
		_video.Dispose();
		return ValueTask.CompletedTask;
	}

	sealed class DeviceCallback(AndroidCameraSession owner, TaskCompletionSource<CameraDevice> opened) : CameraDevice.StateCallback
	{
		public override void OnOpened(CameraDevice camera)
		{
			if (!opened.TrySetResult(camera))
				camera.Close();
		}

		public override void OnDisconnected(CameraDevice camera)
		{
			var failure = new InvalidOperationException("The camera is in use by another app.");
			if (opened.TrySetException(failure))
				camera.Close();
			else
				owner.OnDeviceLost("The camera was disconnected (another app may have taken it).");
		}

		public override void OnError(CameraDevice camera, [global::Android.Runtime.GeneratedEnum] CameraError error)
		{
			var failure = new InvalidOperationException($"The camera could not be opened ({error}).");
			if (opened.TrySetException(failure))
				camera.Close();
			else
				owner.OnDeviceLost($"The camera stopped ({error}).");
		}
	}

	sealed class SessionCallback(AndroidCameraSession owner, int generation) : CameraCaptureSession.StateCallback
	{
		public override void OnConfigured(CameraCaptureSession session) => owner.OnConfigured(session, generation);

		public override void OnConfigureFailed(CameraCaptureSession session) => owner.OnConfigureFailed(generation);
	}

	sealed class ImageListener(Action<ImageReader> onImage) : Java.Lang.Object, ImageReader.IOnImageAvailableListener
	{
		public void OnImageAvailable(ImageReader? reader)
		{
			if (reader is not null)
				onImage(reader);
		}
	}
}

using System.Runtime.Versioning;
using System.Text.Json;
using Microsoft.Maui.Platform.Skia.Media;
using Microsoft.Maui.Platform.Skia.Web.Interop;

namespace Microsoft.Maui.Platform.Skia.Web.Media;

/// <summary>
/// The browser's cameras (getUserMedia). Browsers allow them only in a secure context (HTTPS or localhost) and ask the
/// user first; device labels stay empty until access was granted.
/// </summary>
[SupportedOSPlatform("browser")]
internal sealed class WebCamera : ISkiaCamera
{
	public async Task<bool> RequestPermissionAsync(bool microphone)
	{
		await SkiaMediaJs.EnsureLoadedAsync();
		return await SkiaMediaJs.CameraPermission(microphone);
	}

	public async Task<IReadOnlyList<SkiaCameraDevice>> GetDevicesAsync()
	{
		await SkiaMediaJs.EnsureLoadedAsync();
		using var doc = JsonDocument.Parse(await SkiaMediaJs.CameraList());
		var devices = new List<SkiaCameraDevice>();
		foreach (var device in doc.RootElement.EnumerateArray())
		{
			var label = device.GetProperty("label").GetString();
			var name = string.IsNullOrEmpty(label) ? $"Camera {devices.Count + 1}" : label;
			devices.Add(new SkiaCameraDevice(device.GetProperty("id").GetString() ?? "", name, GuessFacing(label), devices.Count == 0));
		}
		return devices;
	}

	// Browsers report facing only for an open track, so the list guesses from the label.
	static SkiaCameraFacing GuessFacing(string? label)
	{
		if (string.IsNullOrEmpty(label))
			return SkiaCameraFacing.Unknown;
		if (label.Contains("back", StringComparison.OrdinalIgnoreCase) || label.Contains("rear", StringComparison.OrdinalIgnoreCase) || label.Contains("environment", StringComparison.OrdinalIgnoreCase))
			return SkiaCameraFacing.Back;
		if (label.Contains("front", StringComparison.OrdinalIgnoreCase) || label.Contains("user", StringComparison.OrdinalIgnoreCase) || label.Contains("facetime", StringComparison.OrdinalIgnoreCase))
			return SkiaCameraFacing.Front;
		return SkiaCameraFacing.External;
	}

	public async Task<ISkiaCameraSession> OpenAsync(SkiaCameraRequest request, CancellationToken cancellationToken = default)
	{
		await SkiaMediaJs.EnsureLoadedAsync();
		var facingMode = request.Facing switch
		{
			SkiaCameraFacing.Front => "user",
			SkiaCameraFacing.Back => "environment",
			_ => null,
		};
		using var doc = JsonDocument.Parse(await SkiaMediaJs.CameraOpen(string.IsNullOrEmpty(request.DeviceId) ? null : request.DeviceId, facingMode));
		var root = doc.RootElement;
		var reported = root.GetProperty("facingMode").GetString();
		var facing = reported switch
		{
			"user" => SkiaCameraFacing.Front,
			"environment" => SkiaCameraFacing.Back,
			_ => request.Facing,
		};
		var controls = new SkiaCameraControls(root.GetProperty("zoomMin").GetDouble(), root.GetProperty("zoomMax").GetDouble(), root.GetProperty("torch").GetBoolean());
		var session = new WebCameraSession(root.GetProperty("id").GetInt32(), facing, controls);
		if (cancellationToken.IsCancellationRequested)
		{
			await session.DisposeAsync();
			cancellationToken.ThrowIfCancellationRequested();
		}
		return session;
	}
}

/// <summary>An open browser camera: a player on the stream's &lt;video&gt; plus the track's controls.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebCameraSession : ISkiaCameraSession
{
	readonly int _id;
	readonly WebMediaPlayer _player;

	public WebCameraSession(int id, SkiaCameraFacing facing, SkiaCameraControls controls)
	{
		_id = id;
		Facing = facing;
		Controls = controls;
		// A front camera, or a desktop webcam (which reports no facing), previews like a mirror.
		_player = new WebMediaPlayer(id, facing is SkiaCameraFacing.Front or SkiaCameraFacing.Unknown or SkiaCameraFacing.External);
		_player.Event += OnEvent;
	}

	public ISkiaVideoFrameSource Video => _player.Video;

	public SkiaCameraFacing Facing { get; }

	public SkiaCameraControls Controls { get; }

	public event EventHandler<string>? Failed;

	void OnEvent(object? sender, SkiaMediaEvent e)
	{
		if (e.Kind == SkiaMediaEventKind.Error)
			Failed?.Invoke(this, e.Text ?? "The camera stopped.");
	}

	readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

	public event EventHandler<SkiaLumaFrame>? LuminanceReady;

	/// <summary>Reads the frame on screen now (the browser scales it down), synchronously: the browser has one thread.</summary>
	public bool RequestLuminance(int maxSide)
	{
		var width = SkiaMediaJs.VideoWidth(_id);
		var height = SkiaMediaJs.VideoHeight(_id);
		// No picture yet: the analysis runner asks again on a later frame.
		if (width <= 0 || height <= 0)
			return true;
		var scale = Math.Min(1.0, maxSide / (double)Math.Max(width, height));
		var w = Math.Max(1, (int)(width * scale));
		var h = Math.Max(1, (int)(height * scale));
		var luma = new byte[w * h];
		if (SkiaMediaJs.CameraLuma(_id, luma, w, h))
			LuminanceReady?.Invoke(this, new SkiaLumaFrame(luma, w, h, 0, _player.Video.IsMirrored, _clock.Elapsed));
		return true;
	}

	public Task SetZoomAsync(double zoom) => SkiaMediaJs.CameraZoom(_id, zoom);

	public Task SetTorchAsync(bool on) => SkiaMediaJs.CameraTorch(_id, on);

	public async Task<SkiaPhoto> CapturePhotoAsync(double jpegQuality)
	{
		using var doc = JsonDocument.Parse(await SkiaMediaJs.CameraCapture(_id, Math.Clamp(jpegQuality, 0.05, 1)));
		var root = doc.RootElement;
		var bytes = SkiaMediaJs.TakeBuffer(root.GetProperty("buffer").GetInt32(), root.GetProperty("length").GetInt32());
		return new SkiaPhoto(bytes, root.GetProperty("width").GetInt32(), root.GetProperty("height").GetInt32());
	}

	public Task StartRecordingAsync(bool audio) => SkiaMediaJs.RecordStart(_id, audio);

	public async Task<SkiaRecording> StopRecordingAsync()
	{
		using var doc = JsonDocument.Parse(await SkiaMediaJs.RecordStop(_id));
		var root = doc.RootElement;
		var bytes = SkiaMediaJs.TakeBuffer(root.GetProperty("buffer").GetInt32(), root.GetProperty("length").GetInt32());
		return new SkiaRecording(bytes, root.GetProperty("mime").GetString() ?? "video/webm", TimeSpan.FromMilliseconds(root.GetProperty("durationMs").GetDouble()));
	}

	public ValueTask DisposeAsync()
	{
		_player.Event -= OnEvent;
		// Disposing the player stops the stream's tracks and removes the element.
		_player.Dispose();
		return ValueTask.CompletedTask;
	}
}

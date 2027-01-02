using System.Runtime.Versioning;
using System.Text.Json;
using Microsoft.Maui.Platform.MauiGraphics.Media;
using Microsoft.Maui.Platform.MauiGraphics.Web.Interop;

namespace Microsoft.Maui.Platform.MauiGraphics.Web.Media;

/// <summary>
/// The browser's cameras (getUserMedia). Browsers allow them only in a secure context (HTTPS or localhost) and ask the
/// user first; device labels stay empty until access was granted.
/// </summary>
[SupportedOSPlatform("browser")]
internal sealed class WebCamera : IMgCamera
{
	public async Task<bool> RequestPermissionAsync(bool microphone)
	{
		await MgMediaJs.EnsureLoadedAsync();
		return await MgMediaJs.CameraPermission(microphone);
	}

	public async Task<IReadOnlyList<MgCameraDevice>> GetDevicesAsync()
	{
		await MgMediaJs.EnsureLoadedAsync();
		using var doc = JsonDocument.Parse(await MgMediaJs.CameraList());
		var devices = new List<MgCameraDevice>();
		foreach (var device in doc.RootElement.EnumerateArray())
		{
			var label = device.GetProperty("label").GetString();
			var name = string.IsNullOrEmpty(label) ? $"Camera {devices.Count + 1}" : label;
			devices.Add(new MgCameraDevice(device.GetProperty("id").GetString() ?? "", name, GuessFacing(label), devices.Count == 0));
		}
		return devices;
	}

	// Browsers report facing only for an open track, so the list guesses from the label.
	static MgCameraFacing GuessFacing(string? label)
	{
		if (string.IsNullOrEmpty(label))
			return MgCameraFacing.Unknown;
		if (label.Contains("back", StringComparison.OrdinalIgnoreCase) || label.Contains("rear", StringComparison.OrdinalIgnoreCase) || label.Contains("environment", StringComparison.OrdinalIgnoreCase))
			return MgCameraFacing.Back;
		if (label.Contains("front", StringComparison.OrdinalIgnoreCase) || label.Contains("user", StringComparison.OrdinalIgnoreCase) || label.Contains("facetime", StringComparison.OrdinalIgnoreCase))
			return MgCameraFacing.Front;
		return MgCameraFacing.External;
	}

	public async Task<IMgCameraSession> OpenAsync(MgCameraRequest request, CancellationToken cancellationToken = default)
	{
		await MgMediaJs.EnsureLoadedAsync();
		var facingMode = request.Facing switch
		{
			MgCameraFacing.Front => "user",
			MgCameraFacing.Back => "environment",
			_ => null,
		};
		using var doc = JsonDocument.Parse(await MgMediaJs.CameraOpen(string.IsNullOrEmpty(request.DeviceId) ? null : request.DeviceId, facingMode));
		var root = doc.RootElement;
		var reported = root.GetProperty("facingMode").GetString();
		var facing = reported switch
		{
			"user" => MgCameraFacing.Front,
			"environment" => MgCameraFacing.Back,
			_ => request.Facing,
		};
		var controls = new MgCameraControls(root.GetProperty("zoomMin").GetDouble(), root.GetProperty("zoomMax").GetDouble(), root.GetProperty("torch").GetBoolean());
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
internal sealed class WebCameraSession : IMgCameraSession
{
	readonly int _id;
	readonly WebMediaPlayer _player;

	public WebCameraSession(int id, MgCameraFacing facing, MgCameraControls controls)
	{
		_id = id;
		Facing = facing;
		Controls = controls;
		// A front camera, or a desktop webcam (which reports no facing), previews like a mirror.
		_player = new WebMediaPlayer(id, facing is MgCameraFacing.Front or MgCameraFacing.Unknown or MgCameraFacing.External);
		_player.Event += OnEvent;
	}

	public IMgVideoFrameSource Video => _player.Video;

	public MgCameraFacing Facing { get; }

	public MgCameraControls Controls { get; }

	public event EventHandler<string>? Failed;

	void OnEvent(object? sender, MgMediaEvent e)
	{
		if (e.Kind == MgMediaEventKind.Error)
			Failed?.Invoke(this, e.Text ?? "The camera stopped.");
	}

	readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

	public event EventHandler<MgLumaFrame>? LuminanceReady;

	/// <summary>Reads the frame on screen now (the browser scales it down), synchronously: the browser has one thread.</summary>
	public bool RequestLuminance(int maxSide)
	{
		var width = MgMediaJs.VideoWidth(_id);
		var height = MgMediaJs.VideoHeight(_id);
		// No picture yet: the analysis runner asks again on a later frame.
		if (width <= 0 || height <= 0)
			return true;
		var scale = Math.Min(1.0, maxSide / (double)Math.Max(width, height));
		var w = Math.Max(1, (int)(width * scale));
		var h = Math.Max(1, (int)(height * scale));
		var luma = new byte[w * h];
		if (MgMediaJs.CameraLuma(_id, luma, w, h))
			LuminanceReady?.Invoke(this, new MgLumaFrame(luma, w, h, 0, _player.Video.IsMirrored, _clock.Elapsed));
		return true;
	}

	public Task SetZoomAsync(double zoom) => MgMediaJs.CameraZoom(_id, zoom);

	public Task SetTorchAsync(bool on) => MgMediaJs.CameraTorch(_id, on);

	public async Task<MgPhoto> CapturePhotoAsync(double jpegQuality)
	{
		using var doc = JsonDocument.Parse(await MgMediaJs.CameraCapture(_id, Math.Clamp(jpegQuality, 0.05, 1)));
		var root = doc.RootElement;
		var bytes = MgMediaJs.TakeBuffer(root.GetProperty("buffer").GetInt32(), root.GetProperty("length").GetInt32());
		return new MgPhoto(bytes, root.GetProperty("width").GetInt32(), root.GetProperty("height").GetInt32());
	}

	public Task StartRecordingAsync(bool audio) => MgMediaJs.RecordStart(_id, audio);

	public async Task<MgRecording> StopRecordingAsync()
	{
		using var doc = JsonDocument.Parse(await MgMediaJs.RecordStop(_id));
		var root = doc.RootElement;
		var bytes = MgMediaJs.TakeBuffer(root.GetProperty("buffer").GetInt32(), root.GetProperty("length").GetInt32());
		return new MgRecording(bytes, root.GetProperty("mime").GetString() ?? "video/webm", TimeSpan.FromMilliseconds(root.GetProperty("durationMs").GetDouble()));
	}

	public ValueTask DisposeAsync()
	{
		_player.Event -= OnEvent;
		// Disposing the player stops the stream's tracks and removes the element.
		_player.Dispose();
		return ValueTask.CompletedTask;
	}
}

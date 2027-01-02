using System.Runtime.CompilerServices;
using AVFoundation;
using CoreFoundation;
using CoreMedia;
using CoreVideo;
using Foundation;
using Microsoft.Maui.Platform.Impeller.Media;

namespace Microsoft.Maui.Platform.Impeller.Apple.Media;

/// <summary>
/// The Apple hosts' cameras (AVCaptureDevice). The app's Info.plist must declare NSCameraUsageDescription (and
/// NSMicrophoneUsageDescription for recordings with sound), or the system ends the app when access is asked for.
/// </summary>
internal sealed class AppleCamera : IImpellerCamera
{
	public async Task<bool> RequestPermissionAsync(bool microphone)
	{
		var granted = await RequestAsync(AVAuthorizationMediaType.Video);
		if (granted && microphone)
			await RequestAsync(AVAuthorizationMediaType.Audio);
		await AppleMain.Switch();
		return granted;
	}

	internal static async Task<bool> RequestAsync(AVAuthorizationMediaType type) => AVCaptureDevice.GetAuthorizationStatus(type) switch
	{
		AVAuthorizationStatus.Authorized => true,
		AVAuthorizationStatus.NotDetermined => await AVCaptureDevice.RequestAccessForMediaTypeAsync(type),
		_ => false,
	};

	static AVCaptureDevice[] Devices()
	{
#if __IOS__
		AVCaptureDeviceType[] types = OperatingSystem.IsIOSVersionAtLeast(17)
			? [AVCaptureDeviceType.BuiltInWideAngleCamera, AVCaptureDeviceType.BuiltInUltraWideCamera, AVCaptureDeviceType.BuiltInTelephotoCamera, AVCaptureDeviceType.External]
			: [AVCaptureDeviceType.BuiltInWideAngleCamera, AVCaptureDeviceType.BuiltInUltraWideCamera, AVCaptureDeviceType.BuiltInTelephotoCamera];
#else
		AVCaptureDeviceType[] types = [AVCaptureDeviceType.BuiltInWideAngleCamera, AVCaptureDeviceType.External, AVCaptureDeviceType.ContinuityCamera];
#endif
		var discovery = AVCaptureDeviceDiscoverySession.Create(types, AVMediaTypes.Video, AVCaptureDevicePosition.Unspecified);
		return discovery.Devices;
	}

	internal static ImpellerCameraFacing FacingOf(AVCaptureDevice device) => device.Position switch
	{
		AVCaptureDevicePosition.Front => ImpellerCameraFacing.Front,
		AVCaptureDevicePosition.Back => ImpellerCameraFacing.Back,
		_ => device.DeviceType == AVCaptureDeviceType.BuiltInWideAngleCamera ? ImpellerCameraFacing.Unknown : ImpellerCameraFacing.External,
	};

	public Task<IReadOnlyList<ImpellerCameraDevice>> GetDevicesAsync()
	{
		var defaultId = AVCaptureDevice.GetDefaultDevice(AVMediaTypes.Video)?.UniqueID;
		IReadOnlyList<ImpellerCameraDevice> list = Devices()
			.Select(d => new ImpellerCameraDevice(d.UniqueID, d.LocalizedName, FacingOf(d), d.UniqueID == defaultId))
			.ToList();
		return Task.FromResult(list);
	}

	public async Task<IImpellerCameraSession> OpenAsync(ImpellerCameraRequest request, CancellationToken cancellationToken = default)
	{
		var granted = await RequestAsync(AVAuthorizationMediaType.Video);
		await AppleMain.Switch();
		if (!granted)
			throw new UnauthorizedAccessException("Camera access was denied (System Settings > Privacy & Security > Camera).");

		var device = Pick(request) ?? throw new InvalidOperationException("No camera is available.");
		var session = new AppleCameraSession(device);
		try
		{
			await session.StartAsync();
			await AppleMain.Switch();
			cancellationToken.ThrowIfCancellationRequested();
		}
		catch
		{
			await session.DisposeAsync();
			throw;
		}
		return session;
	}

	static AVCaptureDevice? Pick(ImpellerCameraRequest request)
	{
		if (!string.IsNullOrEmpty(request.DeviceId) && AVCaptureDevice.DeviceWithUniqueID(request.DeviceId) is { } byId)
			return byId;
		var position = request.Facing switch
		{
			ImpellerCameraFacing.Front => AVCaptureDevicePosition.Front,
			ImpellerCameraFacing.Back => AVCaptureDevicePosition.Back,
			_ => AVCaptureDevicePosition.Unspecified,
		};
		var match = position == AVCaptureDevicePosition.Unspecified ? null : Devices().FirstOrDefault(d => d.Position == position);
		return match ?? AVCaptureDevice.GetDefaultDevice(AVMediaTypes.Video) ?? Devices().FirstOrDefault();
	}
}

/// <summary>Resumes on the main thread: AVFoundation completes its asynchronous calls on its own queues.</summary>
internal static class AppleMain
{
	public static MainAwaitable Switch() => default;

	internal readonly struct MainAwaitable : INotifyCompletion
	{
		public MainAwaitable GetAwaiter() => this;

		public bool IsCompleted => NSThread.IsMain;

		public void OnCompleted(Action continuation) => DispatchQueue.MainQueue.DispatchAsync(continuation);

		public void GetResult()
		{
		}
	}
}

/// <summary>
/// An open camera: an AVCaptureSession with a BGRA video data output feeding the preview (<see cref="AppleVideoSource"/>,
/// so frames reach the scene through the same zero-copy texture path as video), a photo output for stills and an
/// AVAssetWriter for recordings (fed from the same buffers, which works on iOS where a movie file output can't run beside
/// a video data output).
/// </summary>
internal sealed class AppleCameraSession : IImpellerCameraSession
{
	readonly AVCaptureDevice _device;
	readonly AVCaptureSession _session = new();
	readonly DispatchQueue _queue = new("maui-impeller-camera");
	readonly AppleVideoSource _video = new();
	readonly AVCaptureVideoDataOutput _videoOutput = new();
	readonly AVCapturePhotoOutput _photoOutput = new();
	readonly VideoDelegate _videoDelegate;
	readonly AudioDelegate _audioDelegate;
	readonly List<IDisposable> _observers = [];
	readonly object _gate = new();
	CVPixelBuffer? _pending;
	bool _deliveryQueued;
	AVCaptureDeviceInput? _audioInput;
	AVCaptureAudioDataOutput? _audioOutput;
	// Written on the main thread, read on the capture queue.
	volatile AppleRecorder? _recorder;
	bool _disposed;
	// Frame analysis: the longer side the next luminance read-back is wanted at (0: none wanted). Capture queue reads it.
	int _lumaWanted;
	byte[]? _lumaScratch;
	readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
#if __IOS__
	AVCaptureVideoOrientation _orientation = AVCaptureVideoOrientation.Portrait;
#endif

	public AppleCameraSession(AVCaptureDevice device)
	{
		_device = device;
		Facing = AppleCamera.FacingOf(device);
		// A front camera, or a Mac's webcam, previews like a mirror (stills and recordings are never mirrored).
		_video.IsMirrored = Facing is ImpellerCameraFacing.Front or ImpellerCameraFacing.Unknown or ImpellerCameraFacing.External;
		_videoDelegate = new VideoDelegate(this);
		_audioDelegate = new AudioDelegate(this);
#if __IOS__
		var maxZoom = Math.Min((double)device.MaxAvailableVideoZoomFactor, 10);
		Controls = new ImpellerCameraControls(device.MinAvailableVideoZoomFactor, maxZoom, device.HasTorch);
#else
		Controls = new ImpellerCameraControls(1, 1, false);
#endif
	}

	public IImpellerVideoFrameSource Video => _video;

	public ImpellerCameraFacing Facing { get; }

	public ImpellerCameraControls Controls { get; }

	public event EventHandler<string>? Failed;

	public event EventHandler<ImpellerLumaFrame>? LuminanceReady;

	/// <summary>The next captured buffer is turned into luminance on the capture queue (BGRA, block-averaged).</summary>
	public bool RequestLuminance(int maxSide)
	{
		Interlocked.Exchange(ref _lumaWanted, Math.Max(1, maxSide));
		return true;
	}

	internal async Task StartAsync()
	{
		var input = AVCaptureDeviceInput.FromDevice(_device, out var error);
		if (input is null)
			throw new InvalidOperationException(error?.LocalizedDescription ?? "The camera could not be opened.");

		_session.BeginConfiguration();
		_session.SessionPreset = AVCaptureSession.PresetHigh;
		if (!_session.CanAddInput(input))
		{
			_session.CommitConfiguration();
			throw new InvalidOperationException("The camera is in use by another session.");
		}
		_session.AddInput(input);

		_videoOutput.WeakVideoSettings = new CVPixelBufferAttributes
		{
			PixelFormatType = CVPixelFormatType.CV32BGRA,
			MetalCompatibility = true,
		}.Dictionary;
		_videoOutput.AlwaysDiscardsLateVideoFrames = true;
		_videoOutput.SetSampleBufferDelegate(_videoDelegate, _queue);
		if (_session.CanAddOutput(_videoOutput))
			_session.AddOutput(_videoOutput);
		if (_session.CanAddOutput(_photoOutput))
			_session.AddOutput(_photoOutput);
#if __IOS__
		_orientation = InterfaceOrientation();
#endif
		Orient(_videoOutput.ConnectionFromMediaType(AVMediaTypes.Video.GetConstant()!));
		Orient(_photoOutput.ConnectionFromMediaType(AVMediaTypes.Video.GetConstant()!));
		_session.CommitConfiguration();

		_observers.Add(AVCaptureSession.Notifications.ObserveRuntimeError(_session, (_, e) =>
			DispatchQueue.MainQueue.DispatchAsync(() => Failed?.Invoke(this, e.Error?.LocalizedDescription ?? "The camera stopped."))));
#if __IOS__
		_observers.Add(AVCaptureSession.Notifications.ObserveWasInterrupted(_session, (_, _) =>
			DispatchQueue.MainQueue.DispatchAsync(() => Failed?.Invoke(this, "The camera was interrupted."))));
#endif

		// startRunning blocks until the camera is streaming: off the main thread.
		var session = _session;
		await Task.Run(session.StartRunning);
	}

	// Upright frames on iOS in the interface's orientation (portrait or landscape), never mirrored by the connection
	// (the preview mirrors when it draws).
	void Orient(AVCaptureConnection? connection)
	{
		if (connection is null)
			return;
#if __IOS__
#pragma warning disable CA1422 // videoOrientation is deprecated on iOS 17 in favour of videoRotationAngle; it still works and covers iOS 15.
		if (connection.SupportsVideoOrientation)
			connection.VideoOrientation = _orientation;
#pragma warning restore CA1422
#endif
		if (connection.SupportsVideoMirroring)
		{
			connection.AutomaticallyAdjustsVideoMirroring = false;
			connection.VideoMirrored = false;
		}
	}

#if __IOS__
	/// <summary>The interface orientation of the app's foreground window scene (main thread).</summary>
	static AVCaptureVideoOrientation InterfaceOrientation()
	{
		var scene = UIKit.UIApplication.SharedApplication.ConnectedScenes.ToArray()
			.OfType<UIKit.UIWindowScene>()
			.FirstOrDefault(s => s.ActivationState == UIKit.UISceneActivationState.ForegroundActive);
#pragma warning disable CA1422 // interfaceOrientation is deprecated on iOS 26 in favour of effectiveGeometry; it still works.
		var orientation = scene?.InterfaceOrientation ?? UIKit.UIInterfaceOrientation.Portrait;
#pragma warning restore CA1422
		// The two enums agree for the landscape cases (AVCam maps one to the other by raw value).
		return orientation switch
		{
			UIKit.UIInterfaceOrientation.LandscapeLeft => AVCaptureVideoOrientation.LandscapeLeft,
			UIKit.UIInterfaceOrientation.LandscapeRight => AVCaptureVideoOrientation.LandscapeRight,
			UIKit.UIInterfaceOrientation.PortraitUpsideDown => AVCaptureVideoOrientation.PortraitUpsideDown,
			_ => AVCaptureVideoOrientation.Portrait,
		};
	}

	/// <summary>
	/// Main thread, per delivered frame: follows the interface when it rotates. Held while recording, so one clip keeps
	/// one frame size.
	/// </summary>
	void FollowInterfaceOrientation()
	{
		if (_recorder is not null)
			return;
		var orientation = InterfaceOrientation();
		if (orientation == _orientation)
			return;
		_orientation = orientation;
		var video = _videoOutput.ConnectionFromMediaType(AVMediaTypes.Video.GetConstant()!);
		var photo = _photoOutput.ConnectionFromMediaType(AVMediaTypes.Video.GetConstant()!);
		_queue.DispatchAsync(() =>
		{
			Orient(video);
			Orient(photo);
		});
	}
#endif

	// ---- frames (capture queue) -------------------------------------------------------

	void OnVideo(CMSampleBuffer sample)
	{
		_recorder?.AppendVideo(sample);
		if (sample.GetImageBuffer() is not CVPixelBuffer buffer)
			return;
		var lumaWanted = Interlocked.Exchange(ref _lumaWanted, 0);
		if (lumaWanted > 0)
			ReadLuminance(buffer, lumaWanted);
		lock (_gate)
		{
			_pending?.Dispose();
			_pending = buffer;
			if (_deliveryQueued)
				return;
			_deliveryQueued = true;
		}
		DispatchQueue.MainQueue.DispatchAsync(Deliver);
	}

	void OnAudio(CMSampleBuffer sample) => _recorder?.AppendAudio(sample);

	/// <summary>Capture queue: a BGRA buffer to block-averaged luminance at most <paramref name="maxSide"/> pixels on its longer side.</summary>
	void ReadLuminance(CVPixelBuffer buffer, int maxSide)
	{
		if (buffer.PixelFormatType != CVPixelFormatType.CV32BGRA)
			return;
		buffer.Lock(CVPixelBufferLock.ReadOnly);
		try
		{
			var width = (int)buffer.Width;
			var height = (int)buffer.Height;
			var stride = (int)buffer.BytesPerRow;
			var length = stride * height;
			if (_lumaScratch is null || _lumaScratch.Length < length)
				_lumaScratch = new byte[length];
			System.Runtime.InteropServices.Marshal.Copy(buffer.BaseAddress, _lumaScratch, 0, length);
			var step = ImpellerCameraFrames.Step(width, height, maxSide);
			var luma = ImpellerCameraFrames.LuminanceFromColor(_lumaScratch.AsSpan(0, length), width, height, stride, true, step, out var w, out var h);
			// The connection already turns frames upright and never mirrors them; the preview's mirroring is reported.
			LuminanceReady?.Invoke(this, new ImpellerLumaFrame(luma, w, h, 0, _video.IsMirrored, _clock.Elapsed));
		}
		finally
		{
			buffer.Unlock(CVPixelBufferLock.ReadOnly);
		}
	}

	void Deliver()
	{
		CVPixelBuffer? buffer;
		lock (_gate)
		{
			buffer = _pending;
			_pending = null;
			_deliveryQueued = false;
		}
		if (buffer is null)
			return;
		if (_disposed)
		{
			buffer.Dispose();
			return;
		}
		_video.SetFrame(buffer);
#if __IOS__
		FollowInterfaceOrientation();
#endif
	}

	// ---- controls -------------------------------------------------------------------

	public Task SetZoomAsync(double zoom)
	{
#if __IOS__
		if (_device.LockForConfiguration(out _))
		{
			_device.VideoZoomFactor = (System.Runtime.InteropServices.NFloat)Math.Clamp(zoom, Controls.MinZoom, Controls.MaxZoom);
			_device.UnlockForConfiguration();
		}
#endif
		return Task.CompletedTask;
	}

	public Task SetTorchAsync(bool on)
	{
#if __IOS__
		var mode = on ? AVCaptureTorchMode.On : AVCaptureTorchMode.Off;
		if (_device.HasTorch && _device.IsTorchModeSupported(mode) && _device.LockForConfiguration(out _))
		{
			_device.TorchMode = mode;
			_device.UnlockForConfiguration();
		}
#endif
		return Task.CompletedTask;
	}

	// ---- stills -------------------------------------------------------------------

	public async Task<ImpellerPhoto> CapturePhotoAsync(double jpegQuality)
	{
		var quality = Math.Clamp(jpegQuality, 0.05, 1);
		var compression = new NSDictionary<NSString, NSObject>(AVVideo.QualityKey, NSNumber.FromDouble(quality));
		var format = new NSDictionary<NSString, NSObject>(
			[AVVideo.CodecKey, AVVideo.CompressionPropertiesKey],
			[AVVideoCodecType.Jpeg.GetConstant()!, compression]);
		var settings = AVCapturePhotoSettings.FromFormat(format);
		var completion = new PhotoDelegate();
		_photoOutput.CapturePhoto(settings, completion);
		var data = await completion.Task;
		await AppleMain.Switch();
		return ImpellerCameraFrames.UprightJpeg(data, quality);
	}

	sealed class PhotoDelegate : AVCapturePhotoCaptureDelegate
	{
		readonly TaskCompletionSource<byte[]> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task<byte[]> Task => _done.Task;

		public override void DidFinishProcessingPhoto(AVCapturePhotoOutput output, AVCapturePhoto photo, NSError? error)
		{
			if (error is not null)
			{
				_done.TrySetException(new InvalidOperationException(error.LocalizedDescription));
				return;
			}
			var data = photo.FileDataRepresentation;
			if (data is null)
				_done.TrySetException(new InvalidOperationException("The camera returned no photo."));
			else
				_done.TrySetResult(data.ToArray());
		}
	}

	// ---- recordings -------------------------------------------------------------------

	public async Task StartRecordingAsync(bool audio)
	{
		if (_recorder is not null)
			throw new InvalidOperationException("Already recording.");
		var withAudio = audio && await AppleCamera.RequestAsync(AVAuthorizationMediaType.Audio);
		await AppleMain.Switch();
		if (withAudio)
			AddAudio();
		var path = Path.Combine(Path.GetTempPath(), $"maui-impeller-recording-{Guid.NewGuid():N}.mov");
		_recorder = new AppleRecorder(path, withAudio && _audioOutput is not null);
	}

	void AddAudio()
	{
		if (_audioOutput is not null || AVCaptureDevice.GetDefaultDevice(AVMediaTypes.Audio) is not { } microphone)
			return;
		var input = AVCaptureDeviceInput.FromDevice(microphone, out _);
		if (input is null)
			return;
		var output = new AVCaptureAudioDataOutput();
		_session.BeginConfiguration();
		if (_session.CanAddInput(input) && _session.CanAddOutput(output))
		{
			_session.AddInput(input);
			output.SetSampleBufferDelegate(_audioDelegate, _queue);
			_session.AddOutput(output);
			_audioInput = input;
			_audioOutput = output;
		}
		_session.CommitConfiguration();
	}

	public async Task<ImpellerRecording> StopRecordingAsync()
	{
		var recorder = _recorder ?? throw new InvalidOperationException("Not recording.");
		// Finished on the capture queue, so no buffer is appended after the inputs are marked finished.
		var finished = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		_queue.DispatchAsync(() =>
		{
			_recorder = null;
			recorder.Finish(finished);
		});
		await finished.Task;
		await AppleMain.Switch();
		return await recorder.ReadAsync();
	}

	public async ValueTask DisposeAsync()
	{
		if (_disposed)
			return;
		_disposed = true;
		var recorder = _recorder;
		_recorder = null;
		recorder?.Cancel();
		foreach (var observer in _observers)
			observer.Dispose();
		_observers.Clear();
		var session = _session;
		await Task.Run(session.StopRunning);
		await AppleMain.Switch();
		_videoOutput.SetSampleBufferDelegate(null, null);
		_audioOutput?.SetSampleBufferDelegate(null, null);
		lock (_gate)
		{
			_pending?.Dispose();
			_pending = null;
		}
		_video.Dispose();
		_session.Dispose();
		_audioInput?.Dispose();
		_audioOutput?.Dispose();
	}

	sealed class VideoDelegate(AppleCameraSession owner) : AVCaptureVideoDataOutputSampleBufferDelegate
	{
		public override void DidOutputSampleBuffer(AVCaptureOutput captureOutput, CMSampleBuffer sampleBuffer, AVCaptureConnection connection)
		{
			try
			{
				owner.OnVideo(sampleBuffer);
			}
			finally
			{
				// The capture pool recycles buffers only once released: never keep the sample alive.
				sampleBuffer.Dispose();
			}
		}
	}

	sealed class AudioDelegate(AppleCameraSession owner) : AVCaptureAudioDataOutputSampleBufferDelegate
	{
		public override void DidOutputSampleBuffer(AVCaptureOutput captureOutput, CMSampleBuffer sampleBuffer, AVCaptureConnection connection)
		{
			try
			{
				owner.OnAudio(sampleBuffer);
			}
			finally
			{
				sampleBuffer.Dispose();
			}
		}
	}
}

/// <summary>A recording in progress: an AVAssetWriter fed with the camera's buffers on the capture queue.</summary>
internal sealed class AppleRecorder
{
	readonly string _path;
	readonly bool _audio;
	AVAssetWriter? _writer;
	AVAssetWriterInput? _videoInput;
	AVAssetWriterInput? _audioInput;
	CMTime _start = CMTime.Invalid;
	CMTime _end = CMTime.Invalid;
	bool _finished;

	public AppleRecorder(string path, bool audio)
	{
		_path = path;
		_audio = audio;
	}

	/// <summary>Capture queue. The writer starts at the first video buffer, which gives the size and the start time.</summary>
	public void AppendVideo(CMSampleBuffer sample)
	{
		if (_finished)
			return;
		if (_writer is null && !Start(sample))
			return;
		var time = sample.PresentationTimeStamp;
		if (_videoInput is { ReadyForMoreMediaData: true } input && input.AppendSampleBuffer(sample))
			_end = time;
	}

	public void AppendAudio(CMSampleBuffer sample)
	{
		if (_finished || _writer is null)
			return;
		if (_audioInput is { ReadyForMoreMediaData: true } input)
			input.AppendSampleBuffer(sample);
	}

	bool Start(CMSampleBuffer sample)
	{
		if (sample.GetImageBuffer() is not CVPixelBuffer buffer)
			return false;
		var width = (int)buffer.Width;
		var height = (int)buffer.Height;
		buffer.Dispose();
		var writer = AVAssetWriter.FromUrl(NSUrl.FromFilename(_path), AVFileTypes.QuickTimeMovie.GetConstant()!, out var error);
		if (writer is null)
		{
			_finished = true;
			Console.Error.WriteLine($"[maui-impeller] recording failed to start: {error?.LocalizedDescription}");
			return false;
		}
		var video = new AVAssetWriterInput(AVMediaTypes.Video.GetConstant()!, new AVVideoSettingsCompressed
		{
			CodecType = AVVideoCodecType.H264,
			Width = width,
			Height = height,
		})
		{
			ExpectsMediaDataInRealTime = true,
		};
		writer.AddInput(video);
		if (_audio)
		{
			var audio = new AVAssetWriterInput(AVMediaTypes.Audio.GetConstant()!, new AudioSettings
			{
				Format = AudioToolbox.AudioFormatType.MPEG4AAC,
				SampleRate = 44100,
				NumberChannels = 1,
			})
			{
				ExpectsMediaDataInRealTime = true,
			};
			if (writer.CanAddInput(audio))
			{
				writer.AddInput(audio);
				_audioInput = audio;
			}
		}
		if (!writer.StartWriting())
		{
			_finished = true;
			Console.Error.WriteLine($"[maui-impeller] recording failed to start: {writer.Error?.LocalizedDescription}");
			return false;
		}
		_start = sample.PresentationTimeStamp;
		writer.StartSessionAtSourceTime(_start);
		_writer = writer;
		_videoInput = video;
		return true;
	}

	/// <summary>Capture queue: no more buffers; completes once the file is written.</summary>
	public void Finish(TaskCompletionSource<bool> done)
	{
		_finished = true;
		if (_writer is not { } writer)
		{
			done.TrySetException(new InvalidOperationException("No frames were recorded."));
			return;
		}
		_videoInput?.MarkAsFinished();
		_audioInput?.MarkAsFinished();
		writer.FinishWriting(() =>
		{
			if (writer.Status == AVAssetWriterStatus.Completed)
				done.TrySetResult(true);
			else
				done.TrySetException(new InvalidOperationException(writer.Error?.LocalizedDescription ?? "The recording could not be written."));
		});
	}

	public async Task<ImpellerRecording> ReadAsync()
	{
		var bytes = await File.ReadAllBytesAsync(_path);
		try
		{
			File.Delete(_path);
		}
		catch (IOException)
		{
		}
		var duration = _start.IsInvalid || _end.IsInvalid ? TimeSpan.Zero : TimeSpan.FromSeconds(Math.Max(0, _end.Seconds - _start.Seconds));
		return new ImpellerRecording(bytes, "video/quicktime", duration);
	}

	public void Cancel()
	{
		_finished = true;
		_writer?.CancelWriting();
		try
		{
			File.Delete(_path);
		}
		catch (IOException)
		{
		}
	}
}

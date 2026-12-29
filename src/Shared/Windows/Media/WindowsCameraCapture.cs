// Compiled into each drawn backend's Windows host as an internal type; each host's camera (Media/WindowsMedia.cs) maps
// it onto its backend's camera contract.
using System.Runtime.InteropServices;
using static Microsoft.Maui.Platform.Win32.MediaFoundationAbi;

namespace Microsoft.Maui.Platform.Win32;

/// <summary>A capture device: its symbolic link (the id) and friendly name.</summary>
sealed record WindowsCameraDevice(string Id, string Name);

/// <summary>
/// A webcam through Media Foundation: the device's media source read by a source reader with video processing on, so
/// frames arrive as RGB32 (BGRX) whatever the camera's native format (YUY2, NV12, MJPEG). A capture thread reads
/// synchronously and raises <see cref="FrameCaptured"/> on that thread with each frame; recordings encode those frames to
/// H.264 in an MP4 through a sink writer.
/// </summary>
sealed unsafe class WindowsCameraCapture : IDisposable
{
	readonly Thread _thread;
	readonly object _recordingLock = new();
	nint _source;
	nint _reader;
	volatile bool _stopping;
	nint _writer;
	string? _recordingPath;
	long _recordingStart = -1;
	long _lastTimestamp;

	/// <summary>A frame (BGRA, rows packed, opaque), its size, and its time since the camera started, on the capture thread. The buffer is the handler's to keep.</summary>
	public event Action<byte[], int, int, TimeSpan>? FrameCaptured;

	/// <summary>The camera stopped on its own (unplugged, access revoked), on the capture thread.</summary>
	public event Action<string>? Failed;

	public int Width { get; }
	public int Height { get; }
	public double FrameRate { get; }

	WindowsCameraCapture(nint source, nint reader, int width, int height, int stride, double frameRate)
	{
		_source = source;
		_reader = reader;
		Width = width;
		Height = height;
		Stride = stride;
		FrameRate = frameRate;
		_thread = new Thread(CaptureLoop) { IsBackground = true, Name = "Camera capture" };
		_thread.Start();
	}

	int Stride { get; }

	/// <summary>The video capture devices, the system's default first.</summary>
	public static IReadOnlyList<WindowsCameraDevice> Devices()
	{
		var result = new List<WindowsCameraDevice>();
		if (!OperatingSystem.IsWindows() || !MediaFoundation.Startup())
			return result;
		Win32Com.EnsureInitialized(multithreaded: true);
		EnumerateActivates(activate =>
		{
			var id = MediaFoundation.GetString(activate, MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_SYMBOLIC_LINK);
			if (id is not null)
				result.Add(new WindowsCameraDevice(id, MediaFoundation.GetString(activate, MF_DEVSOURCE_ATTRIBUTE_FRIENDLY_NAME) ?? "Camera"));
			return false;
		});
		return result;
	}

	/// <summary>Calls <paramref name="visit"/> with each device's IMFActivate (borrowed) until it returns true; that one is returned owned.</summary>
	static nint EnumerateActivates(Func<nint, bool> visit)
	{
		var attributes = MediaFoundation.CreateAttributes(1);
		if (attributes == 0)
			return 0;
		MediaFoundation.SetGuid(attributes, MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE, MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_GUID);
		nint* activates = null;
		uint count = 0;
		var hr = MediaFoundation.MFEnumDeviceSources(attributes, &activates, &count);
		Win32Com.Release(attributes);
		if (hr < 0 || activates == null)
			return 0;
		nint found = 0;
		for (var i = 0; i < count; i++)
		{
			var keep = found == 0 && visit(activates[i]);
			if (keep)
				found = activates[i];
			else
				Win32Com.Release(activates[i]);
		}
		Marshal.FreeCoTaskMem((nint)activates);
		return found;
	}

	/// <summary>Opens the device <paramref name="id"/> (or the default one) and starts capturing.</summary>
	public static WindowsCameraCapture Open(string? id)
	{
		if (!OperatingSystem.IsWindows() || !MediaFoundation.Startup())
			throw new PlatformNotSupportedException("Media Foundation isn't available.");
		Win32Com.EnsureInitialized(multithreaded: true);
		var first = true;
		var activate = EnumerateActivates(a =>
		{
			var match = id is null ? first : MediaFoundation.GetString(a, MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_SYMBOLIC_LINK) == id;
			first = false;
			return match;
		});
		if (activate == 0)
			throw new InvalidOperationException(id is null ? "No camera is connected." : "The camera isn't connected.");

		nint source = 0;
		var iid = IID_IMFMediaSource;
		var hr = ((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Win32Com.Slot(activate, Activate.ActivateObject))(activate, &iid, &source);
		Win32Com.Release(activate);
		if (hr < 0)
		{
			// E_ACCESSDENIED: Settings > Privacy & security > Camera turns desktop apps off.
			throw new UnauthorizedAccessException(hr == unchecked((int)0x80070005)
				? "Camera access is turned off for desktop apps (Settings > Privacy & security > Camera)."
				: $"The camera couldn't be opened (0x{hr:X8}).");
		}

		var attributes = MediaFoundation.CreateAttributes(1);
		MediaFoundation.SetUInt32(attributes, MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING, 1);
		nint reader = 0;
		hr = MediaFoundation.MFCreateSourceReaderFromMediaSource(source, attributes, &reader);
		Win32Com.Release(attributes);
		if (hr < 0)
		{
			Shutdown(source);
			throw new InvalidOperationException($"The camera's reader couldn't be created (0x{hr:X8}).");
		}

		var output = MediaFoundation.CreateMediaType(MFVideoFormat_RGB32);
		hr = ((delegate* unmanaged[Stdcall]<nint, uint, uint*, nint, int>)Win32Com.Slot(reader, SourceReader.SetCurrentMediaType))(reader, FirstVideoStream, null, output);
		Win32Com.Release(output);
		if (hr < 0)
		{
			Win32Com.Release(reader);
			Shutdown(source);
			throw new InvalidOperationException($"The camera can't deliver RGB frames (0x{hr:X8}).");
		}

		nint current = 0;
		((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Win32Com.Slot(reader, SourceReader.GetCurrentMediaType))(reader, FirstVideoStream, &current);
		var (width, height) = WindowsVideoPixels.Unpack(MediaFoundation.GetUInt64(current, MF_MT_FRAME_SIZE) ?? 0);
		var stride = (int?)MediaFoundation.GetUInt32(current, MF_MT_DEFAULT_STRIDE) ?? (int)width * 4;
		var (numerator, denominator) = WindowsVideoPixels.Unpack(MediaFoundation.GetUInt64(current, MF_MT_FRAME_RATE) ?? WindowsVideoPixels.Pack(30, 1));
		Win32Com.Release(current);
		var rate = denominator == 0 ? 30 : (double)numerator / denominator;
		return new WindowsCameraCapture(source, reader, (int)width, (int)height, stride, rate);
	}

	static void Shutdown(nint source)
	{
		if (source == 0)
			return;
		Win32Com.Call(source, MediaSource.Shutdown);
		Win32Com.Release(source);
	}

	void CaptureLoop()
	{
		Win32Com.EnsureInitialized(multithreaded: true);
		var started = -1L;
		while (!_stopping)
		{
			uint streamIndex = 0;
			uint flags = 0;
			long timestamp = 0;
			nint sample = 0;
			var hr = ((delegate* unmanaged[Stdcall]<nint, uint, uint, uint*, uint*, long*, nint*, int>)Win32Com.Slot(_reader, SourceReader.ReadSample))(_reader, FirstVideoStream, 0, &streamIndex, &flags, &timestamp, &sample);
			if (hr < 0 || (flags & ReaderEndOfStream) != 0)
			{
				if (!_stopping)
					Failed?.Invoke(hr < 0 ? $"The camera stopped (0x{hr:X8})." : "The camera stopped.");
				Win32Com.Release(sample);
				return;
			}
			if (sample != 0)
			{
				if (started < 0)
					started = timestamp;
				var pixels = ReadPixels(sample);
				Win32Com.Release(sample);
				if (pixels is not null)
				{
					WriteRecording(pixels, timestamp);
					FrameCaptured?.Invoke(pixels, Width, Height, TimeSpan.FromTicks(timestamp - started));
				}
			}
		}
	}

	byte[]? ReadPixels(nint sample)
	{
		var buffer = Win32Com.GetPointer(sample, Sample.ConvertToContiguousBuffer);
		if (buffer == 0 || Width <= 0 || Height <= 0)
			return null;
		try
		{
			var pixels = new byte[Width * Height * 4];
			// IMF2DBuffer knows the real pitch (negative for bottom-up), and its scanline 0 is the top row either way.
			if (Win32Com.QueryInterface(buffer, IID_IMF2DBuffer, out var buffer2D) >= 0 && buffer2D != 0)
			{
				try
				{
					byte* scan0 = null;
					var pitch = 0;
					if (((delegate* unmanaged[Stdcall]<nint, byte**, int*, int>)Win32Com.Slot(buffer2D, Buffer2D.Lock2D))(buffer2D, &scan0, &pitch) < 0)
						return null;
					try
					{
						CopyRows(scan0, pitch, pixels);
					}
					finally
					{
						Win32Com.Call(buffer2D, Buffer2D.Unlock2D);
					}
					return pixels;
				}
				finally
				{
					Win32Com.Release(buffer2D);
				}
			}
			byte* data = null;
			uint max = 0;
			uint length = 0;
			if (((delegate* unmanaged[Stdcall]<nint, byte**, uint*, uint*, int>)Win32Com.Slot(buffer, MediaBuffer.Lock))(buffer, &data, &max, &length) < 0)
				return null;
			try
			{
				// A negative default stride: bottom-up rows, the top one last.
				var top = Stride < 0 ? data + (long)(Height - 1) * -Stride : data;
				CopyRows(top, Stride, pixels);
			}
			finally
			{
				Win32Com.Call(buffer, MediaBuffer.Unlock);
			}
			return pixels;
		}
		finally
		{
			Win32Com.Release(buffer);
		}
	}

	void CopyRows(byte* top, int pitch, byte[] destination)
	{
		var rowBytes = Width * 4;
		for (var y = 0; y < Height; y++)
		{
			var row = new ReadOnlySpan<byte>(top + (long)y * pitch, rowBytes);
			var to = destination.AsSpan(y * rowBytes, rowBytes);
			row.CopyTo(to);
			for (var x = 3; x < rowBytes; x += 4)
				to[x] = 255;
		}
	}

	// ── Recording: H.264 in MP4 through a sink writer, fed the captured frames ─────

	/// <summary>Starts encoding the frames to <paramref name="path"/> (video only).</summary>
	public void StartRecording(string path)
	{
		lock (_recordingLock)
		{
			if (_writer != 0)
				throw new InvalidOperationException("A recording is already running.");
			var attributes = MediaFoundation.CreateAttributes(1);
			MediaFoundation.SetUInt32(attributes, MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS, 1);
			nint writer = 0;
			var hr = MediaFoundation.MFCreateSinkWriterFromURL(path, 0, attributes, &writer);
			Win32Com.Release(attributes);
			if (hr < 0)
				throw new InvalidOperationException($"The recording couldn't be created (0x{hr:X8}).");

			var frameRate = WindowsVideoPixels.Pack((uint)Math.Max(1, Math.Round(FrameRate)), 1);
			var size = WindowsVideoPixels.Pack((uint)Width, (uint)Height);
			var output = MediaFoundation.CreateMediaType(MFVideoFormat_H264);
			MediaFoundation.SetUInt32(output, MF_MT_AVG_BITRATE, (uint)Math.Clamp(Width * Height * 4, 1_000_000, 16_000_000));
			MediaFoundation.SetUInt32(output, MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive);
			MediaFoundation.SetUInt64(output, MF_MT_FRAME_SIZE, size);
			MediaFoundation.SetUInt64(output, MF_MT_FRAME_RATE, frameRate);
			MediaFoundation.SetUInt64(output, MF_MT_PIXEL_ASPECT_RATIO, WindowsVideoPixels.Pack(1, 1));
			uint stream = 0;
			hr = ((delegate* unmanaged[Stdcall]<nint, nint, uint*, int>)Win32Com.Slot(writer, SinkWriter.AddStream))(writer, output, &stream);
			Win32Com.Release(output);

			var input = MediaFoundation.CreateMediaType(MFVideoFormat_RGB32);
			MediaFoundation.SetUInt32(input, MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive);
			MediaFoundation.SetUInt64(input, MF_MT_FRAME_SIZE, size);
			MediaFoundation.SetUInt64(input, MF_MT_FRAME_RATE, frameRate);
			MediaFoundation.SetUInt64(input, MF_MT_PIXEL_ASPECT_RATIO, WindowsVideoPixels.Pack(1, 1));
			// Top-down rows (RGB defaults to bottom-up in Media Foundation).
			MediaFoundation.SetUInt32(input, MF_MT_DEFAULT_STRIDE, (uint)(Width * 4));
			if (hr >= 0)
				hr = ((delegate* unmanaged[Stdcall]<nint, uint, nint, nint, int>)Win32Com.Slot(writer, SinkWriter.SetInputMediaType))(writer, stream, input, 0);
			Win32Com.Release(input);
			if (hr >= 0)
				hr = Win32Com.Call(writer, SinkWriter.BeginWriting);
			if (hr < 0)
			{
				Win32Com.Release(writer);
				throw new InvalidOperationException($"The recording couldn't start (0x{hr:X8}); the encoder may not support {Width} × {Height}.");
			}
			_writer = writer;
			_recordingPath = path;
			_recordingStart = -1;
		}
	}

	void WriteRecording(byte[] pixels, long timestamp)
	{
		lock (_recordingLock)
		{
			if (_writer == 0)
				return;
			if (_recordingStart < 0)
				_recordingStart = timestamp;
			var time = timestamp - _recordingStart;
			nint buffer = 0;
			if (MediaFoundation.MFCreateMemoryBuffer((uint)pixels.Length, &buffer) < 0)
				return;
			byte* data = null;
			uint max = 0;
			uint length = 0;
			if (((delegate* unmanaged[Stdcall]<nint, byte**, uint*, uint*, int>)Win32Com.Slot(buffer, MediaBuffer.Lock))(buffer, &data, &max, &length) >= 0)
			{
				pixels.AsSpan().CopyTo(new Span<byte>(data, pixels.Length));
				Win32Com.Call(buffer, MediaBuffer.Unlock);
				Win32Com.Call(buffer, MediaBuffer.SetCurrentLength, pixels.Length);
				nint sample = 0;
				if (MediaFoundation.MFCreateSample(&sample) >= 0)
				{
					Win32Com.Call(sample, Sample.AddBuffer, buffer);
					((delegate* unmanaged[Stdcall]<nint, long, int>)Win32Com.Slot(sample, Sample.SetSampleTime))(sample, time);
					((delegate* unmanaged[Stdcall]<nint, long, int>)Win32Com.Slot(sample, Sample.SetSampleDuration))(sample, (long)(10_000_000 / Math.Max(1, FrameRate)));
					((delegate* unmanaged[Stdcall]<nint, uint, nint, int>)Win32Com.Slot(_writer, SinkWriter.WriteSample))(_writer, 0, sample);
					Win32Com.Release(sample);
				}
			}
			Win32Com.Release(buffer);
			_lastTimestamp = time;
		}
	}

	/// <summary>Finishes the recording: its path and length.</summary>
	public (string Path, TimeSpan Duration) StopRecording()
	{
		lock (_recordingLock)
		{
			if (_writer == 0 || _recordingPath is not { } path)
				throw new InvalidOperationException("No recording is running.");
			var hr = Win32Com.Call(_writer, SinkWriter.Finalize);
			Win32Com.Release(_writer);
			_writer = 0;
			_recordingPath = null;
			if (hr < 0)
				throw new InvalidOperationException($"The recording couldn't be finished (0x{hr:X8}).");
			return (path, TimeSpan.FromTicks(_lastTimestamp));
		}
	}

	public void Dispose()
	{
		if (_stopping)
			return;
		_stopping = true;
		// ReadSample returns within a frame; then the source can go.
		_thread.Join(2000);
		lock (_recordingLock)
		{
			if (_writer != 0)
			{
				Win32Com.Call(_writer, SinkWriter.Finalize);
				Win32Com.Release(_writer);
				_writer = 0;
			}
		}
		Win32Com.Release(_reader);
		_reader = 0;
		Shutdown(_source);
		_source = 0;
	}
}

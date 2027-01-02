using CoreVideo;
using Metal;
using Microsoft.Maui.Platform.Impeller.Media;

namespace Microsoft.Maui.Platform.Impeller.Apple.Media;

/// <summary>
/// Frames from AVFoundation (an <c>AVPlayerItemVideoOutput</c> or an <c>AVCaptureVideoDataOutput</c>, both delivering
/// Metal-compatible BGRA <see cref="CVPixelBuffer"/>s) for <see cref="ImpellerVideoView"/>. On a Metal frame the buffer is
/// wrapped zero-copy: <see cref="CVMetalTextureCache"/> gives an MTLTexture over the buffer's IOSurface, which Impeller
/// samples directly. Otherwise (snapshots) the pixels are copied and uploaded.
/// </summary>
internal sealed class AppleVideoSource : IImpellerVideoFrameSource, IDisposable
{
	CVPixelBuffer? _buffer;
	long _frame;
	RenderSizeI _frameSize;

	// The texture path: the cache, and the wrapped image of the frame last drawn with what keeps it valid.
	CVMetalTextureCache? _cache;
	RenderImage? _gpuImage;
	CVMetalTexture? _gpuTexture;
	CVPixelBuffer? _gpuBuffer;
	long _gpuFrame = -1;

	RenderImage? _cpuImage;
	long _cpuFrame = -1;
	bool _disposed;
	bool _logged;

	public event EventHandler? FrameAvailable;
	// Always readable, so this never fires.
	public event EventHandler? ReadableChanged
	{
		add { }
		remove { }
	}

	public RenderSizeI FrameSize => _frameSize;

	public int Rotation { get; set; }

	public bool IsMirrored { get; set; }

	// AVFoundation hands over the pixels of everything it plays (FairPlay content aside, which isn't supported).
	public bool IsReadable => true;

	/// <summary>Takes ownership of <paramref name="buffer"/> as the newest frame (main thread) and tells the nodes.</summary>
	public void SetFrame(CVPixelBuffer buffer)
	{
		if (_disposed)
		{
			buffer.Dispose();
			return;
		}
		// The previous buffer stays alive while a drawn texture refers to it (_gpuBuffer); otherwise it goes now.
		if (_buffer is not null && !ReferenceEquals(_buffer, _gpuBuffer))
			_buffer.Dispose();
		_buffer = buffer;
		_frame++;
		_frameSize = new RenderSizeI((int)buffer.Width, (int)buffer.Height);
		FrameAvailable?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>Forgets the current frame (a new source is opening).</summary>
	public void Clear()
	{
		if (_buffer is not null && !ReferenceEquals(_buffer, _gpuBuffer))
			_buffer.Dispose();
		_buffer = null;
		_frame++;
		_frameSize = RenderSizeI.Empty;
		_cpuImage?.Dispose();
		_cpuImage = null;
		FrameAvailable?.Invoke(this, EventArgs.Empty);
	}

	public RenderImage? AcquireFrame(IImpellerGpuFrame? gpu, RenderSizeI targetPixels)
	{
		if (_buffer is not { } buffer || _disposed)
			return null;
		return gpu is AppleMetalFrame metal ? AcquireTexture(metal, buffer) : AcquirePixels(buffer);
	}

	RenderImage? AcquireTexture(AppleMetalFrame gpu, CVPixelBuffer buffer)
	{
		// Unchanged since the last draw (paused, or a redraw for something else): the wrapped image is still valid.
		if (_gpuImage is not null && _gpuFrame == _frame)
			return _gpuImage;
		if (_cache is null && MTLDevice.SystemDefault is { } device)
			_cache = CVMetalTextureCache.FromDevice(device);
		if (_cache is null)
			return AcquirePixels(buffer);

		var width = (int)buffer.Width;
		var height = (int)buffer.Height;
		var texture = _cache.TextureFromImage(buffer, MTLPixelFormat.BGRA8Unorm, width, height, 0, out var status);
		if (texture?.Texture is not { } mtl || status != CVReturn.Success)
		{
			texture?.Dispose();
			Log($"Metal texture import failed ({status}), copying pixels");
			return AcquirePixels(buffer);
		}
		var image = gpu.Wrap(new ImpellerExternalTexture(ImpellerExternalTextureKind.Metal, mtl.Handle, width, height, IsBgra: true));
		if (image is null)
		{
			texture.Dispose();
			Log("Metal texture wrap failed, copying pixels");
			return AcquirePixels(buffer);
		}
		Log("Metal texture (zero-copy)");

		// The previous frame's texture: Impeller retains the MTLTexture while command buffers sample it, so the cache
		// entry and the buffer can go now (the buffer unless it's still the current one).
		_gpuImage?.Dispose();
		_gpuTexture?.Dispose();
		if (_gpuBuffer is not null && !ReferenceEquals(_gpuBuffer, buffer) && !ReferenceEquals(_gpuBuffer, _buffer))
			_gpuBuffer.Dispose();
		_cache.Flush(CVOptionFlags.None);
		_gpuImage = image;
		_gpuTexture = texture;
		_gpuBuffer = buffer;
		_gpuFrame = _frame;
		return image;
	}

	unsafe RenderImage? AcquirePixels(CVPixelBuffer buffer)
	{
		if (_cpuImage is not null && _cpuFrame == _frame)
			return _cpuImage;
		if (buffer.PixelFormatType != CVPixelFormatType.CV32BGRA)
			return _cpuImage;
		if (buffer.Lock(CVPixelBufferLock.ReadOnly) != CVReturn.Success)
			return _cpuImage;
		try
		{
			var width = (int)buffer.Width;
			var height = (int)buffer.Height;
			var stride = (int)buffer.BytesPerRow;
			var pixels = new byte[width * height * 4];
			var source = (byte*)buffer.BaseAddress;
			for (var y = 0; y < height; y++)
			{
				var row = source + y * stride;
				var o = y * width * 4;
				for (var x = 0; x < width; x++)
				{
					var i = x * 4;
					pixels[o + i] = row[i + 2];
					pixels[o + i + 1] = row[i + 1];
					pixels[o + i + 2] = row[i];
					pixels[o + i + 3] = row[i + 3];
				}
			}
			Log("CPU upload (BGRA to RGBA)");
			_cpuImage?.Dispose();
			_cpuImage = RenderImage.FromPixels(width, height, pixels);
			_cpuFrame = _frame;
			return _cpuImage;
		}
		finally
		{
			buffer.Unlock(CVPixelBufferLock.ReadOnly);
		}
	}

	void Log(string path)
	{
		if (_logged)
			return;
		_logged = true;
		Console.WriteLine($"[maui-impeller] video: {path}");
	}

	// Everything AVFoundation plays is readable, so there is no overlay fallback.
	public IImpellerNativeView? CreateOverlay() => null;

	public void Dispose()
	{
		if (_disposed)
			return;
		_disposed = true;
		_gpuImage?.Dispose();
		_gpuImage = null;
		_gpuTexture?.Dispose();
		_gpuTexture = null;
		if (_gpuBuffer is not null && !ReferenceEquals(_gpuBuffer, _buffer))
			_gpuBuffer.Dispose();
		_gpuBuffer = null;
		_cache?.Dispose();
		_cache = null;
		_buffer?.Dispose();
		_buffer = null;
		_cpuImage?.Dispose();
		_cpuImage = null;
		FrameAvailable = null;
	}
}

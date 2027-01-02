using CoreVideo;
using Metal;
using Microsoft.Maui.Platform.Skia.Media;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia.Apple.Media;

/// <summary>
/// Frames from AVFoundation (an <c>AVPlayerItemVideoOutput</c> or an <c>AVCaptureVideoDataOutput</c>, both delivering
/// Metal-compatible BGRA <see cref="CVPixelBuffer"/>s) for <see cref="SkiaVideoView"/>. On a Metal frame the buffer is
/// wrapped zero-copy: <see cref="CVMetalTextureCache"/> gives an MTLTexture over the buffer's IOSurface, which Skia wraps
/// as a texture on the host's context. With no GPU frame (snapshots) the pixels are copied into a CPU image.
/// </summary>
internal sealed class AppleVideoSource : ISkiaVideoFrameSource, IDisposable
{
	CVPixelBuffer? _buffer;
	long _frame;
	SKSizeI _frameSize;

	// The texture path: the cache (per device), and the wrapped image of the frame last drawn with what keeps it valid.
	CVMetalTextureCache? _cache;
	IMTLDevice? _cacheDevice;
	SKImage? _gpuImage;
	CVMetalTexture? _gpuTexture;
	CVPixelBuffer? _gpuBuffer;
	long _gpuFrame = -1;
	int _gpuGeneration;

	SKImage? _cpuImage;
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

	public SKSizeI FrameSize => _frameSize;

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
		_frameSize = new SKSizeI((int)buffer.Width, (int)buffer.Height);
		FrameAvailable?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>Forgets the current frame (a new source is opening).</summary>
	public void Clear()
	{
		if (_buffer is not null && !ReferenceEquals(_buffer, _gpuBuffer))
			_buffer.Dispose();
		_buffer = null;
		_frame++;
		_frameSize = SKSizeI.Empty;
		_cpuImage?.Dispose();
		_cpuImage = null;
		FrameAvailable?.Invoke(this, EventArgs.Empty);
	}

	public SKImage? AcquireFrame(ISkiaGpuFrame? gpu, SKSizeI targetPixels)
	{
		if (_buffer is not { } buffer || _disposed)
			return null;
		return gpu is AppleMetalFrame metal ? AcquireTexture(metal, buffer) : AcquirePixels(buffer);
	}

	SKImage? AcquireTexture(AppleMetalFrame gpu, CVPixelBuffer buffer)
	{
		// Unchanged since the last draw (paused, or a redraw for something else): the wrapped image is still valid.
		if (_gpuImage is not null && _gpuFrame == _frame && _gpuGeneration == gpu.ContextGeneration)
			return _gpuImage;

		if (_cache is null || !ReferenceEquals(_cacheDevice, gpu.Device))
		{
			_cache?.Dispose();
			_cache = CVMetalTextureCache.FromDevice(gpu.Device);
			_cacheDevice = gpu.Device;
		}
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
		var image = gpu.Wrap(new SkiaExternalTexture(SkiaExternalTextureKind.Metal, mtl.Handle, width, height, SKColorType.Bgra8888));
		if (image is null)
		{
			texture.Dispose();
			Log("Metal texture wrap failed, copying pixels");
			return AcquirePixels(buffer);
		}
		Log("Metal texture (zero-copy)");

		// The previous frame's texture was sampled by earlier command buffers: release it (and its buffer, unless it is
		// still the current one) once this frame's work has completed.
		var oldImage = _gpuImage;
		var oldTexture = _gpuTexture;
		var oldBuffer = _gpuBuffer;
		if (oldImage is not null || oldTexture is not null || oldBuffer is not null)
		{
			gpu.OnCompleted(() =>
			{
				oldImage?.Dispose();
				oldTexture?.Dispose();
				if (oldBuffer is not null && !ReferenceEquals(oldBuffer, _buffer) && !ReferenceEquals(oldBuffer, _gpuBuffer))
					oldBuffer.Dispose();
				_cache?.Flush(CVOptionFlags.None);
			});
		}
		_gpuImage = image;
		_gpuTexture = texture;
		_gpuBuffer = buffer;
		_gpuFrame = _frame;
		_gpuGeneration = gpu.ContextGeneration;
		return image;
	}

	SKImage? AcquirePixels(CVPixelBuffer buffer)
	{
		if (_cpuImage is not null && _cpuFrame == _frame)
			return _cpuImage;
		if (buffer.PixelFormatType != CVPixelFormatType.CV32BGRA)
			return _cpuImage;
		if (buffer.Lock(CVPixelBufferLock.ReadOnly) != CVReturn.Success)
			return _cpuImage;
		try
		{
			var info = new SKImageInfo((int)buffer.Width, (int)buffer.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
			var image = SKImage.FromPixelCopy(info, buffer.BaseAddress, (int)buffer.BytesPerRow);
			if (image is null)
				return _cpuImage;
			_cpuImage?.Dispose();
			_cpuImage = image;
			_cpuFrame = _frame;
			return image;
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
		Console.WriteLine($"[maui-skia] video: {path}");
	}

	// Everything AVFoundation plays is readable, so there is no overlay fallback.
	public ISkiaNativeView? CreateOverlay() => null;

	public void Dispose()
	{
		if (_disposed)
			return;
		_disposed = true;
		// A command buffer still in flight retains the MTLTextures it samples, so everything can go now.
		_gpuImage?.Dispose();
		_gpuImage = null;
		_gpuTexture?.Dispose();
		_gpuTexture = null;
		if (_gpuBuffer is not null && !ReferenceEquals(_gpuBuffer, _buffer))
			_gpuBuffer.Dispose();
		_gpuBuffer = null;
		_buffer?.Dispose();
		_buffer = null;
		_cpuImage?.Dispose();
		_cpuImage = null;
		_cache?.Dispose();
		_cache = null;
		FrameAvailable = null;
	}
}

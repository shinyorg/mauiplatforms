using CoreVideo;
using Metal;
using Microsoft.Maui.Platform.Impeller.Media;

namespace Microsoft.Maui.Platform.Impeller.Apple.Media;

/// <summary>
/// Frames from AVFoundation (an <c>AVPlayerItemVideoOutput</c> or an <c>AVCaptureVideoDataOutput</c>, both delivering
/// BGRA <see cref="CVPixelBuffer"/>s) for <see cref="ImpellerVideoView"/>, uploaded as textures.
/// </summary>
internal sealed class AppleVideoSource : IImpellerVideoFrameSource, IDisposable
{
	CVPixelBuffer? _buffer;
	long _frame;
	RenderSizeI _frameSize;

	// Reserved for zero-copy textures: a buffer a drawn texture still refers to.
	CVPixelBuffer? _gpuBuffer = null;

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

	/// <summary>
	/// The newest frame as an image. Impeller's interop API can't import a Metal texture yet, so the BGRA pixels are
	/// copied (swizzled to RGBA) and uploaded once per new frame; zero-copy CVMetalTextureCache import comes with the
	/// native build's texture-import patch.
	/// </summary>
	public RenderImage? AcquireFrame(IImpellerGpuFrame? gpu, RenderSizeI targetPixels)
	{
		if (_buffer is not { } buffer || _disposed)
			return null;
		return AcquirePixels(buffer);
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
		if (_gpuBuffer is not null && !ReferenceEquals(_gpuBuffer, _buffer))
			_gpuBuffer.Dispose();
		_gpuBuffer = null;
		_buffer?.Dispose();
		_buffer = null;
		_cpuImage?.Dispose();
		_cpuImage = null;
		FrameAvailable = null;
	}
}

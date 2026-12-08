using Microsoft.Maui.Platform.Skia.Windows.Interop;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia.Windows.Rendering;

/// <summary>
/// The fallback that always works: Skia draws into a CPU bitmap laid out as a top-down 32-bit DIB (BGRA, premultiplied,
/// which GDI ignores the alpha of), copied to the window's paint DC with SetDIBitsToDevice.
/// </summary>
sealed unsafe class RasterRenderer : IWindowsRenderer
{
	SKSurface? _surface;
	int _width;
	int _height;

	public WindowsRendererKind Kind => WindowsRendererKind.Raster;

	public void Resize(int width, int height)
	{
		if (width == _width && height == _height)
			return;
		_surface?.Dispose();
		_surface = null;
		_width = width;
		_height = height;
	}

	public bool Render(SkiaRoot root, nint hdc, int width, int height)
	{
		if (width <= 0 || height <= 0 || hdc == 0)
			return true;
		Resize(width, height);
		_surface ??= SKSurface.Create(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
		if (_surface is null)
			return true;

		root.RenderFrame(_surface.Canvas);
		_surface.Flush();

		using var pixels = _surface.PeekPixels();
		if (pixels is null)
			return true;
		var header = new BITMAPINFOHEADER
		{
			Size = (uint)sizeof(BITMAPINFOHEADER),
			Width = width,
			// Negative: rows run top-down, as Skia's do.
			Height = -height,
			Planes = 1,
			BitCount = 32,
			Compression = WinApi.BI_RGB,
		};
		Gdi32.SetDIBitsToDevice(hdc, 0, 0, (uint)width, (uint)height, 0, 0, 0, (uint)height, (void*)pixels.GetPixels(), &header, WinApi.DIB_RGB_COLORS);
		// Nothing here waits for the display, so pace frames to its refresh (one DWM composition), as a vsynced swap would.
		Dwmapi.DwmFlush();
		return true;
	}

	public void Dispose()
	{
		_surface?.Dispose();
		_surface = null;
	}
}

using Microsoft.Maui.Platform.Skia.Windows.Interop;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia.Windows.Rendering;

/// <summary>
/// The fallback that always works: Skia draws into a CPU bitmap laid out as a top-down 32-bit DIB (BGRA, premultiplied,
/// which GDI ignores the alpha of), copied to the window's paint DC with SetDIBitsToDevice. The bitmap keeps the last
/// frame, so each paint draws only the scene's damage into it.
/// </summary>
sealed unsafe class RasterRenderer : IWindowsRenderer
{
	// The window's last frame: only the damage is drawn into it, then it is copied whole to the paint DC.
	readonly SkiaRetainedSurface _retained = new() { ColorType = SKColorType.Bgra8888 };

	public WindowsRendererKind Kind => WindowsRendererKind.Raster;

	// The retained surface follows the size Render is given.
	public void Resize(int width, int height)
	{
	}

	public bool Render(SkiaRoot root, nint hdc, int width, int height)
	{
		if (width <= 0 || height <= 0 || hdc == 0)
			return true;
		var surface = _retained.Acquire(width, height, SKSurface.Create, out var preserved);
		if (surface is null)
			return true;

		// A paint with no damage still copies: Windows asks for one when part of the window was uncovered.
		WindowsRenderers.DrawRetained(root, _retained, surface, preserved);

		using var pixels = surface.PeekPixels();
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
		_retained.Dispose();
	}
}

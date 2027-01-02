using System.Drawing;
using GdiGraphics = System.Drawing.Graphics;
using PixelFormat = System.Drawing.Imaging.PixelFormat;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.Versioning;
using Microsoft.Maui.Platform.MauiGraphics.Windows.Interop;

namespace Microsoft.Maui.Platform.MauiGraphics.Windows.Rendering;

/// <summary>How a window's scene reaches the screen.</summary>
public enum WindowsRendererKind
{
	/// <summary>Microsoft.Maui.Graphics' ICanvas over GDI+ (<see cref="GdiCanvas"/>), blitted with SetDIBitsToDevice.</summary>
	GdiPlus,
}

/// <summary>Draws one window: the host calls <see cref="Render"/> from WM_PAINT and <see cref="Resize"/> from WM_SIZE (both on the UI thread).</summary>
interface IWindowsRenderer : IDisposable
{
	WindowsRendererKind Kind { get; }

	/// <summary>The client area changed size, in pixels (never zero: a minimized window is not resized).</summary>
	void Resize(int width, int height);

	/// <summary>Draws a frame of <paramref name="root"/> over the client area and copies it to the paint DC <paramref name="hdc"/>.</summary>
	bool Render(MgRoot root, nint hdc, int width, int height);
}

static class WindowsRenderers
{
	public static IWindowsRenderer Create(nint hwnd, int width, int height)
	{
		Log("Drawing through Microsoft.Maui.Graphics on GDI+.");
		return new GdiRenderer();
	}

	public static void Log(string message) => Console.Error.WriteLine("[maui-mg] " + message);
}

/// <summary>
/// The scene recorded and played through <see cref="GdiCanvas"/> into a 32-bit premultiplied bitmap the window keeps
/// (so frames repaint only their damage), then copied to the window's paint DC with SetDIBitsToDevice.
/// </summary>
[SupportedOSPlatform("windows")]
sealed unsafe class GdiRenderer : IWindowsRenderer
{
	Bitmap? _bitmap;
	int _width;
	int _height;
	bool _valid;

	public WindowsRendererKind Kind => WindowsRendererKind.GdiPlus;

	public void Resize(int width, int height)
	{
		if (width == _width && height == _height)
			return;
		_bitmap?.Dispose();
		_bitmap = null;
		_width = width;
		_height = height;
	}

	public bool Render(MgRoot root, nint hdc, int width, int height)
	{
		if (width <= 0 || height <= 0 || hdc == 0)
			return true;
		Resize(width, height);
		if (_bitmap is null)
		{
			_bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
			_valid = false;
		}
		RenderPicture picture;
		using (var recorder = new MgCanvas(RenderRect.Create(width, height)))
		{
			root.RenderFrameRetained(recorder, _valid);
			picture = recorder.EndRecording();
		}
		using (var graphics = GdiGraphics.FromImage(_bitmap))
		{
			graphics.SmoothingMode = SmoothingMode.AntiAlias;
			graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
			new MgCanvasPlayer(new GdiCanvas(graphics), MgGraphics.Platform).Play(picture);
		}
		_valid = true;

		var data = _bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
		try
		{
			var header = new BITMAPINFOHEADER
			{
				Size = (uint)sizeof(BITMAPINFOHEADER),
				Width = width,
				// Negative: rows run top-down, as the bitmap's do.
				Height = -height,
				Planes = 1,
				BitCount = 32,
				Compression = WinApi.BI_RGB,
			};
			Gdi32.SetDIBitsToDevice(hdc, 0, 0, (uint)width, (uint)height, 0, 0, 0, (uint)height, (void*)data.Scan0, &header, WinApi.DIB_RGB_COLORS);
		}
		finally
		{
			_bitmap.UnlockBits(data);
		}
		// Nothing here waits for the display, so pace frames to its refresh (one DWM composition).
		Dwmapi.DwmFlush();
		return true;
	}

	public void Dispose()
	{
		_bitmap?.Dispose();
		_bitmap = null;
	}
}

namespace Microsoft.Maui.Platform.Skia.Windows.Rendering;

/// <summary>How a window's scene reaches the screen.</summary>
public enum WindowsRendererKind
{
	/// <summary>Skia Ganesh on Direct3D 12, a flip-model DXGI swap chain per window.</summary>
	Direct3D12,
	/// <summary>Skia Ganesh on desktop OpenGL through WGL, a double-buffered pixel format per window.</summary>
	OpenGl,
	/// <summary>Skia's CPU rasterizer, blitted to the window with SetDIBitsToDevice.</summary>
	Raster,
}

/// <summary>
/// Draws one window: the host calls <see cref="Render"/> from WM_PAINT and <see cref="Resize"/> from WM_SIZE (both on
/// the UI thread). A GPU renderer that fails at runtime (device removed) returns false and the host replaces it with
/// the raster one.
/// </summary>
interface IWindowsRenderer : IDisposable
{
	WindowsRendererKind Kind { get; }

	/// <summary>The client area changed size, in pixels (never zero: a minimized window is not resized).</summary>
	void Resize(int width, int height);

	/// <summary>
	/// Draws a frame of <paramref name="root"/> over the whole client area (<paramref name="width"/> by
	/// <paramref name="height"/> pixels) and presents it. <paramref name="hdc"/> is the paint DC (BeginPaint), which
	/// only the raster renderer uses.
	/// </summary>
	bool Render(SkiaRoot root, nint hdc, int width, int height);
}

static class WindowsRenderers
{
	/// <summary>
	/// The renderer for a new window: Direct3D 12, else OpenGL, else the CPU. MAUI_SKIA_RENDERER (d3d12, gl or
	/// raster) forces one (falling back the same way when it can't start), for testing and for machines with broken
	/// drivers.
	/// </summary>
	public static IWindowsRenderer Create(nint hwnd, int width, int height)
	{
		var forced = Environment.GetEnvironmentVariable("MAUI_SKIA_RENDERER")?.Trim().ToLowerInvariant();
		var order = forced switch
		{
			"raster" or "cpu" => new[] { WindowsRendererKind.Raster },
			"gl" or "opengl" => [WindowsRendererKind.OpenGl, WindowsRendererKind.Raster],
			_ => [WindowsRendererKind.Direct3D12, WindowsRendererKind.OpenGl, WindowsRendererKind.Raster],
		};
		foreach (var kind in order)
		{
			var renderer = TryCreate(kind, hwnd, width, height);
			if (renderer is not null)
			{
				Log($"Drawing with {kind}.");
				return renderer;
			}
		}
		return new RasterRenderer();
	}

	static IWindowsRenderer? TryCreate(WindowsRendererKind kind, nint hwnd, int width, int height)
	{
		try
		{
			return kind switch
			{
				WindowsRendererKind.Direct3D12 => D3D12Renderer.TryCreate(hwnd, width, height),
				WindowsRendererKind.OpenGl => WglRenderer.TryCreate(hwnd),
				_ => new RasterRenderer(),
			};
		}
		catch (Exception ex)
		{
			Log($"{kind} is unavailable: {ex.Message}");
			return null;
		}
	}

	public static void Log(string message) => Console.Error.WriteLine("[maui-skia] " + message);
}

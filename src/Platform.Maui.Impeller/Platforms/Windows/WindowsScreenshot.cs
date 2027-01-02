using System.Runtime.InteropServices;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Media;
using Microsoft.Maui.Platform.Impeller;

namespace Microsoft.Maui.Platform.Impeller.Windows;

/// <summary>The window a screenshot captures (the one in front), and running the capture on the UI thread.</summary>
static partial class ScreenshotWindows
{
	[LibraryImport("user32.dll")]
	private static partial nint GetForegroundWindow();

	/// <summary>The app's window in the foreground, else its first; null before one has opened.</summary>
	public static WindowsImpellerWindowHost? Active()
	{
		if (IPlatformApplication.Current is not ImpellerMauiApplication app)
			return null;
		var hosts = app.Windows
			.Select(w => (w.Handler?.PlatformView as ImpellerRoot)?.Host)
			.OfType<WindowsImpellerWindowHost>()
			.ToList();
		var foreground = GetForegroundWindow();
		return hosts.FirstOrDefault(h => h.Hwnd == foreground) ?? hosts.FirstOrDefault();
	}

	/// <summary>Runs <paramref name="work"/> on the UI thread, after the message being handled now.</summary>
	public static Task<T> PostAsync<T>(Func<T> work)
	{
		var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
		WindowsPlatform.Post(() =>
		{
			try
			{
				completion.TrySetResult(work());
			}
			catch (Exception ex)
			{
				completion.TrySetException(ex);
			}
		});
		return completion.Task;
	}

	/// <summary>Runs <paramref name="work"/> on the UI thread: at once when called there.</summary>
	public static Task<T> OnUiThreadAsync<T>(Func<T> work)
	{
		if (!WindowsPlatform.IsUiThread)
			return PostAsync(work);
		try
		{
			return Task.FromResult(work());
		}
		catch (Exception ex)
		{
			return Task.FromException<T>(ex);
		}
	}
}

/// <summary>
/// Essentials' screenshots on this host (the host registers them; Platform.Maui.Drawn.Essentials has the rest): the
/// app's own window, drawn by Impeller off screen (<see cref="ImpellerRoot.Snapshot"/>) rather than read back from the
/// screen: the pixels are exactly the app's, whatever overlaps the window, and also while the window is minimized or
/// hidden. A view (VisualElement.CaptureAsync) is the window's snapshot cut to the view's bounds. PNG through the
/// core's encoder, JPEG through the host's image codec.
/// </summary>
sealed class WindowsScreenshot : IScreenshot, IViewScreenshot
{
	public bool IsCaptureSupported => true;

	public Task<IScreenshotResult> CaptureAsync() => ScreenshotWindows.OnUiThreadAsync<IScreenshotResult>(() =>
	{
		var root = ScreenshotWindows.Active()?.Root ?? throw new InvalidOperationException("The app has no window to capture yet.");
		var bitmap = root.Snapshot() ?? throw new InvalidOperationException("The window couldn't be drawn off screen.");
		return new BitmapScreenshotResult(bitmap);
	});

	public Task<IScreenshotResult?> CaptureViewAsync(object platformView)
	{
		if (platformView is not ImpellerView view)
			return Task.FromResult<IScreenshotResult?>(null);
		return ScreenshotWindows.OnUiThreadAsync<IScreenshotResult?>(() => Capture(view));
	}

	static IScreenshotResult? Capture(ImpellerView view)
	{
		if (view.Root is not { } root)
			return null;
		var scale = root.Host.Scale;
		if (root.Snapshot(scale) is not { } window)
			return null;
		var bounds = view.BoundsInRoot();
		var left = Math.Clamp((int)Math.Round(bounds.Left * scale), 0, window.Width);
		var top = Math.Clamp((int)Math.Round(bounds.Top * scale), 0, window.Height);
		var right = Math.Clamp((int)Math.Round(bounds.Right * scale), 0, window.Width);
		var bottom = Math.Clamp((int)Math.Round(bounds.Bottom * scale), 0, window.Height);
		if (right <= left || bottom <= top)
			return null;
		var area = new RenderBitmap(right - left, bottom - top);
		for (var y = 0; y < area.Height; y++)
			Array.Copy(window.Pixels, ((top + y) * window.Width + left) * 4, area.Pixels, y * area.RowBytes, area.RowBytes);
		return new BitmapScreenshotResult(area);
	}
}

sealed class BitmapScreenshotResult(RenderBitmap bitmap) : IScreenshotResult
{
	public int Width => bitmap.Width;

	public int Height => bitmap.Height;

	public Task<Stream> OpenReadAsync(ScreenshotFormat format = ScreenshotFormat.Png, int quality = 100)
		=> Task.FromResult<Stream>(new MemoryStream(Encode(format, quality), writable: false));

	public Task CopyToAsync(Stream destination, ScreenshotFormat format = ScreenshotFormat.Png, int quality = 100)
	{
		ArgumentNullException.ThrowIfNull(destination);
		return destination.WriteAsync(Encode(format, quality)).AsTask();
	}

	byte[] Encode(ScreenshotFormat format, int quality)
	{
		if (format != ScreenshotFormat.Jpeg)
			return bitmap.EncodePng();
		return ImpellerImaging.Codec?.Encode(bitmap, RenderImageFormat.Jpeg, Math.Clamp(quality, 0, 100))
			?? throw new NotSupportedException("This host can't encode JPEG; use ScreenshotFormat.Png.");
	}
}

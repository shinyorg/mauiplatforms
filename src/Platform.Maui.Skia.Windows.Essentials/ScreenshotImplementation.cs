using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Media;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Windows;
using SkiaSharp;

namespace Microsoft.Maui.Essentials.Skia.Windows;

/// <summary>The app's windows on this host: the one in front, and running work on the UI thread.</summary>
static class AppWindows
{
	/// <summary>The app's window in the foreground, else its first; null before one has opened.</summary>
	public static WindowsSkiaWindowHost? Active()
	{
		if (IPlatformApplication.Current is not SkiaMauiApplication app)
			return null;
		var hosts = app.Windows
			.Select(w => (w.Handler?.PlatformView as SkiaRoot)?.Host)
			.OfType<WindowsSkiaWindowHost>()
			.ToList();
		var foreground = EssentialsInterop.GetForegroundWindow();
		return hosts.FirstOrDefault(h => h.Hwnd == foreground) ?? hosts.FirstOrDefault();
	}

	/// <summary>The window to own a dialog (0: none).</summary>
	public static nint OwnerHandle => Active()?.Hwnd ?? 0;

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
/// Screenshots of the app's own window, drawn by Skia off screen (<see cref="SkiaRoot.Snapshot"/>) rather than read
/// back from the screen: the pixels are exactly the app's, whatever overlaps the window, whichever GPU renderer draws it,
/// and also while the window is minimized or hidden. A view (VisualElement.CaptureAsync) is the window's snapshot cut
/// to the view's bounds. PNG and JPEG through SkiaSharp.
/// </summary>
sealed class ScreenshotImplementation : IScreenshot, IViewScreenshot
{
	public bool IsCaptureSupported => true;

	public Task<IScreenshotResult> CaptureAsync() => AppWindows.OnUiThreadAsync<IScreenshotResult>(() =>
	{
		var root = AppWindows.Active()?.Root ?? throw new InvalidOperationException("The app has no window to capture yet.");
		return new SkiaScreenshotResult(root.Snapshot());
	});

	public Task<IScreenshotResult?> CaptureViewAsync(object platformView)
	{
		if (platformView is not SkiaView view)
			return Task.FromResult<IScreenshotResult?>(null);
		return AppWindows.OnUiThreadAsync<IScreenshotResult?>(() => Capture(view));
	}

	static IScreenshotResult? Capture(SkiaView view)
	{
		if (view.Root is not { } root)
			return null;
		var scale = root.Host.Scale;
		using var window = root.Snapshot(scale);
		var bounds = view.BoundsInRoot();
		var area = SKRectI.Intersect(
			new SKRectI(0, 0, window.Width, window.Height),
			SKRectI.Round(new SKRect((float)(bounds.Left * scale), (float)(bounds.Top * scale), (float)(bounds.Right * scale), (float)(bounds.Bottom * scale))));
		if (area.Width <= 0 || area.Height <= 0)
			return null;
		var image = window.Subset(area);
		return image is null ? null : new SkiaScreenshotResult(image);
	}
}

sealed class SkiaScreenshotResult(SKImage image) : IScreenshotResult
{
	public int Width => image.Width;

	public int Height => image.Height;

	public Task<Stream> OpenReadAsync(ScreenshotFormat format = ScreenshotFormat.Png, int quality = 100)
		=> Task.FromResult<Stream>(new MemoryStream(Encode(format, quality), writable: false));

	public Task CopyToAsync(Stream destination, ScreenshotFormat format = ScreenshotFormat.Png, int quality = 100)
	{
		ArgumentNullException.ThrowIfNull(destination);
		return destination.WriteAsync(Encode(format, quality)).AsTask();
	}

	byte[] Encode(ScreenshotFormat format, int quality)
	{
		var encoding = format == ScreenshotFormat.Jpeg ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png;
		using var data = image.Encode(encoding, Math.Clamp(quality, 0, 100))
			?? throw new InvalidOperationException($"Skia couldn't encode the screenshot as {format}.");
		return data.ToArray();
	}
}

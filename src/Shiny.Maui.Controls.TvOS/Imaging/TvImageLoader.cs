using Foundation;
using Microsoft.Maui.Controls;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>Loads artwork for the native controls (cards, shelves, the guide's channel logos).</summary>
public interface ITvImageLoader
{
    /// <summary>The image if it's already in memory: lets a recycled cell show it without a flash.</summary>
    UIImage? GetCached(string source);

    /// <summary>
    /// Loads <paramref name="source"/>: an http(s) URL, an absolute file path, or the name of an image in the app
    /// bundle. Null when it can't be loaded.
    /// </summary>
    Task<UIImage?> LoadAsync(string source, CancellationToken cancellationToken = default);
}

/// <summary>The default <see cref="ITvImageLoader"/>: NSCache in memory, NSUrlSession for the network, one request per URL at a time.</summary>
public class TvImageLoader : ITvImageLoader
{
    readonly NSCache cache = new() { CountLimit = 400 };
    readonly Dictionary<string, Task<UIImage?>> inFlight = [];
    readonly object gate = new();

    public UIImage? GetCached(string source) => cache.ObjectForKey(new NSString(source)) as UIImage;

    public Task<UIImage?> LoadAsync(string source, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(source))
            return Task.FromResult<UIImage?>(null);
        if (GetCached(source) is { } cached)
            return Task.FromResult<UIImage?>(cached);

        lock (gate)
        {
            if (inFlight.TryGetValue(source, out var running))
                return running;
            var task = LoadCoreAsync(source);
            inFlight[source] = task;
            return task;
        }
    }

    async Task<UIImage?> LoadCoreAsync(string source)
    {
        try
        {
            var image = await FetchAsync(source).ConfigureAwait(false);
            if (image != null)
                cache.SetObjectforKey(image, new NSString(source));
            return image;
        }
        catch
        {
            return null;
        }
        finally
        {
            lock (gate)
                inFlight.Remove(source);
        }
    }

    protected virtual async Task<UIImage?> FetchAsync(string source)
    {
        if (source.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || source.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            var url = NSUrl.FromString(source);
            if (url == null)
                return null;
            var result = await NSUrlSession.SharedSession.CreateDataTaskAsync(url).ConfigureAwait(false);
            return result.Data == null ? null : Decode(result.Data);
        }

        if (Path.IsPathRooted(source))
            return File.Exists(source) ? UIImage.FromFile(source) : null;

        return UIImage.FromBundle(source) ?? UIImage.FromFile(source);
    }

    // decoded off the main thread, ready to draw: scrolling a shelf doesn't decode on the main thread
    static UIImage? Decode(NSData data)
    {
        var image = UIImage.LoadFromData(data);
        if (image == null)
            return null;
        try
        {
            return image.GetImageByPreparingForDisplay() ?? image;
        }
        catch (UIKitThreadAccessException)
        {
            // Debug builds check UIKit calls for the main thread and the binding flags this one, although UIKit allows
            // it on any thread: without this every network image failed to load in Debug
            return image;
        }
    }
}

/// <summary>Turns MAUI image sources into the strings <see cref="ITvImageLoader"/> takes.</summary>
public static class TvImageSources
{
    /// <summary>A URL or file name for <paramref name="source"/>, or null for sources the loader can't fetch (streams, fonts).</summary>
    public static string? ToLoaderSource(ImageSource? source) => source switch
    {
        UriImageSource uri => uri.Uri?.ToString(),
        FileImageSource file => file.File,
        _ => null,
    };

    /// <summary>The app's loader (or a shared default before the app is built).</summary>
    public static ITvImageLoader Loader =>
        IPlatformApplication.Current?.Services.GetService(typeof(ITvImageLoader)) as ITvImageLoader ?? Fallback;

    static readonly TvImageLoader Fallback = new();
}

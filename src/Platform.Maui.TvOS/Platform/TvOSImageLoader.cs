using Foundation;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS;

/// <summary>
/// Turns MAUI image sources into UIImages, shared by Image and ImageButton: files from the bundle (or an SF Symbol
/// name, the native icon set on tvOS), streams, and URIs (downloaded once, then kept in a memory cache).
/// </summary>
public static class TvOSImageLoader
{
    static readonly HttpClient Http = new();
    static readonly NSCache Cache = new() { CountLimit = 200 };

    /// <summary>
    /// The image when it can be had without waiting: a file, a symbol or an already downloaded URI. False when the
    /// source has to be loaded with <see cref="LoadAsync"/> (or there is nothing to show: <paramref name="image"/> null).
    /// </summary>
    public static bool TryLoadNow(IImageSource? source, out UIImage? image, out bool isSymbol)
    {
        isSymbol = false;
        image = null;
        switch (source)
        {
            case null:
                return true;
            case IUriImageSource { Uri: { } uri }:
                image = Cache.ObjectForKey(new NSString(uri.AbsoluteUri)) as UIImage;
                return image != null;
            case IFileImageSource { File: { Length: > 0 } fileName }:
                image = UIImage.FromBundle(fileName) ?? UIImage.FromFile(fileName);
                if (image == null)
                {
                    // not in the bundle: an SF Symbol name ("play.fill")
                    image = UIImage.GetSystemImage(fileName, UIImageSymbolConfiguration.Create(64, UIImageSymbolWeight.Semibold));
                    isSymbol = image != null;
                }
                return true;
            case IStreamImageSource:
                return false;
            default:
                return true;
        }
    }

    /// <summary>Loads a URI or stream source (any other source loads at once, as with <see cref="TryLoadNow"/>).</summary>
    public static async Task<UIImage?> LoadAsync(IImageSource? source, CancellationToken cancellationToken = default)
    {
        switch (source)
        {
            case IUriImageSource { Uri: { } uri }:
                var key = new NSString(uri.AbsoluteUri);
                if (Cache.ObjectForKey(key) is UIImage cached)
                    return cached;
                var data = await Http.GetByteArrayAsync(uri, cancellationToken);
                var downloaded = UIImage.LoadFromData(NSData.FromArray(data));
                if (downloaded != null)
                    Cache.SetObjectForKey(downloaded, key);
                return downloaded;
            case IStreamImageSource stream:
                using (var content = await stream.GetStreamAsync(cancellationToken))
                {
                    if (content == null)
                        return null;
                    using var bytes = NSData.FromStream(content);
                    return bytes == null ? null : UIImage.LoadFromData(bytes);
                }
            default:
                TryLoadNow(source, out var image, out _);
                return image;
        }
    }
}

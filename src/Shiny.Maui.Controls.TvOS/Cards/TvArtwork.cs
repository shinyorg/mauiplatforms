using CoreGraphics;
using Foundation;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// Artwork shaped for a card: cropped to the card's aspect (aspect fill) and rounded (or round) in the bitmap
/// itself, so TVUIKit's parallax and specular highlight keep the shape. Shaped images are cached, so a recycled
/// shelf cell shows its artwork at once.
/// </summary>
public static class TvArtwork
{
    static readonly NSCache Shaped = new() { CountLimit = 300 };

    /// <summary>The corner radius a card of <paramref name="shape"/> and <paramref name="size"/> uses.</summary>
    public static nfloat RadiusFor(CardShape shape, CGSize size) =>
        shape == CardShape.Circle ? (nfloat)(Math.Min(size.Width, size.Height) / 2) : (nfloat)TvTheme.Current.CornerRadius;

    /// <summary>A shaped image from the cache, or null.</summary>
    public static UIImage? GetCached(string source, CGSize size, nfloat radius) =>
        Shaped.ObjectForKey(new NSString(Key(source, size, radius))) as UIImage;

    /// <summary>Loads <paramref name="source"/> with the app's <see cref="ITvImageLoader"/> and shapes it (off the main thread).</summary>
    public static async Task<UIImage?> LoadShapedAsync(string source, CGSize size, nfloat radius, CancellationToken cancellationToken = default)
    {
        if (size.Width <= 0 || size.Height <= 0)
            return null;
        var cached = GetCached(source, size, radius);
        if (cached != null)
            return cached;

        var image = await TvImageSources.Loader.LoadAsync(source, cancellationToken).ConfigureAwait(false);
        if (image == null || cancellationToken.IsCancellationRequested)
            return null;

        // UIKit drawing stays on the main thread (Xamarin's UIKit thread checks); at card sizes it's quick
        var rendered = new TaskCompletionSource<UIImage>(TaskCreationOptions.RunContinuationsAsynchronously);
        NSRunLoop.Main.BeginInvokeOnMainThread(() =>
        {
            try
            {
                var shaped = Render(image, size, radius, null, TvScreen.Scale);
                Shaped.SetObjectForKey(shaped, new NSString(Key(source, size, radius)));
                rendered.TrySetResult(shaped);
            }
            catch (Exception ex)
            {
                rendered.TrySetException(ex);
            }
        });
        return await rendered.Task.ConfigureAwait(false);
    }

    /// <summary>The placeholder a card shows while its artwork loads: the theme's raised surface with a soft sheen.</summary>
    public static UIImage Placeholder(CGSize size, nfloat radius)
    {
        var key = new NSString($"placeholder|{size.Width}x{size.Height}|{radius}");
        if (Shaped.ObjectForKey(key) is UIImage cached)
            return cached;
        var image = Render(null, size, radius, TvTheme.ToUI(TvTheme.Current.SurfaceRaised), TvScreen.Scale);
        Shaped.SetObjectForKey(image, key);
        return image;
    }

    /// <summary>Draws <paramref name="source"/> aspect-filled into a <paramref name="size"/> rounded rectangle.</summary>
    public static UIImage Render(UIImage? source, CGSize size, nfloat radius, UIColor? fill, nfloat scale)
    {
        var format = new UIGraphicsImageRendererFormat { Opaque = false, Scale = scale };
        var renderer = new UIGraphicsImageRenderer(size, format);
        return renderer.CreateImage(context =>
        {
            var rect = new CGRect(CGPoint.Empty, size);
            UIBezierPath.FromRoundedRect(rect, radius).AddClip();
            if (fill != null)
            {
                // a soft top-to-bottom sheen, like the TV app's empty artwork
                using var space = CGColorSpace.CreateDeviceRGB();
                fill.SetFill();
                context.FillRect(rect);
                using var lighter = new CGGradient(space, [UIColor.White.ColorWithAlpha(0.08f).CGColor, UIColor.White.ColorWithAlpha(0f).CGColor], [0, 1]);
                context.CGContext.DrawLinearGradient(lighter, CGPoint.Empty, new CGPoint(0, size.Height), CGGradientDrawingOptions.None);
            }
            if (source != null && source.Size.Width > 0 && source.Size.Height > 0)
                source.Draw(AspectFill(source.Size, rect));
        });
    }

    static CGRect AspectFill(CGSize image, CGRect into)
    {
        var scale = Math.Max(into.Width / image.Width, into.Height / image.Height);
        var width = image.Width * scale;
        var height = image.Height * scale;
        return new CGRect(into.X + (into.Width - width) / 2, into.Y + (into.Height - height) / 2, width, height);
    }

    static string Key(string source, CGSize size, nfloat radius) => $"{source}|{size.Width}x{size.Height}|{radius}";
}

static class TvScreen
{
    // read once on the main thread; artwork is shaped off it
    static nfloat scale;

    public static nfloat Scale
    {
        get
        {
            if (scale <= 0 && NSThread.IsMain)
                scale = UIScreen.MainScreen.Scale;
            return scale > 0 ? scale : 1;
        }
    }
}

using System.Runtime.CompilerServices;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS;

// Inside Microsoft.Maui.*, IImage would otherwise mean Microsoft.Maui.IImage (the Image view).
using IImage = Microsoft.Maui.Graphics.IImage;

/// <summary>
/// A Microsoft.Maui.Graphics <see cref="IImage"/> backed by a UIImage: what <see cref="TvOSImageLoadingService"/>
/// hands out on Apple TV, the counterpart of Microsoft.Maui.Graphics' iOS <c>PlatformImage</c> (which has no tvOS build).
/// </summary>
public sealed class TvOSImage : IImage
{
    UIImage? _image;

    public TvOSImage(UIImage image)
    {
        _image = image ?? throw new ArgumentNullException(nameof(image));
    }

    /// <summary>The UIImage behind this image.</summary>
    public UIImage PlatformRepresentation => _image ?? throw new ObjectDisposedException(nameof(TvOSImage));

    public float Width => (float)PlatformRepresentation.Size.Width;

    public float Height => (float)PlatformRepresentation.Size.Height;

    /// <summary>Decodes PNG, JPEG, HEIC, GIF (first frame)... with ImageIO; null when the bytes aren't an image.</summary>
    public static TvOSImage? FromStream(Stream stream)
    {
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return FromBytes(memory.ToArray());
    }

    public static TvOSImage? FromBytes(byte[] bytes)
    {
        using var data = NSData.FromArray(bytes);
        var image = UIImage.LoadFromData(data);
        return image == null ? null : new TvOSImage(image);
    }

    public IImage Downsize(float maxWidthOrHeight, bool disposeOriginal = false) =>
        Downsize(maxWidthOrHeight, maxWidthOrHeight, disposeOriginal);

    public IImage Downsize(float maxWidth, float maxHeight, bool disposeOriginal = false)
    {
        var scale = Math.Min(maxWidth / Width, maxHeight / Height);
        if (scale >= 1)
            return this;
        return Resize(Width * scale, Height * scale, ResizeMode.Stretch, disposeOriginal);
    }

    public IImage Resize(float width, float height, ResizeMode resizeMode = ResizeMode.Fit, bool disposeOriginal = false)
    {
        var source = PlatformRepresentation;
        // Whole pixels: a fractional size would leave a half-transparent last row and column in the bitmap, which
        // shows as seams when the image is tiled.
        var target = new CGRect(0, 0, Math.Max(1, Math.Round(width)), Math.Max(1, Math.Round(height)));
        var drawn = Fitted(source.Size, target, resizeMode);

        var format = new UIGraphicsImageRendererFormat { Scale = 1, Opaque = false };
        using var renderer = new UIGraphicsImageRenderer(target.Size, format);
        var resized = renderer.CreateImage(context =>
        {
            if (resizeMode == ResizeMode.Bleed)
                context.CGContext.ClipToRect(target);
            source.Draw(drawn);
        });

        if (disposeOriginal)
            Dispose();
        return new TvOSImage(resized);
    }

    /// <summary>Where an image of <paramref name="size"/> lands in <paramref name="target"/> for a resize mode.</summary>
    static CGRect Fitted(CGSize size, CGRect target, ResizeMode mode)
    {
        if (mode == ResizeMode.Stretch || size.Width <= 0 || size.Height <= 0)
            return target;

        var sx = target.Width / size.Width;
        var sy = target.Height / size.Height;
        var scale = mode == ResizeMode.Fit ? Math.Min(sx, sy) : Math.Max(sx, sy);
        var width = size.Width * scale;
        var height = size.Height * scale;
        return new CGRect(target.X + (target.Width - width) / 2, target.Y + (target.Height - height) / 2, width, height);
    }

    public void Save(Stream stream, ImageFormat format = ImageFormat.Png, float quality = 1)
    {
        var image = PlatformRepresentation;
        using var data = format == ImageFormat.Jpeg
            ? image.AsJPEG(Math.Clamp(quality, 0, 1))
            : image.AsPNG();
        if (data == null)
            throw new InvalidOperationException($"The image could not be encoded as {format}.");
        using var bytes = data.AsStream();
        bytes.CopyTo(stream);
    }

    public Task SaveAsync(Stream stream, ImageFormat format = ImageFormat.Png, float quality = 1)
    {
        Save(stream, format, quality);
        return Task.CompletedTask;
    }

    public IImage ToPlatformImage() => this;

    public void Draw(ICanvas canvas, RectF dirtyRect) => canvas.DrawImage(this, dirtyRect.X, dirtyRect.Y, dirtyRect.Width, dirtyRect.Height);

    public void Dispose()
    {
        _image?.Dispose();
        _image = null;
    }
}

/// <summary>
/// Loads images for GraphicsView drawables (<c>IImageLoadingService.FromStream</c>) as <see cref="TvOSImage"/>s.
/// </summary>
public sealed class TvOSImageLoadingService : IImageLoadingService
{
    public IImage FromStream(Stream stream, ImageFormat format = ImageFormat.Png) =>
        TvOSImage.FromStream(stream) ?? throw new InvalidDataException("The stream is not an image tvOS can decode.");
}

/// <summary>
/// Turns any <see cref="IImage"/> into a CGImage <see cref="TvOSCanvas"/> can draw. Drawables on the platform-neutral
/// MAUI build usually make images with Microsoft.Maui.Graphics' own <c>PlatformImage.FromStream</c>, which only keeps
/// the encoded bytes; those are decoded once and the result is kept for as long as the IImage lives.
/// </summary>
static class TvOSImageDecoder
{
    sealed class Decoded(CGImage? image)
    {
        public CGImage? Image { get; } = image;
    }

    // Weak keys: drawing an image once must not keep it (or its bitmap) alive after the drawable drops it.
    static readonly ConditionalWeakTable<IImage, Decoded> Images = new();

    public static CGImage? ToCGImage(IImage image)
    {
        return Images.GetValue(image, static key => new Decoded(Decode(key))).Image;
    }

    static CGImage? Decode(IImage image)
    {
        try
        {
            if (image is TvOSImage tvImage)
                return Upright(tvImage.PlatformRepresentation);
            var bytes = image is Microsoft.Maui.Graphics.Platform.PlatformImage platform ? platform.Bytes : Encode(image);
            var decoded = TvOSImage.FromBytes(bytes)?.PlatformRepresentation;
            return decoded == null ? null : Upright(decoded);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[maui-tvos] GraphicsView image could not be decoded: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// The image's pixels turned the way it's meant to be seen. A CGImage is the pixels as stored; a photo's EXIF
    /// orientation lives on the UIImage, so it's applied here (once, as the decoded image is cached).
    /// </summary>
    static CGImage? Upright(UIImage image)
    {
        if (image.Orientation == UIImageOrientation.Up || image.CGImage == null)
            return image.CGImage;
        var format = new UIGraphicsImageRendererFormat { Scale = image.CurrentScale, Opaque = false };
        using var renderer = new UIGraphicsImageRenderer(image.Size, format);
        var upright = renderer.CreateImage(_ => image.Draw(CGPoint.Empty));
        return upright.CGImage;
    }

    static byte[] Encode(IImage image)
    {
        using var stream = new MemoryStream();
        image.Save(stream);
        return stream.ToArray();
    }
}

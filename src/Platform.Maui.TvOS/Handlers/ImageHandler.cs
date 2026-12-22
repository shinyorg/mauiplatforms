using CoreGraphics;
using Foundation;
using Microsoft.Maui.Handlers;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS.Handlers;

public partial class ImageHandler : TvOSViewHandler<IImage, UIImageView>
{
    public static readonly IPropertyMapper<IImage, ImageHandler> Mapper =
        new PropertyMapper<IImage, ImageHandler>(ViewMapper)
        {
            [nameof(IImage.Aspect)] = MapAspect,
            [nameof(IImage.IsOpaque)] = MapIsOpaque,
            [nameof(IImageSourcePart.Source)] = MapSource,
        };

    public ImageHandler() : base(Mapper)
    {
    }

    protected override UIImageView CreatePlatformView()
    {
        return new UIImageView
        {
            ContentMode = UIViewContentMode.ScaleAspectFit,
            ClipsToBounds = true,
        };
    }

    public static void MapAspect(ImageHandler handler, IImage image)
    {
        handler.PlatformView.ContentMode = image.Aspect switch
        {
            Aspect.AspectFill => UIViewContentMode.ScaleAspectFill,
            Aspect.Fill => UIViewContentMode.ScaleToFill,
            Aspect.Center => UIViewContentMode.Center,
            _ => UIViewContentMode.ScaleAspectFit,
        };
    }

    public static void MapIsOpaque(ImageHandler handler, IImage image)
    {
        handler.PlatformView.Opaque = image.IsOpaque;
    }

    public static void MapSource(ImageHandler handler, IImage image)
    {
        if (image is IImageSourcePart imageSourcePart)
            handler.LoadImageSource(imageSourcePart);
    }

    // Bumped on every source change, so a download that finishes after the view moved on
    // to another source (a recycled CollectionView cell) is dropped instead of shown.
    int _loadVersion;

    void LoadImageSource(IImageSourcePart imageSourcePart)
    {
        var version = ++_loadVersion;
        var source = imageSourcePart.Source;
        if (TvOSImageLoader.TryLoadNow(source, out var image, out var isSymbol))
        {
            // a symbol is drawn in the label colour
            PlatformView.Image = isSymbol ? image?.ApplyTintColor(UIColor.Label, UIImageRenderingMode.AlwaysOriginal) : image;
            imageSourcePart.UpdateIsLoading(false);
            return;
        }

        // Clear the previous image so a recycled view doesn't show stale art.
        PlatformView.Image = null;
        imageSourcePart.UpdateIsLoading(true);
        LoadAsync(source!, imageSourcePart, version);
    }

    async void LoadAsync(IImageSource source, IImageSourcePart imageSourcePart, int version)
    {
        try
        {
            var uiImage = await TvOSImageLoader.LoadAsync(source);
            if (version != _loadVersion || PlatformView == null)
                return;

            PlatformView.Image = uiImage;
            if (uiImage != null && source is IUriImageSource)
            {
                // Fade in rather than pop.
                PlatformView.Alpha = 0;
                UIView.Animate(0.25, () => PlatformView.Alpha = (nfloat)VirtualView.Opacity);
            }
            // Only an image without a fixed size can change the layout around it.
            if (uiImage != null && VirtualView is { } view && !(view.Width >= 0 && view.Height >= 0))
                view.InvalidateMeasure();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[ImageHandler] Failed to load image from {source}: {ex.Message}");
        }
        finally
        {
            if (version == _loadVersion)
                imageSourcePart.UpdateIsLoading(false);
        }
    }
}

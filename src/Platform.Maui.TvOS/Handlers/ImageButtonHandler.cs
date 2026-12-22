using CoreGraphics;
using Microsoft.Maui.Handlers;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS.Handlers;

/// <summary>
/// ImageButton: a <see cref="TvOSButton"/> whose image fills it (within its Padding), so it lifts, whitens and
/// presses like any tvOS button. An SF Symbol name as the source is tinted like a button's title.
/// </summary>
public partial class ImageButtonHandler : TvOSViewHandler<IImageButton, TvOSButton>
{
    public static readonly IPropertyMapper<IImageButton, ImageButtonHandler> Mapper =
        new PropertyMapper<IImageButton, ImageButtonHandler>(ViewMapper)
        {
            [nameof(IImageSourcePart.Source)] = MapSource,
            [nameof(IImage.Aspect)] = MapAspect,
            [nameof(IView.Background)] = MapBackground,
            [nameof(IButtonStroke.CornerRadius)] = MapStroke,
            [nameof(IButtonStroke.StrokeColor)] = MapStroke,
            [nameof(IButtonStroke.StrokeThickness)] = MapStroke,
            [nameof(IPadding.Padding)] = MapPadding,
        };

    int _loadVersion;

    public ImageButtonHandler() : base(Mapper)
    {
    }

    protected override TvOSButton CreatePlatformView()
    {
        var button = new TvOSButton
        {
            HorizontalAlignment = UIControlContentHorizontalAlignment.Fill,
            VerticalAlignment = UIControlContentVerticalAlignment.Fill,
        };
        button.ImageView!.ContentMode = UIViewContentMode.ScaleAspectFit;
        return button;
    }

    protected override void ConnectHandler(TvOSButton platformView)
    {
        base.ConnectHandler(platformView);
        platformView.PrimaryActionTriggered += OnPrimaryActionTriggered;
    }

    protected override void DisconnectHandler(TvOSButton platformView)
    {
        platformView.PrimaryActionTriggered -= OnPrimaryActionTriggered;
        _loadVersion++;
        base.DisconnectHandler(platformView);
    }

    void OnPrimaryActionTriggered(object? sender, EventArgs e)
    {
        VirtualView?.Pressed();
        VirtualView?.Released();
        VirtualView?.Clicked();
    }

    public static void MapSource(ImageButtonHandler handler, IImageButton button) => handler.Load(button);

    async void Load(IImageButton button)
    {
        var version = ++_loadVersion;
        var source = button.Source;
        if (TvOSImageLoader.TryLoadNow(source, out var image, out _))
        {
            Show(image);
            button.UpdateIsLoading(false);
            return;
        }

        PlatformView.SetImage(null, UIControlState.Normal);
        button.UpdateIsLoading(true);
        try
        {
            var loaded = await TvOSImageLoader.LoadAsync(source);
            if (version == _loadVersion && PlatformView != null)
                Show(loaded);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[ImageButtonHandler] Failed to load image from {source}: {ex.Message}");
        }
        finally
        {
            if (version == _loadVersion)
                button.UpdateIsLoading(false);
        }
    }

    void Show(UIImage? image)
    {
        PlatformView.SetImage(image, UIControlState.Normal);
        // only a button without a fixed size changes the layout around it
        if (VirtualView is { } view && !(view.Width >= 0 && view.Height >= 0))
            view.InvalidateMeasure();
    }

    public static void MapAspect(ImageButtonHandler handler, IImageButton button)
    {
        handler.PlatformView.ImageView!.ContentMode = button.Aspect switch
        {
            Aspect.AspectFill => UIViewContentMode.ScaleAspectFill,
            Aspect.Fill => UIViewContentMode.ScaleToFill,
            Aspect.Center => UIViewContentMode.Center,
            _ => UIViewContentMode.ScaleAspectFit,
        };
        handler.PlatformView.ImageView.ClipsToBounds = button.Aspect == Aspect.AspectFill;
    }

    public static void MapBackground(ImageButtonHandler handler, IImageButton button)
    {
        handler.PlatformView.CustomBackground = button.Background is Graphics.SolidPaint { Color: { } color } ? color.ToPlatformColor() : null;
    }

    public static void MapStroke(ImageButtonHandler handler, IImageButton button)
    {
        var layer = handler.PlatformView.Layer;
        layer.CornerRadius = button.CornerRadius >= 0 ? button.CornerRadius : 12;
        layer.BorderWidth = (nfloat)Math.Max(0, button.StrokeThickness);
        layer.BorderColor = button.StrokeColor?.ToPlatformColor().CGColor;
    }

#pragma warning disable CA1422 // ContentEdgeInsets: the button does not use UIButtonConfiguration
    public static void MapPadding(ImageButtonHandler handler, IImageButton button)
    {
        var p = button.Padding;
        // a little room inside the platter when none was given, so the focused white shows around the image
        if (p.IsEmpty || double.IsNaN(p.Left))
            p = new Thickness(22);
        handler.PlatformView.ContentEdgeInsets = new UIEdgeInsets((nfloat)p.Top, (nfloat)p.Left, (nfloat)p.Bottom, (nfloat)p.Right);
    }
#pragma warning restore CA1422
}

using CoreGraphics;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using TVUIKit;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>Which way a <see cref="CaptionButton"/> tilts as the finger moves on the remote.</summary>
public enum CaptionButtonMotion
{
    None,
    Horizontal,
    Vertical,
    All,
}

/// <summary>
/// An action button on TVUIKit's <c>TVCaptionButtonView</c>: a platter with an SF Symbol (or image, or short text)
/// and a caption under it, as in the TV app's Play / Trailer / + Up Next row.
/// </summary>
public class CaptionButton : TvLockupView
{
    public static readonly BindableProperty SymbolProperty = BindableProperty.Create(nameof(Symbol), typeof(string), typeof(CaptionButton));
    public static readonly BindableProperty ImageProperty = BindableProperty.Create(nameof(Image), typeof(ImageSource), typeof(CaptionButton));
    public static readonly BindableProperty TextProperty = BindableProperty.Create(nameof(Text), typeof(string), typeof(CaptionButton));
    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), typeof(CaptionButton), propertyChanged: Remeasure);
    public static readonly BindableProperty SubtitleProperty = BindableProperty.Create(nameof(Subtitle), typeof(string), typeof(CaptionButton), propertyChanged: Remeasure);
    public static readonly BindableProperty MotionProperty = BindableProperty.Create(nameof(Motion), typeof(CaptionButtonMotion), typeof(CaptionButton), CaptionButtonMotion.All);

    /// <summary>The SF Symbol on the button, e.g. "play.fill", "plus", "film".</summary>
    public string? Symbol
    {
        get => (string?)GetValue(SymbolProperty);
        set => SetValue(SymbolProperty, value);
    }

    /// <summary>An image on the button instead of a symbol (drawn as a template, in the button's tint).</summary>
    [System.ComponentModel.TypeConverter(typeof(ImageSourceConverter))]
    public ImageSource? Image
    {
        get => (ImageSource?)GetValue(ImageProperty);
        set => SetValue(ImageProperty, value);
    }

    /// <summary>Short text on the button instead of a symbol or image.</summary>
    public string? Text
    {
        get => (string?)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>The caption under the button.</summary>
    public string? Title
    {
        get => (string?)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Subtitle
    {
        get => (string?)GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    public CaptionButtonMotion Motion
    {
        get => (CaptionButtonMotion)GetValue(MotionProperty);
        set => SetValue(MotionProperty, value);
    }

    static void Remeasure(BindableObject bindable, object oldValue, object newValue) => ((CaptionButton)bindable).InvalidateMeasure();
}

public class CaptionButtonHandler() : TvLockupHandler<CaptionButton, TvCaptionNativeView>(Mapper)
{
    /// <summary>The platter's size when WidthRequest / HeightRequest don't set it (TVUIKit's own 156×94).</summary>
    public static Size DefaultContentSize { get; set; } = new(156, 94);

    public static readonly IPropertyMapper<CaptionButton, CaptionButtonHandler> Mapper = new PropertyMapper<CaptionButton, CaptionButtonHandler>(ViewMapper)
    {
        [nameof(CaptionButton.Symbol)] = (h, v) => h.UpdateContent(),
        [nameof(CaptionButton.Image)] = (h, v) => h.UpdateContent(),
        [nameof(CaptionButton.Text)] = (h, v) => h.UpdateContent(),
        [nameof(CaptionButton.Title)] = (h, v) => h.UpdateText(),
        [nameof(CaptionButton.Subtitle)] = (h, v) => h.UpdateText(),
        [nameof(CaptionButton.Motion)] = (h, v) => h.PlatformView.MotionDirection = (TVCaptionButtonViewMotionDirection)(long)v.Motion,
        [nameof(CaptionButton.WidthRequest)] = (h, v) => h.UpdateSize(),
        [nameof(CaptionButton.HeightRequest)] = (h, v) => h.UpdateSize(),
        [nameof(CaptionButton.IsEnabled)] = (h, v) => h.PlatformView.Enabled = v.IsEnabled,
    };

    protected override TvCaptionNativeView CreatePlatformView() => new();

    void UpdateContent()
    {
        var view = VirtualView;
        var native = PlatformView;
        native.CancelImage();
        native.ContentText = null;
        native.ContentImage = null;

        var image = TvImageSources.ToLoaderSource(view.Image);
        if (!string.IsNullOrWhiteSpace(view.Symbol))
        {
            var config = UIImageSymbolConfiguration.Create(44, UIImageSymbolWeight.Semibold);
            native.ContentImage = UIImage.GetSystemImage(view.Symbol!, config);
        }
        else if (image != null)
        {
            native.LoadImage(image);
        }
        else
        {
            native.ContentText = view.Text;
        }
        UpdateAccessibility();
    }

    void UpdateText()
    {
        PlatformView.Title = VirtualView.Title;
        PlatformView.Subtitle = VirtualView.Subtitle;
        UpdateAccessibility();
        VirtualView.InvalidateMeasure();
    }

    void UpdateAccessibility()
    {
        var view = VirtualView;
        PlatformView.AccessibilityLabel = string.Join(", ", new[] { view.Title ?? view.Text ?? view.Symbol, view.Subtitle }.Where(x => !string.IsNullOrWhiteSpace(x)));
    }

    /// <summary>The platter's size: WidthRequest / HeightRequest, or <see cref="DefaultContentSize"/>.</summary>
    Size Platter
    {
        get
        {
            var width = VirtualView.WidthRequest;
            var height = VirtualView.HeightRequest;
            return new Size(IsSet(width) ? width : DefaultContentSize.Width, IsSet(height) ? height : DefaultContentSize.Height);
        }
    }

    void UpdateSize()
    {
        var platter = Platter;
        PlatformView.ContentSize = new CGSize(platter.Width, platter.Height);
        VirtualView.InvalidateMeasure();
    }

    // the platter plus TVUIKit's caption under it: the view must be exactly this tall, or TVUIKit misplaces the platter
    public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
    {
        var fits = PlatformView.SizeThatFits(new CGSize(nfloat.MaxValue, nfloat.MaxValue));
        return new Size((double)fits.Width, (double)fits.Height);
    }
}

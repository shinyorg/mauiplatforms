using CoreGraphics;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// A movie or show card on TVUIKit's <c>TVPosterView</c>: Apple's parallax and specular highlight on focus, with the
/// title and subtitle revealed (and marqueed when long) under the artwork. It is <see cref="TvTheme.CardSize"/> of
/// its <see cref="Shape"/> unless WidthRequest / HeightRequest set the artwork's size. A <see cref="Badge"/> and a
/// continue-watching <see cref="Progress"/> bar ride on the artwork.
/// </summary>
public class PosterCard : TvLockupView
{
    public static readonly BindableProperty ImageProperty = BindableProperty.Create(nameof(Image), typeof(ImageSource), typeof(PosterCard));
    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), typeof(PosterCard), propertyChanged: Remeasure);
    public static readonly BindableProperty SubtitleProperty = BindableProperty.Create(nameof(Subtitle), typeof(string), typeof(PosterCard), propertyChanged: Remeasure);
    public static readonly BindableProperty ShapeProperty = BindableProperty.Create(nameof(Shape), typeof(CardShape), typeof(PosterCard), CardShape.Poster, propertyChanged: Remeasure);
    public static readonly BindableProperty BadgeProperty = BindableProperty.Create(nameof(Badge), typeof(string), typeof(PosterCard));
    public static readonly BindableProperty ProgressProperty = BindableProperty.Create(nameof(Progress), typeof(double), typeof(PosterCard), 0d);
    public static readonly BindableProperty TitlesOnlyWhenFocusedProperty = BindableProperty.Create(nameof(TitlesOnlyWhenFocused), typeof(bool), typeof(PosterCard), true);

    /// <summary>The artwork (a URI or file image source; loaded through <see cref="ITvImageLoader"/>).</summary>
    [System.ComponentModel.TypeConverter(typeof(ImageSourceConverter))]
    public ImageSource? Image
    {
        get => (ImageSource?)GetValue(ImageProperty);
        set => SetValue(ImageProperty, value);
    }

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

    public CardShape Shape
    {
        get => (CardShape)GetValue(ShapeProperty);
        set => SetValue(ShapeProperty, value);
    }

    /// <summary>A short badge on the artwork ("4K", "NEW"; "LIVE" shows in the theme's live colour).</summary>
    public string? Badge
    {
        get => (string?)GetValue(BadgeProperty);
        set => SetValue(BadgeProperty, value);
    }

    /// <summary>How much has been watched, 0..1: above 0 a progress bar shows along the artwork's bottom.</summary>
    public double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    /// <summary>True (the default): the title and subtitle show only while focused, as in the TV app. False: always.</summary>
    public bool TitlesOnlyWhenFocused
    {
        get => (bool)GetValue(TitlesOnlyWhenFocusedProperty);
        set => SetValue(TitlesOnlyWhenFocusedProperty, value);
    }

    static void Remeasure(BindableObject bindable, object oldValue, object newValue) => ((PosterCard)bindable).InvalidateMeasure();

    /// <summary>The artwork's size: the theme's size for the shape, or WidthRequest / HeightRequest.</summary>
    internal Size ArtworkSize
    {
        get
        {
            var theme = TvTheme.Current.CardSize(Shape);
            var width = WidthRequest;
            var height = HeightRequest;
            var hasWidth = !double.IsNaN(width) && width >= 0;
            var hasHeight = !double.IsNaN(height) && height >= 0;
            if (hasWidth && hasHeight)
                return new Size(width, height);
            if (hasWidth)
                return new Size(width, width * theme.Height / theme.Width);
            if (hasHeight)
                return new Size(height * theme.Width / theme.Height, height);
            return theme;
        }
    }
}

public class PosterCardHandler() : TvLockupHandler<PosterCard, TvPosterNativeView>(Mapper)
{
    public static readonly IPropertyMapper<PosterCard, PosterCardHandler> Mapper = new PropertyMapper<PosterCard, PosterCardHandler>(ViewMapper)
    {
        [nameof(PosterCard.Image)] = (h, v) => h.PlatformView.Source = TvImageSources.ToLoaderSource(v.Image),
        [nameof(PosterCard.Title)] = (h, v) => { h.PlatformView.Title = v.Title; h.PlatformView.UpdateAccessibility(); h.UpdateSize(); },
        [nameof(PosterCard.Subtitle)] = (h, v) => { h.PlatformView.Subtitle = v.Subtitle; h.PlatformView.UpdateAccessibility(); h.UpdateSize(); },
        [nameof(PosterCard.Shape)] = (h, v) => h.UpdateSize(),
        [nameof(PosterCard.WidthRequest)] = (h, v) => h.UpdateSize(),
        [nameof(PosterCard.HeightRequest)] = (h, v) => h.UpdateSize(),
        [nameof(PosterCard.Badge)] = (h, v) => { h.PlatformView.Badge = v.Badge; h.PlatformView.UpdateAccessibility(); },
        [nameof(PosterCard.Progress)] = (h, v) => { h.PlatformView.Progress = v.Progress; h.PlatformView.UpdateAccessibility(); },
        [nameof(PosterCard.TitlesOnlyWhenFocused)] = (h, v) => h.PlatformView.TitlesOnlyWhenFocused = v.TitlesOnlyWhenFocused,
        [nameof(PosterCard.IsEnabled)] = (h, v) => h.PlatformView.Enabled = v.IsEnabled,
    };

    protected override TvPosterNativeView CreatePlatformView() => new();

    void UpdateSize()
    {
        var size = VirtualView.ArtworkSize;
        PlatformView.Shape = VirtualView.Shape;
        PlatformView.ArtworkSize = new CGSize(size.Width, size.Height);
        VirtualView.InvalidateMeasure();
    }

    // the artwork plus TVUIKit's title under it: the view must be exactly this tall, or TVUIKit stretches the artwork
    public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
    {
        var art = VirtualView.ArtworkSize;
        var size = TvPosterNativeView.Measure(new CGSize(art.Width, art.Height), VirtualView.Title, VirtualView.Subtitle);
        return new Size((double)size.Width, (double)size.Height);
    }
}

using CoreGraphics;
using Foundation;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// A person on TVUIKit's <c>TVMonogramView</c>: their photo, or their initials on the system's monogram when there's
/// no photo, with a title and subtitle revealed on focus. For profiles and cast.
/// </summary>
public class MonogramView : TvLockupView
{
    public static readonly BindableProperty NameProperty = BindableProperty.Create(nameof(Name), typeof(string), typeof(MonogramView));
    public static readonly BindableProperty ImageProperty = BindableProperty.Create(nameof(Image), typeof(ImageSource), typeof(MonogramView));
    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), typeof(MonogramView), propertyChanged: Remeasure);
    public static readonly BindableProperty SubtitleProperty = BindableProperty.Create(nameof(Subtitle), typeof(string), typeof(MonogramView), propertyChanged: Remeasure);

    /// <summary>The person's name, "First Last": the monogram's initials (and the title when <see cref="Title"/> isn't set).</summary>
    public string? Name
    {
        get => (string?)GetValue(NameProperty);
        set => SetValue(NameProperty, value);
    }

    /// <summary>Their photo (a URI or file image source; loaded through <see cref="ITvImageLoader"/>).</summary>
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

    static void Remeasure(BindableObject bindable, object oldValue, object newValue) => ((MonogramView)bindable).InvalidateMeasure();

    /// <summary>The name split into the given and family names TVMonogramView makes initials from.</summary>
    public static NSPersonNameComponents ToNameComponents(string? name)
    {
        var parts = (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new NSPersonNameComponents
        {
            GivenName = parts.Length > 0 ? parts[0] : null,
            FamilyName = parts.Length > 1 ? parts[^1] : null,
            MiddleName = parts.Length > 2 ? string.Join(' ', parts[1..^1]) : null,
        };
    }
}

// TVMonogramView's properties are marked obsolete in favour of TVMonogramContentConfiguration, which is a cell
// content configuration rather than a focusable view; the view is what a standalone, focusable monogram needs
#pragma warning disable CA1422
public class MonogramViewHandler() : TvLockupHandler<MonogramView, TvMonogramNativeView>(Mapper)
{
    public static readonly IPropertyMapper<MonogramView, MonogramViewHandler> Mapper = new PropertyMapper<MonogramView, MonogramViewHandler>(ViewMapper)
    {
        [nameof(MonogramView.Name)] = (h, v) => h.UpdateText(),
        [nameof(MonogramView.Title)] = (h, v) => h.UpdateText(),
        [nameof(MonogramView.Subtitle)] = (h, v) => h.UpdateText(),
        [nameof(MonogramView.Image)] = (h, v) => h.PlatformView.LoadImage(TvImageSources.ToLoaderSource(v.Image)),
        [nameof(MonogramView.WidthRequest)] = (h, v) => h.UpdateSize(),
        [nameof(MonogramView.IsEnabled)] = (h, v) => h.PlatformView.Enabled = v.IsEnabled,
    };

    protected override TvMonogramNativeView CreatePlatformView() => new();

    void UpdateText()
    {
        var view = VirtualView;
        PlatformView.PersonNameComponents = MonogramView.ToNameComponents(view.Name);
        PlatformView.Title = view.Title ?? view.Name;
        PlatformView.Subtitle = view.Subtitle;
        PlatformView.AccessibilityLabel = string.Join(", ", new[] { view.Title ?? view.Name, view.Subtitle }.Where(x => !string.IsNullOrWhiteSpace(x)));
        UpdateSize();
    }

    void UpdateSize()
    {
        // WidthRequest sets the circle's diameter; otherwise TVMonogramView's own size (250)
        var width = VirtualView.WidthRequest;
        PlatformView.ContentSize = IsSet(width) ? new CGSize(width, width) : CGSize.Empty;
        VirtualView.InvalidateMeasure();
    }

    // the circle plus TVUIKit's title under it: the view must be exactly this tall, or TVUIKit misplaces the circle
    public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
    {
        var fits = PlatformView.SizeThatFits(new CGSize(nfloat.MaxValue, nfloat.MaxValue));
        return new Size((double)fits.Width, (double)fits.Height);
    }
}
#pragma warning restore CA1422

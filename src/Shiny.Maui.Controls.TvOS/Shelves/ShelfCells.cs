using CoreGraphics;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.TvOS;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>An item picked or focused in a <see cref="ShelfView"/> or <see cref="ShelfStack"/>.</summary>
public class TvItemEventArgs(object? item, ITvMediaItem? media, int index, Shelf? shelf = null) : EventArgs
{
    /// <summary>Your item (what the shelf's ItemsSource holds).</summary>
    public object? Item { get; } = item;

    /// <summary>What the card showed for it.</summary>
    public ITvMediaItem? Media { get; } = media;

    public int Index { get; } = index;

    /// <summary>The shelf it's on (in a <see cref="ShelfStack"/>).</summary>
    public Shelf? Shelf { get; } = shelf;
}

/// <summary>Card sizes and spacing shared by the shelves.</summary>
public static class ShelfMetrics
{
    /// <summary>Space between cards on a shelf.</summary>
    public static double ItemSpacing { get; set; } = 48;

    /// <summary>Room above and below the cards for the focused card's lift and shadow.</summary>
    public static double FocusPadding { get; set; } = 30;

    /// <summary>The shelf title's height (including its gap above the cards).</summary>
    public static double TitleHeight { get; set; } = 64;

    /// <summary>Whether cards of <paramref name="shape"/> show their titles only when focused, when not told otherwise.</summary>
    public static bool TitlesOnlyWhenFocusedFor(CardShape shape) => shape is not (CardShape.Landscape or CardShape.Wide);

    /// <summary>A poster cell's size: the theme's artwork for the shape plus TVUIKit's title lines.</summary>
    public static CGSize CardSize(CardShape shape, bool titles, bool subtitles)
    {
        var art = TvTheme.Current.CardSize(shape);
        return TvPosterNativeView.Measure(new CGSize(art.Width, art.Height), titles ? "Title" : null, subtitles ? "Subtitle" : null);
    }

    /// <summary>Whether any of <paramref name="items"/> has a title (and a subtitle).</summary>
    public static (bool Titles, bool Subtitles) TitlesIn(IEnumerable<ITvMediaItem?> items)
    {
        var titles = false;
        var subtitles = false;
        foreach (var item in items.Take(50))
        {
            titles |= !string.IsNullOrEmpty(item?.Title);
            subtitles |= !string.IsNullOrEmpty(item?.Subtitle);
        }
        return (titles, subtitles);
    }

    internal static UIFont TitleFont => UIFont.SystemFontOfSize((nfloat)TvTheme.Current.SubtitleSize, UIFontWeight.Bold)!;
}

/// <summary>
/// The base of the shelf cells. TVUIKit lockups don't take the focus inside a collection view cell: the cell does,
/// with no effect of its own, and the lockup in it renders Apple's focus (parallax, specular highlight, title
/// reveal) from its focused ancestor. The cell reports its focus and Select to the shelf.
/// </summary>
public abstract class TvShelfCell : UICollectionViewCell
{
    protected TvShelfCell(ObjCRuntime.NativeHandle handle) : base(handle)
    {
        ClipsToBounds = false;
        ContentView.ClipsToBounds = false;
        BackgroundColor = UIColor.Clear;
        IsAccessibilityElement = true;
        AccessibilityTraits = UIAccessibilityTrait.Button;
    }

    /// <summary>Runs when Select is pressed on the cell.</summary>
    public Action? SelectAction { get; set; }

    /// <summary>Raised when the cell gains or loses the focus.</summary>
    public Action<bool>? FocusChanged { get; set; }

    public override void DidUpdateFocus(UIFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
    {
        base.DidUpdateFocus(context, coordinator);
        if (context.NextFocusedView == this)
            FocusChanged?.Invoke(true);
        else if (context.PreviouslyFocusedView == this)
            FocusChanged?.Invoke(false);
    }

    public override void PrepareForReuse()
    {
        base.PrepareForReuse();
        SelectAction = null;
        FocusChanged = null;
    }
}

/// <summary>A shelf cell showing a <see cref="TvPosterNativeView"/>.</summary>
public class TvShelfPosterCell : TvShelfCell
{
    public const string Id = "ShinyTvShelfPoster";

    public TvShelfPosterCell(ObjCRuntime.NativeHandle handle) : base(handle)
    {
        Poster.IsAccessibilityElement = false;
        ContentView.AddSubview(Poster);
    }

    public TvPosterNativeView Poster { get; } = new();

    // the poster at its own size, top-aligned: a card without a subtitle in a row that has them must not stretch
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        Poster.Frame = new CGRect(CGPoint.Empty, Poster.CardSize);
    }

    public void Bind(ITvMediaItem? item, CardShape shape, bool titlesOnlyWhenFocused, Action select, Action<bool> focused)
    {
        var art = TvTheme.Current.CardSize(shape);
        Poster.Apply(item, shape, new CGSize(art.Width, art.Height));
        Poster.TitlesOnlyWhenFocused = titlesOnlyWhenFocused;
        AccessibilityLabel = Poster.AccessibilityLabel;
        SelectAction = select;
        FocusChanged = focused;
        SetNeedsLayout();
    }
}

/// <summary>A shelf cell showing a MAUI item template on a TVUIKit card (<see cref="TvCardNativeView"/>).</summary>
public class TvShelfTemplateCell : TvShelfCell
{
    public const string Id = "ShinyTvShelfTemplate";

    readonly TvOSContainerView host = new();
    DataTemplate? template;
    Element? owner;

    public TvShelfTemplateCell(ObjCRuntime.NativeHandle handle) : base(handle)
    {
        Card.IsAccessibilityElement = false;
        Card.Frame = ContentView.Bounds;
        Card.AutoresizingMask = UIViewAutoresizing.FlexibleDimensions;
        Card.Hosted = host;
        ContentView.AddSubview(Card);
        host.CrossPlatformMeasure = (w, h) => MauiView is IView view ? view.Measure(w, h) : Size.Zero;
        host.CrossPlatformArrange = r => MauiView is IView view ? view.Arrange(r) : Size.Zero;
    }

    public TvCardNativeView Card { get; } = new();

    public View? MauiView { get; private set; }

    public void Bind(Element parent, IMauiContext context, DataTemplate itemTemplate, object? item, string? accessibilityLabel, Action select, Action<bool> focused)
    {
        if (MauiView == null || template != itemTemplate || owner != parent)
        {
            Unbind();
            template = itemTemplate;
            owner = parent;
            MauiView = TvShelfTemplates.Create(itemTemplate, item, parent);
            host.AddSubview(MauiView.ToTvOSPlatform(context));
        }
        else
        {
            MauiView.BindingContext = item;
        }
        AccessibilityLabel = accessibilityLabel;
        SelectAction = select;
        FocusChanged = f =>
        {
            focused(f);
            if (MauiView != null)
                VisualStateManager.GoToState(MauiView, f ? "Focused" : "Normal");
        };
        host.SetNeedsLayout();
    }

    public void Unbind()
    {
        if (MauiView == null)
            return;
        if (MauiView.Handler?.PlatformView is UIView platform)
            platform.RemoveFromSuperview();
        MauiView.Handler?.DisconnectHandler();
        if (owner is Element parent)
            TvShelfTemplates.Release(parent, MauiView);
        MauiView = null;
        template = null;
        owner = null;
    }

}

/// <summary>A cell hosting one MAUI view across the collection's width (the <see cref="ShelfStack"/> header).</summary>
public class TvShelfHostCell : UICollectionViewCell
{
    public const string Id = "ShinyTvShelfHost";

    readonly TvOSContainerView host = new();

    public TvShelfHostCell(ObjCRuntime.NativeHandle handle) : base(handle)
    {
        ClipsToBounds = false;
        ContentView.ClipsToBounds = false;
        BackgroundColor = UIColor.Clear;
        host.Frame = ContentView.Bounds;
        host.AutoresizingMask = UIViewAutoresizing.FlexibleDimensions;
        host.CrossPlatformMeasure = (w, h) => Hosted is IView view ? view.Measure(w, h) : Size.Zero;
        host.CrossPlatformArrange = r => Hosted is IView view ? view.Arrange(r) : Size.Zero;
        ContentView.AddSubview(host);
    }

    public View? Hosted { get; private set; }

    // the header's own controls take the focus
    public override bool CanBecomeFocused => false;

    public void Show(View? view, IMauiContext context)
    {
        if (Hosted == view)
            return;
        foreach (var child in host.Subviews)
            child.RemoveFromSuperview();
        Hosted = view;
        if (view != null)
            host.AddSubview(((IView)view).ToTvOSPlatform(context));
        host.SetNeedsLayout();
    }
}

/// <summary>A <see cref="ShelfStack"/> section header: the shelf's title, lined up with the page gutter.</summary>
public class TvShelfHeaderView : UICollectionReusableView
{
    public const string Id = "ShinyTvShelfHeader";

    public TvShelfHeaderView(ObjCRuntime.NativeHandle handle) : base(handle)
    {
        Label.Font = ShelfMetrics.TitleFont;
        Label.TextColor = TvTheme.ToUI(TvTheme.Current.TextPrimary);
        Label.AccessibilityTraits = UIAccessibilityTrait.Header;
        AddSubview(Label);
    }

    public UILabel Label { get; } = new();

    public nfloat Leading { get; set; }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var height = Label.SizeThatFits(new CGSize(Bounds.Width, nfloat.MaxValue)).Height;
        Label.Frame = new CGRect(Leading, Bounds.Height - height - 4, Bounds.Width - Leading * 2, height);
    }
}

/// <summary>Creates and releases item template views for shelf cells.</summary>
static class TvShelfTemplates
{
    public static View Create(DataTemplate template, object? item, Element parent)
    {
        var selected = template is DataTemplateSelector selector ? selector.SelectTemplate(item, parent) : template;
        var view = selected.CreateContent() as View ?? new Label { Text = item?.ToString() };
        view.BindingContext = item;
        if (parent is View owner)
            owner.AddLogicalChild(view);
        return view;
    }

    public static void Release(Element parent, View view)
    {
        if (parent is View owner)
            owner.RemoveLogicalChild(view);
    }
}

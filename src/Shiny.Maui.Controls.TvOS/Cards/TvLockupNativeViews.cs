using CoreGraphics;
using Foundation;
using TVUIKit;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>What the handlers and shelves need from every TVUIKit lockup they host.</summary>
public interface ITvLockupNativeView
{
    /// <summary>Runs on Select (the control's primary action).</summary>
    Action? PrimaryAction { get; set; }

    /// <summary>Raised when the lockup gains (true) or loses (false) the focus.</summary>
    Action<bool>? FocusChanged { get; set; }
}

static class TvLockupBehavior
{
    public static void Wire(UIControl control, Func<Action?> primary) =>
        control.AddTarget((_, _) => primary()?.Invoke(), UIControlEvent.PrimaryActionTriggered);

    public static void Focus(UIView view, UIFocusUpdateContext context, Action<bool>? changed)
    {
        if (context.NextFocusedView == view)
            changed?.Invoke(true);
        else if (context.PreviouslyFocusedView == view)
            changed?.Invoke(false);
    }
}

/// <summary>
/// A <see cref="TVPosterView"/> that loads and shapes its artwork through <see cref="ITvImageLoader"/>, and lays a
/// badge and a progress bar on the image's overlay so they move with the parallax.
/// </summary>
public class TvPosterNativeView : TVPosterView, ITvLockupNativeView
{
    readonly TvArtworkOverlay overlay = new();
    CGSize artworkSize = new(250, 375);
    CardShape shape = CardShape.Poster;
    string? source;
    int version;

    public TvPosterNativeView()
    {
        ClipsToBounds = false;
        IsAccessibilityElement = true;
        AccessibilityTraits = UIAccessibilityTrait.Button;
        ImageView.AdjustsImageWhenAncestorFocused = true;
        ImageView.ClipsToBounds = false;
        overlay.Frame = ImageView.OverlayContentView.Bounds;
        overlay.AutoresizingMask = UIViewAutoresizing.FlexibleDimensions;
        ImageView.OverlayContentView.AddSubview(overlay);
        if (FooterView != null)
            FooterView.ShowsOnlyWhenAncestorFocused = true;
        TvLockupBehavior.Wire(this, () => PrimaryAction);
        ApplyArtworkSize();
    }

    public Action? PrimaryAction { get; set; }
    public Action<bool>? FocusChanged { get; set; }

    /// <summary>The artwork's size (the card's size without its title).</summary>
    public CGSize ArtworkSize
    {
        get => artworkSize;
        set
        {
            if (artworkSize == value)
                return;
            artworkSize = value;
            ApplyArtworkSize();
            Reload();
        }
    }

    public CardShape Shape
    {
        get => shape;
        set
        {
            if (shape == value)
                return;
            shape = value;
            overlay.CornerRadius = TvArtwork.RadiusFor(shape, artworkSize);
            Reload();
        }
    }

    /// <summary>The artwork to load: a URL, file path or bundle image name.</summary>
    public string? Source
    {
        get => source;
        set
        {
            if (source == value)
                return;
            source = value;
            Reload();
        }
    }

    public string? Badge
    {
        get => overlay.Badge;
        set => overlay.Badge = value;
    }

    public double Progress
    {
        get => overlay.Progress;
        set => overlay.Progress = value;
    }

    /// <summary>Whether the title and subtitle show only while focused (the TV app's way), or always.</summary>
    public bool TitlesOnlyWhenFocused
    {
        get => FooterView?.ShowsOnlyWhenAncestorFocused ?? true;
        set
        {
            if (FooterView != null)
                FooterView.ShowsOnlyWhenAncestorFocused = value;
        }
    }

    /// <summary>The card's whole size: the artwork plus TVUIKit's title and subtitle under it.</summary>
    public CGSize CardSize => base.SizeThatFits(new CGSize(nfloat.MaxValue, nfloat.MaxValue));

    /// <summary>A card's size for <paramref name="artwork"/> with these titles, from TVUIKit's own layout.</summary>
    public static CGSize Measure(CGSize artwork, string? title, string? subtitle)
    {
        Sizer.ContentSize = artwork;
        Sizer.Title = string.IsNullOrEmpty(title) ? null : title;
        Sizer.Subtitle = string.IsNullOrEmpty(subtitle) ? null : subtitle;
        return Sizer.SizeThatFits(new CGSize(nfloat.MaxValue, nfloat.MaxValue));
    }

    static TVPosterView? sizer;
    static TVPosterView Sizer => sizer ??= new TVPosterView();

    /// <summary>Sets every card property in one go (used by recycled shelf cells).</summary>
    public void Apply(ITvMediaItem? item, CardShape cardShape, CGSize artwork)
    {
        Title = item?.Title;
        Subtitle = item?.Subtitle;
        Badge = item?.Badge;
        Progress = item?.Progress ?? 0;
        AccessibilityLabel = TvMediaItems.AccessibilityLabel(item);
        var resized = artworkSize != artwork || shape != cardShape;
        artworkSize = artwork;
        shape = cardShape;
        overlay.CornerRadius = TvArtwork.RadiusFor(shape, artworkSize);
        if (resized)
            ApplyArtworkSize();
        var changed = resized || source != item?.Image;
        source = item?.Image;
        if (changed || Image == null)
            Reload();
    }

    public void UpdateAccessibility() =>
        AccessibilityLabel = string.Join(", ", new[] { Title, Subtitle, Badge, Progress > 0 ? $"{Math.Round(Math.Clamp(Progress, 0, 1) * 100)}% watched" : null }
            .Where(x => !string.IsNullOrWhiteSpace(x)));

    void ApplyArtworkSize()
    {
        ContentSize = artworkSize;
        overlay.CornerRadius = TvArtwork.RadiusFor(shape, artworkSize);
        InvalidateIntrinsicContentSize();
    }

    void Reload()
    {
        var current = ++version;
        var radius = TvArtwork.RadiusFor(shape, artworkSize);
        var size = artworkSize;
        if (string.IsNullOrWhiteSpace(source))
        {
            Image = TvArtwork.Placeholder(size, radius);
            return;
        }

        var cached = TvArtwork.GetCached(source!, size, radius);
        if (cached != null)
        {
            Image = cached;
            return;
        }

        Image = TvArtwork.Placeholder(size, radius);
        _ = LoadAsync(source!, size, radius, current);
    }

    async Task LoadAsync(string from, CGSize size, nfloat radius, int current)
    {
        var image = await TvArtwork.LoadShapedAsync(from, size, radius);
        if (image == null)
            return;
        BeginInvokeOnMainThread(() =>
        {
            if (current != version)
                return;
            UIView.Transition(ImageView, 0.25, UIViewAnimationOptions.TransitionCrossDissolve | UIViewAnimationOptions.AllowUserInteraction,
                () => Image = image, null!);
        });
    }

    public override void DidUpdateFocus(UIFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
    {
        base.DidUpdateFocus(context, coordinator);
        TvLockupBehavior.Focus(this, context, FocusChanged);
    }
}

/// <summary>A badge and a progress bar drawn over a card's artwork (on the image's overlay content view).</summary>
public class TvArtworkOverlay : UIView
{
    readonly UIView badgeBack = new();
    readonly UILabel badgeLabel = new();
    readonly UIView track = new();
    readonly UIView fill = new();
    double progress;
    nfloat cornerRadius;

    public TvArtworkOverlay()
    {
        BackgroundColor = UIColor.Clear;
        UserInteractionEnabled = false;
        ClipsToBounds = true;

        badgeBack.BackgroundColor = UIColor.Black.ColorWithAlpha(0.62f);
        badgeBack.Layer.CornerRadius = 8;
        badgeBack.Layer.BorderColor = UIColor.White.ColorWithAlpha(0.35f).CGColor;
        badgeBack.Layer.BorderWidth = 1.5f;
        badgeLabel.Font = UIFont.SystemFontOfSize(20, UIFontWeight.Heavy)!;
        badgeLabel.TextColor = UIColor.White;
        badgeLabel.TextAlignment = UITextAlignment.Center;
        badgeBack.AddSubview(badgeLabel);
        badgeBack.Hidden = true;
        AddSubview(badgeBack);

        track.BackgroundColor = UIColor.White.ColorWithAlpha(0.28f);
        track.Layer.CornerRadius = 4;
        track.ClipsToBounds = true;
        fill.BackgroundColor = UIColor.White;
        fill.Layer.CornerRadius = 4;
        track.AddSubview(fill);
        track.Hidden = true;
        AddSubview(track);
    }

    public string? Badge
    {
        get => badgeLabel.Text;
        set
        {
            badgeLabel.Text = value?.ToUpperInvariant();
            badgeBack.Hidden = string.IsNullOrWhiteSpace(value);
            var live = string.Equals(value, "live", StringComparison.OrdinalIgnoreCase);
            badgeBack.BackgroundColor = live ? TvTheme.ToUI(TvTheme.Current.Live) : UIColor.Black.ColorWithAlpha(0.62f);
            badgeBack.Layer.BorderWidth = live ? 0 : 1.5f;
            SetNeedsLayout();
        }
    }

    public double Progress
    {
        get => progress;
        set
        {
            progress = Math.Clamp(value, 0, 1);
            track.Hidden = progress <= 0;
            SetNeedsLayout();
        }
    }

    public nfloat CornerRadius
    {
        get => cornerRadius;
        set
        {
            cornerRadius = value;
            Layer.CornerRadius = value;
        }
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var bounds = Bounds;
        if (bounds.Width <= 0)
            return;

        // a round card keeps its badge and bar inside the circle
        var round = cornerRadius >= Math.Min(bounds.Width, bounds.Height) / 2 - 1;
        var inset = round ? bounds.Width * 0.2f : (nfloat)18;

        if (!badgeBack.Hidden)
        {
            var text = badgeLabel.SizeThatFits(new CGSize(nfloat.MaxValue, nfloat.MaxValue));
            var width = text.Width + 20;
            var height = text.Height + 8;
            badgeBack.Frame = round
                ? new CGRect((bounds.Width - width) / 2, bounds.Height - height - 14, width, height)
                : new CGRect(bounds.Width - width - 14, 14, width, height);
            badgeLabel.Frame = badgeBack.Bounds;
        }

        if (!track.Hidden)
        {
            var barHeight = (nfloat)8;
            track.Frame = new CGRect(inset, bounds.Height - barHeight - (round ? bounds.Height * 0.18f : 18), bounds.Width - inset * 2, barHeight);
            fill.Frame = new CGRect(0, 0, track.Bounds.Width * (nfloat)progress, barHeight);
        }
    }
}

/// <summary>A <see cref="TVCardView"/> that hosts any view in its content view.</summary>
public class TvCardNativeView : TVCardView, ITvLockupNativeView
{
    public TvCardNativeView()
    {
        ClipsToBounds = false;
        IsAccessibilityElement = true;
        AccessibilityTraits = UIAccessibilityTrait.Button;
        TvLockupBehavior.Wire(this, () => PrimaryAction);
    }

    public Action? PrimaryAction { get; set; }
    public Action<bool>? FocusChanged { get; set; }

    UIView? hosted;

    /// <summary>The view shown on the card, sized to the card's content view.</summary>
    public UIView? Hosted
    {
        get => hosted;
        set
        {
            if (hosted == value)
                return;
            hosted?.RemoveFromSuperview();
            hosted = value;
            if (hosted == null)
                return;
            hosted.Frame = ContentView.Bounds;
            hosted.AutoresizingMask = UIViewAutoresizing.FlexibleDimensions;
            ContentView.AddSubview(hosted);
        }
    }

    public override CGSize SizeThatFits(CGSize size) => ContentSize;

    public override CGSize IntrinsicContentSize => ContentSize;

    public override void DidUpdateFocus(UIFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
    {
        base.DidUpdateFocus(context, coordinator);
        TvLockupBehavior.Focus(this, context, FocusChanged);
    }
}

/// <summary>
/// A focusable monogram built on TVUIKit's <see cref="TVMonogramContentConfiguration"/>: Apple's current way to show a
/// person (TVMonogramView's properties are obsolete, and the view drew a stray platter on focus). The configuration's
/// content view draws the circle, the initials or photo, and the name, and this control feeds it the focused state so
/// it gets the system's own focus treatment.
/// </summary>
public class TvMonogramNativeView : UIControl, ITvLockupNativeView
{
    TVMonogramContentConfiguration configuration = TVMonogramContentConfiguration.CreateCellConfiguration();
    readonly UIView content;
    int version;
    CGSize contentSize = CGSize.Empty;

    public TvMonogramNativeView()
    {
        ClipsToBounds = false;
        IsAccessibilityElement = true;
        AccessibilityTraits = UIAccessibilityTrait.Button;
        content = ObjCRuntime.Runtime.GetNSObject<UIView>(configuration.MakeContentView().Handle)!;
        content.UserInteractionEnabled = false;
        AddSubview(content);
        TvLockupBehavior.Wire(this, () => PrimaryAction);
    }

    public Action? PrimaryAction { get; set; }
    public Action<bool>? FocusChanged { get; set; }

    public override bool CanBecomeFocused => Enabled;

    public NSPersonNameComponents? PersonNameComponents
    {
        get => configuration.PersonNameComponents;
        set { configuration.PersonNameComponents = value; Apply(); }
    }

    public string? Title
    {
        get => configuration.Text;
        set { configuration.Text = value; Apply(); }
    }

    public string? Subtitle
    {
        get => configuration.SecondaryText;
        set { configuration.SecondaryText = value; Apply(); }
    }

    public UIImage? Image
    {
        get => configuration.Image;
        set { configuration.Image = value; Apply(); }
    }

    /// <summary>The circle's size; empty for the system's own.</summary>
    public CGSize ContentSize
    {
        get => contentSize;
        set
        {
            // the content view sizes the circle from the space it's given
            contentSize = value;
            InvalidateIntrinsicContentSize();
        }
    }

    void Apply() => ((IUIContentView)content).Configuration = Updated(Focused);

    TVMonogramContentConfiguration Updated(bool focused)
    {
        var state = new UICellConfigurationState(TraitCollection) { Focused = focused, Disabled = !Enabled };
        // the binding hands the updated configuration back as an interface wrapper: resolve it as the concrete type
        var updated = configuration.GetUpdatedConfiguration(state);
        return ObjCRuntime.Runtime.GetNSObject<TVMonogramContentConfiguration>(updated.Handle) ?? configuration;
    }

    // the circle (the system's 250 points, or ContentSize) with room under it for the name and the subtitle
    public override CGSize SizeThatFits(CGSize size)
    {
        var diameter = contentSize.Width > 0 ? contentSize.Width : 250;
        return new CGSize(diameter, diameter + 100);
    }

    public override CGSize IntrinsicContentSize => SizeThatFits(CGSize.Empty);

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        content.Frame = Bounds;
    }

    /// <summary>Loads <paramref name="source"/> into the monogram (the initials show until then, or when it fails).</summary>
    public void LoadImage(string? source)
    {
        var current = ++version;
        if (string.IsNullOrWhiteSpace(source))
        {
            Image = null;
            return;
        }
        var loader = TvImageSources.Loader;
        var cached = loader.GetCached(source!);
        if (cached != null)
        {
            Image = cached;
            return;
        }
        Image = null;
        _ = LoadAsync(loader, source!, current);
    }

    async Task LoadAsync(ITvImageLoader loader, string source, int current)
    {
        var image = await loader.LoadAsync(source);
        if (image == null)
            return;
        BeginInvokeOnMainThread(() =>
        {
            if (current == version)
                UIView.Transition(this, 0.25, UIViewAnimationOptions.TransitionCrossDissolve, () => Image = image, null!);
        });
    }

    public override void DidUpdateFocus(UIFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
    {
        base.DidUpdateFocus(context, coordinator);
        var focused = context.NextFocusedView == this;
        if (focused || context.PreviouslyFocusedView == this)
            coordinator.AddCoordinatedAnimations(() => ((IUIContentView)content).Configuration = Updated(focused), null);
        TvLockupBehavior.Focus(this, context, FocusChanged);
    }
}

/// <summary>A <see cref="TVCaptionButtonView"/> with Select and focus callbacks.</summary>
public class TvCaptionNativeView : TVCaptionButtonView, ITvLockupNativeView
{
    int version;

    public TvCaptionNativeView()
    {
        ClipsToBounds = false;
        IsAccessibilityElement = true;
        AccessibilityTraits = UIAccessibilityTrait.Button;
        TvLockupBehavior.Wire(this, () => PrimaryAction);
    }

    public Action? PrimaryAction { get; set; }
    public Action<bool>? FocusChanged { get; set; }

    /// <summary>Shows an image from <paramref name="source"/> (URL, file or bundle name) as the button's content.</summary>
    public void LoadImage(string source)
    {
        var current = ++version;
        var loader = TvImageSources.Loader;
        var cached = loader.GetCached(source);
        if (cached != null)
        {
            ContentImage = cached.ImageWithRenderingMode(UIImageRenderingMode.AlwaysTemplate);
            return;
        }
        _ = LoadAsync(loader, source, current);
    }

    /// <summary>Stops a pending image load from landing (the content changed).</summary>
    public void CancelImage() => version++;

    async Task LoadAsync(ITvImageLoader loader, string source, int current)
    {
        var image = await loader.LoadAsync(source);
        if (image == null)
            return;
        BeginInvokeOnMainThread(() =>
        {
            if (current == version)
                ContentImage = image.ImageWithRenderingMode(UIImageRenderingMode.AlwaysTemplate);
        });
    }

    public override void DidUpdateFocus(UIFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
    {
        base.DidUpdateFocus(context, coordinator);
        TvLockupBehavior.Focus(this, context, FocusChanged);
    }
}

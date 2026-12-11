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
/// A person: their photo, or their initials on a white disc, with their name and a subtitle beneath. Drawn here rather
/// than with TVUIKit: on tvOS 27 a focused TVMonogramView (and TVMonogramContentConfiguration) draws a grey platter
/// with the circle shifted out of it, in a plain UIKit app too. The focus treatment follows Apple's: the disc lifts and
/// casts a shadow, tilts with the remote's touch surface, and the text steps down out of its way.
/// </summary>
public class TvMonogramNativeView : UIControl, ITvLockupNativeView
{
    const float TextHeight = 120;
    const float FocusedScale = 1.15f;

    readonly UIView lift = new() { UserInteractionEnabled = false };
    readonly UIView disc = new() { UserInteractionEnabled = false, ClipsToBounds = true, BackgroundColor = UIColor.FromWhiteAlpha(0.97f, 1) };
    readonly UILabel initials = new() { TextAlignment = UITextAlignment.Center, TextColor = UIColor.FromWhiteAlpha(0.32f, 1), AdjustsFontSizeToFitWidth = true };
    readonly UIImageView photo = new() { ContentMode = UIViewContentMode.ScaleAspectFill, ClipsToBounds = true };
    readonly UILabel title = new() { TextAlignment = UITextAlignment.Center, Font = UIFont.SystemFontOfSize(29, UIFontWeight.Medium), TextColor = UIColor.FromWhiteAlpha(1, 0.85f) };
    readonly UILabel subtitle = new() { TextAlignment = UITextAlignment.Center, Font = UIFont.SystemFontOfSize(23), TextColor = UIColor.FromWhiteAlpha(1, 0.55f) };
    NSPersonNameComponents? name;
    int version;
    CGSize contentSize = CGSize.Empty;

    public TvMonogramNativeView()
    {
        ClipsToBounds = false;
        IsAccessibilityElement = true;
        AccessibilityTraits = UIAccessibilityTrait.Button;
        lift.Layer.ShadowColor = UIColor.Black.CGColor;
        lift.Layer.ShadowOffset = new CGSize(0, 22);
        lift.Layer.ShadowRadius = 26;
        lift.Layer.ShadowOpacity = 0;
        disc.AddSubviews(initials, photo);
        lift.AddSubview(disc);
        AddSubviews(lift, title, subtitle);
        AddTilt();
        TvLockupBehavior.Wire(this, () => PrimaryAction);
    }

    public Action? PrimaryAction { get; set; }
    public Action<bool>? FocusChanged { get; set; }

    public override bool CanBecomeFocused => Enabled;

    public NSPersonNameComponents? PersonNameComponents
    {
        get => name;
        set
        {
            name = value;
            var formatter = new NSPersonNameComponentsFormatter { Style = NSPersonNameComponentsFormatterStyle.Abbreviated };
            initials.Text = value == null ? null : formatter.GetString(value);
        }
    }

    public string? Title
    {
        get => title.Text;
        set { title.Text = value; SetNeedsLayout(); }
    }

    public string? Subtitle
    {
        get => subtitle.Text;
        set { subtitle.Text = value; SetNeedsLayout(); }
    }

    public UIImage? Image
    {
        get => photo.Image;
        set
        {
            photo.Image = value;
            photo.Hidden = value == null;
            initials.Hidden = value != null;
        }
    }

    /// <summary>The disc's size; empty for the system's 250 points.</summary>
    public CGSize ContentSize
    {
        get => contentSize;
        set
        {
            contentSize = value;
            InvalidateIntrinsicContentSize();
            SetNeedsLayout();
        }
    }

    nfloat Diameter => contentSize.Width > 0 ? contentSize.Width : 250;

    // the disc with room under it for the name and the subtitle (and the lift's step down)
    public override CGSize SizeThatFits(CGSize size) => new(Diameter, Diameter + TextHeight);

    public override CGSize IntrinsicContentSize => SizeThatFits(CGSize.Empty);

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var d = Diameter;
        var x = (Bounds.Width - d) / 2;
        lift.Bounds = new CGRect(0, 0, d, d);
        lift.Center = new CGPoint(x + d / 2, d / 2);
        lift.Layer.ShadowPath = UIBezierPath.FromOval(lift.Bounds).CGPath;
        disc.Frame = lift.Bounds;
        disc.Layer.CornerRadius = d / 2;
        photo.Frame = disc.Bounds;
        initials.Frame = disc.Bounds.Inset(d * 0.14f, d * 0.14f);
        initials.Font = UIFont.SystemFontOfSize(d * 0.36f, UIFontWeight.Light);
        title.Frame = new CGRect(-20, d + 18, Bounds.Width + 40, 36);
        subtitle.Frame = new CGRect(-20, d + 54, Bounds.Width + 40, 30);
        AccessibilityLabel = string.Join(", ", new[] { title.Text, subtitle.Text }.Where(t => !string.IsNullOrWhiteSpace(t)));
    }

    // tilts the disc a little as the thumb moves on the remote's touch surface, like the system's focused content
    void AddTilt()
    {
        var horizontal = new UIInterpolatingMotionEffect("center.x", UIInterpolatingMotionEffectType.TiltAlongHorizontalAxis)
        {
            MinimumRelativeValue = NSNumber.FromFloat(-8),
            MaximumRelativeValue = NSNumber.FromFloat(8),
        };
        var vertical = new UIInterpolatingMotionEffect("center.y", UIInterpolatingMotionEffectType.TiltAlongVerticalAxis)
        {
            MinimumRelativeValue = NSNumber.FromFloat(-8),
            MaximumRelativeValue = NSNumber.FromFloat(8),
        };
        tilt = new UIMotionEffectGroup { MotionEffects = [horizontal, vertical] };
    }

    UIMotionEffectGroup? tilt;

    /// <summary>Loads <paramref name="source"/> into the disc (the initials show until then, or when it fails).</summary>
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
                UIView.Transition(disc, 0.25, UIViewAnimationOptions.TransitionCrossDissolve, () => Image = image, null!);
        });
    }

    public override void DidUpdateFocus(UIFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
    {
        base.DidUpdateFocus(context, coordinator);
        var focused = context.NextFocusedView == this;
        if (focused || context.PreviouslyFocusedView == this)
        {
            coordinator.AddCoordinatedAnimations(() => ApplyFocus(focused), null);
            if (tilt != null && focused && !UIAccessibility.IsReduceMotionEnabled)
                lift.AddMotionEffect(tilt);
            else if (tilt != null)
                lift.RemoveMotionEffect(tilt);
        }
        TvLockupBehavior.Focus(this, context, FocusChanged);
    }

    void ApplyFocus(bool focused)
    {
        lift.Transform = focused ? CGAffineTransform.MakeScale(FocusedScale, FocusedScale) : CGAffineTransform.MakeIdentity();
        lift.Layer.ShadowOpacity = focused ? 0.5f : 0;
        var step = focused ? Diameter * (FocusedScale - 1) / 2 + 6 : 0;
        title.Transform = CGAffineTransform.MakeTranslation(0, step);
        subtitle.Transform = CGAffineTransform.MakeTranslation(0, step);
        title.TextColor = UIColor.FromWhiteAlpha(1, focused ? 1 : 0.85f);
    }

    public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (Focused && presses.ToArray().Any(p => p.Type == UIPressType.Select))
            UIView.Animate(0.12, () => lift.Transform = CGAffineTransform.MakeScale(1.05f, 1.05f));
        base.PressesBegan(presses, evt);
    }

    // a plain UIControl doesn't turn the remote's Select into its primary action on tvOS (the system controls do)
    public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (presses.ToArray().Any(p => p.Type == UIPressType.Select))
        {
            UIView.Animate(0.18, () => ApplyFocus(Focused));
            if (Enabled && Focused)
            {
                SendActionForControlEvents(UIControlEvent.PrimaryActionTriggered);
                return;
            }
        }
        base.PressesEnded(presses, evt);
    }

    public override void PressesCancelled(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        UIView.Animate(0.18, () => ApplyFocus(Focused));
        base.PressesCancelled(presses, evt);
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

    // TVCaptionButtonView highlights on Play/Pause as well as Select, and when Play/Pause comes back up it calls
    // [self.target methodForSelector:self.action] with no nil check on a target nothing sets: a jump to address 0.
    // Play/Pause skips it and goes straight on up the responder chain (TvRemote, a player's handler); every other
    // press reaches TVUIKit as before.
    public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt) =>
        Route(presses, evt, (p, e) => base.PressesBegan(p, e), (r, p, e) => r.PressesBegan(p, e));

    public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt) =>
        Route(presses, evt, (p, e) => base.PressesEnded(p, e), (r, p, e) => r.PressesEnded(p, e));

    public override void PressesCancelled(NSSet<UIPress> presses, UIPressesEvent evt) =>
        Route(presses, evt, (p, e) => base.PressesCancelled(p, e), (r, p, e) => r.PressesCancelled(p, e));

    void Route(NSSet<UIPress> presses, UIPressesEvent evt, Action<NSSet<UIPress>, UIPressesEvent> toSelf, Action<UIResponder, NSSet<UIPress>, UIPressesEvent> toNext)
    {
        var all = presses.ToArray();
        var playPause = all.Where(p => p.Type == UIPressType.PlayPause).ToArray();
        var others = all.Where(p => p.Type != UIPressType.PlayPause).ToArray();
        if (others.Length > 0)
            toSelf(new NSSet<UIPress>(others), evt);
        if (playPause.Length > 0 && NextResponder is { } next)
            toNext(next, new NSSet<UIPress>(playPause), evt);
    }
}

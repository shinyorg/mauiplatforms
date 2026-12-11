using CoreAnimation;
using CoreGraphics;
using Foundation;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.TvOS.Handlers;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// Artwork loaded through <see cref="ITvImageLoader"/> that cross-fades when <see cref="Source"/> changes, with an
/// optional Ken Burns drift (a slow zoom, off when Reduce Motion is on). The hero's backdrop and title logo.
/// </summary>
public class ArtworkView : View
{
    public static readonly BindableProperty SourceProperty = BindableProperty.Create(nameof(Source), typeof(string), typeof(ArtworkView));
    public static readonly BindableProperty AspectProperty = BindableProperty.Create(nameof(Aspect), typeof(Aspect), typeof(ArtworkView), Aspect.AspectFill);
    public static readonly BindableProperty KenBurnsProperty = BindableProperty.Create(nameof(KenBurns), typeof(bool), typeof(ArtworkView), false);
    public static readonly BindableProperty CrossFadeDurationProperty = BindableProperty.Create(nameof(CrossFadeDuration), typeof(double), typeof(ArtworkView), 0.7);

    /// <summary>A URL, file path or bundle image name.</summary>
    public string? Source
    {
        get => (string?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    /// <summary>AspectFill (the default), AspectFit or Fill. AspectFit images sit at the leading edge (logos).</summary>
    public Aspect Aspect
    {
        get => (Aspect)GetValue(AspectProperty);
        set => SetValue(AspectProperty, value);
    }

    /// <summary>A slow zoom across the artwork while it shows (not under Reduce Motion).</summary>
    public bool KenBurns
    {
        get => (bool)GetValue(KenBurnsProperty);
        set => SetValue(KenBurnsProperty, value);
    }

    /// <summary>Seconds a change of artwork takes to cross-fade.</summary>
    public double CrossFadeDuration
    {
        get => (double)GetValue(CrossFadeDurationProperty);
        set => SetValue(CrossFadeDurationProperty, value);
    }
}

/// <summary>Two image layers that cross-fade, and the Ken Burns drift.</summary>
public class TvArtworkNativeView : UIView
{
    UIImageView front = new();
    UIImageView back = new();
    string? source;
    int version;
    bool kenBurns;
    UIViewContentMode mode = UIViewContentMode.ScaleAspectFill;
    NSObject? reduceMotionObserver;

    public TvArtworkNativeView()
    {
        ClipsToBounds = true;
        UserInteractionEnabled = false;
        BackgroundColor = UIColor.Clear;
        foreach (var layer in new[] { back, front })
        {
            layer.ContentMode = mode;
            layer.ClipsToBounds = true;
            AddSubview(layer);
        }
        back.Alpha = 0;
        reduceMotionObserver = UIView.Notifications.ObserveReduceMotionStatusDidChange((_, _) => UpdateKenBurns());
    }

    public double CrossFadeDuration { get; set; } = 0.7;

    public UIViewContentMode Mode
    {
        get => mode;
        set
        {
            mode = value;
            front.ContentMode = value;
            back.ContentMode = value;
            SetNeedsLayout();
        }
    }

    public bool KenBurns
    {
        get => kenBurns;
        set
        {
            kenBurns = value;
            UpdateKenBurns();
        }
    }

    public string? Source
    {
        get => source;
        set
        {
            if (source == value)
                return;
            source = value;
            _ = LoadAsync(value, ++version);
        }
    }

    async Task LoadAsync(string? from, int current)
    {
        if (string.IsNullOrWhiteSpace(from))
        {
            Show(null, current);
            return;
        }
        var loader = TvImageSources.Loader;
        var image = loader.GetCached(from!) ?? await loader.LoadAsync(from!);
        if (NSThread.IsMain)
            Show(image, current);
        else
            BeginInvokeOnMainThread(() => Show(image, current));
    }

    void Show(UIImage? image, int current)
    {
        if (current != version)
            return;
        if (front.Image == null && image != null && Window == null)
        {
            // first artwork before the view is on screen: no fade
            front.Image = image;
            UpdateKenBurns();
            return;
        }

        // the new artwork fades in over the old one, then becomes the front layer
        back.Image = image;
        back.Alpha = 0;
        BringSubviewToFront(back);
        StartKenBurns(back);
        UIView.Animate(CrossFadeDuration, 0, UIViewAnimationOptions.CurveEaseInOut | UIViewAnimationOptions.AllowUserInteraction | UIViewAnimationOptions.BeginFromCurrentState,
            () => back.Alpha = 1,
            () =>
            {
                if (current != version)
                    return;
                front.Image = null;
                front.Layer.RemoveAllAnimations();
                (front, back) = (back, front);
                back.Alpha = 0;
            });
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        foreach (var layer in new[] { front, back })
        {
            // a fitted image (a title logo) sits at the leading edge rather than centred
            if (mode == UIViewContentMode.ScaleAspectFit && layer.Image is { } image && image.Size.Height > 0 && Bounds.Height > 0)
            {
                var scale = Math.Min(Bounds.Width / image.Size.Width, Bounds.Height / image.Size.Height);
                layer.Frame = new CGRect(0, (Bounds.Height - image.Size.Height * scale) / 2, image.Size.Width * scale, image.Size.Height * scale);
            }
            else
            {
                layer.Frame = Bounds;
            }
        }
    }

    public override void MovedToWindow()
    {
        base.MovedToWindow();
        UpdateKenBurns();
    }

    void UpdateKenBurns()
    {
        if (!kenBurns || UIAccessibility.IsReduceMotionEnabled || Window == null)
        {
            front.Layer.RemoveAnimation("kenburns");
            back.Layer.RemoveAnimation("kenburns");
            return;
        }
        StartKenBurns(front);
    }

    void StartKenBurns(UIImageView layer)
    {
        if (!kenBurns || UIAccessibility.IsReduceMotionEnabled)
            return;
        layer.Layer.RemoveAnimation("kenburns");
        var zoom = CABasicAnimation.FromKeyPath("transform");
        zoom.From = NSValue.FromCATransform3D(CATransform3D.Identity);
        zoom.To = NSValue.FromCATransform3D(CATransform3D.MakeScale(1.1f, 1.1f, 1).Translate(-24, -10, 0));
        zoom.Duration = 22;
        zoom.AutoReverses = true;
        zoom.RepeatCount = float.MaxValue;
        zoom.TimingFunction = CAMediaTimingFunction.FromName(CAMediaTimingFunction.EaseInEaseOut);
        zoom.RemovedOnCompletion = false;
        layer.Layer.AddAnimation(zoom, "kenburns");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            reduceMotionObserver?.Dispose();
            reduceMotionObserver = null;
        }
        base.Dispose(disposing);
    }
}

public class ArtworkViewHandler() : TvOSViewHandler<ArtworkView, TvArtworkNativeView>(Mapper)
{
    public static readonly IPropertyMapper<ArtworkView, ArtworkViewHandler> Mapper = new PropertyMapper<ArtworkView, ArtworkViewHandler>(ViewMapper)
    {
        [nameof(ArtworkView.Source)] = (h, v) => h.PlatformView.Source = v.Source,
        [nameof(ArtworkView.KenBurns)] = (h, v) => h.PlatformView.KenBurns = v.KenBurns,
        [nameof(ArtworkView.CrossFadeDuration)] = (h, v) => h.PlatformView.CrossFadeDuration = v.CrossFadeDuration,
        [nameof(ArtworkView.Aspect)] = (h, v) => h.PlatformView.Mode = v.Aspect switch
        {
            Aspect.AspectFit => UIViewContentMode.ScaleAspectFit,
            Aspect.Fill => UIViewContentMode.ScaleToFill,
            Aspect.Center => UIViewContentMode.Center,
            _ => UIViewContentMode.ScaleAspectFill,
        },
    };

    protected override TvArtworkNativeView CreatePlatformView() => new();

    // artwork fills whatever it's given
    public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
    {
        var width = VirtualView.WidthRequest >= 0 ? VirtualView.WidthRequest : double.IsInfinity(widthConstraint) ? 0 : widthConstraint;
        var height = VirtualView.HeightRequest >= 0 ? VirtualView.HeightRequest : double.IsInfinity(heightConstraint) ? 0 : heightConstraint;
        return new Size(width, height);
    }
}

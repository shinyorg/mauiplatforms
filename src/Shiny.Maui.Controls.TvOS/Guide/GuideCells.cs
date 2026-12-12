using CoreGraphics;
using Foundation;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>A programme (or a "no information" gap) on a guide row.</summary>
sealed class GuideProgramCell : UICollectionViewCell
{
    public static readonly NSString Id = new(nameof(GuideProgramCell));

    readonly UILabel title = new() { Font = UIFont.BoldSystemFontOfSize(26) };
    readonly UILabel time = new() { Font = UIFont.SystemFontOfSize(20, UIFontWeight.Medium) };
    readonly UIView track = new() { Hidden = true };
    readonly UIView progress = new();
    GuideSegment? segment;
    GuideColors colors = new();
    TimeProvider clock = TimeProvider.System;   // the guide's, handed over in Bind: UIKit creates the cell

    [Export("initWithFrame:")]
    public GuideProgramCell(CGRect frame) : base(frame)
    {
        ContentView.Layer.CornerRadius = 12;
        ContentView.Layer.CornerCurve = CoreAnimation.CACornerCurve.Continuous;
        ContentView.ClipsToBounds = true;
        track.AddSubview(progress);
        ContentView.AddSubviews(title, time, track);
        IsAccessibilityElement = true;
    }

    public void Bind(GuideSegment value, GuideColors palette, TimeProvider time)
    {
        segment = value;
        colors = palette;
        clock = time;
        progress.BackgroundColor = palette.Accent;
        track.BackgroundColor = palette.Primary.ColorWithAlpha(0.12f);

        if (value.Program is { } p)
        {
            title.Text = p.Title;
            this.time.Text = TimeRange(value, p);
            AccessibilityLabel = $"{p.Title}, {this.time.Text}";
        }
        else
        {
            title.Text = palette.NoInformation;
            this.time.Text = null;
            AccessibilityLabel = palette.NoInformation;
        }
        UpdateStyle(Focused);
        SetNeedsLayout();
    }

    static string TimeRange(GuideSegment segment, IGuideProgram program)
    {
        var range = $"{program.Start.ToLocalTime():t} – {program.End.ToLocalTime():t}";
        return string.IsNullOrWhiteSpace(program.Subtitle) ? range : $"{range}  ·  {program.Subtitle}";
    }

    public void Refresh()
    {
        UpdateStyle(Focused);
        SetNeedsLayout();
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var b = ContentView.Bounds;
        var pad = b.Width > 60 ? 18 : 4;
        var width = (nfloat)Math.Max(0, b.Width - pad * 2);
        var top = (b.Height - 64) / 2;
        title.Frame = new CGRect(pad, top, width, 32);
        time.Frame = new CGRect(pad, top + 36, width, 26);
        time.Hidden = b.Width < 90;
        title.Hidden = b.Width < 28;

        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        var airing = segment?.Program != null && segment.IsAiring(now);
        track.Hidden = !airing;
        if (airing && segment != null)
        {
            track.Frame = new CGRect(0, b.Height - 5, b.Width, 5);
            var share = (now - segment.Program!.Start.ToUnixTimeSeconds()) / (double)Math.Max(1, segment.Program.End.ToUnixTimeSeconds() - segment.Program.Start.ToUnixTimeSeconds());
            progress.Frame = new CGRect(0, 0, b.Width * (nfloat)Math.Clamp(share, 0, 1), 5);
        }
    }

    public override void DidUpdateFocus(UIFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
    {
        base.DidUpdateFocus(context, coordinator);
        var focused = context.NextFocusedView == this;
        if (!focused && context.PreviouslyFocusedView != this)
            return;

        coordinator.AddCoordinatedAnimations(() =>
        {
            UpdateStyle(focused);
            Transform = focused ? CGAffineTransform.MakeScale(1.04f, 1.1f) : CGAffineTransform.MakeIdentity();
            Layer.ShadowOpacity = focused ? 0.5f : 0;
        }, null);
        Layer.ShadowColor = UIColor.Black.CGColor;
        Layer.ShadowRadius = 18;
        Layer.ShadowOffset = new CGSize(0, 10);
        Layer.ZPosition = focused ? 5 : 0;
    }

    void UpdateStyle(bool focused)
    {
        var airing = segment?.Program != null && segment.IsAiring(clock.GetUtcNow().ToUnixTimeSeconds());
        ContentView.BackgroundColor = focused ? colors.Focused
            : segment?.Program == null ? colors.Filler
            : airing ? colors.CellAiring
            : colors.Cell;
        title.TextColor = focused ? colors.FocusedText : segment?.Program == null ? colors.Secondary : colors.Primary;
        time.TextColor = focused ? colors.FocusedSecondary : colors.Secondary;
    }
}

/// <summary>A row's channel: its number, its logo (or its name when it has none, or until the logo arrives) and a favourite star.</summary>
sealed class GuideChannelCell : UICollectionViewCell
{
    public static readonly NSString Id = new(nameof(GuideChannelCell));

    readonly UIImageView logo = new() { ContentMode = UIViewContentMode.ScaleAspectFit, ClipsToBounds = true };
    readonly UILabel name = new() { Font = UIFont.SystemFontOfSize(24, UIFontWeight.Semibold), Lines = 2, TextAlignment = UITextAlignment.Center };
    readonly UILabel number = new() { Font = UIFont.MonospacedDigitSystemFontOfSize(18, UIFontWeight.Bold) };
    readonly UILabel star = new() { Text = "★", Font = UIFont.SystemFontOfSize(22), TextColor = UIColor.SystemYellow };
    readonly UILabel caption = new() { Font = UIFont.SystemFontOfSize(18, UIFontWeight.Medium), Lines = 1, TextAlignment = UITextAlignment.Center, LineBreakMode = UILineBreakMode.TailTruncation };
    string? logoSource;
    bool showName;

    [Export("initWithFrame:")]
    public GuideChannelCell(CGRect frame) : base(frame)
    {
        ContentView.Layer.CornerRadius = 12;
        ContentView.Layer.CornerCurve = CoreAnimation.CACornerCurve.Continuous;
        ContentView.AddSubviews(logo, name, caption, number, star);
        IsAccessibilityElement = true;
    }

    public void Bind(GuideChannel channel, GuideColors colors, ITvImageLoader loader, bool showName, bool showNumber)
    {
        this.showName = showName;
        ContentView.BackgroundColor = colors.Channel;
        name.TextColor = colors.Primary;
        caption.TextColor = colors.Secondary;
        number.TextColor = colors.Secondary;
        name.Text = channel.Name;
        caption.Text = channel.Name;
        number.Text = channel.Number;
        number.Hidden = !showNumber || string.IsNullOrEmpty(channel.Number);
        star.Hidden = !channel.IsFavorite;
        AccessibilityLabel = string.IsNullOrEmpty(channel.Number) ? channel.Name : $"{channel.Number} {channel.Name}";

        var source = channel.Logo;
        logoSource = source;
        logo.ContentMode = channel.FillLogo ? UIViewContentMode.ScaleAspectFill : UIViewContentMode.ScaleAspectFit;
        logo.Image = source == null ? null : loader.GetCached(source);
        ShowLogoOrName();
        if (source != null && logo.Image == null)
        {
            _ = loader.LoadAsync(source).ContinueWith(t =>
            {
                var image = t.Status == TaskStatus.RanToCompletion ? t.Result : null;
                if (image != null)
                    InvokeOnMainThread(() => ShowLoaded(source, image));
            }, TaskScheduler.Default);
        }
    }

    void ShowLoaded(string source, UIImage image)
    {
        if (logoSource != source)
            return;
        logo.Image = image;
        ShowLogoOrName();
    }

    void ShowLogoOrName()
    {
        logo.Hidden = logo.Image == null;
        name.Hidden = logo.Image != null;
        caption.Hidden = !showName || logo.Image == null;
        SetNeedsLayout();
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var b = ContentView.Bounds;
        const float captionHeight = 22;
        var left = number.Hidden ? 24 : 56;
        logo.Frame = caption.Hidden
            ? new CGRect(left, 14, b.Width - left - 28, b.Height - 28)
            : new CGRect(left, 8, b.Width - left - 28, b.Height - 16 - captionHeight);
        caption.Frame = new CGRect(left - 8, b.Height - 6 - captionHeight, b.Width - left - 12, captionHeight);
        name.Frame = new CGRect(left, 0, b.Width - left - 30, b.Height);
        number.Frame = new CGRect(16, 0, 40, b.Height);
        star.Frame = new CGRect(b.Width - 30, 6, 24, 24);
    }
}

/// <summary>A slot's time on the ruler, with a tick at its start.</summary>
sealed class GuideRulerCell : UICollectionReusableView
{
    public static readonly NSString Id = new(nameof(GuideRulerCell));
    readonly UILabel label = new() { Font = UIFont.SystemFontOfSize(22, UIFontWeight.Medium) };
    readonly UIView tick = new();

    [Export("initWithFrame:")]
    public GuideRulerCell(CGRect frame) : base(frame)
    {
        AddSubviews(tick, label);
    }

    // midnight names the day it starts, so scrolling into yesterday or tomorrow shows where the day turns
    public void Bind(DateTimeOffset time, GuideColors colors)
    {
        BackgroundColor = colors.Ruler;
        label.TextColor = colors.Secondary;
        tick.BackgroundColor = colors.Secondary.ColorWithAlpha(0.35f);
        var local = time.ToLocalTime();
        label.Text = local.TimeOfDay == TimeSpan.Zero ? $"{local:ddd} {local:t}" : local.ToString("t");
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        tick.Frame = new CGRect(0, Bounds.Height - 14, 2, 14);
        label.Frame = new CGRect(12, 0, Bounds.Width - 12, Bounds.Height - 4);
    }
}

/// <summary>The corner above the channel column: the day being looked at.</summary>
sealed class GuideCornerCell : UICollectionReusableView
{
    public static readonly NSString Id = new(nameof(GuideCornerCell));
    readonly UILabel label = new() { Font = UIFont.SystemFontOfSize(22, UIFontWeight.Bold) };
    long shownMinute = long.MinValue;

    [Export("initWithFrame:")]
    public GuideCornerCell(CGRect frame) : base(frame)
    {
        AddSubview(label);
    }

    public void Bind(DateTimeOffset time, GuideColors colors)
    {
        BackgroundColor = colors.Ruler;
        label.TextColor = colors.Primary;

        // asked on every scroll callback, but the left edge only moves in slot steps: format only when it has
        var minute = time.ToUnixTimeSeconds() / 60;
        if (minute == shownMinute)
            return;
        shownMinute = minute;
        label.Text = time.ToLocalTime().ToString("ddd d MMM");
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        label.Frame = new CGRect(24, 0, Bounds.Width - 24, Bounds.Height);
    }
}

/// <summary>The "now" line down the guide, with a pill on the ruler.</summary>
sealed class GuideNowLine : UICollectionReusableView
{
    public static readonly NSString Id = new(nameof(GuideNowLine));
    readonly UIView line = new();
    readonly UIView knob = new();

    [Export("initWithFrame:")]
    public GuideNowLine(CGRect frame) : base(frame)
    {
        UserInteractionEnabled = false;
        ClipsToBounds = false;
        knob.Layer.CornerRadius = 6;
        AddSubviews(line, knob);
    }

    public void Bind(GuideColors colors, nfloat rulerHeight)
    {
        line.BackgroundColor = colors.Accent.ColorWithAlpha(0.8f);
        knob.BackgroundColor = colors.Accent;
        knobTop = rulerHeight - 22;
        SetNeedsLayout();
    }

    nfloat knobTop = 34;

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var center = Bounds.Width / 2;
        line.Frame = new CGRect(center - 1, knobTop, 2, Bounds.Height - knobTop);
        knob.Frame = new CGRect(center - 6, knobTop, 12, 12);
    }
}

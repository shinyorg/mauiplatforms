using System.Windows.Input;
using CoreAnimation;
using CoreGraphics;
using Foundation;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.TvOS.Handlers;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>A chapter marker on a <see cref="TransportBar"/>: a notch in the track, and its title over the time while scrubbing.</summary>
public sealed record TransportChapter(TimeSpan Start, string Title);

/// <summary>Where a scrub is.</summary>
public enum TransportScrubState
{
    Began,
    Changed,
    Committed,
    Cancelled,
}

public sealed class TransportScrubEventArgs(TransportScrubState state, TimeSpan position) : EventArgs
{
    public TransportScrubState State { get; } = state;

    /// <summary>The scrub's target (for Committed, where to seek to).</summary>
    public TimeSpan Position { get; } = position;
}

public sealed class TransportSeekEventArgs(TimeSpan position) : EventArgs
{
    /// <summary>Where to seek to.</summary>
    public TimeSpan Position { get; } = position;
}

/// <summary>
/// The tvOS player's scrub bar: the track with what's played and buffered, chapter notches, elapsed and remaining
/// time (or a LIVE pill over a seekable window). Focused, Left/Right step by <see cref="SkipInterval"/> and a swipe on
/// the remote's touch surface scrubs with a floating time bubble (and a thumbnail from <see cref="ThumbnailProvider"/>);
/// Select commits (<see cref="SeekRequested"/> and <see cref="SeekCommand"/>), Menu puts the scrub back.
/// The bar never seeks anything itself: bind <see cref="Position"/> to the player and seek on <see cref="SeekRequested"/>.
/// </summary>
public class TransportBar : View
{
    public static readonly BindableProperty PositionProperty = BindableProperty.Create(nameof(Position), typeof(TimeSpan), typeof(TransportBar), TimeSpan.Zero);
    public static readonly BindableProperty DurationProperty = BindableProperty.Create(nameof(Duration), typeof(TimeSpan), typeof(TransportBar), TimeSpan.Zero);
    public static readonly BindableProperty BufferedPositionProperty = BindableProperty.Create(nameof(BufferedPosition), typeof(TimeSpan), typeof(TransportBar), TimeSpan.Zero);
    public static readonly BindableProperty ChaptersProperty = BindableProperty.Create(nameof(Chapters), typeof(IReadOnlyList<TransportChapter>), typeof(TransportBar));
    public static readonly BindableProperty IsLiveProperty = BindableProperty.Create(nameof(IsLive), typeof(bool), typeof(TransportBar), false);
    public static readonly BindableProperty SkipIntervalProperty = BindableProperty.Create(nameof(SkipInterval), typeof(TimeSpan), typeof(TransportBar), TimeSpan.FromSeconds(10));
    public static readonly BindableProperty TintColorProperty = BindableProperty.Create(nameof(TintColor), typeof(Color), typeof(TransportBar), Colors.White);
    public static readonly BindableProperty ShowsTimeLabelsProperty = BindableProperty.Create(nameof(ShowsTimeLabels), typeof(bool), typeof(TransportBar), true);
    public static readonly BindableProperty ThumbnailProviderProperty = BindableProperty.Create(nameof(ThumbnailProvider), typeof(Func<TimeSpan, Task<ImageSource?>>), typeof(TransportBar));
    public static readonly BindableProperty SeekCommandProperty = BindableProperty.Create(nameof(SeekCommand), typeof(ICommand), typeof(TransportBar));

    static readonly BindablePropertyKey IsScrubbingPropertyKey = BindableProperty.CreateReadOnly(nameof(IsScrubbing), typeof(bool), typeof(TransportBar), false);
    public static readonly BindableProperty IsScrubbingProperty = IsScrubbingPropertyKey.BindableProperty;

    /// <summary>Where playback is now (within the seekable window, when live).</summary>
    public TimeSpan Position
    {
        get => (TimeSpan)GetValue(PositionProperty);
        set => SetValue(PositionProperty, value);
    }

    /// <summary>The length of the video; when <see cref="IsLive"/>, the length of the seekable window behind live.</summary>
    public TimeSpan Duration
    {
        get => (TimeSpan)GetValue(DurationProperty);
        set => SetValue(DurationProperty, value);
    }

    /// <summary>How far the player has loaded ahead.</summary>
    public TimeSpan BufferedPosition
    {
        get => (TimeSpan)GetValue(BufferedPositionProperty);
        set => SetValue(BufferedPositionProperty, value);
    }

    /// <summary>Chapter markers (optional).</summary>
    public IReadOnlyList<TransportChapter>? Chapters
    {
        get => (IReadOnlyList<TransportChapter>?)GetValue(ChaptersProperty);
        set => SetValue(ChaptersProperty, value);
    }

    /// <summary>A live stream: a LIVE pill instead of the remaining time, red at the live edge, and how far behind it otherwise.</summary>
    public bool IsLive
    {
        get => (bool)GetValue(IsLiveProperty);
        set => SetValue(IsLiveProperty, value);
    }

    /// <summary>How far Left/Right step while focused (10 seconds by default).</summary>
    public TimeSpan SkipInterval
    {
        get => (TimeSpan)GetValue(SkipIntervalProperty);
        set => SetValue(SkipIntervalProperty, value);
    }

    /// <summary>The played part of the track and the playhead (white by default, as in the system player).</summary>
    public Color TintColor
    {
        get => (Color)GetValue(TintColorProperty);
        set => SetValue(TintColorProperty, value);
    }

    public bool ShowsTimeLabels
    {
        get => (bool)GetValue(ShowsTimeLabelsProperty);
        set => SetValue(ShowsTimeLabelsProperty, value);
    }

    /// <summary>A still for a time, shown over the bubble while scrubbing. Called as the scrub moves (one at a time).</summary>
    public Func<TimeSpan, Task<ImageSource?>>? ThumbnailProvider
    {
        get => (Func<TimeSpan, Task<ImageSource?>>?)GetValue(ThumbnailProviderProperty);
        set => SetValue(ThumbnailProviderProperty, value);
    }

    /// <summary>Run with the target <see cref="TimeSpan"/> when a scrub is committed.</summary>
    public ICommand? SeekCommand
    {
        get => (ICommand?)GetValue(SeekCommandProperty);
        set => SetValue(SeekCommandProperty, value);
    }

    /// <summary>True while a scrub is open (from the first step or swipe until Select or Menu).</summary>
    public bool IsScrubbing => (bool)GetValue(IsScrubbingProperty);

    /// <summary>A scrub was committed: seek here.</summary>
    public event EventHandler<TransportSeekEventArgs>? SeekRequested;

    /// <summary>Every step of a scrub: began, moved, committed or cancelled.</summary>
    public event EventHandler<TransportScrubEventArgs>? ScrubChanged;

    /// <summary>Opens a scrub at <paramref name="target"/> (as a swipe would), showing the bubble.</summary>
    public void Scrub(TimeSpan target) => (Handler?.PlatformView as TransportBarView)?.ScrubTo(target);

    /// <summary>Commits the open scrub, if any.</summary>
    public void CommitScrub() => (Handler?.PlatformView as TransportBarView)?.Commit();

    /// <summary>Puts the open scrub back, if any.</summary>
    public void CancelScrub() => (Handler?.PlatformView as TransportBarView)?.Cancel();

    /// <summary>Asks for a seek <see cref="SkipInterval"/> forward (1) or back (-1) from <see cref="Position"/>, without a scrub.</summary>
    internal void Skip(int direction)
    {
        if (Duration <= TimeSpan.Zero)
            return;
        var to = Position + SkipInterval * direction;
        RaiseScrub(TransportScrubState.Committed, to < TimeSpan.Zero ? TimeSpan.Zero : to > Duration ? Duration : to);
    }

    internal void RaiseScrub(TransportScrubState state, TimeSpan position)
    {
        SetValue(IsScrubbingPropertyKey, state is TransportScrubState.Began or TransportScrubState.Changed);
        ScrubChanged?.Invoke(this, new TransportScrubEventArgs(state, position));
        if (state != TransportScrubState.Committed)
            return;

        SeekRequested?.Invoke(this, new TransportSeekEventArgs(position));
        if (SeekCommand?.CanExecute(position) == true)
            SeekCommand.Execute(position);
    }
}

/// <summary>The native scrub bar behind <see cref="TransportBar"/>.</summary>
public class TransportBarView : UIView
{
    const float TrackHeight = 10;
    const float FocusedTrackHeight = 16;
    const float TrackArea = 28;
    const float LabelGap = 14;
    const float LabelHeight = 34;

    readonly UIView trackGroup = new() { ClipsToBounds = true };
    readonly UIView trackFill = new() { BackgroundColor = UIColor.White.ColorWithAlpha(0.28f) };
    readonly UIView bufferedFill = new() { BackgroundColor = UIColor.White.ColorWithAlpha(0.42f) };
    readonly UIView playedFill = new() { BackgroundColor = UIColor.White };
    readonly UIView ghost = new() { BackgroundColor = UIColor.White.ColorWithAlpha(0.9f), Alpha = 0 };
    readonly CAShapeLayer chapterMask = new();
    readonly UIView playhead = new() { BackgroundColor = UIColor.White, Alpha = 0 };
    readonly UILabel elapsedLabel = new() { TextColor = UIColor.White.ColorWithAlpha(0.72f) };
    readonly UILabel remainingLabel = new() { TextColor = UIColor.White.ColorWithAlpha(0.72f), TextAlignment = UITextAlignment.Right };
    readonly UIView livePill = new() { Hidden = true };
    readonly UILabel liveLabel = new() { Text = "LIVE", TextColor = UIColor.White, TextAlignment = UITextAlignment.Center };
    readonly UIView liveDot = new() { BackgroundColor = UIColor.White };

    // the floating bubble: a thumbnail, the chapter, and the time in a white capsule
    readonly UIView bubble = new() { Alpha = 0, UserInteractionEnabled = false };
    readonly UIImageView thumbnail = new() { ContentMode = UIViewContentMode.ScaleAspectFill, ClipsToBounds = true, Hidden = true, BackgroundColor = UIColor.FromWhiteAlpha(0.1f, 1) };
    readonly UILabel chapterLabel = new() { TextColor = UIColor.White, TextAlignment = UITextAlignment.Center, Lines = 1 };
    readonly UIView capsule = new() { BackgroundColor = UIColor.White };
    readonly UILabel bubbleTime = new() { TextColor = UIColor.FromRGB(10, 11, 18), TextAlignment = UITextAlignment.Center };
    readonly UILabel bubbleDelta = new() { TextColor = UIColor.FromRGB(90, 94, 110), TextAlignment = UITextAlignment.Center };

    readonly HashSet<UIPressType> taken = [];
    TimeSpan position, duration, buffered, skip = TimeSpan.FromSeconds(10);
    IReadOnlyList<TransportChapter> chapters = [];
    bool live, showsLabels = true, focused, scrubbing;
    TimeSpan target, panFrom;
    int thumbVersion;
    bool thumbLoading;

    public Action<TransportScrubState, TimeSpan>? ScrubChanged { get; set; }
    public Func<TimeSpan, Task<UIImage?>>? ThumbnailSource { get; set; }

    public TransportBarView()
    {
        ClipsToBounds = false;
        BackgroundColor = UIColor.Clear;

        trackGroup.AddSubviews(trackFill, bufferedFill, playedFill, ghost);
        trackGroup.Layer.Mask = chapterMask;
        AddSubviews(trackGroup, playhead, elapsedLabel, remainingLabel, livePill, bubble);
        livePill.AddSubviews(liveDot, liveLabel);
        capsule.AddSubviews(bubbleTime, bubbleDelta);
        bubble.AddSubviews(thumbnail, chapterLabel, capsule);

        elapsedLabel.Font = PlayerNavMotion.DigitsFont(25, UIFontWeight.Semibold);
        remainingLabel.Font = PlayerNavMotion.DigitsFont(25, UIFontWeight.Semibold);
        liveLabel.Font = PlayerNavMotion.Font(20, UIFontWeight.Heavy);
        chapterLabel.Font = PlayerNavMotion.Font(24, UIFontWeight.Semibold);
        bubbleTime.Font = PlayerNavMotion.DigitsFont(28, UIFontWeight.Bold);
        bubbleDelta.Font = PlayerNavMotion.DigitsFont(20, UIFontWeight.Semibold);
        chapterLabel.Layer.ShadowColor = UIColor.Black.CGColor;
        chapterLabel.Layer.ShadowOpacity = 0.6f;
        chapterLabel.Layer.ShadowRadius = 6;
        chapterLabel.Layer.ShadowOffset = CGSize.Empty;

        playhead.Layer.CornerRadius = 3;
        playhead.Layer.ShadowColor = UIColor.Black.CGColor;
        playhead.Layer.ShadowOpacity = 0.4f;
        playhead.Layer.ShadowRadius = 8;
        playhead.Layer.ShadowOffset = CGSize.Empty;
        livePill.Layer.CornerRadius = 8;
        liveDot.Layer.CornerRadius = 5;
        thumbnail.Layer.CornerRadius = 14;
        thumbnail.Layer.BorderColor = UIColor.White.ColorWithAlpha(0.35f).CGColor;
        thumbnail.Layer.BorderWidth = 2;
        thumbnail.Layer.CornerCurve = CACornerCurve.Continuous;
        capsule.Layer.CornerCurve = CACornerCurve.Continuous;
        bubble.Layer.ShadowColor = UIColor.Black.CGColor;
        bubble.Layer.ShadowOpacity = 0.45f;
        bubble.Layer.ShadowRadius = 18;
        bubble.Layer.ShadowOffset = new CGSize(0, 8);

        bubble.Transform = CGAffineTransform.MakeTranslation(0, 12);
        AddGestureRecognizer(new UIPanGestureRecognizer(OnPan) { AllowedTouchTypes = [new NSNumber((long)UITouchType.Indirect)] });

        IsAccessibilityElement = true;
        AccessibilityLabel = "Playback position";
        AccessibilityTraits = UIAccessibilityTrait.Adjustable;
        Refresh();
    }

    // ── Values ──────────────────────────────────────────────────────────

    public TimeSpan Position { get => position; set { position = value; Refresh(); } }
    public TimeSpan Duration { get => duration; set { duration = value; SetNeedsLayout(); Refresh(); } }
    public TimeSpan Buffered { get => buffered; set { buffered = value; SetNeedsLayout(); } }
    public TimeSpan SkipInterval { get => skip; set => skip = value <= TimeSpan.Zero ? TimeSpan.FromSeconds(10) : value; }
    public bool IsLive { get => live; set { live = value; Refresh(); } }
    public bool ShowsLabels { get => showsLabels; set { showsLabels = value; Refresh(); } }

    public IReadOnlyList<TransportChapter> Chapters
    {
        get => chapters;
        set { chapters = value; SetNeedsLayout(); }
    }

    public UIColor Tint
    {
        get => playedFill.BackgroundColor ?? UIColor.White;
        set
        {
            playedFill.BackgroundColor = value;
            playhead.BackgroundColor = value;
        }
    }

    public bool IsScrubbing => scrubbing;

    // ── Focus ───────────────────────────────────────────────────────────

    public override bool CanBecomeFocused => UserInteractionEnabled && !Hidden && Alpha > 0.01;

    // Left/Right belong to the bar while it has the focus: they step the scrub instead of moving away
    public override bool ShouldUpdateFocus(UIFocusUpdateContext context)
    {
        if (context.PreviouslyFocusedView == this && context.FocusHeading is UIFocusHeading.Left or UIFocusHeading.Right)
            return false;
        return base.ShouldUpdateFocus(context);
    }

    public override void DidUpdateFocus(UIFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
    {
        base.DidUpdateFocus(context, coordinator);
        if (context.NextFocusedView == this)
        {
            focused = true;
        }
        else if (context.PreviouslyFocusedView == this)
        {
            focused = false;
            Cancel();
        }
        else
        {
            return;
        }

        PlayerNavMotion.WithFocus(coordinator, () =>
        {
            LayoutTrack();
            playhead.Alpha = focused ? 1 : 0;
            var text = UIColor.White.ColorWithAlpha(focused ? 0.95f : 0.72f);
            elapsedLabel.TextColor = text;
            remainingLabel.TextColor = text;
        });
    }

    // ── Remote ──────────────────────────────────────────────────────────

    public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        var passed = presses.ToArray().Where(p => !TakePress(p.Type)).ToArray();
        if (passed.Length > 0)
            base.PressesBegan(new NSSet<UIPress>(passed), evt);
    }

    public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        var passed = presses.ToArray().Where(p => !taken.Remove(p.Type)).ToArray();
        if (passed.Length > 0)
            base.PressesEnded(new NSSet<UIPress>(passed), evt);
    }

    public override void PressesCancelled(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        var passed = presses.ToArray().Where(p => !taken.Remove(p.Type)).ToArray();
        if (passed.Length > 0)
            base.PressesCancelled(new NSSet<UIPress>(passed), evt);
    }

    bool TakePress(UIPressType type)
    {
        var handled = focused && type switch
        {
            UIPressType.LeftArrow => Step(-1),
            UIPressType.RightArrow => Step(1),
            UIPressType.Select or UIPressType.PlayPause when scrubbing => Commit(),
            UIPressType.Menu when scrubbing => Cancel(),
            _ => false,
        };
        if (handled)
            taken.Add(type);
        return handled;
    }

    bool Step(int direction)
    {
        if (duration <= TimeSpan.Zero)
            return true;
        ScrubTo((scrubbing ? target : position) + skip * direction);
        return true;
    }

    public override void AccessibilityIncrement() => Step(1);
    public override void AccessibilityDecrement() => Step(-1);

    void OnPan(UIPanGestureRecognizer pan)
    {
        if (!focused || duration <= TimeSpan.Zero || Bounds.Width <= 0)
            return;

        var moved = pan.TranslationInView(this);
        switch (pan.State)
        {
            case UIGestureRecognizerState.Began:
                panFrom = scrubbing ? target : position;
                break;

            // sideways only: a swipe up or down is the focus engine's
            case UIGestureRecognizerState.Changed when scrubbing || Math.Abs(moved.X) > Math.Abs(moved.Y) * 1.5:
                // a swipe across the whole bar moves a quarter of the video: at least a minute, at most twenty
                var span = TimeSpan.FromSeconds(Math.Clamp(duration.TotalSeconds / 4, 60, 1200));
                ScrubTo(panFrom + span * (double)(moved.X / Bounds.Width));
                break;
        }
    }

    // ── Scrubbing ───────────────────────────────────────────────────────

    public void ScrubTo(TimeSpan to)
    {
        var clamped = to < TimeSpan.Zero ? TimeSpan.Zero : to > duration ? duration : to;
        var began = !scrubbing;
        scrubbing = true;
        target = clamped;

        if (began)
        {
            ghost.Alpha = 1;
            PlayerNavMotion.Spring(0.35, () =>
            {
                bubble.Alpha = 1;
                bubble.Transform = CGAffineTransform.MakeIdentity();
                playhead.Alpha = 1;
            });
        }
        Refresh();
        LayoutTrack();
        LoadThumbnail();
        ScrubChanged?.Invoke(began ? TransportScrubState.Began : TransportScrubState.Changed, target);
    }

    public bool Commit()
    {
        if (!scrubbing)
            return false;
        var to = target;
        EndScrub();
        position = to;
        Refresh();
        LayoutTrack();
        ScrubChanged?.Invoke(TransportScrubState.Committed, to);
        return true;
    }

    public bool Cancel()
    {
        if (!scrubbing)
            return false;
        var at = target;
        EndScrub();
        Refresh();
        PlayerNavMotion.Spring(0.4, LayoutTrack);
        ScrubChanged?.Invoke(TransportScrubState.Cancelled, at);
        return true;
    }

    void EndScrub()
    {
        scrubbing = false;
        thumbVersion++;
        ghost.Alpha = 0;
        PlayerNavMotion.Ease(0.2, () =>
        {
            bubble.Alpha = 0;
            bubble.Transform = CGAffineTransform.MakeTranslation(0, 12);
            playhead.Alpha = focused ? 1 : 0;
        });
    }

    // one request at a time: when it lands (on whatever thread), fetch again if the scrub has moved on meanwhile
    async void LoadThumbnail()
    {
        if (ThumbnailSource == null || thumbLoading)
            return;

        thumbLoading = true;
        var at = target;
        var version = thumbVersion;
        UIImage? image = null;
        try
        {
            image = await ThumbnailSource(at);
        }
        catch
        {
            // no thumbnail is not a failure
        }

        BeginInvokeOnMainThread(() =>
        {
            thumbLoading = false;
            if (!scrubbing || version != thumbVersion)
                return;
            if (image != null)
            {
                thumbnail.Image = image;
                thumbnail.Hidden = false;
                SetNeedsLayout();
            }
            if (at != target)
                LoadThumbnail();
        });
    }

    // ── Drawing ─────────────────────────────────────────────────────────

    double Fraction(TimeSpan time) => duration <= TimeSpan.Zero ? 0 : Math.Clamp(time.TotalSeconds / duration.TotalSeconds, 0, 1);

    bool AtLiveEdge => live && (duration <= TimeSpan.Zero || duration - (scrubbing ? target : position) <= TimeSpan.FromSeconds(3));

    void Refresh()
    {
        var shown = scrubbing ? target : position;
        elapsedLabel.Hidden = !showsLabels;
        remainingLabel.Hidden = !showsLabels || live;
        livePill.Hidden = !showsLabels || !live;

        if (live)
        {
            var behind = duration - shown;
            elapsedLabel.Text = AtLiveEdge ? "" : $"−{PlayerNavMotion.Clock(behind)}";
            livePill.BackgroundColor = AtLiveEdge ? TvTheme.ToUI(TvTheme.Current.Live) : UIColor.White.ColorWithAlpha(0.22f);
            liveDot.Hidden = !AtLiveEdge;
            AccessibilityValue = AtLiveEdge ? "Live" : $"{PlayerNavMotion.Clock(behind)} behind live";
        }
        else
        {
            elapsedLabel.Text = PlayerNavMotion.Clock(shown);
            remainingLabel.Text = $"−{PlayerNavMotion.Clock(duration - shown)}";
            AccessibilityValue = $"{PlayerNavMotion.Clock(shown)} of {PlayerNavMotion.Clock(duration)}";
        }

        if (scrubbing)
        {
            bubbleTime.Text = live && AtLiveEdge ? "LIVE" : live ? $"−{PlayerNavMotion.Clock(duration - target)}" : PlayerNavMotion.Clock(target);
            var delta = target - position;
            bubbleDelta.Text = delta == TimeSpan.Zero ? "" : $"{(delta > TimeSpan.Zero ? "+" : "−")}{PlayerNavMotion.Clock(delta)}";
            var chapter = chapters.Where(c => c.Start <= target).OrderByDescending(c => c.Start).FirstOrDefault();
            chapterLabel.Text = chapter?.Title;
        }
        SetNeedsLayout();
    }

    public override CGSize SizeThatFits(CGSize size)
    {
        var width = size.Width >= nfloat.MaxValue / 2 ? 1200 : size.Width;
        return new CGSize(width, TrackArea + (showsLabels ? LabelGap + LabelHeight : 0));
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        LayoutTrack();
    }

    void LayoutTrack()
    {
        var bounds = Bounds;
        if (bounds.Width <= 0)
            return;

        var height = (nfloat)(focused || scrubbing ? FocusedTrackHeight : TrackHeight);
        var width = bounds.Width;
        var trackY = (TrackArea - height) / 2;
        trackGroup.Frame = new CGRect(0, trackY, width, height);
        trackGroup.Layer.CornerRadius = height / 2;

        var local = new CGRect(0, 0, width, height);
        trackFill.Frame = local;
        bufferedFill.Frame = new CGRect(0, 0, width * (nfloat)Fraction(live ? duration : buffered), height);
        var playedX = width * (nfloat)Fraction(scrubbing ? target : position);
        playedFill.Frame = new CGRect(0, 0, playedX, height);
        var ghostX = width * (nfloat)Fraction(position);
        ghost.Frame = new CGRect(ghostX - 2, 0, 4, height);
        LayoutChapterMask(local);

        var headHeight = (nfloat)(scrubbing ? 44 : 34);
        playhead.Frame = new CGRect(Math.Clamp((double)playedX - 3, 0, (double)width - 6), (TrackArea - headHeight) / 2, 6, headHeight);

        var labelsY = TrackArea + LabelGap;
        elapsedLabel.Frame = new CGRect(0, labelsY, width / 2, LabelHeight);
        remainingLabel.Frame = new CGRect(width / 2, labelsY, width / 2, LabelHeight);

        liveLabel.SizeToFit();
        var dot = liveDot.Hidden ? 0 : 18;
        var pillWidth = liveLabel.Frame.Width + 28 + dot;
        livePill.Frame = new CGRect(width - pillWidth, labelsY + 1, pillWidth, 32);
        liveDot.Frame = new CGRect(14, 11, 10, 10);
        liveLabel.Frame = new CGRect(14 + dot, 0, liveLabel.Frame.Width, 32);

        LayoutBubble(playedX, trackY);
    }

    void LayoutChapterMask(CGRect track)
    {
        var path = new UIBezierPath();
        var edges = chapters
            .Select(c => Fraction(c.Start))
            .Where(f => f > 0.002 && f < 0.998)
            .Select(f => track.Width * (nfloat)f)
            .OrderBy(x => x)
            .ToList();
        nfloat from = 0;
        foreach (var x in edges)
        {
            path.AppendPath(UIBezierPath.FromRect(new CGRect(from, 0, Math.Max(0, (double)(x - 2 - from)), track.Height)));
            from = x + 2;
        }
        path.AppendPath(UIBezierPath.FromRect(new CGRect(from, 0, Math.Max(0, (double)(track.Width - from)), track.Height)));
        chapterMask.Frame = track;
        chapterMask.Path = path.CGPath;
    }

    void LayoutBubble(nfloat x, nfloat trackY)
    {
        bubbleTime.SizeToFit();
        bubbleDelta.SizeToFit();
        var hasDelta = !string.IsNullOrEmpty(bubbleDelta.Text);
        var capsuleWidth = (nfloat)Math.Max(132, (double)(bubbleTime.Frame.Width + (hasDelta ? bubbleDelta.Frame.Width + 14 : 0) + 40));
        const float capsuleHeight = 48;

        var thumbSize = thumbnail.Hidden ? CGSize.Empty : new CGSize(384, 216);
        var hasChapter = !string.IsNullOrEmpty(chapterLabel.Text);
        var chapterHeight = (nfloat)(hasChapter ? 36 : 0);
        var bubbleWidth = (nfloat)Math.Max((double)capsuleWidth, (double)thumbSize.Width);
        var bubbleHeight = thumbSize.Height + (thumbSize.Height > 0 ? 12 : 0) + chapterHeight + capsuleHeight;

        var left = Math.Clamp((double)(x - bubbleWidth / 2), -24, (double)(Bounds.Width - bubbleWidth + 24));
        var transform = bubble.Transform;
        bubble.Transform = CGAffineTransform.MakeIdentity();
        bubble.Frame = new CGRect(left, trackY - 22 - bubbleHeight, bubbleWidth, bubbleHeight);
        bubble.Transform = transform;

        nfloat y = 0;
        if (thumbSize.Height > 0)
        {
            thumbnail.Frame = new CGRect((bubbleWidth - thumbSize.Width) / 2, 0, thumbSize.Width, thumbSize.Height);
            y = thumbSize.Height + 12;
        }
        chapterLabel.Hidden = !hasChapter;
        chapterLabel.Frame = new CGRect(-60, y, bubbleWidth + 120, chapterHeight - 6);
        y += chapterHeight;

        capsule.Frame = new CGRect((bubbleWidth - capsuleWidth) / 2, y, capsuleWidth, capsuleHeight);
        capsule.Layer.CornerRadius = capsuleHeight / 2;
        var contentWidth = bubbleTime.Frame.Width + (hasDelta ? bubbleDelta.Frame.Width + 14 : 0);
        var start = (capsuleWidth - contentWidth) / 2;
        bubbleTime.Frame = new CGRect(start, 0, bubbleTime.Frame.Width, capsuleHeight);
        bubbleDelta.Hidden = !hasDelta;
        bubbleDelta.Frame = new CGRect(start + bubbleTime.Frame.Width + 14, 1, bubbleDelta.Frame.Width, capsuleHeight);
    }
}

public class TransportBarHandler() : TvOSViewHandler<TransportBar, TransportBarView>(Mapper)
{
    public static readonly IPropertyMapper<TransportBar, TransportBarHandler> Mapper = new PropertyMapper<TransportBar, TransportBarHandler>(ViewMapper)
    {
        [nameof(TransportBar.Position)] = (h, v) => h.PlatformView.Position = v.Position,
        [nameof(TransportBar.Duration)] = (h, v) => h.PlatformView.Duration = v.Duration,
        [nameof(TransportBar.BufferedPosition)] = (h, v) => h.PlatformView.Buffered = v.BufferedPosition,
        [nameof(TransportBar.Chapters)] = (h, v) => h.PlatformView.Chapters = v.Chapters ?? [],
        [nameof(TransportBar.IsLive)] = (h, v) => h.PlatformView.IsLive = v.IsLive,
        [nameof(TransportBar.SkipInterval)] = (h, v) => h.PlatformView.SkipInterval = v.SkipInterval,
        [nameof(TransportBar.TintColor)] = (h, v) => h.PlatformView.Tint = TvTheme.ToUI(v.TintColor ?? Colors.White),
        [nameof(TransportBar.ShowsTimeLabels)] = (h, v) => h.PlatformView.ShowsLabels = v.ShowsTimeLabels,
    };

    protected override TransportBarView CreatePlatformView() => new();

    // read the way that returns null once disconnected
    TransportBar? Bar => ((IViewHandler)this).VirtualView as TransportBar;

    protected override void ConnectHandler(TransportBarView platformView)
    {
        base.ConnectHandler(platformView);
        platformView.ScrubChanged = (state, at) => Bar?.RaiseScrub(state, at);
        platformView.ThumbnailSource = LoadThumbnail;
    }

    protected override void DisconnectHandler(TransportBarView platformView)
    {
        platformView.ScrubChanged = null;
        platformView.ThumbnailSource = null;
        base.DisconnectHandler(platformView);
    }

    async Task<UIImage?> LoadThumbnail(TimeSpan at)
    {
        if (Bar?.ThumbnailProvider is not { } provider)
            return null;
        var source = TvImageSources.ToLoaderSource(await provider(at));
        return source == null ? null : await TvImageSources.Loader.LoadAsync(source);
    }
}

static partial class TvControlsRegistration
{
    static partial void AddPlayerHandlers(IMauiHandlersCollection handlers)
    {
        handlers.AddHandler<TransportBar>(static _ => new TransportBarHandler());
        handlers.AddHandler<TvGlassView>(static _ => new TvGlassViewHandler());
        handlers.AddHandler<PlayerInfoOverlay>(static _ => new PlayerInfoOverlayHandler());
    }
}

using System.Windows.Input;
using CoreFoundation;
using CoreGraphics;
using Foundation;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.TvOS;
using Microsoft.Maui.Platform.TvOS.Handlers;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// The mini guide: one row of channel cards (what's on now, how far through it is, and what's next) to lay over
/// video along the bottom of the screen. Left/Right browse channels, Select switches. It shares
/// <see cref="GuideChannel"/> with <see cref="ProgramGuide"/>.
/// </summary>
public class MiniGuide : View
{
    IMiniGuidePlatform? platform;

    public static readonly BindableProperty ChannelsProperty = BindableProperty.Create(nameof(Channels), typeof(IReadOnlyList<GuideChannel>), typeof(MiniGuide), Array.Empty<GuideChannel>());
    public static readonly BindableProperty CurrentIndexProperty = BindableProperty.Create(nameof(CurrentIndex), typeof(int), typeof(MiniGuide), -1);
    public static readonly BindableProperty ChannelSelectedCommandProperty = BindableProperty.Create(nameof(ChannelSelectedCommand), typeof(ICommand), typeof(MiniGuide));
    public static readonly BindableProperty AccentColorProperty = BindableProperty.Create(nameof(AccentColor), typeof(Color), typeof(MiniGuide));
    public static readonly BindableProperty CardColorProperty = BindableProperty.Create(nameof(CardColor), typeof(Color), typeof(MiniGuide), Color.FromArgb("#D91A1C24"));
    public static readonly BindableProperty CardWidthProperty = BindableProperty.Create(nameof(CardWidth), typeof(double), typeof(MiniGuide), 460d);

    /// <summary>The channels, left to right.</summary>
    public IReadOnlyList<GuideChannel> Channels { get => (IReadOnlyList<GuideChannel>)GetValue(ChannelsProperty); set => SetValue(ChannelsProperty, value); }

    /// <summary>The channel being watched: marked, and where the focus starts.</summary>
    public int CurrentIndex { get => (int)GetValue(CurrentIndexProperty); set => SetValue(CurrentIndexProperty, value); }

    /// <summary>Runs on Select with the <see cref="GuideFocus"/> (what's on now on that channel).</summary>
    public ICommand? ChannelSelectedCommand { get => (ICommand?)GetValue(ChannelSelectedCommandProperty); set => SetValue(ChannelSelectedCommandProperty, value); }

    public Color? AccentColor { get => (Color?)GetValue(AccentColorProperty); set => SetValue(AccentColorProperty, value); }

    /// <summary>The cards' resting colour: translucent by default, to sit over video.</summary>
    public Color CardColor { get => (Color)GetValue(CardColorProperty); set => SetValue(CardColorProperty, value); }
    public double CardWidth { get => (double)GetValue(CardWidthProperty); set => SetValue(CardWidthProperty, value); }

    public TimeProvider Time { get; set; } = TimeProvider.System;

    /// <summary>Channels came into view with no programmes loaded: set them and call <see cref="ChannelsUpdated"/>.</summary>
    public event EventHandler<GuideChannelsNeededEventArgs>? ChannelsNeeded;
    public event EventHandler<GuideFocus>? FocusChanged;
    public event EventHandler<GuideFocus>? ChannelSelected;

    /// <summary>Call after setting programmes on some channels.</summary>
    public void ChannelsUpdated(IReadOnlyCollection<int> indexes) => platform?.Reload(indexes);

    /// <summary>Scrolls to and focuses the <see cref="CurrentIndex"/> channel.</summary>
    public void FocusCurrent() => platform?.FocusIndex(CurrentIndex);

    public MiniGuide()
    {
        HeightRequest = 300;
    }

    internal void Attach(IMiniGuidePlatform? p) => platform = p;
    internal void RaiseChannelsNeeded(int first, int last) => ChannelsNeeded?.Invoke(this, new GuideChannelsNeededEventArgs(first, last));
    internal void RaiseFocus(GuideFocus focus) => FocusChanged?.Invoke(this, focus);

    internal void RaiseSelected(GuideFocus focus)
    {
        ChannelSelected?.Invoke(this, focus);
        if (ChannelSelectedCommand?.CanExecute(focus) == true)
            ChannelSelectedCommand.Execute(focus);
    }

    /// <summary>What's on <paramref name="channel"/> at <paramref name="now"/>, and the programme after it.</summary>
    public static (IGuideProgram? Now, IGuideProgram? Next) NowAndNext(GuideChannel channel, DateTimeOffset now)
    {
        var ordered = (channel.Programs ?? []).OrderBy(p => p.Start).ToList();
        var current = ordered.FirstOrDefault(p => p.Start <= now && p.End > now);
        var next = ordered.FirstOrDefault(p => p.Start >= (current?.End ?? now));
        return (current, next);
    }
}

interface IMiniGuidePlatform
{
    void Reload(IReadOnlyCollection<int> indexes);
    void FocusIndex(int index);
}

sealed class MiniGuideCell : UICollectionViewCell
{
    public static readonly NSString Id = new(nameof(MiniGuideCell));

    readonly UIView card = new();
    readonly UIImageView logo = new() { ContentMode = UIViewContentMode.ScaleAspectFit };
    readonly UILabel number = new() { Font = UIFont.MonospacedDigitSystemFontOfSize(22, UIFontWeight.Bold) };
    readonly UILabel name = new() { Font = UIFont.SystemFontOfSize(24, UIFontWeight.Semibold) };
    readonly UILabel live = new() { Font = UIFont.SystemFontOfSize(17, UIFontWeight.Heavy), Text = "WATCHING", TextAlignment = UITextAlignment.Center };
    readonly UILabel nowTitle = new() { Font = UIFont.BoldSystemFontOfSize(30) };
    readonly UILabel nowTime = new() { Font = UIFont.SystemFontOfSize(21, UIFontWeight.Medium) };
    readonly UIView track = new();
    readonly UIView progress = new();
    readonly UILabel next = new() { Font = UIFont.SystemFontOfSize(22) };
    string? logoSource;
    UIColor cardColor = UIColor.DarkGray;
    UIColor accent = UIColor.SystemBlue;

    [Export("initWithFrame:")]
    public MiniGuideCell(CGRect frame) : base(frame)
    {
        card.Layer.CornerRadius = 20;
        card.Layer.CornerCurve = CoreAnimation.CACornerCurve.Continuous;
        card.ClipsToBounds = true;
        live.Layer.CornerRadius = 8;
        live.ClipsToBounds = true;
        track.Layer.CornerRadius = 3;
        track.ClipsToBounds = true;
        track.AddSubview(progress);
        card.AddSubviews(logo, number, name, live, nowTitle, nowTime, track, next);
        ContentView.AddSubview(card);
        Layer.ShadowColor = UIColor.Black.CGColor;
        Layer.ShadowRadius = 22;
        Layer.ShadowOffset = new CGSize(0, 14);
        IsAccessibilityElement = true;
    }

    public void Bind(GuideChannel channel, bool watching, DateTimeOffset now, UIColor cardColor, UIColor accent, ITvImageLoader loader)
    {
        this.cardColor = cardColor;
        this.accent = accent;
        number.Text = channel.Number;
        name.Text = channel.Name;
        live.Hidden = !watching;
        live.BackgroundColor = accent;

        var (current, upcoming) = MiniGuide.NowAndNext(channel, now);
        nowTitle.Text = current?.Title ?? (channel.Programs == null ? "…" : "No information");
        nowTime.Text = current == null ? null : $"{current.Start.ToLocalTime():t} – {current.End.ToLocalTime():t}  ·  {Math.Max(0, (int)(current.End - now).TotalMinutes)} min left";
        next.Text = upcoming == null ? null : $"Next  {upcoming.Start.ToLocalTime():t}  {upcoming.Title}";
        track.Hidden = current == null;
        share = current == null ? 0 : Math.Clamp((now - current.Start).TotalSeconds / Math.Max(1, (current.End - current.Start).TotalSeconds), 0, 1);
        AccessibilityLabel = $"{channel.Number} {channel.Name}, now {nowTitle.Text}{(upcoming == null ? "" : $", next {upcoming.Title}")}";

        logoSource = channel.Logo;
        logo.Image = channel.Logo == null ? null : loader.GetCached(channel.Logo);
        name.Hidden = logo.Image != null;
        logo.Hidden = logo.Image == null;
        var source = channel.Logo;
        if (source != null && logo.Image == null)
        {
            _ = loader.LoadAsync(source).ContinueWith(t =>
            {
                var image = t.Status == TaskStatus.RanToCompletion ? t.Result : null;
                if (image != null)
                    InvokeOnMainThread(() => ShowLogo(source, image));
            }, TaskScheduler.Default);
        }
        UpdateStyle(Focused);
        SetNeedsLayout();
    }

    double share;

    void ShowLogo(string source, UIImage image)
    {
        if (logoSource != source)
            return;
        logo.Image = image;
        logo.Hidden = false;
        name.Hidden = true;
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        card.Frame = ContentView.Bounds;
        var w = card.Bounds.Width;
        const float pad = 28;
        number.Frame = new CGRect(pad, 22, 60, 34);
        logo.Frame = new CGRect(pad + 64, 18, 150, 42);
        name.Frame = new CGRect(pad + 64, 22, w - pad * 2 - 64 - 140, 34);
        live.Frame = new CGRect(w - pad - 124, 26, 124, 28);
        nowTitle.Frame = new CGRect(pad, 80, w - pad * 2, 38);
        nowTime.Frame = new CGRect(pad, 122, w - pad * 2, 28);
        track.Frame = new CGRect(pad, 162, w - pad * 2, 6);
        progress.Frame = new CGRect(0, 0, track.Bounds.Width * (nfloat)share, 6);
        next.Frame = new CGRect(pad, 184, w - pad * 2, 30);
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
            Transform = focused ? CGAffineTransform.MakeScale(1.07f, 1.07f) : CGAffineTransform.MakeIdentity();
            Layer.ShadowOpacity = focused ? 0.6f : 0;
        }, null);
    }

    void UpdateStyle(bool focused)
    {
        card.BackgroundColor = focused ? UIColor.FromRGB(0xF2, 0xF2, 0xF7) : cardColor;
        var primary = focused ? UIColor.Black : UIColor.White;
        var secondary = focused ? UIColor.FromWhiteAlpha(0, 0.6f) : UIColor.FromWhiteAlpha(1, 0.65f);
        nowTitle.TextColor = primary;
        name.TextColor = primary;
        number.TextColor = secondary;
        nowTime.TextColor = secondary;
        next.TextColor = secondary;
        live.TextColor = UIColor.White;
        track.BackgroundColor = focused ? UIColor.FromWhiteAlpha(0, 0.12f) : UIColor.FromWhiteAlpha(1, 0.18f);
        progress.BackgroundColor = accent;
    }
}

public class MiniGuideHandler() : TvOSViewHandler<MiniGuide, UICollectionView>(Mapper), IMiniGuidePlatform
{
    public static readonly IPropertyMapper<MiniGuide, MiniGuideHandler> Mapper = new PropertyMapper<MiniGuide, MiniGuideHandler>(ViewMapper)
    {
        [nameof(MiniGuide.Channels)] = (h, v) => h.ReloadAll(),
        [nameof(MiniGuide.CurrentIndex)] = (h, v) => h.ReloadAll(),
        [nameof(MiniGuide.AccentColor)] = (h, v) => h.ReloadAll(),
        [nameof(MiniGuide.CardColor)] = (h, v) => h.ReloadAll(),
        [nameof(MiniGuide.CardWidth)] = (h, v) => h.UpdateLayout(),
    };

    Source? source;
    NSTimer? timer;

    protected override UICollectionView CreatePlatformView()
    {
        var layout = new UICollectionViewFlowLayout
        {
            ScrollDirection = UICollectionViewScrollDirection.Horizontal,
            MinimumLineSpacing = 36,
            SectionInset = new UIEdgeInsets(30, (nfloat)TvTheme.Current.Gutter, 30, (nfloat)TvTheme.Current.Gutter),
        };
        var view = new UICollectionView(CGRect.Empty, layout)
        {
            BackgroundColor = UIColor.Clear,
            ClipsToBounds = false,
            RemembersLastFocusedIndexPath = true,
            ShowsHorizontalScrollIndicator = false,
        };
        view.RegisterClassForCell(typeof(MiniGuideCell), MiniGuideCell.Id);
        return view;
    }

    protected override void ConnectHandler(UICollectionView platformView)
    {
        base.ConnectHandler(platformView);
        source = new Source(this);
        platformView.DataSource = source;
        platformView.Delegate = source;
        VirtualView.Attach(this);
        timer = NSTimer.CreateRepeatingScheduledTimer(TimeSpan.FromSeconds(30), _ => RefreshVisible());
        UpdateLayout();
    }

    protected override void DisconnectHandler(UICollectionView platformView)
    {
        timer?.Invalidate();
        timer = null;
        VirtualView?.Attach(null);
        platformView.DataSource = null!;
        platformView.Delegate = null!;
        base.DisconnectHandler(platformView);
    }

    void UpdateLayout()
    {
        if (PlatformView.CollectionViewLayout is UICollectionViewFlowLayout flow)
            flow.ItemSize = new CGSize(VirtualView.CardWidth, 236);
    }

    void ReloadAll()
    {
        if (source == null)
            return;
        PlatformView.ReloadData();
        DispatchQueue.MainQueue.DispatchAsync(() => source?.RequestVisible(PlatformView));
    }

    void RefreshVisible()
    {
        foreach (var path in PlatformView.IndexPathsForVisibleItems)
            source?.Rebind(PlatformView, path);
    }

    public void Reload(IReadOnlyCollection<int> indexes)
    {
        foreach (var i in indexes.Where(i => i >= 0 && i < VirtualView.Channels.Count))
            source?.Rebind(PlatformView, NSIndexPath.FromItemSection(i, 0));
    }

    public void FocusIndex(int index)
    {
        if (index < 0 || index >= VirtualView.Channels.Count)
            return;
        var path = NSIndexPath.FromItemSection(index, 0);
        PlatformView.ScrollToItem(path, UICollectionViewScrollPosition.CenteredHorizontally, false);
        PlatformView.LayoutIfNeeded();
        var cell = PlatformView.CellForItem(path);
        if (cell != null)
            TvOSFocusSystem.RequestFocus(cell);
    }

    sealed class Source(MiniGuideHandler handler) : UICollectionViewDelegate, IUICollectionViewDataSource
    {
        readonly HashSet<int> requested = [];

        MiniGuide Guide => handler.VirtualView;

        public nint GetItemsCount(UICollectionView collectionView, nint section) => Guide.Channels.Count;

        public UICollectionViewCell GetCell(UICollectionView collectionView, NSIndexPath indexPath)
        {
            var cell = (MiniGuideCell)collectionView.DequeueReusableCell(MiniGuideCell.Id, indexPath);
            Bind(cell, (int)indexPath.Item);
            return cell;
        }

        void Bind(MiniGuideCell cell, int index)
        {
            var guide = Guide;
            cell.Bind(
                guide.Channels[index],
                index == guide.CurrentIndex,
                guide.Time.GetUtcNow(),
                TvTheme.ToUI(guide.CardColor),
                TvTheme.ToUI(guide.AccentColor ?? TvTheme.Current.Accent),
                TvImageSources.Loader);
        }

        public void Rebind(UICollectionView view, NSIndexPath path)
        {
            if (view.CellForItem(path) is MiniGuideCell cell && path.Item < Guide.Channels.Count)
                Bind(cell, (int)path.Item);
        }

        public override void ItemSelected(UICollectionView collectionView, NSIndexPath indexPath)
        {
            var focus = FocusAt((int)indexPath.Item);
            if (focus != null)
                Guide.RaiseSelected(focus);
        }

        public override void DidUpdateFocus(UICollectionView collectionView, UICollectionViewFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
        {
            var focus = context.NextFocusedIndexPath is { } path ? FocusAt((int)path.Item) : null;
            if (focus != null)
                Guide.RaiseFocus(focus);
        }

        public override void Scrolled(UIScrollView scrollView) => RequestVisible((UICollectionView)scrollView);

        public void RequestVisible(UICollectionView view)
        {
            var missing = view.IndexPathsForVisibleItems
                .Select(p => (int)p.Item)
                .Where(i => i < Guide.Channels.Count && Guide.Channels[i].Programs == null && !requested.Contains(i))
                .Order()
                .ToList();
            if (missing.Count == 0)
                return;
            requested.UnionWith(missing);
            Guide.RaiseChannelsNeeded(missing[0], missing[^1]);
        }

        GuideFocus? FocusAt(int index)
        {
            if (index < 0 || index >= Guide.Channels.Count)
                return null;
            var channel = Guide.Channels[index];
            var now = Guide.Time.GetUtcNow();
            var (current, _) = MiniGuide.NowAndNext(channel, now);
            return new GuideFocus(channel, index, current, current?.Start ?? now, current?.End ?? now);
        }
    }
}

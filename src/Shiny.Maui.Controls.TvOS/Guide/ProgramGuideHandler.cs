using CoreFoundation;
using CoreGraphics;
using Foundation;
using Microsoft.Maui;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.TvOS;
using Microsoft.Maui.Platform.TvOS.Handlers;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>The guide's collection view: time only moves through <see cref="ShowTime"/>, and focus can be redirected.</summary>
sealed class GuideCollectionView(GuideLayout layout) : UICollectionView(CGRect.Empty, layout)
{
    public Action? FirstLayout { get; set; }
    bool laidOut;

    /// <summary>Where a redirected focus move goes (see GuideSource.ShouldUpdateFocus).</summary>
    public UIView? FocusTarget { get; set; }

    public GuideLayout GuideLayout => layout;

    public override IUIFocusEnvironment[] PreferredFocusEnvironments =>
        FocusTarget != null ? [FocusTarget] : base.PreferredFocusEnvironments;

    // Sideways scrolls from anything but ShowTime are dropped: the focus engine scrolls a newly focused programme into
    // view a little at a time, which drifted the guide to odd times. Up and down pass.
    public override void SetContentOffset(CGPoint contentOffset, bool animated) =>
        base.SetContentOffset(new CGPoint(base.ContentOffset.X, contentOffset.Y), animated);

    public override CGPoint ContentOffset
    {
        get => base.ContentOffset;
        set => base.ContentOffset = new CGPoint(base.ContentOffset.X, value.Y);
    }

    /// <summary>The one way the guide moves through time: its left edge to the slot at or before <paramref name="x"/>.</summary>
    public void ShowTime(nfloat x) => base.ContentOffset = new CGPoint(layout.Metrics.SnapBack(x), base.ContentOffset.Y);

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        if (!laidOut && Bounds.Width > 0 && Bounds.Height > 0)
        {
            laidOut = true;
            FirstLayout?.Invoke();
        }
    }
}

public class ProgramGuideHandler() : TvOSViewHandler<ProgramGuide, UICollectionView>(Mapper), IProgramGuidePlatform
{
    public static readonly IPropertyMapper<ProgramGuide, ProgramGuideHandler> Mapper = new PropertyMapper<ProgramGuide, ProgramGuideHandler>(ViewMapper)
    {
        [nameof(ProgramGuide.ChannelColumnWidth)] = MapGeometry,
        [nameof(ProgramGuide.RowHeight)] = MapGeometry,
        [nameof(ProgramGuide.RulerHeight)] = MapGeometry,
        [nameof(ProgramGuide.PointsPerMinute)] = MapGeometry,
        [nameof(ProgramGuide.SlotMinutes)] = MapGeometry,
        [nameof(ProgramGuide.AccentColor)] = MapColors,
        [nameof(ProgramGuide.CellColor)] = MapColors,
        [nameof(ProgramGuide.AiringCellColor)] = MapColors,
        [nameof(ProgramGuide.FillerCellColor)] = MapColors,
        [nameof(ProgramGuide.FocusedCellColor)] = MapColors,
        [nameof(ProgramGuide.FocusedTextColor)] = MapColors,
        [nameof(ProgramGuide.TextColor)] = MapColors,
        [nameof(ProgramGuide.SecondaryTextColor)] = MapColors,
        [nameof(ProgramGuide.ChannelColor)] = MapColors,
        [nameof(ProgramGuide.RulerColor)] = MapColors,
        [nameof(ProgramGuide.NoInformationText)] = MapColors,
        [nameof(ProgramGuide.ShowChannelNames)] = MapChannels,
        [nameof(ProgramGuide.ShowChannelNumbers)] = MapChannels,
        [nameof(ProgramGuide.FollowNow)] = MapFollowNow,
    };

    GuideLayout? layout;
    GuideSource? source;
    NSTimer? minuteTimer;

    GuideCollectionView Guide => (GuideCollectionView)PlatformView;

    public DateTimeOffset VisibleStart => layout != null ? layout.LeftEdge(PlatformView) : VirtualView.WindowStart;

    protected override UICollectionView CreatePlatformView()
    {
        layout = new GuideLayout(VirtualView);
        var view = new GuideCollectionView(layout)
        {
            FirstLayout = ReloadAll,
            BackgroundColor = UIColor.Clear,
            RemembersLastFocusedIndexPath = true,
            ShowsHorizontalScrollIndicator = false,
            ShowsVerticalScrollIndicator = false,
            ClipsToBounds = true,
        };
        view.RegisterClassForCell(typeof(GuideProgramCell), GuideProgramCell.Id);
        view.RegisterClassForCell(typeof(GuideChannelCell), GuideChannelCell.Id);
        view.RegisterClassForSupplementaryView(typeof(GuideRulerCell), new NSString(GuideLayout.RulerKind), GuideRulerCell.Id);
        view.RegisterClassForSupplementaryView(typeof(GuideCornerCell), new NSString(GuideLayout.CornerKind), GuideCornerCell.Id);
        view.RegisterClassForSupplementaryView(typeof(GuideNowLine), new NSString(GuideLayout.NowKind), GuideNowLine.Id);
        return view;
    }

    protected override void ConnectHandler(UICollectionView platformView)
    {
        base.ConnectHandler(platformView);
        source = new GuideSource(VirtualView, layout!, TvImageSources.Loader);
        platformView.DataSource = source;
        platformView.Delegate = source;
        platformView.AddGestureRecognizer(new UILongPressGestureRecognizer(OnLongPress)
        {
            AllowedPressTypes = [new NSNumber((long)UIPressType.Select)],
            MinimumPressDuration = 0.6,
        });
        VirtualView.Attach(this);

        // channels may have been set before the handler existed
        if (VirtualView.Channels.Count > 0)
            ReloadAll();
    }

    protected override void DisconnectHandler(UICollectionView platformView)
    {
        StopTimer();
        VirtualView?.Attach(null);
        platformView.DataSource = null!;
        platformView.Delegate = null!;
        base.DisconnectHandler(platformView);
    }

    static void MapGeometry(ProgramGuideHandler handler, ProgramGuide guide)
    {
        if (handler.layout == null)
            return;
        handler.layout.Metrics = GuideMetrics.From(guide);
        handler.ReloadAll();
    }

    static void MapColors(ProgramGuideHandler handler, ProgramGuide guide)
    {
        if (handler.source == null)
            return;
        handler.source.Colors = GuideColors.From(guide);
        handler.PlatformView.ReloadData();
    }

    static void MapChannels(ProgramGuideHandler handler, ProgramGuide guide)
    {
        if (handler.source == null)
            return;
        foreach (var cell in handler.PlatformView.VisibleCells.OfType<GuideChannelCell>())
        {
            var path = handler.PlatformView.IndexPathForCell(cell);
            if (path != null && path.Section < guide.Channels.Count)
                handler.source.BindChannel(cell, guide.Channels[(int)path.Section]);
        }
    }

    static void MapFollowNow(ProgramGuideHandler handler, ProgramGuide guide)
    {
        handler.StopTimer();
        // the now-line and airing highlights always move along; FollowNow also moves the guide to the next slot
        handler.minuteTimer = NSTimer.CreateRepeatingScheduledTimer(TimeSpan.FromSeconds(30), _ => handler.RefreshNow());
    }

    void StopTimer()
    {
        minuteTimer?.Invalidate();
        minuteTimer = null;
    }

    void OnLongPress(UILongPressGestureRecognizer gesture)
    {
        if (gesture.State == UIGestureRecognizerState.Began && source?.Focused is { } focus)
            VirtualView.RaiseLongPressed(focus);
    }

    public void ReloadAll()
    {
        if (layout == null || source == null)
            return;
        layout.InvalidateLayout();
        PlatformView.ReloadData();
        PlatformView.LayoutIfNeeded();
        layout.ScrollToNow(Guide);
        source.ResetRequested();
        source.FollowingNow = true;
        source.RequestVisibleRows(PlatformView);
    }

    public void ReloadRows(IReadOnlyCollection<int> indexes)
    {
        var count = (int)PlatformView.NumberOfSections();
        var sections = indexes.Where(i => i >= 0 && i < count).ToArray();
        if (sections.Length == 0)
            return;

        // Reloading the focused row throws its focused cell away and the focus goes wherever the engine likes; it
        // goes back to what airs at the remote's time in that row.
        var focusedCell = TvFocus.FocusedView as UICollectionViewCell;
        var focused = focusedCell != null && focusedCell.IsDescendantOfView(PlatformView) ? PlatformView.IndexPathForCell(focusedCell) : null;

        UIView.PerformWithoutAnimation(() =>
        {
            layout?.InvalidateLayout();
            PlatformView.ReloadSections(NSIndexSet.FromArray(sections.Select(x => (nuint)x).ToArray()));
        });

        if (focused != null && sections.Contains((int)focused.Section))
        {
            PlatformView.LayoutIfNeeded();
            source?.Refocus(Guide, focused.Section);
        }
    }

    public void RefreshNow()
    {
        if (layout == null)
            return;

        // still on the current slot (no Left/Right since): on to the next one as it starts
        if (VirtualView.FollowNow && source is { FollowingNow: true } && layout.NowX() > PlatformView.ContentOffset.X)
            source.MoveTime(Guide, layout.NowX());

        layout.InvalidateLayout();
        foreach (var cell in PlatformView.VisibleCells.OfType<GuideProgramCell>())
            cell.Refresh();
    }

    public void ShowNowOn(int index)
    {
        if (index < 0 || index >= VirtualView.Channels.Count || layout == null || source == null)
            return;

        ScrollToRow(index);
        Guide.ShowTime(layout.NowX());
        Guide.LayoutIfNeeded();
        source.FocusNow(Guide, index);
    }

    public void ForgetRequested(IReadOnlyCollection<int> indexes) => source?.ForgetRequested(indexes);

    public void FocusFirstProgram()
    {
        if (VirtualView.Channels.Count == 0 || layout == null)
            return;

        PlatformView.LayoutIfNeeded();
        // the programme at the left edge of the time shown: the one airing now, right after a load scrolls to now
        var left = PlatformView.ContentOffset.X + layout.Metrics.HeaderWidth + 1;
        var cell = PlatformView.VisibleCells
            .OfType<GuideProgramCell>()
            .Where(c => PlatformView.IndexPathForCell(c) is { Section: 0 } && c.Frame.Right > left)
            .MinBy(c => c.Frame.X);
        if (cell != null)
            TvOSFocusSystem.RequestFocus(cell);
    }

    public void ScrollToRow(int index)
    {
        if (index < 0 || index >= VirtualView.Channels.Count || layout == null)
            return;

        var y = Math.Max(0, index * layout.Metrics.RowHeight - PlatformView.Bounds.Height / 3);
        PlatformView.SetContentOffset(new CGPoint(PlatformView.ContentOffset.X, y), false);
    }
}

static partial class TvControlsRegistration
{
    static partial void AddGuideHandlers(IMauiHandlersCollection handlers)
    {
        handlers.AddHandler<ProgramGuide>(static _ => new ProgramGuideHandler());
        handlers.AddHandler<MiniGuide>(static _ => new MiniGuideHandler());
    }
}

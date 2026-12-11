using CoreFoundation;
using Foundation;
using Microsoft.Maui.Platform.TvOS;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>The guide's data source and delegate: cells, row requests, and the remote's moves through time.</summary>
sealed class GuideSource(ProgramGuide guide, GuideLayout layout, ITvImageLoader loader) : UICollectionViewDelegate, IUICollectionViewDataSource
{
    const int LookBehindRows = 5;
    const int LookAheadRows = 20;

    // rows asked for and not given up on: a row step otherwise asked again for rows still loading or already loaded
    readonly HashSet<int> requested = [];

    public GuideColors Colors { get; set; } = GuideColors.From(guide);
    public GuideFocus? Focused { get; private set; }

    GuideMetrics M => layout.Metrics;
    long Start => guide.WindowStart.ToUnixTimeSeconds();

    public void ResetRequested()
    {
        anchorX = null;
        focusedSection = null;
        requested.Clear();
    }

    /// <summary>Rows whose load failed: asked for again the next time they're in view.</summary>
    public void ForgetRequested(IEnumerable<int> rows) => requested.ExceptWith(rows);

    public nint NumberOfSections(UICollectionView collectionView) => guide.Channels.Count;

    public nint GetItemsCount(UICollectionView collectionView, nint section) =>
        section < guide.Channels.Count ? 1 + guide.GetSegments((int)section).Count : 0;

    public void BindChannel(GuideChannelCell cell, GuideChannel channel) =>
        cell.Bind(channel, Colors, loader, guide.ShowChannelNames, guide.ShowChannelNumbers);

    public UICollectionViewCell GetCell(UICollectionView collectionView, NSIndexPath indexPath)
    {
        var channel = guide.Channels[(int)indexPath.Section];
        if (indexPath.Item == 0)
        {
            var header = (GuideChannelCell)collectionView.DequeueReusableCell(GuideChannelCell.Id, indexPath);
            BindChannel(header, channel);
            return header;
        }

        var cell = (GuideProgramCell)collectionView.DequeueReusableCell(GuideProgramCell.Id, indexPath);
        cell.Bind(guide.GetSegments((int)indexPath.Section)[(int)indexPath.Item - 1], Colors, guide.Time);
        return cell;
    }

    [Export("collectionView:viewForSupplementaryElementOfKind:atIndexPath:")]
    public UICollectionReusableView GetViewForSupplementaryElement(UICollectionView collectionView, NSString elementKind, NSIndexPath indexPath)
    {
        switch (elementKind.ToString())
        {
            case GuideLayout.RulerKind:
                var ruler = (GuideRulerCell)collectionView.DequeueReusableSupplementaryView(elementKind, GuideRulerCell.Id, indexPath);
                ruler.Bind(guide.WindowStart.AddMinutes(indexPath.Item * M.SlotMinutes), Colors);
                return ruler;

            case GuideLayout.CornerKind:
                var corner = (GuideCornerCell)collectionView.DequeueReusableSupplementaryView(elementKind, GuideCornerCell.Id, indexPath);
                corner.Bind(layout.LeftEdge(collectionView), Colors);
                return corner;

            default:
                var now = (GuideNowLine)collectionView.DequeueReusableSupplementaryView(elementKind, GuideNowLine.Id, indexPath);
                now.Bind(Colors, M.RulerHeight);
                return now;
        }
    }

    // Every programme in the focused row can take focus, but in the other rows only the one airing at the anchor
    // time: Up and Down land on what's on then (the show still running, not the next one) and the focus engine gets
    // there by itself, so swipes keep their momentum. The focused row's channel is a candidate too, so Left has
    // somewhere to go (with nothing to its left the focus engine never asks); ShouldUpdateFocus turns every Left
    // into a slot back, so it never actually takes the focus.
    public override bool CanFocusItem(UICollectionView collectionView, NSIndexPath indexPath) =>
        indexPath.Item == 0
            ? indexPath.Section == focusedSection
            : anchorX is not { } x || focusedSection is not { } section || indexPath.Section == section || indexPath.Item == ItemAt(indexPath.Section, x);

    public override void ItemSelected(UICollectionView collectionView, NSIndexPath indexPath)
    {
        var focus = FocusAt(indexPath);
        if (focus != null)
            guide.RaiseSelected(focus);
    }

    // The time the remote is "at", as an x position in the guide: Up/Down go to what airs then in the next row, and
    // only Left/Right move it.
    nfloat? anchorX;
    nint? focusedSection;
    bool stepping;

    /// <summary>True while the guide shows the current slot and the remote hasn't moved it.</summary>
    public bool FollowingNow { get; set; }

    static bool IsVertical(UIFocusHeading heading) => heading.HasFlag(UIFocusHeading.Up) || heading.HasFlag(UIFocusHeading.Down);

    public override bool ShouldUpdateFocus(UICollectionView collectionView, UICollectionViewFocusUpdateContext context)
    {
        if (collectionView is not GuideCollectionView view)
            return true;

        // Left and Right move the guide one slot, whatever the programmes' lengths, and the focus goes to what's on
        // at the left edge then: a long programme keeps it. The focus engine's own move is dropped.
        var heading = context.FocusHeading;
        if ((heading.HasFlag(UIFocusHeading.Left) || heading.HasFlag(UIFocusHeading.Right)) && context.PreviouslyFocusedIndexPath is { Item: > 0 } current)
        {
            // a refused move has the engine try its next candidate, asking again: one press, one step
            if (!stepping)
            {
                stepping = true;
                DispatchQueue.MainQueue.DispatchAsync(() => stepping = false);
                var step = heading.HasFlag(UIFocusHeading.Right) ? M.SlotWidth : -M.SlotWidth;
                MoveTime(view, view.ContentOffset.X + step, current.Section);
            }
            return false;
        }

        // coming into the guide onto a channel (from outside): the programme on at the left edge instead
        if (context.NextFocusedIndexPath is { Item: 0 } channel)
        {
            var path = NSIndexPath.FromItemSection(ItemAt(channel.Section, view.ContentOffset.X + M.HeaderWidth + 10), channel.Section);
            var target = path.Item > 0 ? view.CellForItem(path) : null;
            if (target != null)
                Redirect(view, target);
            return false;
        }

        // coming into the guide from outside (a button above it, say) onto a programme that started before the time
        // shown: the engine picks whatever is nearest, which can be the sliver of one tucked under the channel column.
        // The programme on at the left edge instead, as Up and Down inside the guide do
        if (context.PreviouslyFocusedIndexPath == null && context.NextFocusedIndexPath is { Item: > 0 } entering)
        {
            var item = ItemAt(entering.Section, view.ContentOffset.X + M.HeaderWidth + 10);
            var target = item > 0 && item != entering.Item ? view.CellForItem(NSIndexPath.FromItemSection(item, entering.Section)) : null;
            if (target != null)
            {
                Redirect(view, target);
                return false;
            }
        }

        // the remote doesn't leave the guide sideways off an edge; Up/Down off the first/last row and moves the app
        // makes (no heading) still can
        return context.FocusHeading == UIFocusHeading.None || context.PreviouslyFocusedIndexPath == null || context.NextFocusedIndexPath != null || IsVertical(heading);
    }

    /// <summary>
    /// Puts the left edge at <paramref name="x"/> (a slot, kept inside the guide) and the focus on what airs there
    /// in the focused row: <paramref name="section"/>, or the row the focus is in.
    /// </summary>
    public void MoveTime(GuideCollectionView view, nfloat x, nint? section = null)
    {
        var max = M.SnapBack((nfloat)Math.Max(0, view.ContentSize.Width - view.Bounds.Width));
        var target = M.SnapBack((nfloat)Math.Clamp((double)x, 0, (double)max));
        if (target == view.ContentOffset.X)
            return;

        view.ShowTime(target);
        view.LayoutIfNeeded();
        anchorX = target + M.HeaderWidth + 10;
        FollowingNow = target == M.SnapBack(layout.NowX());

        var row = section ?? focusedSection;
        var focusedCell = TvFocus.FocusedView as UICollectionViewCell;
        if (row is not { } r || focusedCell == null || !focusedCell.IsDescendantOfView(view))
            return;

        var path = NSIndexPath.FromItemSection(ItemAt(r, anchorX.Value), r);
        var cell = path.Item > 0 && path.Item != view.IndexPathForCell(focusedCell)?.Item ? view.CellForItem(path) : null;
        if (cell != null)
            Redirect(view, cell);
    }

    /// <summary>Following now again, with the focus on the programme at the left edge in <paramref name="section"/>.</summary>
    public void FocusNow(GuideCollectionView view, nint section)
    {
        anchorX = view.ContentOffset.X + M.HeaderWidth + 10;
        focusedSection = section;
        FollowingNow = true;
        RequestVisibleRows(view);
        ShowDay(view);

        var path = NSIndexPath.FromItemSection(ItemAt(section, anchorX.Value), section);
        var cell = path.Item > 0 ? view.CellForItem(path) : null;
        if (cell == null)
            return;
        // a focus update the guide asks for only moves the focus within it: from a button outside (Back to Now) the
        // root has to move it
        var focused = TvFocus.FocusedView;
        if (focused != null && focused.IsDescendantOfView(view))
            Redirect(view, cell);
        else
            TvOSFocusSystem.RequestFocus(cell);
    }

    /// <summary>The focus back on what airs at the remote's time in <paramref name="section"/>, after the row was reloaded.</summary>
    public void Refocus(GuideCollectionView view, nint section)
    {
        if (anchorX is not { } x)
            return;

        var path = NSIndexPath.FromItemSection(ItemAt(section, x), section);
        if (path.Item <= 0)
            return;

        // once the reload's own focus update is over: the cell, wherever the focus went meanwhile
        DispatchQueue.MainQueue.DispatchAsync(() =>
        {
            var cell = path.Section < view.NumberOfSections() ? view.CellForItem(path) : null;
            if (cell != null && TvFocus.FocusedView != cell)
                TvOSFocusSystem.RequestFocus(cell);
        });
    }

    // focus to this cell instead of where the engine was going, once the current update is over
    static void Redirect(GuideCollectionView view, UICollectionViewCell cell)
    {
        view.FocusTarget = cell;
        DispatchQueue.MainQueue.DispatchAsync(() =>
        {
            view.SetNeedsFocusUpdate();
            view.UpdateFocusIfNeeded();
            view.FocusTarget = null;
        });
    }

    // where a programme starts in the guide, unclipped by the channel column
    nfloat StartX(NSIndexPath path)
    {
        var segments = guide.GetSegments((int)path.Section);
        var index = (int)path.Item - 1;
        return index >= 0 && index < segments.Count ? M.X(segments[index].StartUtc, Start) : M.HeaderWidth;
    }

    // the item (1-based; 0 is the channel) of the programme in a row airing at x: the next one across a gap, the
    // last one past the end
    nint ItemAt(nint section, nfloat x)
    {
        var segments = guide.GetSegments((int)section);
        if (segments.Count == 0)
            return -1;

        var found = GuideLayout.FirstOverlapping(segments, M.UnixAt(x, Start));
        return Math.Min(found, segments.Count - 1) + 1;
    }

    public override void DidUpdateFocus(UICollectionView collectionView, UICollectionViewFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
    {
        if (context.NextFocusedIndexPath is not { } path)
            return;

        // The time shown never follows the focus (only Left/Right move it). The anchor, where Up/Down look in the
        // next row, is the left edge, or the programme's start when that's further on.
        if (!IsVertical(context.FocusHeading) || anchorX == null)
            anchorX = (nfloat)Math.Max(StartX(path), collectionView.ContentOffset.X + M.HeaderWidth) + 10;

        focusedSection = path.Section;
        Focused = FocusAt(path);
        if (Focused != null)
            guide.RaiseFocus(Focused);
    }

    public override void Scrolled(UIScrollView scrollView)
    {
        var view = (UICollectionView)scrollView;
        RequestVisibleRows(view);
        ShowDay(view);
    }

    static readonly NSString CornerKind = new(GuideLayout.CornerKind);
    static readonly NSIndexPath CornerPath = NSIndexPath.FromItemSection(0, 0);

    // the corner names the day being looked at, which changes as the guide scrolls into yesterday or tomorrow
    void ShowDay(UICollectionView view)
    {
        if (guide.Channels.Count > 0 && view.GetSupplementaryView(CornerKind, CornerPath) is GuideCornerCell corner)
            corner.Bind(layout.LeftEdge(view), Colors);
    }

    public void RequestVisibleRows(UICollectionView view)
    {
        if (guide.Channels.Count == 0)
            return;

        var first = Math.Max(0, (int)((view.ContentOffset.Y - M.RulerHeight) / M.RowHeight) - LookBehindRows);
        var last = Math.Min(guide.Channels.Count - 1, (int)((view.ContentOffset.Y + view.Bounds.Height) / M.RowHeight) + LookAheadRows);
        var missing = Enumerable
            .Range(first, Math.Max(0, last - first + 1))
            .Where(i => guide.Channels[i].Programs == null && !requested.Contains(i))
            .ToList();
        if (missing.Count == 0)
            return;

        requested.UnionWith(missing);

        // one request per unbroken run, so rows loading or loaded in between aren't asked for again
        var runStart = missing[0];
        for (var i = 1; i <= missing.Count; i++)
        {
            if (i == missing.Count || missing[i] != missing[i - 1] + 1)
            {
                guide.RaiseChannelsNeeded(runStart, missing[i - 1]);
                if (i < missing.Count)
                    runStart = missing[i];
            }
        }
    }

    GuideFocus? FocusAt(NSIndexPath path)
    {
        if (path.Section >= guide.Channels.Count || path.Item == 0)
            return null;

        var segments = guide.GetSegments((int)path.Section);
        var index = (int)path.Item - 1;
        if (index >= segments.Count)
            return null;

        var segment = segments[index];
        var program = segment.Program;
        return new GuideFocus(
            guide.Channels[(int)path.Section],
            (int)path.Section,
            program,
            program?.Start ?? DateTimeOffset.FromUnixTimeSeconds(segment.StartUtc),
            program?.End ?? DateTimeOffset.FromUnixTimeSeconds(segment.StopUtc));
    }
}

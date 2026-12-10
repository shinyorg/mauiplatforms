using CoreGraphics;
using Foundation;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// Positions cells by time. Item 0 of each section is the channel; items 1.. are the row's segments. The channel
/// column, ruler, corner and now-line are pinned, recomputed on every bounds change.
/// </summary>
sealed class GuideLayout(ProgramGuide guide) : UICollectionViewLayout
{
    public const string RulerKind = "guide-ruler";
    public const string CornerKind = "guide-corner";
    public const string NowKind = "guide-now";

    public GuideMetrics Metrics { get; set; } = GuideMetrics.From(guide);

    long Start => guide.WindowStart.ToUnixTimeSeconds();
    long End => guide.WindowEnd.ToUnixTimeSeconds();

    /// <summary>The time at the left edge of what's shown (just right of the channel column).</summary>
    public DateTimeOffset LeftEdge(UICollectionView view) =>
        guide.WindowStart.AddMinutes(Math.Max(0, (double)view.ContentOffset.X) / (double)Metrics.PointsPerMinute);

    public override CGSize CollectionViewContentSize =>
        new(Metrics.X(End, Start) + 40, Metrics.RulerHeight + guide.Channels.Count * Metrics.RowHeight);

    public override bool ShouldInvalidateLayoutForBoundsChange(CGRect newBounds) => true;

    /// <summary>The content offset that puts the current slot (7:00 at 7:28, 7:30 at 7:30) at the left edge.</summary>
    public nfloat NowX()
    {
        // slots counted from the window's start, which sits on a local slot boundary (not UTC's, in +5:45 say)
        var now = guide.Time.GetUtcNow().ToUnixTimeSeconds();
        var slotSeconds = Metrics.SlotSeconds;
        var slot = now - ((now - Start) % slotSeconds + slotSeconds) % slotSeconds;
        return (nfloat)Math.Max(0, Metrics.X(slot, Start) - Metrics.HeaderWidth);
    }

    public void ScrollToNow(GuideCollectionView view)
    {
        var x = NowX();
        view.ShowTime(x);
        view.SetContentOffset(new CGPoint(x, 0), false);
    }

    public override UICollectionViewLayoutAttributes[] LayoutAttributesForElementsInRect(CGRect rect)
    {
        var view = CollectionView;
        if (view == null || guide.Channels.Count == 0)
            return [];

        var m = Metrics;
        var offset = view.ContentOffset;
        var result = new List<UICollectionViewLayoutAttributes>();
        var firstRow = Math.Max(0, (int)((rect.Top - m.RulerHeight) / m.RowHeight));
        var lastRow = Math.Min(guide.Channels.Count - 1, (int)((rect.Bottom - m.RulerHeight) / m.RowHeight));

        // the time visible horizontally (right of the pinned channel column)
        var fromUnix = m.UnixAt((nfloat)Math.Max(rect.Left, offset.X), Start) - 60;
        var toUnix = m.UnixAt(rect.Right, Start) + 60;

        for (var row = firstRow; row <= lastRow; row++)
        {
            var segments = guide.GetSegments(row);
            var first = FirstOverlapping(segments, fromUnix);
            for (var i = first; i < segments.Count && segments[i].StartUtc < toUnix; i++)
                result.Add(ItemAttributes(NSIndexPath.FromItemSection(i + 1, row), segments[i], row));

            result.Add(HeaderAttributes(NSIndexPath.FromItemSection(0, row), offset));
        }

        // the ruler's slots run from the window's start (a local slot boundary), not from UTC's
        var slotSeconds = m.SlotSeconds;
        for (var slot = Math.Max(0, (fromUnix - Start) / slotSeconds); Start + slot * slotSeconds < toUnix; slot++)
            result.Add(RulerAttributes((int)slot, offset));

        result.Add(SupplementaryAttributes(CornerKind, NSIndexPath.FromItemSection(0, 0), new CGRect(offset.X, offset.Y, m.HeaderWidth, m.RulerHeight), 30));

        var now = guide.Time.GetUtcNow().ToUnixTimeSeconds();
        if (now >= Start && now <= End)
        {
            var nowX = m.X(now, Start);
            if (nowX > offset.X + m.HeaderWidth)
                result.Add(SupplementaryAttributes(NowKind, NSIndexPath.FromItemSection(0, 0), new CGRect(nowX - 7, offset.Y, 14, view.Bounds.Height), 25));
        }
        return result.ToArray();
    }

    public override UICollectionViewLayoutAttributes? LayoutAttributesForItem(NSIndexPath indexPath)
    {
        if (CollectionView == null || indexPath.Section >= guide.Channels.Count)
            return null;

        if (indexPath.Item == 0)
            return HeaderAttributes(indexPath, CollectionView.ContentOffset);

        var segments = guide.GetSegments((int)indexPath.Section);
        var index = (int)indexPath.Item - 1;
        return index < segments.Count ? ItemAttributes(indexPath, segments[index], (int)indexPath.Section) : null;
    }

    public override UICollectionViewLayoutAttributes? LayoutAttributesForSupplementaryView(NSString kind, NSIndexPath indexPath)
    {
        if (CollectionView == null)
            return null;

        var offset = CollectionView.ContentOffset;
        return kind.ToString() switch
        {
            RulerKind => RulerAttributes((int)indexPath.Item, offset),
            CornerKind => SupplementaryAttributes(CornerKind, indexPath, new CGRect(offset.X, offset.Y, Metrics.HeaderWidth, Metrics.RulerHeight), 30),
            _ => null,
        };
    }

    UICollectionViewLayoutAttributes ItemAttributes(NSIndexPath path, GuideSegment segment, int row)
    {
        var m = Metrics;
        // A programme that started off to the left is clipped at the channel column, so its title stays readable.
        var visibleLeft = (CollectionView?.ContentOffset.X ?? 0) + m.HeaderWidth;
        var x = (nfloat)Math.Max(m.X(segment.StartUtc, Start), Math.Min(visibleLeft, m.X(segment.StopUtc, Start) - 40));
        var width = (nfloat)Math.Max(4, m.X(segment.StopUtc, Start) - x - m.Gap);
        var attrs = UICollectionViewLayoutAttributes.CreateForCell<UICollectionViewLayoutAttributes>(path);
        attrs.Frame = new CGRect(x, m.RulerHeight + row * m.RowHeight + m.Gap / 2, width, m.RowHeight - m.Gap);
        return attrs;
    }

    UICollectionViewLayoutAttributes HeaderAttributes(NSIndexPath path, CGPoint offset)
    {
        var m = Metrics;
        var attrs = UICollectionViewLayoutAttributes.CreateForCell<UICollectionViewLayoutAttributes>(path);
        attrs.Frame = new CGRect(Math.Max(0, offset.X), m.RulerHeight + path.Section * m.RowHeight + m.Gap / 2, m.HeaderWidth - m.Gap * 2, m.RowHeight - m.Gap);
        attrs.ZIndex = 20;
        return attrs;
    }

    UICollectionViewLayoutAttributes RulerAttributes(int slot, CGPoint offset)
    {
        var m = Metrics;
        var x = m.X(Start + slot * m.SlotSeconds, Start);
        return SupplementaryAttributes(RulerKind, NSIndexPath.FromItemSection(Math.Max(0, slot), 0), new CGRect(x, offset.Y, m.SlotWidth, m.RulerHeight), 10);
    }

    static UICollectionViewLayoutAttributes SupplementaryAttributes(string kind, NSIndexPath path, CGRect frame, int z)
    {
        var attrs = UICollectionViewLayoutAttributes.CreateForSupplementaryView<UICollectionViewLayoutAttributes>(new NSString(kind), path);
        attrs.Frame = frame;
        attrs.ZIndex = z;
        return attrs;
    }

    internal static int FirstOverlapping(IReadOnlyList<GuideSegment> segments, long fromUnix)
    {
        int lo = 0, hi = segments.Count - 1, found = segments.Count;
        while (lo <= hi)
        {
            var mid = (lo + hi) / 2;
            if (segments[mid].StopUtc > fromUnix)
            {
                found = mid;
                hi = mid - 1;
            }
            else
            {
                lo = mid + 1;
            }
        }
        return found;
    }
}

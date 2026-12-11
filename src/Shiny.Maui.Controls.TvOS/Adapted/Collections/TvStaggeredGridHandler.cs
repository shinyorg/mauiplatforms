using System.Collections.Specialized;
using CoreGraphics;
using Foundation;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.TvOS;
using Microsoft.Maui.Platform.TvOS.Handlers;
using UIKit;
using StaggeredGridView = Shiny.Maui.Controls.StaggeredGrid.StaggeredGrid;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// Shiny's <c>StaggeredGrid</c> on Apple TV, ported from its iOS handler: a masonry (waterfall) UICollectionView
/// layout that drops each item into the shortest column, measuring the item's MAUI view for its height. Every item is
/// a focusable cell that lifts; up and down move through a column, left and right across, Select raises
/// ItemSelected, items raise ItemAppearing / ItemDisappearing, and the list asks for more (LoadMoreRequested) near its
/// end, each with its command.
/// </summary>
public class TvStaggeredGridHandler() : TvOSViewHandler<StaggeredGridView, UICollectionView>(Mapper)
{
    public static readonly IPropertyMapper<StaggeredGridView, TvStaggeredGridHandler> Mapper =
        new PropertyMapper<StaggeredGridView, TvStaggeredGridHandler>(ViewMapper)
        {
            [nameof(StaggeredGridView.ItemsSource)] = (h, v) => h.TrackSource(),
            [nameof(StaggeredGridView.ItemTemplate)] = (h, v) => h.Reload(),
            [nameof(StaggeredGridView.ItemTemplateSelector)] = (h, v) => h.Reload(),
            [nameof(StaggeredGridView.ColumnCount)] = (h, v) => h.Relayout(),
            [nameof(StaggeredGridView.RowSpacing)] = (h, v) => h.Relayout(),
            [nameof(StaggeredGridView.ColumnSpacing)] = (h, v) => h.Relayout(),
        };

    WaterfallLayout? layout;
    List<object> items = [];
    int loadMoreAt = -1;
    IDisposable? changes;

    protected override UICollectionView CreatePlatformView()
    {
        layout = new WaterfallLayout(this);
        var collection = new UICollectionView(CGRect.Empty, layout)
        {
            BackgroundColor = UIColor.Clear,
            ClipsToBounds = true,
            RemembersLastFocusedIndexPath = true,
            ShowsVerticalScrollIndicator = false,
        };
        collection.RegisterClassForCell(typeof(TvAdaptedCell), TvAdaptedCell.ReuseId);
        return collection;
    }

    protected override void ConnectHandler(UICollectionView platformView)
    {
        base.ConnectHandler(platformView);
        platformView.DataSource = new DataSource(this);
        platformView.Delegate = new Delegate(this);
    }

    protected override void DisconnectHandler(UICollectionView platformView)
    {
        foreach (var cell in platformView.VisibleCells.OfType<TvAdaptedCell>())
            cell.Unbind(VirtualView);
        layout?.ClearSizing(VirtualView);
        changes?.Dispose();
        changes = null;
        platformView.DataSource = null!;
        platformView.Delegate = null!;
        base.DisconnectHandler(platformView);
    }

    public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
    {
        // a scrolling list takes the space it's given; inside a page ScrollView it sizes to its content
        var width = VirtualView.WidthRequest >= 0 ? VirtualView.WidthRequest : double.IsInfinity(widthConstraint) ? 1920 : widthConstraint;
        if (VirtualView.HeightRequest >= 0)
            return new Size(width, VirtualView.HeightRequest);
        if (!double.IsInfinity(heightConstraint))
            return new Size(width, heightConstraint);
        return new Size(width, layout?.ContentHeightFor(width) ?? 0);
    }

    void Reload()
    {
        items = AdaptedItems.List(VirtualView);
        loadMoreAt = -1;
        layout?.ClearSizing(VirtualView);
        layout?.InvalidateLayout();
        PlatformView.ReloadData();
    }

    // Shiny's own ItemsSource subscription can't run on tvOS (see ShinyCollectionChanges)
    void TrackSource()
    {
        changes?.Dispose();
        changes = ShinyCollectionChanges.Track(VirtualView, OnItemsChanged);
        Reload();
    }

    // an append keeps the focus where it is; anything else reloads
    void OnItemsChanged(NotifyCollectionChangedEventArgs e)
    {
        var appended = e.Action == NotifyCollectionChangedAction.Add && e.NewItems != null && e.NewStartingIndex == items.Count;
        if (!appended || PlatformView == null)
        {
            Reload();
            return;
        }
        // the items this change reports (the source may already hold more, from adds still to be reported)
        var start = items.Count;
        items.AddRange(e.NewItems!.Cast<object>());
        layout?.InvalidateLayout();
        PlatformView.InsertItems(Enumerable.Range(start, items.Count - start).Select(i => NSIndexPath.FromItemSection(i, 0)).ToArray());
    }

    void Relayout()
    {
        layout?.InvalidateLayout();
        PlatformView.ReloadData();
    }

    /// <summary>
    /// The waterfall: each item goes under the shortest column. Items are measured once per width (the MAUI view's
    /// HeightRequest when it has one), with room around the edges for a focused item to grow.
    /// </summary>
    sealed class WaterfallLayout(TvStaggeredGridHandler handler) : UICollectionViewLayout
    {
        readonly List<UICollectionViewLayoutAttributes> attributes = [];
        readonly Dictionary<DataTemplate, View> sizingViews = [];
        nfloat contentHeight;
        nfloat laidOutWidth = -1;

        public void ClearSizing(StaggeredGridView grid)
        {
            foreach (var view in sizingViews.Values)
                grid.RemoveLogicalChild(view);
            sizingViews.Clear();
            laidOutWidth = -1;
        }

        public override CGSize CollectionViewContentSize => new(CollectionView?.Bounds.Width ?? 0, contentHeight);

        public double ContentHeightFor(double width)
        {
            var frames = Compute((nfloat)width, out var height);
            return frames.Count == 0 ? 0 : (double)height;
        }

        public override void PrepareLayout()
        {
            base.PrepareLayout();
            attributes.Clear();
            contentHeight = 0;
            if (CollectionView == null)
                return;

            laidOutWidth = CollectionView.Bounds.Width;
            var frames = Compute(laidOutWidth, out contentHeight);
            for (var i = 0; i < frames.Count; i++)
            {
                var attrs = UICollectionViewLayoutAttributes.CreateForCell(NSIndexPath.FromItemSection(i, 0));
                attrs.Frame = frames[i];
                attributes.Add(attrs);
            }
        }

        List<CGRect> Compute(nfloat totalWidth, out nfloat height)
        {
            var frames = new List<CGRect>();
            height = 0;
            var grid = handler.VirtualView;
            var inset = CollectionViewHandler.FocusInset;
            var columns = Math.Max(1, grid.ColumnCount);
            var columnSpacing = (nfloat)grid.ColumnSpacing;
            var rowSpacing = (nfloat)grid.RowSpacing;
            var usable = totalWidth - (nfloat)inset.HorizontalThickness;
            var columnWidth = (usable - columnSpacing * (columns - 1)) / columns;
            if (columnWidth <= 0)
                return frames;

            var heights = Enumerable.Repeat((nfloat)inset.Top, columns).ToArray();
            foreach (var item in handler.items)
            {
                var shortest = Array.IndexOf(heights, heights.Min());
                var x = (nfloat)inset.Left + shortest * (columnWidth + columnSpacing);
                var y = heights[shortest] > (nfloat)inset.Top ? heights[shortest] + rowSpacing : heights[shortest];
                var itemHeight = MeasureHeight(item, columnWidth);
                frames.Add(new CGRect(x, y, columnWidth, itemHeight));
                heights[shortest] = y + itemHeight;
            }

            height = heights.Max() + (nfloat)inset.Bottom;
            return frames;
        }

        nfloat MeasureHeight(object item, nfloat width)
        {
            var grid = handler.VirtualView;
            if (handler.MauiContext == null)
                return width;

            var template = AdaptedItems.TemplateFor(grid, item);
            if (!sizingViews.TryGetValue(template, out var view))
            {
                view = AdaptedItems.CreateItemView(grid, item, template);
                view.ToTvOSPlatform(handler.MauiContext);
                sizingViews[template] = view;
            }
            else
            {
                view.BindingContext = item;
            }

            // an explicit height is the surest signal (remote images measure late)
            if (view.HeightRequest > 0)
                return (nfloat)view.HeightRequest;
            var size = ((IView)view).Measure((double)width, double.PositiveInfinity);
            return (nfloat)Math.Max(1, size.Height);
        }

        public override UICollectionViewLayoutAttributes[] LayoutAttributesForElementsInRect(CGRect rect) =>
            attributes.Where(a => a.Frame.IntersectsWith(rect)).ToArray();

        public override UICollectionViewLayoutAttributes LayoutAttributesForItem(NSIndexPath indexPath) =>
            indexPath.Row < attributes.Count ? attributes[(int)indexPath.Row] : UICollectionViewLayoutAttributes.CreateForCell(indexPath);

        public override bool ShouldInvalidateLayoutForBoundsChange(CGRect newBounds) =>
            CollectionView != null && laidOutWidth != newBounds.Width;
    }

    sealed class DataSource(TvStaggeredGridHandler handler) : UICollectionViewDataSource
    {
        readonly WeakReference<TvStaggeredGridHandler> owner = new(handler);

        public override nint GetItemsCount(UICollectionView collectionView, nint section) =>
            owner.TryGetTarget(out var h) ? h.items.Count : 0;

        public override UICollectionViewCell GetCell(UICollectionView collectionView, NSIndexPath indexPath)
        {
            var cell = (TvAdaptedCell)collectionView.DequeueReusableCell(TvAdaptedCell.ReuseId, indexPath);
            if (owner.TryGetTarget(out var h) && indexPath.Row < h.items.Count && h.MauiContext != null)
                cell.Bind(h.VirtualView, h.MauiContext, h.items[(int)indexPath.Row]);
            return cell;
        }
    }

    sealed class Delegate(TvStaggeredGridHandler handler) : UICollectionViewDelegate
    {
        readonly WeakReference<TvStaggeredGridHandler> owner = new(handler);

        public override bool CanFocusItem(UICollectionView collectionView, NSIndexPath indexPath) => true;

        public override void ItemSelected(UICollectionView collectionView, NSIndexPath indexPath)
        {
            collectionView.DeselectItem(indexPath, false);
            if (owner.TryGetTarget(out var h) && indexPath.Row < h.items.Count)
                AdaptedItems.Activate(h.VirtualView, h.items[(int)indexPath.Row], (int)indexPath.Row, (collectionView.CellForItem(indexPath) as TvAdaptedCell)?.MauiView);
        }

        public override void WillDisplayCell(UICollectionView collectionView, UICollectionViewCell cell, NSIndexPath indexPath)
        {
            if (!owner.TryGetTarget(out var h) || indexPath.Row >= h.items.Count)
                return;
            ShinyCollectionEvents.RaiseItemAppearing(h.VirtualView, h.items[(int)indexPath.Row], (int)indexPath.Row);
            AdaptedItems.CheckLoadMore(h.VirtualView, (int)indexPath.Row, h.items.Count, ref h.loadMoreAt, () => h.items.Count);
        }

        public override void CellDisplayingEnded(UICollectionView collectionView, UICollectionViewCell cell, NSIndexPath indexPath)
        {
            if (owner.TryGetTarget(out var h) && indexPath.Row < h.items.Count)
                ShinyCollectionEvents.RaiseItemDisappearing(h.VirtualView, h.items[(int)indexPath.Row], (int)indexPath.Row);
        }
    }
}

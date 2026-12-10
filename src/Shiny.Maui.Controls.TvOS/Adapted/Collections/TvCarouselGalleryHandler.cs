using System.Collections.Specialized;
using CoreFoundation;
using CoreGraphics;
using Foundation;
using Microsoft.Maui;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.TvOS.Handlers;
using UIKit;
using CarouselGalleryView = Shiny.Maui.Controls.CarouselGallery.CarouselGallery;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// Shiny's <see cref="CarouselGalleryView"/> on Apple TV, ported from its iOS handler: a horizontal UICollectionView
/// whose items scale with their distance from the centre. Left and right move the remote's focus item by item, the
/// focused item glides to the centre and grows by the theme's focus scale (CurrentPosition, PositionChanged and
/// PositionChangedCommand follow it), and Select raises ItemSelected (and runs ItemSelectedCommand).
/// </summary>
public class TvCarouselGalleryHandler() : TvOSViewHandler<CarouselGalleryView, UICollectionView>(Mapper)
{
    public static readonly IPropertyMapper<CarouselGalleryView, TvCarouselGalleryHandler> Mapper =
        new PropertyMapper<CarouselGalleryView, TvCarouselGalleryHandler>(ViewMapper)
        {
            [nameof(CarouselGalleryView.ItemsSource)] = (h, v) => h.TrackSource(),
            [nameof(CarouselGalleryView.ItemTemplate)] = (h, v) => h.Reload(),
            [nameof(CarouselGalleryView.ItemTemplateSelector)] = (h, v) => h.Reload(),
            [nameof(CarouselGalleryView.ItemWidth)] = (h, v) => h.UpdateItemSize(),
            [nameof(CarouselGalleryView.ItemHeight)] = (h, v) => h.UpdateItemSize(),
            [nameof(CarouselGalleryView.ItemSpacing)] = (h, v) => h.UpdateItemSize(),
            [nameof(CarouselGalleryView.PeekAreaInsets)] = (h, v) => h.UpdateItemSize(),
            [nameof(CarouselGalleryView.FocusedItemScale)] = (h, v) => h.Layout?.InvalidateLayout(),
            [nameof(CarouselGalleryView.UnfocusedItemScale)] = (h, v) => h.Layout?.InvalidateLayout(),
            [nameof(CarouselGalleryView.CurrentPosition)] = (h, v) => h.ScrollToCurrent(true),
        };

    List<object> items = [];
    bool updatingPosition;
    int loadMoreAt = -1;
    IDisposable? changes;

    CenteringLayout? Layout => PlatformView?.CollectionViewLayout as CenteringLayout;

    protected override UICollectionView CreatePlatformView()
    {
        var collection = new UICollectionView(CGRect.Empty, new CenteringLayout(this))
        {
            BackgroundColor = UIColor.Clear,
            ShowsHorizontalScrollIndicator = false,
            ClipsToBounds = false,
            RemembersLastFocusedIndexPath = true,
            DecelerationRate = UIScrollView.DecelerationRateFast,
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
        changes?.Dispose();
        changes = null;
        platformView.DataSource = null!;
        platformView.Delegate = null!;
        base.DisconnectHandler(platformView);
    }

    public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
    {
        // the items' height plus room for the focused one to grow; as wide as it is given
        var height = VirtualView.HeightRequest >= 0
            ? VirtualView.HeightRequest
            : VirtualView.ItemHeight * Math.Max(1, VirtualView.FocusedItemScale) * TvTheme.Current.FocusScale + 40;
        var width = VirtualView.WidthRequest >= 0 ? VirtualView.WidthRequest : double.IsInfinity(widthConstraint) ? 1920 : widthConstraint;
        return new Size(width, double.IsInfinity(heightConstraint) ? height : Math.Min(height, heightConstraint));
    }

    public override void PlatformArrange(Rect rect)
    {
        base.PlatformArrange(rect);
        UpdateItemSize();
        ScrollToCurrent(false);
    }

    void Reload()
    {
        items = AdaptedItems.List(VirtualView);
        loadMoreAt = -1;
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
        PlatformView.InsertItems(Enumerable.Range(start, items.Count - start).Select(i => NSIndexPath.FromItemSection(i, 0)).ToArray());
    }

    void UpdateItemSize()
    {
        var layout = Layout;
        if (layout == null)
            return;
        var size = new CGSize(VirtualView.ItemWidth, VirtualView.ItemHeight);
        var bounds = PlatformView.Bounds;
        var peek = VirtualView.PeekAreaInsets;
        // the first and last items can reach the centre too
        var side = (nfloat)Math.Max(0, (bounds.Width - size.Width) / 2);
        var vertical = (nfloat)Math.Max(0, (bounds.Height - size.Height) / 2);
        var inset = new UIEdgeInsets(vertical + (nfloat)peek.Top, side + (nfloat)peek.Left, vertical + (nfloat)peek.Bottom, side + (nfloat)peek.Right);

        if (layout.ItemSize != size || layout.SectionInset != inset || layout.MinimumLineSpacing != (nfloat)VirtualView.ItemSpacing)
        {
            layout.ItemSize = size;
            layout.SectionInset = inset;
            layout.MinimumLineSpacing = (nfloat)VirtualView.ItemSpacing;
            layout.InvalidateLayout();
        }
    }

    void ScrollToCurrent(bool animated)
    {
        var layout = Layout;
        if (layout == null || updatingPosition || items.Count == 0 || PlatformView.Bounds.Width <= 0)
            return;
        var index = Math.Clamp(VirtualView.CurrentPosition, 0, items.Count - 1);
        layout.FocusedIndex = index;
        PlatformView.SetContentOffset(new CGPoint(layout.CenteredOffset(index), PlatformView.ContentOffset.Y), animated);
    }

    internal void Focused(int index)
    {
        var layout = Layout;
        if (layout == null)
            return;
        layout.FocusedIndex = index;
        layout.InvalidateLayout();

        // after the focus engine's own scroll, which only brings the item into view: glide it to the centre
        DispatchQueue.MainQueue.DispatchAsync(() =>
        {
            if (PlatformView == null)
                return;
            PlatformView.SetContentOffset(new CGPoint(layout.CenteredOffset(index), PlatformView.ContentOffset.Y), !UIAccessibility.IsReduceMotionEnabled);
        });

        if (index == VirtualView.CurrentPosition)
            return;
        // Shiny's raiser sets CurrentPosition, raises PositionChanged and runs PositionChangedCommand
        updatingPosition = true;
        try
        {
            ShinyCollectionEvents.RaisePositionChanged(VirtualView, index);
        }
        finally
        {
            updatingPosition = false;
        }
    }

    internal void WillDisplay(int index)
    {
        if (index >= items.Count)
            return;
        ShinyCollectionEvents.RaiseItemAppearing(VirtualView, items[index], index);
        AdaptedItems.CheckLoadMore(VirtualView, index, items.Count, ref loadMoreAt, () => items.Count);
    }

    internal void EndDisplay(int index)
    {
        if (index < items.Count)
            ShinyCollectionEvents.RaiseItemDisappearing(VirtualView, items[index], index);
    }

    /// <summary>
    /// A flow layout that scrolls the focused item to the centre and scales every item by its distance from it (the
    /// focused one also grows by the theme's focus scale: the carousel's own focus effect).
    /// </summary>
    sealed class CenteringLayout : UICollectionViewFlowLayout
    {
        readonly WeakReference<TvCarouselGalleryHandler> owner;

        public CenteringLayout(TvCarouselGalleryHandler handler)
        {
            owner = new WeakReference<TvCarouselGalleryHandler>(handler);
            ScrollDirection = UICollectionViewScrollDirection.Horizontal;
        }

        public int FocusedIndex { get; set; } = -1;

        public nfloat CenteredOffset(int index)
        {
            var view = CollectionView;
            if (view == null)
                return 0;
            var x = SectionInset.Left + index * (ItemSize.Width + MinimumLineSpacing) + ItemSize.Width / 2;
            var max = Math.Max(0, CollectionViewContentSize.Width - view.Bounds.Width);
            return (nfloat)Math.Clamp(x - view.Bounds.Width / 2, 0, max);
        }

        public override bool ShouldInvalidateLayoutForBoundsChange(CGRect newBounds) => true;

        public override UICollectionViewLayoutAttributes[] LayoutAttributesForElementsInRect(CGRect rect)
        {
            var attributes = base.LayoutAttributesForElementsInRect(rect) ?? [];
            return attributes.Select(a => Scaled((UICollectionViewLayoutAttributes)a.Copy())).ToArray();
        }

        public override UICollectionViewLayoutAttributes LayoutAttributesForItem(NSIndexPath indexPath) =>
            Scaled((UICollectionViewLayoutAttributes)base.LayoutAttributesForItem(indexPath).Copy());

        UICollectionViewLayoutAttributes Scaled(UICollectionViewLayoutAttributes attributes)
        {
            var view = CollectionView;
            if (view == null || !owner.TryGetTarget(out var handler) || handler.VirtualView == null)
                return attributes;

            var gallery = handler.VirtualView;
            var centre = view.ContentOffset.X + view.Bounds.Width / 2;
            var reach = Math.Max(1, ItemSize.Width + MinimumLineSpacing);
            // full size at the centre, the unfocused size one item away
            var distance = Math.Min(1, Math.Abs(attributes.Center.X - centre) / reach);
            var scale = gallery.FocusedItemScale + (gallery.UnfocusedItemScale - gallery.FocusedItemScale) * distance;
            var focused = IsFocusedCell(view, attributes.IndexPath);
            if (focused)
                scale *= TvTheme.Current.FocusScale;
            attributes.Transform = CGAffineTransform.MakeScale((nfloat)scale, (nfloat)scale);
            attributes.ZIndex = focused ? 2 : 1;
            return attributes;
        }

        static bool IsFocusedCell(UICollectionView view, NSIndexPath path) =>
            TvFocus.FocusedView is UICollectionViewCell cell && view.IndexPathForCell(cell) is { } focused && focused.Row == path.Row;

        // the focus engine scrolls to show the focused cell; this makes it centre it instead
        public override CGPoint TargetContentOffset(CGPoint proposedContentOffset, CGPoint scrollingVelocity) =>
            FocusedIndex < 0 ? proposedContentOffset : new CGPoint(CenteredOffset(FocusedIndex), proposedContentOffset.Y);

        public override CGPoint TargetContentOffsetForProposedContentOffset(CGPoint proposedContentOffset) =>
            FocusedIndex < 0 ? proposedContentOffset : new CGPoint(CenteredOffset(FocusedIndex), proposedContentOffset.Y);
    }

    sealed class DataSource(TvCarouselGalleryHandler handler) : UICollectionViewDataSource
    {
        readonly WeakReference<TvCarouselGalleryHandler> owner = new(handler);

        public override nint GetItemsCount(UICollectionView collectionView, nint section) =>
            owner.TryGetTarget(out var h) ? h.items.Count : 0;

        public override UICollectionViewCell GetCell(UICollectionView collectionView, NSIndexPath indexPath)
        {
            var cell = (TvAdaptedCell)collectionView.DequeueReusableCell(TvAdaptedCell.ReuseId, indexPath);
            // the layout scales the cell: the shared lift would fight it for the cell's transform
            cell.LayoutScalesFocus = true;
            if (owner.TryGetTarget(out var h) && indexPath.Row < h.items.Count && h.MauiContext != null)
                cell.Bind(h.VirtualView, h.MauiContext, h.items[(int)indexPath.Row]);
            return cell;
        }
    }

    sealed class Delegate(TvCarouselGalleryHandler handler) : UICollectionViewDelegateFlowLayout
    {
        readonly WeakReference<TvCarouselGalleryHandler> owner = new(handler);

        public override bool CanFocusItem(UICollectionView collectionView, NSIndexPath indexPath) => true;

        // coming into the carousel, the focus lands on the current item
        public override NSIndexPath? GetIndexPathForPreferredFocusedView(UICollectionView collectionView) =>
            owner.TryGetTarget(out var h) && h.items.Count > 0
                ? NSIndexPath.FromItemSection(Math.Clamp(h.VirtualView.CurrentPosition, 0, h.items.Count - 1), 0)
                : null;

        public override void DidUpdateFocus(UICollectionView collectionView, UICollectionViewFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
        {
            if (!owner.TryGetTarget(out var h))
                return;
            if (context.NextFocusedIndexPath is { } next)
                h.Focused((int)next.Row);
            else
                h.Layout?.InvalidateLayout();
        }

        public override void ItemSelected(UICollectionView collectionView, NSIndexPath indexPath)
        {
            collectionView.DeselectItem(indexPath, false);
            if (owner.TryGetTarget(out var h) && indexPath.Row < h.items.Count)
                AdaptedItems.Activate(h.VirtualView, h.items[(int)indexPath.Row], (int)indexPath.Row, (collectionView.CellForItem(indexPath) as TvAdaptedCell)?.MauiView);
        }

        public override void WillDisplayCell(UICollectionView collectionView, UICollectionViewCell cell, NSIndexPath indexPath)
        {
            if (owner.TryGetTarget(out var h))
                h.WillDisplay((int)indexPath.Row);
        }

        public override void CellDisplayingEnded(UICollectionView collectionView, UICollectionViewCell cell, NSIndexPath indexPath)
        {
            if (owner.TryGetTarget(out var h))
                h.EndDisplay((int)indexPath.Row);
        }
    }
}

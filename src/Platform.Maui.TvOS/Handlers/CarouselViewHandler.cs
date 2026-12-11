using System.Collections;
using System.Collections.Specialized;
using CoreGraphics;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS.Handlers;

public class CarouselViewHandler : TvOSViewHandler<CarouselView, UIScrollView>
{
    public static readonly IPropertyMapper<CarouselView, CarouselViewHandler> Mapper =
        new PropertyMapper<CarouselView, CarouselViewHandler>(ViewMapper)
        {
            [nameof(ItemsView.ItemsSource)] = MapItemsSource,
            [nameof(ItemsView.ItemTemplate)] = MapItemTemplate,
            [nameof(CarouselView.Position)] = MapPosition,
            [nameof(CarouselView.IsSwipeEnabled)] = MapIsSwipeEnabled,
            [nameof(CarouselView.IsBounceEnabled)] = MapIsBounceEnabled,
            [nameof(CarouselView.PeekAreaInsets)] = MapPeekAreaInsets,
        };

    UIView? _itemsContainer;
    INotifyCollectionChanged? _observableSource;
    bool _updatingPosition;
    int _itemCount;
    readonly List<IView> _itemViews = new();

    public CarouselViewHandler() : base(Mapper) { }

    protected override UIScrollView CreatePlatformView()
    {
        var scrollView = new TvOSCarouselScrollView
        {
            CurrentPage = () => VirtualView is { } carousel && _itemsContainer is { } items && carousel.Position >= 0 && carousel.Position < items.Subviews.Length
                ? items.Subviews[carousel.Position]
                : null,
            PageFocused = page =>
            {
                if (VirtualView is { } carousel && carousel.Position != page && page < _itemCount)
                {
                    _updatingPosition = true;
                    try
                    {
                        carousel.Position = page;
                    }
                    finally
                    {
                        _updatingPosition = false;
                    }
                }
            },
            ShowsHorizontalScrollIndicator = false,
            ShowsVerticalScrollIndicator = false,
            Bounces = true,
            ClipsToBounds = true,
        };
        _itemsContainer = new UIView();
        scrollView.AddSubview(_itemsContainer);
        return scrollView;
    }

    protected override void ConnectHandler(UIScrollView platformView)
    {
        base.ConnectHandler(platformView);
        platformView.DecelerationEnded += OnDecelerationEnded;
        platformView.DraggingEnded += OnDraggingEnded;
    }

    protected override void DisconnectHandler(UIScrollView platformView)
    {
        platformView.DecelerationEnded -= OnDecelerationEnded;
        platformView.DraggingEnded -= OnDraggingEnded;
        UnsubscribeCollection();
        base.DisconnectHandler(platformView);
    }

    public override void PlatformArrange(Rect rect)
    {
        base.PlatformArrange(rect);
        LayoutItems(rect);
    }

    void LayoutItems(Rect rect)
    {
        if (_itemsContainer == null)
            return;

        var subviews = _itemsContainer.Subviews;
        if (subviews.Length == 0)
            return;

        var width = (nfloat)rect.Width;
        var height = (nfloat)rect.Height;

        if (width <= 0 || height <= 0)
            return;

        var peek = VirtualView?.PeekAreaInsets ?? Thickness.Zero;
        var itemWidth = width - (nfloat)(peek.Left + peek.Right);

        // through MAUI's measure and arrange, so each item's Margin (room for the focus lift) and layout apply
        for (int i = 0; i < subviews.Length; i++)
        {
            var x = (nfloat)peek.Left + (i * width);
            var slot = new Rect((double)x, 0, (double)itemWidth, (double)height);
            if (i < _itemViews.Count && _itemViews[i].Handler != null)
            {
                _itemViews[i].Measure(slot.Width, slot.Height);
                _itemViews[i].Arrange(slot);
            }
            else
            {
                subviews[i].Frame = new CGRect(x, 0, itemWidth, height);
            }
        }

        var totalWidth = width * subviews.Length;
        _itemsContainer.Frame = new CGRect(0, 0, totalWidth, height);
        PlatformView.ContentSize = new CGSize(totalWidth, height);

        // Restore position after layout
        if (VirtualView != null && VirtualView.Position >= 0 && VirtualView.Position < _itemCount)
            ScrollToPosition(VirtualView.Position, animated: false);
    }

    void OnDecelerationEnded(object? sender, EventArgs e) => UpdatePositionFromScroll();
    void OnDraggingEnded(object? sender, DraggingEventArgs e)
    {
        if (!e.Decelerate)
            UpdatePositionFromScroll();
    }

    void UpdatePositionFromScroll()
    {
        if (VirtualView == null || _itemCount == 0)
            return;

        var pageWidth = PlatformView.Frame.Width;
        if (pageWidth <= 0)
            return;

        var position = (int)Math.Round(PlatformView.ContentOffset.X / pageWidth);
        position = Math.Clamp(position, 0, _itemCount - 1);

        if (position != VirtualView.Position)
        {
            _updatingPosition = true;
            try
            {
                VirtualView.Position = position;

                var items = GetItemsList();
                if (items != null && position < items.Count)
                    VirtualView.CurrentItem = items[position];
            }
            finally
            {
                _updatingPosition = false;
            }
        }
    }

    void ScrollToPosition(int position, bool animated = true)
    {
        var pageWidth = PlatformView.Frame.Width;
        if (pageWidth <= 0)
            return;

        var offset = new CGPoint(position * pageWidth, 0);
        PlatformView.SetContentOffset(offset, animated);
    }

    IList? GetItemsList()
    {
        var source = VirtualView?.ItemsSource;
        if (source is IList list)
            return list;
        if (source != null)
            return source.Cast<object>().ToList();
        return null;
    }

    public static void MapItemsSource(CarouselViewHandler handler, CarouselView view)
    {
        handler.ReloadItems();
    }

    public static void MapItemTemplate(CarouselViewHandler handler, CarouselView view)
    {
        handler.ReloadItems();
    }

    public static void MapPosition(CarouselViewHandler handler, CarouselView view)
    {
        if (handler._updatingPosition)
            return;

        if (view.Position >= 0 && view.Position < handler._itemCount)
            handler.ScrollToPosition(view.Position, view.AnimatePositionChanges);
    }

    public static void MapIsSwipeEnabled(CarouselViewHandler handler, CarouselView view)
    {
        handler.PlatformView.ScrollEnabled = view.IsSwipeEnabled;
    }

    public static void MapIsBounceEnabled(CarouselViewHandler handler, CarouselView view)
    {
        handler.PlatformView.Bounces = view.IsBounceEnabled;
    }

    public static void MapPeekAreaInsets(CarouselViewHandler handler, CarouselView view)
    {
        // PeekAreaInsets changes item sizing — need to relayout
        if (handler.PlatformView.Frame.Width > 0)
            handler.LayoutItems(new Rect(0, 0, handler.PlatformView.Frame.Width, handler.PlatformView.Frame.Height));
    }

    void UnsubscribeCollection()
    {
        if (_observableSource != null)
        {
            _observableSource.CollectionChanged -= OnCollectionChanged;
            _observableSource = null;
        }
    }

    void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        ReloadItems();
    }

    void ReloadItems()
    {
        if (_itemsContainer == null || MauiContext == null)
            return;

        UnsubscribeCollection();

        foreach (var subview in _itemsContainer.Subviews)
            subview.RemoveFromSuperview();
        _itemViews.Clear();

        var itemsSource = VirtualView?.ItemsSource;
        if (itemsSource == null)
        {
            _itemCount = 0;
            return;
        }

        if (itemsSource is INotifyCollectionChanged observable)
        {
            _observableSource = observable;
            _observableSource.CollectionChanged += OnCollectionChanged;
        }

        var template = VirtualView?.ItemTemplate;
        int count = 0;

        foreach (var item in itemsSource)
        {
            var view = CreateItemView(item, template);
            if (view != null)
            {
                var platformView = view.ToTvOSPlatform(MauiContext);
                _itemsContainer.AddSubview(platformView);
                _itemViews.Add(view);
                count++;
            }
        }

        _itemCount = count;

        if (PlatformView.Frame.Width > 0)
            LayoutItems(new Rect(0, 0, PlatformView.Frame.Width, PlatformView.Frame.Height));

        // Set initial current item
        if (VirtualView != null && count > 0)
        {
            var items = GetItemsList();
            var pos = Math.Clamp(VirtualView.Position, 0, count - 1);
            if (items != null && pos < items.Count)
                VirtualView.CurrentItem = items[pos];
        }
    }

    static IView? CreateItemView(object item, DataTemplate? template)
    {
        if (template != null)
        {
            var content = template.CreateContent();
            if (content is View view)
            {
                view.BindingContext = item;
                return view;
            }
        }

        return new Label { Text = item?.ToString() ?? string.Empty };
    }
}

/// <summary>
/// The carousel's scroll view: the focus goes to the current page, not the first, and the view only ever rests on a
/// whole page. The focus engine scrolls a focused (lifted, so slightly wider) page into view by however much it
/// needs, which left the carousel between pages.
/// </summary>
public class TvOSCarouselScrollView : UIScrollView, ITvOSFocusChooser
{
    public Func<UIView?>? CurrentPage { get; set; }

    CGPoint Snap(CGPoint offset)
    {
        var width = Bounds.Width;
        if (width <= 0)
            return offset;
        var max = Math.Max(0, (double)(ContentSize.Width - width));
        var page = Math.Round(offset.X / width) * width;
        return new CGPoint((nfloat)Math.Clamp(page, 0, max), offset.Y);
    }

    public override void SetContentOffset(CGPoint contentOffset, bool animated) =>
        base.SetContentOffset(Snap(contentOffset), animated);

    /// <summary>Raised with the page index when the focus moves onto a page.</summary>
    public Action<int>? PageFocused { get; set; }

    // The page that took the focus is scrolled to exactly; the focus engine's own scroll (only as far as it must,
    // and not through SetContentOffset) left the carousel between pages, or on the old one.
    public override void DidUpdateFocus(UIFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
    {
        base.DidUpdateFocus(context, coordinator);
        var page = PageOf(context.NextFocusedView);
        if (page < 0)
            return;
        var target = Snap(new CGPoint(page * Bounds.Width, ContentOffset.Y));
        coordinator.AddCoordinatedAnimations(() => base.SetContentOffset(target, false), () => base.SetContentOffset(target, false));
        PageFocused?.Invoke(page);
    }

    int PageOf(UIView? view)
    {
        var items = Subviews.Length > 0 ? Subviews[0] : null;
        if (items == null || view == null || !view.IsDescendantOfView(items))
            return -1;
        var current = view;
        while (current.Superview != null && current.Superview != items)
            current = current.Superview;
        return Array.IndexOf(items.Subviews, current);
    }

    public override CGPoint ContentOffset
    {
        get => base.ContentOffset;
        set => base.ContentOffset = Dragging || Decelerating ? value : Snap(value);
    }

    public override IUIFocusEnvironment[] PreferredFocusEnvironments =>
        CurrentPage?.Invoke() is { } page ? [page] : base.PreferredFocusEnvironments;
}

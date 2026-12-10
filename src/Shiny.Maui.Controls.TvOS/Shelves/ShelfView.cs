using System.Collections;
using System.Collections.Specialized;
using System.Windows.Input;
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
/// One native horizontal shelf, as in the TV app: a titled row of TVUIKit poster cards (or your own
/// <see cref="ItemTemplate"/> on TVUIKit cards) on a UICollectionView. Each cell holds the focus with no effect of
/// its own and its TVUIKit card renders Apple's focus (parallax, specular highlight, title reveal), the way TVUIKit
/// lockups work in collection views. The first card lines up with the page gutter, the shelf comes back to the card
/// last focused, and <see cref="RemainingItemsThreshold"/> pages more in.
/// </summary>
public class ShelfView : View
{
    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), typeof(ShelfView), propertyChanged: Remeasure);
    public static readonly BindableProperty ItemsSourceProperty = BindableProperty.Create(nameof(ItemsSource), typeof(IEnumerable), typeof(ShelfView), propertyChanged: Remeasure);
    public static readonly BindableProperty ShapeProperty = BindableProperty.Create(nameof(Shape), typeof(CardShape), typeof(ShelfView), CardShape.Poster, propertyChanged: Remeasure);
    public static readonly BindableProperty ItemTemplateProperty = BindableProperty.Create(nameof(ItemTemplate), typeof(DataTemplate), typeof(ShelfView), propertyChanged: Remeasure);
    public static readonly BindableProperty ItemMapperProperty = BindableProperty.Create(nameof(ItemMapper), typeof(Func<object, ITvMediaItem>), typeof(ShelfView));
    public static readonly BindableProperty SelectedCommandProperty = BindableProperty.Create(nameof(SelectedCommand), typeof(ICommand), typeof(ShelfView));
    public static readonly BindableProperty FocusedItemProperty = BindableProperty.Create(nameof(FocusedItem), typeof(object), typeof(ShelfView), defaultBindingMode: BindingMode.TwoWay);
    public static readonly BindableProperty FocusedMediaItemProperty = BindableProperty.Create(nameof(FocusedMediaItem), typeof(ITvMediaItem), typeof(ShelfView));
    public static readonly BindableProperty RemainingItemsThresholdProperty = BindableProperty.Create(nameof(RemainingItemsThreshold), typeof(int), typeof(ShelfView), -1);
    public static readonly BindableProperty RemainingItemsThresholdReachedCommandProperty = BindableProperty.Create(nameof(RemainingItemsThresholdReachedCommand), typeof(ICommand), typeof(ShelfView));
    public static readonly BindableProperty ItemSpacingProperty = BindableProperty.Create(nameof(ItemSpacing), typeof(double), typeof(ShelfView), -1d, propertyChanged: Remeasure);
    public static readonly BindableProperty GutterProperty = BindableProperty.Create(nameof(Gutter), typeof(double), typeof(ShelfView), -1d, propertyChanged: Remeasure);
    public static readonly BindableProperty TitlesOnlyWhenFocusedProperty = BindableProperty.Create(nameof(TitlesOnlyWhenFocused), typeof(bool?), typeof(ShelfView));

    public string? Title
    {
        get => (string?)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>The items. An <see cref="INotifyCollectionChanged"/> source updates the shelf as it changes.</summary>
    public IEnumerable? ItemsSource
    {
        get => (IEnumerable?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    /// <summary>The cards' shape (and so their size, from <see cref="TvTheme.CardSize"/>).</summary>
    public CardShape Shape
    {
        get => (CardShape)GetValue(ShapeProperty);
        set => SetValue(ShapeProperty, value);
    }

    /// <summary>Optional: your own card content, shown on a TVUIKit card (<c>TVCardView</c>) instead of a poster.</summary>
    public DataTemplate? ItemTemplate
    {
        get => (DataTemplate?)GetValue(ItemTemplateProperty);
        set => SetValue(ItemTemplateProperty, value);
    }

    /// <summary>Turns your items into what the cards show; items that implement <see cref="ITvMediaItem"/> need none.</summary>
    public Func<object, ITvMediaItem>? ItemMapper
    {
        get => (Func<object, ITvMediaItem>?)GetValue(ItemMapperProperty);
        set => SetValue(ItemMapperProperty, value);
    }

    /// <summary>Runs with the item when Select is pressed on its card.</summary>
    public ICommand? SelectedCommand
    {
        get => (ICommand?)GetValue(SelectedCommandProperty);
        set => SetValue(SelectedCommandProperty, value);
    }

    /// <summary>The item whose card has the focus (the last one, once the focus leaves). Set it to scroll to an item.</summary>
    public object? FocusedItem
    {
        get => GetValue(FocusedItemProperty);
        set => SetValue(FocusedItemProperty, value);
    }

    /// <summary>What the focused card shows: bind a <see cref="HeroBanner.Item"/> to it.</summary>
    public ITvMediaItem? FocusedMediaItem
    {
        get => (ITvMediaItem?)GetValue(FocusedMediaItemProperty);
        internal set => SetValue(FocusedMediaItemProperty, value);
    }

    /// <summary>How many items from the end showing a card raises <see cref="RemainingItemsThresholdReached"/> (-1: never).</summary>
    public int RemainingItemsThreshold
    {
        get => (int)GetValue(RemainingItemsThresholdProperty);
        set => SetValue(RemainingItemsThresholdProperty, value);
    }

    public ICommand? RemainingItemsThresholdReachedCommand
    {
        get => (ICommand?)GetValue(RemainingItemsThresholdReachedCommandProperty);
        set => SetValue(RemainingItemsThresholdReachedCommandProperty, value);
    }

    /// <summary>Space between cards (<see cref="ShelfMetrics.ItemSpacing"/> by default).</summary>
    public double ItemSpacing
    {
        get => (double)GetValue(ItemSpacingProperty);
        set => SetValue(ItemSpacingProperty, value);
    }

    /// <summary>Where the title and first card start (<see cref="TvTheme.Gutter"/> by default); lay the shelf out full width.</summary>
    public double Gutter
    {
        get => (double)GetValue(GutterProperty);
        set => SetValue(GutterProperty, value);
    }

    /// <summary>Whether card titles show only on focus; by default posters, squares and circles do, landscape cards always show them.</summary>
    public bool? TitlesOnlyWhenFocused
    {
        get => (bool?)GetValue(TitlesOnlyWhenFocusedProperty);
        set => SetValue(TitlesOnlyWhenFocusedProperty, value);
    }

    /// <summary>Select was pressed on a card.</summary>
    public event EventHandler<TvItemEventArgs>? ItemSelected;

    /// <summary>A card took the focus.</summary>
    public event EventHandler<TvItemEventArgs>? ItemFocused;

    public event EventHandler? RemainingItemsThresholdReached;

    /// <summary>Moves the focus to item <paramref name="index"/>'s card, scrolling to it. True when it landed.</summary>
    public bool FocusItem(int index) => Handler is ShelfViewHandler handler && handler.FocusItem(index);

    internal double ResolvedGutter => Gutter >= 0 ? Gutter : TvTheme.Current.Gutter;

    internal double ResolvedSpacing => ItemSpacing >= 0 ? ItemSpacing : ShelfMetrics.ItemSpacing;

    internal bool ResolvedTitlesOnlyWhenFocused => TitlesOnlyWhenFocused ?? ShelfMetrics.TitlesOnlyWhenFocusedFor(Shape);

    internal void SendSelected(object? item, ITvMediaItem? media, int index)
    {
        ItemSelected?.Invoke(this, new TvItemEventArgs(item, media, index));
        if (SelectedCommand?.CanExecute(item) == true)
            SelectedCommand.Execute(item);
    }

    internal bool SettingFocusedItem { get; private set; }

    internal void SendFocused(object? item, ITvMediaItem? media, int index)
    {
        SettingFocusedItem = true;
        try
        {
            FocusedItem = item;
            FocusedMediaItem = media;
        }
        finally
        {
            SettingFocusedItem = false;
        }
        ItemFocused?.Invoke(this, new TvItemEventArgs(item, media, index));
    }

    internal void SendThresholdReached()
    {
        RemainingItemsThresholdReached?.Invoke(this, EventArgs.Empty);
        if (RemainingItemsThresholdReachedCommand?.CanExecute(null) == true)
            RemainingItemsThresholdReachedCommand.Execute(null);
    }

    static void Remeasure(BindableObject bindable, object oldValue, object newValue) => ((ShelfView)bindable).InvalidateMeasure();
}

/// <summary>The native shelf: a title over a horizontal collection (which brings the focus back to the card last focused).</summary>
public class TvShelfNativeView : UIView
{
    public TvShelfNativeView(UICollectionViewLayout layout)
    {
        ClipsToBounds = false;
        BackgroundColor = UIColor.Clear;
        TitleLabel.Font = ShelfMetrics.TitleFont;
        TitleLabel.TextColor = TvTheme.ToUI(TvTheme.Current.TextPrimary);
        TitleLabel.AccessibilityTraits = UIAccessibilityTrait.Header;
        Collection = new UICollectionView(CGRect.Empty, layout)
        {
            BackgroundColor = UIColor.Clear,
            ClipsToBounds = false,
            ShowsHorizontalScrollIndicator = false,
            ShowsVerticalScrollIndicator = false,
            RemembersLastFocusedIndexPath = true,
            // the shelf lines its cards up with the gutter itself: no extra title-safe inset
            ContentInsetAdjustmentBehavior = UIScrollViewContentInsetAdjustmentBehavior.Never,
        };
        AddSubview(TitleLabel);
        AddSubview(Collection);
    }

    public UILabel TitleLabel { get; } = new();

    public UICollectionView Collection { get; }

    public nfloat Leading { get; set; }

    public nfloat TitleHeight => string.IsNullOrEmpty(TitleLabel.Text) ? 0 : (nfloat)ShelfMetrics.TitleHeight;

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var bounds = Bounds;
        var titleHeight = TitleHeight;
        TitleLabel.Hidden = titleHeight <= 0;
        var labelHeight = TitleLabel.SizeThatFits(new CGSize(bounds.Width, nfloat.MaxValue)).Height;
        TitleLabel.Frame = new CGRect(Leading, titleHeight - labelHeight - 6, bounds.Width - Leading * 2, labelHeight);
        Collection.Frame = new CGRect(0, titleHeight, bounds.Width, bounds.Height - titleHeight);
    }
}

public class ShelfViewHandler() : TvOSViewHandler<ShelfView, TvShelfNativeView>(Mapper)
{
    public static readonly IPropertyMapper<ShelfView, ShelfViewHandler> Mapper = new PropertyMapper<ShelfView, ShelfViewHandler>(ViewMapper)
    {
        [nameof(ShelfView.Title)] = (h, v) => h.UpdateTitle(),
        [nameof(ShelfView.ItemsSource)] = (h, v) => h.ReloadItems(),
        [nameof(ShelfView.ItemMapper)] = (h, v) => h.ReloadItems(),
        [nameof(ShelfView.Shape)] = (h, v) => h.UpdateLayout(),
        [nameof(ShelfView.ItemTemplate)] = (h, v) => h.UpdateLayout(),
        [nameof(ShelfView.ItemSpacing)] = (h, v) => h.UpdateLayout(),
        [nameof(ShelfView.Gutter)] = (h, v) => h.UpdateLayout(),
        [nameof(ShelfView.TitlesOnlyWhenFocused)] = (h, v) => h.PlatformView.Collection.ReloadData(),
        [nameof(ShelfView.FocusedItem)] = (h, v) => h.OnFocusedItemChanged(),
    };

    readonly List<object?> items = [];
    readonly List<ITvMediaItem?> media = [];
    INotifyCollectionChanged? observed;
    int lastFocused = -1;
    int thresholdReachedAt = -1;
    CGSize cellSize;

    UICollectionViewFlowLayout Flow => (UICollectionViewFlowLayout)PlatformView.Collection.CollectionViewLayout;

    // read the way that returns null once disconnected
    ShelfView? Shelf => ((IViewHandler)this).VirtualView as ShelfView;

    protected override TvShelfNativeView CreatePlatformView()
    {
        var flow = new UICollectionViewFlowLayout { ScrollDirection = UICollectionViewScrollDirection.Horizontal };
        var view = new TvShelfNativeView(flow);
        view.Collection.RegisterClassForCell(typeof(TvShelfPosterCell), TvShelfPosterCell.Id);
        view.Collection.RegisterClassForCell(typeof(TvShelfTemplateCell), TvShelfTemplateCell.Id);
        return view;
    }

    protected override void ConnectHandler(TvShelfNativeView platformView)
    {
        base.ConnectHandler(platformView);
        platformView.Collection.DataSource = new ShelfDataSource(this);
        platformView.Collection.Delegate = new ShelfDelegate(this);
    }

    protected override void DisconnectHandler(TvShelfNativeView platformView)
    {
        Unobserve();
        foreach (var cell in platformView.Collection.VisibleCells.OfType<TvShelfTemplateCell>())
            cell.Unbind();
        platformView.Collection.DataSource = null!;
        platformView.Collection.Delegate = null!;
        base.DisconnectHandler(platformView);
    }

    // ── Items ──────────────────────────────────────────────────────────

    void ReloadItems()
    {
        Unobserve();
        items.Clear();
        media.Clear();
        if (VirtualView.ItemsSource is IEnumerable source)
        {
            foreach (var item in source)
                Add(item);
            if (source is INotifyCollectionChanged observable)
            {
                observed = observable;
                observable.CollectionChanged += OnCollectionChanged;
            }
        }
        thresholdReachedAt = -1;
        lastFocused = Math.Min(lastFocused, items.Count - 1);
        UpdateLayout();
    }

    void Add(object? item)
    {
        items.Add(item);
        media.Add(TvMediaItems.Map(item, VirtualView.ItemMapper));
    }

    void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // appending (paging in more) keeps the focus where it is; anything else reloads
        var appended = e.Action == NotifyCollectionChangedAction.Add && e.NewItems != null && e.NewStartingIndex == items.Count;
        if (!appended)
        {
            ReloadItems();
            return;
        }
        var start = items.Count;
        foreach (var item in e.NewItems!)
            Add(item);
        var paths = Enumerable.Range(start, items.Count - start).Select(i => NSIndexPath.FromItemSection(i, 0)).ToArray();
        PlatformView.Collection.InsertItems(paths);
    }

    void Unobserve()
    {
        if (observed != null)
            observed.CollectionChanged -= OnCollectionChanged;
        observed = null;
    }

    // ── Layout ─────────────────────────────────────────────────────────

    void UpdateTitle()
    {
        PlatformView.TitleLabel.Text = VirtualView.Title;
        PlatformView.SetNeedsLayout();
        VirtualView.InvalidateMeasure();
    }

    void UpdateLayout()
    {
        var view = VirtualView;
        var gutter = (nfloat)view.ResolvedGutter;
        var pad = (nfloat)ShelfMetrics.FocusPadding;
        cellSize = MeasureCell();
        var flow = Flow;
        flow.ItemSize = cellSize;
        flow.MinimumLineSpacing = (nfloat)view.ResolvedSpacing;
        flow.MinimumInteritemSpacing = 0;
        flow.SectionInset = new UIEdgeInsets(pad, gutter, pad, gutter);
        PlatformView.Leading = gutter;
        flow.InvalidateLayout();
        PlatformView.Collection.ReloadData();
        PlatformView.SetNeedsLayout();
        view.InvalidateMeasure();
    }

    CGSize MeasureCell()
    {
        var view = VirtualView;
        if (view.ItemTemplate is not { } template || MauiContext == null)
        {
            var (titles, subtitles) = ShelfMetrics.TitlesIn(media);
            return ShelfMetrics.CardSize(view.Shape, titles, subtitles);
        }

        // a template card is as big as the first item's content, plus the room TVCardView grows into
        var sizing = TvShelfTemplates.Create(template, items.FirstOrDefault(), view);
        try
        {
            sizing.ToTvOSPlatform(MauiContext);
            var size = ((IView)sizing).Measure(double.PositiveInfinity, double.PositiveInfinity);
            var growth = TemplateGrowth;
            return new CGSize(Math.Ceiling(size.Width) + growth.Width, Math.Ceiling(size.Height) + growth.Height);
        }
        finally
        {
            sizing.Handler?.DisconnectHandler();
            TvShelfTemplates.Release(view, sizing);
        }
    }

    static CGSize TemplateGrowth
    {
        get
        {
            using var card = new TvCardNativeView();
            var increase = card.FocusSizeIncrease;
            return new CGSize(Math.Max(0, -(double)(increase.Leading + increase.Trailing)), Math.Max(0, -(double)(increase.Top + increase.Bottom)));
        }
    }

    public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
    {
        var width = VirtualView.WidthRequest >= 0 ? VirtualView.WidthRequest : double.IsInfinity(widthConstraint) ? 1920 : widthConstraint;
        var height = VirtualView.HeightRequest >= 0
            ? VirtualView.HeightRequest
            : (double)PlatformView.TitleHeight + ShelfMetrics.FocusPadding * 2 + (double)cellSize.Height;
        return new Size(width, height);
    }

    // ── Focus and selection ────────────────────────────────────────────

    internal bool FocusItem(int index)
    {
        if (index < 0 || index >= items.Count)
            return false;
        var collection = PlatformView.Collection;
        var path = NSIndexPath.FromItemSection(index, 0);
        ScrollTo(index, false);
        collection.LayoutIfNeeded();
        lastFocused = index;
        var target = collection.CellForItem(path);
        return target != null && TvOSFocusSystem.RequestFocus(target);
    }

    // the item's card lined up with the gutter (as far as the content allows)
    void ScrollTo(int index, bool animated)
    {
        var collection = PlatformView.Collection;
        collection.LayoutIfNeeded();
        var path = NSIndexPath.FromItemSection(index, 0);
        var attributes = collection.CollectionViewLayout.LayoutAttributesForItem(path);
        if (attributes == null)
            return;
        var max = Math.Max(0, (double)(collection.ContentSize.Width - collection.Bounds.Width));
        var x = Math.Clamp((double)attributes.Frame.X - VirtualView.ResolvedGutter, 0, max);
        collection.SetContentOffset(new CGPoint(x, collection.ContentOffset.Y), animated);
    }

    void OnFocusedItemChanged()
    {
        var view = VirtualView;
        if (view.SettingFocusedItem)
            return;
        var index = items.IndexOf(view.FocusedItem);
        if (index < 0)
            return;
        if (TvFocus.IsWithin(view))
        {
            FocusItem(index);
            return;
        }
        lastFocused = index;
        ScrollTo(index, true);
    }

    void ItemFocused(int index, bool focused)
    {
        if (!focused || index < 0 || index >= items.Count)
            return;
        lastFocused = index;
        Shelf?.SendFocused(items[index], media[index], index);
    }

    void ItemSelected(int index)
    {
        if (index >= 0 && index < items.Count)
            Shelf?.SendSelected(items[index], media[index], index);
    }

    void WillDisplay(int index)
    {
        var threshold = VirtualView.RemainingItemsThreshold;
        if (threshold < 0 || items.Count == 0)
            return;
        if (index >= items.Count - 1 - threshold && thresholdReachedAt != items.Count)
        {
            thresholdReachedAt = items.Count;
            // after the collection's layout pass: items added from the handler can then be inserted
            CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() => Shelf?.SendThresholdReached());
        }
    }

    UICollectionViewCell GetCell(UICollectionView collection, NSIndexPath path)
    {
        var index = (int)path.Item;
        var view = VirtualView;
        var item = index < items.Count ? items[index] : null;
        var mapped = index < media.Count ? media[index] : null;

        if (view.ItemTemplate is { } template && MauiContext != null)
        {
            var templated = (TvShelfTemplateCell)collection.DequeueReusableCell(TvShelfTemplateCell.Id, path);
            templated.Bind(view, MauiContext, template, item, TvMediaItems.AccessibilityLabel(mapped), () => ItemSelected(index), f => ItemFocused(index, f));
            return templated;
        }

        var cell = (TvShelfPosterCell)collection.DequeueReusableCell(TvShelfPosterCell.Id, path);
        cell.Bind(mapped, view.Shape, view.ResolvedTitlesOnlyWhenFocused, () => ItemSelected(index), f => ItemFocused(index, f));
        return cell;
    }

    sealed class ShelfDataSource(ShelfViewHandler handler) : UICollectionViewDataSource
    {
        readonly WeakReference<ShelfViewHandler> owner = new(handler);

        public override nint GetItemsCount(UICollectionView collectionView, nint section) =>
            owner.TryGetTarget(out var h) ? h.items.Count : 0;

        public override UICollectionViewCell GetCell(UICollectionView collectionView, NSIndexPath indexPath) =>
            owner.TryGetTarget(out var h)
                ? h.GetCell(collectionView, indexPath)
                : (UICollectionViewCell)collectionView.DequeueReusableCell(TvShelfPosterCell.Id, indexPath);
    }

    sealed class ShelfDelegate(ShelfViewHandler handler) : UICollectionViewDelegateFlowLayout
    {
        readonly WeakReference<ShelfViewHandler> owner = new(handler);

        // the cell takes the focus; the TVUIKit card in it renders Apple's focus (see TvShelfCell)
        public override bool CanFocusItem(UICollectionView collectionView, NSIndexPath indexPath) => true;

        public override void ItemSelected(UICollectionView collectionView, NSIndexPath indexPath)
        {
            collectionView.DeselectItem(indexPath, false);
            (collectionView.CellForItem(indexPath) as TvShelfCell)?.SelectAction?.Invoke();
        }

        public override void WillDisplayCell(UICollectionView collectionView, UICollectionViewCell cell, NSIndexPath indexPath)
        {
            if (owner.TryGetTarget(out var h))
                h.WillDisplay((int)indexPath.Item);
        }
    }
}

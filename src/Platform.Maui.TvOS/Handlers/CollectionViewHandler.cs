using System.Collections;
using System.Collections.Specialized;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS.Handlers;

/// <summary>
/// CollectionView on a native UICollectionView, so the Siri Remote can move through it:
/// every item is a focusable cell that lifts when focused, the list scrolls to keep the
/// focused item in view, and Select picks the item (SelectionMode) or raises the template's
/// TapGestureRecognizers. Cells are recycled, so long lists stay cheap.
///
/// Supports LinearItemsLayout (vertical or horizontal) and GridItemsLayout with spacing,
/// single and multiple selection with the "Selected" and "Focused" visual states,
/// DataTemplateSelector, EmptyView, ScrollTo, Scrolled and RemainingItemsThreshold.
/// A grouped source (IsGrouped) shows each group's GroupHeaderTemplate, its items, then its GroupFooterTemplate: the
/// header and footer rows span the whole width (a grid starts a new row after them) and are not focus stops.
/// Header and Footer (views, templates or text) scroll with the items, before and after them.
/// </summary>
public partial class CollectionViewHandler : TvOSViewHandler<CollectionView, UICollectionView>
{
    public static readonly IPropertyMapper<CollectionView, CollectionViewHandler> Mapper =
        new PropertyMapper<CollectionView, CollectionViewHandler>(ViewMapper)
        {
            [nameof(ItemsView.ItemsSource)] = MapItemsSource,
            [nameof(ItemsView.ItemTemplate)] = MapItemTemplate,
            [nameof(GroupableItemsView.IsGrouped)] = MapItemsSource,
            [nameof(GroupableItemsView.GroupHeaderTemplate)] = MapItemTemplate,
            [nameof(GroupableItemsView.GroupFooterTemplate)] = MapItemsSource,
            [nameof(StructuredItemsView.ItemsLayout)] = MapItemsLayout,
            [nameof(StructuredItemsView.ItemSizingStrategy)] = MapItemTemplate,
            [nameof(SelectableItemsView.SelectionMode)] = MapSelection,
            [nameof(SelectableItemsView.SelectedItem)] = MapSelection,
            [nameof(SelectableItemsView.SelectedItems)] = MapSelection,
            [nameof(ItemsView.EmptyView)] = MapEmptyView,
            [nameof(ItemsView.EmptyViewTemplate)] = MapEmptyView,
            [nameof(ItemsView.HorizontalScrollBarVisibility)] = MapScrollBars,
            [nameof(ItemsView.VerticalScrollBarVisibility)] = MapScrollBars,
            [nameof(StructuredItemsView.Header)] = MapHeaderFooter,
            [nameof(StructuredItemsView.HeaderTemplate)] = MapHeaderFooter,
            [nameof(StructuredItemsView.Footer)] = MapHeaderFooter,
            [nameof(StructuredItemsView.FooterTemplate)] = MapHeaderFooter,
        };

    /// <summary>
    /// Space kept around the items so a focused item has room to grow and cast its shadow
    /// without being clipped by the collection's edges.
    /// </summary>
    public static Thickness FocusInset { get; set; } = new(24, 28);

    const string CellId = "MauiTvOSCell";
    const string SupplementaryId = "MauiTvOSSupplementary";

    readonly List<object?> _items = new();
    readonly List<INotifyCollectionChanged> _observedGroups = new();
    readonly Dictionary<int, CGSize> _sizeCache = new();
    readonly Dictionary<DataTemplate, View> _sizingViews = new();
    INotifyCollectionChanged? _observableSource;
    IItemsLayout? _layout;
    nfloat _sizedForWidth = -1;
    nfloat _sizedForHeight = -1;
    UIView? _emptyView;
    View? _header;
    View? _footer;
    int _thresholdReachedAt = -1;

    public CollectionViewHandler() : base(Mapper)
    {
    }

    UICollectionViewFlowLayout FlowLayout => (UICollectionViewFlowLayout)PlatformView.CollectionViewLayout;

    internal IReadOnlyList<object?> Items => _items;

    protected override UICollectionView CreatePlatformView()
    {
        var layout = new AlignedFlowLayout
        {
            ScrollDirection = UICollectionViewScrollDirection.Vertical,
            MinimumLineSpacing = 0,
            MinimumInteritemSpacing = 0,
        };

        var collectionView = new UICollectionView(CGRect.Empty, layout)
        {
            BackgroundColor = UIColor.Clear,
            ClipsToBounds = true,
            RemembersLastFocusedIndexPath = true,
        };
        collectionView.RegisterClassForCell(typeof(MauiCollectionCell), CellId);
        collectionView.RegisterClassForSupplementaryView(typeof(MauiCollectionSupplementaryView), UICollectionElementKindSection.Header, SupplementaryId);
        collectionView.RegisterClassForSupplementaryView(typeof(MauiCollectionSupplementaryView), UICollectionElementKindSection.Footer, SupplementaryId);
        return collectionView;
    }

    protected override void ConnectHandler(UICollectionView platformView)
    {
        base.ConnectHandler(platformView);
        platformView.DataSource = new DataSource(this);
        ApplyDelegate();
        VirtualView.ScrollToRequested += OnScrollToRequested;
        VirtualView.SelectionChanged += OnSelectionChanged;
    }

    void OnSelectionChanged(object? sender, SelectionChangedEventArgs e) => UpdateSelectionStates();

    protected override void DisconnectHandler(UICollectionView platformView)
    {
        VirtualView.ScrollToRequested -= OnScrollToRequested;
        VirtualView.SelectionChanged -= OnSelectionChanged;
        UnsubscribeCollection();

        foreach (var cell in platformView.VisibleCells.OfType<MauiCollectionCell>())
            cell.Unbind(VirtualView);
        foreach (var sizingView in _sizingViews.Values)
            VirtualView.RemoveLogicalChild(sizingView);
        _sizingViews.Clear();
        SetSupplementary(ref _header, null);
        SetSupplementary(ref _footer, null);

        platformView.DataSource = null!;
        platformView.Delegate = null!;
        base.DisconnectHandler(platformView);
    }

    // ── Mappers ────────────────────────────────────────────────────────────

    public static void MapItemsSource(CollectionViewHandler handler, CollectionView view)
    {
        // grouping changes how items are sized (group rows aren't uniform with the items)
        handler.ApplyDelegate();
        handler.ReloadItems();
    }

    public static void MapItemTemplate(CollectionViewHandler handler, CollectionView view)
    {
        handler.ClearSizing();
        handler.ApplyDelegate();
        handler.PlatformView.ReloadData();
        handler.UpdateUniformSize();
    }

    public static void MapItemsLayout(CollectionViewHandler handler, CollectionView view)
    {
        handler._layout = view.ItemsLayout;
        handler.UpdateFlowLayout();
    }

    public static void MapSelection(CollectionViewHandler handler, CollectionView view) => handler.UpdateSelectionStates();

    public static void MapEmptyView(CollectionViewHandler handler, CollectionView view) => handler.UpdateEmptyView();

    public static void MapHeaderFooter(CollectionViewHandler handler, CollectionView view) => handler.UpdateHeaderFooter();

    public static void MapScrollBars(CollectionViewHandler handler, CollectionView view)
    {
        handler.PlatformView.ShowsVerticalScrollIndicator = view.VerticalScrollBarVisibility != ScrollBarVisibility.Never;
        handler.PlatformView.ShowsHorizontalScrollIndicator = view.HorizontalScrollBarVisibility != ScrollBarVisibility.Never;
    }

    // ── Items ──────────────────────────────────────────────────────────────

    void ReloadItems()
    {
        UnsubscribeCollection();
        _items.Clear();

        if (VirtualView.ItemsSource is IEnumerable source)
        {
            Fill(source);

            if (source is INotifyCollectionChanged observable)
            {
                _observableSource = observable;
                observable.CollectionChanged += OnCollectionChanged;
            }
        }

        _thresholdReachedAt = -1;
        ClearSizing();
        PlatformView.ReloadData();
        UpdateUniformSize();
        UpdateEmptyView();
        VirtualView.InvalidateMeasure();
    }

    void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // Reload rather than patch: the source is small enough on a TV, and it keeps the
        // snapshot, size cache and cells consistent whatever the change was.
        var anchor = VisibleAnchor();
        _items.Clear();
        if (VirtualView.ItemsSource is IEnumerable source)
            Fill(source);

        _thresholdReachedAt = -1;
        ClearSizing();
        PlatformView.ReloadData();
        UpdateUniformSize();
        UpdateEmptyView();
        VirtualView.InvalidateMeasure();
        RestoreAnchor(anchor);
    }

    /// <summary>
    /// ItemsUpdatingScrollMode.KeepItemsInView (MAUI's default): the first item on screen and how far it sits from the
    /// top (or left) edge, so items added before it (a list paging backwards) don't push it out of view.
    /// </summary>
    (object Item, nfloat Offset)? VisibleAnchor()
    {
        if (VirtualView.ItemsUpdatingScrollMode != ItemsUpdatingScrollMode.KeepItemsInView || _items.Count == 0)
            return null;
        var first = PlatformView.IndexPathsForVisibleItems
            .Select(p => (int)p.Item)
            .Where(i => i < _items.Count && _items[i] is not GroupRowItem && _items[i] != null)
            .OrderBy(i => i)
            .Select(i => (int?)i)
            .FirstOrDefault();
        if (first is not int index || PlatformView.GetLayoutAttributesForItem(NSIndexPath.FromItemSection(index, 0)) is not { } attributes)
            return null;
        var offset = IsHorizontal ? attributes.Frame.X - PlatformView.ContentOffset.X : attributes.Frame.Y - PlatformView.ContentOffset.Y;
        return (_items[index]!, offset);
    }

    void RestoreAnchor((object Item, nfloat Offset)? anchor)
    {
        if (anchor is not { } kept)
            return;
        var index = _items.IndexOf(kept.Item);
        if (index < 0)
            return;
        PlatformView.LayoutIfNeeded();
        if (PlatformView.GetLayoutAttributesForItem(NSIndexPath.FromItemSection(index, 0)) is not { } attributes)
            return;
        var current = PlatformView.ContentOffset;
        PlatformView.ContentOffset = IsHorizontal
            ? new CGPoint(Math.Max(-PlatformView.AdjustedContentInset.Left, attributes.Frame.X - kept.Offset), current.Y)
            : new CGPoint(current.X, Math.Max(-PlatformView.AdjustedContentInset.Top, attributes.Frame.Y - kept.Offset));
    }

    void UnsubscribeCollection()
    {
        if (_observableSource != null)
        {
            _observableSource.CollectionChanged -= OnCollectionChanged;
            _observableSource = null;
        }
        UnobserveGroups();
    }

    void UnobserveGroups()
    {
        foreach (var group in _observedGroups)
            group.CollectionChanged -= OnCollectionChanged;
        _observedGroups.Clear();
    }

    /// <summary>The items in display order: a grouped source is flattened to each group's header, its items, then its footer.</summary>
    void Fill(IEnumerable source)
    {
        UnobserveGroups();
        if (!VirtualView.IsGrouped)
        {
            foreach (var item in source)
                _items.Add(item);
            return;
        }

        foreach (var group in source)
        {
            _items.Add(new GroupHeaderItem(group));
            if (group is IEnumerable children && group is not string)
            {
                foreach (var child in children)
                    _items.Add(child);
            }
            if (VirtualView.GroupFooterTemplate != null)
                _items.Add(new GroupFooterItem(group));
            if (group is INotifyCollectionChanged observable)
            {
                observable.CollectionChanged += OnCollectionChanged;
                _observedGroups.Add(observable);
            }
        }
    }

    /// <summary>A group's header or footer row in a grouped source; its view is bound to the group.</summary>
    internal abstract class GroupRowItem(object? group)
    {
        public object? Group { get; } = group;
    }

    internal sealed class GroupHeaderItem(object? group) : GroupRowItem(group);

    internal sealed class GroupFooterItem(object? group) : GroupRowItem(group);

    /// <summary>What an item's view is bound to: the item, or a group row's group.</summary>
    internal static object? ContextOf(object? item) => item is GroupRowItem row ? row.Group : item;

    /// <summary>The position of display row <paramref name="index"/> among the items alone (group rows skipped).</summary>
    int ItemIndexOf(int index) =>
        index < 0 ? index : index - _items.Take(Math.Min(index, _items.Count)).Count(i => i is GroupRowItem);

    internal DataTemplate? TemplateFor(object? item)
    {
        var template = item switch
        {
            GroupHeaderItem => VirtualView.GroupHeaderTemplate,
            GroupFooterItem => VirtualView.GroupFooterTemplate,
            _ => VirtualView.ItemTemplate,
        };
        if (template is DataTemplateSelector selector)
            return selector.SelectTemplate(item, VirtualView);
        return template;
    }

    internal View CreateItemView(object? item, DataTemplate? template)
    {
        View view = template?.CreateContent() as View
            ?? new Label { Text = ContextOf(item)?.ToString() ?? string.Empty, FontSize = 29, Padding = new Thickness(24, 16) };
        view.BindingContext = ContextOf(item);
        VirtualView.AddLogicalChild(view);
        return view;
    }

    // ── Layout ─────────────────────────────────────────────────────────────

    bool IsHorizontal => _layout is ItemsLayout { Orientation: ItemsLayoutOrientation.Horizontal };

    int Span => _layout is GridItemsLayout grid ? Math.Max(1, grid.Span) : 1;

    void UpdateFlowLayout()
    {
        var flow = FlowLayout;
        flow.ScrollDirection = IsHorizontal ? UICollectionViewScrollDirection.Horizontal : UICollectionViewScrollDirection.Vertical;

        switch (_layout)
        {
            case GridItemsLayout grid:
                // Line spacing runs along the scroll direction, inter-item spacing across it.
                flow.MinimumLineSpacing = (nfloat)(IsHorizontal ? grid.HorizontalItemSpacing : grid.VerticalItemSpacing);
                flow.MinimumInteritemSpacing = (nfloat)(IsHorizontal ? grid.VerticalItemSpacing : grid.HorizontalItemSpacing);
                break;
            case LinearItemsLayout linear:
                flow.MinimumLineSpacing = (nfloat)linear.ItemSpacing;
                flow.MinimumInteritemSpacing = 0;
                break;
        }

        var inset = FocusInset;
        flow.SectionInset = new UIEdgeInsets((nfloat)inset.Top, (nfloat)inset.Left, (nfloat)inset.Bottom, (nfloat)inset.Right);

        ClearSizing();
        UpdateUniformSize();
        flow.InvalidateLayout();
        VirtualView.InvalidateMeasure();
    }

    // MeasureFirstItem: every item is the first one's size, so the flow layout gets one fixed ItemSize and no
    // per-item sizing delegate. Asking the delegate for every item made a 15,000-item list take seconds to lay out.
    // Grouped, the header and footer rows differ from the items, so each row is asked for (items still share one size).
    bool Uniform => VirtualView.ItemSizingStrategy == ItemSizingStrategy.MeasureFirstItem && !VirtualView.IsGrouped;

    void ApplyDelegate()
    {
        var uniform = Uniform;
        if (PlatformView.Delegate is FlowDelegate current && current is MeasuringFlowDelegate != uniform)
            return;

        PlatformView.Delegate = uniform ? new FlowDelegate(this) : new MeasuringFlowDelegate(this);
    }

    void UpdateUniformSize()
    {
        if (!Uniform || _items.Count == 0)
            return;

        var bounds = PlatformView.Bounds.Size;
        if ((IsHorizontal ? bounds.Height : bounds.Width) <= 0)
            return;

        var size = SizeForItem(0, bounds);
        if (FlowLayout.ItemSize != size)
            FlowLayout.ItemSize = size;
    }

    void ClearSizing()
    {
        _sizeCache.Clear();
        _sizedForWidth = -1;
        _sizedForHeight = -1;
    }

    public override void PlatformArrange(Rect rect)
    {
        base.PlatformArrange(rect);

        // Item sizes depend on the collection's size across the scroll direction.
        var across = IsHorizontal ? (nfloat)rect.Height : (nfloat)rect.Width;
        var sizedFor = IsHorizontal ? _sizedForHeight : _sizedForWidth;
        if (across > 0 && Math.Abs((double)(across - sizedFor)) > 0.5)
        {
            _sizeCache.Clear();
            UpdateUniformSize();
            UpdateSupplementarySizes();
            FlowLayout.InvalidateLayout();
        }

        if (_emptyView != null)
            _emptyView.Frame = PlatformView.Bounds;
    }

    /// <summary>The size of item <paramref name="index"/> when the collection is <paramref name="extent"/> across.</summary>
    internal CGSize SizeForItem(int index, CGSize extent)
    {
        if (IsHorizontal)
            _sizedForHeight = extent.Height;
        else
            _sizedForWidth = extent.Width;

        var key = SizeKey(index);
        if (_sizeCache.TryGetValue(key, out var cached))
            return cached;

        var size = MeasureItem(index < _items.Count ? _items[index] : null, extent);
        _sizeCache[key] = size;
        return size;
    }

    // MeasureFirstItem: one size for every item (and one for every group header, one for every footer)
    int SizeKey(int index)
    {
        if (VirtualView.ItemSizingStrategy != ItemSizingStrategy.MeasureFirstItem)
            return index;
        return index < _items.Count ? _items[index] switch
        {
            GroupHeaderItem => -1,
            GroupFooterItem => -2,
            _ => -3,
        } : -3;
    }

    CGSize MeasureItem(object? item, CGSize extent)
    {
        var flow = FlowLayout;
        var inset = flow.SectionInset;
        // a group's header or footer takes a whole row (or column), whatever the span
        var span = item is GroupRowItem ? 1 : Span;

        // The cell size across the scroll direction is fixed by the collection (and span);
        // along it the item's template decides.
        double across;
        if (IsHorizontal)
        {
            var available = extent.Height - inset.Top - inset.Bottom - (flow.MinimumInteritemSpacing * (span - 1));
            across = Math.Max(1, (double)available / span);
        }
        else
        {
            var available = extent.Width - inset.Left - inset.Right - (flow.MinimumInteritemSpacing * (span - 1));
            across = Math.Max(1, Math.Floor((double)available / span));
        }

        var template = TemplateFor(item);
        var view = SizingView(template, item);
        IView measured = view;
        var desired = IsHorizontal
            ? measured.Measure(double.PositiveInfinity, across)
            : measured.Measure(across, double.PositiveInfinity);

        return IsHorizontal
            ? new CGSize(Math.Max(1, Math.Ceiling(desired.Width)), across)
            : new CGSize(across, Math.Max(1, Math.Ceiling(desired.Height)));
    }

    View SizingView(DataTemplate? template, object? item)
    {
        if (template == null)
        {
            var label = CreateItemView(item, null);
            label.ToTvOSPlatform(MauiContext!);
            return label;
        }

        if (!_sizingViews.TryGetValue(template, out var view))
        {
            view = CreateItemView(item, template);
            view.ToTvOSPlatform(MauiContext!);
            _sizingViews[template] = view;
        }
        view.BindingContext = ContextOf(item);
        return view;
    }

    public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
    {
        // An explicit size, or a constrained one in the scroll direction, is just taken.
        var explicitWidth = VirtualView.WidthRequest >= 0;
        var explicitHeight = VirtualView.HeightRequest >= 0;
        var scrollsUnbounded = IsHorizontal ? double.IsInfinity(widthConstraint) : double.IsInfinity(heightConstraint);

        if ((IsHorizontal ? explicitWidth : explicitHeight) || !scrollsUnbounded)
        {
            var width = explicitWidth ? VirtualView.WidthRequest : double.IsInfinity(widthConstraint) ? 0 : widthConstraint;
            var height = explicitHeight ? VirtualView.HeightRequest : double.IsInfinity(heightConstraint) ? 0 : heightConstraint;
            if (IsHorizontal && !explicitHeight)
                height = ContentExtent(new CGSize(width, double.IsInfinity(heightConstraint) ? 0 : heightConstraint)).Height;
            return new Size(width, height);
        }

        // Unbounded along the scroll direction (for example inside a ScrollView): size to the
        // content, so the page scrolls it as a whole.
        var extent = new CGSize(
            double.IsInfinity(widthConstraint) ? 1920 : widthConstraint,
            double.IsInfinity(heightConstraint) ? 0 : heightConstraint);
        var content = ContentExtent(extent);
        return new Size(
            explicitWidth ? VirtualView.WidthRequest : IsHorizontal ? content.Width : extent.Width,
            explicitHeight ? VirtualView.HeightRequest : IsHorizontal ? content.Height : content.Height);
    }

    /// <summary>The size the items take when laid out within <paramref name="extent"/>.</summary>
    CGSize ContentExtent(CGSize extent)
    {
        var flow = FlowLayout;
        var inset = flow.SectionInset;
        if (_items.Count == 0)
            return new CGSize(extent.Width, IsHorizontal ? inset.Top + inset.Bottom : 0);

        if (IsHorizontal)
        {
            // The tallest item sets the row height; each column is as wide as its widest item.
            double rowHeight = 0;
            foreach (var item in _items.Where(i => i is not GroupRowItem))
                rowHeight = Math.Max(rowHeight, MeasureFree(item).Height);
            var span = Span;
            var itemsHeight = (rowHeight * span) + (flow.MinimumInteritemSpacing * (span - 1));
            double groupRowsHeight = _items.OfType<GroupRowItem>().Select(r => MeasureFree(r).Height).DefaultIfEmpty(0).Max();

            double length = 0;
            var first = true;
            foreach (var line in Lines())
            {
                var width = line.Select(i => MeasureFree(_items[i]).Width).DefaultIfEmpty(0).Max();
                length += width + (first ? 0 : flow.MinimumLineSpacing);
                first = false;
            }

            var height = Math.Max(itemsHeight, groupRowsHeight) + inset.Top + inset.Bottom;
            return new CGSize(length + inset.Left + inset.Right, Math.Ceiling(height));
        }

        nfloat total = inset.Top + inset.Bottom + flow.HeaderReferenceSize.Height + flow.FooterReferenceSize.Height;
        var firstRow = true;
        foreach (var line in Lines())
        {
            nfloat rowHeight = 0;
            foreach (var i in line)
                rowHeight = (nfloat)Math.Max(rowHeight, SizeForItem(i, extent).Height);
            total += rowHeight + (firstRow ? 0 : flow.MinimumLineSpacing);
            firstRow = false;
        }
        return new CGSize(extent.Width, total);
    }

    /// <summary>
    /// The display rows (columns, when horizontal) as the flow layout fills them: up to Span items each, and every group
    /// header or footer on a line of its own.
    /// </summary>
    IEnumerable<List<int>> Lines()
    {
        var span = Span;
        var line = new List<int>();
        for (var i = 0; i < _items.Count; i++)
        {
            if (_items[i] is GroupRowItem)
            {
                if (line.Count > 0)
                    yield return line;
                yield return [i];
                line = new List<int>();
            }
            else
            {
                line.Add(i);
                if (line.Count == span)
                {
                    yield return line;
                    line = new List<int>();
                }
            }
        }
        if (line.Count > 0)
            yield return line;
    }

    Size MeasureFree(object? item)
    {
        IView view = SizingView(TemplateFor(item), item);
        return view.Measure(double.PositiveInfinity, double.PositiveInfinity);
    }

    // ── Selection ──────────────────────────────────────────────────────────

    internal bool IsSelected(object? item) => VirtualView.SelectionMode switch
    {
        SelectionMode.Single => Equals(VirtualView.SelectedItem, item) && item != null,
        SelectionMode.Multiple => VirtualView.SelectedItems?.Contains(item!) == true,
        _ => false,
    };

    internal void ItemActivated(int index, MauiCollectionCell cell)
    {
        if (index < 0 || index >= _items.Count || _items[index] is GroupRowItem)
            return;

        var item = _items[index];
        switch (VirtualView.SelectionMode)
        {
            case SelectionMode.Single:
                VirtualView.SelectedItem = item;
                break;
            case SelectionMode.Multiple:
                var selected = VirtualView.SelectedItems;
                if (selected == null)
                    break;
                if (selected.Contains(item!))
                    selected.Remove(item!);
                else
                    selected.Add(item!);
                break;
        }

        // Taps in the template still run, so a list without selection can act on Select.
        if (cell.MauiView is { } view && TvOSTapGestureManager.HasTap(view))
            TvOSTapGestureManager.RaiseTaps(view);

        UpdateSelectionStates();
    }

    void UpdateSelectionStates()
    {
        foreach (var cell in PlatformView.VisibleCells.OfType<MauiCollectionCell>())
            cell.UpdateVisualState(IsSelected(cell.MauiView?.BindingContext));
    }

    // ── Header and footer ─────────────────────────────────────────────────

    /// <summary>
    /// Header and Footer (a view, or any object shown through HeaderTemplate / FooterTemplate or as text) become the
    /// section's supplementary views: they scroll with the items, before and after them.
    /// </summary>
    void UpdateHeaderFooter()
    {
        if (MauiContext == null)
            return;
        SetSupplementary(ref _header, ResolveSupplementary(VirtualView.Header, VirtualView.HeaderTemplate));
        SetSupplementary(ref _footer, ResolveSupplementary(VirtualView.Footer, VirtualView.FooterTemplate));
        UpdateSupplementarySizes();
        FlowLayout.InvalidateLayout();
        PlatformView.ReloadData();
        VirtualView.InvalidateMeasure();
    }

    static View? ResolveSupplementary(object? content, DataTemplate? template)
    {
        if (content is View view)
            return view;
        if (template?.CreateContent() is View templated)
        {
            templated.BindingContext = content;
            return templated;
        }
        return content == null ? null : new Label { Text = content.ToString(), FontSize = 31, TextColor = Colors.White };
    }

    void SetSupplementary(ref View? current, View? next)
    {
        if (ReferenceEquals(current, next))
            return;
        if (current != null)
        {
            (current.Handler?.PlatformView as UIView)?.RemoveFromSuperview();
            VirtualView.RemoveLogicalChild(current);
        }
        current = next;
        if (current != null)
            VirtualView.AddLogicalChild(current);
    }

    void UpdateSupplementarySizes()
    {
        var flow = FlowLayout;
        flow.HeaderReferenceSize = SupplementarySize(_header);
        flow.FooterReferenceSize = SupplementarySize(_footer);
    }

    CGSize SupplementarySize(View? view)
    {
        if (view == null || MauiContext == null)
            return CGSize.Empty;
        view.ToTvOSPlatform(MauiContext);
        IView measured = view;
        var bounds = PlatformView.Bounds.Size;
        // the header and footer line up with the items: inside the focus inset across the scroll direction
        var inset = FocusInset;
        if (IsHorizontal)
        {
            var height = bounds.Height > 0 ? (double)bounds.Height - inset.VerticalThickness : double.PositiveInfinity;
            return new CGSize(Math.Ceiling(measured.Measure(double.PositiveInfinity, height).Width), 0);
        }
        var width = (bounds.Width > 0 ? (double)bounds.Width : 1920) - inset.HorizontalThickness;
        return new CGSize(0, Math.Ceiling(measured.Measure(width, double.PositiveInfinity).Height));
    }

    internal UICollectionReusableView SupplementaryView(UICollectionView collectionView, NSString kind, NSIndexPath indexPath)
    {
        var host = (MauiCollectionSupplementaryView)collectionView.DequeueReusableSupplementaryView(kind, SupplementaryId, indexPath);
        var view = kind.ToString() == "UICollectionElementKindSectionHeader" ? _header : _footer;
        if (view != null && MauiContext != null)
            host.Host(view, view.ToTvOSPlatform(MauiContext), IsHorizontal
                ? new Thickness(0, FocusInset.Top, 0, FocusInset.Bottom)
                : new Thickness(FocusInset.Left, 0, FocusInset.Right, 0));
        return host;
    }

    // ── Empty view, scrolling, thresholds ─────────────────────────────────

    void UpdateEmptyView()
    {
        _emptyView?.RemoveFromSuperview();
        _emptyView = null;
        PlatformView.BackgroundView = null;

        if (_items.Count > 0 || MauiContext == null)
            return;

        var empty = VirtualView.EmptyView;
        View? view = empty as View;
        if (view == null && VirtualView.EmptyViewTemplate?.CreateContent() is View templated)
        {
            templated.BindingContext = empty;
            view = templated;
        }
        if (view == null && empty != null)
        {
            view = new Label
            {
                Text = empty.ToString(),
                FontSize = 31,
                TextColor = Colors.Gray,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center,
            };
        }
        if (view == null)
            return;

        VirtualView.AddLogicalChild(view);
        IView mauiView = view;
        var host = new TvOSContainerView
        {
            CrossPlatformMeasure = (w, h) => mauiView.Measure(w, h),
            CrossPlatformArrange = r => mauiView.Arrange(r),
            Frame = PlatformView.Bounds,
        };
        host.AddSubview(view.ToTvOSPlatform(MauiContext));
        _emptyView = host;
        PlatformView.BackgroundView = host;
    }

    void OnScrollToRequested(object? sender, ScrollToRequestEventArgs e)
    {
        var index = e.Mode == ScrollToMode.Position ? e.Index : _items.IndexOf(e.Item);

        // grouped: scrolling to a group lands on its header row
        if (index < 0 && VirtualView.IsGrouped)
            index = _items.FindIndex(i => i is GroupHeaderItem header && (Equals(header.Group, e.Item) || Equals(header.Group, e.Group)));
        if (index < 0 || index >= _items.Count)
            return;

        var position = e.ScrollToPosition switch
        {
            ScrollToPosition.Start => IsHorizontal ? UICollectionViewScrollPosition.Left : UICollectionViewScrollPosition.Top,
            ScrollToPosition.End => IsHorizontal ? UICollectionViewScrollPosition.Right : UICollectionViewScrollPosition.Bottom,
            ScrollToPosition.Center => IsHorizontal ? UICollectionViewScrollPosition.CenteredHorizontally : UICollectionViewScrollPosition.CenteredVertically,
            _ => UICollectionViewScrollPosition.None,
        };
        PlatformView.ScrollToItem(NSIndexPath.FromItemSection(index, 0), position, e.IsAnimated);
    }

    internal void WillDisplay(int index)
    {
        var threshold = VirtualView.RemainingItemsThreshold;
        if (threshold < 0 || _items.Count == 0)
            return;

        if (index >= _items.Count - 1 - threshold && _thresholdReachedAt != _items.Count)
        {
            _thresholdReachedAt = _items.Count;
            VirtualView.SendRemainingItemsThresholdReached();
        }
    }

    internal void Scrolled()
    {
        var offset = PlatformView.ContentOffset;
        // grouped: the indexes count items only, as on iOS
        var visible = PlatformView.IndexPathsForVisibleItems.Select(p => (int)p.Item).Where(i => !(i < _items.Count && _items[i] is GroupRowItem))
            .Select(ItemIndexOf).OrderBy(i => i).DefaultIfEmpty(-1).ToArray();
        VirtualView.SendScrolled(new ItemsViewScrolledEventArgs
        {
            HorizontalOffset = offset.X,
            VerticalOffset = offset.Y,
            FirstVisibleItemIndex = visible.Min(),
            LastVisibleItemIndex = visible.Max(),
            CenterItemIndex = visible.Length > 0 ? visible[visible.Length / 2] : -1,
        });
    }

    // ── UIKit plumbing ─────────────────────────────────────────────────────

    sealed class DataSource : UICollectionViewDataSource
    {
        readonly WeakReference<CollectionViewHandler> _handler;

        public DataSource(CollectionViewHandler handler) => _handler = new(handler);

        public override nint GetItemsCount(UICollectionView collectionView, nint section) =>
            _handler.TryGetTarget(out var handler) ? handler._items.Count : 0;

        public override UICollectionViewCell GetCell(UICollectionView collectionView, NSIndexPath indexPath)
        {
            var cell = (MauiCollectionCell)collectionView.DequeueReusableCell(CellId, indexPath);
            if (_handler.TryGetTarget(out var handler) && indexPath.Item < handler._items.Count)
            {
                var item = handler._items[(int)indexPath.Item];
                cell.Bind(handler, item);
                cell.UpdateVisualState(handler.IsSelected(item));
            }
            return cell;
        }

        public override UICollectionReusableView GetViewForSupplementaryElement(UICollectionView collectionView, NSString elementKind, NSIndexPath indexPath) =>
            _handler.TryGetTarget(out var handler)
                ? handler.SupplementaryView(collectionView, elementKind, indexPath)
                : (UICollectionReusableView)collectionView.DequeueReusableSupplementaryView(elementKind, SupplementaryId, indexPath);
    }

    /// <summary>Items of different sizes: the layout asks for each one.</summary>
    sealed class MeasuringFlowDelegate(CollectionViewHandler handler) : FlowDelegate(handler)
    {
        public override CGSize GetSizeForItem(UICollectionView collectionView, UICollectionViewLayout layout, NSIndexPath indexPath) =>
            _handler.TryGetTarget(out var handler)
                ? handler.SizeForItem((int)indexPath.Item, collectionView.Bounds.Size)
                : new CGSize(1, 1);
    }

    /// <summary>Uniform items (no GetSizeForItem, so the flow layout uses its ItemSize), and the base for measuring.</summary>
    class FlowDelegate : UICollectionViewDelegateFlowLayout
    {
        protected readonly WeakReference<CollectionViewHandler> _handler;

        public FlowDelegate(CollectionViewHandler handler) => _handler = new(handler);

        // a group's header or footer row is a label, not a stop
        public override bool CanFocusItem(UICollectionView collectionView, NSIndexPath indexPath) =>
            !_handler.TryGetTarget(out var handler) || indexPath.Item >= handler._items.Count || handler._items[(int)indexPath.Item] is not GroupRowItem;

        public override void ItemSelected(UICollectionView collectionView, NSIndexPath indexPath)
        {
            // UIKit's own selection is not used; MAUI's SelectedItem(s) is the source of truth.
            collectionView.DeselectItem(indexPath, false);
            if (_handler.TryGetTarget(out var handler) && collectionView.CellForItem(indexPath) is MauiCollectionCell cell)
                handler.ItemActivated((int)indexPath.Item, cell);
        }

        public override void WillDisplayCell(UICollectionView collectionView, UICollectionViewCell cell, NSIndexPath indexPath)
        {
            if (_handler.TryGetTarget(out var handler))
                handler.WillDisplay((int)indexPath.Item);
        }

        public override void Scrolled(UIScrollView scrollView)
        {
            if (_handler.TryGetTarget(out var handler))
                handler.Scrolled();
        }
    }
}

/// <summary>
/// A flow layout that starts every line at the leading edge. UIKit's spreads a line that isn't full across the width
/// (and centers a lone item), which a grouped grid hits at the end of every group but the last.
/// </summary>
sealed class AlignedFlowLayout : UICollectionViewFlowLayout
{
    public override UICollectionViewLayoutAttributes[] LayoutAttributesForElementsInRect(CGRect rect)
    {
        var attributes = base.LayoutAttributesForElementsInRect(rect);
        if (attributes == null)
            return attributes!;
        var copies = attributes.Select(a => (UICollectionViewLayoutAttributes)a.Copy()).ToArray();
        Align(copies.Where(a => a.RepresentedElementCategory == UICollectionElementCategory.Cell));
        return copies;
    }

    public override UICollectionViewLayoutAttributes LayoutAttributesForItem(NSIndexPath indexPath)
    {
        var attributes = base.LayoutAttributesForItem(indexPath);
        if (attributes == null || CollectionView == null)
            return attributes!;
        // the item's whole line, so it is placed after the items before it
        var frame = attributes.Frame;
        var content = CollectionViewContentSize;
        var line = ScrollDirection == UICollectionViewScrollDirection.Vertical
            ? new CGRect(0, frame.Y, Math.Max(content.Width, CollectionView.Bounds.Width), frame.Height)
            : new CGRect(frame.X, 0, frame.Width, Math.Max(content.Height, CollectionView.Bounds.Height));
        return LayoutAttributesForElementsInRect(line).FirstOrDefault(a =>
            a.RepresentedElementCategory == UICollectionElementCategory.Cell && a.IndexPath.Item == indexPath.Item && a.IndexPath.Section == indexPath.Section)
            ?? attributes;
    }

    void Align(IEnumerable<UICollectionViewLayoutAttributes> cells)
    {
        var vertical = ScrollDirection == UICollectionViewScrollDirection.Vertical;
        // a line's items share their center across the scroll direction
        var lines = cells.GroupBy(a => Math.Round((double)(vertical ? a.Center.Y : a.Center.X)));
        foreach (var line in lines)
        {
            var position = vertical ? (double)SectionInset.Left : (double)SectionInset.Top;
            foreach (var cell in line.OrderBy(a => vertical ? a.Frame.X : a.Frame.Y))
            {
                var frame = cell.Frame;
                cell.Frame = vertical
                    ? new CGRect(position, frame.Y, frame.Width, frame.Height)
                    : new CGRect(frame.X, position, frame.Width, frame.Height);
                position += (double)(vertical ? frame.Width : frame.Height) + (double)MinimumInteritemSpacing;
            }
        }
    }
}

/// <summary>A collection's header or footer, hosting the MAUI view given to it.</summary>
public class MauiCollectionSupplementaryView : UICollectionReusableView
{
    IView? _view;
    Thickness _inset;

    public MauiCollectionSupplementaryView() { }

    protected MauiCollectionSupplementaryView(ObjCRuntime.NativeHandle handle) : base(handle) { }

    internal void Host(IView view, UIView platformView, Thickness inset)
    {
        _view = view;
        _inset = inset;
        if (platformView.Superview != this)
        {
            platformView.RemoveFromSuperview();
            AddSubview(platformView);
        }
        SetNeedsLayout();
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        if (_view == null || Bounds.Width <= 0 || Bounds.Height <= 0)
            return;
        var width = Math.Max(0, Bounds.Width - _inset.HorizontalThickness);
        var height = Math.Max(0, Bounds.Height - _inset.VerticalThickness);
        _view.Measure(width, height);
        _view.Arrange(new Rect(_inset.Left, _inset.Top, width, height));
    }
}

/// <summary>A collection cell hosting one MAUI item view.</summary>
public class MauiCollectionCell : UICollectionViewCell
{
    DataTemplate? _template;
    bool _selected;

    public MauiCollectionCell(ObjCRuntime.NativeHandle handle) : base(handle)
    {
        ClipsToBounds = false;
        ContentView.ClipsToBounds = false;
        BackgroundColor = UIColor.Clear;
    }

    public View? MauiView { get; private set; }

    internal void Bind(CollectionViewHandler handler, object? item)
    {
        var template = handler.TemplateFor(item);
        if (MauiView == null || template != _template || template == null)
        {
            Unbind(handler.VirtualView);
            _template = template;
            MauiView = handler.CreateItemView(item, template);
            ContentView.AddSubview(MauiView.ToTvOSPlatform(handler.MauiContext!));
        }
        else
        {
            MauiView.BindingContext = CollectionViewHandler.ContextOf(item);
        }
        SetNeedsLayout();
    }

    internal void Unbind(CollectionView owner)
    {
        if (MauiView == null)
            return;

        if (MauiView.Handler?.PlatformView is UIView platformView)
            platformView.RemoveFromSuperview();
        MauiView.Handler?.DisconnectHandler();
        owner.RemoveLogicalChild(MauiView);
        MauiView = null;
        _template = null;
    }

    internal void UpdateVisualState(bool selected)
    {
        _selected = selected;
        ApplyVisualState();
    }

    void ApplyVisualState()
    {
        if (MauiView == null)
            return;

        if (Focused && VisualStateManager.GoToState(MauiView, "Focused"))
            return;
        VisualStateManager.GoToState(MauiView, _selected ? "Selected" : "Normal");
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        if (MauiView is not IView view)
            return;

        var bounds = ContentView.Bounds;
        view.Measure(bounds.Width, bounds.Height);
        view.Arrange(new Rect(0, 0, bounds.Width, bounds.Height));
    }

    public override void DidUpdateFocus(UIFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
    {
        base.DidUpdateFocus(context, coordinator);

        if (context.NextFocusedView == this)
            TvOSFocusEffect.Animate(this, true, coordinator);
        else if (context.PreviouslyFocusedView == this)
            TvOSFocusEffect.Animate(this, false, coordinator);
        else
            return;

        ApplyVisualState();
    }

    public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (presses.ToArray().Any(p => p.Type == UIPressType.Select))
            UIView.Animate(0.1, () => TvOSTransforms.SetFocusScale(this, TvOSFocusEffect.PressedScaleFor(this)));
        base.PressesBegan(presses, evt);
    }

    public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (presses.ToArray().Any(p => p.Type == UIPressType.Select))
            UIView.Animate(0.15, () => TvOSTransforms.SetFocusScale(this, Focused ? TvOSFocusEffect.FocusedScaleFor(this) : 1));
        base.PressesEnded(presses, evt);
    }

    public override void PressesCancelled(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        UIView.Animate(0.15, () => TvOSTransforms.SetFocusScale(this, Focused ? TvOSFocusEffect.FocusedScaleFor(this) : 1));
        base.PressesCancelled(presses, evt);
    }
}

using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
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
/// The Apple TV app's home layout: many shelves in one native UICollectionView with a compositional layout. Each
/// <see cref="Shelf"/> is a horizontally scrolling section under its title, in its own card shape; an optional
/// <see cref="Header"/> (a <see cref="HeroBanner"/>) sits on top. Every row comes back to the card last focused on
/// it. Bind a hero to <see cref="FocusedMediaItem"/> and it follows the focus.
/// </summary>
[ContentProperty(nameof(Shelves))]
public class ShelfStack : View
{
    public static readonly BindableProperty ShelvesProperty = BindableProperty.Create(nameof(Shelves), typeof(IList<Shelf>), typeof(ShelfStack),
        defaultValueCreator: _ => new ObservableCollection<Shelf>(), propertyChanged: OnShelvesChanged);
    public static readonly BindableProperty HeaderProperty = BindableProperty.Create(nameof(Header), typeof(View), typeof(ShelfStack), propertyChanged: OnHeaderChanged);
    public static readonly BindableProperty ItemMapperProperty = BindableProperty.Create(nameof(ItemMapper), typeof(Func<object, ITvMediaItem>), typeof(ShelfStack));
    public static readonly BindableProperty SelectedCommandProperty = BindableProperty.Create(nameof(SelectedCommand), typeof(ICommand), typeof(ShelfStack));
    public static readonly BindableProperty FocusedItemProperty = BindableProperty.Create(nameof(FocusedItem), typeof(object), typeof(ShelfStack));
    public static readonly BindableProperty FocusedMediaItemProperty = BindableProperty.Create(nameof(FocusedMediaItem), typeof(ITvMediaItem), typeof(ShelfStack));
    public static readonly BindableProperty FocusedShelfProperty = BindableProperty.Create(nameof(FocusedShelf), typeof(Shelf), typeof(ShelfStack));
    public static readonly BindableProperty ItemSpacingProperty = BindableProperty.Create(nameof(ItemSpacing), typeof(double), typeof(ShelfStack), -1d);
    public static readonly BindableProperty ShelfSpacingProperty = BindableProperty.Create(nameof(ShelfSpacing), typeof(double), typeof(ShelfStack), 24d);
    public static readonly BindableProperty GutterProperty = BindableProperty.Create(nameof(Gutter), typeof(double), typeof(ShelfStack), -1d);

    /// <summary>The rows, top to bottom. Adding, removing or changing a shelf (or its items) updates the stack.</summary>
    public IList<Shelf> Shelves
    {
        get => (IList<Shelf>)GetValue(ShelvesProperty);
        set => SetValue(ShelvesProperty, value);
    }

    /// <summary>A view above the first shelf that scrolls with them, e.g. a <see cref="HeroBanner"/>.</summary>
    public View? Header
    {
        get => (View?)GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    /// <summary>Turns items into what the cards show, for shelves without their own mapper.</summary>
    public Func<object, ITvMediaItem>? ItemMapper
    {
        get => (Func<object, ITvMediaItem>?)GetValue(ItemMapperProperty);
        set => SetValue(ItemMapperProperty, value);
    }

    /// <summary>Runs with the item when Select is pressed on a card.</summary>
    public ICommand? SelectedCommand
    {
        get => (ICommand?)GetValue(SelectedCommandProperty);
        set => SetValue(SelectedCommandProperty, value);
    }

    /// <summary>The item whose card has the focus (the last one, once the focus leaves the shelves).</summary>
    public object? FocusedItem
    {
        get => GetValue(FocusedItemProperty);
        private set => SetValue(FocusedItemProperty, value);
    }

    /// <summary>What the focused card shows: bind <see cref="HeroBanner.Item"/> to it so the hero follows the focus.</summary>
    public ITvMediaItem? FocusedMediaItem
    {
        get => (ITvMediaItem?)GetValue(FocusedMediaItemProperty);
        private set => SetValue(FocusedMediaItemProperty, value);
    }

    /// <summary>The shelf the focused card is on.</summary>
    public Shelf? FocusedShelf
    {
        get => (Shelf?)GetValue(FocusedShelfProperty);
        private set => SetValue(FocusedShelfProperty, value);
    }

    public double ItemSpacing
    {
        get => (double)GetValue(ItemSpacingProperty);
        set => SetValue(ItemSpacingProperty, value);
    }

    /// <summary>Extra space between one shelf's cards and the next shelf's title.</summary>
    public double ShelfSpacing
    {
        get => (double)GetValue(ShelfSpacingProperty);
        set => SetValue(ShelfSpacingProperty, value);
    }

    /// <summary>Where titles and first cards start (<see cref="TvTheme.Gutter"/> by default); lay the stack out full width.</summary>
    public double Gutter
    {
        get => (double)GetValue(GutterProperty);
        set => SetValue(GutterProperty, value);
    }

    /// <summary>Select was pressed on a card.</summary>
    public event EventHandler<TvItemEventArgs>? ItemSelected;

    /// <summary>A card took the focus.</summary>
    public event EventHandler<TvItemEventArgs>? ItemFocused;

    /// <summary>Raised when the shelves (or a shelf's settings) change; the handler rebuilds the affected rows.</summary>
    internal event EventHandler<int>? ShelfChanged;

    /// <summary>Moves the focus to card <paramref name="index"/> of shelf <paramref name="shelf"/>. True when it landed.</summary>
    public bool FocusItem(int shelf, int index) => Handler is ShelfStackHandler handler && handler.FocusItem(shelf, index);

    internal double ResolvedGutter => Gutter >= 0 ? Gutter : TvTheme.Current.Gutter;

    internal double ResolvedSpacing => ItemSpacing >= 0 ? ItemSpacing : ShelfMetrics.ItemSpacing;

    internal void SendSelected(TvItemEventArgs args)
    {
        ItemSelected?.Invoke(this, args);
        if (SelectedCommand?.CanExecute(args.Item) == true)
            SelectedCommand.Execute(args.Item);
    }

    internal void SendFocused(TvItemEventArgs args)
    {
        FocusedItem = args.Item;
        FocusedMediaItem = args.Media;
        FocusedShelf = args.Shelf;
        ItemFocused?.Invoke(this, args);
    }

    INotifyCollectionChanged? observedShelves;
    readonly List<Shelf> watched = [];

    static void OnShelvesChanged(BindableObject bindable, object oldValue, object newValue) => ((ShelfStack)bindable).WatchShelves();

    static void OnHeaderChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var stack = (ShelfStack)bindable;
        if (oldValue is View old)
            stack.RemoveLogicalChild(old);
        if (oldValue is HeroBanner oldHero)
            oldHero.UsesActionGuide = true;
        if (newValue is View header)
            stack.AddLogicalChild(header);
        // the stack brings the focus back to the hero's last used action itself (see ShouldMoveIntoHeader)
        if (newValue is HeroBanner hero)
            hero.UsesActionGuide = false;
        stack.ShelfChanged?.Invoke(stack, -1);
    }

    void WatchShelves()
    {
        if (observedShelves != null)
            observedShelves.CollectionChanged -= OnShelvesCollectionChanged;
        observedShelves = Shelves as INotifyCollectionChanged;
        if (observedShelves != null)
            observedShelves.CollectionChanged += OnShelvesCollectionChanged;
        Rewatch();
        ShelfChanged?.Invoke(this, -1);
    }

    void OnShelvesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        Rewatch();
        ShelfChanged?.Invoke(this, -1);
    }

    void Rewatch()
    {
        foreach (var shelf in watched)
            shelf.PropertyChanged -= OnShelfPropertyChanged;
        watched.Clear();
        foreach (var shelf in Shelves ?? [])
        {
            shelf.PropertyChanged += OnShelfPropertyChanged;
            SetInheritedBindingContext(shelf, BindingContext);
            watched.Add(shelf);
        }
    }

    void OnShelfPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is Shelf shelf && e.PropertyName is not nameof(Shelf.RemainingItemsThresholdReachedCommand) and not nameof(Shelf.RemainingItemsThreshold))
            ShelfChanged?.Invoke(this, watched.IndexOf(shelf));
    }

    protected override void OnBindingContextChanged()
    {
        base.OnBindingContextChanged();
        foreach (var shelf in watched)
            SetInheritedBindingContext(shelf, BindingContext);
    }

    public ShelfStack()
    {
        WatchShelves();
    }
}

/// <summary>The stack's collection view: tells its handler after each layout pass (to place the rows' focus guides).</summary>
public class TvShelfStackCollectionView(UICollectionViewLayout layout) : UICollectionView(CGRect.Empty, layout)
{
    public Action? LaidOut { get; set; }
    public Action<UIView?>? FocusMoved { get; set; }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        LaidOut?.Invoke();
    }

    public override void DidUpdateFocus(UIFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
    {
        base.DidUpdateFocus(context, coordinator);
        FocusMoved?.Invoke(context.NextFocusedView);
    }
}

public class ShelfStackHandler() : TvOSViewHandler<ShelfStack, TvShelfStackCollectionView>(Mapper)
{
    public static readonly IPropertyMapper<ShelfStack, ShelfStackHandler> Mapper = new PropertyMapper<ShelfStack, ShelfStackHandler>(ViewMapper)
    {
        [nameof(ShelfStack.Shelves)] = (h, v) => h.Rebuild(),
        [nameof(ShelfStack.Header)] = (h, v) => h.Rebuild(),
        [nameof(ShelfStack.ItemMapper)] = (h, v) => h.Rebuild(),
        [nameof(ShelfStack.ItemSpacing)] = (h, v) => h.Relayout(),
        [nameof(ShelfStack.ShelfSpacing)] = (h, v) => h.Relayout(),
        [nameof(ShelfStack.Gutter)] = (h, v) => h.Relayout(),
    };

    const string HeaderKind = "ShinyTvShelfTitle";

    sealed class Row
    {
        public required Shelf Shelf;
        public readonly List<object?> Items = [];
        public readonly List<ITvMediaItem?> Media = [];
        public INotifyCollectionChanged? Observed;
        public CGSize CellSize;
        public int LastFocused = -1;
        public int ThresholdReachedAt = -1;
        public ShelfFocusGuide? Guide;
    }

    readonly List<Row> rows = [];
    int focusedRow = -1;
    nfloat headerHeight;
    nfloat headerMeasuredFor = -1;

    ShelfStack? Stack => ((IViewHandler)this).VirtualView as ShelfStack;

    bool HasHeader => VirtualView?.Header != null;

    int HeaderSections => HasHeader ? 1 : 0;

    protected override TvShelfStackCollectionView CreatePlatformView()
    {
        // the rows line their cards up with the gutter themselves: no extra title-safe inset
        var layout = new UICollectionViewCompositionalLayout(SectionFor, new UICollectionViewCompositionalLayoutConfiguration { ContentInsetsReference = UIContentInsetsReference.None });
        var collection = new TvShelfStackCollectionView(layout)
        {
            BackgroundColor = UIColor.Clear,
            // rows scrolled out of the stack's bounds stay hidden (it often shares the screen with a hero)
            ClipsToBounds = true,
            ShowsVerticalScrollIndicator = false,
            ShowsHorizontalScrollIndicator = false,
            RemembersLastFocusedIndexPath = true,
            ContentInsetAdjustmentBehavior = UIScrollViewContentInsetAdjustmentBehavior.Never,
        };
        collection.RegisterClassForCell(typeof(TvShelfPosterCell), TvShelfPosterCell.Id);
        collection.RegisterClassForCell(typeof(TvShelfHostCell), TvShelfHostCell.Id);
        collection.RegisterClassForSupplementaryView(typeof(TvShelfHeaderView), new NSString(HeaderKind), TvShelfHeaderView.Id);
        return collection;
    }

    protected override void ConnectHandler(TvShelfStackCollectionView platformView)
    {
        base.ConnectHandler(platformView);
        platformView.DataSource = new StackDataSource(this);
        platformView.Delegate = new StackDelegate(this);
        platformView.LaidOut = PlaceGuides;
        platformView.FocusMoved = OnFocusMoved;
        VirtualView.ShelfChanged += OnShelfChanged;
    }

    protected override void DisconnectHandler(TvShelfStackCollectionView platformView)
    {
        VirtualView.ShelfChanged -= OnShelfChanged;
        ClearRows();
        platformView.LaidOut = null;
        platformView.FocusMoved = null;
        platformView.DataSource = null!;
        platformView.Delegate = null!;
        base.DisconnectHandler(platformView);
    }

    // ── Rows ───────────────────────────────────────────────────────────

    void OnShelfChanged(object? sender, int shelf)
    {
        if (shelf < 0 || shelf >= rows.Count)
        {
            Rebuild();
            return;
        }
        Load(rows[shelf]);
        PlatformView.CollectionViewLayout.InvalidateLayout();
        PlatformView.ReloadSections(NSIndexSet.FromIndex(shelf + HeaderSections));
    }

    void Rebuild()
    {
        ClearRows();
        foreach (var shelf in VirtualView.Shelves ?? [])
        {
            var row = new Row { Shelf = shelf };
            Load(row);
            rows.Add(row);
        }
        headerMeasuredFor = -1;
        Relayout();
    }

    void Relayout()
    {
        PlatformView.CollectionViewLayout.InvalidateLayout();
        PlatformView.ReloadData();
        PlatformView.SetNeedsLayout();
    }

    void Load(Row row)
    {
        if (row.Observed != null)
            row.Observed.CollectionChanged -= OnItemsChanged;
        row.Observed = null;
        row.Items.Clear();
        row.Media.Clear();
        row.ThresholdReachedAt = -1;
        var mapper = row.Shelf.ItemMapper ?? VirtualView.ItemMapper;
        if (row.Shelf.ItemsSource is IEnumerable source)
        {
            foreach (var item in source)
            {
                row.Items.Add(item);
                row.Media.Add(TvMediaItems.Map(item, mapper));
            }
            if (source is INotifyCollectionChanged observable)
            {
                row.Observed = observable;
                observable.CollectionChanged += OnItemsChanged;
            }
        }
        var (titles, subtitles) = ShelfMetrics.TitlesIn(row.Media);
        row.CellSize = ShelfMetrics.CardSize(row.Shelf.Shape, titles, subtitles);
        row.LastFocused = Math.Min(row.LastFocused, row.Items.Count - 1);
    }

    void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        var index = rows.FindIndex(r => ReferenceEquals(r.Observed, sender));
        if (index < 0)
            return;
        var row = rows[index];
        var section = index + HeaderSections;
        var appended = e.Action == NotifyCollectionChangedAction.Add && e.NewItems != null && e.NewStartingIndex == row.Items.Count;
        if (!appended)
        {
            Load(row);
            PlatformView.CollectionViewLayout.InvalidateLayout();
            PlatformView.ReloadSections(NSIndexSet.FromIndex(section));
            return;
        }
        var mapper = row.Shelf.ItemMapper ?? VirtualView.ItemMapper;
        var start = row.Items.Count;
        foreach (var item in e.NewItems!)
        {
            row.Items.Add(item);
            row.Media.Add(TvMediaItems.Map(item, mapper));
        }
        PlatformView.InsertItems(Enumerable.Range(start, row.Items.Count - start).Select(i => NSIndexPath.FromItemSection(i, section)).ToArray());
    }

    void ClearRows()
    {
        foreach (var row in rows)
        {
            if (row.Observed != null)
                row.Observed.CollectionChanged -= OnItemsChanged;
            row.Guide?.Remove();
        }
        rows.Clear();
        focusedRow = -1;
    }

    Row? RowFor(nint section)
    {
        var index = (int)section - HeaderSections;
        return index >= 0 && index < rows.Count ? rows[index] : null;
    }

    // ── Layout ─────────────────────────────────────────────────────────

    NSCollectionLayoutSection? SectionFor(nint section, INSCollectionLayoutEnvironment environment)
    {
        var view = Stack;
        if (view == null)
            return null;
        var width = environment.Container.ContentSize.Width;

        if (HasHeader && section == 0)
        {
            var size = NSCollectionLayoutSize.Create(NSCollectionLayoutDimension.CreateFractionalWidth(1), NSCollectionLayoutDimension.CreateAbsolute(HeaderHeight(width)));
            var headerItem = NSCollectionLayoutItem.Create(size);
            return NSCollectionLayoutSection.Create(NSCollectionLayoutGroup.CreateVertical(size, headerItem));
        }

        var row = RowFor(section);
        var cell = row?.CellSize ?? new CGSize(1, 1);
        var itemSize = NSCollectionLayoutSize.Create(NSCollectionLayoutDimension.CreateAbsolute(cell.Width), NSCollectionLayoutDimension.CreateAbsolute(cell.Height));
        var item = NSCollectionLayoutItem.Create(itemSize);
        var group = NSCollectionLayoutGroup.CreateHorizontal(itemSize, item);
        var layoutSection = NSCollectionLayoutSection.Create(group);
        var gutter = (nfloat)view.ResolvedGutter;
        var pad = (nfloat)ShelfMetrics.FocusPadding;
        layoutSection.OrthogonalScrollingBehavior = UICollectionLayoutSectionOrthogonalScrollingBehavior.ContinuousGroupLeadingBoundary;
        layoutSection.InterGroupSpacing = (nfloat)view.ResolvedSpacing;
        layoutSection.ContentInsets = new NSDirectionalEdgeInsets(pad, gutter, pad + (nfloat)view.ShelfSpacing, gutter);

        if (!string.IsNullOrEmpty(row?.Shelf.Title))
        {
            var titleSize = NSCollectionLayoutSize.Create(NSCollectionLayoutDimension.CreateFractionalWidth(1), NSCollectionLayoutDimension.CreateAbsolute((nfloat)ShelfMetrics.TitleHeight));
            layoutSection.BoundarySupplementaryItems = [NSCollectionLayoutBoundarySupplementaryItem.Create(titleSize, HeaderKind, NSRectAlignment.TopLeading)];
            // the title spans the row; its label starts at the gutter
            layoutSection.SupplementaryContentInsetsReference = UIContentInsetsReference.None;
        }
        return layoutSection;
    }

    nfloat HeaderHeight(nfloat width)
    {
        if (Math.Abs((double)(width - headerMeasuredFor)) < 0.5)
            return headerHeight;
        headerMeasuredFor = width;
        headerHeight = 1;
        if (VirtualView?.Header is IView header && MauiContext != null)
        {
            header.ToTvOSPlatform(MauiContext);
            headerHeight = (nfloat)Math.Max(1, Math.Ceiling(header.Measure((double)width, double.PositiveInfinity).Height));
        }
        return headerHeight;
    }

    public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
    {
        var width = VirtualView.WidthRequest >= 0 ? VirtualView.WidthRequest : double.IsInfinity(widthConstraint) ? 1920 : widthConstraint;
        var height = VirtualView.HeightRequest >= 0 ? VirtualView.HeightRequest : double.IsInfinity(heightConstraint) ? 1080 : heightConstraint;
        return new Size(width, height);
    }

    public override void PlatformArrange(Rect rect)
    {
        base.PlatformArrange(rect);
        if (Math.Abs(rect.Width - (double)headerMeasuredFor) > 0.5)
            PlatformView.CollectionViewLayout.InvalidateLayout();
    }

    // ── Focus memory ───────────────────────────────────────────────────

    // Each row is covered by a focus guide while the focus is elsewhere: moving into a row from another one lands
    // on the card last focused there (the TV app's behaviour) rather than the one geometrically nearest.
    void PlaceGuides()
    {
        var collection = PlatformView;
        var layout = collection.CollectionViewLayout;
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var section = i + HeaderSections;
            if (row.Items.Count == 0 || section >= collection.NumberOfSections())
            {
                row.Guide?.Place(0, 0);
            }
            else
            {
                var first = layout.LayoutAttributesForItem(NSIndexPath.FromItemSection(0, section));
                var title = layout.LayoutAttributesForSupplementaryView(new NSString(HeaderKind), NSIndexPath.FromItemSection(0, section));
                if (first != null)
                {
                    var top = title?.Frame.Y ?? first.Frame.Y;
                    row.Guide ??= new ShelfFocusGuide(collection);
                    row.Guide.Place(top, first.Frame.Bottom - top);
                }
            }
        }
        UpdateGuides(TvFocus.FocusedView);
    }

    void OnFocusMoved(UIView? focused)
    {
        UpdateGuides(focused);
        SettleHeader(focused);
    }

    // The focus engine scrolls only as far as it must to show the focused row, which can leave the header (a hero)
    // half on screen with its top line cut off. Like the TV app, the header is either all there (the first row is
    // focused and fits beneath it) or all gone (a lower row). Checked when the focus moves and again when the focus
    // engine's scroll animation ends.
    NSIndexPath? settlePath;

    void SettleHeader(UIView? focused)
    {
        settlePath = null;
        if (!HasHeader || focused == null || !focused.IsDescendantOfView(PlatformView))
            return;

        UIView? cell = focused;
        while (cell != null && cell is not UICollectionViewCell)
            cell = cell.Superview;
        var path = cell is UICollectionViewCell found ? PlatformView.IndexPathForCell(found) : null;
        if (path == null)
            return;

        settlePath = path;
        // a focus guide's redirect (the hero's action row) lands with no scroll of its own: settle straight away
        if (path.Section == 0)
            SettleHeaderNow();
        else
            ScheduleSettle();
    }

    int settleVersion;

    internal void ScheduleSettle()
    {
        if (settlePath == null)
            return;
        var version = ++settleVersion;
        CoreFoundation.DispatchQueue.MainQueue.DispatchAfter(
            new CoreFoundation.DispatchTime(CoreFoundation.DispatchTime.Now, TimeSpan.FromMilliseconds(300)),
            () =>
            {
                if (version == settleVersion)
                    SettleHeaderNow();
            });
    }

    internal void SettleHeaderNow()
    {
        // read the way that returns null once disconnected: this runs after a delay, by when the page may be gone
        var path = settlePath;
        var view = ((IElementHandler)this).PlatformView as TvShelfStackCollectionView;
        if (path == null || view == null || view.Window == null)
            return;

        var offset = view.ContentOffset.Y;
        var header = headerHeight;
        // the header itself has the focus: all of it shows
        if (path.Section == 0)
        {
            settlePath = null;
            if (offset > 0.5)
                view.SetContentOffset(new CGPoint(view.ContentOffset.X, 0), true);
            return;
        }
        if (offset <= 0.5 || offset >= header - 0.5)
            return;

        // in content coordinates (a cell's own frame is in its row's scroller)
        var row = view.CollectionViewLayout.LayoutAttributesForItem(path);
        var firstRowFits = path.Section == HeaderSections && row != null && row.Frame.Bottom + 40 <= view.Bounds.Height;
        var max = Math.Max(0, view.ContentSize.Height - view.Bounds.Height);
        var target = firstRowFits ? 0 : Math.Min((double)header, (double)max);
        settlePath = null;
        view.SetContentOffset(new CGPoint(view.ContentOffset.X, (nfloat)target), true);
    }

    void UpdateGuides(UIView? focused)
    {
        var inside = focused != null && focused.IsDescendantOfView(PlatformView);
        for (var i = 0; i < rows.Count; i++)
        {
            var guide = rows[i].Guide;
            if (guide != null)
                guide.Target = inside && i == focusedRow ? null : Remembered(i);
        }
    }

    UIView? Remembered(int rowIndex)
    {
        var row = rows[rowIndex];
        var section = rowIndex + HeaderSections;
        var collection = PlatformView;
        if (row.LastFocused >= 0)
        {
            var cell = collection.CellForItem(NSIndexPath.FromItemSection(row.LastFocused, section));
            if (cell != null)
                return cell;
        }
        var visible = collection.IndexPathsForVisibleItems.Where(p => p.Section == section).OrderBy(p => p.Item).FirstOrDefault();
        return visible == null ? null : collection.CellForItem(visible);
    }

    internal bool FocusItem(int shelf, int index)
    {
        if (shelf < 0 || shelf >= rows.Count || index < 0 || index >= rows[shelf].Items.Count)
            return false;
        var collection = PlatformView;
        var path = NSIndexPath.FromItemSection(index, shelf + HeaderSections);
        collection.LayoutIfNeeded();
        // bring the row into view vertically (as little as needed); the row scrolls itself to the focused card
        if (collection.CollectionViewLayout.LayoutAttributesForItem(path) is { } attributes)
            collection.ScrollRectToVisible(new CGRect(0, attributes.Frame.Y - ShelfMetrics.TitleHeight, 1, attributes.Frame.Height + ShelfMetrics.TitleHeight), false);
        collection.LayoutIfNeeded();
        rows[shelf].LastFocused = index;
        var target = collection.CellForItem(path);
        return target != null && TvOSFocusSystem.RequestFocus(target);
    }

    // The rows' focus guides need the remembered card's cell, which a row scrolled far off screen no longer has: the
    // focus engine then picks the geometrically nearest card of the row coming in. Catch that move and send the focus
    // to the remembered card instead, once its row has been scrolled in and its cell exists.
    // the focus engine asks more than once per press: redirect once
    bool redirecting;

    internal bool ShouldMoveFocus(UICollectionViewFocusUpdateContext context)
    {
        var next = context.NextFocusedIndexPath;
        var previous = context.PreviouslyFocusedIndexPath;
        if (next == null || previous == null || next.Section == previous.Section)
            return true;
        if (HasHeader && next.Section == 0)
            return ShouldMoveIntoHeader(context);
        var rowIndex = (int)next.Section - HeaderSections;
        if (rowIndex < 0 || rowIndex >= rows.Count)
            return true;
        var remembered = rows[rowIndex].LastFocused;
        if (remembered < 0 || remembered >= rows[rowIndex].Items.Count || remembered == (int)next.Item)
            return true;

        var fallback = next;
        if (redirecting)
            return false;
        redirecting = true;
        CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() =>
        {
            redirecting = false;
            if (!RevealAndFocus(rowIndex, remembered))
                RevealAndFocus(rowIndex, (int)fallback.Item);
        });
        return false;
    }

    // Up into a hero header lands on the action last used there (Play at first), not whichever is nearest. The
    // hero's own focus guide can't do it here: once the header has scrolled out of view the focus engine won't
    // follow a guide to a control off screen, and the move goes nowhere.
    bool ShouldMoveIntoHeader(UICollectionViewFocusUpdateContext context)
    {
        if (VirtualView?.Header is not HeroBanner hero || hero.PreferredAction?.Handler?.PlatformView is not UIView preferred)
            return true;
        var next = context.NextFocusedView;
        if (next == null || next == preferred || next.IsDescendantOfView(preferred))
            return true;
        if (redirecting)
            return false;
        redirecting = true;
        CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() =>
        {
            redirecting = false;
            var collection = PlatformView;
            if (collection == null)
                return;
            collection.SetContentOffset(new CGPoint(collection.ContentOffset.X, 0), true);
            collection.LayoutIfNeeded();
            if (!TvOSFocusSystem.RequestFocus(preferred) && next.Window != null)
                TvOSFocusSystem.RequestFocus(next);
        });
        return false;
    }

    bool RevealAndFocus(int rowIndex, int index)
    {
        var collection = PlatformView;
        if (collection == null)
            return false;
        var path = NSIndexPath.FromItemSection(index, rowIndex + HeaderSections);
        if (collection.CollectionViewLayout.LayoutAttributesForItem(path) is { } attributes)
            collection.ScrollRectToVisible(new CGRect(0, attributes.Frame.Y - ShelfMetrics.TitleHeight, 1, attributes.Frame.Height + ShelfMetrics.TitleHeight), true);
        collection.LayoutIfNeeded();
        var target = collection.CellForItem(path);
        return target != null && TvOSFocusSystem.RequestFocus(target);
    }

    void ItemFocused(int rowIndex, int index, bool focused)
    {
        if (!focused || rowIndex < 0 || rowIndex >= rows.Count)
            return;
        var row = rows[rowIndex];
        if (index < 0 || index >= row.Items.Count)
            return;
        row.LastFocused = index;
        focusedRow = rowIndex;
        Stack?.SendFocused(new TvItemEventArgs(row.Items[index], row.Media[index], index, row.Shelf));
    }

    void ItemSelected(int rowIndex, int index)
    {
        if (rowIndex < 0 || rowIndex >= rows.Count)
            return;
        var row = rows[rowIndex];
        if (index >= 0 && index < row.Items.Count)
            Stack?.SendSelected(new TvItemEventArgs(row.Items[index], row.Media[index], index, row.Shelf));
    }

    void WillDisplay(NSIndexPath path)
    {
        var rowIndex = (int)path.Section - HeaderSections;
        if (rowIndex < 0 || rowIndex >= rows.Count)
            return;
        var row = rows[rowIndex];
        var threshold = row.Shelf.RemainingItemsThreshold;
        if (threshold < 0 || row.Items.Count == 0)
            return;
        if (path.Item >= row.Items.Count - 1 - threshold && row.ThresholdReachedAt != row.Items.Count)
        {
            row.ThresholdReachedAt = row.Items.Count;
            // after the collection's layout pass: items added from the handler can then be inserted
            var shelf = row.Shelf;
            CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(shelf.SendThresholdReached);
        }
    }

    // ── UIKit plumbing ─────────────────────────────────────────────────

    UICollectionViewCell GetCell(UICollectionView collection, NSIndexPath path)
    {
        if (HasHeader && path.Section == 0)
        {
            var host = (TvShelfHostCell)collection.DequeueReusableCell(TvShelfHostCell.Id, path);
            if (MauiContext != null)
                host.Show(VirtualView.Header, MauiContext);
            return host;
        }

        var cell = (TvShelfPosterCell)collection.DequeueReusableCell(TvShelfPosterCell.Id, path);
        var rowIndex = (int)path.Section - HeaderSections;
        var index = (int)path.Item;
        var row = RowFor(path.Section);
        if (row != null && index < row.Items.Count)
            cell.Bind(row.Media[index], row.Shelf.Shape, row.Shelf.ResolvedTitlesOnlyWhenFocused, () => ItemSelected(rowIndex, index), f => ItemFocused(rowIndex, index, f));
        return cell;
    }

    UICollectionReusableView GetSupplementary(UICollectionView collection, NSString kind, NSIndexPath path)
    {
        var header = (TvShelfHeaderView)collection.DequeueReusableSupplementaryView(kind, TvShelfHeaderView.Id, path);
        header.Label.Text = RowFor(path.Section)?.Shelf.Title;
        header.Leading = (nfloat)(Stack?.ResolvedGutter ?? TvTheme.Current.Gutter);
        header.SetNeedsLayout();
        return header;
    }

    sealed class StackDataSource(ShelfStackHandler handler) : UICollectionViewDataSource
    {
        readonly WeakReference<ShelfStackHandler> owner = new(handler);

        public override nint NumberOfSections(UICollectionView collectionView) =>
            owner.TryGetTarget(out var h) ? h.rows.Count + h.HeaderSections : 0;

        public override nint GetItemsCount(UICollectionView collectionView, nint section)
        {
            if (!owner.TryGetTarget(out var h))
                return 0;
            if (h.HasHeader && section == 0)
                return 1;
            return h.RowFor(section)?.Items.Count ?? 0;
        }

        public override UICollectionViewCell GetCell(UICollectionView collectionView, NSIndexPath indexPath) =>
            owner.TryGetTarget(out var h)
                ? h.GetCell(collectionView, indexPath)
                : (UICollectionViewCell)collectionView.DequeueReusableCell(TvShelfPosterCell.Id, indexPath);

        public override UICollectionReusableView GetViewForSupplementaryElement(UICollectionView collectionView, NSString elementKind, NSIndexPath indexPath) =>
            owner.TryGetTarget(out var h)
                ? h.GetSupplementary(collectionView, elementKind, indexPath)
                : (UICollectionReusableView)collectionView.DequeueReusableSupplementaryView(elementKind, TvShelfHeaderView.Id, indexPath);
    }

    sealed class StackDelegate(ShelfStackHandler handler) : UICollectionViewDelegate
    {
        readonly WeakReference<ShelfStackHandler> owner = new(handler);

        // the shelf cells take the focus (their TVUIKit cards render it); the header's own controls take it there
        public override bool CanFocusItem(UICollectionView collectionView, NSIndexPath indexPath) =>
            owner.TryGetTarget(out var h) && !(h.HasHeader && indexPath.Section == 0);

        public override void ItemSelected(UICollectionView collectionView, NSIndexPath indexPath)
        {
            collectionView.DeselectItem(indexPath, false);
            (collectionView.CellForItem(indexPath) as TvShelfCell)?.SelectAction?.Invoke();
        }

        public override void WillDisplayCell(UICollectionView collectionView, UICollectionViewCell cell, NSIndexPath indexPath)
        {
            if (owner.TryGetTarget(out var h))
                h.WillDisplay(indexPath);
        }

        public override bool ShouldUpdateFocus(UICollectionView collectionView, UICollectionViewFocusUpdateContext context) =>
            !owner.TryGetTarget(out var h) || h.ShouldMoveFocus(context);

        // the focus engine's scroll to the focused row (it raises no end event): settle once scrolling stops
        public override void Scrolled(UIScrollView scrollView)
        {
            if (owner.TryGetTarget(out var h))
                h.ScheduleSettle();
        }
    }
}

using System.Collections.Specialized;
using System.Collections;
using CoreGraphics;
using Foundation;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.TvOS.Handlers;
using UIKit;
using VirtualizedGridView = Shiny.Maui.Controls.VirtualizedGrid.VirtualizedGrid;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// Shiny's <c>VirtualizedGrid</c> on Apple TV, ported from its iOS handler: a compositional UICollectionView layout with
/// self-sizing rows, optional groups with (sticky) headers, and a Load More footer. Cells are recycled, focusable and
/// lift; the footer's button is reachable with the remote. Select raises ItemSelected, and ItemVisible / ItemHidden /
/// LoadMoreRequested follow the scrolling (each with its command).
/// </summary>
public class TvVirtualizedGridHandler() : TvOSViewHandler<VirtualizedGridView, UICollectionView>(Mapper)
{
    public static readonly IPropertyMapper<VirtualizedGridView, TvVirtualizedGridHandler> Mapper =
        new PropertyMapper<VirtualizedGridView, TvVirtualizedGridHandler>(ViewMapper)
        {
            [nameof(VirtualizedGridView.ItemsSource)] = (h, v) => h.TrackSource(),
            [nameof(VirtualizedGridView.ItemTemplate)] = (h, v) => h.Reload(),
            [nameof(VirtualizedGridView.ItemTemplateSelector)] = (h, v) => h.Reload(),
            [nameof(VirtualizedGridView.ColumnCount)] = (h, v) => h.Relayout(),
            [nameof(VirtualizedGridView.LandscapeColumnCount)] = (h, v) => h.Relayout(),
            [nameof(VirtualizedGridView.PortraitColumnCount)] = (h, v) => h.Relayout(),
            [nameof(VirtualizedGridView.IsGroupingEnabled)] = (h, v) => h.Relayout(),
            [nameof(VirtualizedGridView.GroupHeaderTemplate)] = (h, v) => h.Relayout(),
            [nameof(VirtualizedGridView.HasStickyHeaders)] = (h, v) => h.Relayout(),
            [nameof(VirtualizedGridView.CellPadding)] = (h, v) => h.Relayout(),
            [nameof(VirtualizedGridView.ItemSpacing)] = (h, v) => h.Relayout(),
            [nameof(VirtualizedGridView.ShowLoadMoreButton)] = (h, v) => h.Relayout(),
            [nameof(VirtualizedGridView.LoadMoreButtonTemplate)] = (h, v) => h.Relayout(),
        };

    static readonly NSString HeaderKind = new("UICollectionElementKindSectionHeader");
    static readonly NSString FooterKind = new("UICollectionElementKindSectionFooter");

    List<Section> sections = [];
    int loadMoreAt = -1;
    IDisposable? changes;

    sealed record Section(object? Key, List<object> Items);

    protected override UICollectionView CreatePlatformView()
    {
        var collection = new UICollectionView(CGRect.Empty, CreateLayout())
        {
            BackgroundColor = UIColor.Clear,
            ClipsToBounds = true,
            RemembersLastFocusedIndexPath = true,
            ShowsVerticalScrollIndicator = false,
        };
        collection.RegisterClassForCell(typeof(TvAdaptedCell), TvAdaptedCell.ReuseId);
        collection.RegisterClassForSupplementaryView(typeof(TvAdaptedSupplementaryView), HeaderKind, TvAdaptedSupplementaryView.ReuseId);
        collection.RegisterClassForSupplementaryView(typeof(TvAdaptedSupplementaryView), FooterKind, TvAdaptedSupplementaryView.ReuseId);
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
        var width = VirtualView.WidthRequest >= 0 ? VirtualView.WidthRequest : double.IsInfinity(widthConstraint) ? 1920 : widthConstraint;
        var height = VirtualView.HeightRequest >= 0 ? VirtualView.HeightRequest : double.IsInfinity(heightConstraint) ? 1080 : heightConstraint;
        return new Size(width, height);
    }

    // a TV is always landscape
    int Columns => Math.Max(1, VirtualView.LandscapeColumnCount ?? VirtualView.ColumnCount);

    UICollectionViewCompositionalLayout CreateLayout() => new((sectionIndex, environment) =>
    {
        var grid = VirtualView;
        var columns = Columns;
        var spacing = (nfloat)grid.ItemSpacing;
        var padding = grid.CellPadding;
        var focus = CollectionViewHandler.FocusInset;

        var item = NSCollectionLayoutItem.Create(NSCollectionLayoutSize.Create(
            NSCollectionLayoutDimension.CreateFractionalWidth(1f / columns),
            NSCollectionLayoutDimension.CreateEstimated(200)));
        item.ContentInsets = new NSDirectionalEdgeInsets((nfloat)padding.Top, (nfloat)padding.Left, (nfloat)padding.Bottom, (nfloat)padding.Right);

        var group = NSCollectionLayoutGroup.CreateHorizontal(
            NSCollectionLayoutSize.Create(NSCollectionLayoutDimension.CreateFractionalWidth(1f), NSCollectionLayoutDimension.CreateEstimated(200)),
            item, columns);
        group.InterItemSpacing = NSCollectionLayoutSpacing.CreateFixed(spacing);

        var section = NSCollectionLayoutSection.Create(group);
        section.InterGroupSpacing = spacing;
        // room for a focused cell to grow without being clipped
        section.ContentInsets = new NSDirectionalEdgeInsets((nfloat)focus.Top, (nfloat)focus.Left, (nfloat)focus.Bottom, (nfloat)focus.Right);

        var supplementary = new List<NSCollectionLayoutBoundarySupplementaryItem>();
        if (grid.IsGroupingEnabled && sectionIndex < sections.Count && sections[(int)sectionIndex].Key != null)
        {
            var header = NSCollectionLayoutBoundarySupplementaryItem.Create(
                NSCollectionLayoutSize.Create(NSCollectionLayoutDimension.CreateFractionalWidth(1f), NSCollectionLayoutDimension.CreateEstimated(72)),
                HeaderKind, NSRectAlignment.Top);
            header.PinToVisibleBounds = grid.HasStickyHeaders;
            header.ZIndex = 2;
            supplementary.Add(header);
        }
        if (grid.ShowLoadMoreButton && sectionIndex == sections.Count - 1)
        {
            supplementary.Add(NSCollectionLayoutBoundarySupplementaryItem.Create(
                NSCollectionLayoutSize.Create(NSCollectionLayoutDimension.CreateFractionalWidth(1f), NSCollectionLayoutDimension.CreateEstimated(120)),
                FooterKind, NSRectAlignment.Bottom));
        }
        if (supplementary.Count > 0)
            section.BoundarySupplementaryItems = supplementary.ToArray();
        return section;
    });

    void Reload()
    {
        sections = BuildSections();
        loadMoreAt = -1;
        PlatformView.ReloadData();
    }

    // Shiny's own ItemsSource subscription can't run on tvOS (see ShinyCollectionChanges); groups rebuild on any change
    void TrackSource()
    {
        changes?.Dispose();
        changes = ShinyCollectionChanges.Track(VirtualView, _ => Reload());
        Reload();
    }

    void Relayout()
    {
        sections = BuildSections();
        PlatformView.SetCollectionViewLayout(CreateLayout(), false);
        PlatformView.ReloadData();
    }

    List<Section> BuildSections()
    {
        var items = AdaptedItems.List(VirtualView);
        if (!VirtualView.IsGroupingEnabled)
            return [new Section(null, items)];

        // as Shiny's iOS head: groupings and nested lists become sections
        var result = new List<Section>();
        foreach (var item in items)
        {
            if (item is IGrouping<object, object> grouping)
                result.Add(new Section(grouping.Key, grouping.ToList()));
            else if (item is IEnumerable enumerable and not string)
                result.Add(new Section(item, enumerable.Cast<object>().ToList()));
        }
        return result;
    }

    int FlatIndex(NSIndexPath path)
    {
        var index = 0;
        for (var i = 0; i < path.Section && i < sections.Count; i++)
            index += sections[i].Items.Count;
        return index + (int)path.Row;
    }

    object? ItemAt(NSIndexPath path) =>
        path.Section < sections.Count && path.Row < sections[(int)path.Section].Items.Count
            ? sections[(int)path.Section].Items[(int)path.Row]
            : null;

    View CreateHeader(object key)
    {
        if (VirtualView.GroupHeaderTemplate?.CreateContent() is View templated)
        {
            templated.BindingContext = key;
            return templated;
        }
        var tv = TvTheme.Current;
        return new Label
        {
            Text = key.ToString(),
            FontSize = tv.SubtitleSize,
            FontAttributes = FontAttributes.Bold,
            TextColor = tv.TextPrimary,
            Padding = new Thickness(CollectionViewHandler.FocusInset.Left, 16),
            BackgroundColor = tv.Background.WithAlpha(0.92f),
        };
    }

    View CreateLoadMore()
    {
        var grid = VirtualView;
        if (grid.LoadMoreButtonTemplate?.CreateContent() is View templated)
            return templated;

        var button = new Button
        {
            Text = "Load More",
            FontSize = TvTheme.Current.BodySize,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            Padding = new Thickness(48, 18),
            Margin = new Thickness(0, 24),
        };
        button.Clicked += (_, _) =>
        {
            grid.IsLoadingMore = true;
            ShinyCollectionEvents.RaiseLoadMoreRequested(grid);
            grid.IsLoadingMore = false;
        };
        return button;
    }

    sealed class DataSource(TvVirtualizedGridHandler handler) : UICollectionViewDataSource
    {
        readonly WeakReference<TvVirtualizedGridHandler> owner = new(handler);

        public override nint NumberOfSections(UICollectionView collectionView) =>
            owner.TryGetTarget(out var h) ? h.sections.Count : 0;

        public override nint GetItemsCount(UICollectionView collectionView, nint section) =>
            owner.TryGetTarget(out var h) && section < h.sections.Count ? h.sections[(int)section].Items.Count : 0;

        public override UICollectionViewCell GetCell(UICollectionView collectionView, NSIndexPath indexPath)
        {
            var cell = (TvAdaptedCell)collectionView.DequeueReusableCell(TvAdaptedCell.ReuseId, indexPath);
            cell.SelfSizing = true;
            if (owner.TryGetTarget(out var h) && h.ItemAt(indexPath) is { } item && h.MauiContext != null)
            {
                cell.Bind(h.VirtualView, h.MauiContext, item);
                ShinyCollectionEvents.RaiseItemVisible(h.VirtualView, item, h.FlatIndex(indexPath));
            }
            return cell;
        }

        public override UICollectionReusableView GetViewForSupplementaryElement(UICollectionView collectionView, NSString elementKind, NSIndexPath indexPath)
        {
            var view = (TvAdaptedSupplementaryView)collectionView.DequeueReusableSupplementaryView(elementKind, TvAdaptedSupplementaryView.ReuseId, indexPath);
            if (!owner.TryGetTarget(out var h) || h.MauiContext == null)
                return view;

            if (elementKind.ToString() == HeaderKind.ToString() && indexPath.Section < h.sections.Count && h.sections[(int)indexPath.Section].Key is { } key)
            {
                if (view.MauiView != null && view.MauiView.ClassId == "header")
                {
                    view.MauiView.BindingContext = key;
                    if (view.MauiView is Label label && h.VirtualView.GroupHeaderTemplate == null)
                        label.Text = key.ToString();
                }
                else
                {
                    var header = h.CreateHeader(key);
                    header.ClassId = "header";
                    view.Show(h.VirtualView, h.MauiContext, header);
                }
            }
            else if (elementKind.ToString() == FooterKind.ToString() && view.MauiView?.ClassId != "loadmore")
            {
                var footer = h.CreateLoadMore();
                footer.ClassId = "loadmore";
                view.Show(h.VirtualView, h.MauiContext, footer);
            }
            return view;
        }
    }

    sealed class Delegate(TvVirtualizedGridHandler handler) : UICollectionViewDelegate
    {
        readonly WeakReference<TvVirtualizedGridHandler> owner = new(handler);

        public override bool CanFocusItem(UICollectionView collectionView, NSIndexPath indexPath) => true;

        public override void ItemSelected(UICollectionView collectionView, NSIndexPath indexPath)
        {
            collectionView.DeselectItem(indexPath, false);
            if (owner.TryGetTarget(out var h) && h.ItemAt(indexPath) is { } item)
                AdaptedItems.Activate(h.VirtualView, item, h.FlatIndex(indexPath), (collectionView.CellForItem(indexPath) as TvAdaptedCell)?.MauiView);
        }

        public override void CellDisplayingEnded(UICollectionView collectionView, UICollectionViewCell cell, NSIndexPath indexPath)
        {
            if (owner.TryGetTarget(out var h) && h.ItemAt(indexPath) is { } item)
                ShinyCollectionEvents.RaiseItemHidden(h.VirtualView, item, h.FlatIndex(indexPath));
        }

        public override void WillDisplayCell(UICollectionView collectionView, UICollectionViewCell cell, NSIndexPath indexPath)
        {
            // with a Load More button the list waits for it instead
            if (!owner.TryGetTarget(out var h) || h.VirtualView.ShowLoadMoreButton)
                return;
            var total = h.sections.Sum(s => s.Items.Count);
            AdaptedItems.CheckLoadMore(h.VirtualView, h.FlatIndex(indexPath), total, ref h.loadMoreAt, () => h.sections.Sum(s => s.Items.Count));
        }
    }
}

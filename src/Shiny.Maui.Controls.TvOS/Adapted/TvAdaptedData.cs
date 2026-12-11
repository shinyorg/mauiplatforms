using System.Runtime.CompilerServices;
using CoreAnimation;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Platform.TvOS;
using Shiny.Maui.Controls.Dialogs;
using Shiny.Maui.Controls.Tree;
using UIKit;
using DataGridView = Shiny.Maui.Controls.DataGrid.DataGrid;

namespace Shiny.Maui.Controls.TvOS;

static partial class TvAdaptedAreas
{
    static partial void AdaptData(IView view)
    {
        switch (view)
        {
            // rows get a platter and a gentle grow, a header keeps the focus through a sort, and Play/Pause on a
            // header opens its filter (the ▾ glyph is too small to be a focus stop)
            case DataGridView grid:
                TvDataGrids.Attach(grid);
                break;

            case Grid part when TvAdaptedTree.HasTap(part) && TvAdaptedTree.Ancestor<DataGridView>(part) is { } grid && TvDataGrids.IsHeaderPart(grid, part):
                TvDataGrids.AttachHeader(grid, part);
                break;

            // a tree row is one focus stop: Select selects (and opens or closes a folder), Right opens, Left closes
            // or goes up to the parent
            case Border row when TvAdaptedTree.HasTap(row) && row.Parent is Grid && TvAdaptedTree.Ancestor<TreeView>(row) is { } tree:
                TvTrees.AttachRow(tree, row);
                break;
        }
    }
}

/// <summary>Small tree helpers for the adapters.</summary>
static class TvAdaptedTree
{
    public static bool HasTap(View view) => view.GestureRecognizers.OfType<TapGestureRecognizer>().Any();

    public static T? Ancestor<T>(Element element) where T : Element
    {
        for (var parent = element.Parent; parent != null; parent = parent.Parent)
        {
            if (parent is T found)
                return found;
        }
        return null;
    }

    public static bool IsWithin(Element element, Element ancestor)
    {
        for (var parent = element.Parent; parent != null; parent = parent.Parent)
        {
            if (ReferenceEquals(parent, ancestor))
                return true;
        }
        return false;
    }

    public static IDialogService? Dialogs =>
        IPlatformApplication.Current?.Services.GetService(typeof(IDialogService)) as IDialogService;

    /// <summary>Runs <paramref name="action"/> once the current focus update and layout pass are over.</summary>
    public static void Later(Action action, int milliseconds = 60) =>
        Microsoft.Maui.Controls.Application.Current?.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(milliseconds), action);
}

/// <summary>
/// A soft rounded platter drawn behind a focused row's content (a layer under its subviews), the way tvOS lists show
/// the focused row. It leaves the row's own background (selection, stripes) untouched.
/// </summary>
static class TvFocusPlatter
{
    static readonly ConditionalWeakTable<UIView, CALayer> Layers = new();

    public static void Set(UIView view, bool on, double alpha = 0.18, double radius = 12)
    {
        if (!Layers.TryGetValue(view, out var layer))
        {
            if (!on)
                return;
            layer = new CALayer();
            Layers.Add(view, layer);
            view.Layer.InsertSublayer(layer, 0);
        }
        CATransaction.Begin();
        CATransaction.DisableActions = !on;
        layer.Frame = view.Bounds;
        layer.CornerRadius = (nfloat)radius;
        layer.BackgroundColor = UIColor.White.ColorWithAlpha((nfloat)alpha).CGColor;
        layer.Opacity = on ? 1 : 0;
        CATransaction.Commit();
    }

    public static void Set(VisualElement view, bool on, double alpha = 0.18, double radius = 12)
    {
        if (view.Handler?.PlatformView is UIView platform)
            Set(platform, on, alpha, radius);
    }
}

/// <summary>
/// Shiny's DataGrid on Apple TV. Its rows are a CollectionView (each row a cell the remote lands on, Select selects)
/// and its sortable headers are tappable views (Select sorts). On TV: the focused row gets a platter and grows a
/// little instead of the full lift, the focused header a brighter platter; sorting rebuilds the header row, so the
/// focus is put back on the header that was sorted; and Play/Pause on a header opens Shiny's filter menu for that
/// column (its ▾ glyph is a few points wide), with the focus held in the menu and Menu closing it.
/// </summary>
static class TvDataGrids
{
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "headerGrid")]
    static extern ref Grid HeaderGrid(DataGridView grid);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "collection")]
    static extern ref CollectionView Collection(DataGridView grid);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "filterPopup")]
    static extern ref Border FilterPopup(DataGridView grid);

    static readonly ConditionalWeakTable<DataGridView, GridFocus> Grids = new();

    static readonly TvOSFocusStyle RowStyle = new() { Kind = TvOSFocusKind.Scale, FocusedScale = 1.02f, PressedScale = 1.0f };

    public static bool IsHeaderPart(DataGridView grid, Grid part) => TvAdaptedTree.IsWithin(part, HeaderGrid(grid));

    public static void Attach(DataGridView grid)
    {
        if (Grids.TryGetValue(grid, out _))
            return;
        Grids.Add(grid, new GridFocus(grid));

        var popup = FilterPopup(grid);
        IDisposable? trap = null;
        popup.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(VisualElement.IsVisible))
                return;
            if (popup.IsVisible && trap == null)
            {
                Enlarge(popup);
                TvAdaptedTree.Later(() =>
                {
                    trap ??= TvFocusTrap.Activate(popup, () =>
                    {
                        popup.IsVisible = false;
                        return true;
                    });
                }, 120);
            }
            else if (!popup.IsVisible)
            {
                trap?.Dispose();
                trap = null;
            }
        };
    }

    // Shiny sizes the filter menu for a phone (250 wide, 13 pt buttons)
    static void Enlarge(Border popup)
    {
        popup.WidthRequest = 560;
        popup.Padding = new Thickness(28);
        foreach (var element in AdaptedTree.Descendants(popup))
        {
            switch (element)
            {
                case Button button:
                    button.FontSize = TvTheme.Current.CaptionSize;
                    button.Padding = new Thickness(28, 12);
                    break;
                case Label label:
                    label.FontSize = TvTheme.Current.BodySize;
                    break;
                case Entry entry:
                    entry.FontSize = TvTheme.Current.CaptionSize;
                    break;
                case Picker picker:
                    picker.FontSize = TvTheme.Current.CaptionSize;
                    break;
            }
        }
        if (popup.Content is VerticalStackLayout stack)
            stack.Spacing = 18;
    }

    public static void AttachHeader(DataGridView grid, Grid part)
    {
        TvFocus.SetEffect(part, TvFocusEffect.None);
        TvRemotePresses.Take(part, button => button == RemoteButton.PlayPause && FilterGlyph(part) != null, _ =>
        {
            if (FilterGlyph(part) is not { } glyph)
                return;
            foreach (var tap in glyph.GestureRecognizers.OfType<TapGestureRecognizer>().ToArray())
                tap.SendTapped(glyph);
        });
    }

    // the header cell is Shiny's header layout: the sortable part, then a strip of glyphs (▾ filter first)
    static Label? FilterGlyph(Grid part) =>
        part.Parent is Layout cell
            ? cell.Children.OfType<Layout>().Where(c => !ReferenceEquals(c, part))
                .SelectMany(strip => strip.Children.OfType<Label>())
                .FirstOrDefault(l => l.Text == "▾" && TvAdaptedTree.HasTap(l))
            : null;

    sealed class GridFocus
    {
        readonly WeakReference<DataGridView> grid;
        WeakReference<UIView>? platter;
        WeakReference<UIView>? header;
        int headerIndex = -1;

        public GridFocus(DataGridView grid)
        {
            this.grid = new WeakReference<DataGridView>(grid);
            TvFocus.Moved += OnMoved;
        }

        List<Grid> HeaderParts(DataGridView view) =>
            AdaptedTree.Descendants(HeaderGrid(view)).OfType<Grid>().Where(TvAdaptedTree.HasTap).ToList();

        void OnMoved()
        {
            if (!grid.TryGetTarget(out var view))
            {
                TvFocus.Moved -= OnMoved;
                return;
            }
            if (view.Handler?.PlatformView is not UIView root)
                return;

            StyleRows(view);

            if (platter != null && platter.TryGetTarget(out var old))
                TvFocusPlatter.Set(old, false);
            platter = null;

            var focused = TvFocus.FocusedView;
            var parts = HeaderParts(view);
            var index = focused == null ? -1 : parts.FindIndex(p => ReferenceEquals(p.Handler?.PlatformView, focused));

            // a sort rebuilt the header row under the focus: put it back on the same column
            var lost = header != null && header.TryGetTarget(out var was) && was.Window == null;
            if (lost && headerIndex >= 0 && headerIndex < parts.Count && index != headerIndex && (focused == null || index >= 0))
            {
                var target = parts[headerIndex];
                header = null;
                TvAdaptedTree.Later(() => TvFocus.Focus(target), 30);
                return;
            }

            if (focused == null || !focused.IsDescendantOfView(root))
                return;

            if (index >= 0)
            {
                header = new WeakReference<UIView>(focused);
                headerIndex = index;
                TvFocusPlatter.Set(focused, true, 0.28, 10);
                platter = new WeakReference<UIView>(focused);
                return;
            }

            header = null;
            headerIndex = -1;
            if (focused is UICollectionViewCell cell)
            {
                var row = cell.ContentView.Subviews.FirstOrDefault() ?? cell.ContentView;
                TvFocusPlatter.Set(row, true, 0.16, 12);
                platter = new WeakReference<UIView>(row);
            }
        }

        // a full lift on a full-width row pushes into the rows around it: rows grow a little instead
        static void StyleRows(DataGridView view)
        {
            var list = Collection(view)?.Handler?.PlatformView as UIView;
            var collection = list as UICollectionView ?? TvFocus.Descendants(list).OfType<UICollectionView>().FirstOrDefault();
            if (collection == null)
                return;
            foreach (var cell in collection.VisibleCells)
                TvOSFocusEffect.SetStyle(cell, RowStyle);
        }
    }
}

/// <summary>
/// Shiny's TreeView on Apple TV. Each row has two taps, the row (selection) and a small chevron (expand); on TV the row
/// is the one focus stop: Select selects it and opens or closes a folder, Right opens a folder, Left closes it (or
/// goes up to the parent row). Shiny rebuilds the rows on every expand and collapse, so the focus is put back on the
/// row that was toggled.
/// </summary>
static class TvTrees
{
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "HasChildren")]
    static extern bool HasChildren(TreeView tree, object item);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "ToggleExpand")]
    static extern void ToggleExpand(TreeView tree, TreeNode node);

    static readonly ConditionalWeakTable<Border, object> Rows = new();

    public static void AttachRow(TreeView tree, Border row)
    {
        if (Rows.TryGetValue(row, out _) || row.Parent is not Grid rowView)
            return;
        Rows.Add(row, new object());

        // the chevron is a second, tiny focus stop: Select and Right/Left on the row do its job
        if (row.Content is Grid inner)
        {
            foreach (var chevron in inner.Children.OfType<Grid>().Where(TvAdaptedTree.HasTap))
                chevron.InputTransparent = true;
        }

        Microsoft.Maui.Controls.Shapes.RoundRectangle shape = new() { CornerRadius = 12 };
        row.StrokeShape = shape;

        // Select: Shiny's row tap selects first, then a folder opens or closes
        row.GestureRecognizers.Add(new TapGestureRecognizer
        {
            Command = new Command(() =>
            {
                if (NodeOf(tree, rowView) is { } node && HasChildren(tree, node.Item))
                    Toggle(tree, node);
            }),
        });

        TvRemotePresses.Take(rowView, button => NodeOf(tree, rowView) is { } node && button switch
        {
            RemoteButton.Right => !node.IsExpanded && HasChildren(tree, node.Item),
            RemoteButton.Left => node.IsExpanded || node.Parent != null,
            _ => false,
        }, button =>
        {
            if (NodeOf(tree, rowView) is not { } node)
                return;
            if (button == RemoteButton.Right || node.IsExpanded)
                Toggle(tree, node);
            else if (node.Parent is { } parent)
                FocusRow(tree, parent.Item);
        });
    }

    static TreeNode? NodeOf(TreeView tree, Grid rowView) => rowView.BindingContext is { } item ? tree.FindNode(item) : null;

    static void Toggle(TreeView tree, TreeNode node)
    {
        ToggleExpand(tree, node);
        TvAdaptedTree.Later(() => FocusRow(tree, node.Item));
    }

    static void FocusRow(TreeView tree, object item)
    {
        var row = AdaptedTree.Descendants(tree).OfType<Border>()
            .FirstOrDefault(b => b.Parent is Grid g && ReferenceEquals(g.BindingContext, item) && TvAdaptedTree.HasTap(b));
        if (row != null)
            TvFocus.Focus(row);
    }
}

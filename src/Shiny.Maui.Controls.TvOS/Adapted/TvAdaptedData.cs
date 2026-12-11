using System.Runtime.CompilerServices;
using CoreAnimation;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Platform.TvOS;
using Shiny.Maui.Controls.Dialogs;
using Shiny.Maui.Controls.Tree;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

static partial class TvAdaptedAreas
{
    static partial void AdaptData(IView view)
    {
        switch (view)
        {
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

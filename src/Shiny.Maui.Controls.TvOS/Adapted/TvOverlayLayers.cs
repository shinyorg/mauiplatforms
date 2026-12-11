using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// Shiny's page layers on Apple TV. Shiny puts toasts, dialogs, confetti, the progress line, tooltips and its other
/// overlays in full-page layers above the page's content (<c>PageOverlay.GetOrCreateLayer</c>: input transparent,
/// children not, z-index 8400 and up). The tvOS backend leaves an input-transparent layout hit-testable (so its children
/// still get input), and the focus engine treats a hit-testable view on top as occluding everything under it: with a
/// confetti layer on the page (any <c>Confetti.Trigger</c> prepares one) or a toast up, the remote could no longer move
/// the focus (UIFocusDebugger: "The item is being visually occluded by ... TvOSContainerView").
/// </summary>
/// <remarks>
/// A layer takes user interaction only while something in it takes input - a dialog's buttons or text field, a
/// snackbar's action. Confetti, the progress line and plain toasts never do.
/// </remarks>
static class TvOverlayLayers
{
    /// <summary>The lowest z-index Shiny gives a page layer (<c>PageOverlay.Layers.TabBar</c>, internal in 3.1.1).</summary>
    public const int MinimumZ = 8_400;

    static readonly ConditionalWeakTable<Layout, object> Attached = new();

    public static void Attach(Layout layer)
    {
        if (Attached.TryGetValue(layer, out _))
            return;
        Attached.Add(layer, new object());
        layer.DescendantAdded += (_, _) => Update(layer);
        // once the view has actually left the layer
        layer.DescendantRemoved += (_, _) => layer.Dispatcher.Dispatch(() => Update(layer));
        layer.HandlerChanged += (_, _) => Update(layer);
        Update(layer);
    }

    static void Update(Layout layer)
    {
        if (layer.Handler?.PlatformView is UIView view)
            view.UserInteractionEnabled = TakesInput(layer);
    }

    /// <summary>The z-index of the layer AutoCompleteEntry floats its suggestions in (<c>PageOverlay.Layers.AutoComplete</c>).</summary>
    const int AutoCompleteZ = 8_650;

    // the suggestion list's rows are tappable labels: its layer takes input while the list is in it
    static bool TakesInput(Layout layer) =>
        (layer.ZIndex == AutoCompleteZ && layer.Children.Count > 0) ||
        AdaptedTree.Descendants(layer).Any(e => e is Button or ImageButton or ShinyButton or InputView or SearchBar or Picker);
}

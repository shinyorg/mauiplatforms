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
/// snackbar's action, a floating toolbar's tappable items. Confetti, the progress line, plain toasts and tooltip
/// bubbles (which never take the focus on TV) don't.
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

    static readonly ConditionalWeakTable<Layout, Func<bool>> ExtraInput = new();

    /// <summary>
    /// Makes <paramref name="layer"/> take input while <paramref name="when"/> is true, for chrome whose focus stops
    /// aren't buttons (a walkthrough's Next and Skip links are tappable labels). Call <see cref="Refresh"/> when it changes.
    /// </summary>
    public static void TakeInputWhile(Layout layer, Func<bool> when)
    {
        ExtraInput.AddOrUpdate(layer, when);
        Update(layer);
    }

    public static void Refresh(Layout layer) => Update(layer);

    static void Update(Layout layer)
    {
        if (layer.Handler?.PlatformView is UIView view)
            view.UserInteractionEnabled = TakesInput(layer);
    }

    /// <summary>The z-index of the layer AutoCompleteEntry floats its suggestions in (<c>PageOverlay.Layers.AutoComplete</c>).</summary>
    const int AutoCompleteZ = 8_650;

    // the suggestion list's rows are tappable labels: its layer takes input while the list is in it
    static bool TakesInput(Layout layer) =>
        (ExtraInput.TryGetValue(layer, out var when) && when()) ||
        (layer.ZIndex == AutoCompleteZ && layer.Children.Count > 0) ||
        AdaptedTree.Descendants(layer).Any(e => e is Button or ImageButton or ShinyButton or InputView or SearchBar or Picker || IsTappable(e));

    // a tappable view the user can reach (a toolbar item); a tooltip bubble's tap and Shiny's full-page catchers
    // (BoxViews) are not focus stops on TV
    static bool IsTappable(Element element) =>
        element is View { InputTransparent: false } view and not BoxView and not TooltipBubble &&
        view.GestureRecognizers.OfType<TapGestureRecognizer>().Any() &&
        !Ancestors(view).Any(a => a is TooltipBubble);

    static IEnumerable<Element> Ancestors(Element element)
    {
        for (var parent = element.Parent; parent != null; parent = parent.Parent)
            yield return parent;
    }
}

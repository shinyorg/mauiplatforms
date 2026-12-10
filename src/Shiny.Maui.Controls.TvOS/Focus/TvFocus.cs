using CoreFoundation;
using Foundation;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.TvOS;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>How a focusable view shows the remote's focus.</summary>
public enum TvFocusEffect
{
    /// <summary>tvOS's lift: grow and cast a deeper shadow (the default).</summary>
    Lift,
    /// <summary>Grow, no shadow.</summary>
    Scale,
    /// <summary>A glow in <see cref="TvFocus.GlowColorProperty"/> (the theme's accent by default), without growing.</summary>
    Glow,
    /// <summary>Grow and glow.</summary>
    LiftGlow,
    /// <summary>Nothing built in: the view's "Focused" visual state shows focus.</summary>
    None,
}

/// <summary>
/// The remote's focus from MAUI: attached properties that style how a view takes focus, and helpers to move,
/// query and follow it.
/// </summary>
public static class TvFocus
{
    // ── Attached properties ──────────────────────────────────────────────

    public static readonly BindableProperty EffectProperty = BindableProperty.CreateAttached(
        "Effect", typeof(TvFocusEffect), typeof(TvFocus), TvFocusEffect.Lift, propertyChanged: OnStyleChanged);

    public static readonly BindableProperty ScaleProperty = BindableProperty.CreateAttached(
        "Scale", typeof(double), typeof(TvFocus), -1d, propertyChanged: OnStyleChanged);

    public static readonly BindableProperty GlowColorProperty = BindableProperty.CreateAttached(
        "GlowColor", typeof(Color), typeof(TvFocus), null, propertyChanged: OnStyleChanged);

    /// <summary>Puts the remote's focus on this view when it's first shown (once per load).</summary>
    public static readonly BindableProperty IsPreferredProperty = BindableProperty.CreateAttached(
        "IsPreferred", typeof(bool), typeof(TvFocus), false, propertyChanged: OnPreferredChanged);

    public static TvFocusEffect GetEffect(BindableObject view) => (TvFocusEffect)view.GetValue(EffectProperty);
    public static void SetEffect(BindableObject view, TvFocusEffect value) => view.SetValue(EffectProperty, value);
    public static double GetScale(BindableObject view) => (double)view.GetValue(ScaleProperty);
    public static void SetScale(BindableObject view, double value) => view.SetValue(ScaleProperty, value);
    public static Color? GetGlowColor(BindableObject view) => (Color?)view.GetValue(GlowColorProperty);
    public static void SetGlowColor(BindableObject view, Color? value) => view.SetValue(GlowColorProperty, value);
    public static bool GetIsPreferred(BindableObject view) => (bool)view.GetValue(IsPreferredProperty);
    public static void SetIsPreferred(BindableObject view, bool value) => view.SetValue(IsPreferredProperty, value);

    static readonly BindableProperty StyleTrackedProperty = BindableProperty.CreateAttached(
        "StyleTracked", typeof(bool), typeof(TvFocus), false);

    static void OnStyleChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (bindable is not VisualElement element)
            return;
        if (!(bool)element.GetValue(StyleTrackedProperty))
        {
            element.SetValue(StyleTrackedProperty, true);
            element.HandlerChanged += (_, _) => ApplyStyle(element);
        }
        ApplyStyle(element);
    }

    static void ApplyStyle(VisualElement element)
    {
        if (element.Handler?.PlatformView is not UIView platformView)
            return;

        var style = StyleFor(element);
        TvOSFocusEffect.SetStyle(platformView, style);

        // inside a CollectionView the cell is what takes focus: it gets the style once the item is in a cell
        DispatchQueue.MainQueue.DispatchAsync(() =>
        {
            for (var parent = platformView.Superview; parent != null; parent = parent.Superview)
            {
                if (parent is UICollectionViewCell cell)
                {
                    TvOSFocusEffect.SetStyle(cell, style);
                    return;
                }
            }
        });
    }

    internal static TvOSFocusStyle StyleFor(BindableObject element)
    {
        var scale = GetScale(element);
        return new TvOSFocusStyle
        {
            Kind = GetEffect(element) switch
            {
                TvFocusEffect.Scale => TvOSFocusKind.Scale,
                TvFocusEffect.Glow => TvOSFocusKind.Glow,
                TvFocusEffect.LiftGlow => TvOSFocusKind.LiftGlow,
                TvFocusEffect.None => TvOSFocusKind.None,
                _ => TvOSFocusKind.Lift,
            },
            FocusedScale = scale > 0 ? (float)scale : (float)TvTheme.Current.FocusScale,
            PressedScale = scale > 0 ? (float)(1 + (scale - 1) / 3) : TvOSFocusEffect.PressedScale,
            GlowColor = TvTheme.ToUI(GetGlowColor(element) ?? TvTheme.Current.Accent).CGColor,
        };
    }

    static void OnPreferredChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (bindable is not VisualElement element || newValue is not true)
            return;

        element.Loaded += OnPreferredLoaded;
        if (element.IsLoaded)
            OnPreferredLoaded(element, EventArgs.Empty);
    }

    static void OnPreferredLoaded(object? sender, EventArgs e)
    {
        if (sender is not VisualElement element || !GetIsPreferred(element))
            return;
        // after the page's own first focus update
        DispatchQueue.MainQueue.DispatchAfter(new DispatchTime(DispatchTime.Now, TimeSpan.FromMilliseconds(150)), () => Focus(element));
    }

    // ── Helpers ──────────────────────────────────────────────────────────

    /// <summary>The view the focus engine is on.</summary>
    public static UIView? FocusedView =>
        UIApplication.SharedApplication.ConnectedScenes.ToArray().OfType<UIWindowScene>().FirstOrDefault()?.FocusSystem?.FocusedItem as UIView;

    static NSObject? observer;
    static event Action? moved;

    /// <summary>Raised after every focus move anywhere in the app, once the move is over.</summary>
    public static event Action? Moved
    {
        add
        {
            observer ??= NSNotificationCenter.DefaultCenter.AddObserver(UIFocusUpdateContext.DidUpdateNotification, _ => moved?.Invoke());
            moved += value;
        }
        remove => moved -= value;
    }

    /// <summary>Whether the focus is on <paramref name="view"/> or inside it.</summary>
    public static bool IsWithin(VisualElement view)
    {
        var focused = FocusedView;
        return focused != null && view.Handler?.PlatformView is UIView platform && focused.IsDescendantOfView(platform);
    }

    /// <summary>Moves the focus to <paramref name="view"/> (or the nearest focusable view in or around it). True when it landed.</summary>
    public static bool Focus(VisualElement view) =>
        view.Handler?.PlatformView is UIView platform && TvOSFocusSystem.RequestFocus(platform);

    /// <summary>Focuses item <paramref name="index"/> of a CollectionView, scrolling it into view first.</summary>
    public static bool FocusItem(CollectionView collection, int index)
    {
        var target = ItemView(collection, index);
        return target != null && TvOSFocusSystem.RequestFocus(target);
    }

    /// <summary>Item <paramref name="index"/>'s cell of a CollectionView, scrolled into view; the list itself when it has no such item.</summary>
    public static UIView? ItemView(CollectionView collection, int index)
    {
        var platform = collection.Handler?.PlatformView as UIView;
        var list = platform as UICollectionView ?? Descendants(platform).OfType<UICollectionView>().FirstOrDefault();
        if (list == null)
            return null;

        UIView target = list;
        if (index >= 0 && index < list.NumberOfItemsInSection(0))
        {
            var path = NSIndexPath.FromItemSection(index, 0);
            list.ScrollToItem(path, UICollectionViewScrollPosition.CenteredVertically | UICollectionViewScrollPosition.CenteredHorizontally, false);
            list.LayoutIfNeeded();
            target = list.CellForItem(path) ?? target;
        }
        return target;
    }

    internal static IEnumerable<UIView> Descendants(UIView? view) =>
        view == null ? [] : view.Subviews.SelectMany(x => new[] { x }.Concat(Descendants(x)));
}

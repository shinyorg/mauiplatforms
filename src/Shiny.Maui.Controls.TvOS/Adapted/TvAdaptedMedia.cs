using System.Runtime.CompilerServices;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Shiny.Controls.MotionIcons;
using Shiny.Maui.Controls.Media;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

static partial class TvAdaptedAreas
{
    static partial void AdaptMedia(IView view)
    {
        switch (view)
        {
            // Left / Right flip the covers, the centre cover lifts while the cover flow has the focus
            case CoverFlowView covers:
                TvCoverFlows.Attach(covers);
                break;

            // a hover-triggered motion icon plays while it (or the card it sits in) has the focus
            case MotionIconView icon:
                TvMotionIcons.Attach(icon);
                break;

            // the photo strip picks from the photo library (TvMediaPicker); Apple TV has no camera
            case MediaPickerButton picker:
                TvMediaPicker.Attach(picker);
                break;

            // the full-screen viewer (the photo strip's, or a tapped thumbnail's) keeps the focus; Menu closes it
            case ImageViewer viewer:
                TvImageViewers.Attach(viewer);
                break;
        }
    }
}

/// <summary>
/// Shiny's <see cref="CoverFlowView"/> on the Siri Remote. It is one focus stop (its tap selects the centre cover);
/// while it has the focus Left and Right go to the previous and next cover (Shiny's <c>Previous()</c> and
/// <c>Next()</c>, so <c>PositionChanged</c> fires) instead of moving the focus, and Select picks the centre cover. The
/// whole stage no longer lifts: the centre cover grows and glows instead, as a focused poster does.
/// </summary>
static class TvCoverFlows
{
    const double FocusedScale = 1.08;

    static readonly ConditionalWeakTable<CoverFlowView, object> Attached = new();
    static readonly ConditionalWeakTable<CoverFlowView, FocusWatcher> Watchers = new();
    static readonly Shadow Glow = new() { Brush = new SolidColorBrush(Colors.White), Radius = 40, Opacity = 0.45f, Offset = new Point(0, 0) };

    public static void Attach(CoverFlowView covers)
    {
        if (Attached.TryGetValue(covers, out _))
            return;
        Attached.Add(covers, new object());

        TvFocus.SetEffect(covers, TvFocusEffect.None);

        var focused = false;
        View? lifted = null;
        void Lift()
        {
            var centre = focused ? CentreItem(covers) : null;
            if (ReferenceEquals(centre, lifted))
                return;
            if (lifted != null)
                Show(lifted, false);
            lifted = centre;
            if (lifted != null)
                Show(lifted, true);
        }
        // the covers glide for AnimationDuration; the one that ends in the centre lifts once they settle
        void LiftWhenSettled()
        {
            Lift();
            covers.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(Math.Max(0, covers.AnimationDuration) + 60), Lift);
        }

        Watchers.AddOrUpdate(covers, new FocusWatcher(covers, isFocused =>
        {
            focused = isFocused;
            Lift();
        }));
        covers.PositionChanged += (_, _) => LiftWhenSettled();

        TvRemotePresses.Take(
            covers,
            button => button is RemoteButton.Left or RemoteButton.Right && covers.IsEnabled,
            button =>
            {
                if (button == RemoteButton.Left)
                    covers.Previous();
                else
                    covers.Next();
                LiftWhenSettled();
            });
    }

    /// <summary>
    /// The item view of the cover in the centre: Shiny's stage holds a slot per realized cover (a layout with the
    /// item view first), each moved sideways by TranslationX; the centre one is moved least.
    /// </summary>
    static View? CentreItem(CoverFlowView covers)
    {
        if (covers.Content is not Layout root || root.Children.FirstOrDefault() is not Layout stage)
            return null;
        return stage.Children
            .OfType<Layout>()
            .Where(slot => slot.IsVisible && slot.Children.Count > 0)
            .OrderBy(slot => Math.Abs(slot.TranslationX))
            .Select(slot => slot.Children[0] as View)
            .FirstOrDefault();
    }

    static readonly ConditionalWeakTable<View, Shadow?> RestingShadows = new();

    static void Show(View item, bool on)
    {
        if (!RestingShadows.TryGetValue(item, out _))
            RestingShadows.Add(item, item.Shadow);
        RestingShadows.TryGetValue(item, out var resting);
        item.Shadow = on ? Glow : resting!;
        var scale = on ? FocusedScale : 1;
        if (UIAccessibility.IsReduceMotionEnabled)
            item.Scale = scale;
        else
            _ = item.ScaleToAsync(scale, 200, Easing.CubicOut);
    }
}

/// <summary>
/// Shiny's <see cref="MotionIconView"/> on Apple TV. A Hover trigger (part of the default) waits for a pointer the
/// TV doesn't have; here it plays while the icon has the focus, or the card or button it sits in does, and finishes
/// its cycle when the focus moves on. Press works as is: a pressable icon is a focus stop and Select plays it. A
/// focused icon of its own grows and turns white.
/// </summary>
static class TvMotionIcons
{
    static readonly ConditionalWeakTable<MotionIconView, FocusWatcher> Watchers = new();

    public static void Attach(MotionIconView icon)
    {
        if (!icon.Trigger.HasFlag(MotionTrigger.Hover) || Watchers.TryGetValue(icon, out _))
            return;
        var source = FocusSource(icon);
        var own = ReferenceEquals(source, icon);
        if (own && !icon.IsSet(TvFocus.EffectProperty))
        {
            // a bare icon is a small transparent canvas: a lift barely shows, so it grows and turns white instead
            TvFocus.SetEffect(icon, TvFocusEffect.Scale);
            TvFocus.SetScale(icon, 1.3);
        }
        Color? resting = null;
        Watchers.Add(icon, new FocusWatcher(source, focused =>
        {
            if (own)
            {
                if (focused)
                {
                    resting = icon.Color;
                    icon.Color = Colors.White;
                }
                else
                {
                    icon.Color = resting;
                }
            }
            if (focused)
                icon.Loop();
            else
                icon.StopAtCycleEnd();
        }));
    }

    // the icon itself when it takes the focus (it does when pressable), else the nearest ancestor that does
    static VisualElement FocusSource(MotionIconView icon)
    {
        for (Element? element = icon; element != null; element = element.Parent)
        {
            if (element is Button or ImageButton || element is View view && view.GestureRecognizers.OfType<TapGestureRecognizer>().Any())
                return (VisualElement)element;
        }
        return icon;
    }
}

/// <summary>
/// Shiny's <see cref="ImageViewer"/> on Apple TV (also the viewer MediaPickerButton opens on a photo): while its
/// full-screen overlay is up the focus stays in it (its close, previous / next and edit buttons) and Menu closes it,
/// instead of the focus wandering to the page underneath and Menu leaving the app.
/// </summary>
static class TvImageViewers
{
    static readonly ConditionalWeakTable<ImageViewer, IDisposable?[]> Traps = new();

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "overlayGrid")]
    static extern ref Grid Overlay(ImageViewer viewer);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "closeView")]
    static extern ref View CloseView(ImageViewer viewer);

    public static void Attach(ImageViewer viewer)
    {
        if (Traps.TryGetValue(viewer, out _))
            return;
        var slot = new IDisposable?[1];
        Traps.Add(viewer, slot);
        viewer.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != ImageViewer.IsOpenProperty.PropertyName)
                return;
            slot[0]?.Dispose();
            slot[0] = null;
            if (!viewer.IsOpen)
                return;
            // Shiny's close button is a 40pt phone glyph: grown for the sofa, about its top-right corner
            var close = CloseView(viewer);
            if (close != null && !close.IsSet(VisualElement.ScaleProperty))
            {
                close.AnchorX = 1;
                close.AnchorY = 0;
                close.Scale = 1.8;
            }
            // the overlay is in the page's layer (with its native view) by the time IsOpen reads true
            slot[0] = TvFocusTrap.Activate(Overlay(viewer), () =>
            {
                viewer.IsOpen = false;
                return true;
            });
        };
    }
}

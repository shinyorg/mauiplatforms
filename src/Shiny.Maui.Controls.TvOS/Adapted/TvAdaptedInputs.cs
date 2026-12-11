using System.Runtime.CompilerServices;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using UIKit;
using ShinySlider = Shiny.Maui.Controls.Slider;

namespace Shiny.Maui.Controls.TvOS;

static partial class TvAdaptedAreas
{
    static partial void AdaptInputs(IView view)
    {
        switch (view)
        {
            // Left / Right (Up / Down when vertical) step a focused slider; its thumb grows while it has the focus
            case ShinySlider slider:
                TvSliders.Attach(slider);
                break;

            // the same for a range, with Select switching which thumb moves
            case RangeSlider range:
                TvSliders.Attach(range);
                break;
        }
    }
}

/// <summary>
/// Shiny's Slider and RangeSlider on the Siri Remote. Both are a track with a pan and a tap, which the remote has no
/// way to aim. While the slider has the focus, Left and Right (Up and Down for a vertical slider) move the value one
/// step (Shiny's <c>Step</c>, the next mark when it snaps to marks, else a twentieth of the range), going through
/// Shiny's own tap path so its events and commands fire. A RangeSlider moves one thumb at a time; Select switches to
/// the other one. The thumb that moves grows and glows, and the sizes default to 10-foot ones.
/// </summary>
static class TvSliders
{
    const double FocusedThumbScale = 1.5;

    static readonly ConditionalWeakTable<VisualElement, object> Attached = new();

    // ── Slider ──────────────────────────────────────────────────────────

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "thumb")]
    static extern ref Border SliderThumb(ShinySlider slider);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "rootLayout")]
    static extern ref AbsoluteLayout SliderTrack(ShinySlider slider);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "TapAtPercent")]
    static extern void TapAtPercent(ShinySlider slider, double percent);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_AllMarks")]
    static extern IEnumerable<SliderMark> AllMarks(ShinySlider slider);

    public static void Attach(ShinySlider slider)
    {
        if (Attached.TryGetValue(slider, out _))
            return;
        Attached.Add(slider, new object());

        Default(slider, ShinySlider.ThumbSizeProperty, 34d);
        Default(slider, ShinySlider.TrackHeightProperty, 8d);
        Default(slider, ShinySlider.TooltipFontSizeProperty, 24d);

        // the thumb shows the focus, not the whole track lifting
        TvFocus.SetEffect(SliderTrack(slider), TvFocusEffect.None);
        var thumb = SliderThumb(slider);
        Watch(slider, focused => Highlight(thumb, focused));

        int Direction(RemoteButton button) => (button, slider.Orientation == SliderOrientation.Vertical) switch
        {
            (RemoteButton.Right, false) or (RemoteButton.Up, true) => 1,
            (RemoteButton.Left, false) or (RemoteButton.Down, true) => -1,
            _ => 0,
        };
        TvRemotePresses.Take(slider, button => Direction(button) != 0 && slider.IsEnabled && slider.Maximum > slider.Minimum, button =>
        {
            var target = NextValue(slider, Direction(button));
            TapAtPercent(slider, (target - slider.Minimum) / (slider.Maximum - slider.Minimum));
        });
    }

    static double NextValue(ShinySlider slider, int direction)
    {
        var value = slider.Value;
        var marks = AllMarks(slider).Where(m => m.IsVisible).Select(m => m.Value).ToList();
        if (slider.SnapToMarks && marks.Count > 0)
        {
            var next = direction > 0
                ? marks.Where(m => m > value + 1e-9).DefaultIfEmpty(slider.Maximum).Min()
                : marks.Where(m => m < value - 1e-9).DefaultIfEmpty(slider.Minimum).Max();
            return Math.Clamp(next, slider.Minimum, slider.Maximum);
        }
        return Math.Clamp(value + direction * StepOf(slider.Step, slider.Minimum, slider.Maximum), slider.Minimum, slider.Maximum);
    }

    // ── RangeSlider ─────────────────────────────────────────────────────

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "lowerThumb")]
    static extern ref Border LowerThumb(RangeSlider range);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "upperThumb")]
    static extern ref Border UpperThumb(RangeSlider range);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "trackLayout")]
    static extern ref AbsoluteLayout RangeTrack(RangeSlider range);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "TapAtPercent")]
    static extern void TapAtPercent(RangeSlider range, double percent, bool isUpper);

    public static void Attach(RangeSlider range)
    {
        if (Attached.TryGetValue(range, out _))
            return;
        Attached.Add(range, new object());

        Default(range, RangeSlider.ThumbSizeProperty, 34d);
        Default(range, RangeSlider.TrackHeightProperty, 8d);
        Default(range, RangeSlider.TooltipFontSizeProperty, 24d);

        TvFocus.SetEffect(RangeTrack(range), TvFocusEffect.None);
        var lower = LowerThumb(range);
        var upper = UpperThumb(range);
        var upperActive = false;
        var focused = false;
        void Show()
        {
            Highlight(lower, focused && !upperActive);
            Highlight(upper, focused && upperActive);
        }
        Watch(range, isFocused =>
        {
            focused = isFocused;
            Show();
        });

        var takes = new[] { RemoteButton.Left, RemoteButton.Right, RemoteButton.Select };
        TvRemotePresses.Take(RangeTrack(range), button => takes.Contains(button) && range.IsEnabled && range.Maximum > range.Minimum, button =>
        {
            if (button == RemoteButton.Select)
            {
                upperActive = !upperActive;
                Show();
                return;
            }
            var direction = button == RemoteButton.Right ? 1 : -1;
            var current = upperActive ? range.UpperValue : range.LowerValue;
            var target = Math.Clamp(current + direction * StepOf(range.Step, range.Minimum, range.Maximum), range.Minimum, range.Maximum);
            TapAtPercent(range, (target - range.Minimum) / (range.Maximum - range.Minimum), upperActive);
        });
    }

    // ── shared ──────────────────────────────────────────────────────────

    static double StepOf(double step, double minimum, double maximum) => step > 0 ? step : (maximum - minimum) / 20;

    static void Default(BindableObject view, BindableProperty property, object value)
    {
        if (!view.IsSet(property))
            view.SetValue(property, value);
    }

    static readonly ConditionalWeakTable<VisualElement, FocusWatcher> Watchers = new();

    static void Watch(VisualElement view, Action<bool> changed) => Watchers.AddOrUpdate(view, new FocusWatcher(view, changed));

    static readonly Shadow Glow = new() { Brush = new SolidColorBrush(Colors.White), Radius = 18, Opacity = 0.7f, Offset = new Point(0, 0) };
    static readonly ConditionalWeakTable<Border, Shadow?> RestingShadows = new();

    static void Highlight(Border thumb, bool on)
    {
        if (!RestingShadows.TryGetValue(thumb, out _))
            RestingShadows.Add(thumb, thumb.Shadow);
        RestingShadows.TryGetValue(thumb, out var resting);
        thumb.Shadow = on ? Glow : resting!;
        var scale = on ? FocusedThumbScale : 1;
        if (UIAccessibility.IsReduceMotionEnabled)
            thumb.Scale = scale;
        else
            _ = thumb.ScaleToAsync(scale, 150, Easing.CubicOut);
    }
}


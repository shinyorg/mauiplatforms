using System.Runtime.CompilerServices;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Shiny.Maui.Controls.Pickers;
using FloatingPanelView = Shiny.Maui.Controls.FloatingPanel.FloatingPanel;

namespace Shiny.Maui.Controls.TvOS;

static partial class TvAdaptedAreas
{
    static partial void AdaptPickers(IView view)
    {
        switch (view)
        {
            // the duration sheet at 10-foot sizes (its focus and Menu come with the FloatingPanel adapter)
            case DurationPicker duration:
                TvPickers.Attach(duration);
                break;

            // date, time and date-time range popups keep the focus while open; Menu cancels
            case RangePickerBase range:
                TvPickers.Attach(range);
                break;
        }
    }
}

/// <summary>
/// Shiny's pickers on the Siri Remote.
/// </summary>
/// <remarks>
/// <para>
/// DurationPicker opens a FloatingPanel with two system pickers (Select on one opens the tvOS list of hours or
/// minutes) and Cancel / Done. The FloatingPanel adapter traps the focus in it and makes Menu cancel; here the sheet
/// gets 10-foot type, taller rows and title-safe gutters each time it opens.
/// </para>
/// <para>
/// DateRangePicker, TimeRangePicker and DateTimeRangePicker open a popup card over a scrim in a page layer. The card
/// carries an empty tap (so a touch on it doesn't reach the scrim), which made the whole card one big focus stop on
/// TV; it is dropped. While the popup is open the focus is trapped in the card, starting on the first day or time,
/// and Menu cancels (Shiny's <c>Cancel()</c>: no change). The focus goes back to the field when it closes.
/// </para>
/// </remarks>
static class TvPickers
{
    static readonly ConditionalWeakTable<VisualElement, object> Attached = new();

    // ── DurationPicker ──────────────────────────────────────────────────

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "panel")]
    static extern ref FloatingPanelView? DurationPanel(DurationPicker picker);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "tapArea")]
    static extern ref Border DurationField(DurationPicker picker);

    public static void Attach(DurationPicker picker)
    {
        if (!Attached.TryAdd(picker, new object()))
            return;

        // Shiny's tap creates the sheet (the first time), sets its content and opens it in one go; the sheet sizes
        // itself to that content as it opens, so the content is restyled the moment it is set, before the open.
        // These run just before and just after Shiny's tap.
        var before = new TapGestureRecognizer();
        before.Tapped += (_, _) =>
        {
            opening = picker;
            if (DurationPanel(picker) is { } panel)
                WatchSheet(panel);
            else if (HostOf(picker) is { } host)
                host.ChildAdded += OnSheetAdded;
        };
        var after = new TapGestureRecognizer();
        after.Tapped += (_, _) =>
        {
            opening = null;
            if (HostOf(picker) is { } host)
                host.ChildAdded -= OnSheetAdded;
        };
        var gestures = DurationField(picker).GestureRecognizers;
        gestures.Insert(0, before);
        gestures.Add(after);
    }

    static DurationPicker? opening;
    static readonly ConditionalWeakTable<FloatingPanelView, object> WatchedSheets = new();

    static void OnSheetAdded(object? sender, ElementEventArgs e)
    {
        if (e.Element is FloatingPanelView panel)
            WatchSheet(panel);
    }

    static void WatchSheet(FloatingPanelView panel)
    {
        if (!WatchedSheets.TryAdd(panel, new object()))
            return;
        panel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FloatingPanelView.PanelContent) && opening != null && panel.PanelContent is VerticalStackLayout popup)
                StyleDurationSheet(panel, popup);
        };
    }

    // where Shiny looks for it: the ShinyContentPage's host, or an OverlayHost beside one of the picker's ancestors
    static Layout? HostOf(Element picker)
    {
        for (var element = picker.Parent; element != null; element = element.Parent)
        {
            if (element is ShinyContentPage page)
                return page.OverlayHost;
            if (element is Layout layout && layout.Children.OfType<Shiny.Maui.Controls.FloatingPanel.OverlayHost>().FirstOrDefault() is { } host)
                return host;
        }
        return null;
    }

    static void StyleDurationSheet(FloatingPanelView panel, VerticalStackLayout popup)
    {
        var tv = TvTheme.Current;
        panel.PanelCornerRadius = 32;

        // Shiny fits the sheet to its content by measuring it at the panel's width, which is 0 (so 400) the first
        // time it opens: the sheet came out twice as tall, then shrank under its title. The TV sheet's height is known.
        var height = tv.HeadlineSize * 1.3 + 86 + 80 + 28 * 2 + 36 + tv.TopGutter + 50;
        panel.FitContent = false;
        panel.Detents.Clear();
        panel.Detents.Add(new DetentValue(Math.Clamp(height / 1080, 0.2, 0.9)));

        popup.Padding = new Thickness(tv.Gutter * 2, 36, tv.Gutter * 2, tv.TopGutter);
        popup.Spacing = 28;
        foreach (var element in AdaptedTree.Descendants(popup))
        {
            switch (element)
            {
                case Label { Parent: VerticalStackLayout } title:
                    title.FontSize = tv.HeadlineSize;
                    break;
                case Label unit:
                    unit.FontSize = tv.BodySize;
                    break;
                case Picker wheel:
                    wheel.FontSize = tv.SubtitleSize;
                    wheel.HeightRequest = 86;
                    break;
                case Button button:
                    button.FontSize = tv.BodySize;
                    button.HeightRequest = 80;
                    break;
                case Grid grid:
                    grid.ColumnSpacing = 24;
                    break;
            }
        }
    }

    // ── RangePickerBase ─────────────────────────────────────────────────

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_PopupCard")]
    static extern View? PopupCard(RangePickerBase picker);

    static readonly ConditionalWeakTable<RangePickerBase, IDisposable> Traps = new();

    public static void Attach(RangePickerBase picker)
    {
        if (!Attached.TryAdd(picker, new object()))
            return;

        picker.Opened += (_, _) =>
        {
            if (PopupCard(picker) is not { } card)
                return;

            // the card's empty tap only shields the scrim from touches: on TV it made the card a focus stop
            card.GestureRecognizers.Clear();
            Release(picker);
            TvRangePopups.Style(picker, card);
            Traps.Add(picker, TvFocusTrap.Activate(card, () =>
            {
                picker.Cancel();
                return true;
            }));
        };
        picker.Closed += (_, _) =>
        {
            Release(picker);
            // the first open re-parents the page's content (Shiny's overlay root), so the field the trap remembers
            // may be gone: put the focus back on the picker's field
            picker.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(150), () =>
            {
                if (!TvFocus.IsWithin(picker))
                    TvFocus.Focus(picker);
            });
        };
    }

    static void Release(RangePickerBase picker)
    {
        if (!Traps.TryGetValue(picker, out var trap))
            return;
        Traps.Remove(picker);
        trap.Dispose();
    }
}

/// <summary>
/// The range pickers' popup card at 10-foot sizes, and where the focus goes as a range is picked: a time picker moves
/// from the start column to the end column to Apply, a date picker moves to Apply once both days are picked, and a
/// month change keeps the focus on the arrow that changed it (Shiny rebuilds the month and its arrows).
/// </summary>
static class TvRangePopups
{
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "applyButton")]
    static extern ref Button? ApplyButton(RangePickerBase picker);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "startColumn")]
    static extern ref VerticalStackLayout? StartColumn(TimeRangePicker picker);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "endColumn")]
    static extern ref VerticalStackLayout? EndColumn(TimeRangePicker picker);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "draftEnd")]
    static extern ref TimeOnly? DraftEnd(TimeRangePicker picker);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "calendar")]
    static extern ref DateRangeCalendar? Calendar(DateRangePicker picker);

    const double DayCircle = 58;

    public static void Style(RangePickerBase picker, View card)
    {
        if (card is Border border)
        {
            border.Padding = new Thickness(36, 28);
            border.MaximumWidthRequest = picker is DateRangePicker { Months: > 1 } dates ? 700 * dates.Months : 760;
        }

        // Shiny rebuilds parts of the popup as the draft changes (the time columns, a month): restyle what it adds
        var queued = false;
        card.DescendantAdded += (_, _) =>
        {
            if (queued)
                return;
            queued = true;
            card.Dispatcher.Dispatch(() =>
            {
                queued = false;
                StyleAll(picker, card);
            });
        };
        StyleAll(picker, card);

        if (picker is DateRangePicker datePicker && Calendar(datePicker) is { } calendar)
        {
            // the card hugs the calendar, which hugs its smallest days
            calendar.WidthRequest = 620 * Math.Max(1, datePicker.Months) + 24 * (Math.Max(1, datePicker.Months) - 1);
            calendar.RangeSelected += (_, _) => FocusSoon(card, () => ApplyButton(picker));
            calendar.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(DateRangeCalendar.DisplayMonth))
                    KeepOnArrow(card);
            };
        }
    }

    static readonly ConditionalWeakTable<Element, object> Styled = new();

    static void StyleAll(RangePickerBase picker, View card)
    {
        var tv = TvTheme.Current;
        foreach (var element in AdaptedTree.Descendants(card).Where(e => !Styled.TryGetValue(e, out _)).ToList())
        {
            Styled.Add(element, new object());
            switch (element)
            {
                // a day: a grid holding the range band (two boxes) and the day's circle
                case Grid day when IsDayCell(day):
                    day.HeightRequest = DayCircle + 8;
                    day.MinimumWidthRequest = DayCircle + 6;
                    LightDay(day);
                    break;
                case Border { WidthRequest: > 0 and < 50 } circle when circle.Parent is Grid g && IsDayCell(g):
                    circle.WidthRequest = DayCircle;
                    circle.HeightRequest = DayCircle;
                    circle.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = DayCircle / 2 };
                    break;

                // a time row
                case Border { BindingContext: TimeOnly } row:
                    row.Padding = new Thickness(20, 12);
                    if (picker is TimeRangePicker times)
                        FollowTimeRow(times, card, row);
                    break;

                // the time columns' grid asks for a phone width
                case Grid { WidthRequest: 300 } columns:
                    columns.WidthRequest = 680;
                    columns.ColumnSpacing = 28;
                    break;

                // a month's header (arrows and title) and the weekday row
                case Grid { HeightRequest: 44 } header:
                    header.HeightRequest = 72;
                    if (header.ColumnDefinitions.Count == 3)
                    {
                        header.ColumnDefinitions[0].Width = new GridLength(72);
                        header.ColumnDefinitions[2].Width = new GridLength(72);
                    }
                    break;
                case Label { HeightRequest: 20 } weekday:
                    weekday.HeightRequest = 34;
                    weekday.FontSize = tv.CaptionSize;
                    break;

                case Button button:
                    button.FontSize = tv.BodySize;
                    button.HeightRequest = 66;
                    button.CornerRadius = 33;
                    button.Padding = new Thickness(30, 0);
                    break;

                case Label label:
                    label.FontSize = label.FontAttributes.HasFlag(FontAttributes.Bold) && label.Parent is VerticalStackLayout
                        ? tv.SubtitleSize
                        : Math.Max(label.FontSize * 1.3, tv.CaptionSize);
                    break;
            }
        }
    }

    static readonly ConditionalWeakTable<Grid, FocusWatcher> DayWatchers = new();

    // a focused day's circle turns white with dark text (a lift alone doesn't show on a bare number). Shiny repaints
    // the days as the range changes; only colours still ours are put back.
    static void LightDay(Grid day)
    {
        if (day.Children[2] is not Border circle || circle.Content is not Label number)
            return;
        TvFocus.SetEffect(day, TvFocusEffect.Scale);
        TvFocus.SetScale(day, 1.12);
        var lit = new SolidColorBrush(TvTheme.Current.Focused);
        Brush? restingFill = null;
        Color? restingText = null;
        DayWatchers.AddOrUpdate(day, new FocusWatcher(day, focused =>
        {
            if (focused)
            {
                restingFill = circle.Background;
                restingText = number.TextColor;
                circle.Background = lit;
                number.TextColor = TvTheme.Current.OnFocused;
                return;
            }
            if (ReferenceEquals(circle.Background, lit))
                circle.Background = restingFill;
            if (number.TextColor == TvTheme.Current.OnFocused)
                number.TextColor = restingText;
        }));
    }

    static bool IsDayCell(Grid grid) =>
        grid.Children.Count == 3 && grid.Children[0] is BoxView && grid.Children[1] is BoxView && grid.Children[2] is Border &&
        grid.GestureRecognizers.OfType<TapGestureRecognizer>().Any();

    // a picked start moves the focus to the end column (its picked end); a picked end moves it to Apply
    static void FollowTimeRow(TimeRangePicker picker, View card, Border row)
    {
        var inStart = ReferenceEquals(row.Parent, StartColumn(picker));
        var follow = new TapGestureRecognizer();
        follow.Tapped += (_, _) =>
        {
            if (inStart)
                FocusSoon(card, () => EndColumn(picker)?.Children.OfType<Border>().FirstOrDefault(r => r.BindingContext is TimeOnly t && t == DraftEnd(picker))
                    ?? EndColumn(picker)?.Children.OfType<View>().FirstOrDefault());
            else
                FocusSoon(card, () => ApplyButton(picker));
        };
        row.GestureRecognizers.Add(follow);
    }

    static void FocusSoon(View card, Func<VisualElement?> target) =>
        card.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(120), () =>
        {
            if (target() is { } view)
                TvFocus.Focus(view);
        });

    // a month change rebuilds the month and its arrows: the focus goes back to the arrow in the same place
    static void KeepOnArrow(View card)
    {
        var description = TvFocus.FocusedView?.AccessibilityLabel;
        card.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(150), () =>
        {
            if (TvFocus.FocusedView is { } focused && card.Handler?.PlatformView is UIKit.UIView native && focused.IsDescendantOfView(native))
                return;
            var arrow = AdaptedTree.Descendants(card).OfType<Border>()
                .FirstOrDefault(b => SemanticProperties.GetDescription(b) is { } d && (description == null || d == description));
            if (arrow != null)
                TvFocus.Focus(arrow);
        });
    }
}

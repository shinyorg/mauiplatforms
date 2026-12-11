using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Shiny.Controls.Gantt;
using Shiny.Maui.Controls.Gantt;
using Shiny.Maui.Controls.Scheduler;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

static partial class TvAdaptedAreas
{
    static partial void AdaptSchedule(IView view)
    {
        switch (view)
        {
            // days are the focus stops, with readable dates; Select picks a day and offers its events
            case SchedulerCalendarView calendar:
                TvCalendars.Attach(calendar);
                break;

            // the time column fits its labels, and the events (not the whole timeline) are the focus stops
            case AbsoluteLayout layer when TvAdaptedTree.Ancestor<SchedulerAgendaView>(layer) != null:
                TvAgendas.AttachLayer(layer);
                break;

            case Label label when TvAdaptedTree.Ancestor<SchedulerAgendaView>(label) != null:
                TvAgendas.AdjustLabel(label);
                break;

            // TV sizes, task rows as focus stops (Left/Right expand), and Left/Right scroll the timeline
            case GanttView gantt:
                TvGantts.Attach(gantt);
                break;

            case Grid row when row.BindingContext is GanttTask && TvAdaptedTree.HasTap(row) && TvAdaptedTree.Ancestor<GanttView>(row) is { } gantt:
                TvGantts.AttachRow(gantt, row);
                break;
        }
    }
}

/// <summary>
/// Shiny's SchedulerCalendarView on Apple TV. Each day cell is the focus stop (it grows and gets a platter). Shiny
/// sizes the date label 24 points square and the event rows at 10 points, so two-digit dates were cut to one digit:
/// the label sizes to its text at TV size and event rows are larger (two per cell by default). The event rows inside
/// a cell are smaller than anything the remote can aim at, so Select on a day picks the day (Shiny's tap) and, when
/// the day has events, offers them in the TV action sheet: choosing one raises Shiny's event tap
/// (<c>OnEventSelected</c>); Menu cancels.
/// </summary>
static class TvCalendars
{
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "calendarGrid")]
    static extern ref Grid CalendarGrid(SchedulerCalendarView calendar);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "monthLabel")]
    static extern ref Label MonthLabel(SchedulerCalendarView calendar);

    static readonly ConditionalWeakTable<SchedulerCalendarView, object> Attached = new();
    static readonly ConditionalWeakTable<ContentView, FocusWatcher> Watchers = new();

    public static void Attach(SchedulerCalendarView calendar)
    {
        if (Attached.TryGetValue(calendar, out _))
            return;
        Attached.Add(calendar, new object());

        if (!calendar.IsSet(SchedulerCalendarView.MaxEventsPerCellProperty))
            calendar.MaxEventsPerCell = 2;

        var month = MonthLabel(calendar);
        month.FontSize = TvTheme.Current.CaptionSize + 4;
        month.FontAttributes = FontAttributes.Bold;

        foreach (var cell in CalendarGrid(calendar).Children.OfType<ContentView>())
            AttachCell(calendar, cell);
    }

    static void AttachCell(SchedulerCalendarView calendar, ContentView cell)
    {
        if (cell.Content is not Grid root || root.Children.Count < 2 || root.Children[0] is not Label date || root.Children[1] is not VerticalStackLayout events)
            return;

        // the date fits two digits at TV size
        root.RowDefinitions[0].Height = new GridLength(40);
        date.WidthRequest = -1;
        date.HeightRequest = 34;
        date.MinimumWidthRequest = 34;
        date.Padding = new Thickness(8, 0);
        date.FontSize = TvTheme.Current.CaptionSize;
        date.HorizontalOptions = LayoutOptions.Center;

        // event rows: readable, and not focus stops of their own
        foreach (var row in events.Children.OfType<View>())
            AdjustEvent(row);
        events.ChildAdded += (_, e) =>
        {
            if (e.Element is View row)
                AdjustEvent(row);
        };

        TvFocus.SetEffect(cell, TvFocusEffect.Scale);
        TvFocus.SetScale(cell, 1.08);
        Watchers.AddOrUpdate(cell, new FocusWatcher(cell, focused => TvFocusPlatter.Set(cell, focused, 0.2, 10)));

        // after Shiny's own day tap: offer the day's events
        cell.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => OfferEvents(events)) });
    }

    static void AdjustEvent(View row)
    {
        row.InputTransparent = true;
        foreach (var label in AdaptedTree.Descendants(row).OfType<Label>().Where(l => l.FontSize <= 12))
            label.FontSize = 17;
    }

    static async void OfferEvents(VerticalStackLayout events)
    {
        // captured now: picking the day can reload the month and rebuild these rows
        var rows = events.Children.OfType<View>()
            .Select(v => (View: v, Tap: v.GestureRecognizers.OfType<TapGestureRecognizer>().FirstOrDefault()))
            .Where(r => r.Tap != null)
            .ToList();
        if (rows.Count == 0 || TvAdaptedTree.Dialogs is not { } dialogs)
            return;

        var titles = rows.Select((r, i) => AdaptedTree.Descendants(r.View).OfType<Label>().Select(l => l.Text).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? $"Event {i + 1}").ToList();
        var labels = titles.Select((t, i) => titles.Take(i).Contains(t) ? $"{t} ({i + 1})" : t).ToList();
        var choice = await dialogs.ActionSheet("Events", labels, "Cancel");
        var index = choice == null ? -1 : labels.IndexOf(choice);
        if (index >= 0)
            rows[index].Tap!.SendTapped(rows[index].View);

        // the focus the sheet hands back lands on the month buttons: put it back on the day
        if (events.Parent?.Parent is ContentView cell)
            TvAdaptedTree.Later(() => TvFocus.Focus(cell), 250);
    }
}

/// <summary>
/// Shiny's SchedulerAgendaView on Apple TV. Its time column is 56 points wide with 16 point high labels, which cut the
/// TV-size times to "00:0": the column widens and the labels get their height. The events layer has a tap for empty
/// time slots that needs a touch point (the remote has none); it made the whole 24-hour layer one focus stop that hid
/// the events inside it. On TV that tap is dropped, so each event is a focus stop (Select raises Shiny's event tap)
/// and the agenda's scroller follows the focus.
/// </summary>
static class TvAgendas
{
    const double TimeColumnWidth = 104;
    static readonly ConditionalWeakTable<AbsoluteLayout, object> Layers = new();

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "scrollView")]
    static extern ref ScrollView Scroller(SchedulerAgendaView agenda);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "OnTimeSlotTapped")]
    static extern void TimeSlotTapped(SchedulerAgendaView agenda, DateTimeOffset time);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "buildDate")]
    static extern ref DateOnly BuildDate([UnsafeAccessorType("Shiny.Maui.Controls.Scheduler.Internal.AgendaTimelinePanel, Shiny.Maui.Controls")] object panel);

    const int SlotMinutes = 30;
    static readonly ConditionalWeakTable<View, object> Slots = new();
    static readonly ConditionalWeakTable<View, FocusWatcher> SlotWatchers = new();

    public static void AttachLayer(AbsoluteLayout layer)
    {
        // only the events layer of a timeline panel (it carries the empty-slot tap, or will once built)
        if (layer.Parent is not Grid || Layers.TryGetValue(layer, out _))
            return;
        Layers.Add(layer, new object());
        DropSlotTaps(layer);
        if (layer.GestureRecognizers is INotifyCollectionChanged observable)
            observable.CollectionChanged += (_, _) => TvAdaptedTree.Later(() => DropSlotTaps(layer), 0);

        // the remote only reaches events the agenda shows: when none of the day's events is in view (Shiny scrolls
        // to the current time, which can be past them all), bring the first one into view
        var pending = false;
        void Schedule()
        {
            if (pending)
                return;
            pending = true;
            TvAdaptedTree.Later(() =>
            {
                pending = false;
                AddSlots(layer);
                ShowAnEvent(layer);
            }, 400);
        }
        layer.ChildAdded += (_, _) => Schedule();
        Schedule();
    }

    /// <summary>
    /// Empty half hours as focus stops (under the events, which stay their own stops), for the times the provider
    /// lets people pick: Select raises Shiny's empty-slot tap with that half hour, as a tap there would.
    /// </summary>
    static void AddSlots(AbsoluteLayout layer)
    {
        if (layer.Children.OfType<View>().Any(v => Slots.TryGetValue(v, out _)))
            return;
        if (TvAdaptedTree.Ancestor<SchedulerAgendaView>(layer) is not { Provider: { } provider } agenda || layer.Parent?.Parent is not ContentView panel)
            return;

        var date = BuildDate(panel);
        var hour = agenda.TimeSlotHeight;
        var events = layer.Children.OfType<View>().Where(TvAdaptedTree.HasTap).Select(AbsoluteLayout.GetLayoutBounds).ToList();
        var tv = TvTheme.Current;
        for (var minutes = 0; minutes < 24 * 60; minutes += SlotMinutes)
        {
            var top = minutes * hour / 60;
            var height = SlotMinutes * hour / 60;
            var time = new DateTimeOffset(date.ToDateTime(TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(minutes))));
            var free = !events.Any(e => e.Y < top + height - 1 && e.Y + e.Height > top + 1);
            if (free && provider.CanSelectAgendaTime(time))
                layer.Children.Insert(0, Slot(agenda, time, top, height, tv));
        }
    }

    static View Slot(SchedulerAgendaView agenda, DateTimeOffset time, double top, double height, TvTheme tv)
    {
        var label = new Label
        {
            Text = $"+  {time.LocalDateTime:t}",
            FontSize = tv.CaptionSize,
            TextColor = tv.TextPrimary,
            VerticalOptions = LayoutOptions.Center,
            Margin = new Thickness(18, 0),
            Opacity = 0,
        };
        var slot = new Grid { BackgroundColor = Colors.Transparent, Children = { label } };
        slot.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => TimeSlotTapped(agenda, time)) });
        AutomationProperties.SetName(slot, $"Add at {time.LocalDateTime:t}");
        TvFocus.SetEffect(slot, TvFocusEffect.None);
        SlotWatchers.Add(slot, new FocusWatcher(slot, focused =>
        {
            TvFocusPlatter.Set(slot, focused, 0.16, 8);
            label.Opacity = focused ? 1 : 0;
        }));
        AbsoluteLayout.SetLayoutBounds(slot, new Rect(0, top, 1, height));
        AbsoluteLayout.SetLayoutFlags(slot, Microsoft.Maui.Layouts.AbsoluteLayoutFlags.XProportional | Microsoft.Maui.Layouts.AbsoluteLayoutFlags.WidthProportional);
        Slots.Add(slot, new object());
        return slot;
    }

    static void ShowAnEvent(AbsoluteLayout layer)
    {
        if (TvAdaptedTree.Ancestor<SchedulerAgendaView>(layer) is not { } agenda || Scroller(agenda) is not { } scroll || scroll.Height <= 0)
            return;
        var tops = AdaptedTree.Descendants(layer).OfType<View>().Where(v => TvAdaptedTree.HasTap(v) && !Slots.TryGetValue(v, out _))
            .Select(v => v.Parent == layer ? AbsoluteLayout.GetLayoutBounds(v).Y : -1)
            .Where(y => y >= 0)
            .ToList();
        if (tops.Count == 0 || tops.Any(y => y >= scroll.ScrollY && y < scroll.ScrollY + scroll.Height - 40))
            return;
        _ = scroll.ScrollToAsync(0, Math.Max(0, tops.Min() - 40), !UIAccessibility.IsReduceMotionEnabled);
    }

    static void DropSlotTaps(AbsoluteLayout layer)
    {
        foreach (var tap in layer.GestureRecognizers.OfType<TapGestureRecognizer>().ToArray())
            layer.GestureRecognizers.Remove(tap);
    }

    public static void AdjustLabel(Label label)
    {
        // an hour label: 16 high, pulled up 8 to sit on its hour line, in a 56 wide column
        if (label.HeightRequest == 16 && label.Margin.Top < 0 && label.Parent is Grid timeline)
        {
            label.HeightRequest = 34;
            label.Margin = new Thickness(0, -17, 0, 0);
            Widen(timeline);
            if (timeline.Parent is Grid outer)
                Widen(outer);
            return;
        }

        // an event's time line is 10 points
        if (label.FontSize <= 10)
            label.FontSize = 17;
    }

    static void Widen(Grid grid)
    {
        foreach (var column in grid.ColumnDefinitions.Where(c => c.Width.IsAbsolute && c.Width.Value == 56))
            column.Width = new GridLength(TimeColumnWidth);
    }
}

/// <summary>
/// Shiny's GanttView on Apple TV. The timeline is drawn (GraphicsView) and its bars are hit-tested from touch points,
/// so on TV the task pane rows are the focus stops: Select raises Shiny's row tap (select + <c>TaskTapped</c>), Right
/// and Left expand and collapse a summary task, and the timeline scrolls to the focused task. With the focus on the
/// timeline itself, Left and Right scroll it (and leave it at either end). Rows, bars and the task pane default to
/// 10-foot sizes.
/// </summary>
static class TvGantts
{
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "timelineContent")]
    static extern ref Grid TimelineContent(GanttView gantt);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "timelineScroll")]
    static extern ref ScrollView TimelineScroll(GanttView gantt);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "headerViewport")]
    static extern ref ContentView HeaderViewport(GanttView gantt);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "headerGraphics")]
    static extern ref GraphicsView HeaderGraphics(GanttView gantt);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "timelineGraphics")]
    static extern ref GraphicsView TimelineGraphics(GanttView gantt);

    static readonly ConditionalWeakTable<GanttView, object> Attached = new();
    static readonly ConditionalWeakTable<Grid, FocusWatcher> Watchers = new();

    public static void Attach(GanttView gantt)
    {
        if (Attached.TryGetValue(gantt, out _))
            return;
        Attached.Add(gantt, new object());

        Default(gantt, GanttView.RowHeightProperty, 52d);
        Default(gantt, GanttView.BarHeightProperty, 28d);
        Default(gantt, GanttView.SummaryBarHeightProperty, 14d);
        Default(gantt, GanttView.MilestoneSizeProperty, 22d);
        Default(gantt, GanttView.HeaderHeightProperty, 60d);
        Default(gantt, GanttView.TaskPaneWidthProperty, 560d);
        if (gantt.Columns.Count == 0)
        {
            gantt.Columns.Add(new GanttColumn { Header = "Task", Field = GanttColumn.NameField, Width = 300, ShowHierarchy = true });
            gantt.Columns.Add(new GanttColumn { Header = "Start", Field = GanttColumn.StartField, Width = 130 });
            gantt.Columns.Add(new GanttColumn { Header = "Finish", Field = GanttColumn.EndField, Width = 130 });
        }

        // the drawn header (11 pt) and bar labels (12 pt) at 10-foot sizes
        ScaleText(HeaderGraphics(gantt), 1.8f);
        ScaleText(TimelineGraphics(gantt), 1.6f);

        // Shiny holds the scrolled timeline header in with a Clip geometry, which the backend doesn't apply: clip
        // the header's native view instead, or it paints over the task pane's header and past the chart
        var header = HeaderViewport(gantt);
        void ClipHeader()
        {
            if (header.Handler?.PlatformView is UIView platform)
                platform.ClipsToBounds = true;
        }
        header.HandlerChanged += (_, _) => ClipHeader();
        ClipHeader();

        // the timeline: Left / Right scroll it; Select has no touch point to hit-test, so it does nothing
        var timeline = TimelineContent(gantt);
        var scroll = TimelineScroll(gantt);
        TvFocus.SetEffect(timeline, TvFocusEffect.None);
        Watchers.AddOrUpdate(timeline, new FocusWatcher(timeline, focused =>
        {
            if (scroll.Handler?.PlatformView is UIView platform)
            {
                platform.Layer.BorderColor = UIColor.White.CGColor;
                platform.Layer.BorderWidth = focused ? 4 : 0;
                platform.Layer.CornerRadius = 8;
            }
        }));
        TvRemotePresses.Take(timeline, button => button switch
        {
            RemoteButton.Left => scroll.ScrollX > 1,
            RemoteButton.Right => scroll.ScrollX < scroll.ContentSize.Width - scroll.Width - 1,
            RemoteButton.Select => true,
            _ => false,
        }, button =>
        {
            if (button == RemoteButton.Select)
                return;
            var step = Math.Max(120, scroll.Width / 3) * (button == RemoteButton.Right ? 1 : -1);
            var x = Math.Clamp(scroll.ScrollX + step, 0, Math.Max(0, scroll.ContentSize.Width - scroll.Width));
            _ = scroll.ScrollToAsync(x, scroll.ScrollY, !UIAccessibility.IsReduceMotionEnabled);
        });
    }

    static void Default(BindableObject view, BindableProperty property, object value)
    {
        if (!view.IsSet(property))
            view.SetValue(property, value);
    }

    static void ScaleText(GraphicsView graphics, float scale)
    {
        if (graphics.Drawable is { } drawable and not TvScaledTextDrawable)
            graphics.Drawable = new TvScaledTextDrawable(drawable, scale);
    }

    public static void AttachRow(GanttView gantt, Grid row)
    {
        if (row.BindingContext is not GanttTask task || Watchers.TryGetValue(row, out _))
            return;

        // the chevron is a second, tiny stop: Right / Left on the row do its job
        var expander = AdaptedTree.Descendants(row).OfType<ContentView>().FirstOrDefault(TvAdaptedTree.HasTap);
        if (expander != null)
            expander.InputTransparent = true;

        TvFocus.SetEffect(row, TvFocusEffect.Scale);
        TvFocus.SetScale(row, 1.02);
        Watchers.Add(row, new FocusWatcher(row, focused =>
        {
            TvFocusPlatter.Set(row, focused, 0.18, 8);
            if (focused)
                _ = gantt.ScrollToTask(task, !UIAccessibility.IsReduceMotionEnabled);
        }));

        TvRemotePresses.Take(row, button => expander != null && button switch
        {
            RemoteButton.Right => !task.IsExpanded,
            RemoteButton.Left => task.IsExpanded,
            _ => false,
        }, _ =>
        {
            gantt.ToggleExpand(task);
            TvAdaptedTree.Later(() =>
            {
                var again = AdaptedTree.Descendants(gantt).OfType<Grid>().FirstOrDefault(g => ReferenceEquals(g.BindingContext, task) && TvAdaptedTree.HasTap(g));
                if (again != null)
                    TvFocus.Focus(again);
            });
        });
    }
}

/// <summary>
/// Draws another drawable with its text scaled: Shiny's drawn Gantt header and bar labels use fixed 11 and 12 point
/// fonts, unreadable from a sofa. Only the font size changes; every position and shape is drawn as Shiny computed it.
/// </summary>
sealed class TvScaledTextDrawable(IDrawable inner, float scale) : IDrawable
{
    public IDrawable Inner { get; } = inner;

    public void Draw(ICanvas canvas, RectF dirtyRect) => Inner.Draw(new FontScaledCanvas(canvas, scale), dirtyRect);

    sealed class FontScaledCanvas(ICanvas canvas, float scale) : ICanvas
    {
        public float DisplayScale { get => canvas.DisplayScale; set => canvas.DisplayScale = value; }
        public float StrokeSize { set => canvas.StrokeSize = value; }
        public float MiterLimit { set => canvas.MiterLimit = value; }
        public Color StrokeColor { set => canvas.StrokeColor = value; }
        public LineCap StrokeLineCap { set => canvas.StrokeLineCap = value; }
        public LineJoin StrokeLineJoin { set => canvas.StrokeLineJoin = value; }
        public float[] StrokeDashPattern { set => canvas.StrokeDashPattern = value; }
        public float StrokeDashOffset { set => canvas.StrokeDashOffset = value; }
        public Color FillColor { set => canvas.FillColor = value; }
        public Color FontColor { set => canvas.FontColor = value; }
        public IFont Font { set => canvas.Font = value; }
        public float FontSize { set => canvas.FontSize = value * scale; }
        public float Alpha { set => canvas.Alpha = value; }
        public bool Antialias { set => canvas.Antialias = value; }
        public BlendMode BlendMode { set => canvas.BlendMode = value; }

        public void DrawPath(PathF path) => canvas.DrawPath(path);
        public void FillPath(PathF path, WindingMode windingMode) => canvas.FillPath(path, windingMode);
        public void SubtractFromClip(float x, float y, float width, float height) => canvas.SubtractFromClip(x, y, width, height);
        public void ClipPath(PathF path, WindingMode windingMode = WindingMode.NonZero) => canvas.ClipPath(path, windingMode);
        public void ClipRectangle(float x, float y, float width, float height) => canvas.ClipRectangle(x, y, width, height);
        public void DrawLine(float x1, float y1, float x2, float y2) => canvas.DrawLine(x1, y1, x2, y2);
        public void DrawArc(float x, float y, float width, float height, float startAngle, float endAngle, bool clockwise, bool closed) => canvas.DrawArc(x, y, width, height, startAngle, endAngle, clockwise, closed);
        public void FillArc(float x, float y, float width, float height, float startAngle, float endAngle, bool clockwise) => canvas.FillArc(x, y, width, height, startAngle, endAngle, clockwise);
        public void DrawRectangle(float x, float y, float width, float height) => canvas.DrawRectangle(x, y, width, height);
        public void FillRectangle(float x, float y, float width, float height) => canvas.FillRectangle(x, y, width, height);
        public void DrawRoundedRectangle(float x, float y, float width, float height, float cornerRadius) => canvas.DrawRoundedRectangle(x, y, width, height, cornerRadius);
        public void FillRoundedRectangle(float x, float y, float width, float height, float cornerRadius) => canvas.FillRoundedRectangle(x, y, width, height, cornerRadius);
        public void DrawEllipse(float x, float y, float width, float height) => canvas.DrawEllipse(x, y, width, height);
        public void FillEllipse(float x, float y, float width, float height) => canvas.FillEllipse(x, y, width, height);
        public void DrawString(string value, float x, float y, HorizontalAlignment horizontalAlignment) => canvas.DrawString(value, x, y, horizontalAlignment);
        public void DrawString(string value, float x, float y, float width, float height, HorizontalAlignment horizontalAlignment, VerticalAlignment verticalAlignment, TextFlow textFlow = TextFlow.ClipBounds, float lineSpacingAdjustment = 0) =>
            canvas.DrawString(value, x, y, width, height, horizontalAlignment, verticalAlignment, textFlow, lineSpacingAdjustment);
        public void DrawText(Microsoft.Maui.Graphics.Text.IAttributedText value, float x, float y, float width, float height) => canvas.DrawText(value, x, y, width, height);
        public void Rotate(float degrees, float x, float y) => canvas.Rotate(degrees, x, y);
        public void Rotate(float degrees) => canvas.Rotate(degrees);
        public void Scale(float sx, float sy) => canvas.Scale(sx, sy);
        public void Translate(float tx, float ty) => canvas.Translate(tx, ty);
        public void ConcatenateTransform(System.Numerics.Matrix3x2 transform) => canvas.ConcatenateTransform(transform);
        public void SaveState() => canvas.SaveState();
        public bool RestoreState() => canvas.RestoreState();
        public void ResetState() => canvas.ResetState();
        public void SetShadow(SizeF offset, float blur, Color color) => canvas.SetShadow(offset, blur, color);
        public void SetFillPaint(Paint paint, RectF rectangle) => canvas.SetFillPaint(paint, rectangle);
        public void DrawImage(Microsoft.Maui.Graphics.IImage image, float x, float y, float width, float height) => canvas.DrawImage(image, x, y, width, height);
        public SizeF GetStringSize(string value, IFont font, float fontSize) => canvas.GetStringSize(value, font, fontSize * scale);
        public SizeF GetStringSize(string value, IFont font, float fontSize, HorizontalAlignment horizontalAlignment, VerticalAlignment verticalAlignment) =>
            canvas.GetStringSize(value, font, fontSize * scale, horizontalAlignment, verticalAlignment);
    }
}

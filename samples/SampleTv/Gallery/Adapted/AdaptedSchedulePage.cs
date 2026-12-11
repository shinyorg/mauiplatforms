using System.Collections.ObjectModel;
using Shiny.Controls.Gantt;
using Shiny.Maui.Controls;
using Shiny.Maui.Controls.Gantt;
using Shiny.Maui.Controls.Scheduler;

namespace Sample.Gallery.Adapted;

/// <summary>
/// Shiny's scheduling views on Apple TV: a month calendar of premieres, a day agenda and a Gantt chart of a
/// production plan, and a scrolling list of upcoming events. Days, events and tasks are focus stops.
/// </summary>
public class AdaptedSchedulePage : ContentPage
{
    public AdaptedSchedulePage()
    {
        Background = Theme.PageBackground;
        var status = Theme.Caption("Select a day, an event or a task");
        var listStatus = Theme.Caption("Select an event in the list");
        var provider = new Premieres(e => status.Text = listStatus.Text = $"Event: {e.Title}", d => status.Text = $"Day: {d:dddd, MMM d}", t => status.Text = $"New event at {t.LocalDateTime:ddd MMM d, h:mm tt}");

        var calendar = new SchedulerCalendarView
        {
            Provider = provider,
            SelectedDate = DateOnly.FromDateTime(DateTime.Today),
            HeightRequest = 620,
            WidthRequest = 900,
            HorizontalOptions = LayoutOptions.Start,
        };

        var agenda = new SchedulerAgendaView
        {
            Provider = provider,
            SelectedDate = DateOnly.FromDateTime(DateTime.Today),
            DaysToShow = 1,
            HeightRequest = 620,
            WidthRequest = 700,
            HorizontalOptions = LayoutOptions.Start,
        };

        var start = DateTimeOffset.Now.Date;
        var gantt = new GanttView
        {
            Tasks = new ObservableCollection<GanttTask>
            {
                new() { Id = "pre", Name = "Pre-production", Start = start, End = start.AddDays(10) },
                new() { Id = "script", Name = "Script", ParentId = "pre", Start = start, End = start.AddDays(6), Progress = 1 },
                new() { Id = "cast", Name = "Casting", ParentId = "pre", Start = start.AddDays(4), End = start.AddDays(10), Progress = 0.5 },
                new() { Id = "shoot", Name = "Principal photography", Start = start.AddDays(10), End = start.AddDays(24), Progress = 0.1 },
                new() { Id = "edit", Name = "Edit", Start = start.AddDays(24), End = start.AddDays(34) },
                new() { Id = "premiere", Name = "Premiere", Kind = GanttTaskKind.Milestone, Start = start.AddDays(36), End = start.AddDays(36) },
            },
            Dependencies = new ObservableCollection<GanttDependency>
            {
                new("script", "shoot"),
                new("cast", "shoot"),
                new("shoot", "edit"),
                new("edit", "premiere"),
            },
            HeightRequest = 420,
            HorizontalOptions = LayoutOptions.Fill,
        };
        gantt.TaskTapped += (_, e) => status.Text = $"Task: {e.Task.Name}";

        var list = new SchedulerCalendarListView
        {
            Provider = provider,
            SelectedDate = DateOnly.FromDateTime(DateTime.Today),
            HeightRequest = 520,
            WidthRequest = 900,
            HorizontalOptions = LayoutOptions.Start,
        };

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(Theme.Gutter, 60),
                Spacing = 28,
                Children =
                {
                    AdaptedDemo.Header("SHINY ON APPLE TV", "Calendar, agenda, Gantt & list", "Select picks a day and offers its events, or opens an event; Right / Left open and close a Gantt summary and scroll its timeline."),
                    status,
                    new HorizontalStackLayout
                    {
                        Spacing = 60,
                        Children =
                        {
                            new VerticalStackLayout { Spacing = 16, Children = { AdaptedDemo.Section("SchedulerCalendarView"), calendar } },
                            new VerticalStackLayout { Spacing = 16, Children = { AdaptedDemo.Section("SchedulerAgendaView"), agenda } },
                        },
                    },
                    AdaptedDemo.Section("GanttView"),
                    gantt,
                    AdaptedDemo.Section("SchedulerCalendarListView"),
                    listStatus,
                    list,
                },
            },
        };

        AdaptedDemo.FocusOnShown(this, calendar);
    }

    sealed class Premieres(Action<SchedulerEvent> selected, Action<DateOnly> day, Action<DateTimeOffset> time) : ISchedulerEventProvider
    {
        public Task<IReadOnlyList<SchedulerEvent>> GetEvents(DateTimeOffset start, DateTimeOffset end)
        {
            var events = new List<SchedulerEvent>();
            var shows = Catalog.Shows;
            for (var d = start.Date; d < end.Date; d = d.AddDays(1))
            {
                var index = d.DayOfYear % shows.Count;
                if (d.DayOfYear % 3 == 0)
                    events.Add(Make(shows[index], d.AddHours(20), 1));
                if (d.DayOfYear % 4 == 1)
                    events.Add(Make(shows[(index + 2) % shows.Count], d.AddHours(18.5), 0.5));
                if (d.Date == DateTime.Today)
                {
                    events.Add(Make(shows[0], d.AddHours(9), 1));
                    events.Add(Make(shows[1], d.AddHours(13), 2));
                }
            }
            return Task.FromResult<IReadOnlyList<SchedulerEvent>>(events);
        }

        static SchedulerEvent Make(Show show, DateTime at, double hours) => new()
        {
            Title = show.Title,
            Description = show.Genre,
            Color = show.From,
            Start = at,
            End = at.AddHours(hours),
        };

        public void OnEventSelected(SchedulerEvent selectedEvent) => selected(selectedEvent);
        public bool CanCalendarSelect(DateOnly selectedDate) => true;
        public void OnCalendarDateSelected(DateOnly selectedDate) => day(selectedDate);
        public void OnAgendaTimeSelected(DateTimeOffset selectedTime) => time(selectedTime);
        public bool CanSelectAgendaTime(DateTimeOffset selectedTime) => selectedTime.Hour is >= 8 and < 23;
    }
}

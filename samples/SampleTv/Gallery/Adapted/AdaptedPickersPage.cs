using Shiny.Maui.Controls;
using Shiny.Maui.Controls.Pickers;

namespace Sample.Gallery.Adapted;

/// <summary>
/// Shiny's pickers on Apple TV: a duration, a date range and a time range. Each opens with Select and closes with
/// Menu, and every day and time in them is a focus stop.
/// </summary>
public class AdaptedPickersPage : ShinyContentPage
{
    public AdaptedPickersPage()
    {
        Background = Theme.PageBackground;

        var result = Theme.Caption("Pick something");

        var duration = new DurationPicker
        {
            Placeholder = "Sleep timer",
            MinDuration = TimeSpan.FromMinutes(15),
            MaxDuration = TimeSpan.FromHours(4),
            MinuteInterval = 15,
            WidthRequest = 520,
            HorizontalOptions = LayoutOptions.Start,
        };
        duration.DurationSelected += (_, d) => result.Text = $"Sleep timer: {d:h\\:mm}";

        var today = DateTime.Today;
        var dates = new DateRangePicker
        {
            Placeholder = "Rental window",
            StartDate = today.AddDays(2),
            EndDate = today.AddDays(5),
            WidthRequest = 520,
            HorizontalOptions = LayoutOptions.Start,
        };
        dates.RangeSelected += (_, e) => result.Text = $"Rental: {dates.StartDate:MMM d} – {dates.EndDate:MMM d}";

        var times = new TimeRangePicker
        {
            Placeholder = "Quiet hours",
            StartTime = new TimeSpan(22, 0, 0),
            EndTime = new TimeSpan(7, 0, 0),
            Interval = TimeSpan.FromMinutes(30),
            AllowOvernight = true,
            WidthRequest = 520,
            HorizontalOptions = LayoutOptions.Start,
        };
        times.RangeSelected += (_, e) => result.Text = $"Quiet hours: {times.StartTime:hh\\:mm} – {times.EndTime:hh\\:mm}";

        PageContent = new Grid
        {
            Children =
            {
                new VerticalStackLayout
                {
                    Padding = new Thickness(Theme.Gutter, 60),
                    Spacing = 28,
                    Children =
                    {
                        AdaptedDemo.Header("SHINY ON APPLE TV", "Pickers", "Select opens a picker; Menu closes it without a change."),
                        AdaptedDemo.Section("DurationPicker"),
                        duration,
                        AdaptedDemo.Section("DateRangePicker"),
                        dates,
                        AdaptedDemo.Section("TimeRangePicker"),
                        times,
                        result,
                    },
                },
            },
        };

        AdaptedDemo.FocusOnShown(this, duration);
    }
}

using Shiny.Maui.Controls.TvOS;

namespace Sample.Gallery.Guide;

/// <summary>
/// The program guide: a preview of the focused programme across the top, the grid below. Listings load as rows
/// come into view, the way a real guide pages them in from storage.
/// </summary>
public class GuidePage : ContentPage
{
    readonly ProgramGuide guide = new();
    readonly Label channel = new() { FontSize = 24, FontAttributes = FontAttributes.Bold, CharacterSpacing = 2, TextColor = Theme.Cyan };
    readonly Label title = new() { FontSize = 56, FontAttributes = FontAttributes.Bold, TextColor = Theme.TextPrimary, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation };
    readonly Label when = new() { FontSize = 28, TextColor = Theme.TextSecondary };
    readonly Label description = new() { FontSize = 26, TextColor = Theme.TextMuted, MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation };
    readonly Image art = new() { Aspect = Aspect.AspectFill, Opacity = 0.85 };
    readonly Label status = new() { FontSize = 22, TextColor = Theme.TextSecondary, Text = "Select opens a programme · hold Select to set a reminder", VerticalOptions = LayoutOptions.Center };
    bool focusedOnce;
    int lastRow;

    public GuidePage()
    {
        BackgroundColor = Theme.Background;

        guide.ChannelsNeeded += OnChannelsNeeded;
        guide.FocusChanged += (_, focus) =>
        {
            lastRow = focus.ChannelIndex;
            ShowDetails(focus);
        };
        guide.ProgramLongPressed += (_, focus) =>
            status.Text = $"Reminder set: {focus.Program?.Title ?? "No information"} on {focus.Channel.Name}, {focus.Start.ToLocalTime():t}";
        guide.ProgramSelected += async (_, focus) =>
            await DisplayAlertAsync(focus.Program?.Title ?? "No information", $"{focus.Channel.Number} {focus.Channel.Name}\n{focus.Start.ToLocalTime():t} – {focus.End.ToLocalTime():t}", "Watch", "Close");

        var now = DateTimeOffset.Now;
        var start = ProgramGuide.SlotStart(now.AddHours(-3));
        guide.SetChannels(GuideDemoData.Channels(), start, start.AddDays(2));

        var nowButton = NowButton();
        var header = new Grid
        {
            HeightRequest = 330,
            Children =
            {
                new Grid
                {
                    HorizontalOptions = LayoutOptions.End,
                    WidthRequest = 1100,
                    Children =
                    {
                        art,
                        new Grid { Background = TvTheme.Current.LeadingScrim },
                        new Grid { Background = TvTheme.Current.BottomScrim, VerticalOptions = LayoutOptions.End, HeightRequest = 160 },
                    },
                },
                // above the guide, so Up off its first row has somewhere to go
                new HorizontalStackLayout
                {
                    Spacing = 24,
                    Margin = new Thickness(Theme.Gutter, 0, Theme.Gutter, 18),
                    HorizontalOptions = LayoutOptions.End,
                    VerticalOptions = LayoutOptions.End,
                    Children = { status, nowButton },
                },
                new VerticalStackLayout
                {
                    Padding = new Thickness(Theme.Gutter, 56, Theme.Gutter, 0),
                    Spacing = 8,
                    Children = { channel, title, when, description },
                    MaximumWidthRequest = 900,
                    HorizontalOptions = LayoutOptions.Start,
                },
                // the button sits at the far right: Up from a programme anywhere along the first row reaches it. Last,
                // so on top: the focus engine doesn't see a guide under another view (the text above lies over it)
                new FocusGuide
                {
                    Target = nowButton,
                    HeightRequest = 60,
                    VerticalOptions = LayoutOptions.End,
                    Margin = new Thickness(0, 0, 480, 18),
                },
            },
        };

        var layout = new Grid
        {
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) },
            Children = { header },
        };
        layout.Add(guide, 0, 1);
        Content = layout;
        guide.Margin = new Thickness(Theme.Gutter - 20, 12, 0, 0);
    }

    Button NowButton()
    {
        var now = Theme.SecondaryButton("Back to Now");
        now.Clicked += (_, _) => guide.ShowNowOn(lastRow);
        return now;
    }

    void ShowDetails(GuideFocus focus)
    {
        channel.Text = $"{focus.Channel.Number}  {focus.Channel.Name.ToUpperInvariant()}";
        title.Text = focus.Program?.Title ?? "No information";
        var now = DateTimeOffset.Now;
        var airing = focus.Start <= now && focus.End > now;
        when.Text = $"{focus.Start.ToLocalTime():ddd} {focus.Start.ToLocalTime():t} – {focus.End.ToLocalTime():t}" + (airing ? $"   ·   LIVE, {(int)(focus.End - now).TotalMinutes} min left" : "");
        description.Text = (focus.Program as GuideProgram)?.Description;
        art.Source = focus.Program == null ? null : ImageSource.FromUri(new Uri(GuideDemoData.ArtFor(focus.Program.Title)));
    }

    async void OnChannelsNeeded(object? sender, GuideChannelsNeededEventArgs e)
    {
        // a storage read in a real app
        await Task.Delay(120);
        var indexes = Enumerable.Range(e.First, e.Last - e.First + 1).ToList();
        foreach (var i in indexes)
            guide.Channels[i].Programs = GuideDemoData.Programs(i, guide.WindowStart, guide.WindowEnd);
        guide.ChannelsUpdated(indexes);

        if (!focusedOnce)
        {
            focusedOnce = true;
            Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(200), guide.FocusFirstProgram);
        }
    }
}

using Shiny.Maui.Controls.TvOS;

namespace Sample.Gallery.Guide;

/// <summary>The mini guide over "video" (a full-bleed still): browse channels with Left/Right, Select to switch.</summary>
public class MiniGuidePage : ContentPage
{
    readonly MiniGuide mini = new();
    readonly Image video = new() { Aspect = Aspect.AspectFill };
    readonly Label bug = new() { FontSize = 30, FontAttributes = FontAttributes.Bold, TextColor = Colors.White };

    public MiniGuidePage()
    {
        BackgroundColor = Colors.Black;
        var channels = GuideDemoData.Channels(24);
        var start = ProgramGuide.SlotStart(DateTimeOffset.Now.AddHours(-3));
        foreach (var (channel, i) in channels.Select((c, i) => (c, i)))
            channel.Programs = GuideDemoData.Programs(i, start, start.AddDays(1));

        mini.Channels = channels;
        mini.CurrentIndex = 3;
        mini.VerticalOptions = LayoutOptions.End;
        mini.Margin = new Thickness(0, 0, 0, 40);
        mini.ChannelSelected += (_, focus) => Watch(focus.ChannelIndex);
        Watch(3);

        Content = new Grid
        {
            Children =
            {
                video,
                new Grid
                {
                    VerticalOptions = LayoutOptions.End,
                    HeightRequest = 520,
                    Background = new LinearGradientBrush(
                        [new GradientStop(Colors.Transparent, 0f), new GradientStop(Colors.Black.WithAlpha(0.85f), 1f)],
                        new Point(0, 0), new Point(0, 1)),
                },
                new Border
                {
                    StrokeThickness = 0,
                    BackgroundColor = Colors.Black.WithAlpha(0.45f),
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 },
                    Padding = new Thickness(24, 12),
                    Margin = new Thickness(Theme.Gutter, Theme.Gutter * 0.75),
                    HorizontalOptions = LayoutOptions.Start,
                    VerticalOptions = LayoutOptions.Start,
                    Content = bug,
                },
                mini,
            },
        };

        Loaded += (_, _) => Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(400), mini.FocusCurrent);
    }

    void Watch(int index)
    {
        var channel = mini.Channels[index];
        var (now, _) = MiniGuide.NowAndNext(channel, DateTimeOffset.Now);
        mini.CurrentIndex = index;
        bug.Text = $"{channel.Number}  {channel.Name}";
        video.Source = ImageSource.FromUri(new Uri(GuideDemoData.ArtFor(now?.Title ?? channel.Name)));
    }
}

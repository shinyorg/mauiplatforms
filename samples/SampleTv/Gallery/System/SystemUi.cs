using System.Collections.ObjectModel;
using Microsoft.Maui.Controls.Shapes;

namespace Sample.Gallery.SystemDemos;

/// <summary>Building blocks the System demos share: the page header, status rows and the event log.</summary>
static class SystemUi
{
    public const string Mono = "Menlo";

    public static View Header(string eyebrow, string title, string body, Color accent) => new VerticalStackLayout
    {
        Spacing = 8,
        Children =
        {
            Theme.Eyebrow(eyebrow, accent),
            Theme.Display(title),
            new Label { Text = body, FontSize = 28, TextColor = Theme.TextSecondary, MaximumWidthRequest = 1400, HorizontalOptions = LayoutOptions.Start },
        },
    };

    /// <summary>A card with a small caps title.</summary>
    public static Border Panel(string title, View content, Brush? background = null) => Theme.Card(new VerticalStackLayout
    {
        Spacing = 18,
        Children =
        {
            new Label { Text = title.ToUpperInvariant(), FontSize = 20, FontAttributes = FontAttributes.Bold, CharacterSpacing = 2.5, TextColor = Theme.TextMuted },
            content,
        },
    }, radius: 28, padding: new Thickness(36, 30), background: background);

    /// <summary>A coloured dot and a label: green for OK, amber for "can't tell", coral for a problem.</summary>
    public static View StatusRow(string label, string value, StatusKind kind) => new Grid
    {
        ColumnDefinitions = { new(GridLength.Auto), new(new GridLength(190)), new(GridLength.Star) },
        ColumnSpacing = 16,
        Children =
        {
            Dot(KindColor(kind)),
            Cell(new Label { Text = label, FontSize = 22, TextColor = Theme.TextSecondary, VerticalOptions = LayoutOptions.Center }, 1),
            Cell(new Label { Text = value, FontSize = 22, TextColor = Theme.TextPrimary, MaxLines = 2, LineBreakMode = LineBreakMode.WordWrap, VerticalOptions = LayoutOptions.Center }, 2),
        },
    };

    public static Color KindColor(StatusKind kind) => kind switch
    {
        StatusKind.Ok => Theme.Emerald,
        StatusKind.Warning => Theme.Amber,
        StatusKind.Error => Theme.Coral,
        _ => Theme.TextMuted,
    };

    public static View Dot(Color color, double size = 14) => new Ellipse
    {
        Fill = new SolidColorBrush(color),
        WidthRequest = size,
        HeightRequest = size,
        VerticalOptions = LayoutOptions.Center,
    };

    static View Cell(View view, int column)
    {
        Grid.SetColumn(view, column);
        return view;
    }

    /// <summary>A newest-first log of events, as rows of time, tag and text.</summary>
    public static View Log(ObservableCollection<LogEntry> entries, string emptyText, double height) => new CollectionView
    {
        ItemsSource = entries,
        HeightRequest = height,
        SelectionMode = SelectionMode.None,
        EmptyView = new Label { Text = emptyText, FontSize = 24, TextColor = Theme.TextMuted, Margin = new Thickness(0, 12) },
        ItemTemplate = new DataTemplate(() =>
        {
            var time = new Label { FontSize = 20, FontFamily = Mono, TextColor = Theme.TextMuted, VerticalOptions = LayoutOptions.Center, WidthRequest = 130 };
            time.SetBinding(Label.TextProperty, nameof(LogEntry.Time));

            var tagText = new Label { FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalOptions = LayoutOptions.Center };
            tagText.SetBinding(Label.TextProperty, nameof(LogEntry.Tag));
            var tag = new Border
            {
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 8 },
                Padding = new Thickness(12, 4),
                WidthRequest = 120,
                VerticalOptions = LayoutOptions.Center,
                Content = tagText,
            };
            tag.SetBinding(VisualElement.BackgroundColorProperty, nameof(LogEntry.Color));

            var text = new Label { FontSize = 24, TextColor = Theme.TextPrimary, VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation };
            text.SetBinding(Label.TextProperty, nameof(LogEntry.Text));

            var row = new Grid
            {
                ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star) },
                ColumnSpacing = 18,
                Padding = new Thickness(0, 9),
                Children = { time, Cell(tag, 1), Cell(text, 2) },
            };
            return row;
        }),
    };
}

enum StatusKind
{
    Neutral,
    Ok,
    Warning,
    Error,
}

/// <summary>One row of a demo's event log.</summary>
sealed record LogEntry(string Time, string Tag, string Text, Color Color)
{
    public static LogEntry Now(string tag, string text, Color color) => new(DateTime.Now.ToString("HH:mm:ss"), tag, text, color);
}

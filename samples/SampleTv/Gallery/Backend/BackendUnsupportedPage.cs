namespace Sample.Gallery.Backend;

/// <summary>
/// What tvOS can't show: WebView and HybridWebView, ListView and TableView get a placeholder; SwipeView and RefreshView
/// show only their content. Each logs once instead of failing for want of a handler.
/// </summary>
public class BackendUnsupportedPage : ContentPage
{
    public BackendUnsupportedPage()
    {
        Background = Theme.PageBackground;

#pragma warning disable CS0618 // ListView and TableView are obsolete; shown on purpose
        var listView = new ListView { ItemsSource = new[] { "One", "Two" }, HeightRequest = 120 };
        var tableView = new TableView { HeightRequest = 120 };
#pragma warning restore CS0618

        var swipe = new SwipeView
        {
            RightItems = [new SwipeItem { Text = "Delete", BackgroundColor = Colors.Red }],
            Content = Row("SwipeView: this row shows; its swipe items never open"),
        };
        var refresh = new RefreshView { Content = Row("RefreshView: this content shows; it can't be pulled to refresh") };

        Content = Theme.PageScroll(new VerticalStackLayout
        {
            Padding = new Thickness(Theme.Gutter, Theme.Gutter * 0.6),
            Spacing = 22,
            Children =
            {
                Theme.Eyebrow("Platform.Maui.TvOS", Theme.Cyan),
                Theme.Title("Not on Apple TV"),
                new WebView { Source = "https://dotnet.microsoft.com", HeightRequest = 120 },
                new HybridWebView { HeightRequest = 120 },
                listView,
                tableView,
                swipe,
                refresh,
            },
        });
    }

    static View Row(string text)
    {
        var border = new Border
        {
            StrokeThickness = 0,
            BackgroundColor = Theme.SurfaceRaised,
            Padding = new Thickness(28, 22),
            Content = new Label { Text = text, FontSize = 26, TextColor = Theme.TextPrimary },
        };
        border.GestureRecognizers.Add(new TapGestureRecognizer());
        return border;
    }
}

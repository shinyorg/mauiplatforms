using Microsoft.Maui.Controls.Shapes;

namespace Sample.Gallery.Backend;

/// <summary>Rows added after the first layout to a stack inside a Border inside a ScrollView: the Border must grow.</summary>
public class BackendDynamicPage : ContentPage
{
    public BackendDynamicPage()
    {
        Background = Theme.PageBackground;
        var rows = new VerticalStackLayout { Spacing = 12 };
        rows.Children.Add(Row("Row 1 (from the start)"));
        var panel = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 24 },
            BackgroundColor = Theme.SurfaceRaised,
            Padding = new Thickness(32),
            Content = rows,
        };
        var below = Theme.Body("This line sits below the panel and must move down as rows arrive.");

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(Theme.Gutter, Theme.Gutter * 0.6),
                Spacing = 24,
                Children = { Theme.Eyebrow("Platform.Maui.TvOS", Theme.Cyan), Theme.Title("Growing content"), panel, below },
            },
        };

        Loaded += async (_, _) =>
        {
            for (var i = 2; i <= 6; i++)
            {
                await Task.Delay(300);
                rows.Children.Add(Row($"Row {i} (added after layout)"));
            }
        };
    }

    static Label Row(string text) => new() { Text = text, FontSize = 30, TextColor = Theme.TextPrimary };
}

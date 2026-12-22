using Microsoft.Maui.Controls.Shapes;

namespace Sample.Gallery.Backend;

/// <summary>The input controls tvOS has no native view for: CheckBox, RadioButton (a group, and a templated one), Stepper and Editor.</summary>
public class BackendInputsPage : ContentPage
{
    public BackendInputsPage()
    {
        Background = Theme.PageBackground;
        var status = Theme.Body("Move with the remote; Select changes the focused control.", 26);

        // CheckBox
        var subtitles = new CheckBox { IsChecked = true };
        var autoplay = new CheckBox { Color = Theme.Emerald };
        var checks = new HorizontalStackLayout
        {
            Spacing = 24,
            Children =
            {
                subtitles, Label("Subtitles"),
                autoplay, Label("Autoplay next episode"),
            },
        };
        subtitles.CheckedChanged += (_, e) => status.Text = $"Subtitles: {(e.Value ? "on" : "off")}";
        autoplay.CheckedChanged += (_, e) => status.Text = $"Autoplay: {(e.Value ? "on" : "off")}";

        // RadioButton: a group of plain ones, and one with a ControlTemplate
        var quality = new HorizontalStackLayout { Spacing = 24 };
        foreach (var option in new[] { "Auto", "4K HDR", "1080p", "720p" })
        {
            var radio = new RadioButton { Content = option, GroupName = "quality", IsChecked = option == "Auto" };
            radio.CheckedChanged += (s, e) =>
            {
                if (e.Value)
                    status.Text = $"Quality: {((RadioButton)s!).Content}";
            };
            quality.Children.Add(radio);
        }

        var themed = new HorizontalStackLayout { Spacing = 24 };
        foreach (var (name, color) in new[] { ("Violet", Theme.Violet), ("Cyan", Theme.Cyan), ("Coral", Theme.Coral) })
            themed.Children.Add(new RadioButton { Value = name, GroupName = "accent", IsChecked = name == "Cyan", ControlTemplate = Swatch(name, color) });

        // Stepper
        var episodes = new Label { Text = "Download 3 episodes", FontSize = 28, TextColor = Theme.TextPrimary, VerticalOptions = LayoutOptions.Center };
        var stepper = new Stepper { Minimum = 1, Maximum = 10, Increment = 1, Value = 3 };
        stepper.ValueChanged += (_, e) => episodes.Text = $"Download {e.NewValue:0} episode{(e.NewValue == 1 ? "" : "s")}";

        // Editor
        var editor = new Editor
        {
            Placeholder = "Write a review (Select opens the keyboard)",
            Text = "Great pacing in the first act.\nThe ending dragged a little.",
            AutoSize = EditorAutoSizeOption.TextChanges,
            HeightRequest = 170,
        };
        editor.Completed += (_, _) => status.Text = $"Review: {editor.Text?.Length ?? 0} characters";

        Content = Theme.PageScroll(new VerticalStackLayout
        {
            Padding = new Thickness(Theme.Gutter, Theme.Gutter * 0.6),
            Spacing = 26,
            Children =
            {
                Theme.Eyebrow("Platform.Maui.TvOS", Theme.Cyan),
                Theme.Title("Inputs"),
                status,
                Theme.SectionTitle("CheckBox"),
                checks,
                Theme.SectionTitle("RadioButton"),
                quality,
                themed,
                Theme.SectionTitle("Stepper"),
                new HorizontalStackLayout { Spacing = 32, Children = { stepper, episodes } },
                Theme.SectionTitle("Editor"),
                editor,
            },
        });
    }

    static Label Label(string text) => new() { Text = text, FontSize = 28, TextColor = Theme.TextPrimary, VerticalOptions = LayoutOptions.Center };

    /// <summary>A radio drawn by the app: a swatch whose ring shows when checked.</summary>
    static ControlTemplate Swatch(string name, Color color) => new(() =>
    {
        var ring = new Border
        {
            StrokeThickness = 4,
            Stroke = Colors.Transparent,
            StrokeShape = new RoundRectangle { CornerRadius = 20 },
            Padding = new Thickness(18, 12),
            Content = new HorizontalStackLayout
            {
                Spacing = 14,
                Children =
                {
                    new Ellipse { Fill = color, WidthRequest = 30, HeightRequest = 30, VerticalOptions = LayoutOptions.Center },
                    new Label { Text = name, FontSize = 26, TextColor = Theme.TextPrimary, VerticalOptions = LayoutOptions.Center },
                },
            },
        };
        ring.SetBinding(Border.StrokeProperty, new Binding(nameof(RadioButton.IsChecked), source: RelativeBindingSource.TemplatedParent,
            converter: new CheckedStroke(color)));
        return ring;
    });

    sealed class CheckedStroke(Color color) : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
            new SolidColorBrush(value is true ? color : Colors.Transparent);

        public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
            throw new NotSupportedException();
    }
}

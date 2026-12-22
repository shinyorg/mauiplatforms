namespace Sample.Gallery.Pages;

/// <summary>
/// FlyoutPage: a menu of sections, each a NavigationPage detail. Overlay (the default): move the focus left past the
/// page, or press Menu, to open the menu; choose a section or move right to close it. Docked: Split keeps it beside.
/// </summary>
public class FlyoutDemoPage : FlyoutPage
{
    static readonly (string Name, Color Color)[] Sections =
    [
        ("Home", Theme.Violet),
        ("Movies", Theme.Cyan),
        ("TV Shows", Theme.Pink),
        ("Settings", Theme.Amber),
    ];

    public FlyoutDemoPage(bool docked)
    {
        FlyoutLayoutBehavior = docked ? FlyoutLayoutBehavior.Split : FlyoutLayoutBehavior.Popover;
        var menu = new VerticalStackLayout { Spacing = 14, Padding = new Thickness(40, 80, 40, 40) };
        menu.Children.Add(Theme.Eyebrow("FlyoutPage", Theme.Cyan));
        menu.Children.Add(new Label { Text = "Menu", FontSize = 44, FontAttributes = FontAttributes.Bold, TextColor = Theme.TextPrimary, Margin = new Thickness(0, 0, 0, 20) });
        foreach (var (name, color) in Sections)
        {
            var button = Theme.SecondaryButton(name);
            button.HorizontalOptions = LayoutOptions.Fill;
            button.Clicked += (_, _) => Show(name, color);
            menu.Children.Add(button);
        }

        Flyout = new ContentPage { Title = "Menu", BackgroundColor = Colors.Transparent, Content = menu };
        Show(Sections[0].Name, Sections[0].Color);
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IsPresented))
                Console.WriteLine($"[pages] flyout presented {IsPresented}");
        };
    }

    void Show(string name, Color color)
    {
        Detail = new NavigationPage(new FlyoutDetailPage(name, color, 0)) { BackgroundColor = Theme.Background };
        Console.WriteLine($"[pages] flyout detail {name}");
        if (FlyoutLayoutBehavior != FlyoutLayoutBehavior.Split)
            IsPresented = false;
    }
}

/// <summary>A section's page, with a row of buttons and a push, so Menu has somewhere to go back from.</summary>
public class FlyoutDetailPage : ContentPage
{
    public FlyoutDetailPage(string section, Color color, int depth)
    {
        Background = Theme.PageBackground;
        var row = new HorizontalStackLayout { Spacing = 30 };
        var push = Theme.PrimaryButton("Push a page");
        push.Clicked += async (_, _) => await Navigation.PushAsync(new FlyoutDetailPage(section, color, depth + 1));
        row.Children.Add(push);
        for (var i = 1; i <= 3; i++)
            row.Children.Add(Theme.SecondaryButton($"{section} item {i}"));

        Content = new VerticalStackLayout
        {
            Padding = new Thickness(Theme.Gutter, Theme.Gutter * 0.6),
            Spacing = 28,
            Children =
            {
                Theme.Eyebrow(depth == 0 ? "Detail" : $"Detail, pushed page {depth}", color),
                Theme.Title(section),
                Theme.Body("Move left past the first button, or press Menu on the first page, to open the menu."),
                row,
            },
        };
    }
}

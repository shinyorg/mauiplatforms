using System.Collections.ObjectModel;
using Microsoft.Maui.Controls.Shapes;
using Shiny.Maui.Controls.TvOS;

namespace Sample.Gallery.SystemDemos;

/// <summary>
/// Connected game controllers, a live map of the buttons the focus engine leaves free, an event log, and page
/// shortcuts: L1 / R1 page through a shelf, Y opens search.
/// </summary>
public class GamepadDemoPage : ContentPage
{
    static readonly (TvGamepadButton Button, string Label)[] Buttons =
    [
        (TvGamepadButton.LeftTrigger, "L2"),
        (TvGamepadButton.LeftShoulder, "L1"),
        (TvGamepadButton.RightShoulder, "R1"),
        (TvGamepadButton.RightTrigger, "R2"),
        (TvGamepadButton.Options, "Options"),
        (TvGamepadButton.Menu, "Menu"),
        (TvGamepadButton.X, "X"),
        (TvGamepadButton.Y, "Y"),
        (TvGamepadButton.LeftThumbstick, "L3"),
        (TvGamepadButton.RightThumbstick, "R3"),
        (TvGamepadButton.PlayPause, "Play/Pause"),
    ];

    readonly ITvGamepad gamepad;
    readonly ObservableCollection<LogEntry> log = [];
    readonly VerticalStackLayout controllerList = new() { Spacing = 16 };
    readonly Dictionary<TvGamepadButton, Border> chips = [];
    readonly HorizontalStackLayout pages = new() { Spacing = 14 };
    readonly Label pageLabel = new() { FontSize = 24, TextColor = Theme.TextSecondary };
    readonly Label searchLabel = new() { FontSize = 24, TextColor = Theme.TextMuted, Text = "Search closed" };
    int page;

    public GamepadDemoPage()
    {
        gamepad = IPlatformApplication.Current!.Services.GetRequiredService<ITvGamepad>();
        Background = Theme.PageBackground;

        // page-level shortcuts: live between Appearing and Disappearing only
        TvGamepad.Map(this, TvGamepadButton.LeftShoulder, () => MovePage(-1));
        TvGamepad.Map(this, TvGamepadButton.RightShoulder, () => MovePage(1));
        TvGamepad.Map(this, TvGamepadButton.Y, () =>
        {
            searchLabel.Text = $"Search opened at {DateTime.Now:HH:mm:ss}";
            searchLabel.TextColor = Theme.Amber;
        });

        var refresh = Theme.SecondaryButton("Refresh");
        refresh.HorizontalOptions = LayoutOptions.Start;
        refresh.Clicked += (_, _) => RenderControllers();
        Shiny.Maui.Controls.TvOS.TvFocus.SetIsPreferred(refresh, true);

        var buttonMap = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) },
            ColumnSpacing = 16,
            RowSpacing = 16,
        };
        for (var i = 0; i < Buttons.Length; i++)
        {
            if (i % 4 == 0)
                buttonMap.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var chip = Chip(Buttons[i].Label);
            chips[Buttons[i].Button] = chip;
            buttonMap.Add(chip, i % 4, i / 4);
        }

        for (var i = 0; i < 5; i++)
            pages.Children.Add(new Border { StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 6 }, WidthRequest = 72, HeightRequest = 12 });
        RenderPages();

        var shortcuts = SystemUi.Panel("Shortcuts on this page", new VerticalStackLayout
        {
            Spacing = 18,
            Children =
            {
                Legend("L1 / R1", "previous / next shelf page"),
                pages,
                pageLabel,
                Legend("Y", "search"),
                searchLabel,
            },
        });

        var left = new VerticalStackLayout
        {
            Spacing = 32,
            Children = { SystemUi.Panel("Connected", new VerticalStackLayout { Spacing = 24, Children = { controllerList, refresh } }), shortcuts },
        };

        var right = new VerticalStackLayout
        {
            Spacing = 32,
            Children =
            {
                SystemUi.Panel("Buttons the focus engine leaves free", buttonMap),
                SystemUi.Panel("Events", SystemUi.Log(log, "Press X, Y, a shoulder or a trigger on a controller…", 250)),
            },
        };

        var columns = new Grid
        {
            ColumnDefinitions = { new(new GridLength(700)), new(GridLength.Star) },
            ColumnSpacing = 48,
            Children = { left, right },
        };
        Grid.SetColumn(right, 1);

        Content = Theme.PageScroll(new VerticalStackLayout
        {
            Spacing = 40,
            Padding = new Thickness(Theme.Gutter, 60, Theme.Gutter, 80),
            Children =
            {
                SystemUi.Header("System  ·  GameController", "Game Controllers",
                    "Controllers already move the focus (D-pad, A to select, B to go back). The rest of the buttons are yours.",
                    Theme.Emerald),
                columns,
            },
        });
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        gamepad.ControllerConnected += OnConnected;
        gamepad.ControllerDisconnected += OnDisconnected;
        gamepad.ButtonChanged += OnButton;
        RenderControllers();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        gamepad.ControllerConnected -= OnConnected;
        gamepad.ControllerDisconnected -= OnDisconnected;
        gamepad.ButtonChanged -= OnButton;
    }

    void OnConnected(object? sender, TvGamepadController controller)
    {
        Add(LogEntry.Now("Connected", controller.ToString(), Theme.Emerald));
        RenderControllers();
    }

    void OnDisconnected(object? sender, TvGamepadController controller)
    {
        Add(LogEntry.Now("Gone", controller.ToString(), Theme.Coral));
        RenderControllers();
    }

    void OnButton(object? sender, TvGamepadButtonEventArgs e)
    {
        if (chips.TryGetValue(e.Button, out var chip))
            chip.BackgroundColor = e.IsPressed ? Theme.Emerald : Theme.SurfaceRaised;
        Add(LogEntry.Now(e.IsPressed ? "Down" : "Up", $"{e.Button}  ·  {e.Controller.Name}", e.IsPressed ? Theme.Indigo : Theme.Hairline));
    }

    void Add(LogEntry entry)
    {
        log.Insert(0, entry);
        while (log.Count > 40)
            log.RemoveAt(log.Count - 1);
    }

    void MovePage(int step)
    {
        page = Math.Clamp(page + step, 0, pages.Children.Count - 1);
        RenderPages();
    }

    void RenderPages()
    {
        for (var i = 0; i < pages.Children.Count; i++)
            ((Border)pages.Children[i]).BackgroundColor = i == page ? Theme.Emerald : Theme.Hairline;
        pageLabel.Text = $"Shelf page {page + 1} of {pages.Children.Count}";
    }

    void RenderControllers()
    {
        controllerList.Children.Clear();
        var controllers = gamepad.Controllers;
        if (controllers.Count == 0)
        {
            controllerList.Children.Add(new HorizontalStackLayout
            {
                Spacing = 24,
                Children =
                {
                    new Label { Text = "🎮", FontSize = 64, VerticalOptions = LayoutOptions.Center, Opacity = 0.6 },
                    new VerticalStackLayout
                    {
                        VerticalOptions = LayoutOptions.Center,
                        Spacing = 4,
                        Children =
                        {
                            new Label { Text = "No controllers connected", FontSize = 30, FontAttributes = FontAttributes.Bold, TextColor = Theme.TextPrimary },
                            new Label { Text = "Pair one in Settings › Remotes and Devices › Bluetooth.", FontSize = 22, TextColor = Theme.TextMuted },
                        },
                    },
                },
            });
            return;
        }

        foreach (var controller in controllers)
            controllerList.Children.Add(ControllerRow(controller));
    }

    static View ControllerRow(TvGamepadController controller)
    {
        var details = controller.IsExtended ? "Extended gamepad" : "Micro gamepad";
        if (controller.PlayerIndex >= 0)
            details += $"  ·  Player {controller.PlayerIndex + 1}";
        if (controller.BatteryLevel is { } battery)
            details += $"  ·  Battery {battery:P0}";

        return new HorizontalStackLayout
        {
            Spacing = 24,
            Children =
            {
                new Label { Text = controller.IsExtended ? "🎮" : "📺", FontSize = 52, VerticalOptions = LayoutOptions.Center },
                new VerticalStackLayout
                {
                    VerticalOptions = LayoutOptions.Center,
                    Spacing = 4,
                    Children =
                    {
                        new Label { Text = controller.Name, FontSize = 30, FontAttributes = FontAttributes.Bold, TextColor = Theme.TextPrimary },
                        new Label { Text = $"{controller.Category}  ·  {details}", FontSize = 22, TextColor = Theme.TextSecondary },
                    },
                },
            },
        };
    }

    static Border Chip(string text) => new()
    {
        StrokeThickness = 0,
        StrokeShape = new RoundRectangle { CornerRadius = 16 },
        BackgroundColor = Theme.SurfaceRaised,
        HeightRequest = 76,
        Content = new Label
        {
            Text = text,
            FontSize = 26,
            FontAttributes = FontAttributes.Bold,
            TextColor = Theme.TextPrimary,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
        },
    };

    static View Legend(string keys, string text) => new HorizontalStackLayout
    {
        Spacing = 16,
        Children =
        {
            Theme.Pill(keys, Theme.Indigo),
            new Label { Text = text, FontSize = 26, TextColor = Theme.TextPrimary, VerticalOptions = LayoutOptions.Center },
        },
    };
}

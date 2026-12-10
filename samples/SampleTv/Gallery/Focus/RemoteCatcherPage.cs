using Microsoft.Maui.Controls.Shapes;
using Shiny.Maui.Controls.TvOS;

namespace Sample.Gallery.Focus;

/// <summary>
/// RemoteCatcher: Select on "Steer" hands the remote to a catcher that moves the ball with the arrows and swipes;
/// Menu gives it back. A FocusGuide fills the empty space to the right of the short button row.
/// </summary>
public class RemoteCatcherPage : ContentPage
{
    readonly RemoteCatcher catcher = new();
    readonly Border ball = new()
    {
        WidthRequest = 90,
        HeightRequest = 90,
        StrokeThickness = 0,
        StrokeShape = new Ellipse(),
        Background = Theme.Gradient(Theme.Pink, Theme.Violet),
    };
    readonly Label status = Theme.Body("Press Steer, then use the arrows or swipe. Menu stops.");
    readonly Label log = new() { FontSize = 22, TextColor = Theme.TextMuted };
    Point position = new(600, 220);
    Point dragOrigin;

    public RemoteCatcherPage()
    {
        Background = Theme.PageBackground;

        var arena = new AbsoluteLayout { HeightRequest = 520, Children = { ball, catcher } };
        AbsoluteLayout.SetLayoutFlags(catcher, Microsoft.Maui.Layouts.AbsoluteLayoutFlags.All);
        AbsoluteLayout.SetLayoutBounds(catcher, new Rect(0, 0, 1, 1));
        PlaceBall();

        // both system buttons, so the focused one shows (white) and the other stays translucent
        var steer = Theme.SecondaryButton("Steer");
        steer.Clicked += (_, _) =>
        {
            catcher.IsActive = true;
            catcher.TakeFocus();
            status.Text = "Steering: arrows move a step, swipes glide. Menu to stop.";
        };
        TvFocus.SetIsPreferred(steer, true);

        catcher.Pressed += OnPressed;
        catcher.Dragged += OnDragged;

        var reset = Theme.SecondaryButton("Center");
        reset.Clicked += (_, _) => { position = new Point(600, 220); PlaceBall(); };

        var buttons = new Grid
        {
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star) },
            ColumnSpacing = 30,
        };
        buttons.Add(steer, 0);
        buttons.Add(reset, 1);
        // moving Right from Center lands back on Steer instead of nowhere
        buttons.Add(new FocusGuide { Target = steer }, 2);

        Content = new VerticalStackLayout
        {
            Padding = new Thickness(Theme.Gutter, Theme.Gutter * 0.75),
            Spacing = 28,
            Children =
            {
                Theme.Eyebrow("RemoteCatcher · FocusGuide · TvRemote", Theme.Cyan),
                Theme.Title("Take the remote"),
                status,
                buttons,
                Theme.Card(arena, padding: new Thickness(0)),
                log,
            },
        };
    }

    void OnPressed(object? sender, RemoteButtonEventArgs e)
    {
        e.Handled = true;
        log.Text = $"{e.Button} {(e.IsDown ? "down" : "up")}";
        if (!e.IsDown)
            return;

        switch (e.Button)
        {
            case RemoteButton.Menu:
                catcher.IsActive = false;
                status.Text = "Press Steer, then use the arrows or swipe. Menu stops.";
                Dispatcher.Dispatch(() => TvFocus.Focus((View)((VerticalStackLayout)Content).Children[3]));
                break;
            case RemoteButton.Left: Move(-60, 0); break;
            case RemoteButton.Right: Move(60, 0); break;
            case RemoteButton.Up: Move(0, -60); break;
            case RemoteButton.Down: Move(0, 60); break;
            default: break;
        }
    }

    void OnDragged(object? sender, RemoteDrag drag)
    {
        if (drag.State == RemoteDragState.Began)
            dragOrigin = position;
        position = new Point(dragOrigin.X + drag.X * 1200, dragOrigin.Y + drag.Y * 500);
        PlaceBall();
        log.Text = $"swipe {drag.State} x={drag.X:0.00} y={drag.Y:0.00}";
    }

    void Move(double dx, double dy)
    {
        position = new Point(position.X + dx, position.Y + dy);
        PlaceBall();
    }

    void PlaceBall()
    {
        position = new Point(Math.Clamp(position.X, 0, 1640), Math.Clamp(position.Y, 0, 430));
        AbsoluteLayout.SetLayoutBounds(ball, new Rect(position.X, position.Y, 90, 90));
    }
}
